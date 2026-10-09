using System.Net;
using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Discovery.Smp;

namespace Compass.Tests.Dbn;

public class DbnSmpClientTests
{
    // ---- URI construction (OASIS SMP 2.0 §3.3 / §5.4) ----

    [Fact]
    public void ServiceGroupUri_KeepsBasePath_AndEncodesParticipantAsOneSegment()
    {
        var uri = DbnSmpClient.BuildServiceGroupUri(new Uri("https://api.docstudio.com/dbna/smp-test/"), new DbnIdentifier("US:EIN", "365060483"));

        Assert.Equal("https://api.docstudio.com/dbna/smp-test/bdxr-smp-2/US%3AEIN%3A%3A365060483", uri.AbsoluteUri);
        Assert.Equal(["/", "dbna/", "smp-test/", "bdxr-smp-2/", "US%3AEIN%3A%3A365060483"], uri.Segments);
    }

    [Fact]
    public void ServiceMetadataUri_EncodesServiceIdentifierAsOneSegment()
    {
        var uri = DbnSmpClient.BuildServiceMetadataUri(new Uri(DbnTestData.SmpBase), DbnTestData.Participant,
            new DbnIdentifier("bdx-docid-qns", "urn:x:Invoice-2::Invoice##DBN 1.0/data#Core"));

        Assert.Equal(
            "https://smp.example.com/dbna/smp-test/bdxr-smp-2/DUNS%3A%3A116902221/services/"
            + "bdx-docid-qns%3A%3Aurn%3Ax%3AInvoice-2%3A%3AInvoice%23%23DBN%201.0%2Fdata%23Core",
            uri.AbsoluteUri);
        Assert.Equal(7, uri.Segments.Length); // "/", dbna, smp-test, bdxr-smp-2, participant, services, service
        Assert.Empty(uri.Fragment);
    }

    // ---- HTTP behavior ----

    [Fact]
    public async Task ServiceGroup_200_IsParsed()
    {
        var handler = new FakeSmpHandler().Serve(DbnTestData.ServiceGroupUri(), DbnTestData.Utf8(DbnTestData.ServiceGroupXml()));

        var group = await DbnTestData.CreateSmpClient(handler).GetServiceGroupAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, default);

