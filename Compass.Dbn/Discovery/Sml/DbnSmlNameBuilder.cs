using System.Security.Cryptography;
using System.Text;
using Compass.Dbn.Discovery.Models;
using Compass.Domain.Enums;

namespace Compass.Dbn.Discovery.Sml;

/// <summary>
/// SML Profile v1.2 §4.2: lowercase "{scheme}::{value}", SHA-256 of its UTF-8 bytes, RFC 4648 Base32 without "="
/// padding (lowercased, as in the profile's examples and reference script), then the environment's SML zone.
/// </summary>
public static class DbnSmlNameBuilder
{
    private const string Base32Alphabet = "abcdefghijklmnopqrstuvwxyz234567";

    public static string BuildDnsName(DbnIdentifier participantIdentifier, CompassEnvironment environment)
    {
        if (participantIdentifier.Scheme is null || participantIdentifier.Value.Length == 0)
        {
            throw new ArgumentException("A participant identifier needs both a scheme and a value.", nameof(participantIdentifier));
        }

        var canonical = $"{participantIdentifier.Scheme}::{participantIdentifier.Value}".ToLowerInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));

        return $"{EncodeBase32(hash)}.{GetZone(environment)}";
    }

    public static string GetZone(CompassEnvironment environment) => environment switch
    {
        CompassEnvironment.Test => DbnProtocolIdentifiers.TestSmlZone,
        CompassEnvironment.Production => DbnProtocolIdentifiers.ProductionSmlZone,
        _ => throw new ArgumentOutOfRangeException(nameof(environment), environment, "Unsupported DBN environment.")
    };

    /// <summary>RFC 4648 Base32, lowercase, without padding.</summary>
    internal static string EncodeBase32(ReadOnlySpan<byte> data)
    {
        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;

        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            output.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return output.ToString();
    }
}
