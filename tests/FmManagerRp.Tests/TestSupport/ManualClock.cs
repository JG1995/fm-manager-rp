using System;

namespace FmManagerRp.Tests.TestSupport;

/// <summary>A clock a test moves by hand, so timing rules are checked without waiting.</summary>
internal sealed class ManualClock
{
    private TimeSpan _now;

    public TimeSpan Read() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
