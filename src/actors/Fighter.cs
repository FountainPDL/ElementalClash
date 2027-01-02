using Godot;

public partial class Fighter : Actor
{
    public FighterDef Def;
    public int Index;
    public Rig Rig, Puppet;
    public Side Side;
    /// Null for the fighter under your thumbs; set for a computer-controlled rival.
    public Brain Brain;
    public int Level = 1;
    /// Versus fights give both sides a deeper health bar; difficulty scales a rival's damage.
    public float HpScale = 1, DamageScale = 1;
    /// Counts attacks started, so an opponent can react once to each.
    public int ActionId { get; private set; }
    float hp = 100, maxHp = 100;
    int ultimateId;
    public override float Hp { get => Side?.Pool?.Hp ?? hp; set { if (Side?.Pool != null) Side.Pool.Hp = value; else hp = value; } }
    public override float MaxHp { get => Side?.Pool?.Max ?? maxHp; set { if (Side?.Pool != null) Side.Pool.Max = value; else maxHp = value; } }
    public float Reach => Def.Combo[0].Reach;
    /// This fighter's own health, whether or not a team bar is standing in for it.
    public float OwnMaxHp => maxHp;
    public float Energy, Awaken, AwakenTime, SkillCd, AssistCd, DodgeCd, Shield, Invulnerable;
    float actionT, actionEnd, hitAt, comboReset, dodgeT, sinceDodge = 9, charge, empowered;
    float dashWindow, chaseTime;
    Actor chase;
    /// A foe you launched is still in the air: jump to follow it.
    public bool CanPursue => chaseTime > 0 && IsInstanceValid(chase) && !chase.Dead && chase.Airborne;
    int combo;
    Hit current;
    bool hitDone, charging, airAttack;
    Vector3 dodgeDir;

    /// Guard stamina: drains while blocking hits, and breaking it leaves the fighter open.
    public float Stamina = 100;
    public bool Blocking;
    float blockT;
    public bool Awakened => AwakenTime > 0;
    public bool Busy => current != null;
    public float Power => (1 + (Level - 1) * .03f) * DamageScale * (Awakened ? Def.AwakenDamage : 1) * (empowered > 0 ? 1.3f : 1);

