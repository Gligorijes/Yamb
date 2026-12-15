using System.Security.Cryptography;
using System.Text;

namespace Yamb.Presentation.Wpf.Lan;

/// <summary>
/// Binds an optional LAN PIN to the host's ephemeral TLS certificate. The host
/// sends HMAC-SHA256(PIN, SHA256(certificate)) in Welcome; a client that knows
/// the PIN verifies it against the certificate actually presented during TLS,
/// which defeats a man-in-the-middle that does not know the PIN.
/// </summary>
internal static class LanCertificateAuth
{
    public static string CertificateCode(byte[]? rawCertificate)
    {
        if (rawCertificate is null || rawCertificate.Length == 0) return string.Empty;
        byte[] hash = SHA256.HashData(rawCertificate);
        return $"{hash[0]:X2}{hash[1]:X2}-{hash[2]:X2}{hash[3]:X2}";
    }

    public static string ComputeTag(byte[]? rawCertificate, string? pin)
    {
        if (rawCertificate is null || rawCertificate.Length == 0 || string.IsNullOrEmpty(pin))
            return string.Empty;

        byte[] certHash = SHA256.HashData(rawCertificate);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(pin));
        return Convert.ToHexString(hmac.ComputeHash(certHash)).ToLowerInvariant();
    }

    public static bool Verify(byte[]? rawCertificate, string? pin, string? tag)
    {
        if (string.IsNullOrEmpty(pin)) return true;
        string expected = ComputeTag(rawCertificate, pin);
        if (expected.Length == 0 || string.IsNullOrWhiteSpace(tag)) return false;

        byte[] left = Encoding.UTF8.GetBytes(expected);
        byte[] right = Encoding.UTF8.GetBytes(tag.Trim().ToLowerInvariant());
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }
}
