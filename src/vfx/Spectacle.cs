using System;
using System.Collections.Generic;
using Godot;

/// Larger set-piece effects for skills, ultimates and arena impacts: eruptions, flames, sigils,
/// domes, cyclones, falling weapons and debris. All cosmetic, short-lived and budgeted.
public partial class Vfx
{
    class Show { public Node3D Node; public float T, Delay, Life; public Action<Node3D, float> Run; public Action Start; }
    readonly List<Show> shows = new();
    static int ShowCap => new[] { 70, 150, 240 }[Save.Data.Quality];
    static Mesh rockSpike, crystal, chunk, disc, dome, thorn, blade;
    static Shader domeShader;

    static float Rand(float a, float b) => (float)GD.RandRange(a, b);
    static float Out(float k) => 1 - (1 - k) * (1 - k);

    static void Meshes()
    {
        if (crystal != null) return;
        crystal = new CylinderMesh { TopRadius = 0, BottomRadius = .42f, Height = 1, RadialSegments = 5, Rings = 1 };
        chunk = new BoxMesh { Size = Vector3.One };
        rockSpike = new CylinderMesh { TopRadius = .2f, BottomRadius = .55f, Height = 1, RadialSegments = 6, Rings = 1 };
        thorn = new CylinderMesh { TopRadius = 0, BottomRadius = .2f, Height = 1, RadialSegments = 6, Rings = 1 };
        blade = new PrismMesh { Size = new Vector3(.34f, 1, .07f) };
        disc = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = .02f, RadialSegments = 36, Rings = 1 };
        dome = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 32, Rings = 16 };
        domeShader = new Shader { Code = @"
shader_type spatial;
render_mode cull_disabled, unshaded, blend_add, depth_draw_never;
uniform vec4 tint : source_color;
void fragment() {
    float f = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 2.0);
    ALBEDO = tint.rgb; ALPHA = tint.a * f * f * 0.6;
}" };
    }

    /// Runs `update(node, k)` with k from 0 to 1 over the effect's life, then frees the node.
    void Stage(Node3D node, float life, Action<Node3D, float> update, float delay = 0, Action start = null)
    {
        if (shows.Count >= ShowCap) { shows[0].Node.QueueFree(); shows.RemoveAt(0); }
        node.Visible = delay <= 0;
        AddChild(node);
        shows.Add(new Show { Node = node, Life = life, Run = update, Delay = delay, Start = start });
        if (delay <= 0) { start?.Invoke(); update(node, 0); }
    }

    static MeshInstance3D Piece(Mesh mesh, Material m, Node3D parent = null)
    {
        var n = new MeshInstance3D { Mesh = mesh, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent?.AddChild(n);
        return n;
    }

    void StageShows(float dt)
    {
        for (int i = shows.Count - 1; i >= 0; i--)
        {
            var s = shows[i];
            if (s.Delay > 0)
            {
                if ((s.Delay -= dt) > 0) continue;
                s.Node.Visible = true;
                s.Start?.Invoke();
            }
            s.T += dt;
            if (s.T >= s.Life) { s.Node.QueueFree(); shows.RemoveAt(i); continue; }
            s.Run(s.Node, s.T / s.Life);
        }
    }

    /// A solid spike that bursts out of the ground, holds, then sinks. Used for ice, stone and thorns.
    public void Erupt(Vector3 at, Color c, float height, float width, float life, float delay = 0, bool stone = false, float lean = .28f)
    {
        Meshes();
        var mat = stone ? Rig.Mat(c.Darkened(.25f), .9f) : Rig.Mat(c, .12f, .25f, .7f);
        var root = new Node3D { Position = at, Rotation = new Vector3(Rand(-lean, lean), Rand(0, 6.3f), Rand(-lean, lean)) };
        var spike = Piece(stone ? rockSpike : height > 2 * width ? crystal : thorn, mat, root);
        Stage(root, life, (_, k) =>
        {
            float grow = k < .12f ? k / .12f * 1.15f : k < .2f ? Mathf.Lerp(1.15f, 1, (k - .12f) / .08f) : k > .78f ? 1 - (k - .78f) / .22f : 1;
            spike.Scale = new Vector3(width, Mathf.Max(.01f, height * grow), width);
            spike.Position = new Vector3(0, height * grow * .5f - .05f, 0);
        }, delay, () => { Sparks(at + Vector3.Up * .3f, c); });
    }

    /// Tumbling chunks thrown out by heavy impacts.
    public void Debris(Vector3 at, Color c, int count, float power = 7, float size = .28f)
    {
        Meshes();
        var mat = Rig.Mat(c, .85f);
        for (int i = 0; i < count / (Save.Data.Quality == 0 ? 2 : 1); i++)
        {
            var root = new Node3D { Position = at };
            var rock = Piece(chunk, mat, root);
            rock.Scale = new Vector3(Rand(.5f, 1.3f), Rand(.4f, 1f), Rand(.5f, 1.3f)) * size;
            var v = new Vector3(Rand(-1, 1), Rand(.6f, 1.6f), Rand(-1, 1)) * power * Rand(.5f, 1);
            var spin = new Vector3(Rand(-9, 9), Rand(-9, 9), Rand(-9, 9));
            float life = Rand(.7f, 1.3f);
            Stage(root, life, (n, k) =>
            {
                float t = k * life;
                var p = at + v * t + new Vector3(0, -12 * t * t, 0);
                p.Y = Mathf.Max(.1f, p.Y);
                n.Position = p;
                n.Rotation = spin * t;
                n.Scale = Vector3.One * (k > .7f ? (1 - k) / .3f : 1);
            });
        }
    }

    /// A roaring column of particles: flames, spray, leaves, dark smoke.
    public void Flames(Vector3 at, Color c, float radius, float rise, float life, float size = .26f, bool additive = true, float delay = 0)
    {
        var ramp = new Gradient();
        ramp.Offsets = new[] { 0f, .25f, 1f };
        ramp.Colors = new[] { additive ? new Color(c.Lightened(.6f), .8f) : new Color(c, .9f), new Color(c, .65f), new Color(c.Darkened(.5f), 0) };
        var p = new CpuParticles3D
        {
            Position = at + Vector3.Up * .2f, Emitting = false, OneShot = true, Explosiveness = .55f, Lifetime = life,
            Amount = new[] { 14, 28, 46 }[Save.Data.Quality], Mesh = new SphereMesh { Radius = size * .5f, Height = size * 1.7f, RadialSegments = 5, Rings = 2 },
            MaterialOverride = Glow(Colors.White, additive), ColorRamp = ramp,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = radius, Direction = Vector3.Up, Spread = 25,
            InitialVelocityMin = rise * .4f, InitialVelocityMax = rise, Gravity = new Vector3(0, rise * .5f, 0),
            ScaleAmountMin = .5f, ScaleAmountMax = 1.6f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        Stage(p, life * 1.6f, (_, _) => { }, delay, () => p.Emitting = true);
    }

    /// Spinning magic circle under a caster or target.
    public void Sigil(Vector3 at, Color c, float radius, float life)
    {
        Meshes(); Init();
        var root = new Node3D { Position = new Vector3(at.X, .06f, at.Z) };
        var mat = Glow(new Color(c, .5f));
        var faint = Glow(new Color(c, .07f));
        Piece(disc, faint, root);
        Piece(Ring, mat, root).Scale = new Vector3(1, .12f, 1);
        Piece(Ring, mat, root).Scale = new Vector3(.66f, .12f, .66f);
        var line = new BoxMesh { Size = new Vector3(.025f, .02f, 1.64f) };
        for (int i = 0; i < 6; i++)
        {
            var bar = Piece(line, mat, root);
            float a = i * Mathf.Tau / 6;
            bar.Rotation = new Vector3(0, a, 0);
            bar.Position = new Vector3(Mathf.Cos(a), 0, -Mathf.Sin(a)) * .5f;
            var rune = Piece(blade, mat, root);
            rune.Position = new Vector3(Mathf.Sin(a), .02f, Mathf.Cos(a)) * .84f;
            rune.Rotation = new Vector3(Mathf.Pi / 2, a + Mathf.Pi, 0);
            rune.Scale = Vector3.One * .14f;
        }
        Stage(root, life, (n, k) =>
        {
            float s = radius * Mathf.Min(1, k * 6);
            n.Scale = new Vector3(s, 1, s);
            n.Rotation = new Vector3(0, k * life * 2.4f, 0);
            float fade = k > .75f ? (1 - k) / .25f : 1;
            mat.AlbedoColor = new Color(c, .5f * fade); faint.AlbedoColor = new Color(c, .07f * fade);
        });
    }

    /// Motes spiralling into the caster during a wind-up.
    public void Gather(Vector3 at, Color c, float life, float radius = 3.5f)
    {
        Meshes();
        var mat = Glow(new Color(c, .9f));
        var root = new Node3D { Position = at };
        int count = new[] { 10, 18, 28 }[Save.Data.Quality];
        var bits = new (MeshInstance3D node, float a, float y, float r)[count];
        for (int i = 0; i < count; i++) bits[i] = (Piece(crystal, mat, root), Rand(0, 6.3f), Rand(-.8f, 1.6f), Rand(.5f, 1) * radius);
        Stage(root, life, (_, k) =>
        {
            foreach (var (node, a, y, r) in bits)
            {
                float left = 1 - k * k, angle = a + k * 4;
                var p = new Vector3(Mathf.Cos(angle) * r * left, y * left, Mathf.Sin(angle) * r * left);
                node.Position = p;
                node.Basis = Aim(-p) * Basis.FromScale(new Vector3(.12f, .25f + k * .55f, .12f));
            }
        });
    }

    static Basis Aim(Vector3 dir)
    {
        var y = dir.LengthSquared() < .0001f ? Vector3.Up : dir.Normalized();
        var x = y.Cross(Mathf.Abs(y.Y) > .95f ? Vector3.Right : Vector3.Up).Normalized();
        return new Basis(x, y, x.Cross(y));
    }

    /// Expanding energy dome with a bright rim.
    public void Dome(Vector3 at, Color c, float radius, float life, float delay = 0)
    {
        Meshes();
        var mat = new ShaderMaterial { Shader = domeShader };
        var n = Piece(dome, mat);
        n.Position = at;
        Stage(n, life, (_, k) =>
        {
            n.Scale = Vector3.One * Mathf.Max(.05f, radius * Out(k));
            // Large domes surround the camera, so they are kept fainter.
            mat.SetShaderParameter("tint", new Color(c, .8f * (1 - k) * Mathf.Min(1, 4f / radius + .2f)));
        }, delay);
    }

    /// Funnel of tilted rings and leaves of light.
    public void Cyclone(Vector3 at, Color c, float radius, float height, float life)
    {
        Init(); Meshes();
        var root = new Node3D { Position = at };
        var mat = Glow(new Color(c, .45f));
        var rings = new MeshInstance3D[9];
        for (int i = 0; i < rings.Length; i++) rings[i] = Piece(Ring, mat, root);
        var shards = new MeshInstance3D[16];
        for (int i = 0; i < shards.Length; i++) shards[i] = Piece(blade, mat, root);
        Stage(root, life, (_, k) =>
        {
            float t = k * life, fade = Mathf.Min(1, Mathf.Min(k * 5, (1 - k) * 4));
            for (int i = 0; i < rings.Length; i++)
            {
                float h = i / (float)(rings.Length - 1), r = radius * (.3f + h * .85f) * fade;
                rings[i].Position = new Vector3(Mathf.Sin(t * 6 + i) * .25f, h * height, Mathf.Cos(t * 5 + i) * .25f);
                rings[i].Rotation = new Vector3(Mathf.Sin(t * 4 + i * 2) * .18f, t * 9 + i, Mathf.Cos(t * 3 + i) * .18f);
                rings[i].Scale = new Vector3(r, r * .5f, r);
            }
            for (int i = 0; i < shards.Length; i++)
            {
                float h = (i * .137f + t * .8f) % 1, a = t * 11 + i * 2.4f, r = radius * (.35f + h) * fade;
                shards[i].Position = new Vector3(Mathf.Cos(a) * r, h * height, Mathf.Sin(a) * r);
                shards[i].Rotation = new Vector3(0, -a, Mathf.Pi / 2);
                shards[i].Scale = Vector3.One * .45f * fade;
            }
        });
    }

    /// A blade or lance that drops from the sky and stays planted for a moment.
    public void Fall(Vector3 at, Color c, float length, float delay, bool metal = true)
    {
        Meshes();
        var mat = metal ? Rig.Mat(new Color("c8d4ea"), .2f, .85f, .15f) : Rig.Mat(c, .2f, .1f, 1.6f);
        var root = new Node3D { Position = at };
        var body = Piece(metal ? blade : crystal, mat, root);
        body.Scale = new Vector3(length * .5f, length, length * .5f);
        body.Rotation = new Vector3(Mathf.Pi + Rand(-.2f, .2f), Rand(0, 3), Rand(-.2f, .2f));
        bool landed = false;
        const float Life = 1.3f, Drop = .18f;
        Stage(root, Life, (_, k) =>
        {
            float t = k * Life;
            float y = t < Drop ? Mathf.Lerp(12, length * .42f, t / Drop) : length * .42f;
            body.Position = new Vector3(0, y, 0);
            if (t >= Drop && !landed) { landed = true; Sparks(at + Vector3.Up * .2f, c); Shockwave(at, 1.4f, c); }
            if (k > .8f) body.Scale = new Vector3(length * .5f, length, length * .5f) * ((1 - k) / .2f);
        }, delay, () => Line(at + Vector3.Up * 12, at + Vector3.Up, .1f, c, .25f));
    }

    /// Dark or bright ground scar left behind by a big hit.
    public void Scorch(Vector3 at, Color c, float radius, float life = 3f)
    {
        Meshes();
        var root = new Node3D { Position = new Vector3(at.X, .03f, at.Z) };
        var dark = Glow(new Color(0, 0, 0, .25f), false);
        var hot = Glow(new Color(c, .7f));
        Piece(disc, dark, root).Scale = new Vector3(radius * .6f, 1, radius * .6f);
        var line = new BoxMesh { Size = new Vector3(.07f, .02f, 1) };
        for (int i = 0; i < 11; i++)
        {
            float a = i * .59f + Rand(-.2f, .2f), len = radius * Rand(.5f, 1.15f);
            var crack = Piece(line, hot, root);
            crack.Position = new Vector3(Mathf.Sin(a), .02f, Mathf.Cos(a)) * len * .5f;
            crack.Rotation = new Vector3(0, a, 0);
            crack.Scale = new Vector3(1, 1, len);
        }
        Stage(root, life, (_, k) =>
        {
            float fade = k > .5f ? (1 - k) * 2 : 1;
            dark.AlbedoColor = new Color(0, 0, 0, .25f * fade);
            hot.AlbedoColor = new Color(c, .7f * Mathf.Max(0, 1 - k * 2.2f));
        });
    }

    /// A wall of water (or any element) rolling outward.
    public void Wave(Vector3 at, Color c, float radius, float height, float life, float delay = 0)
    {
        Init();
        var mat = Glow(new Color(c, .55f));
        var n = Piece(Column, mat);
        var foam = Piece(Ring, Glow(new Color(1, 1, 1, .7f)));
        var root = new Node3D { Position = at };
        root.AddChild(n); root.AddChild(foam);
        Stage(root, life, (_, k) =>
        {
            float r = Mathf.Max(.2f, radius * Out(k)), h = height * Mathf.Sin(Mathf.Pi * Mathf.Min(1, k * .9f + .05f));
            n.Scale = new Vector3(r, h, r);
            n.Position = new Vector3(0, h / 2, 0);
            foam.Scale = new Vector3(r * .66f, r * .1f, r * .66f);
            foam.Position = new Vector3(0, h, 0);
            mat.AlbedoColor = new Color(c, .55f * (1 - k));
        }, delay);
    }
}
