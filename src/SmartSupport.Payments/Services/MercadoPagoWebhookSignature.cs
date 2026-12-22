using System.Security.Cryptography;
using System.Text;

namespace SmartSupport.Payments.Services;

public static class MercadoPagoWebhookSignature
{
    public static bool IsValid(string? signature, string? requestId, string? dataId, string? secret)
    {
        if (string.IsNullOrWhiteSpace(signature)
            || string.IsNullOrWhiteSpace(requestId)
            || string.IsNullOrWhiteSpace(dataId)
            || string.IsNullOrWhiteSpace(secret))
            return false;

        string? timestamp = null;
        string? receivedHash = null;
        foreach (var part in signature.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0)
                continue;

            var key = part[..separator];
            var value = part[(separator + 1)..];
            if (key == "ts") timestamp = value;
            if (key == "v1") receivedHash = value;
        }

        if (timestamp is null || receivedHash is null)
            return false;

        var manifest = $"id:{dataId.ToLowerInvariant()};request-id:{requestId};ts:{timestamp};";
        var expectedHash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest));
        byte[] suppliedHash;
        try
        {
            suppliedHash = Convert.FromHexString(receivedHash);
        }
        catch (FormatException)
        {
            return false;
        }

        return suppliedHash.Length == expectedHash.Length
            && CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash);
    }
}
