using System.Security.Cryptography;
using System.Text;

namespace DataDock.Services;

/// <summary>
/// RFC 6238 TOTP implementation (HMAC-SHA1, 30-second window, 6-digit codes).
/// Validates ±1 time step to allow for minor clock skew.
/// </summary>
public static class TotpHelper
{
    private const int Window = 1;    // allow ±1 step

    /// <summary>Verifies a user-supplied code against the given Base-32 secret.</summary>
    public static bool Verify(string base32Secret, string code, int period = 30, int digits = 6)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code))
            return false;

        byte[] key;
        try { key = Base32Decode(base32Secret.Trim().ToUpperInvariant()); }
        catch { return false; }

        long currentStep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / period;

        for (int delta = -Window; delta <= Window; delta++)
        {
            if (GenerateCode(key, currentStep + delta, digits) == code.Trim())
                return true;
        }
        return false;
    }

    /// <summary>
    /// Generates the current TOTP code – useful for testing / QR provisioning.
    /// </summary>
    public static string Generate(string base32Secret, int period = 30, int digits = 6)
    {
        var key = Base32Decode(base32Secret.Trim().ToUpperInvariant());
        long timeStep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / period;
        return GenerateCode(key, timeStep, digits);
    }

    // ── internals ─────────────────────────────────────────────────────────────

    private static string GenerateCode(byte[] key, long timeStep, int digits)
    {
        // Counter as big-endian 8-byte array
        byte[] counter = BitConverter.GetBytes(timeStep);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);

        using var hmac = new HMACSHA1(key);
        byte[] hash = hmac.ComputeHash(counter);

        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24)
                   | ((hash[offset + 1] & 0xFF) << 16)
                   | ((hash[offset + 2] & 0xFF) << 8)
                   | (hash[offset + 3] & 0xFF);

        int otp = binary % (int)Math.Pow(10, digits);
        return otp.ToString($"D{digits}");
    }

    /// <summary>Decodes a Base-32 string (RFC 4648, no padding required).</summary>
    private static byte[] Base32Decode(string s)
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        s = s.TrimEnd('=');

        var bits = new StringBuilder();
        foreach (char c in s)
        {
            int idx = Alphabet.IndexOf(c);
            if (idx < 0) throw new FormatException($"Invalid Base-32 character: {c}");
            bits.Append(Convert.ToString(idx, 2).PadLeft(5, '0'));
        }

        int byteCount = bits.Length / 8;
        var result = new byte[byteCount];
        for (int i = 0; i < byteCount; i++)
            result[i] = Convert.ToByte(bits.ToString(i * 8, 8), 2);

        return result;
    }
}
