using Godot;

public partial class Fighter : Actor
{
    public FighterDef Def;
    public int Index;
    public Rig Rig, Puppet;
    public float Energy, Awaken, AwakenTime, SkillCd, AssistCd, DodgeCd, Shield, Invulnerable;
    float actionT, actionEnd, hitAt, comboReset, dodgeT, sinceDodge = 9, charge, empowered;
    int combo;
    Hit current;
    bool hitDone, charging, airAttack;
    Vector3 dodgeDir;

    public bool Awakened => AwakenTime > 0;
    public bool Busy => current != null;
    public float Power => (1 + (Save.Level(Index) - 1) * .03f) * (Awakened ? Def.AwakenDamage : 1) * (empowered > 0 ? 1.3f : 1);

    public override void _Ready()
    {
        Hp = MaxHp = Def.Hp * (1 + (Save.Level(Index) - 1) * .03f);
        Weight = Def.Bulk;
        Collider(.42f * Def.Bulk, 1.85f * Def.Height);
        AddChild(Rig = MakeRig());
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
        CollisionLayer = benched ? 0u : 2u;
        if (benched) { current = null; charging = false; dodgeT = 0; Frozen = Rooted = Slowed = Burning = Stun = 0; Rig?.CancelAttack(); }
    }

    public void Cooldowns(float dt)
    {
        SkillCd -= dt; AssistCd -= dt;
        if (AwakenTime > 0 && (AwakenTime -= dt) <= 0) Rig.Aura(null);
    }

    public void Heal(float v)
    {
        if (Dead) return;
        Hp = Mathf.Min(MaxHp, Hp + v);
        if (Visible) B.Vfx.Number(Center + Vector3.Up, "+" + Mathf.RoundToInt(v), new Color("70ff90"));
    }

    public void Xp(int v) { if (B.Mode != Mode.Training) Save.Data.Xp[Index] += v; }

