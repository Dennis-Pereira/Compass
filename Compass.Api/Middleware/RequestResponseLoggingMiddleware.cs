using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Compass.Api.Middleware;

/// <summary>
/// Writes exactly one HTTP traffic event (LogStream = "HttpTraffic") per request. Only JSON bodies are captured,
/// sensitive JSON properties are redacted, and headers are never logged.
/// </summary>
public sealed class RequestResponseLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestResponseLoggingMiddleware> logger,
    IOptions<HttpTrafficLoggingOptions> options)
{
    public const string LogStream = "HttpTraffic";
    public const string Redacted = "***REDACTED***";
    public const string OversizedBody = "[Body omitted because it exceeds the configured logging limit.]";
    public const string InvalidJsonBody = "[Invalid JSON body omitted.]";
    public const string NonJsonBody = "[Non-JSON body omitted.]";

    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "token", "access_token", "accessToken", "refresh_token", "refreshToken",
        "api_key", "apiKey", "secret", "client_secret", "clientSecret", "private_key", "privateKey",
        "certificate_password", "certificatePassword"
    };

    private readonly int _maxBodySize = options.Value.MaxBodySizeBytes;

    public async Task InvokeAsync(HttpContext context)
    {
        var started = Stopwatch.GetTimestamp();
        var requestBody = await CaptureRequestBodyAsync(context.Request);

        var originalBody = context.Response.Body;
        var capture = new ResponseCaptureStream(originalBody, _maxBodySize);
        context.Response.Body = capture;

        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = originalBody;

            var responseBody = Describe(context.Response.ContentType, capture.Captured, capture.LimitExceeded);

            using (logger.BeginScope(new Dictionary<string, object?>
            {
                ["LogStream"] = LogStream,
                ["@RequestBody"] = requestBody,
                ["@ResponseBody"] = responseBody
            }))
            {
                logger.LogInformation(
                    "HTTP {Method} {Endpoint} responded {StatusCode} in {ElapsedMilliseconds} ms",
                    context.Request.Method,
                    context.Request.Path.Value,
                    context.Response.StatusCode,
                    Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds, 2));
            }
        }
    }

    private async Task<object?> CaptureRequestBodyAsync(HttpRequest request)
    {
        var hasBody = request.ContentLength > 0
            || (request.ContentLength is null && request.Headers.ContainsKey(HeaderNames.TransferEncoding));

        if (!hasBody) return null;
        if (!IsJson(request.ContentType)) return NonJsonBody;
        if (request.ContentLength > _maxBodySize) return OversizedBody;

        // Buffer so model binding can read the body again after we rewind it.
        request.EnableBuffering();

        using var captured = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while (captured.Length <= _maxBodySize
            && (read = await request.Body.ReadAsync(chunk, request.HttpContext.RequestAborted)) > 0)
        {
            captured.Write(chunk, 0, read);
        }

        request.Body.Position = 0;

        var exceeded = captured.Length > _maxBodySize;
        return Describe(request.ContentType, captured.GetBuffer().AsMemory(0, (int)captured.Length), exceeded);
    }

    private static object? Describe(string? contentType, ReadOnlyMemory<byte> body, bool exceeded)
    {
        if (body.IsEmpty && !exceeded) return null;
        if (!IsJson(contentType)) return NonJsonBody;
        if (exceeded) return OversizedBody;

        try
        {
            using var document = JsonDocument.Parse(body);
            return ToLogValue(document.RootElement);
        }
        catch (JsonException)
        {
            // Never fall back to the raw text: malformed bodies can still contain credentials.
            return InvalidJsonBody;
        }
    }

    private static bool IsJson(string? contentType)
    {
        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType)) return false;

        return mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || (mediaType.Type.Equals("application", StringComparison.OrdinalIgnoreCase)
                && mediaType.SubType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
    }

    // Converts JSON into plain dictionaries/lists so Serilog writes it as structured JSON, redacting sensitive properties.
    private static object? ToLogValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Aggregate(
            new Dictionary<string, object?>(),
            (result, property) =>
            {
                result[property.Name] = SensitiveNames.Contains(property.Name) ? Redacted : ToLogValue(property.Value);
                return result;
            }),
        JsonValueKind.Array => element.EnumerateArray().Select(ToLogValue).ToList(),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.TryGetInt64(out var integer) ? integer
            : element.TryGetDecimal(out var number) ? number
            : element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };

    /// <summary>Passes writes straight through to the client while keeping a copy of at most the logging limit.</summary>
    private sealed class ResponseCaptureStream(Stream inner, int limit) : Stream
    {
        private readonly MemoryStream _captured = new();

        public bool LimitExceeded { get; private set; }

        public ReadOnlyMemory<byte> Captured => _captured.GetBuffer().AsMemory(0, (int)_captured.Length);

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            Capture(buffer.AsSpan(offset, count));
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken);
            Capture(buffer.Span);
        }

        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        private void Capture(ReadOnlySpan<byte> data)
        {
            if (LimitExceeded) return;

            if (_captured.Length + data.Length > limit)
            {
                LimitExceeded = true;
                _captured.SetLength(0);
                return;
            }

            _captured.Write(data);
        }
    }
}
