using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Bagdar.Infrastructure.Channels;

/// <summary>
/// Секреты каналов (CH-11.10): токены ботов шифруются Data Protection перед записью в базу
/// и расшифровываются только для запроса к каналу. Наружу — ни в API, ни в журнал — не попадают.
/// </summary>
public sealed class ChannelSecrets(IDataProtectionProvider provider)
{
    private readonly IDataProtector _tokens = provider.CreateProtector("Bagdar.ChannelAccount.Token.v1");

    public string Protect(string token) => _tokens.Protect(token);

    /// <summary>Расшифровать токен. Null — если ключ шифрования потерян или запись повреждена: канал нужно подключить заново.</summary>
    public string? Unprotect(string? encrypted)
    {
        if (string.IsNullOrEmpty(encrypted))
        {
            return null;
        }

        try
        {
            return _tokens.Unprotect(encrypted);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Случайный секрет для адреса вебхука: 32 байта в base64url.</summary>
    public static string NewWebhookSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>SHA-256 секрета в hex: по нему вебхук находит канал, а сам секрет в базе не лежит.</summary>
    public static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
