using Godot;

public partial class Enemy : Actor
{
    enum State { Spawn, Approach, Strafe, Windup, Recover, Retreat }
    public Foe Kind;
    public string Title;
    public Element Element;
    public float Scale3 = 1;
    public int Phase = 1;
    public float ShieldHp, ShieldMax;
    public bool ChargingUltimate;
    Rig rig;
    State state = State.Spawn;
    float t = .8f, cooldown, speed = 3, range = 2, power = 1, strafeDir = 1, dodgeCd, ultimateCd = 9;
    int pattern;

    public static Enemy Create(Battle b, Foe kind, float scale)
    {
        var e = new Enemy { B = b, Kind = kind, power = .75f + scale * .25f };
        var els = new[] { Element.Fire, Element.Water, Element.Lightning, Element.Ice, Element.Nature, Element.Earth, Element.Wind, Element.Light, Element.Darkness, Element.Metal };
        Element pick = els[GD.Randi() % 10];
        void Set(string title, Element el, float hp, float spd, float rng, float poise, float weight) { e.Title = title; e.Element = el; e.MaxHp = hp * scale; e.speed = spd; e.range = rng; e.PoiseMax = poise; e.Weight = weight; }
        switch (kind)
        {
            case Foe.Elementless: Set("Elementless", Element.Darkness, 80, 3.4f, 2.1f, 35, 1); break;
            case Foe.Caster: Set("Hollow Caster", pick, 70, 3f, 11, 30, .9f); break;
            case Foe.Bulwark: Set("Bulwark", Element.Metal, 150, 2.4f, 2.6f, 90, 2.6f); e.ShieldHp = e.ShieldMax = 80 * scale; break;
            case Foe.Flanker: Set("Flanker", Element.Wind, 65, 6f, 4.5f, 25, .8f); break;
            case Foe.Warden: Set("Warden", Element.Nature, 110, 2.8f, 9, 45, 1.2f); break;
            case Foe.Wisp: Set("Storm Wisp", Element.Lightning, 55, 3.6f, 8, 20, .7f); e.Flying = true; break;
            case Foe.Elite: Set("Elite " + pick, pick, 300, 3.8f, 3f, 130, 2.6f); break;
            case Foe.Clone: Set("Corrupted Echo", pick, 420, 5.2f, 2.6f, 140, 1.6f); e.Boss = true; break;
            case Foe.Titan: Set("Ancient Titan", Element.Earth, 1500, 2.2f, 7, 260, 8); e.Boss = true; break;
            case Foe.Catalyst: Set("The Catalyst", Element.Fire, 1900, 3.4f, 9, 280, 8); e.Boss = true; e.Flying = true; break;
            case Foe.Dummy: Set("Training Dummy", Element.Earth, 4000, 0, 0, 100, 1.5f); break;
        }
        e.Hp = e.MaxHp;
        return e;
    }

