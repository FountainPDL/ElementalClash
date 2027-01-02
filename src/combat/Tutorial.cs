using Godot;

/// The guided lesson in the training yard: one move at a time, with the button to press circled.
public class Tutorial
{
    /// Id is what completes the step; Button is what the HUD circles.
    public record Step(string Id, string Button, string Title, string Text, int Count = 1);

    public static readonly Step[] Steps =
    {
        new("move", "stick", "MOVE", "Drag the left stick to walk around the yard.", 12),
        new("hit", "atk", "COMBO", "Walk up to a dummy and tap the sword. Keep tapping to finish the string.", 6),
        new("charged", "heavy", "HEAVY ATTACK", "Hold the heavy button until it is full, then let go.", 2),
        new("dodge", "dodge", "DASH", "Dash out of the way. Dashing just as a blow lands slows time.", 2),
        new("dash", "atk", "DASH STRIKE", "Dash, then tap the sword straight away.", 2),
        new("pursuit", "jump", "LAUNCH AND CHASE", "Land a FULL heavy attack on a dummy, then jump while it is airborne.", 1),
        new("block", "block", "GUARD", "Hold the shield. Raising it at the last moment parries.", 1),
        new("skill", "skill", "ELEMENTAL SKILL", "Use your skill. It leaves your element on the target.", 2),
        new("switch", "portrait", "SWITCH", "Tap a teammate's name on the right to swap fighters.", 2),
        new("react", "skill", "REACTION", "Hit one dummy with Nerisse's skill, switch to Tavi, then hit it again.", 1),
        new("assist", "assist", "ASSIST", "Tap AID beside a teammate to call them in without switching.", 1),
        new("burst", "burst", "ULTIMATE", "When the big orb is full, unleash your burst.", 1),
        new("awaken", "awaken", "AWAKENING", "Tap the star to awaken and hit harder.", 1),
    };

    public int Index;
    public float Progress;
    public Step Current => Index < Steps.Length ? Steps[Index] : null;
    public bool Passed => pause > 0;
    readonly Battle battle;
    float pause;
    Vector3? last;

    public Tutorial(Battle b) => battle = b;

    public void Did(string id, float amount = 1)
    {
        if (pause > 0 || Current?.Id != id) return;
        Progress = Mathf.Min(Current.Count, Progress + amount);
        if (Progress < Current.Count) return;
        pause = 1f;
        battle.Say("WELL DONE", Colors.Gold);
        Audio.Play("react", 1.3f);
    }

    public void Skip()
    {
        if (Current == null || pause > 0) return;
        pause = .01f;
    }

    public void Update(float dt)
    {
        var at = battle.Active.Position;
        if (last is Vector3 p) Did("move", Mathf.Min(1, at.DistanceTo(p)));
        last = at;
        if (pause <= 0 || (pause -= dt) > 0) return;
        Index++;
        Progress = 0;
        if (Current != null) return;
        Save.Data.TutorialDone = true;
        Save.Write();
        battle.Say("TUTORIAL COMPLETE", Colors.Gold);
    }
}