    // ---------- defence ----------
    protected override bool Evade(in Dmg d)
    {
        if (Invulnerable > 0) return true;
        if (dodgeT <= 0) return false;
        if (sinceDodge < .2f && empowered <= 0)
        {
            empowered = 3;
            Energy = Mathf.Min(100, Energy + 12);
            B.Say("PERFECT DODGE", Def.Color);
            B.Slow(.35f, .5f);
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

    protected override float Guard(in Dmg d)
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

    protected override void Hurt(in Dmg d, float amount)
    {
        Audio.Play("hurt");
        if (d.Heavy) Rig.Hurt();
        Awaken = Mathf.Min(100, Awaken + amount * .5f);
        Invulnerable = .25f;
        bool armoured = Def.Bulk > 1.2f || Awakened;
        if (d.Heavy && !armoured) { current = null; charging = false; Rig.CancelAttack(); Stun = .35f; }
        if (d.Heavy) B.Camera.Kick(.3f);
        Broken = 0; Poise = 0;
    }

    protected override void Die() { Visible = false; CollisionLayer = 0; Rig.Aura(null); B.FighterDown(this); }

    // ---------- commands ----------
    public void Press()
    {
        if (B.Clashing) { B.ClashTap(); return; }
        if (Disabled || Dead || dodgeT > 0) return;
        if (current != null) { if (actionT > hitAt) buffered = true; return; }
        Attack();
    }

    bool buffered;

    Enemy Aim(float range)
    {
        var stick = B.Game.Hud.Stick;
        Vector3? prefer = stick.Length() > .3f ? new Vector3(stick.X, 0, stick.Y).Rotated(Vector3.Up, B.Camera.Yaw).Normalized() : Facing;
        var e = B.Nearest(Position, range, prefer);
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

    void Begin(Hit h)
    {
        float speed = Awakened ? Def.AwakenSpeed : 1;
        current = h;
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
        int n = B.Area(Position, reach, d, true, Facing, h.Arc);
        B.Vfx.Slash(Center, Rotation.Y, reach, new Color(c.Lightened(.2f), .85f), h.Swing switch { Swing.Overhead => 1.4f, Swing.Left => -.35f, Swing.Right => .35f, _ => 0 });
        if (h.Arc <= -1) B.Vfx.Shockwave(Position, reach, c);
        if (Def.Element == Element.Ice && h.Swing == Swing.Spin) Spikes(reach * .8f, 8);
        if (n == 0) return;
        for (int i = 0; i < n; i++) B.CountHit();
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
                    var t = B.Nearest(Position, 9);
                    if (t != null) { B.Vfx.Bolt(Center, t.Center, c); t.TakeHit(new Dmg { Amount = 4 * Power, Element = Def.Element, From = Position, NoReact = true }); }
                    break;
                case Element.Earth when heavy: B.Vfx.Shockwave(Position, 5, c); B.Area(Position, 5, new Dmg { Amount = 14, Element = Def.Element, From = Position, Knock = 6, NoReact = true }, true); break;
                case Element.Light when heavy: B.Shoot(Center, Facing, 22, .7f, new Dmg { Amount = 18 * Power, Element = Def.Element, Source = this }, true, true); break;
                case Element.Metal: B.Pull(Position + Facing * 2, 5, true, 6); break;
                case Element.Void: B.Pull(Position + Facing * 2.5f, 7, true, 8); break;
            }
    }

    public void Charge(bool held)
    {
        if (Dead || Disabled) { charging = false; return; }
        if (held && current == null && dodgeT <= 0) { charging = true; charge = 0; }
        else if (!held && charging)
        {
            charging = false;
            Aim(9);
            var h = Def.Charged;
            float k = Mathf.Clamp(charge / .7f, .35f, 1);
            if (Def.Element == Element.Lightning) B.Vfx.Bolt(Center, Center + Facing * 6, Def.Color);
            Begin(h with { Damage = h.Damage * (.5f + .6f * k), Poise = h.Poise * k });
        }
    }

    public void Dodge()
    {
        if (Dead || Frozen > 0 || DodgeCd > 0) return;
        if (Stun > 0 || Rooted > 0)
        {
            // Escape: spend energy to substitute out of a hold.
            if (Energy < 25) { B.Say("Need 25 energy to escape", Colors.Gray); return; }
            Energy -= 25; Stun = 0; Rooted = 0;
            B.Vfx.Pillar(Position, .8f, 2.5f, Def.Color);
            B.Say("ESCAPE", Def.Color);
        }
        var s = B.Game.Hud.Stick;
        dodgeDir = s.Length() > .2f ? new Vector3(s.X, 0, s.Y).Rotated(Vector3.Up, B.Camera.Yaw).Normalized() : Facing;
        Face(dodgeDir);
        current = null; charging = false; buffered = false;
        Rig.CancelAttack();
        dodgeT = .3f; DodgeCd = .65f; sinceDodge = 0;
        Audio.Play("dodge");
    }

    public void Hop() { if (!Disabled && !Dead && !Airborne) { Jump(10); Audio.Play("jump"); } }

    public void Awakening()
    {
        if (Dead || Awaken < 100 || Awakened) return;
        Awaken = 0; AwakenTime = 14;
        Stun = Frozen = Rooted = 0;
        Invulnerable = 1;
        Rig.Aura(Def.Color, Model);
        B.CutIn = Def.Awaken.ToUpper(); B.CutInColor = Def.Color; B.CutInTime = 1.2f;
        B.Vfx.Pillar(Position, 1.6f, 7, Def.Color, .8f);
        B.Vfx.Shockwave(Position, 6, Def.Color);
        B.Area(Position, 4, new Dmg { Amount = 10, Element = Def.Element, From = Position, Knock = 10, NoReact = true }, true);
        B.Camera.Orbit(Position, 1f);
        if (Save.Data.Cinematics) B.Slow(.3f, .8f);
        Audio.Play("awaken");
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
            B.Area(Position, 3, new Dmg { Amount = 14 * Power, Element = Def.Element, From = Position, Knock = 4, Poise = 15, Source = this }, true);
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
        current = null; charging = false;
        Rig.Attack(Swing.Thrust, .12f, .3f);
        Audio.Play("skill");
        B.Say(Def.Skill, c);
        Energy = Mathf.Min(100, Energy + 10);
        switch (Def.Element)
        {
            case Element.Fire:
                Knock = Facing * 24; Invulnerable = .3f;
                for (int i = 1; i <= 3; i++) B.After(i * .08f, () => { B.Vfx.Pillar(Position, 1.2f, 2.5f, c, .3f); var d = Make(16); d.Burn = 3; d.Heavy = true; B.Area(Position, 2.6f, d, true); });
                break;
            case Element.Water:
                var wave = Make(30, 30, 9); wave.Slow = 2;
                for (int i = -2; i <= 2; i++) B.Shoot(Center, Facing.Rotated(Vector3.Up, i * .16f), 14, .7f, Make(12, 12, 9) with { Slow = 2 }, true, true, .9f);
                B.Area(Position, 3.5f, wave, true, Facing, .2f);
                break;
            case Element.Lightning:
                var start = Center;
                if (e != null) { var to = e.Position - Position; to.Y = 0; Position += to.Normalized() * Mathf.Max(0, to.Length() - e.Radius - 1); }
                else Position += Facing * 7;
                Invulnerable = .35f;
                B.Vfx.Bolt(start, Center, c);
                var prev = Center; int n = 0;
                foreach (var f in B.Foes(true)) if (f.Position.DistanceTo(Position) < 7 && n++ < 4) { B.Vfx.Bolt(prev, f.Center, c); prev = f.Center; f.TakeHit(Make(26, 20)); }
                break;
            case Element.Ice:
                for (int i = -3; i <= 3; i++) { var d = Make(11, 12, 2); d.Slow = 3; if (i == 0) d.Freeze = 2; B.Shoot(Center, Facing.Rotated(Vector3.Up, i * .13f), 20, .35f, d, true); }
                Shield = Mathf.Max(Shield, 20);
                Spikes(1.6f, 6);
                break;
            case Element.Nature:
                B.Vfx.Shockwave(at, 4, c);
                for (int i = 0; i < 7; i++) B.Vfx.Burst(Vfx.Shard, at + new Vector3(0, .8f, i == 0 ? 0 : 2.6f).Rotated(Vector3.Up, i), c.Darkened(.3f), .3f, 1.4f, 1.6f);
                var snare = Make(24, 20, 0); snare.Root = 3;
                B.Area(at, 4, snare, true);
                B.Hazard(at, 3.5f, 4, Make(5, 3, 0) with { NoReact = true }, true, .7f);
                Heal(10);
                break;
            case Element.Earth:
                var dir = Facing; var origin = Position;
                Shield = Mathf.Max(Shield, 30);
                for (int i = 1; i <= 4; i++)
                {
                    int k = i;
                    B.After(i * .09f, () => { var p = origin + dir * (k * 2.4f); B.Vfx.Pillar(p, 1.1f, 2 + k * .4f, c); var d = Make(34, 45, 2); d.Launch = 10; d.Heavy = true; B.Area(p, 1.8f, d, true); B.Camera.Kick(.18f); });
                }
                break;
            case Element.Wind:
                B.AddZone(at, 5, 2.2f, .3f, z =>
                {
                    B.Vfx.Pillar(z.At, 2.2f, 5, new Color(c, .45f), .35f);
                    B.Pull(z.At, 7, true, 8);
                    B.Area(z.At, 3, Make(8, 6, 0) with { Launch = 6, From = z.At }, true);
                });
                break;
            case Element.Light:
                var end = Center + Facing * 16;
                B.Vfx.Line(Center, end, .7f, c, .45f);
                B.Vfx.Line(Center, end, .25f, Colors.White, .45f);
                foreach (var f in B.Foes(true))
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
                B.Hazard(at, 3, 1.6f, Make(5, 4, 0) with { Slow = 1.5f, NoReact = true }, true, .4f);
                B.After(.8f, () => { B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, c, .3f, 3.6f, .35f); B.Area(at, 3.6f, Make(42, 30) with { From = at, Heavy = true }, true); });
                break;
            case Element.Void:
                // A singularity drags foes in, then collapses.
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, new Color(.08f, 0, .15f, .95f), .5f, 1.6f, 1f);
                B.AddZone(at, 6, 1f, .2f, z => { B.Vfx.Shockwave(z.At, 2.5f, c); B.Pull(z.At, 8, true, 12); });
                B.After(1f, () => { B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, c, .3f, 4.2f, .35f); B.Area(at, 4, Make(50, 45, 9) with { From = at, Heavy = true }, true); B.Camera.Kick(.3f); });
                break;
            case Element.Metal:
                var front = Position + Facing * 2.2f;
                B.Pull(front, 10, true, 16);
                B.Vfx.Shockwave(front, 6, c);
                Shield = Mathf.Max(Shield, 25);
                B.After(.4f, () => { B.Vfx.Shockwave(front, 3.5f, c); B.Vfx.Sparks(front + Vector3.Up, c); B.Area(front, 3.5f, Make(44, 60, 7) with { Heavy = true }, true); B.Camera.Kick(.3f); Audio.Play("heavy"); });
                break;
        }
    }

    public void Burst()
    {
        if (Disabled || Dead || Energy < 100) return;
        Energy = 0;
        current = null; charging = false;
        Aim(20);
        if (B.TryClash(this)) { Rig.Cast(3.5f); return; }
        Invulnerable = 2.2f;
        Rig.Cast(1f);
        var c = Def.Color;
        B.CutIn = Def.Burst.ToUpper(); B.CutInColor = c; B.CutInTime = 1.3f;
        Audio.Play("burst");
        B.Vfx.Pillar(Position, 1.2f, 6, c, .8f);
        bool cine = Save.Data.Cinematics;
        if (cine) { B.Camera.Orbit(Position, 1.3f); B.Slow(.2f, .9f); }
        B.After(cine ? .28f : .15f, Unleash);
    }

    void Unleash()
    {
        var c = Def.Color;
        var big = Make(Def.Combo[0].Damage > 15 ? 110 : 95, 80, 8);
        big.Heavy = true;
        var at = B.Nearest(Position, 14)?.Position ?? Position;
        at.Y = 0;
        B.Camera.Kick(.7f);
        switch (Def.Element)
        {
            case Element.Fire:
                for (int i = 0; i < 10; i++) { var p = at + new Vector3(0, 0, 2 + i % 3 * 2.2f).Rotated(Vector3.Up, i * 1.3f); B.After(i * .06f, () => B.Vfx.Pillar(p, 1.3f, 7, c, .6f)); }
                big.Burn = 6; B.Vfx.Pillar(at, 3.5f, 9, c, .7f); B.Area(at, 9, big, true);
                break;
            case Element.Water:
                for (int i = 0; i < 4; i++) { float r = 3 + i * 2.6f; B.After(i * .12f, () => { B.Vfx.Shockwave(at, r, c); B.Vfx.Pillar(at, r * .5f, 3, new Color(c, .4f)); }); }
                big.Knock = 14; B.Area(at, 11, big, true);
                foreach (var t in B.Team) t.Heal(30);
                break;
            case Element.Lightning:
                for (int i = 0; i < 8; i++)
                    B.After(i * .12f, () =>
                    {
                        foreach (var f in B.Foes(true)) { B.Vfx.Bolt(f.Center + Vector3.Up * 9, f.Center, c); f.TakeHit(Make(big.Amount / 7, 12, 0) with { Heavy = true }); }
                        Audio.Play("hit", 1.5f);
                    });
                break;
            case Element.Ice:
                for (int i = 0; i < 24; i++) B.Vfx.Burst(Vfx.Shard, at + new Vector3(0, .8f, 2 + i % 3 * 2.5f).Rotated(Vector3.Up, i * .8f), new Color(c, .9f), .3f, 2, 1.2f);
                big.Freeze = 4; B.Vfx.Shockwave(at, 10, c); B.Area(at, 10, big, true);
                break;
            case Element.Nature:
                for (int i = 0; i < 18; i++) B.Vfx.Burst(Vfx.Shard, at + new Vector3(0, 1, 1.5f + i % 4 * 1.8f).Rotated(Vector3.Up, i * 2.4f), c.Darkened(.25f), .4f, 2.2f, 1.6f);
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up * 2, new Color("ff9ad8"), .5f, 4, .8f);
                big.Root = 4; B.Area(at, 9, big, true);
                foreach (var t in B.Team) t.Heal(35);
                break;
            case Element.Earth:
                B.Vfx.Pillar(at, 3, 8, c, .8f);
                for (int i = 0; i < 8; i++) B.Vfx.Pillar(at + new Vector3(0, 0, 5.5f).Rotated(Vector3.Up, i * Mathf.Tau / 8), 1.2f, 4, c, .7f);
                big.Launch = 13; big.Poise = 200; B.Area(at, 9, big, true);
                Shield = 60;
                break;
            case Element.Wind:
                var center = at;
                B.AddZone(center, 8, 2.8f, .35f, z =>
                {
                    B.Vfx.Pillar(z.At, 4, 9, new Color(c, .4f), .4f);
                    B.Vfx.Shockwave(z.At, 8, c);
                    B.Pull(z.At, 12, true, 9);
                    B.Area(z.At, 5, Make(big.Amount / 7, 14, 0) with { Launch = 7, From = z.At }, true);
                });
                break;
            case Element.Light:
                int count = 0;
                foreach (var f in B.Foes(true)) { B.Vfx.Pillar(f.Position, 1.4f, 14, c, .7f); count++; }
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up * 2, new Color(1, 1, .85f, .7f), 1, 10, .5f);
                big.Root = 2; B.Area(at, 12, big, true);
                foreach (var t in B.Team) if (t != this) t.Energy = Mathf.Min(100, t.Energy + 30);
                break;
            case Element.Darkness:
                B.Pull(at, 14, true, 18);
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up * 2, new Color(.05f, 0, .1f, .9f), 7, .5f, .5f);
                B.After(.5f, () => { B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, c, .5f, 8, .45f); B.Vfx.Shockwave(at, 9, c); B.Area(at, 8, big with { Amount = big.Amount * 1.15f, From = at, Slow = 4 }, true); B.Camera.Kick(.6f); });
                break;
            case Element.Void:
                B.Vfx.Burst(Vfx.Ball, at + Vector3.Up * 2, new Color(.02f, 0, .05f, .95f), 1, 4.5f, 1.3f);
                B.AddZone(at, 12, 1.4f, .2f, z =>
                {
                    B.Vfx.Shockwave(z.At, 9, c);
                    B.Pull(z.At, 16, true, 14);
                    B.Area(z.At, 5, Make(big.Amount / 14, 10, 0) with { From = z.At }, true);
                });
                B.After(1.45f, () => { B.Vfx.Burst(Vfx.Ball, at + Vector3.Up, c, .5f, 10, .5f); B.Area(at, 9, big with { From = at, Slow = 4 }, true); B.Camera.Kick(.8f); Audio.Play("heavy", .5f); });
                break;
            case Element.Metal:
                for (int i = 0; i < 12; i++)
                {
                    var p = at + new Vector3(0, 0, i % 3 * 2.3f).Rotated(Vector3.Up, i * 2.1f);
                    B.After(i * .05f, () => { B.Vfx.Line(p + Vector3.Up * 9, p, .35f, c, .4f); B.Vfx.Sparks(p + Vector3.Up * .3f, c); });
                }
                B.Pull(at, 10, true, 12);
                B.After(.55f, () => { B.Vfx.Shockwave(at, 8, c); B.Area(at, 8, big with { Poise = 250 }, true); B.Camera.Kick(.7f); Audio.Play("heavy", .6f); });
                break;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Dead) return;
        float dt = (float)delta;
        Invulnerable -= dt; DodgeCd -= dt; comboReset -= dt; empowered -= dt; sinceDodge += dt;
        if (HitStop > 0) { HitStop -= dt; return; }
        var stick = B.Game.Hud.Stick;
        var move = new Vector3(stick.X, 0, stick.Y).Rotated(Vector3.Up, B.Camera.Yaw);
        float speed = Def.Speed * (Awakened ? Def.AwakenSpeed : 1);
        var wanted = Vector3.Zero;
        if (B.Clashing) current = null;
        else if (Disabled) { charging = false; }
        else if (dodgeT > 0) { dodgeT -= dt; wanted = dodgeDir * Mathf.Lerp(10, 22, Mathf.Max(0, dodgeT / .3f)); }
        else if (current != null)
        {
            actionT += dt;
            wanted = Facing * (actionT < hitAt + .05f ? current.Lunge : 0);
            var near = B.Nearest(Position, 1.2f);
            if (near != null) wanted = Vector3.Zero;
            if (!hitDone && actionT >= hitAt && (!airAttack || !Airborne)) { hitDone = true; Land(current); airAttack = false; }
            if (airAttack && actionT > 1) airAttack = false;
            if (actionT >= actionEnd && (hitDone || !airAttack)) { current = null; if (buffered) Attack(); }
        }
        else
        {
            // Acceleration and turning keep movement weighty without feeling sluggish.
            var planar = new Vector3(Velocity.X, 0, Velocity.Z);
            wanted = planar.MoveToward(move * speed * (charging ? .35f : 1), dt * 70);
            if (move.LengthSquared() > .01f) Face(Facing.Slerp(move.Normalized(), Mathf.Min(1, dt * 18)));
            if (charging) charge += dt;
        }
        Move(wanted, dt);
        if (Awakened && Def.Element == Element.Nature) Hp = Mathf.Min(MaxHp, Hp + dt * 3);
        Rig.Tint(Frozen > 0 ? new Color(.6f, .9f, 1, .55f) : Shield > 0 ? new Color(Def.Color, .25f) : null);
        float run = current != null || dodgeT > 0 ? 0 : new Vector2(Velocity.X, Velocity.Z).Length() / Mathf.Max(1, speed);
        Rig.Animate(dt, run, Airborne, dodgeT > 0, charging);
    }
}