    public override void _Ready()
    {
        var color = Fighters.Of(Element).Color.Lerp(new Color("4a4458"), .55f);
        var dark = new Color("1c1824");
        float bulk = 1, size = 1;
        var weapon = Weapon.Gauntlets; var head = Head.Bare; bool cape = false, armour = false;
        switch (Kind)
        {
            case Foe.Elementless: color = new Color("6a6480"); weapon = Weapon.Sword; head = Head.Horns; size = .95f; break;
            case Foe.Caster: weapon = Weapon.Staff; head = Head.Hood; cape = true; break;
            case Foe.Bulwark: weapon = Weapon.Hammer; head = Head.Helm; bulk = 1.4f; armour = true; size = 1.15f; break;
            case Foe.Flanker: weapon = Weapon.Daggers; head = Head.Spiky; bulk = .75f; break;
            case Foe.Warden: weapon = Weapon.Trident; head = Head.Horns; cape = true; size = 1.15f; break;
            case Foe.Wisp: weapon = Weapon.Fans; head = Head.Crest; size = .7f; break;
            case Foe.Elite: weapon = Weapon.Greatblade; head = Head.Helm; bulk = 1.3f; armour = true; size = 1.35f; cape = true; break;
            case Foe.Clone:
                var def = Fighters.Of(Element);
                color = def.Color.Darkened(.55f); dark = new Color("0c0612"); weapon = def.Weapon; bulk = def.Bulk; head = Head.Horns; cape = true; break;
            case Foe.Titan: color = new Color("8a6c48"); dark = new Color("3a3028"); weapon = Weapon.Hammer; head = Head.Horns; bulk = 1.6f; size = 3f; armour = true; break;
            case Foe.Catalyst: color = new Color("e8e0ff"); dark = new Color("20103a"); weapon = Weapon.Scythe; head = Head.Crest; cape = true; size = 2.2f; break;
            case Foe.Dummy: color = new Color("a88a60"); break;
        }
        Scale3 = size;
        Collider(.45f * bulk * size, 1.85f * size);
        rig = Rig.Build(color, dark, weapon, head, bulk, 1, cape, armour);
        rig.Scale = Vector3.One * size;
        AddChild(rig);
        if (Kind is Foe.Clone or Foe.Catalyst) rig.Aura(Fighters.Of(Element).Color);
        cooldown = 1 + GD.Randf();
    }

    protected override float Guard(in Dmg d)
    {
        if (ShieldHp <= 0) return Kind == Foe.Titan && Broken <= 0 ? .8f : 1;
        // Shields soak light hits from the front; charged attacks and reactions break them.
        ShieldHp -= d.Amount * (d.Heavy ? 2.5f : .5f);
        if (ShieldHp <= 0) { B.Say("SHIELD BROKEN", Colors.Gold); Broken = 2; Audio.Play("heavy", 1.3f); }
        return d.Heavy ? .5f : .15f;
    }

    protected override bool Evade(in Dmg d)
    {
        if (Kind != Foe.Clone || d.Heavy || dodgeCd > 0 || Disabled || GD.Randf() > .25f) return false;
        dodgeCd = 2.5f;
        Knock = -Facing * 14 + Basis.X * 8;
        return true;
    }

    protected override void Hurt(in Dmg d, float amount)
    {
        rig.Flash();
        if (!Boss && Kind is not (Foe.Elite or Foe.Bulwark) && state == State.Windup && d.Poise >= 20) { state = State.Recover; t = .5f; rig.CancelAttack(); }
    }

    protected override void Die() { rig.Aura(null); B.Fallen(this); }

    Dmg Make(float amount, bool heavy = false) => new() { Amount = amount * power, Element = Element, Heavy = heavy, Knock = heavy ? 11 : 4, From = Position, Source = this, NoReact = true };

