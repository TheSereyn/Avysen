namespace Avysen.EndToEnd.Tests.TestPages;

/// <summary>Counts the test embeds alive on a circuit, so a test can see each one disposed.</summary>
public sealed class MountedEmbeds
{
    public int Count { get; private set; }

    public event Action? Changed;

    public void Add()
    {
        Count++;
        Changed?.Invoke();
    }

    public void Remove()
    {
        Count--;
        Changed?.Invoke();
    }
}
