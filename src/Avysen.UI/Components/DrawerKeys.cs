namespace Avysen.UI.Components;

/// <summary>
/// Given by a <see cref="Page"/> to the navigation in its drawer, so that something in it that has used Escape, such as
/// a field that clears, can say so and the drawer stays open. One Escape does one thing.
/// </summary>
public sealed class DrawerKeys
{
    /// <summary>Whether Escape has been used since the drawer last heard a key.</summary>
    public bool EscapeUsed { get; private set; }

    /// <summary>
    /// Call from a key handler when Escape has done something of its own. The drawer hears the same key straight
    /// afterwards, and leaves it alone.
    /// </summary>
    public void UseEscape() => EscapeUsed = true;

    /// <summary>For the drawer, as it hears a key: whether Escape was used for it, which is claimed once.</summary>
    internal bool TakeEscapeUsed()
    {
        var used = EscapeUsed;
        EscapeUsed = false;
        return used;
    }
}