    public override void _PhysicsProcess(double delta)
    {
        if (Dead) return;
        float dt = (float)delta;
        if (HitStop > 0) { HitStop -= dt; rig.Overlay(dt); return; }
        var player = B.Active;
        var to = player.Position - Position; to.Y = 0;
        float dist = to.Length();
        var dir = dist > .01f ? to / dist : Facing;
        var wanted = Vector3.Zero;
        cooldown -= dt; dodgeCd -= dt; ultimateCd -= dt;
        if (Kind == Foe.Dummy) Hp = Mathf.Min(MaxHp, Hp + dt * 120);
        CheckPhase();

        if (!Disabled && !B.Clashing && Kind != Foe.Dummy)
        {
            t -= dt;
            switch (state)
            {
                case State.Spawn: if (t <= 0) state = State.Approach; break;
                case State.Approach:
                    Face(dir);
                    if (dist > range + Radius) wanted = dir * speed * (Phase > 1 ? 1.25f : 1);
                    else { state = State.Strafe; t = .3f + GD.Randf() * (Boss ? .4f : 1.2f); strafeDir = GD.Randf() < .5f ? -1 : 1; }
                    break;
                case State.Strafe:
                    Face(dir);
                    wanted = dir.Cross(Vector3.Up) * strafeDir * speed * .45f;
                    if (dist > range * 1.5f + Radius) state = State.Approach;
                    else if (range > 5 && dist < 4 && !Boss) wanted = -dir * speed;
                    if (t <= 0 && cooldown <= 0) Attack(dir, dist);
                    break;
                case State.Windup:
                    if (t <= 0) { state = State.Recover; t = Boss ? .7f : .9f; }
                    break;
                case State.Recover:
                    if (t > 0) break;
                    state = Kind is Foe.Flanker ? State.Retreat : State.Approach;
                    t = .7f;
                    break;
                case State.Retreat:
                    Face(dir);
                    wanted = (-dir + dir.Cross(Vector3.Up) * strafeDir).Normalized() * speed;
                    if (t <= 0) state = State.Approach;
                    break;
            }
        }
        else if (Disabled && state == State.Windup) { state = State.Recover; t = .4f; ChargingUltimate = false; rig.CancelAttack(); }

        // Separation stops packs collapsing into one blob.
        foreach (var o in B.Enemies)
        {
            if (o == this) continue;
            var away = Position - o.Position; away.Y = 0;
            float d = away.Length(), min = Radius + o.Radius + .5f;
            if (d < min && d > .01f) wanted += away / d * (min - d) * 6;
        }
        Move(wanted, dt);
        rig.Tint(Frozen > 0 ? new Color(.6f, .9f, 1, .6f) : Broken > 0 ? new Color(1, .85f, .2f, .4f) : Mark is Element m ? new Color(Fighters.Of(m).Color, .28f) : null);
        rig.Animate(dt, wanted.Length() / Mathf.Max(1, speed), Airborne && !Flying, false, state == State.Windup && !Boss);
    }

    void CheckPhase()
    {
        if (!Boss) return;
        int want = Hp < MaxHp * .3f && Kind == Foe.Catalyst ? 3 : Hp < MaxHp * .55f ? 2 : 1;
        if (want <= Phase) return;
        Phase = want;
        Broken = 0; Poise = 0; cooldown = 1.5f;
        B.Say($"{Title.ToUpper()} - PHASE {Phase}", Colors.OrangeRed);
        B.Vfx.Pillar(Position, Radius * 3, 10, Fighters.Of(Element).Color, 1);
        B.Camera.Orbit(Position, 1.4f);
        B.Camera.Kick(.8f);
        Audio.Play("awaken", .7f);
        rig.Aura(Fighters.Of(Element).Color);
        if (Kind == Foe.Catalyst) { B.Spawn(Foe.Wisp, Position + new Vector3(5, 0, 0), 1); B.Spawn(Foe.Wisp, Position - new Vector3(5, 0, 0), 1); }
    }

    void Begin(float windup, Swing swing, float cd)
    {
        state = State.Windup;
        t = windup;
        cooldown = cd / (Phase > 1 ? 1.35f : 1);
        rig.Attack(swing, windup, .3f);
    }

