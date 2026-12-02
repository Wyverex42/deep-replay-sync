/// <summary>One app as the controller last saw it. Immutable, so a UI thread can read it.</summary>
sealed record AppSnapshot(
    string Label,
    bool Connected,
    bool Responding,
    ReplayReading? Reading,
    DateTime? DisplayedMinute,
    DateTime Estimate,
    bool Anchored,
    double Rate,
    bool RateMeasured,
    bool ToTheSecond);

/// <summary>
/// Everything a front end shows. Ahead and AheadBound are replay seconds, positive when Deepchart is ahead of Deepdom:
/// the best guess and the worst case. Either is null while it is not known.
/// SpeedTarget: a speed change in progress. Overtaking: slowing to x1, Deepdom passes the held Deepchart first.
/// FastForward: both play faster than x1 and Deepchart is kept within FastBand / 2 of Deepdom (FastAhead), not behind.
/// ChartBoost: Deepchart plays at x2 to x16, by the gap (or is being set back to x1), to catch up with Deepdom at x1.
/// DomSecondsWaiting: Deepdom's axis is read, but its seconds count only from its next minute change.
/// HoldReason: why the sync keeps Deepchart paused now, null while it plays or the sync is off.
/// DomMinuteOnly: why Deepdom's time comes from its minute display only, null while its axis gives the seconds.
/// </summary>
sealed record SyncSnapshot(
    AppSnapshot Chart,
    AppSnapshot Dom,
    bool SyncOn,
    bool ChartHeld,
    bool DomUnconfirmed,
    bool ChartReset,
    bool DomSecondsWaiting,
    double? Ahead,
    double? AheadBound,
    int Pauses,
    double HeldSeconds,
    double? WorstAhead,
    int Violations,
    string? Activity,
    int? SpeedTarget,
    bool Overtaking,
    bool FastForward,
    double? FastAhead,
    double FastBand,
    bool DomChartStuck,
    bool ChartBoost,
    string? HoldReason,
    string? DomMinuteOnly);
