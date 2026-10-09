namespace Compass.Dbn.Discovery.Models;

/// <summary>
/// A DBN protocol identifier (participant, document type or process): an optional scheme and a value.
/// Only outer whitespace is removed; content is never altered. Equality here is ordinal; protocol matching
/// uses <see cref="Discovery.DbnIdentifierComparer"/>.
/// </summary>
public sealed record DbnIdentifier
{
    public DbnIdentifier(string? scheme, string value)
    {
        Scheme = string.IsNullOrWhiteSpace(scheme) ? null : scheme.Trim();
        Value = value?.Trim() ?? string.Empty;
    }

    public string? Scheme { get; }

    public string Value { get; }

    /// <summary>The OASIS SMP 2.0 §3.6.3 combined form: <c>[{scheme}::]{value}</c>.</summary>
    public override string ToString() => Scheme is null ? Value : $"{Scheme}::{Value}";
}