    void Attack(Vector3 dir, float dist)
    {
        var target = B.Active.Position; target.Y = 0;
        var here = new Vector3(Position.X, 0, Position.Z);
        switch (Kind)
        {
            case Foe.Elementless: Begin(.7f, Swing.Right, 2.2f); B.Telegraph(this, Shape.Cone, here, dir, 2.8f, .8f, .7f, Make(9)); break;
            case Foe.Caster:
                Begin(.7f, Swing.Thrust, 3f);
                B.After(.65f, () => { if (IsInstanceValid(this) && !Dead && !Disabled) B.Shoot(Center, B.Active.Center - Center, 11, .45f, Make(10), false, false, 3); });
                break;
            case Foe.Bulwark: Begin(1.1f, Swing.Overhead, 3.2f); B.Telegraph(this, Shape.Circle, here + dir * 1.5f, dir, 3f, 0, 1.1f, Make(18, true)); break;
            case Foe.Flanker:
                Begin(.55f, Swing.Thrust, 2.4f);
                B.Telegraph(this, Shape.Line, here, dir, 7, 1.6f, .55f, Make(11), () => { if (IsInstanceValid(this) && !Dead) Knock = dir * 26; });
                break;
            case Foe.Warden:
                Begin(1.2f, Swing.Overhead, 4.5f);
                var hold = Make(8); hold.Root = 1.8f;
                B.Telegraph(this, Shape.Circle, target, dir, 2.6f, 0, 1.2f, hold);
                break;
            case Foe.Wisp: Begin(.9f, Swing.Spin, 3.2f); B.Telegraph(this, Shape.Circle, target, dir, 2.2f, 0, .9f, Make(10)); break;
            case Foe.Elite:
                switch (pattern++ % 3)
                {
                    case 0: Begin(.8f, Swing.Right, 1.6f); B.Telegraph(this, Shape.Cone, here, dir, 4, 1.1f, .8f, Make(14, true)); break;
                    case 1: Begin(1f, Swing.Overhead, 2.4f); B.Telegraph(this, Shape.Line, here, dir, 10, 2.2f, 1f, Make(16, true)); break;
                    default: Begin(1.2f, Swing.Spin, 3f); B.Telegraph(this, Shape.Circle, here, dir, 4.5f, 0, 1.2f, Make(18, true)); break;
                }
                break;
            case Foe.Clone: CloneAttack(here, dir, dist); break;
            case Foe.Titan: TitanAttack(here, dir, target, dist); break;
            case Foe.Catalyst: CatalystAttack(here, dir, target); break;
        }
    }

    void Ultimate(float time)
    {
        ultimateCd = 16;
        ChargingUltimate = true;
        Begin(time, Swing.Overhead, 4);
        B.Say("Ultimate incoming - BURST to clash!", Colors.Red);
        B.Vfx.Pillar(Position, Radius * 2, 7, Fighters.Of(Element).Color, time);
        var d = Make(40, true);
        B.Telegraph(this, Shape.Circle, B.Active.Position, Facing, 6.5f, 0, time, d, () =>
        {
            if (!IsInstanceValid(this) || Dead) return;
            ChargingUltimate = false;
            B.Vfx.Burst(Vfx.Ball, B.Active.Position + Vector3.Up, Fighters.Of(Element).Color, 1, 7, .5f);
        });
    }

    void CloneAttack(Vector3 here, Vector3 dir, float dist)
    {
        var def = Fighters.Of(Element);
        if (ultimateCd <= 0 && Hp < MaxHp * .7f) { Ultimate(2f); return; }
        if (pattern++ % 4 == 3 || dist > 5)
        {
            Begin(.6f, Swing.Thrust, 2f);
            B.After(.55f, () =>
            {
                if (!IsInstanceValid(this) || Dead || Disabled) return;
                for (int i = -1; i <= 1; i++) B.Shoot(Center, (B.Active.Center - Center).Rotated(Vector3.Up, i * .22f), 13, .45f, Make(10), false);
            });
        }
        else
        {
            var h = def.Combo[pattern % def.Combo.Length];
            Begin(.5f, h.Swing, 1.1f);
            B.Telegraph(this, h.Arc <= -1 ? Shape.Circle : Shape.Cone, here, dir, h.Reach + .5f, 1f, .5f, Make(12));
        }
    }

