using System.Security.Cryptography;

namespace YemekDestek.Web.Services;

public record ServiceResult(bool Succeeded, string? Error = null)
{
    public static ServiceResult Ok() => new(true);
    public static ServiceResult Fail(string error) => new(false, error);
}

public record ServiceResult<T>(bool Succeeded, T? Value, string? Error = null)
{
    public static ServiceResult<T> Ok(T value) => new(true, value);
    public static ServiceResult<T> Fail(string error) => new(false, default, error);
}

public static class SecureCodes
{
    public const string QrPrefix = "YD1:";

    public static string NewPickupCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static string NewQrToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string NewTemporaryPassword()
    {
        // Avoids look-alike characters because staff read it out to people at the counter.
        const string letters = "abcdefghjkmnpqrstuvwxyz";
        const string digits = "23456789";
        Span<char> chars = stackalloc char[10];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = i < 6 ? letters[RandomNumberGenerator.GetInt32(letters.Length)] : digits[RandomNumberGenerator.GetInt32(digits.Length)];
        return new string(chars);
    }

    /// <summary>Accepts the raw QR payload or a bare token and returns the token, or null if malformed.</summary>
    public static string? ParseQrPayload(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return null;
        var value = payload.Trim();
        if (value.StartsWith(QrPrefix, StringComparison.Ordinal)) value = value[QrPrefix.Length..];
        return value.Length == 32 && value.All(Uri.IsHexDigit) ? value.ToUpperInvariant() : null;
    }
}