        Assert.Equal(DbnTestData.Participant, group.ParticipantIdentifier);
        Assert.Equal(DbnTestData.Document, Assert.Single(group.ServiceReferences));
        Assert.Equal(HttpMethod.Get, Assert.Single(handler.Requests).Method);
    }

    [Fact]
    public async Task ServiceMetadata_200_IsParsedAndVerified()
    {
        var handler = new FakeSmpHandler().Serve(DbnTestData.ServiceMetadataUri(), DbnTestData.Sign(DbnTestData.ServiceMetadataXml()));

        var metadata = await DbnTestData.CreateSmpClient(handler)
            .GetServiceMetadataAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, DbnTestData.Document, default);

        Assert.Equal(DbnTestData.SmpSigner.Thumbprint, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(metadata.SigningCertificate.Der)));
        Assert.Single(metadata.ProcessMetadata);
    }

    [Fact]
    public async Task ServiceGroup_404_IsParticipantNotRegistered()
    {
        var failure = await GetServiceGroupFailsAsync(new FakeSmpHandler().Serve(DbnTestData.ServiceGroupUri(), HttpStatusCode.NotFound));

        Assert.Equal(DbnDiscoveryFailureKind.ParticipantNotRegistered, failure.Kind);
        Assert.False(failure.IsRetryable);
    }

    [Fact]
    public async Task ServiceMetadata_404_IsServiceNotSupported()
    {
        var handler = new FakeSmpHandler().Serve(DbnTestData.ServiceMetadataUri(), HttpStatusCode.NotFound);

        var failure = await Assert.ThrowsAsync<DbnDiscoveryException>(() => DbnTestData.CreateSmpClient(handler)
            .GetServiceMetadataAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, DbnTestData.Document, default));

        Assert.Equal(DbnDiscoveryFailureKind.ServiceNotSupported, failure.Kind);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task TransientStatus_IsRetryableSmpUnavailable(HttpStatusCode status)
    {
        var failure = await GetServiceGroupFailsAsync(new FakeSmpHandler().Serve(DbnTestData.ServiceGroupUri(), status));

        Assert.Equal(DbnDiscoveryFailureKind.SmpUnavailable, failure.Kind);
        Assert.True(failure.IsRetryable);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Redirect)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task UnexpectedStatus_IsInvalidSmpResponse_AndRedirectIsNotFollowed(HttpStatusCode status)
    {
        var handler = new FakeSmpHandler().Serve(DbnTestData.ServiceGroupUri(), status);

        var failure = await GetServiceGroupFailsAsync(handler);

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, failure.Kind);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Timeout_IsRetryableSmpUnavailable()
    {
        var handler = new FakeSmpHandler { Override = (_, _) => throw new TaskCanceledException("timeout", new TimeoutException()) };

        var failure = await GetServiceGroupFailsAsync(handler);

        Assert.Equal(DbnDiscoveryFailureKind.SmpUnavailable, failure.Kind);
        Assert.True(failure.IsRetryable);
    }

    [Fact]
    public async Task SlowSmp_HitsConfiguredTimeout()
    {
        var handler = new FakeSmpHandler
        {
            Override = async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
        };

        var failure = await Assert.ThrowsAsync<DbnDiscoveryException>(() => DbnTestData.CreateSmpClient(handler, timeoutSeconds: 1)
            .GetServiceGroupAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, default));

        Assert.Equal(DbnDiscoveryFailureKind.SmpUnavailable, failure.Kind);
    }

    [Fact]
    public async Task ConnectionFailure_IsRetryableSmpUnavailable()
    {
        var failure = await GetServiceGroupFailsAsync(new FakeSmpHandler { Override = (_, _) => throw new HttpRequestException("Connection refused") });

        Assert.Equal(DbnDiscoveryFailureKind.SmpUnavailable, failure.Kind);
        Assert.DoesNotContain("refused", failure.SafeMessage);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        var handler = new FakeSmpHandler
        {
            Override = (_, token) =>
            {
                cts.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DbnTestData.CreateSmpClient(handler)
            .GetServiceGroupAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, cts.Token));
    }

    [Fact]
    public async Task MalformedXml_IsInvalidSmpResponse()
    {
        var failure = await GetServiceGroupFailsAsync(new FakeSmpHandler().Serve(DbnTestData.ServiceGroupUri(), DbnTestData.Utf8("<ServiceGroup><unclosed>")));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, failure.Kind);
    }

    [Fact]
    public async Task OversizedResponse_IsRejected_WithDeclaredLength()
    {
        var handler = new FakeSmpHandler().Serve(DbnTestData.ServiceGroupUri(), DbnTestData.Utf8(DbnTestData.ServiceGroupXml()));

        var failure = await Assert.ThrowsAsync<DbnDiscoveryException>(() => DbnTestData.CreateSmpClient(handler, maxResponseBytes: 100)
            .GetServiceGroupAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, default));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, failure.Kind);
        Assert.Contains("size limit", failure.SafeMessage);
    }

    [Fact]
    public async Task OversizedResponse_IsRejected_WithoutDeclaredLength()
    {
        var body = DbnTestData.Utf8(DbnTestData.ServiceGroupXml());
        var handler = new FakeSmpHandler
        {
            Override = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new UnknownLengthStream(body)) })
        };

        var failure = await Assert.ThrowsAsync<DbnDiscoveryException>(() => DbnTestData.CreateSmpClient(handler, maxResponseBytes: 100)
            .GetServiceGroupAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, default));

        Assert.Contains("size limit", failure.SafeMessage);
    }

    private static Task<DbnDiscoveryException> GetServiceGroupFailsAsync(FakeSmpHandler handler) =>
        Assert.ThrowsAsync<DbnDiscoveryException>(() => DbnTestData.CreateSmpClient(handler)
            .GetServiceGroupAsync(new Uri(DbnTestData.SmpBase), DbnTestData.Participant, default));

    /// <summary>A readable stream that does not report its length, like a chunked response.</summary>
    private sealed class UnknownLengthStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
