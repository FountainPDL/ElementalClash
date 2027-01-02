using System;
using System.Collections.Generic;
using Godot;

public enum Shape { Circle, Line, Cone, Donut }

/// One encounter: team, enemies, projectiles, zones, telegraphs, camera beats and win/lose rules.
public partial class Battle : Node3D
{
    public const float Bound = 20f;
    public Main Game;
    public Mode Mode;
    public Vfx Vfx;
    public Side Mine, Theirs;
    public Tutorial Tutorial;
    public float TimeLimit => (Encounter?.TimeLimit ?? 0) * Balance.TimeLimit;
    /// Something the player's fighter just did, for the tutorial to tick off.
    public void Did(Fighter f, string what) { if (f == Active) Tutorial?.Did(what); }
    public Fighter[] Team => Mine.Team;
    public int ActiveIndex => Mine.ActiveIndex;
    public Fighter Active => Mine.Active;
    public float TeamGauge => Mine.Gauge;
    public readonly List<Actor> Enemies = new();
    public float Elapsed;
    public int CutInIndex;
    public int Wave, Combo, BestCombo;
    float comboTime;
    public string Banner = "", Speaker = "", Dialogue = "", CutIn = "";
    public float BannerTime, DialogueTime, CutInTime;
    public Color BannerColor = Colors.White, CutInColor = Colors.White;
    public ChaseCamera Camera;
    public Actor Target;
    public bool Locked;
    public bool Over { get; private set; }
    public Encounter Encounter;
    public int ArenaIndex;
    int stage;
    float nextWave = 1.2f, slowTime;
    readonly Random rng = new();
    readonly Queue<Line> lines = new();

    class Shot { public Node3D Node; public Vector3 Vel; public float Life, R, Weight; public bool Friendly, Pierce; public Dmg D; public readonly HashSet<Actor> Seen = new(); }
    public ArenaView Arena;
    public class Zone { public Vector3 At; public float R, Life, Tick, Next; public Action<Zone> Run; }
    class Tele { public Shape Shape; public Vector3 At, Dir; public float Size, Width, T, Time; public Dmg D; public Actor Owner; public Node3D Node, Fill; public Action Done; }
    class Timer { public float T; public Action Run; }
    readonly List<Shot> shots = new();
    readonly List<Zone> zones = new();
    readonly List<Tele> teles = new();
    readonly List<Timer> timers = new();

    // Elemental technique clash between bursts.
    public bool Clashing;
    public float ClashPush, ClashTime;
    Actor clashFoe;

    public override void _Ready()
    {
        AddChild(Arena = new ArenaView { Def = Arenas.All[ArenaIndex] });
        AddChild(Vfx = new Vfx());
        bool versus = Mode is Mode.Versus or Mode.Tournament;
        var rule = Mode switch { Mode.Versus or Mode.Tournament => Encounter.Rule, Mode.BossRush or Mode.Domain => HealthRule.Growing, _ => HealthRule.Separate };
        var own = Encounter?.Own ?? Save.Data.Team;
        // Versus bars are deeper so a match has room for both players to answer; a lone fighter gets the most.
        float depth(int count) => !versus ? 1 : count == 1 ? 6 : 3.5f;
        Mine = Build(own, true, rule, depth(own.Length), 1, _ => 0);
        Active.Position = new Vector3(0, 0, 8);
        if (versus)
        {
            int level = 0;
            foreach (var i in own) level += Save.Level(i);
            level /= own.Length;
            Theirs = Build(Encounter.Rivals, false, rule, depth(Encounter.Rivals.Length) * Balance.FoeHealth, 1, _ => level);
            var brain = new Brain(this, Theirs, Encounter.Skill);
            foreach (var f in Theirs.Team) f.Brain = brain;
            var first = Theirs.Active;
            first.Position = new Vector3(0, 0, -8);
            first.Face(Active.Position - first.Position);
            Enemies.Add(first);
            Vfx.Pillar(first.Position, 1.2f, 4, first.Def.Color);
        }
        AddChild(Camera = new ChaseCamera { B = this });
        if (Encounter?.Lesson == true) Tutorial = new Tutorial(this);
        if (Mode == Mode.Training) Say(Tutorial != null ? "TUTORIAL" : "TRAINING", Colors.White);
        Audio.Music("battle");
    }

