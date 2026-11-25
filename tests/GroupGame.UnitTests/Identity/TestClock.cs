using GroupGame.Application.Abstractions;

namespace GroupGame.UnitTests.Identity;

/// <summary>Deterministic clock for unit tests.</summary>
public sealed class TestClock : IClock
{
    public TestClock(DateTimeOffset? now = null) =>
        UtcNow = now ?? new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow { get; set; }

    public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
}
