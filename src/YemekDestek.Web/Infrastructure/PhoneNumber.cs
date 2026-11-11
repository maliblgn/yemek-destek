namespace YemekDestek.Web.Infrastructure;

/// <summary>Turkish mobile numbers. Stored canonically as +905XXXXXXXXX, which is also the login name.</summary>
public static class PhoneNumber
{
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;

        var digits = new string(input.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("90") && digits.Length == 12) digits = digits[2..];
        else if (digits.StartsWith('0') && digits.Length == 11) digits = digits[1..];

        if (digits.Length != 10 || digits[0] != '5') return null;
        return "+90" + digits;
    }

    /// <summary>0 (5XX) XXX XX XX</summary>
    public static string Format(string? canonical)
    {
        if (canonical is null || canonical.Length != 13) return canonical ?? string.Empty;
        var d = canonical[3..];
        return $"0 ({d[..3]}) {d[3..6]} {d[6..8]} {d[8..]}";
    }

    /// <summary>Shows only the operator prefix and the last two digits.</summary>
    public static string Mask(string? canonical)
    {
        if (canonical is null || canonical.Length != 13) return "-";
        var d = canonical[3..];
        return $"0 ({d[..3]}) *** ** {d[8..]}";
    }
}
