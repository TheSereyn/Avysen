using Avysen.Host.Security;

namespace Avysen.Host.Tests.Security;

public class SessionGateTests
{
    private const string Secret = "0123456789abcdef0123456789abcdef-synthetic";

    [Test]
    public async Task Exchanges_the_secret_only_once()
    {
        var gate = new SessionGate(Secret);

        await Assert.That(gate.TryExchange(Secret, out var token)).IsTrue();
        await Assert.That(gate.IsSessionToken(token)).IsTrue();
        await Assert.That(gate.TryExchange(Secret, out _)).IsFalse();
    }

    [Test]
    public async Task Without_a_secret_nothing_can_be_exchanged()
    {
        var gate = new SessionGate(null);

        await Assert.That(gate.TryExchange("", out _)).IsFalse();
        await Assert.That(gate.TryExchange(Secret, out _)).IsFalse();
    }

    [Test]
    public async Task Rejects_a_short_secret()
    {
        await Assert.That(() => new SessionGate("too-short")).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Each_host_has_its_own_session_token()
    {
        var first = new SessionGate(Secret);
        var second = new SessionGate(Secret);

        await Assert.That(first.SessionToken).IsNotEqualTo(second.SessionToken);
        await Assert.That(first.SessionToken.Length).IsGreaterThanOrEqualTo(43);
        await Assert.That(second.IsSessionToken(first.SessionToken)).IsFalse();
    }
}
