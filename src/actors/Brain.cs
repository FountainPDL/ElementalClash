using Godot;

/// Plays a rival fighter the way a second player would: it walks, strings combos, guards, dashes,
/// spends skill, ultimate and awakening, calls assists and swaps characters. Skill 0 is easy, 2 is hard.
public class Brain
{
    public Vector3 Move;
    public bool Block;
    readonly Battle battle;
    readonly Side side;
    readonly int skill;
    float think, attackGap, blockT, reactT = -1, strafe = 1, strafeT, heavyT = -1, calm = 2.5f, switchT = 6;
    int seen;
    Fighter watched;

    public Brain(Battle b, Side s, int level) { battle = b; side = s; skill = Mathf.Clamp(level, 0, 2); }

    static float Roll => GD.Randf();
    float Pick(float easy, float normal, float hard) => skill == 0 ? easy : skill == 1 ? normal : hard;

    public void Think(float dt)
    {
        var me = side.Active;
        Move = Vector3.Zero;
        var foe = side.Friendly ? battle.Theirs.Active : battle.Active;
        if (battle.Over || battle.Clashing || me.Dead || foe.Dead) { Block = false; return; }
        think -= dt; attackGap -= dt; blockT -= dt; strafeT -= dt; calm -= dt; switchT -= dt;
        Block = blockT > 0;
        var to = foe.Position - me.Position; to.Y = 0;
        float dist = to.Length();
        var dir = dist > .01f ? to / dist : me.Facing;

        Defend(me, foe, dist, dt);

        // A heavy attack is held for a beat, then released.
        if (heavyT >= 0)
        {
            if ((heavyT -= dt) < 0) me.Charge(false);
            else { me.Face(dir); return; }
        }
        if (calm > 0) { me.Face(dir); return; }
        if (me.Rooted > 0 || me.Stun > 0) { if (think <= 0) { think = .4f; if (Roll < Pick(.1f, .35f, .6f)) me.Dodge(); } return; }

        bool close = dist < me.Reach + .6f;
        if (strafeT <= 0) { strafeT = .6f + Roll * 1.2f; strafe = Roll < .5f ? -1 : 1; }
        if (!Block && !me.Busy)
        {
            if (!close) Move = (dir + dir.Cross(Vector3.Up) * strafe * (dist < 7 ? .45f : 0)).Normalized();
            else if (attackGap > 0) Move = dir.Cross(Vector3.Up) * strafe * .6f;
            if (Move.LengthSquared() < .01f) me.Face(dir);
        }

        // Keep a string going while in range.
        if (close && attackGap <= 0 && !Block)
        {
            me.Face(dir);
            if (foe.Blocking && Roll < Pick(.05f, .25f, .65f) && !me.Busy) { me.Charge(true); heavyT = .55f; attackGap = 1.2f; return; }
            me.Press();
            attackGap = Pick(.55f, .25f, .14f);
            // Step back between strings so there is room to answer.
            if (Roll < Pick(.45f, .22f, .08f)) attackGap = Pick(2.2f, 1.3f, .6f);
        }

        if (think > 0) return;
        think = Pick(1.3f, .7f, .28f);
        Specials(me, foe, dist, dir);
    }

    /// Answers each enemy attack at most once, after a human-sized delay.
    void Defend(Fighter me, Fighter foe, float dist, float dt)
    {
        if (watched != foe) { watched = foe; seen = foe.ActionId; }
        if (foe.ActionId != seen)
        {
            seen = foe.ActionId;
            if (dist < foe.Reach + 4.5f && Roll < Pick(.08f, .3f, .7f)) reactT = Pick(.3f, .16f, .05f);
        }
        if (reactT < 0 || (reactT -= dt) >= 0) return;
        reactT = -1;
        if (me.Stun > 0 || me.Frozen > 0) return;
        if (dist < 4 && me.Stamina > 30 && Roll < .6f && !me.Busy) { blockT = .35f + Roll * .35f; Block = true; }
        else me.Dodge();
    }

    void Specials(Fighter me, Fighter foe, float dist, Vector3 dir)
    {
        float eager = Pick(.1f, .3f, .75f);
        float health = me.Hp / me.MaxHp;
        if (me.Awaken >= 100 && !me.Awakened && (health < .7f || Roll < .2f)) { me.Awakening(); return; }
        if (me.Energy >= 100 && dist < 11 && Roll < eager) { me.Burst(); attackGap = 1.5f; return; }
        if (battle.TeamReady(side) && dist < 12 && Roll < eager * .6f) { battle.TeamTechnique(side); return; }
        if (me.SkillCd <= 0 && dist < 10 && dist > 1.5f && Roll < eager) { me.Face(dir); me.Skill(); attackGap = .6f; return; }
        if (dist > 6 && Roll < eager * .25f) { me.Dodge(); return; }
        if (Roll < .05f) me.Hop();
        if (side.Team.Length < 2) return;
        if (Roll < eager * .3f)
            for (int i = 0; i < side.Team.Length; i++)
                if (battle.CanAssist(side, i) && dist < 12) { battle.Assist(side, i); return; }
        if (switchT > 0 || me.Busy) return;
        // Pull a hurt fighter out; with a shared bar, swap only to vary the element.
        bool hurt = side.Pool == null && health < .35f;
        if (!hurt && Roll > .18f) return;
        for (int n = 1; n < side.Team.Length; n++)
        {
            int i = (side.ActiveIndex + n) % side.Team.Length;
            if (!battle.CanSwitch(side, i) || side.Pool == null && side.Team[i].Hp / side.Team[i].MaxHp <= health) continue;
            battle.Switch(side, i);
            switchT = Pick(12, 9, 6);
            return;
        }
    }
}
