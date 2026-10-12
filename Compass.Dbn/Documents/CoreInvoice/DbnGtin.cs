namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>GS1 GTIN syntax: GTIN-8, -12, -13 or -14 digits with a valid mod-10 check digit.</summary>
internal static class DbnGtin
{
    public static bool IsValid(string? value)
    {
        if (value is null || value.Length is not (8 or 12 or 13 or 14) || !value.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        for (var i = value.Length - 2; i >= 0; i--)
        {
            var weight = (value.Length - 2 - i) % 2 == 0 ? 3 : 1;
            sum += (value[i] - '0') * weight;
        }

        return (10 - sum % 10) % 10 == value[^1] - '0';
    }
}