    Side Build(int[] picks, bool friendly, HealthRule rule, float depth, float damage, Func<int, int> level)
    {
        var s = new Side { Friendly = friendly, Rule = picks.Length > 1 ? rule : HealthRule.Separate, Team = new Fighter[picks.Length] };
        for (int i = 0; i < picks.Length; i++)
        {
            var f = new Fighter { B = this, Def = Fighters.All[picks[i]], Index = picks[i], Friendly = friendly, Side = s, HpScale = depth, DamageScale = damage,
                Level = friendly ? Save.Level(picks[i]) : level(i) };
            s.Team[i] = f;
            AddChild(f);
            f.Bench(i != 0);
        }
        s.Joined = s.Rule == HealthRule.Growing ? 1 : picks.Length;
        if (s.Rule != HealthRule.Separate)
        {
            float max = 0;
            for (int i = 0; i < s.Joined; i++) max += s.Team[i].MaxHp;
            s.Pool = new HealthPool { Hp = max, Max = max };
        }
        return s;
    }

    /// A growing team's next ally steps in: the bar extends by their health, already filled.
    void Join(Side s)
    {
        if (s.Pool == null || s.Joined >= s.Team.Length) return;
        var f = s.Team[s.Joined++];
        // The pool replaced each fighter's own bar, so work the newcomer's share out from their build.
        float add = f.OwnMaxHp;
        s.Pool.Max += add;
        s.Pool.Hp += add;
        s.JoinTimer = 0;
        s.Taken = 0;
        s.Hits = 0;
        Say($"{f.Def.Name.ToUpper()} JOINS{(s.Friendly ? "" : " THE RIVALS")}", f.Def.Color);
        Audio.Play("switch", .8f);
        Vfx.Pillar(s.Active.Position, 1.2f, 6, f.Def.Color, .6f);
    }

    /// Allies arrive as the fight develops: after enough hits, enough punishment, or simply time.
    void Grow(Side s, float dt)
    {
        if (s.Pool == null || s.Joined >= s.Team.Length) return;
        s.JoinTimer += dt;
        if (s.Hits >= 12 || s.Taken >= s.Pool.Max * .35f || s.JoinTimer >= 30) Join(s);
    }

    public void HealTeam(Side s, float v)
    {
        if (s.Pool != null) { s.Active.Heal(v); return; }
        foreach (var t in s.Team) if (!t.Dead) t.Heal(v);
    }

    public void Announce(string move, Fighter f, float time)
    {
        CutIn = move.ToUpper(); CutInColor = f.Def.Color; CutInTime = time; CutInIndex = f.Index;
    }

    public void Say(string text, Color c) { Banner = text; BannerColor = c; BannerTime = 1.4f; }
    public void After(float t, Action run) => timers.Add(new Timer { T = t, Run = run });
    public void Slow(float scale, float realSeconds) { Engine.TimeScale = scale; slowTime = realSeconds; }
    public override void _ExitTree() => Engine.TimeScale = 1;

    public void CountHit(Side s)
    {
        s.Hits++;
        s.Gauge = Mathf.Min(100, s.Gauge + .9f);
        if (!s.Friendly) return;
        Combo++; comboTime = 2.5f; BestCombo = Math.Max(BestCombo, Combo);
    }

    // ---------- queries ----------
    public Actor Nearest(Vector3 from, float range, Vector3? prefer = null, bool friendly = true)
    {
        if (!friendly)
        {
            // A rival's only opponent is the fighter you have on the field.
            var gap = Active.Position - from; gap.Y = 0;
            return !Active.Dead && gap.Length() - Active.Radius <= range ? Active : null;
        }
        if (Locked && Target != null && !Target.Dead && Target.Position.DistanceTo(from) < range + Target.Radius) return Target;
        Actor best = null;
        float score = float.MaxValue;
        foreach (var e in Enemies)
        {
            if (e.Dead) continue;
            var to = e.Position - from; to.Y = 0;
            float d = to.Length() - e.Radius;
            if (d > range) continue;
            if (prefer is Vector3 p && d > .5f) d *= 1.6f - to.Normalized().Dot(p);
            if (d < score) { score = d; best = e; }
        }
        return best;
    }

    public void CycleTarget()
    {
        if (Enemies.Count == 0) { Locked = false; return; }
        if (!Locked) { Target = Nearest(Active.Position, 60); Locked = Target != null; return; }
        int i = Enemies.IndexOf(Target);
        if (i == Enemies.Count - 1) { Locked = false; Target = null; }
        else Target = Enemies[i + 1];
    }

    /// Damages every foe of a side inside radius; minDot limits it to a cone around facing.
    public int Area(Vector3 at, float radius, Dmg d, bool friendly, Vector3 facing = default, float minDot = -1)
    {
        // Attacks carry into the scenery.
        if (d.Amount >= 9) Arena.Shatter(minDot > -1 ? at + facing * radius * .5f : at, minDot > -1 ? radius * .6f : radius, Vfx);
        int n = 0;
        foreach (var a in Foes(friendly))
        {
            var to = a.Position - at; to.Y = 0;
            float dist = to.Length();
            if (dist > radius + a.Radius || Mathf.Abs(a.Position.Y - at.Y) > 3.5f) continue;
            if (minDot > -1 && dist > a.Radius + .6f && to.Normalized().Dot(facing) < minDot) continue;
            a.TakeHit(d);
            n++;
        }
        return n;
    }

