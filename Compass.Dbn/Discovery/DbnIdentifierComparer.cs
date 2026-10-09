using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery;

/// <summary>
/// Identifier matching. OASIS SMP 2.0 §3.5/§4.3.5: identifiers are case insensitive unless their scheme defines
/// otherwise, and implementations fold to lower case. The DBN Policy for Using Identifiers v1.2.1 makes participant
/// schemes case insensitive and defines no case-sensitive document type or process schemes, so every part is folded.
/// </summary>
internal static class DbnIdentifierComparer
{
    public static bool Matches(DbnIdentifier left, DbnIdentifier right) =>
        Fold(left.Scheme) == Fold(right.Scheme) && Fold(left.Value) == Fold(right.Value);

    public static bool TextEquals(string? left, string? right) => Fold(left?.Trim()) == Fold(right?.Trim());

    private static string? Fold(string? value) => value?.ToLowerInvariant();
}
