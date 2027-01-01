/// How a team's health works.
public enum HealthRule
{
    /// Every fighter keeps their own bar.
    Separate,
    /// The whole team draws from one bar.
    Shared,
    /// One bar that starts with the leader and extends as allies join.
    Growing,
}

public class HealthPool { public float Hp, Max; }

/// One team in a fight.
public class Side
{
    public Fighter[] Team;
    public int ActiveIndex;
    public Fighter Active => Team[ActiveIndex];
    public HealthRule Rule;
    public HealthPool Pool;
    public float SwitchCd, Gauge, JoinTimer;
    /// How many of the team have entered the fight; only a growing bar starts below the full team.
    public int Joined;
    public int Hits;
    public float Taken;
    public bool Friendly;
}