    public List<Actor> Foes(bool friendly)
    {
        var list = new List<Actor>();
        if (friendly) { foreach (var e in Enemies) if (!e.Dead) list.Add(e); }
        else if (!Active.Dead) list.Add(Active);
        return list;
    }

    // ---------- projectiles, zones, telegraphs ----------
    public void Shoot(Vector3 from, Vector3 dir, float speed, float radius, Dmg d, bool friendly, bool pierce = false, float life = 2f, float weight = 1f)
    {
        if (shots.Count > 60) return;
        var c = Fighters.Of(d.Element).Color;
        var node = new Node3D { Position = from };
        node.AddChild(new MeshInstance3D { Mesh = Vfx.Ball, MaterialOverride = Vfx.Glow(friendly ? c : c.Lerp(Colors.Red, .35f)), Scale = Vector3.One * radius });
        node.AddChild(new MeshInstance3D { Mesh = Vfx.Ball, MaterialOverride = Vfx.Glow(Colors.White), Scale = Vector3.One * radius * .45f });
        AddChild(node);
        shots.Add(new Shot { Node = node, Vel = dir.Normalized() * speed, R = radius, D = d, Friendly = friendly, Pierce = pierce, Life = life, Weight = weight * Reactions.Weight(d.Element) });
    }

    public void AddZone(Vector3 at, float radius, float life, float tick, Action<Zone> run) => zones.Add(new Zone { At = at, R = radius, Life = life, Tick = tick, Run = run });

    public void Hazard(Vector3 at, float radius, float life, Dmg d, bool friendly, float tick = .4f)
    {
        var c = Fighters.Of(d.Element).Color;
        AddZone(at, radius, life, tick, z =>
        {
            Vfx.Shockwave(z.At, z.R, new Color(c, .8f));
            var h = d; h.From = z.At;
            Area(z.At, z.R, h, friendly);
        });
    }

