using System.Collections.Generic;
using Godot;

public enum Head { Spiky, Flowing, Hood, Helm, Crest, Horns, Bare }

/// Procedural articulated humanoid, animated in code. Forward is -Z.
public partial class Rig : Node3D
{
    static readonly Dictionary<string, StandardMaterial3D> cache = new();
    Node3D root, torso, armL, armR, legL, legR, cape, aura;
    readonly List<MeshInstance3D> meshes = new();
    StandardMaterial3D overlay;
    float clock, attackT, startup, recover, flash, cast;
    Swing swing;
    Color tint;
    bool overlayOn, hasTint;

    public static StandardMaterial3D Mat(Color c, float rough = .7f, float metal = 0, float glow = 0)
    {
        string key = $"{c.ToHtml()}{rough}{metal}{glow}";
        if (cache.TryGetValue(key, out var m)) return m;
        m = new StandardMaterial3D { AlbedoColor = c, Roughness = rough, Metallic = metal, RimEnabled = true, Rim = .5f, RimTint = .6f };
        if (glow > 0) { m.EmissionEnabled = true; m.Emission = c; m.EmissionEnergyMultiplier = glow; }
        return cache[key] = m;
    }

    MeshInstance3D Part(Node3D parent, Mesh mesh, Material mat, Vector3 at, Vector3? rot = null)
    {
        var n = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = at, Rotation = rot ?? Vector3.Zero };
        parent.AddChild(n);
        meshes.Add(n);
        return n;
    }

    static CapsuleMesh Cap(float r, float h) => new() { Radius = r, Height = h, RadialSegments = 12, Rings = 4 };
    static BoxMesh Box(float x, float y, float z) => new() { Size = new Vector3(x, y, z) };
    static SphereMesh Ball(float r) => new() { Radius = r, Height = r * 2, RadialSegments = 14, Rings = 8 };
    static CylinderMesh Cone(float top, float bottom, float h, int seg = 8) => new() { TopRadius = top, BottomRadius = bottom, Height = h, RadialSegments = seg };

    static Node3D Pivot(Node3D parent, Vector3 at)
    {
        var n = new Node3D { Position = at };
        parent.AddChild(n);
        return n;
    }

    public static Rig Build(Color main, Color dark, Weapon weapon, Head head, float bulk, float height, bool hasCape, bool armour = false)
    {
        var r = new Rig { Scale = new Vector3(1, height, 1) };
        var body = Mat(main, .55f, armour ? .6f : .05f);
        var trim = Mat(dark, .8f);
        var glow = Mat(main.Lightened(.3f), .3f, 0, 1.6f);
        var skin = Mat(new Color("d9a37c").Lerp(dark, .15f), .85f);
        r.root = Pivot(r, Vector3.Zero);
        r.torso = Pivot(r.root, new Vector3(0, .92f, 0));
        float w = .46f * bulk;
        r.Part(r.torso, Cap(.23f * bulk, .72f), body, new Vector3(0, .34f, 0));
        r.Part(r.torso, Box(w * .9f, .14f, .34f * bulk), trim, new Vector3(0, .05f, 0));
        r.Part(r.torso, Ball(.07f), glow, new Vector3(0, .42f, -.23f * bulk));
        var neck = Pivot(r.torso, new Vector3(0, .86f, 0));
        r.Part(neck, Ball(.2f), head == Head.Helm ? trim : skin, Vector3.Zero);
        r.Part(neck, Box(.24f, .045f, .05f), glow, new Vector3(0, .02f, -.185f));
        switch (head)
        {
            case Head.Spiky:
                for (int i = 0; i < 6; i++)
                    r.Part(neck, Cone(0, .1f, .3f, 5), body, new Vector3((i % 3 - 1) * .11f, .19f - (i / 3) * .03f, (i / 3) * .12f - .03f), new Vector3(.3f + (i / 3) * .5f, 0, -(i % 3 - 1) * .5f));
                break;
            case Head.Flowing:
                r.Part(neck, Ball(.23f), body, new Vector3(0, .05f, .05f));
                r.Part(neck, Cone(.14f, .04f, .7f), body, new Vector3(0, -.22f, .22f), new Vector3(-.35f, 0, 0));
                break;
            case Head.Hood:
                r.Part(neck, Cone(.03f, .28f, .42f, 10), trim, new Vector3(0, .15f, .05f), new Vector3(.25f, 0, 0));
                break;
            case Head.Helm:
                r.Part(neck, Box(.44f, .16f, .44f), body, new Vector3(0, .14f, 0));
                r.Part(neck, Box(.07f, .22f, .4f), glow, new Vector3(0, .27f, .02f));
                break;
            case Head.Crest:
                r.Part(neck, Cone(0, .09f, .45f, 4), glow, new Vector3(0, .3f, 0));
                for (int s = -1; s <= 1; s += 2) r.Part(neck, Cone(0, .07f, .3f, 4), body, new Vector3(s * .17f, .2f, 0), new Vector3(0, 0, -s * .6f));
                break;
            case Head.Horns:
                for (int s = -1; s <= 1; s += 2) r.Part(neck, Cone(0, .08f, .42f, 6), trim, new Vector3(s * .17f, .22f, 0), new Vector3(.2f, 0, -s * .7f));
                break;
        }
        for (int s = -1; s <= 1; s += 2)
        {
            var arm = Pivot(r.torso, new Vector3(s * (.3f * bulk + .05f), .58f, 0));
            if (s < 0) r.armL = arm; else r.armR = arm;
            r.Part(arm, Ball((armour ? .2f : .13f) * bulk), armour ? body : trim, Vector3.Zero);
            r.Part(arm, Cap(.085f * bulk, .66f), trim, new Vector3(0, -.3f, 0));
            r.Part(arm, Cap(.11f * bulk, .3f), body, new Vector3(0, -.48f, 0));
            r.Part(arm, Ball(.1f * bulk), skin, new Vector3(0, -.66f, 0));
            var leg = Pivot(r.root, new Vector3(s * .15f * bulk, .94f, 0));
            if (s < 0) r.legL = leg; else r.legR = leg;
            r.Part(leg, Cap(.12f * bulk, .9f), trim, new Vector3(0, -.44f, 0));
            r.Part(leg, Box(.22f * bulk, .24f, .36f * bulk), body, new Vector3(0, -.82f, -.05f));
        }
        if (hasCape)
        {
            r.cape = Pivot(r.torso, new Vector3(0, .66f, .24f * bulk));
            r.Part(r.cape, Cone(.22f, .42f, 1.05f, 8), body, new Vector3(0, -.5f, .03f)).Scale = new Vector3(bulk, 1, .18f);
        }
        r.AddWeapon(weapon, body, trim, glow);
        return r;
    }

    void AddWeapon(Weapon w, Material body, Material trim, Material glow)
    {
        var hand = Pivot(armR, new Vector3(0, -.66f, 0));
        hand.Rotation = new Vector3(1.1f, 0, 0);
        var steel = Mat(new Color("d6dce6"), .25f, .85f);
        switch (w)
        {
            case Weapon.Gauntlets:
                Part(hand, Box(.26f, .28f, .28f), body, Vector3.Zero); Part(hand, Ball(.12f), glow, new Vector3(0, -.16f, 0));
                var other = Pivot(armL, new Vector3(0, -.66f, 0));
                Part(other, Box(.26f, .28f, .28f), body, Vector3.Zero); Part(other, Ball(.12f), glow, new Vector3(0, -.16f, 0));
                break;
            case Weapon.Trident:
            case Weapon.Spear:
                Part(hand, Cone(.035f, .035f, 2f), trim, new Vector3(0, -.5f, 0));
                Part(hand, Cone(.09f, 0, .5f, 4), glow, new Vector3(0, -1.7f, 0));
                if (w == Weapon.Trident)
                    for (int s = -1; s <= 1; s += 2) Part(hand, Cone(.05f, 0, .34f, 4), glow, new Vector3(s * .17f, -1.6f, 0));
                break;
            case Weapon.Daggers:
                Part(hand, Cone(.07f, 0, .6f, 4), glow, new Vector3(0, -.38f, 0));
                var left = Pivot(armL, new Vector3(0, -.66f, 0)); left.Rotation = new Vector3(1.1f, 0, 0);
                Part(left, Cone(.07f, 0, .6f, 4), glow, new Vector3(0, -.38f, 0));
                break;
            case Weapon.Staff:
                Part(hand, Cone(.045f, .045f, 1.9f), trim, new Vector3(0, -.4f, 0));
                Part(hand, Ball(.15f), glow, new Vector3(0, -1.4f, 0));
                break;
            case Weapon.Hammer:
                Part(hand, Cone(.06f, .06f, 1.3f), trim, new Vector3(0, -.5f, 0));
                Part(hand, Box(.75f, .42f, .42f), body, new Vector3(0, -1.2f, 0));
                break;
            case Weapon.Fans:
                Part(hand, Cone(.42f, .05f, .5f, 3), glow, new Vector3(0, -.3f, 0)).Scale = new Vector3(1, 1, .12f);
                var fan = Pivot(armL, new Vector3(0, -.66f, 0));
                Part(fan, Cone(.42f, .05f, .5f, 3), glow, new Vector3(0, -.3f, 0)).Scale = new Vector3(1, 1, .12f);
                break;
            case Weapon.Sword:
                Part(hand, Box(.34f, .06f, .1f), trim, new Vector3(0, -.14f, 0));
                Part(hand, Box(.11f, 1.2f, .03f), glow, new Vector3(0, -.77f, 0));
                break;
            case Weapon.Scythe:
                Part(hand, Cone(.04f, .04f, 1.9f), trim, new Vector3(0, -.45f, 0));
                Part(hand, Cone(0, .12f, .95f, 4), glow, new Vector3(0, -1.35f, -.44f), new Vector3(-1.35f, 0, 0));
                break;
            case Weapon.Greatblade:
                Part(hand, Box(.5f, .1f, .14f), trim, new Vector3(0, -.16f, 0));
                Part(hand, Box(.34f, 1.5f, .08f), steel, new Vector3(0, -.94f, 0));
                Part(hand, Box(.06f, 1.3f, .1f), glow, new Vector3(0, -.9f, 0));
                break;
        }
    }

    public void Attack(Swing s, float windup, float follow) { swing = s; startup = Mathf.Max(.01f, windup); recover = Mathf.Max(.01f, follow); attackT = 0.0001f; }
    public void Cast(float time) => cast = time;
    public void Flash() => flash = .09f;
    public void Tint(Color? c) { hasTint = c.HasValue; tint = c ?? default; }
    public void CancelAttack() => attackT = 0;

    public void Aura(Color? color)
    {
        aura?.QueueFree();
        aura = null;
        if (color is not Color c) return;
        aura = Pivot(this, Vector3.Zero);
        var m = Vfx.Glow(new Color(c, .55f));
        var ring = new TorusMesh { InnerRadius = .7f, OuterRadius = .8f };
        aura.AddChild(new MeshInstance3D { Mesh = ring, MaterialOverride = m, Position = new Vector3(0, .1f, 0) });
        aura.AddChild(new MeshInstance3D { Mesh = ring, MaterialOverride = m, Position = new Vector3(0, 1.1f, 0), Rotation = new Vector3(.35f, 0, .2f) });
        for (int i = 0; i < 6; i++)
            aura.AddChild(new MeshInstance3D { Mesh = Cone(0, .1f, .5f, 4), MaterialOverride = m, Position = new Vector3(0, 1.3f, .9f).Rotated(Vector3.Up, i * Mathf.Tau / 6) });
    }

    static void Set(Node3D n, float x, float y = 0, float z = 0, float k = 1) => n.Rotation = n.Rotation.Lerp(new Vector3(x, y, z), k);

    public void Animate(float dt, float speed, bool airborne, bool dodging, bool charging)
    {
        clock += dt * (4 + speed * 9);
        float k = Mathf.Min(1, dt * 16);
        float run = Mathf.Clamp(speed, 0, 1);
        float s = Mathf.Sin(clock) * run;
        float breathe = Mathf.Sin(clock * .4f) * .03f;
        Set(torso, -run * .2f, s * .12f, 0, k);
        Set(armR, .3f - s * .9f, 0, .14f + breathe, k);
        Set(armL, .15f + s * .9f, 0, -.14f - breathe, k);
        Set(legL, -s * 1.0f, 0, 0, k);
        Set(legR, s * 1.0f, 0, 0, k);
        root.Position = new Vector3(0, Mathf.Abs(Mathf.Cos(clock)) * .07f * run + breathe * .3f, 0);
        float rootX = 0, rootY = 0;
        if (airborne) { Set(legL, .7f, 0, 0, k); Set(legR, -.2f, 0, 0, k); Set(armL, .5f, 0, -1f, k); }
        if (dodging) { rootX = -.6f; Set(armL, -.9f, 0, -.5f, k); Set(armR, -.9f, 0, .5f, k); }
        if (charging) { Set(armR, -.8f, 0, .5f, k); Set(torso, -.1f, -.7f, 0, k); root.Position += new Vector3(Mathf.Sin(clock * 9) * .02f, -.12f, 0); }
        if (cast > 0) { cast -= dt; Set(armR, 2.6f, 0, .5f, k * 2); Set(armL, 2.6f, 0, -.5f, k * 2); Set(torso, .2f, 0, 0, k); }

        if (attackT > 0)
        {
            attackT += dt;
            bool wind = attackT < startup;
            float p = wind ? attackT / startup : Mathf.Min(1, (attackT - startup) / Mathf.Min(.11f, recover));
            p = 1 - (1 - p) * (1 - p);
            switch (swing)
            {
                case Swing.Right:
                case Swing.Left:
                    float dir = swing == Swing.Right ? 1 : -1;
                    var arm = swing == Swing.Right ? armR : armL;
                    float yaw = wind ? -dir * 1.0f * p : Mathf.Lerp(-dir * 1.0f, dir * 1.0f, p);
                    torso.Rotation = new Vector3(-.1f, yaw, 0);
                    arm.Rotation = new Vector3(1.45f, 0, dir * (wind ? .9f : Mathf.Lerp(.9f, -.3f, p)));
                    break;
                case Swing.Thrust:
                    armR.Rotation = new Vector3(wind ? -.7f * p : Mathf.Lerp(-.7f, 1.6f, p), 0, .1f);
                    torso.Rotation = new Vector3(wind ? 0 : -.35f * p, wind ? -.6f * p : Mathf.Lerp(-.6f, .35f, p), 0);
                    break;
                case Swing.Overhead:
                    float a = wind ? Mathf.Lerp(.3f, 3.1f, p) : Mathf.Lerp(3.1f, .5f, p);
                    armR.Rotation = new Vector3(a, 0, .1f); armL.Rotation = new Vector3(a, 0, -.1f);
                    torso.Rotation = new Vector3(wind ? .3f * p : Mathf.Lerp(.3f, -.55f, p), 0, 0);
                    break;
                case Swing.Spin:
                    armR.Rotation = new Vector3(0, 0, 1.5f); armL.Rotation = new Vector3(0, 0, -1.5f);
                    rootY = wind ? -.9f * p : Mathf.Lerp(-.9f, Mathf.Tau, p);
                    break;
                case Swing.Kick:
                    legR.Rotation = new Vector3(wind ? -.8f * p : Mathf.Lerp(-.8f, 1.9f, p), 0, 0);
                    torso.Rotation = new Vector3(wind ? 0 : .35f * p, 0, 0);
                    break;
            }
            if (attackT > startup + recover) attackT = 0;
        }
        root.Rotation = new Vector3(Mathf.LerpAngle(root.Rotation.X, rootX, k), rootY, 0);
        if (cape != null) Set(cape, -.12f - run * .9f - (airborne ? .5f : 0) + Mathf.Sin(clock * 1.7f) * .06f, 0, 0, k * .5f);
        if (aura != null) aura.RotateY(dt * 4);
        Overlay(dt);
    }

    public void Overlay(float dt)
    {
        flash -= dt;
        bool want = flash > 0 || hasTint;
        if (want)
        {
            overlay ??= Vfx.Glow(Colors.White, false);
            overlay.AlbedoColor = flash > 0 && Save.Data.Flash ? new Color(1, 1, 1, .7f) : hasTint ? tint : new Color(1, .5f, .4f, .4f);
        }
        if (want == overlayOn) return;
        overlayOn = want;
        foreach (var m in meshes) m.MaterialOverlay = want ? overlay : null;
    }
}
