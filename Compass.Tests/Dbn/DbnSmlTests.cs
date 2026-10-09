using System.Text;
using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Discovery.Sml;
using Compass.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Compass.Tests.Dbn;

public class DbnSmlTests
{
    // ---- DNS name construction (SML Profile v1.2 §4.2) ----

    [Fact]
    public void DnsName_MatchesPublishedGlnVector()
    {
        Assert.Equal("qcie7f2ny3ze5nmhqse7z5j6jerds3gc437bfjl2k6vq6minb47a.sml.dbnalliance.com",
            DbnSmlNameBuilder.BuildDnsName(new DbnIdentifier("GLN", "1234567890123"), CompassEnvironment.Test));
    }

    [Fact]
    public void DnsName_MatchesPublishedDunsLabel()
    {
        Assert.Equal("bpjgzdaccnhfykzixxryrciwxecljmusahfszhijcuzsssasefwa.sml.dbnalliance.com",
            DbnSmlNameBuilder.BuildDnsName(new DbnIdentifier("DUNS", "116902221"), CompassEnvironment.Test));
    }

    [Fact]
    public void DnsName_UsesProductionZone()
    {
        Assert.Equal("qcie7f2ny3ze5nmhqse7z5j6jerds3gc437bfjl2k6vq6minb47a.sml.dbnalliance.net",
            DbnSmlNameBuilder.BuildDnsName(new DbnIdentifier("GLN", "1234567890123"), CompassEnvironment.Production));
    }

    [Fact]
    public void DnsName_LowercasesBeforeHashing_AndIgnoresOuterWhitespace()
    {
        var expected = DbnSmlNameBuilder.BuildDnsName(new DbnIdentifier("us:ein", "36506048ab"), CompassEnvironment.Test);

        Assert.Equal(expected, DbnSmlNameBuilder.BuildDnsName(new DbnIdentifier(" US:EIN ", " 36506048AB "), CompassEnvironment.Test));
    }

    [Fact]
    public void DnsName_IsSha256Base32OfCanonicalForm()
    {
        var hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("gln::1234567890123"));
        var label = DbnSmlNameBuilder.BuildDnsName(new DbnIdentifier("GLN", "1234567890123"), CompassEnvironment.Test).Split('.')[0];