    public void Telegraph(Actor owner, Shape shape, Vector3 at, Vector3 dir, float size, float width, float time, Dmg d, Action done = null)
    {
        if (owner is Enemy) time *= Balance.Windup;
        var node = new Node3D { Position = new Vector3(at.X, .06f, at.Z) };
        var edge = Vfx.Glow(new Color(1, .25f, .1f, .28f), false);
        var fill = Vfx.Glow(new Color(1, .55f, .1f, .45f), false);
        Node3D inner = null;
        if (shape is Shape.Circle)
        {
            node.AddChild(Disc(size, edge));
            node.AddChild(inner = Disc(size, fill));
        }
        else if (shape == Shape.Donut)
        {
            node.AddChild(new MeshInstance3D { Mesh = Sector(width, size, Mathf.Pi), MaterialOverride = edge });
            node.AddChild(inner = new MeshInstance3D { Mesh = Sector(width, size, Mathf.Pi), MaterialOverride = fill });
            node.AddChild(Disc(width - .1f, Vfx.Glow(new Color(.3f, 1, .5f, .3f), false)));
        }
        else if (shape == Shape.Cone)
        {
            node.AddChild(new MeshInstance3D { Mesh = Sector(.1f, size, width), MaterialOverride = edge });
            node.AddChild(inner = new MeshInstance3D { Mesh = Sector(.1f, size, width), MaterialOverride = fill });
        }
        else
        {
            node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(width, .02f, size) }, Position = new Vector3(0, 0, -size / 2), MaterialOverride = edge });
            inner = new Node3D();
            inner.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(width, .03f, size) }, Position = new Vector3(0, 0, -size / 2), MaterialOverride = fill });
            node.AddChild(inner);
        }
        AddChild(node);
        if (dir.LengthSquared() > .001f) node.Rotation = new Vector3(0, Mathf.Atan2(-dir.X, -dir.Z), 0);
        teles.Add(new Tele { Shape = shape, At = at, Dir = dir.Normalized(), Size = size, Width = width, Time = time, D = d, Owner = owner, Node = node, Fill = inner, Done = done });
        Audio.Play("warn");
    }

    static MeshInstance3D Disc(float r, Material m) => new() { Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = .02f, RadialSegments = 32, Rings = 1 }, MaterialOverride = m };

    static Mesh Sector(float r0, float r1, float half)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= 32; i++)
        {
            float a = Mathf.Lerp(-half, half, i / 32f);
            var d = new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a));
            st.SetColor(Colors.White); st.AddVertex(d * r0);
            st.SetColor(Colors.White); st.AddVertex(d * r1);
        }
        return st.Commit();
    }

    bool Inside(Tele t, Actor a)
    {
        var to = a.Position - t.At; to.Y = 0;
        float d = to.Length(), r = a.Radius * .6f;
        return t.Shape switch
        {
            Shape.Circle => d < t.Size + r,
            Shape.Donut => d < t.Size + r && d > t.Width - .1f,
            Shape.Cone => d < t.Size + r && (d < 1 || to.Normalized().Dot(t.Dir) > Mathf.Cos(t.Width)),
            _ => to.Dot(t.Dir) > -r && to.Dot(t.Dir) < t.Size + r && (to - t.Dir * to.Dot(t.Dir)).Length() < t.Width / 2 + r,
        };
    }

    // ---------- reactions ----------
    public void React(Actor a, string name, Element first, Dmg d)
    {
        var c = Fighters.Of(d.Element).Color;
        bool friendly = !a.Friendly;
        Say(name, c.Lightened(.3f));
        if (friendly) Tutorial?.Did("react");
        Audio.Play("react");
        Vfx.Shockwave(a.Position, 3, Fighters.Of(first).Color);
        Vfx.Burst(Vfx.Ball, a.Center, new Color(c, .7f), .3f, 2.2f, .3f);
        var splash = new Dmg { Amount = 10, Element = d.Element, From = a.Position, NoReact = true, Knock = 3 };
        switch (name)
        {
            case "WILDFIRE": splash.Burn = 4; Area(a.Position, 3.5f, splash, friendly); break;
            case "STEAMBURST": splash.Knock = 9; Area(a.Position, 4f, splash, friendly); break;
            case "CONDUCT":
                int n = 0;
                foreach (var f in Foes(friendly))
                    if (f != a && f.Position.DistanceTo(a.Position) < 8 && n++ < 4) { Vfx.Bolt(a.Center, f.Center, c); f.TakeHit(splash); }
                break;
            case "DEEP FREEZE": a.Frozen = a.Boss ? .7f : 2.5f; break;
            case "OVERGROWTH": a.Rooted = a.Boss ? .6f : 2.5f; break;
            case "MAGMA BREAK": Hazard(a.Position, 2.5f, 2.5f, new Dmg { Amount = 6, Element = Element.Fire, NoReact = true, Burn = 1 }, friendly); break;
            case "SHRAPNEL": splash.Amount = 16; Area(a.Position, 4.5f, splash, friendly); break;
            case "MAGNETIZE": Pull(a.Position, 7, friendly, 10); break;
            case "ANNIHILATION": splash.Amount = 26; Area(a.Position, 4f, splash, friendly); Slow(.35f, .25f); break;
            case "UNRAVEL": a.Slowed = 3; a.Poise += a.PoiseMax * .3f; Pull(a.Position, 5, friendly, 7); break;
            case "ECLIPSE": splash.Amount = 22; Area(a.Position, 4f, splash, friendly); Slow(.35f, .25f); break;
            case "SCATTER":
                var spread = first == Element.Wind ? d.Element : first;
                foreach (var f in Foes(friendly))
                    if (f != a && f.Position.DistanceTo(a.Position) < 6) { f.Mark = spread; f.MarkTime = 5; f.TakeHit(splash); }
                break;
        }
    }

    public void Pull(Vector3 at, float radius, bool friendly, float power)
    {
        foreach (var a in Foes(friendly))
        {
            var to = at - a.Position; to.Y = 0;
            float d = to.Length();
            if (d < radius && d > 1.2f && !a.Boss) a.Knock = to.Normalized() * Mathf.Min(power, d * 4) / a.Weight;
        }
    }

    // ---------- team ----------
    public bool CanSwitch(Side s, int i) => i < s.Joined && i != s.ActiveIndex && !s.Team[i].Dead && s.SwitchCd <= 0 && !Over && !Clashing && s.Active.Frozen <= 0 && s.Active.Stun <= 0;

    public void Switch(int i) => Switch(Mine, i);

    public void Switch(Side s, int i, bool forced = false)
    {
        if (!forced && !CanSwitch(s, i)) return;
        var from = s.Active;
        var to = s.Team[i];
        s.ActiveIndex = i;
        if (s.Friendly) Tutorial?.Did("switch");
        to.Position = from.Position;
        to.Rotation = from.Rotation;
        to.Knock = Vector3.Zero;
        from.Bench(true);
        to.Bench(false);
        if (!s.Friendly)
        {
            Enemies.Remove(from);
            Enemies.Add(to);
            if (Target == from) Target = to;
        }
        s.SwitchCd = 1f;
        Audio.Play("switch");
        Vfx.Pillar(to.Position, .8f, 3, to.Def.Color);
        to.SwitchIn();
    }

    /// Reserve fighter drops in, performs an authored support move, and leaves.
    public bool CanAssist(Side s, int i) => i < s.Joined && i != s.ActiveIndex && !s.Team[i].Dead && s.Team[i].AssistCd <= 0 && !Over && !Clashing;

    public void Assist(int i) => Assist(Mine, i);

    public void Assist(Side s, int i)
    {
        if (!CanAssist(s, i)) return;
        var f = s.Team[i];
        f.AssistCd = 12;
        if (s.Friendly) Tutorial?.Did("assist");
        var me = s.Active;
        var e = Nearest(me.Position, 30, null, s.Friendly);
        var at = e?.Position ?? me.Position + me.Facing * 5;
        var rig = f.MakeRig();
        AddChild(rig);
        rig.Position = me.Position + me.Basis.X * 1.8f;
        var look = at - rig.Position;
        rig.Rotation = new Vector3(0, Mathf.Atan2(-look.X, -look.Z), 0);
        rig.Perform("skill", .25f, .75f);
        Vfx.Sigil(rig.Position, f.Def.Color, 1.3f, .9f);
        f.Puppet = rig;
        After(.9f, () => { f.Puppet = null; Vfx.Pillar(rig.Position, .7f, 2.5f, f.Def.Color, .3f); rig.QueueFree(); });
        Say(f.Def.Assist.ToUpper(), f.Def.Color);
        Audio.Play("skill_" + f.Def.Element.ToString().ToLowerInvariant(), 1.1f);
        After(.25f, () => AssistEffect(f, at));
    }

    void AssistEffect(Fighter f, Vector3 at)
    {
        var c = f.Def.Color;
        var me = f.Side.Active;
        bool side = f.Friendly;
        Dmg D(float amount) => new() { Amount = amount * f.Power, Element = f.Def.Element, From = at - me.Facing, Source = me, Poise = 25, Knock = 3 };
        var d = D(22);
        switch (f.Def.Element)
        {
            case Element.Fire: d.Burn = 4; Vfx.Pillar(at, 2.5f, 4, c); Area(at, 3, d, side); break;
            case Element.Water: HealTeam(f.Side, 18); Vfx.Pillar(me.Position, 1.4f, 4, c, .8f); Area(at, 3, D(10), side); break;
            case Element.Lightning:
                var prev = me.Center; int n = 0;
                foreach (var a in Foes(side)) if (n++ < 5) { Vfx.Bolt(prev, a.Center, c); prev = a.Center; a.TakeHit(D(14)); }
                break;
            case Element.Ice: d.Freeze = 2; me.Shield = Mathf.Max(me.Shield, 25); Vfx.Shockwave(at, 3.5f, c); Area(at, 3.5f, d, side); break;
            case Element.Nature: me.Heal(28); d.Root = 2.5f; Vfx.Shockwave(at, 4, c); Area(at, 4, d, side); break;
            case Element.Earth: me.Shield = 45; d.Launch = 10; Vfx.Pillar(at, 2, 3.5f, c); Area(at, 3, d, side); break;
            case Element.Wind: d.Launch = 13; d.Knock = 0; Pull(at, 7, side, 9); After(.2f, () => Area(at, 4, d, side)); Vfx.Pillar(at, 2.5f, 6, new Color(c, .5f), .7f); break;
            case Element.Light: d.Root = 1.5f; d.Poise = 45; Vfx.Burst(Vfx.Ball, at + Vector3.Up, c, 1, 6, .4f); Area(at, 6, d, side); break;
            case Element.Darkness: d.Root = 3f; d.Slow = 4; Hazard(at, 3, 3, D(5), side, .5f); Area(at, 3, d, side); break;
            case Element.Void: d.Slow = 3; Pull(at, 9, side, 14); Vfx.Burst(Vfx.Ball, at + Vector3.Up, new Color(.1f, 0, .2f, .9f), 3, .3f, .5f); After(.45f, () => { Vfx.Shockwave(at, 4, c); Area(at, 3.5f, d, side); }); break;
            case Element.Metal: me.Shield = 35; Pull(at, 6, side, 8); d.Poise = 60; After(.3f, () => { Vfx.Shockwave(at, 3.5f, c); Area(at, 3.5f, d, side); }); break;
        }
    }

    public bool TeamReady(Side s) => s.Gauge >= 100 && Fit(s).Length >= 2 && !Over && !Clashing;

    static Fighter[] Fit(Side s) => Array.FindAll(s.Team[..s.Joined], t => !t.Dead);

    public void TeamTechnique() => TeamTechnique(Mine);

    public void TeamTechnique(Side s)
    {
        if (!TeamReady(s) || s.Active.Disabled) return;
        s.Gauge = 0;
        var alive = Fit(s);
        var me = s.Active;
        var center = Nearest(me.Position, 30, null, s.Friendly)?.Position ?? me.Position;
        Announce("TRINITY CLASH", me, 1.4f);
        Audio.Play("awaken");
        me.Invulnerable = 2.6f;
        if (Save.Data.Cinematics && s.Friendly) { Camera.Orbit(center, 1.4f); Slow(.25f, 1.1f); }
        for (int i = 0; i < alive.Length; i++)
        {
            var f = alive[i];
            var rig = f.MakeRig();
            var at = center + new Vector3(0, 0, 5).Rotated(Vector3.Up, i * Mathf.Tau / alive.Length);
            After(i * .12f, () =>
            {
                AddChild(rig);
                rig.Position = at;
                var look = center - at;
                rig.Rotation = new Vector3(0, Mathf.Atan2(-look.X, -look.Z), 0);
                rig.Attack(Swing.Thrust, .3f, .5f);
                Vfx.Pillar(at, .8f, 3, f.Def.Color);
                After(.25f, () =>
                {
                    Vfx.Line(at + Vector3.Up, center + Vector3.Up, .5f, f.Def.Color, .4f);
                    Area(center, 7, new Dmg { Amount = 55 * f.Power, Element = f.Def.Element, From = center, Heavy = true, Poise = 60, Source = me }, s.Friendly);
                });
                After(.8f, rig.QueueFree);
            });
        }
        After(.75f, () => { Vfx.Burst(Vfx.Ball, center + Vector3.Up, new Color(1, 1, 1, .8f), 1, 8, .45f); Camera.Kick(.6f); Audio.Play("burst"); });
    }

    // ---------- burst clash ----------
    /// Called when the player bursts while a rival is charging its ultimate.
    public bool TryClash(Fighter f)
    {
        var foe = Enemies.Find(e => e.ChargingUltimate && !e.Dead);
        if (foe == null) return false;
        Clashing = true; clashFoe = foe; ClashPush = .5f; ClashTime = 3.5f;
        foe.CancelUltimate();
        // The clash replaces the ultimate, so its pending ground attack is removed.
        foreach (var t in teles.FindAll(t => t.Owner == foe)) { t.Node.QueueFree(); teles.Remove(t); }
        foe.Position = f.Position + f.Facing * 7;
        Say("TECHNIQUE CLASH - TAP ATTACK!", Colors.Gold);
        Audio.Play("awaken");
        return true;
    }

    public void ClashTap() => ClashPush += .035f;

    void UpdateClash(float dt)
    {
        var me = Active;
        ClashTime -= dt;
        // Element advantage (a reaction pair) pushes in your favour; bosses push harder.
        float advantage = Reactions.React(clashFoe.Element, me.Def.Element).mult > 1 ? .5f : 1f;
        ClashPush -= dt * (clashFoe.Boss ? .17f : .13f) * advantage;
        var a = me.Center; var b = clashFoe.Center;
        var mid = a.Lerp(b, Mathf.Clamp(ClashPush, .1f, .9f));
        Vfx.Line(a, mid, .45f, me.Def.Color, .08f);
        Vfx.Line(mid, b, .45f, Fighters.Of(clashFoe.Element).Color, .08f);
        Vfx.Sparks(mid, Colors.White);
        Camera.Kick(.12f);
        if (ClashTime > 0 && ClashPush is > 0 and < 1) return;
        Clashing = false;
        bool won = ClashPush >= .5f;
        var loser = won ? (Actor)clashFoe : me;
        Vfx.Burst(Vfx.Ball, loser.Center, Colors.White, .5f, 7, .45f);
        Audio.Play("burst");
        Camera.Kick(.7f);
        Say(won ? "CLASH WON" : "CLASH LOST", won ? Colors.Gold : Colors.Red);
        if (won) clashFoe.TakeHit(new Dmg { Amount = Mathf.Max(160, clashFoe.MaxHp * .2f), Element = me.Def.Element, From = a, Heavy = true, Poise = 999, Knock = 14, Source = me });
        else me.TakeHit(new Dmg { Amount = 45, Element = clashFoe.Element, From = b, Heavy = true, Knock = 14, Source = clashFoe });
    }

    // ---------- flow ----------
    public void Spawn(Foe kind, Vector3 at, float scale)
    {
        var e = Enemy.Create(this, kind, scale, Encounter?.Element);
        e.Position = at;
        Enemies.Add(e);
        AddChild(e);
        e.Face(Active.Position - at);
        Vfx.Pillar(at, e.Radius * 2, 4, Fighters.Of(e.Element).Color);
        if (e.Boss) { Audio.Music("boss"); Camera.Orbit(at, 1.8f); Say(e.Title.ToUpper(), Colors.Orange); }
    }

    public void Fallen(Enemy e)
    {
        Enemies.Remove(e);
        if (Target == e) { Target = null; Locked = false; }
        Vfx.Burst(Vfx.Ball, e.Center, new Color(Fighters.Of(e.Element).Color, .8f), .3f, e.Boss ? 9 : 1.8f, e.Boss ? .9f : .35f);
        Audio.Play("ko");
        foreach (var t in Team) if (!t.Dead) t.Xp(e.Boss ? 60 : 6);
        if (Enemies.Count == 0) { nextWave = 1.4f; if (Mode != Mode.Training) { Slow(.25f, e.Boss ? 1.2f : .45f); Camera.Orbit(e.Position, e.Boss ? 1.6f : .6f); } }
        e.QueueFree();
    }

    public void FighterDown(Fighter f)
    {
        var s = f.Side;
        Audio.Play("ko");
        if (s.Pool != null)
        {
            // One bar, one defeat.
            foreach (var t in s.Team) t.Dead = true;
            Lost(s);
            return;
        }
        Say($"{f.Def.Name} is down", s.Friendly ? Colors.Red : Colors.Gold);
        for (int i = 1; i < s.Team.Length; i++)
        {
            int n = (s.ActiveIndex + i) % s.Team.Length;
            if (!s.Team[n].Dead) { After(.6f, () => { if (!s.Team[n].Dead && !Over) { Switch(s, n, true); s.Team[n].Invulnerable = 1.5f; } }); return; }
        }
        Lost(s);
    }

    void Lost(Side s)
    {
        if (s.Friendly) { Finish(false); return; }
        var last = s.Active;
        Say("K.O.", Colors.Gold);
        Vfx.Burst(Vfx.Ball, last.Center, new Color(last.Def.Color, .8f), .3f, 6, .6f);
        Enemies.Remove(last);
        Target = null; Locked = false;
        Slow(.25f, 1.2f);
        Camera.Orbit(last.Position, 1.4f);
        foreach (var t in Team) t.Xp(80 * s.Team.Length);
        Finish(true);
    }

    void Finish(bool won)
    {
        if (Over) return;
        Over = true;
        var s = Save.Data;
        if (Mode == Mode.Survival) s.BestWave = Math.Max(s.BestWave, Wave - 1);
        Save.Write();
        Curtain(won);
        After(2.4f, () => Game.Results(won, this));
    }

    /// The winner strikes a pose and the loser goes down.
    void Curtain(bool won)
    {
        var hero = Active;
        if (won && !hero.Dead) hero.Rig.Finale("victory");
        else if (!won) { hero.Visible = true; hero.Rig.Finale("defeat"); }
        var rival = Theirs?.Active;
        if (rival == null) return;
        if (won) { rival.Visible = true; rival.Rig.Finale("defeat"); }
        else if (!rival.Dead) rival.Rig.Finale("victory");
    }

    void SpawnNext()
    {
        if (Mode == Mode.Training)
        {
            for (int i = -1; i <= 1; i++) Spawn(Foe.Dummy, new Vector3(i * 4, 0, -2), 1);
            return;
        }
        if (Theirs != null) return;
        Foe[] wave;
        float scale;
        if (Mode == Mode.Survival) { wave = Encounters.Survival(Wave + 1, rng); scale = 1 + Wave * .08f; }
        else
        {
            if (stage >= Encounter.Waves.Length) { Finish(true); return; }
            wave = Encounter.Waves[stage++];
            scale = Mode == Mode.Arcade ? 1 + System.Array.IndexOf(Encounters.Arcade, Encounter) * .08f
                : Mode == Mode.BossRush ? 1.2f : Encounter.Power;
        }
        Wave++;
        if (wave.Length == 0) return;
        Say($"WAVE {Wave}", Colors.White);
        float turn = (float)rng.NextDouble() * Mathf.Tau;
        for (int i = 0; i < wave.Length; i++)
        {
            var at = new Vector3(0, 0, wave.Length == 1 ? 9 : 13).Rotated(Vector3.Up, turn + i * Mathf.Tau / wave.Length);
            if (at.DistanceTo(Active.Position) < 6) at = -at;
            Spawn(wave[i], at, scale);
        }
        if (Wave > 1) HealTeam(Mine, Balance.WaveHeal);
    }

    public void Intro()
    {
        if (Encounter == null) return;
        foreach (var l in Encounter.Intro) lines.Enqueue(l);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        float real = dt / (float)Math.Max(.05, Engine.TimeScale);
        if (slowTime > 0 && (slowTime -= real) <= 0) Engine.TimeScale = 1;
        BannerTime -= real; CutInTime -= real;
        if ((DialogueTime -= real) <= 0)
        {
            Dialogue = "";
            if (lines.TryDequeue(out var l)) { Speaker = l.Speaker; Dialogue = l.Text; DialogueTime = 3.5f; }
        }
        for (int i = timers.Count - 1; i >= 0; i--)
        {
            var t = timers[i];
            if ((t.T -= dt) > 0) continue;
            timers.RemoveAt(i);
            t.Run();
        }
        if (Over) return;
        Elapsed += dt;
        Tutorial?.Update(dt);
        if (TimeLimit > 0 && Elapsed > TimeLimit) { Say("TIME UP", Colors.Red); Finish(false); return; }
        if ((comboTime -= dt) <= 0) Combo = 0;
        foreach (var s in new[] { Mine, Theirs })
        {
            if (s == null) continue;
            s.SwitchCd -= dt;
            foreach (var f in s.Team) f.Cooldowns(dt);
            if (!Clashing) Grow(s, dt);
        }
        if (Clashing) { UpdateClash(dt); return; }
        if (Theirs == null && Enemies.Count == 0 && (nextWave -= dt) <= 0) { nextWave = 2; SpawnNext(); }
        if (Mode == Mode.Training) { Active.Energy = Mathf.Min(100, Active.Energy + dt * 15); Active.Awaken = Mathf.Min(100, Active.Awaken + dt * 10); Mine.Gauge = Mathf.Min(100, Mine.Gauge + dt * 10); }
        UpdateShots(dt);
        for (int i = zones.Count - 1; i >= 0; i--)
        {
            var z = zones[i];
            z.Life -= dt;
            if ((z.Next -= dt) <= 0) { z.Next = z.Tick; z.Run(z); }
            if (z.Life <= 0) zones.Remove(z);
        }
        for (int i = teles.Count - 1; i >= 0; i--)
        {
            var t = teles[i];
            // A dead, frozen or broken attacker loses its attack: interrupting is counterplay.
            bool cancel = t.Owner != null && (!IsInstanceValid(t.Owner) || t.Owner.Dead || t.Owner.Frozen > 0 || t.Owner.Broken > 0);
            if (!cancel)
            {
                t.T += dt;
                if (t.Fill != null) { float k = Mathf.Clamp(t.T / t.Time, .02f, 1); t.Fill.Scale = t.Shape == Shape.Line ? new Vector3(1, 1, k) : t.Shape == Shape.Donut ? Vector3.One : new Vector3(k, 1, k); }
                if (t.T < t.Time) continue;
                var d = t.D; d.From = t.At;
                if (Inside(t, Active)) Active.TakeHit(d);
                Vfx.Shockwave(t.At, Mathf.Min(t.Size, 7), Fighters.Of(d.Element).Color);
                if (d.Heavy) { Camera.Kick(.25f); Audio.Play("heavy", .8f); }
                t.Done?.Invoke();
            }
            t.Node.QueueFree();
            teles.Remove(t);
        }
    }

    void UpdateShots(float dt)
    {
        // Technique clashes: opposing projectiles meet; the heavier one breaks through.
        for (int i = shots.Count - 1; i >= 0; i--)
            for (int j = i - 1; j >= 0; j--)
            {
                var a = shots[i]; var b = shots[j];
                if (a.Friendly == b.Friendly || a.Life <= 0 || b.Life <= 0 || a.Node.Position.DistanceTo(b.Node.Position) > a.R + b.R) continue;
                float wa = a.Weight * a.R, wb = b.Weight * b.R;
                float adv = Reactions.React(a.D.Element, b.D.Element).mult;
                if (adv > 1) { if (a.Friendly) wa *= adv; else wb *= adv; }
                if (wa >= wb * .85f) b.Life = 0;
                if (wb >= wa * .85f) a.Life = 0;
                Vfx.Sparks(a.Node.Position, Colors.White);
                Vfx.Shockwave(a.Node.Position - Vector3.Up, 1.5f, Colors.White);
                Audio.Play("react", 1.4f);
            }
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.Life -= dt;
            s.Node.Position += s.Vel * dt;
            if (s.Life > 0)
                foreach (var a in Foes(s.Friendly))
                {
                    var to = a.Center - s.Node.Position;
                    if (s.Seen.Contains(a) || new Vector2(to.X, to.Z).Length() > s.R + a.Radius || Mathf.Abs(to.Y) > a.Tall) continue;
                    s.Seen.Add(a);
                    var d = s.D; d.From = s.Node.Position - s.Vel.Normalized();
                    a.TakeHit(d);
                    if (!s.Pierce) { s.Life = 0; break; }
                }
            if (s.Life > 0 && s.Node.Position.Length() < Bound + 4) continue;
            Vfx.Sparks(s.Node.Position, Fighters.Of(s.D.Element).Color);
            s.Node.QueueFree();
            shots.RemoveAt(i);
        }
    }
}
