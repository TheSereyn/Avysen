using System.Security.Cryptography;
using System.Text;

namespace Avysen.Host.Security;

/// <summary>
/// Holds the one-time launch secret and the session token it is exchanged for. The secret can be
/// exchanged once; after that only the session cookie admits requests.
/// </summary>
public sealed class SessionGate
{
    /// <summary>The shortest launch secret the host accepts.</summary>
    public const int MinimumSecretLength = 32;

    private readonly Lock _lock = new();
    private readonly byte[] _sessionToken = RandomNumberGenerator.GetBytes(32);
    private byte[]? _launchSecret;

    public SessionGate(string? launchSecret)
    {
        if (launchSecret is null)
        {
            return;
        }

        if (launchSecret.Length < MinimumSecretLength)
        {
            throw new InvalidOperationException(
                $"The launch secret must be at least {MinimumSecretLength} characters long.");
        }

        _launchSecret = Encoding.UTF8.GetBytes(launchSecret);
    }

    /// <summary>The value of the session cookie.</summary>
    public string SessionToken => Convert.ToBase64String(_sessionToken).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Exchanges the launch secret for the session token. Succeeds at most once.</summary>
    public bool TryExchange(string? secret, out string sessionToken)
    {
        sessionToken = "";
        if (string.IsNullOrEmpty(secret))
        {
            return false;
        }

        lock (_lock)
        {
            if (_launchSecret is null
                || !CryptographicOperations.FixedTimeEquals(_launchSecret, Encoding.UTF8.GetBytes(secret)))
            {
                return false;
            }

            _launchSecret = null;
        }

        sessionToken = SessionToken;
        return true;
    }

    public bool IsSessionToken(string? value) =>
        value is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(SessionToken), Encoding.UTF8.GetBytes(value));
}