        Assert.Equal(DbnSmlNameBuilder.EncodeBase32(hash), label);
        Assert.Equal(52, label.Length); // 256 bits -> 52 Base32 characters once "====" padding is removed
        Assert.DoesNotContain('=', label);
        Assert.Equal(label, label.ToLowerInvariant());
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("f", "my")]
    [InlineData("fo", "mzxq")]
    [InlineData("foo", "mzxw6")]
    [InlineData("foob", "mzxw6yq")]
    [InlineData("fooba", "mzxw6ytb")]
    [InlineData("foobar", "mzxw6ytboi")]
    public void Base32_MatchesRfc4648Vectors_LowercaseUnpadded(string input, string expected)
    {
        Assert.Equal(expected, DbnSmlNameBuilder.EncodeBase32(Encoding.ASCII.GetBytes(input)));
    }

    [Theory]
    [InlineData(null, "123")]
    [InlineData("GLN", "  ")]
    public void DnsName_RejectsIncompleteIdentifier(string? scheme, string value)
    {
        Assert.Throws<ArgumentException>(() => DbnSmlNameBuilder.BuildDnsName(new DbnIdentifier(scheme, value), CompassEnvironment.Test));
    }

    // ---- NAPTR resolution (SML Profile v1.2 §4.3) ----

    private static async Task<Uri> ResolveAsync(params DnsNaptrRecord[] records)
    {
        var dns = new FakeDnsNaptrClient();
        dns.Records.AddRange(records);
        return await new DbnSmlResolver(dns, NullLogger<DbnSmlResolver>.Instance)
            .ResolveSmpUriAsync(DbnTestData.Participant, CompassEnvironment.Test, CancellationToken.None);
    }

    private static async Task<DbnDiscoveryException> ResolveFailsAsync(params DnsNaptrRecord[] records) =>
        await Assert.ThrowsAsync<DbnDiscoveryException>(() => ResolveAsync(records));

    [Fact]
    public async Task Resolve_QueriesTheDbnDnsName_AndKeepsTheSmpPath()
    {
        var dns = new FakeDnsNaptrClient { Records = { DbnTestData.NaptrRecord("https://api.docstudio.com/dbna/smp-test") } };

        var uri = await new DbnSmlResolver(dns, NullLogger<DbnSmlResolver>.Instance)
            .ResolveSmpUriAsync(DbnTestData.Participant, CompassEnvironment.Test, CancellationToken.None);

        Assert.Equal("bpjgzdaccnhfykzixxryrciwxecljmusahfszhijcuzsssasefwa.sml.dbnalliance.com", Assert.Single(dns.QueriedNames));
        Assert.Equal("https://api.docstudio.com/dbna/smp-test/", uri.AbsoluteUri);
    }

    [Fact]
    public async Task Resolve_IgnoresUnrelatedServices_AndMatchesServiceCaseInsensitively()
    {
        var uri = await ResolveAsync(
            DbnTestData.NaptrRecord("https://other.example.com/", order: 1, service: "Meta:SMP"),
            DbnTestData.NaptrRecord("https://smp.example.com/", service: "OASIS-BDXR-SMP-2#DBNALLIANCE-1.1", flags: "u"));

        Assert.Equal("https://smp.example.com/", uri.AbsoluteUri);
    }

    [Fact]
    public async Task Resolve_RespectsOrderThenPreference()
    {
        var uri = await ResolveAsync(
            DbnTestData.NaptrRecord("https://order-200.example.com/", order: 200, preference: 1),
            DbnTestData.NaptrRecord("https://order-100-pref-20.example.com/", order: 100, preference: 20),
            DbnTestData.NaptrRecord("https://order-100-pref-10.example.com/", order: 100, preference: 10));

        Assert.Equal("https://order-100-pref-10.example.com/", uri.AbsoluteUri);
    }

    [Fact]
    public async Task Resolve_EquallyPreferredDbnRecords_AreInvalid()
    {
        var failure = await ResolveFailsAsync(DbnTestData.NaptrRecord("https://a.example.com/"), DbnTestData.NaptrRecord("https://b.example.com/"));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmlResponse, failure.Kind);
    }

    [Fact]
    public async Task Resolve_NoRecords_IsParticipantNotRegistered()
    {
        var failure = await ResolveFailsAsync();

        Assert.Equal(DbnDiscoveryFailureKind.ParticipantNotRegistered, failure.Kind);
        Assert.False(failure.IsRetryable);
    }

    [Fact]
    public async Task Resolve_OnlyUnrelatedRecords_IsParticipantNotRegistered()
    {
        var failure = await ResolveFailsAsync(DbnTestData.NaptrRecord(service: "Meta:SMP"));

        Assert.Equal(DbnDiscoveryFailureKind.ParticipantNotRegistered, failure.Kind);
    }

    [Theory]
    [InlineData("S", "!^.*$!https://smp.example.com/!")]
    [InlineData("U", "^.*$!https://smp.example.com/!")]
    [InlineData("U", "!^.*$!!")]
    [InlineData("U", "!^.*$!http://smp.example.com/!")]
    [InlineData("U", "!^.*$!ftp://smp.example.com/!")]
    [InlineData("U", "!^.*$!file:///etc/passwd!")]
    [InlineData("U", "!^.*$!https://user:pass@smp.example.com/!")]
    [InlineData("U", "!^.*$!https://smp.example.com:8443/!")]
    [InlineData("U", "!^.*$!https://smp.example.com/?x=1!")]
    [InlineData("U", "!^.*$!not a url!")]
    public async Task Resolve_MalformedOrUnsafeRecord_IsInvalidSmlResponse(string flags, string regularExpression)
    {
        var failure = await ResolveFailsAsync(DbnTestData.NaptrRecord(flags: flags, regularExpression: regularExpression));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmlResponse, failure.Kind);
    }

    [Fact]
    public async Task Resolve_DnsException_IsRetryableTechnicalFailure()
    {
        var dns = new FakeDnsNaptrClient { Exception = new TimeoutException("DNS timed out") };

        var failure = await Assert.ThrowsAsync<DbnDiscoveryException>(() => new DbnSmlResolver(dns, NullLogger<DbnSmlResolver>.Instance)
            .ResolveSmpUriAsync(DbnTestData.Participant, CompassEnvironment.Test, CancellationToken.None));

        Assert.Equal(DbnDiscoveryFailureKind.DnsTechnicalFailure, failure.Kind);
        Assert.True(failure.IsRetryable);
        Assert.IsType<TimeoutException>(failure.InnerException);
        Assert.DoesNotContain("timed out", failure.SafeMessage);
    }

    [Fact]
    public async Task Resolve_Cancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var dns = new FakeDnsNaptrClient { Exception = new OperationCanceledException(cts.Token) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DbnSmlResolver(dns, NullLogger<DbnSmlResolver>.Instance)
            .ResolveSmpUriAsync(DbnTestData.Participant, CompassEnvironment.Test, cts.Token));
    }
}