    public override void _Ready()
    {
        maxHp = hp = Def.Hp * (1 + (Level - 1) * .03f) * HpScale;
        Element = Def.Element;
        Weight = Def.Bulk;
        Collider(.42f * Def.Bulk, 1.85f * Def.Height);
        AddChild(Rig = MakeRig());
        // A red ring marks the rival, even in a mirror match.
        if (!Friendly)
            AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = .62f, OuterRadius = .7f, Rings = 32, RingSegments = 4 }, MaterialOverride = Vfx.Glow(new Color(1, .22f, .16f, .9f)), Position = Vector3.Up * .05f });
    }

    string Model => Def.Element.ToString().ToLowerInvariant();

    public Rig MakeRig()
    {
        var rig = Rig.Build(Model, Def.Color);
        rig.Scale = Vector3.One * Def.Height;
        return rig;
    }

    public void Bench(bool benched)
    {
        Visible = !benched;
        ProcessMode = benched ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        CollisionLayer = benched ? 0u : Friendly ? 2u : 4u;
        if (benched) { Blocking = false; current = null; charging = false; dodgeT = 0; Frozen = Rooted = Slowed = Burning = Stun = 0; Rig?.CancelAttack(); }
    }

    public void Cooldowns(float dt)
    {
        SkillCd -= dt; AssistCd -= dt; dashWindow -= dt; chaseTime -= dt;
        if (AwakenTime > 0 && (AwakenTime -= dt) <= 0) Rig.Aura(null);
    }

    public void Heal(float v)
    {
        if (Dead) return;
        Hp = Mathf.Min(MaxHp, Hp + v);
        if (Visible) B.Vfx.Number(Center + Vector3.Up, "+" + Mathf.RoundToInt(v), new Color("70ff90"));
    }

    public void Xp(int v) { if (Friendly && B.Mode != Mode.Training) Save.Data.Xp[Index] += v; }

    // ---------- defence ----------
    protected override bool Evade(in Dmg d)
    {
        if (Invulnerable > 0) return true;
        if (Blocking && blockT < .18f && Frontal(d.From))
        {
            // Parry: a block raised on the beat turns the hit away and staggers the attacker.
            Invulnerable = .3f;
            Energy = Mathf.Min(100, Energy + 14);
            Stamina = Mathf.Min(100, Stamina + 20);
            B.Say("PARRY", Colors.White);
            B.Vfx.Dome(Center, Colors.White, 1.8f, .3f);
            B.Vfx.Sparks(Center + Facing * .7f, Colors.White);
            if (Friendly) B.Slow(.3f, .35f);
            Audio.Play("parry");
            if (d.Source != null && !d.Source.Dead && d.Source.Position.DistanceTo(Position) < 6)
                d.Source.TakeHit(new Dmg { Amount = 8 * Power, Element = Def.Element, From = Position, Poise = 45, Knock = 8, Source = this, NoReact = true });
            return true;
        }
        if (dodgeT <= 0) return false;
        if (sinceDodge < .2f && empowered <= 0)
        {
            empowered = 3;
            Energy = Mathf.Min(100, Energy + 12);
            if (Friendly) { B.Say("PERFECT DODGE", Def.Color); B.Slow(.35f, .5f); }
            Audio.Play("react", 1.2f);
            // Water, Light and Darkness counter instead of just evading.
            if (d.Source != null && !d.Source.Dead && Def.Element is Element.Water or Element.Light or Element.Darkness)
            {
                B.Vfx.Line(Center, d.Source.Center, .2f, Def.Color, .3f);
                d.Source.TakeHit(new Dmg { Amount = 30 * Power, Element = Def.Element, From = Position, Poise = 40, Knock = 5, Source = this });
            }
        }
        return true;
    }

    bool Frontal(Vector3 from)
    {
        var to = from - Position; to.Y = 0;
        return to.LengthSquared() < .5f || Facing.Dot(to.Normalized()) > -.25f;
    }

    protected override void Filter(ref Dmg d)
    {
        if (!Blocking || !Frontal(d.From)) return;
        Stamina -= d.Amount * (d.Heavy ? 1.6f : 1.2f) / Def.Bulk;
        B.Vfx.Sparks(Center + Facing * .7f, Def.Color.Lightened(.5f));
        B.Vfx.Shockwave(Position + Facing * .5f, 1.4f, Def.Color);
        Audio.Play("block");
        if (Stamina <= 0)
        {
            Stamina = 35; Blocking = false; Stun = 1.2f;
            B.Say("GUARD BREAK", Colors.OrangeRed);
            B.Camera.Kick(.35f);
            Audio.Play("break");
            return;
        }
        d.Amount *= .15f; d.Knock *= .4f; d.Launch = 0; d.Poise = 0; d.Freeze = d.Root = d.Slow = d.Burn = 0;
        d.Heavy = false; d.NoReact = true;
    }

    float GuardBase(in Dmg d)
    {
        float m = 1 - (Def.Element == Element.Metal ? .15f : 0);
        if (Awakened) m *= 1 - Def.AwakenArmor;
        if (Shield > 0)
        {
            float soak = Mathf.Min(Shield, d.Amount * m);
            Shield -= soak;
            return (d.Amount * m - soak) / Mathf.Max(1, d.Amount);
        }
        return m;
    }

    protected override float Guard(in Dmg d) => GuardBase(d) * (Friendly ? Balance.Incoming : 1);

    protected override void Hurt(in Dmg d, float amount)
    {
        Audio.Play("hurt");
        if (d.Heavy) Rig.Hurt();
        Awaken = Mathf.Min(100, Awaken + amount * .5f);
        // Rivals recover sooner so that your strings connect.
        Invulnerable = Friendly ? .25f : .08f;
        Side.Taken += amount;
        bool armoured = Def.Bulk > 1.2f || Awakened;
        if (d.Heavy && !armoured) { current = null; charging = false; Rig.CancelAttack(); Stun = .35f; }
        if (d.Heavy) B.Camera.Kick(.3f);
        Broken = 0; Poise = 0;
    }

    protected override void Die() { Visible = false; CollisionLayer = 0; Rig.Aura(null); B.FighterDown(this); }

    // ---------- commands ----------
    public void Press()
    {
        if (B.Clashing) { if (Friendly) B.ClashTap(); return; }
        if (Disabled || Dead || Blocking) return;
        // A press during a dash, or just after it, turns the dash into a strike.
        if (dashWindow > 0 && !Airborne) { DashStrike(); return; }
        if (dodgeT > 0) return;
        if (current != null || lockT > .1f) { buffered = true; return; }
        Attack();
    }

    bool buffered;
    float lockT, homing;
    bool dodgeQueued;
    static float Rand(float a, float b) => (float)GD.RandRange(a, b);

    /// Where the controller wants to walk, in world space.
    Vector3 Wish
    {
        get
        {
            if (Brain != null) return Brain.Move;
            var s = B.Game.Hud.Stick;
            return new Vector3(s.X, 0, s.Y).Rotated(Vector3.Up, B.Camera.Yaw);
        }
    }

    Actor Aim(float range)
    {
        var wish = Wish;
        Vector3? prefer = wish.Length() > .3f ? wish.Normalized() : Facing;
        var e = B.Nearest(Position, range, prefer, Friendly);
        if (e != null) Face(e.Position - Position);
        return e;
    }

    void Attack()
    {
        buffered = false;
        Aim(7);
        if (Airborne)
        {
            airAttack = true;
            Begin(new Hit(Swing.Overhead, Def.Combo[0].Damage * 2, Def.Combo[0].Reach + .4f, -.3f, .08f, .25f, 3, 5, 0, 20));
            VelY = -16;
            return;
        }
        if (comboReset <= 0) combo = 0;
        var h = Def.Combo[combo];
        combo = (combo + 1) % Def.Combo.Length;
        comboReset = 1f;
        Begin(h);
    }

    void DashStrike()
    {
        dashWindow = 0; dodgeT = 0; buffered = false; combo = 0;
        Aim(8);
        var first = Def.Combo[0];
        Knock = Facing * 16;
        Begin(new Hit(Swing.Thrust, first.Damage * 1.8f, first.Reach + .6f, .3f, .1f, .3f, 4, 7, 0, 22));
        B.Vfx.Shockwave(Position, 2, Def.Color);
        B.Did(this, "dash");
    }

    void Pursue()
    {
        var t = chase;
        chaseTime = 0;
        var to = t.Position - Position; to.Y = 0;
        var dir = to.LengthSquared() > .01f ? to.Normalized() : Facing;
        var start = Center;
        Position = new Vector3(t.Position.X, Mathf.Max(1.2f, t.Position.Y), t.Position.Z) - dir * (t.Radius + 1);
        Face(dir);
        current = null; charging = false; lockT = 0; dodgeT = 0;
        Jump(6); t.Jump(7);
        Invulnerable = .4f;
        B.Vfx.Line(start, Center, .18f, Def.Color, .25f);
        B.Say("PURSUIT", Def.Color);
        Audio.Play("dodge", 1.4f);
        B.Did(this, "pursuit");
    }

    void Begin(Hit h)
    {
        float speed = Awakened ? Def.AwakenSpeed : 1;
        current = h;
        ActionId++;
        // Close a short gap automatically so swings connect instead of whiffing just out of range.
        var mark = B.Nearest(Position, h.Reach + 3.2f, null, Friendly);
        float gap = mark == null ? 0 : new Vector2(mark.Position.X - Position.X, mark.Position.Z - Position.Z).Length() - mark.Radius - h.Reach * .6f;
        homing = gap > 0 ? Mathf.Min(16, gap / Mathf.Max(.08f, h.Startup)) : 0;
        actionT = 0; hitAt = h.Startup / speed; actionEnd = hitAt + h.Recover / speed; hitDone = false;
        Rig.Attack(h.Swing, hitAt, h.Recover / speed);
        Audio.Play("swing", h.Damage > 25 ? .7f : 1.1f);
    }

    void Land(Hit h)
    {
        var c = Def.Color;
        bool heavy = h.Damage >= 22;
        float reach = h.Reach * (Awakened && Def.Element is Element.Wind or Element.Darkness ? 1.35f : 1);
        var d = new Dmg { Amount = h.Damage * Power, Element = Def.Element, From = Position, Knock = h.Knock, Launch = h.Launch, Poise = h.Poise, Heavy = heavy, Source = this };
        if (Awakened && Def.Element == Element.Fire) d.Burn = 3;
        if (Awakened && Def.Element == Element.Ice) { d.Slow = 3; if (heavy) d.Freeze = 1.5f; }
        if (airAttack) { d.Heavy = heavy = true; }
        int n = B.Area(Position, reach, d, Friendly, Facing, h.Arc);
        B.Vfx.Slash(Center, Rotation.Y, reach, new Color(c.Lightened(.2f), .85f), h.Swing switch { Swing.Overhead => 1.4f, Swing.Left => -.35f, Swing.Right => .35f, _ => 0 });
        if (h.Arc <= -1) B.Vfx.Shockwave(Position, reach, c);
        if (Def.Element == Element.Ice && h.Swing == Swing.Spin) Spikes(reach * .8f, 8);
        if (n == 0) return;
        for (int i = 0; i < n; i++) B.CountHit(Side);
        B.Did(this, "hit");
        if (h.Launch > 0 && B.Nearest(Position, reach + 2, Facing, Friendly) is { Boss: false, Weight: < 2.5f } up) { chase = up; chaseTime = 1.2f; }
        Energy = Mathf.Min(100, Energy + 4 + n * 2);
        Awaken = Mathf.Min(100, Awaken + 2 + n);
        HitStop = heavy ? .08f : .035f;
        if (heavy) B.Camera.Kick(.22f);
        if (Awakened)
            switch (Def.Element)
            {
                case Element.Water: Heal(2 * n); break;
                case Element.Darkness: Heal(1.5f * n); break;
                case Element.Nature: Heal(n); break;
                case Element.Lightning:
                    var t = B.Nearest(Position, 9, null, Friendly);
                    if (t != null) { B.Vfx.Bolt(Center, t.Center, c); t.TakeHit(new Dmg { Amount = 4 * Power, Element = Def.Element, From = Position, NoReact = true }); }
                    break;
                case Element.Earth when heavy: B.Vfx.Shockwave(Position, 5, c); B.Area(Position, 5, new Dmg { Amount = 14, Element = Def.Element, From = Position, Knock = 6, NoReact = true }, Friendly); break;
                case Element.Light when heavy: B.Shoot(Center, Facing, 22, .7f, new Dmg { Amount = 18 * Power, Element = Def.Element, Source = this }, Friendly, true); break;
                case Element.Metal: B.Pull(Position + Facing * 2, 5, Friendly, 6); break;
                case Element.Void: B.Pull(Position + Facing * 2.5f, 7, Friendly, 8); break;
            }
    }

    public void Charge(bool held)
    {
        if (Dead || Disabled) { charging = false; return; }
        if (held && current == null && dodgeT <= 0 && !Blocking) { charging = true; charge = 0; }
        else if (!held && charging)
        {
            charging = false;
            Aim(9);
            var h = Def.Charged;
            float k = Mathf.Clamp(charge / .7f, .35f, 1);
            if (Def.Element == Element.Lightning) B.Vfx.Bolt(Center, Center + Facing * 6, Def.Color);
            // A full charge launches, which opens the way for a chase.
            Begin(h with { Damage = h.Damage * (.5f + .6f * k), Poise = h.Poise * k, Launch = k >= 1 ? Mathf.Max(h.Launch, 10) : h.Launch });
            B.Did(this, "charged");
        }
    }

    public void Dodge()
    {
        if (Dead || Frozen > 0) return;
        if (DodgeCd > 0) { if (DodgeCd < .22f) dodgeQueued = true; return; }
        if (Stun > 0 || Rooted > 0)
        {
            // Escape: spend energy to substitute out of a hold.
            if (Energy < 25) { if (Friendly) B.Say("Need 25 energy to escape", Colors.Gray); return; }
            Energy -= 25; Stun = 0; Rooted = 0;
            B.Vfx.Pillar(Position, .8f, 2.5f, Def.Color);
            B.Say("ESCAPE", Def.Color);
        }
        var wish = Wish;
        dodgeDir = wish.Length() > .2f ? wish.Normalized() : Facing;
        Face(dodgeDir);
        current = null; charging = false; buffered = false; lockT = 0; Blocking = false; dodgeQueued = false;
        Rig.CancelAttack();
        dodgeT = .3f; DodgeCd = .65f; sinceDodge = 0; dashWindow = .5f;
        B.Did(this, "dodge");
        Audio.Play("dodge");
    }

    public void Hop()
    {
        if (Disabled || Dead) return;
        if (CanPursue) Pursue();
        else if (!Airborne) { Jump(10); Audio.Play("jump"); }
    }

    public void Awakening()
    {
        if (Dead || Awaken < 100 || Awakened) return;
        Awaken = 0; AwakenTime = 14;
        Stun = Frozen = Rooted = 0;
        Invulnerable = 1;
        Rig.Aura(Def.Color, Model);
        B.Announce(Def.Awaken, this, 1.2f);
        B.Vfx.Pillar(Position, 1.6f, 7, Def.Color, .8f);
        B.Vfx.Shockwave(Position, 6, Def.Color);
        B.Area(Position, 4, new Dmg { Amount = 10, Element = Def.Element, From = Position, Knock = 10, NoReact = true }, Friendly);
        if (Friendly) { B.Camera.Orbit(Position, 1f); if (Save.Data.Cinematics) B.Slow(.3f, .8f); }
        Audio.Play("awaken");
        B.Did(this, "awaken");
    }

    public void SwitchIn()
    {
        Invulnerable = .5f;
        var e = Aim(6);
        Rig.Attack(Swing.Spin, .12f, .25f);
        B.After(.12f, () =>
        {
            if (Dead) return;
            B.Vfx.Shockwave(Position, 3, Def.Color);
            B.Area(Position, 3, new Dmg { Amount = 14 * Power, Element = Def.Element, From = Position, Knock = 4, Poise = 15, Source = this }, Friendly);
        });
    }

    void Spikes(float radius, int count)
    {
        for (int i = 0; i < count; i++)
            B.Vfx.Burst(Vfx.Shard, Position + new Vector3(0, .5f, radius).Rotated(Vector3.Up, i * Mathf.Tau / count), new Color(Def.Color, .9f), .2f, 1.1f, .45f);
    }

    Dmg Make(float amount, float poise = 25, float knock = 4) => new() { Amount = amount * Power, Element = Def.Element, From = Position, Poise = poise, Knock = knock, Source = this };

    public void Skill()
    {
        if (Disabled || Dead || SkillCd > 0 || dodgeT > 0) return;
        var e = Aim(14);
        var at = e?.Position ?? Position + Facing * 6;
        at.Y = 0;
        var c = Def.Color;
        SkillCd = Def.SkillCd * (Awakened ? .7f : 1);
        ActionId++;
        B.Did(this, "skill");
        current = null; charging = false; buffered = false;
        if (e != null) Face(at - Position);
        // Dashing techniques release at once; the rest wait for the animation's release pose.
        float release = Def.Element is Element.Fire or Element.Lightning or Element.Darkness ? .05f : .15f;
        Rig.Perform("skill", release, .55f);
        lockT = .34f;
        B.Vfx.Sigil(Position, c, 1.4f, .5f);
        Audio.Play("skill_" + Def.Element.ToString().ToLowerInvariant());
        B.Say(Def.Skill, c);
        Energy = Mathf.Min(100, Energy + 10);
        B.After(release, () => { if (!Dead && Visible) CastSkill(e, at); });
    }

    void CastSkill(Actor e, Vector3 at)
    {
        var c = Def.Color;
        if (e != null && (!IsInstanceValid(e) || e.Dead)) e = null;
        switch (Def.Element)
        {
            case Element.Fire:
                Knock = Facing * 24; Invulnerable = .3f;
                for (int i = 1; i <= 3; i++) B.After(i * .08f, () => { B.Vfx.Flames(Position, c, .8f, 6, .55f, .34f); B.Vfx.Scorch(Position, c, 1.8f, 2); var d = Make(16); d.Burn = 3; d.Heavy = true; B.Area(Position, 2.6f, d, Friendly); });
                break;
            case Element.Water:
                var wave = Make(30, 30, 9); wave.Slow = 2;
                for (int i = -2; i <= 2; i++) B.Shoot(Center, Facing.Rotated(Vector3.Up, i * .16f), 14, .7f, Make(12, 12, 9) with { Slow = 2 }, Friendly, true, .9f);
                B.Area(Position, 3.5f, wave, true, Facing, .2f);
                B.Vfx.Wave(Position, c, 4.5f, 1.8f, .5f);
                B.Vfx.Flames(Position + Facing * 2, c.Lightened(.4f), 1.6f, 4, .6f, .14f);
                break;
            case Element.Lightning:
                var start = Center;
                if (e != null) { var to = e.Position - Position; to.Y = 0; Position += to.Normalized() * Mathf.Max(0, to.Length() - e.Radius - 1); }
                else Position += Facing * 7;
                Invulnerable = .35f;
                B.Vfx.Bolt(start, Center, c);
                for (int i = 0; i < 4; i++) B.Vfx.Bolt(start.Lerp(Center, i / 4f) + Vector3.Up * (i % 2), start.Lerp(Center, (i + 1) / 4f), Colors.White);
                B.Vfx.Scorch(Position, c, 2.4f, 2);
                B.Vfx.Dome(Center, c, 2.6f, .3f);
                var prev = Center; int n = 0;
                foreach (var f in B.Foes(Friendly)) if (f.Position.DistanceTo(Position) < 7 && n++ < 4) { B.Vfx.Bolt(prev, f.Center, c); prev = f.Center; f.TakeHit(Make(26, 20)); }
                break;
            case Element.Ice:
                for (int i = -3; i <= 3; i++) { var d = Make(11, 12, 2); d.Slow = 3; if (i == 0) d.Freeze = 2; B.Shoot(Center, Facing.Rotated(Vector3.Up, i * .13f), 20, .35f, d, Friendly); }
                Shield = Mathf.Max(Shield, 20);
                for (int i = 1; i <= 14; i++)
                {
                    float d = 1 + i * .5f, side = (i % 3 - 1) * d * .26f;
                    B.Vfx.Erupt(Position + Facing * d + Facing.Cross(Vector3.Up) * side, c, .8f + i * .09f, .5f + i * .02f, 1.4f, i * .018f);
                }
                Spikes(1.6f, 6);
                break;
            case Element.Nature:
                B.Vfx.Shockwave(at, 4, c);
                B.Vfx.Sigil(at, c, 4, 3.5f);
                for (int i = 0; i < 16; i++) B.Vfx.Erupt(at + new Vector3(0, 0, 1 + i % 3 * 1.1f).Rotated(Vector3.Up, i * 2.4f), c.Darkened(.35f), 1.2f + i % 3 * .5f, .7f, 3, i * .02f, false, .7f);
                B.Vfx.Flames(at, c, 2.5f, 2, 1.1f, .12f);
                var snare = Make(24, 20, 0); snare.Root = 3;
                B.Area(at, 4, snare, Friendly);
                B.Hazard(at, 3.5f, 4, Make(5, 3, 0) with { NoReact = true }, Friendly, .7f);
                Heal(10);
                break;
            case Element.Earth:
                var dir = Facing; var origin = Position;
                Shield = Mathf.Max(Shield, 30);
                for (int i = 1; i <= 4; i++)
                {
                    int k = i;
                    B.After(i * .09f, () => { var p = origin + dir * (k * 2.4f); for (int j = -1; j <= 1; j++) B.Vfx.Erupt(p + dir.Cross(Vector3.Up) * j * .9f, c, (1.4f + k * .45f) * (j == 0 ? 1 : .6f), .9f, 1.3f, 0, Friendly);
                        B.Vfx.Debris(p, c.Darkened(.3f), 6); B.Vfx.Scorch(p, c, 2, 2.5f); var d = Make(34, 45, 2); d.Launch = 10; d.Heavy = true; B.Area(p, 1.8f, d, Friendly); B.Camera.Kick(.18f); });
                }
                break;
            case Element.Wind:
                B.Vfx.Cyclone(at, c, 2.6f, 6, 2.3f);
                B.AddZone(at, 5, 2.2f, .3f, z =>
                {
                    B.Pull(z.At, 7, Friendly, 8);
                    B.Area(z.At, 3, Make(8, 6, 0) with { Launch = 6, From = z.At }, Friendly);
                });
                break;
            case Element.Light:
                var end = Center + Facing * 16;
                B.Vfx.Line(Center, end, .7f, c, .45f);
                B.Vfx.Line(Center, end, .25f, Colors.White, .45f);
                B.Vfx.Line(Center, end, 1.3f, new Color(c, .35f), .6f);
                for (int i = 1; i <= 6; i++) { var p = Position + Facing * (i * 2.6f); B.After(i * .025f, () => { B.Vfx.Dome(p + Vector3.Up, c, 1.3f, .35f); B.Vfx.Sparks(p, Colors.White); }); }
                B.Camera.Kick(.25f);
                foreach (var f in B.Foes(Friendly))
                {
                    var to = f.Position - Position; to.Y = 0;
                    float along = to.Dot(Facing);
                    if (along > 0 && along < 16 && (to - Facing * along).Length() < 1.1f + f.Radius) f.TakeHit(Make(48, 40, 6) with { Heavy = true });
                }
                break;
            case Element.Darkness:
                B.Vfx.Shockwave(at, 4, c);
                if (e != null)
                {
                    // Feint behind the target while the void gathers.
                    var behind = e.Position - e.Facing * (e.Radius + 1.2f);
                    B.Vfx.Pillar(Position, .7f, 2.5f, c, .4f);
                    Position = behind; Face(e.Position - Position); Invulnerable = .4f;
                }
                B.Vfx.Sigil(at, c, 3.2f, 1.3f);
                B.Vfx.Flames(at, c.Darkened(.6f), 2.2f, 2.5f, 1f, .45f, false);
                B.Hazard(at, 3, 1.6f, Make(5, 4, 0) with { Slow = 1.5f, NoReact = true }, Friendly, .4f);
                B.After(.8f, () => { B.Vfx.Dome(at + Vector3.Up, c, 4, .5f); B.Vfx.Scorch(at, c, 3); for (int i = 0; i < 8; i++) B.Vfx.Erupt(at + new Vector3(0, 0, 2).Rotated(Vector3.Up, i * .785f), c.Darkened(.5f), 2.2f, .5f, .9f, 0, false, .5f); B.Area(at, 3.6f, Make(42, 30) with { From = at, Heavy = true }, Friendly); });
                break;
            case Element.Void:
                // A singularity drags foes in, then collapses.
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, new Color(.08f, 0, .15f, .95f), .5f, 1.6f, 1f);
                B.Vfx.Gather(at + Vector3.Up, c, 1f, 5);
                B.Vfx.Sigil(at, c, 4, 1.2f);
                B.AddZone(at, 6, 1f, .2f, z => { B.Vfx.Shockwave(z.At, 2.5f, c); B.Pull(z.At, 8, Friendly, 12); });
                B.After(1f, () => { B.Vfx.Dome(at + Vector3.Up, c, 5, .55f); B.Vfx.Scorch(at, c, 3.5f); B.Vfx.Debris(at, c.Darkened(.6f), 14); B.Area(at, 4, Make(50, 45, 9) with { From = at, Heavy = true }, Friendly); B.Camera.Kick(.3f); });
                break;
            case Element.Metal:
                var front = Position + Facing * 2.2f;
                B.Pull(front, 10, Friendly, 16);
                B.Vfx.Shockwave(front, 6, c);
                B.Vfx.Sigil(front, c, 3.5f, .9f);
                for (int i = 0; i < 6; i++) B.Vfx.Fall(front + new Vector3(0, 0, 2.2f).Rotated(Vector3.Up, i * 1.047f), c, 1.8f, .12f + i * .035f);
                Shield = Mathf.Max(Shield, 25);
                B.After(.4f, () => { B.Vfx.Shockwave(front, 3.5f, c); B.Vfx.Sparks(front + Vector3.Up, c); B.Vfx.Dome(front + Vector3.Up, c, 3.5f, .35f); B.Vfx.Scorch(front, c, 3); B.Vfx.Debris(front, new Color("5a6070"), 12); B.Area(front, 3.5f, Make(44, 60, 7) with { Heavy = true }, Friendly); B.Camera.Kick(.3f); Audio.Play("heavy"); });
                break;
        }
    }

    public void Burst()
    {
        if (Disabled || Dead || Energy < 100) return;
        Energy = 0;
        current = null; charging = false;
        Aim(20);
        ActionId++;
        B.Did(this, "burst");
        if (Friendly && B.TryClash(this)) { Rig.Cast(3.5f); return; }
        Invulnerable = Friendly ? 2.2f : .6f;
        buffered = false;
        var c = Def.Color;
        B.Announce(Def.Burst, this, 1.3f);
        Audio.Play("burst");
        B.Vfx.Pillar(Position, 1.2f, 6, c, .8f);
        bool cine = Save.Data.Cinematics && Friendly;
        if (cine) { B.Camera.Orbit(Position, 1.3f); B.Slow(.2f, .9f); }
        float release = cine ? .28f : .3f;
        if (!Friendly)
        {
            // A rival's ultimate takes a moment, which is your chance to dash clear or answer with your own.
            release = 1.1f;
            ChargingUltimate = true;
            B.Say("Ultimate incoming - BURST to clash!", Colors.Red);
        }
        Rig.Perform("burst", release, release + .75f);
        lockT = release + .5f;
        B.Vfx.Sigil(Position, c, 3.2f, release + .6f);
        B.Vfx.Gather(Center, c, release, 4.5f);
        B.Vfx.Flames(Position, c, 1f, 4, .5f, .18f);
        int id = ++ultimateId;
        B.After(release, () => { if (id == ultimateId && !Dead && Visible) { ChargingUltimate = false; Unleash(); } });
    }

    public override void CancelUltimate() { ChargingUltimate = false; ultimateId++; lockT = 0; }

    void Unleash()
    {
        var c = Def.Color;
        var big = Make(Def.Combo[0].Damage > 15 ? 110 : 95, 80, 8);
        big.Heavy = true;
        var at = B.Nearest(Position, 14, null, Friendly)?.Position ?? Position;
        at.Y = 0;
        B.Camera.Kick(.7f);
        if (at.DistanceTo(Position) > .5f) Face(at - Position);
        B.Vfx.Dome(Position + Vector3.Up, c, 3, .35f);
        B.Vfx.Scorch(at, c, 7, 4.5f);
        switch (Def.Element)
        {
            case Element.Fire:
                for (int i = 0; i < 10; i++) { var p = at + new Vector3(0, 0, 2 + i % 3 * 2.2f).Rotated(Vector3.Up, i * 1.3f); B.After(i * .06f, () => { B.Vfx.Pillar(p, 1.3f, 7, c, .6f); B.Vfx.Flames(p, c, .6f, 9, .7f, .28f); B.Vfx.Debris(p, new Color("40221a"), 4); B.Vfx.Scorch(p, c, 2, 3); }); }
                big.Burn = 6; B.Vfx.Pillar(at, 3.5f, 9, c, .7f); B.Vfx.Flames(at, new Color("ff8a10"), 2f, 12, 1f, .36f); B.Vfx.Dome(at, c, 10, .7f); B.Area(at, 9, big, Friendly);
                break;
            case Element.Water:
                for (int i = 0; i < 4; i++) { float r = 3 + i * 2.6f; B.After(i * .12f, () => { B.Vfx.Shockwave(at, r, c); B.Vfx.Wave(at, c, r + 1.5f, 3.4f - r * .15f, .7f); B.Vfx.Flames(at, c.Lightened(.5f), r * .5f, 7, .7f, .14f); }); }
                big.Knock = 14; B.Area(at, 11, big, Friendly);
                B.HealTeam(Side, 30);
                break;
            case Element.Lightning:
                for (int i = 0; i < 8; i++)
                    B.After(i * .12f, () =>
                    {
                        foreach (var f in B.Foes(Friendly)) { B.Vfx.Bolt(f.Center + Vector3.Up * 9, f.Center, c); f.TakeHit(Make(big.Amount / 7, 12, 0) with { Heavy = true }); }
                        for (int j = 0; j < 2; j++)
                        {
                            var p = at + new Vector3(0, 0, Rand(1, 8)).Rotated(Vector3.Up, Rand(0, 6.3f));
                            B.Vfx.Bolt(p + Vector3.Up * 14, p, Colors.White); B.Vfx.Bolt(p + Vector3.Up * 14, p, c); B.Vfx.Scorch(p, c, 1.4f, 1.6f); B.Vfx.Dome(p, c, 1.8f, .25f);
                        }
                        B.Camera.Kick(.2f);
                        Audio.Play("skill_lightning", Rand(.9f, 1.2f));
                    });
                break;
            case Element.Ice:
                for (int i = 0; i < 40; i++) B.Vfx.Erupt(at + new Vector3(0, 0, 2 + i % 4 * 2.2f).Rotated(Vector3.Up, i * .8f), c, 1.4f + i % 4 * .8f, .7f + i % 3 * .25f, 2.6f, i % 4 * .09f);
                B.Vfx.Erupt(at, c.Lightened(.3f), 7, 2.2f, 2.8f, 0, false, .05f); B.Vfx.Dome(at, Colors.White, 11, .8f);
                big.Freeze = 4; B.Vfx.Shockwave(at, 10, c); B.Area(at, 10, big, Friendly);
                break;
            case Element.Nature:
                for (int i = 0; i < 30; i++) B.Vfx.Erupt(at + new Vector3(0, 0, 1.5f + i % 5 * 1.6f).Rotated(Vector3.Up, i * 2.4f), c.Darkened(.3f), 1.5f + i % 3, .9f, 3.2f, i * .015f, false, .6f);
                B.Vfx.Erupt(at, new Color("7a5030"), 5, 1.6f, 3.2f, 0, false, .05f);
                B.Vfx.Flames(at + Vector3.Up * 5, new Color("ff9ad8"), 2.5f, 2, 1.8f, .3f);
                B.Vfx.Cyclone(at, c.Lightened(.2f), 4, 5, 1.6f);
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up * 2, new Color("ff9ad8"), .5f, 4, .8f);
                big.Root = 4; B.Area(at, 9, big, Friendly);
                B.HealTeam(Side, 35);
                break;
            case Element.Earth:
                B.Vfx.Pillar(at, 3, 8, c, .8f);
                for (int i = 0; i < 16; i++) B.Vfx.Erupt(at + new Vector3(0, 0, 3 + i % 2 * 3.5f).Rotated(Vector3.Up, i * Mathf.Tau / 16), c, 2.4f + i % 3, 1.3f, 2.4f, i % 2 * .12f, Friendly);
                B.Vfx.Erupt(at, c, 6, 2.6f, 2.4f, 0, Friendly); B.Vfx.Debris(at, c.Darkened(.3f), 30, 11, .55f); B.Vfx.Wave(at, c, 11, 1.6f, .7f);
                big.Launch = 13; big.Poise = 200; B.Area(at, 9, big, Friendly);
                Shield = 60;
                break;
            case Element.Wind:
                var center = at;
                B.Vfx.Cyclone(center, c, 5.5f, 11, 2.9f);
                B.AddZone(center, 8, 2.8f, .35f, z =>
                {
                    B.Vfx.Shockwave(z.At, 8, c);
                    B.Pull(z.At, 12, Friendly, 9);
                    B.Area(z.At, 5, Make(big.Amount / 7, 14, 0) with { Launch = 7, From = z.At }, Friendly);
                });
                break;
            case Element.Light:
                int count = 0;
                foreach (var f in B.Foes(Friendly)) { B.Vfx.Pillar(f.Position, 1.4f, 14, c, .7f); B.Vfx.Fall(f.Position, c, 3.5f, .1f, false); count++; }
                B.Vfx.Sigil(at, c, 9, 2);
                for (int i = 0; i < 12; i++) { var p = at + new Vector3(0, 0, 3 + i % 2 * 3.5f).Rotated(Vector3.Up, i * .524f); B.Vfx.Fall(p, c, 2.6f, .12f + i * .035f, false); }
                B.Vfx.Dome(at, c, 12, .9f);
                big.Root = 2; B.Area(at, 12, big, Friendly);
                foreach (var t in Side.Team) if (t != this) t.Energy = Mathf.Min(100, t.Energy + 30);
                break;
            case Element.Darkness:
                B.Pull(at, 14, Friendly, 18);
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up * 2, new Color(.05f, 0, .1f, .9f), 7, .5f, .5f);
                B.Vfx.Gather(at + Vector3.Up * 2, c, .5f, 8);
                B.Vfx.Flames(at, new Color("140420"), 4, 3, 1.3f, .7f, false);
                B.After(.5f, () => { B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, new Color(c, .45f), .5f, 6, .4f); B.Vfx.Dome(at, c, 10, .8f); B.Vfx.Debris(at, new Color("1a0c2a"), 24, 10, .4f); for (int i = 0; i < 14; i++) B.Vfx.Erupt(at + new Vector3(0, 0, 3 + i % 2 * 3).Rotated(Vector3.Up, i * .45f), c.Darkened(.55f), 3 + i % 3, .7f, 1.6f, i * .012f, false, .6f); B.Vfx.Shockwave(at, 9, c); B.Area(at, 8, big with { Amount = big.Amount * 1.15f, From = at, Slow = 4 }, Friendly); B.Camera.Kick(.6f); });
                break;
            case Element.Void:
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up * 2, new Color(.02f, 0, .05f, .95f), 1, 4.5f, 1.3f);
                B.AddZone(at, 12, 1.4f, .2f, z =>
                {
                    B.Vfx.Shockwave(z.At, 9, c);
                    B.Pull(z.At, 16, Friendly, 14);
                    B.Area(z.At, 5, Make(big.Amount / 14, 10, 0) with { From = z.At }, Friendly);
                });
                B.Vfx.Gather(at + Vector3.Up * 2, c, 1.4f, 10);
                B.Vfx.Sigil(at, c, 8, 2);
                B.After(1.45f, () => { B.Vfx.Dome(at + Vector3.Up, c, 13, .9f); B.Vfx.Dome(at + Vector3.Up, Colors.White, 7, .4f); B.Vfx.Debris(at, new Color("221038"), 30, 12, .45f); B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, new Color(c, .4f), .5f, 7, .45f); B.Area(at, 9, big with { From = at, Slow = 4 }, Friendly); B.Camera.Kick(.8f); Audio.Play("heavy", .5f); });
                break;
            case Element.Metal:
                for (int i = 0; i < 12; i++)
                {
                    var p = at + new Vector3(0, 0, i % 3 * 2.3f).Rotated(Vector3.Up, i * 2.1f);
                    B.Vfx.Fall(p, c, i % 4 == 0 ? 4 : 2.4f, i * .05f);
                }
                B.Pull(at, 10, Friendly, 12);
                B.After(.55f, () => { B.Vfx.Dome(at, c, 9, .6f); B.Vfx.Debris(at, new Color("5a6070"), 24, 10, .4f); B.Vfx.Shockwave(at, 8, c); B.Area(at, 8, big with { Poise = 250 }, Friendly); B.Camera.Kick(.7f); Audio.Play("heavy", .6f); });
                break;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Dead) return;
        float dt = (float)delta;
        Brain?.Think(dt);
        Invulnerable -= dt; DodgeCd -= dt; comboReset -= dt; empowered -= dt; lockT -= dt; sinceDodge += dt;
        if (HitStop > 0) { HitStop -= dt; return; }
        if (dodgeQueued && DodgeCd <= 0) Dodge();
        var move = Wish;
        float speed = Def.Speed * (Awakened ? Def.AwakenSpeed : 1);
        var wanted = Vector3.Zero;
        // Blocking is held: it can cancel a swing's recovery, but not its wind-up.
        bool raise = (Brain?.Block ?? B.Game.Hud.BlockHeld) && !Disabled && !Airborne && dodgeT <= 0 && lockT <= 0 && (current == null || hitDone);
        if (raise && !Blocking) B.Did(this, "block");
        if (raise && !Blocking)
        {
            blockT = 0; current = null; charging = false; buffered = false; Rig.CancelAttack();
            if (B.Nearest(Position, 8, null, Friendly) is Actor foe) Face(foe.Position - Position);
        }
        Blocking = raise;
        if (Blocking) blockT += dt; else Stamina = Mathf.Min(100, Stamina + dt * 26);
        if (B.Clashing) current = null;
        else if (Disabled) { charging = false; }
        else if (dodgeT > 0) { dodgeT -= dt; wanted = dodgeDir * Mathf.Lerp(10, 22, Mathf.Max(0, dodgeT / .3f)); }
        else if (lockT > 0) { }
        else if (current != null)
        {
            actionT += dt;
            wanted = Facing * (actionT < hitAt + .02f ? Mathf.Max(current.Lunge, homing) : 0);
            var near = B.Nearest(Position, 1.2f, null, Friendly);
            if (near != null) wanted = Vector3.Zero;
            if (!hitDone && actionT >= hitAt && (!airAttack || !Airborne)) { hitDone = true; Land(current); airAttack = false; }
            if (airAttack && actionT > 1) airAttack = false;
            // A queued tap cancels the tail of the recovery, so strings flow into each other.
            float chain = buffered && hitDone && !airAttack ? Mathf.Lerp(hitAt, actionEnd, .45f) : actionEnd;
            if (actionT >= chain && (hitDone || !airAttack)) { current = null; if (buffered) Attack(); }
        }
        else
        {
            if (buffered) Attack();
            // Acceleration and turning keep movement weighty without feeling sluggish.
            var planar = new Vector3(Velocity.X, 0, Velocity.Z);
            wanted = planar.MoveToward(move * speed * (Blocking ? .28f : charging ? .35f : 1), dt * 70);
            if (move.LengthSquared() > .01f && !Blocking) Face(Facing.Slerp(move.Normalized(), Mathf.Min(1, dt * 18)));
            if (charging) charge += dt;
        }
        Move(wanted, dt);
        if (Awakened && Def.Element == Element.Nature) Hp = Mathf.Min(MaxHp, Hp + dt * 3);
        Rig.Tint(Frozen > 0 ? new Color(.6f, .9f, 1, .55f) : Shield > 0 ? new Color(Def.Color, .25f) : !Friendly && Mark is Element m ? new Color(Fighters.Of(m).Color, .28f) : null);
        float run = current != null || dodgeT > 0 ? 0 : new Vector2(Velocity.X, Velocity.Z).Length() / Mathf.Max(1, speed);
        Rig.Animate(dt, run, Airborne, dodgeT > 0, charging, Blocking);
    }
}
