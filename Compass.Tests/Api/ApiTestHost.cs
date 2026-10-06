using System.Collections.Concurrent;
using Compass.Api.Extensions;
using Compass.Api.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Compass.Tests.Api;

/// <summary>Runs the real Compass API middleware pipeline in memory in front of a test endpoint.</summary>
public sealed class ApiTestHost : IAsyncDisposable
{
    private readonly IHost _host;
    private readonly CapturingLoggerProvider _logs;

    private ApiTestHost(IHost host, CapturingLoggerProvider logs)
    {
        _host = host;
        _logs = logs;
        Client = host.GetTestClient();
    }

    public HttpClient Client { get; }

    public IReadOnlyList<LogEntry> Logs => _logs.Entries.ToList();

    public IReadOnlyList<LogEntry> TrafficEvents =>
        Logs.Where(e => Equals(e.Properties.GetValueOrDefault("LogStream"), RequestResponseLoggingMiddleware.LogStream)).ToList();

    /// <summary>
    /// With an <paramref name="endpoint"/>, the pipeline ends in that delegate; without one, the real Compass
    /// controllers are mapped and <paramref name="configureServices"/> supplies their dependencies.
    /// </summary>
    public static async Task<ApiTestHost> StartAsync(
        RequestDelegate? endpoint,
        int maxBodySizeBytes = 1048576,
        Action<IServiceCollection>? configureServices = null)
    {
        var logs = new CapturingLoggerProvider();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["HttpTrafficLogging:MaxBodySizeBytes"] = maxBodySizeBytes.ToString()
            })
            .Build();

        var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureLogging(logging => logging.ClearProviders().AddProvider(logs))
                .ConfigureServices(services =>
                {
                    services.AddApi(configuration);
                    services.AddControllers().AddApplicationPart(typeof(ApiExtensions).Assembly);
                    configureServices?.Invoke(services);
                })
                .Configure(app =>
                {
                    app.UseApiMiddleware();

                    if (endpoint is not null)
                    {
                        app.Run(endpoint);
                        return;
                    }

                    app.UseRouting();
                    app.UseEndpoints(endpoints => endpoints.MapControllers());
                }))
            .StartAsync();

        return new ApiTestHost(host, logs);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }
}

/// <summary>A log event with its template properties and active scope properties merged.</summary>
public sealed record LogEntry(string Category, LogLevel Level, string Message, Exception? Exception, IReadOnlyDictionary<string, object?> Properties);

internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly AsyncLocal<ImmutableScopes?> _scopes = new();

    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed record ImmutableScopes(object State, ImmutableScopes? Parent);

    private sealed class CapturingLogger(CapturingLoggerProvider provider, string category) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            var parent = provider._scopes.Value;
            provider._scopes.Value = new ImmutableScopes(state, parent);
            return new ScopeHandle(() => provider._scopes.Value = parent);
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = new Dictionary<string, object?>();

            for (var scope = provider._scopes.Value; scope is not null; scope = scope.Parent)
            {
                AddProperties(properties, scope.State);
            }

            AddProperties(properties, state);
            provider.Entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), exception, properties));
        }

        private static void AddProperties(Dictionary<string, object?> target, object? state)
        {
            if (state is not IEnumerable<KeyValuePair<string, object?>> pairs) return;

            foreach (var (key, value) in pairs)
            {
                target[key] = value;
            }
        }
    }

    private sealed class ScopeHandle(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}
