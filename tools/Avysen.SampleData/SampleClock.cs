namespace Avysen.SampleData;

/// <summary>
/// A clock the generator moves through the history it writes, so creation, update and completion
/// times spread over months as they would in real use. The zone is the system's, as in the app.
/// </summary>
internal sealed class SampleClock(DateTimeOffset start, TimeZoneInfo zone) : TimeProvider
{
    private DateTimeOffset _now = start.ToUniversalTime();

    public override TimeZoneInfo LocalTimeZone => zone;

    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>
    /// Moves the clock to <paramref name="instant"/>, or a millisecond on if that is not later, so
    /// each step happens strictly after the one before it.
    /// </summary>
    public void MoveTo(DateTimeOffset instant)
    {
        var next = _now.AddMilliseconds(1);
        _now = instant > next ? instant.ToUniversalTime() : next;
    }
}