    void TitanAttack(Vector3 here, Vector3 dir, Vector3 target, float dist)
    {
        float quick = Phase > 1 ? .8f : 1;
        int kind = dist > 10 ? 3 : pattern++ % (Phase > 1 ? 6 : 4);
        switch (kind)
        {
            case 0: Begin(1.3f * quick, Swing.Overhead, 2.6f); B.Telegraph(this, Shape.Circle, here + dir * 4, dir, 5, 0, 1.3f * quick, Make(24, true)); break;
            case 1: Begin(1.2f * quick, Swing.Right, 2.4f); B.Telegraph(this, Shape.Cone, here, dir, 9, 1.3f, 1.2f * quick, Make(20, true)); break;
            case 2: Begin(1.4f * quick, Swing.Spin, 3f); B.Telegraph(this, Shape.Donut, here, dir, 14, 5, 1.4f * quick, Make(22, true)); break;
            case 3:
                Begin(1.2f, Swing.Thrust, 2.8f);
                for (int i = 0; i < 4; i++)
                {
                    int k = i;
                    B.After(i * .35f, () => { if (IsInstanceValid(this) && !Dead) { var p = B.Active.Position; p.Y = 0; B.Telegraph(this, Shape.Circle, p, dir, 2.5f, 0, 1f, Make(15), () => B.Vfx.Pillar(p, 1.6f, 5, Fighters.Of(Element).Color)); } });
                }
                break;
            case 4:
                Begin(1.3f, Swing.Overhead, 3f);
                for (int i = -1; i <= 1; i++) B.Telegraph(this, Shape.Line, here, dir.Rotated(Vector3.Up, i * .6f), 24, 3, 1.3f, Make(22, true));
                break;
            default:
                Begin(1.1f, Swing.Right, 3f);
                var grab = Make(12, true); grab.Root = 2f; grab.Knock = 0;
                B.Telegraph(this, Shape.Line, here, dir, 8, 2.5f, 1.1f, grab);
                B.After(1.9f, () => { if (IsInstanceValid(this) && !Dead && B.Active.Rooted > 0) B.Telegraph(this, Shape.Circle, B.Active.Position, dir, 3, 0, .7f, Make(26, true)); });
                break;
        }
    }

    void CatalystAttack(Vector3 here, Vector3 dir, Vector3 target)
    {
        // The Catalyst cycles through elements, so the right counter keeps changing.
        Element = (Element)((pattern * 3 + Phase) % 10);
        rig.Aura(Fighters.Of(Element).Color);
        if (ultimateCd <= 0 && Phase > 1) { Ultimate(2.2f); return; }
        switch (pattern++ % (Phase > 2 ? 5 : 4))
        {
            case 0:
                Begin(1f, Swing.Spin, 2.6f);
                B.After(.9f, () => { if (IsInstanceValid(this) && !Dead) for (int i = 0; i < 12; i++) B.Shoot(here + Vector3.Up, Vector3.Forward.Rotated(Vector3.Up, i * Mathf.Tau / 12), 8 + Phase, .5f, Make(11), false, false, 4); });
                break;
            case 1:
                Begin(1.1f, Swing.Thrust, 2.4f);
                for (int i = 0; i < 3 + Phase; i++) { var p = i == 0 ? target : target + new Vector3(0, 0, 3 + i).Rotated(Vector3.Up, i * 2.3f); B.Telegraph(this, Shape.Circle, p, dir, 2.6f, 0, 1.1f + i * .12f, Make(16), () => B.Vfx.Pillar(p, 1.8f, 7, Fighters.Of(Element).Color)); }
                break;
            case 2:
                Begin(1.3f, Swing.Overhead, 2.8f);
                for (int i = 0; i < 4; i++) B.Telegraph(this, Shape.Line, here, dir.Rotated(Vector3.Up, i * Mathf.Pi / 2), 26, 3, 1.3f, Make(20, true));
                break;
            case 3:
                Begin(.8f, Swing.Right, 2f);
                for (int i = -2; i <= 2; i++) B.Shoot(Center, (B.Active.Center - Center).Rotated(Vector3.Up, i * .2f), 12, .55f, Make(10), false, false, 3);
                break;
            default:
                // Arena-wide: only the green circle is safe.
                Begin(2.2f, Swing.Overhead, 4f);
                var safe = new Vector3(0, 0, 6).Rotated(Vector3.Up, GD.Randf() * Mathf.Tau);
                B.Say("Reach the green circle!", Colors.LawnGreen);
                B.Telegraph(this, Shape.Donut, safe, dir, 48, 3.2f, 2.2f, Make(38, true));
                break;
        }
    }
}
