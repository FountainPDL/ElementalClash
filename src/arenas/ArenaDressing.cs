using System;
using System.Collections.Generic;
using Godot;

/// The layered set around the fighting circle: outer ground, towering enclosure, falls, banners,
/// flames, ground clutter and breakable objects, followed by a static batching pass.
public partial class ArenaView
{
    record Breakable(Node3D Node, Vector3 At, Color Chip, float Radius);
    readonly List<Breakable> breakables = new();
    readonly List<Node3D> keep = new();

    const string FallCode = @"
shader_type spatial;
render_mode cull_disabled, unshaded;
uniform vec3 a : source_color; uniform vec3 b : source_color; uniform float speed; uniform float alpha;
uniform sampler2D noise : repeat_enable;
void fragment() {
    float n = texture(noise, vec2(UV.x * 1.3, UV.y * 0.35 - TIME * speed)).r;
    float m = texture(noise, vec2(UV.x * 3.1 + 0.3, UV.y * 0.8 - TIME * speed * 1.7)).r;
    float streak = smoothstep(0.42, 0.72, (n + m) * 0.5);
    ALBEDO = mix(a, b, streak);
    ALPHA = alpha * smoothstep(0.0, 0.18, UV.x) * smoothstep(1.0, 0.82, UV.x) * (0.55 + 0.45 * streak);
}";

    const string ClothCode = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec3 a : source_color; uniform vec3 b : source_color;
void vertex() {
    float hang = 1.0 - UV.y * 2.0;
    VERTEX.z += sin(TIME * 2.6 + MODEL_MATRIX[3].x + VERTEX.y * 2.0) * 0.28 * clamp(UV.y * 2.0, 0.0, 1.0);
}
void fragment() {
    float band = step(abs(UV.x * 3.0 - 0.5), 0.09);
    float ring = step(abs(length((UV - vec2(0.165, 0.2)) * vec2(3.0, 4.0)) - 0.26), 0.055);
    ALBEDO = mix(a, b, max(band, ring)); ROUGHNESS = 0.9; EMISSION = b * ring * 0.6;
}";

    static Shader fallShader, clothShader;

    bool Floating => Def.Props is "airships" or "voidspire" or "altar" or "observatory";
    bool Moat => !Floating && Def.Fluid != "";

    void Dressing()
    {
        fallShader ??= new Shader { Code = FallCode };
        clothShader ??= new Shader { Code = ClothCode };
        var rockC = C(Def.FloorA).Darkened(.3f);
        var rock = Rig.Mat(rockC, .95f);
        var rock2 = Rig.Mat(rockC.Lerp(C(Def.SkyLow), .22f), .95f);
        var accent = Rig.Mat(C(Def.Accent), .3f, .2f, 1.8f);
        if (!Floating) Shore(rockC);
        Curb(rock, accent);
        switch (Def.Props)
        {
            case "volcano": Cliffs(rock, rock2, C("2a1012")); Falls("a81e00", "ffd040", 5, .25f); Braziers(C("ff7a20"), 8); break;
            case "ruins": Arches(rock2, accent); Cliffs(rock, rock2, C("123a3a"), 40); Falls("2a8a98", "d8fffa", 4, .5f); Braziers(C("40ffd8"), 6); break;
            case "pyramid": Cliffs(Rig.Mat(C("b07a3a"), .95f), Rig.Mat(C("d09a52"), .95f), C("7a5020")); Obelisks(rock2, accent); Braziers(C("ffb040"), 8); Banners(C("8a2a1a"), C("ffcf5a")); break;
            case "airships": Islands(Rig.Mat(C("6a5238"), .95f), Rig.Mat(C("4a8a3a"), .9f), accent); Banners(C("b83a30"), C("ffe8b0")); break;
            case "glacier": Cliffs(Rig.Mat(C("7aa8cc"), .3f, .2f), Rig.Mat(C("d8eefc"), .4f, .1f), C("3a6a94")); Shards(C("b8e4ff"), 70); Falls("6ab8e8", "ffffff", 3, .18f); Braziers(C("7ad8ff"), 6); Banners(C("1a3a6a"), C("bfefff")); break;
            case "power": Cliffs(rock, rock2, C("20242c")); Towers(rock, accent, 18); Pipes(); Braziers(C("ffe040"), 4); break;
            case "greattree": Forest(); Falls("3a8a80", "e0fff0", 3, .45f); Braziers(C("c0ff60"), 5); break;
            case "sanctuary": Cliffs(Rig.Mat(C("5a5a6a"), .95f), Rig.Mat(C("7a7888"), .95f), C("3a3a4a")); Falls("7ab0e0", "ffffff", 5, .4f); Lanterns(rock2, C("ffb060")); Banners(C("9a2a24"), C("ffd890")); break;
            case "city": Towers(Rig.Mat(C("1c1428"), .6f, .3f), accent, 40); Arches(rock, accent); Shards(C("b040ff"), 26); Braziers(C("c040ff"), 6); break;
            case "foundry": Industry(C("4a3420"), accent); Pipes(); Falls("c04000", "ffd060", 4, .2f); Braziers(C("ff9020"), 8); Banners(C("3a2410"), C("ffaa33")); break;
            case "geothermal": Industry(C("2c3a38"), accent); Cliffs(rock, rock2, C("1a2422"), 42); Pipes(); Steam(); break;
            case "observatory": Arches(rock2, accent); Islands(rock, rock2, accent); Banners(C("141c50"), C("a0b8ff")); break;
            case "cavern": Cliffs(rock, Rig.Mat(C("0c2a34"), .9f), C("061418")); Shards(C("30ffd0"), 40); Falls("0a6a70", "70ffe0", 4, .35f); Mushrooms(60); break;
            case "voidspire": Islands(rock, rock2, accent); Shards(C("9a5cff"), 40); break;
            case "altar": Arches(rock2, accent); Islands(rock2, rock, accent); Braziers(C("ffd060"), 8); Banners(C("3a2a70"), C("ffd860")); break;
            default: Cliffs(Rig.Mat(C("2a3060"), .5f, .3f), Rig.Mat(C("444a88"), .5f, .3f), C("181a40")); Shards(C("9ae8ff"), 90); Falls("4a58c0", "e8f8ff", 3, .3f); break;
        }
        Clutter();
        Breakables();
    }

    ShaderMaterial Ground(Color a, Color b)
    {
        var m = new ShaderMaterial { Shader = floorShader };
        m.SetShaderParameter("a", a); m.SetShaderParameter("b", b); m.SetShaderParameter("style", Def.Floor);
        m.SetShaderParameter("noise", noiseTex);
        return m;
    }

    /// Land beyond the fighting circle: flush for dry arenas, across a moat (with bridges) for wet ones.
    void Shore(Color rockC)
    {
        float inner = Moat ? 27 : 21.45f, y = Moat ? -.45f : -.03f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int Seg = 72;
        float[] radii = { inner, inner + 4, 46, 78 };
        float[] heights = { y, y, y - .2f, y - 2.5f };
        Vector3 P(int i, int r) => Polar(i * 360f / Seg, radii[r], heights[r]);
        for (int i = 0; i < Seg; i++)
            for (int r = 0; r < radii.Length - 1; r++)
                foreach (var v in new[] { P(i, r), P(i, r + 1), P(i + 1, r + 1), P(i, r), P(i + 1, r + 1), P(i + 1, r) }) { st.SetNormal(Vector3.Up); st.SetTangent(new Plane(1, 0, 0, 1)); st.AddVertex(v); }
        Add(st.Commit(), Ground(C(Def.FloorA).Darkened(.22f), C(Def.FloorB).Darkened(.3f)), Vector3.Zero);
        if (!Moat) return;
        var lip = Rig.Mat(rockC.Darkened(.2f), .95f);
        for (int i = 0; i < 40; i++) Add(Crag(R(.8f, 1.5f), R(.8f, 1.4f)), lip, Polar(i * 9 + R(-3, 3), R(27, 28), -2.2f), new Vector3(0, R(0, 6), 0));
        var deck = Rig.Mat(rockC.Lightened(.18f), .9f);
        for (int b = 0; b < 4; b++)
        {
            var g = Group(Polar(45 + b * 90, 24.3f), 45 + b * 90);
            Add(Box(3.4f, .3f, 6.4f), deck, new Vector3(0, -.3f, 0), null, g);
            foreach (var x in new[] { -1.6f, 1.6f })
                for (int k = -1; k <= 1; k++) Add(Box(.18f, .7f, .18f), lip, new Vector3(x, 0, k * 2.8f), null, g);
        }
    }

    /// Low marked edge so the playable boundary reads clearly.
    void Curb(Material rock, Material accent)
    {
        for (int i = 0; i < 64; i++)
        {
            var g = Group(Polar(i * 5.625f, 20.95f), i * 5.625f);
            Add(Box(1.75f, R(.14f, .24f), .55f), rock, new Vector3(0, .06f, 0), new Vector3(0, R(-.05f, .05f), R(-.03f, .03f)), g);
            if (i % 8 == 0)
            {
                Add(Cyl(.24f, .34f, 1.1f, 6), rock, new Vector3(0, .55f, -.2f), null, g);
                Add(Cyl(0, .2f, .45f, 4), accent, new Vector3(0, 1.35f, -.2f), null, g);
                Add(Ball(.12f), accent, new Vector3(0, 1.1f, -.2f), null, g);
            }
        }
    }

    /// Two staggered rows of tall stratified rock that enclose the stage.
    void Cliffs(Material near, Material far, Color band, float radius = 33)
    {
        var strata = Rig.Mat(band, .9f);
        for (int i = 0; i < 30; i++)
        {
            float deg = i * 12 + R(-3, 3);
            var g = Group(Polar(deg, radius + R(-1, 2), -2), deg);
            float h = R(8, 15);
            Add(Crag(R(3.6f, 5.2f), h), near, Vector3.Zero, new Vector3(0, R(0, 6), 0), g);
            Add(Crag(R(2, 3), h * R(.45f, .7f)), far, new Vector3(R(-3.5f, 3.5f), 0, R(1.5f, 3)), new Vector3(0, R(0, 6), 0), g);
            for (int k = 1; k <= 2; k++) Add(Box(R(4, 6.5f), R(.3f, .7f), 1.2f), k % 2 == 0 ? strata : far, new Vector3(R(-1, 1), h * k * .24f, R(1.6f, 2.8f)), new Vector3(0, R(-.2f, .2f), R(-.08f, .08f)), g);
            Add(Crag(R(5, 8), R(15, 26)), far, new Vector3(R(-4, 4), -2, -R(8, 13)), new Vector3(0, R(0, 6), 0), g);
        }
    }

    void Arches(Material stone, Material accent)
    {
        for (int i = 0; i < 18; i++)
        {
            float deg = i * 20 + 10;
            var g = Group(Polar(deg, 30, -.4f), deg);
            bool broken = i % 5 == 2;
            foreach (var s in new[] { -1f, 1f })
            {
                float h = broken && s > 0 ? R(2.5f, 4) : 7;
                Add(Cyl(.65f, .8f, h, 10), stone, new Vector3(s * 3.6f, h / 2, 0), null, g);
                Add(Box(1.9f, .5f, 1.9f), stone, new Vector3(s * 3.6f, .25f, 0), null, g);
                Add(Box(1.7f, .4f, 1.7f), stone, new Vector3(s * 3.6f, h, 0), null, g);
                for (int k = 0; k < 3; k++) Add(Torus(.66f, .78f), accent, new Vector3(s * 3.6f, 1.2f + k * .22f, 0), null, g);
            }
            if (broken) { Add(Box(3, .9f, 1.4f), stone, new Vector3(1, .3f, 2), new Vector3(R(-.3f, .3f), R(0, 3), .25f), g); continue; }
            // Stepped arch built from wedges, with a lit keystone.
            for (int k = 0; k <= 8; k++)
            {
                float a = Mathf.Pi * k / 8;
                Add(Box(1.5f, .8f, 1.3f), k == 4 ? accent : stone, new Vector3(Mathf.Cos(a) * 3.6f, 7.2f + Mathf.Sin(a) * 2.4f, 0), new Vector3(0, 0, a - Mathf.Pi / 2), g);
            }
            Add(Box(9.6f, .5f, 1.7f), stone, new Vector3(0, 10.3f, 0), null, g);
        }
    }

    void Towers(Material wall, Material light, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float deg = i * 360f / count + R(-3, 3), h = R(9, 24), w = R(3.5f, 5.5f);
            var g = Group(Polar(deg, i % 2 == 0 ? R(31, 35) : R(41, 50), -3), deg);
            Add(Box(w, h, w), wall, new Vector3(0, h / 2, 0), null, g);
            Add(Box(w * .7f, R(1, 4), w * .7f), wall, new Vector3(R(-.5f, .5f), h + .8f, 0), null, g);
            Add(Box(.14f, R(2, 5), .14f), wall, new Vector3(w * .25f, h + 2.5f, 0), null, g);
            for (float y = 4; y < h - 1; y += 1.7f)
                for (int x = -1; x <= 1; x++)
                    if (rng.NextDouble() < .45) Add(Box(w * .18f, .5f, .08f), light, new Vector3(x * w * .28f, y, w / 2 + .03f), null, g);
            if (i % 3 == 0) Add(Box(w * .08f, h * .7f, .1f), light, new Vector3(w / 2 - .2f, h * .55f, w / 2 + .05f), null, g);
        }
    }

    void Falls(string a, string b, int count, float speed)
    {
        var m = new ShaderMaterial { Shader = fallShader };
        m.SetShaderParameter("a", C(a)); m.SetShaderParameter("b", C(b));
        m.SetShaderParameter("speed", speed); m.SetShaderParameter("alpha", .9f);
        m.SetShaderParameter("noise", noiseTex);
        var foam = Rig.Mat(C(b), .6f, 0, .5f);
        for (int i = 0; i < count; i++)
        {
            float deg = 20 + i * 360f / count, h = R(9, 14), w = R(2.4f, 4.2f);
            var g = Group(Polar(deg, 28.8f, -1.5f), deg);
            Add(new PlaneMesh { Size = new Vector2(w, h), Orientation = PlaneMesh.OrientationEnum.Z }, m, new Vector3(0, h / 2, 0), null, g);
            Add(Box(w + 1.2f, .7f, 1.6f), Rig.Mat(C(Def.FloorA).Darkened(.4f), .95f), new Vector3(0, h + .2f, -.5f), null, g);
            for (int k = 0; k < 6; k++) Add(Ball(R(.3f, .65f)), foam, new Vector3(R(-w / 2, w / 2), R(0, .5f), R(.1f, .9f)), null, g);
        }
    }

    void Flame(Node3D g, Vector3 at, Color c, float size)
    {
        if (Save.Data.Quality == 0) { Add(Ball(size * 1.6f), Rig.Mat(c, .5f, 0, 2.4f), at + Vector3.Up * size, null, g); return; }
        var ramp = new Gradient { Offsets = new[] { 0f, .3f, 1f }, Colors = new[] { new Color(1, 1, .9f, .9f), new Color(c, .8f), new Color(c.Darkened(.4f), 0) } };
        g.AddChild(new CpuParticles3D
        {
            Position = at, Amount = 14, Lifetime = .8f, Preprocess = 1, Mesh = new SphereMesh { Radius = size, Height = size * 3, RadialSegments = 5, Rings = 2 },
            MaterialOverride = Vfx.Glow(Colors.White), ColorRamp = ramp, EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = size,
            Direction = Vector3.Up, Spread = 12, InitialVelocityMin = .5f, InitialVelocityMax = 1.6f, Gravity = new Vector3(0, 1.5f, 0), ScaleAmountMin = .4f, ScaleAmountMax = 1.3f,
        });
    }

    void Braziers(Color c, int count)
    {
        var iron = Rig.Mat(C("2a2630"), .5f, .7f);
        for (int i = 0; i < count; i++)
        {
            float deg = 22.5f + i * 360f / count;
            var g = Group(Polar(deg, 22.1f, -.3f), deg);
            Add(Cyl(.2f, .35f, 1.5f, 6), iron, new Vector3(0, .75f, 0), null, g);
            Add(Cyl(.75f, .3f, .45f, 10), iron, new Vector3(0, 1.65f, 0), null, g);
            Add(Torus(.66f, .8f), iron, new Vector3(0, 1.9f, 0), null, g);
            Flame(g, new Vector3(0, 2, 0), c, .2f);
        }
    }

    void Lanterns(Material stone, Color c)
    {
        var lit = Rig.Mat(c, .5f, 0, 2f);
        for (int i = 0; i < 16; i++)
        {
            var g = Group(Polar(i * 22.5f + 11, 22.4f, -.3f), i * 22.5f + 11);
            Add(Cyl(.18f, .3f, 1.2f, 6), stone, new Vector3(0, .6f, 0), null, g);
            Add(Box(.7f, .12f, .7f), stone, new Vector3(0, 1.22f, 0), null, g);
            Add(Box(.4f, .42f, .4f), lit, new Vector3(0, 1.5f, 0), null, g);
            Add(Cyl(0, .65f, .45f, 4), stone, new Vector3(0, 1.93f, 0), new Vector3(0, Mathf.Pi / 4, 0), g);
        }
    }

    void Banners(Color cloth, Color trim)
    {
        var m = new ShaderMaterial { Shader = clothShader };
        m.SetShaderParameter("a", cloth); m.SetShaderParameter("b", trim);
        var pole = Rig.Mat(C("3a2a20"), .8f);
        for (int i = 0; i < 12; i++)
        {
            float deg = i * 30 + 15;
            var g = Group(Polar(deg, 26.5f, -.5f), deg);
            Add(Cyl(.12f, .16f, 7, 6), pole, new Vector3(0, 3.5f, 0), null, g);
            Add(Box(2.1f, .14f, .14f), pole, new Vector3(0, 6.8f, 0), null, g);
            Add(new PlaneMesh { Size = new Vector2(1.8f, 4), Orientation = PlaneMesh.OrientationEnum.Z, SubdivideDepth = 10 }, m, new Vector3(0, 4.7f, .12f), null, g);
        }
    }

    void Obelisks(Material stone, Material accent)
    {
        for (int i = 0; i < 10; i++)
        {
            float deg = i * 36;
            var g = Group(Polar(deg, 27, -.3f), deg);
            Add(Box(3, 1, 3), stone, new Vector3(0, .5f, 0), null, g);
            Add(Cyl(.55f, 1, 7, 4), stone, new Vector3(0, 4.3f, 0), new Vector3(0, Mathf.Pi / 4, 0), g);
            Add(Cyl(0, .55f, 1, 4), accent, new Vector3(0, 8.3f, 0), new Vector3(0, Mathf.Pi / 4, 0), g);
            for (int k = 0; k < 4; k++) Add(Box(.55f, .14f, .1f), accent, new Vector3(0, 2 + k * 1.1f, .85f - k * .07f), null, g);
            Add(Box(1.6f, 2.2f, 2.6f), stone, new Vector3(3.6f, 1, -1), new Vector3(0, R(-.3f, .3f), 0), g);
        }
    }

    void Shards(Color c, int count)
    {
        var solid = Rig.Mat(c, .08f, .35f, .35f);
        var bright = Rig.Mat(c.Lightened(.3f), .05f, .1f, 1.4f);
        for (int i = 0; i < count; i++)
        {
            float deg = R(0, 360), radius = R(23, 32), h = R(1.2f, 5.5f);
            var g = Group(Polar(deg, radius, -.8f), deg);
            Add(Cyl(0, h * .16f, h, 5), i % 4 == 0 ? bright : solid, new Vector3(0, h * .45f, 0), new Vector3(R(-.35f, .35f), 0, R(-.35f, .35f)), g);
            Add(Cyl(0, h * .1f, h * .55f, 5), solid, new Vector3(h * .2f, h * .22f, R(-.3f, .3f)), new Vector3(R(-.5f, .5f), 0, -R(.3f, .8f)), g);
        }
    }

    void Mushrooms(int count)
    {
        var stem = Rig.Mat(C("8ac0c0"), .8f);
        var caps = new[] { Rig.Mat(C("20ffd0"), .4f, 0, 1.5f), Rig.Mat(C("8a70ff"), .4f, 0, 1.5f), Rig.Mat(C("40a0ff"), .4f, 0, 1.3f) };
        for (int i = 0; i < count; i++)
        {
            var g = Group(Polar(R(0, 360), R(22.5f, 31), -.5f));
            float h = R(.4f, 2.8f);
            Add(Cyl(h * .07f, h * .11f, h, 6), stem, new Vector3(0, h / 2, 0), null, g);
            Add(Ball(h * R(.28f, .45f)), caps[i % 3], new Vector3(0, h, 0), null, g).Scale = new Vector3(1, .42f, 1);
        }
    }

    void Forest()
    {
        var bark = Rig.Mat(C("4a3020"), .95f);
        var leaf = Rig.Mat(C("2f6a30"), .9f);
        var leaf2 = Rig.Mat(C("58a840"), .9f);
        for (int i = 0; i < 28; i++)
        {
            float deg = i * 360f / 28 + R(-4, 4);
            var g = Group(Polar(deg, i % 2 == 0 ? R(30, 33) : R(37, 44), -1), deg);
            float h = R(9, 16), r = R(.8f, 1.7f);
            Add(Cyl(r * .6f, r, h, 9), bark, new Vector3(0, h / 2, 0), new Vector3(R(-.06f, .06f), 0, R(-.06f, .06f)), g);
            for (int k = 0; k < 4; k++) Add(Cyl(r * .1f, r * .45f, 3, 5), bark, new Vector3(Mathf.Cos(k * 1.57f) * r, .4f, Mathf.Sin(k * 1.57f) * r), new Vector3(Mathf.Sin(k * 1.57f) * 1.1f, 0, -Mathf.Cos(k * 1.57f) * 1.1f), g);
            for (int k = 0; k < 6; k++) Add(Ball(R(2, 3.6f)), k % 2 == 0 ? leaf : leaf2, new Vector3(R(-3, 3), h + R(-1, 2.5f), R(-2.5f, 2.5f)), null, g).Scale = new Vector3(1, .72f, 1);
        }
        for (int i = 0; i < 90; i++) Add(Ball(R(.4f, 1.1f)), i % 3 == 0 ? leaf2 : leaf, Polar(R(0, 360), R(23, 30), -.5f)).Scale = new Vector3(1, .7f, 1);
    }

    void Industry(Color wallC, Material accent)
    {
        var wall = Rig.Mat(wallC, .6f, .55f);
        var trim = Rig.Mat(wallC.Lightened(.22f), .45f, .7f);
        for (int i = 0; i < 24; i++)
        {
            float deg = i * 15;
            var g = Group(Polar(deg, 32, -2), deg);
            float h = 8 + i % 3 * 2;
            Add(Box(8.4f, h, 1.6f), wall, new Vector3(0, h / 2, 0), null, g);
            Add(Box(8.6f, .45f, 2.2f), trim, new Vector3(0, h, 0), null, g);
            Add(Box(.8f, h + 1, 2.1f), trim, new Vector3(-4, (h + 1) / 2, 0), null, g);
            for (int k = -2; k <= 2; k++) Add(Box(.5f, 1.4f, .1f), accent, new Vector3(k * 1.2f, 3.6f + (i % 2) * 1.5f, .85f), null, g);
            // Catwalk with rails.
            Add(Box(8.4f, .18f, 1.2f), trim, new Vector3(0, 5.8f, 1.3f), null, g);
            for (int k = -3; k <= 3; k++) Add(Box(.1f, .9f, .1f), trim, new Vector3(k * 1.3f, 6.3f, 1.85f), null, g);
            Add(Box(8.4f, .1f, .1f), trim, new Vector3(0, 6.75f, 1.85f), null, g);
            if (i % 4 == 1) Add(Cyl(.8f, 1.1f, 13, 10), wall, new Vector3(0, h + 5, -2), null, g);
        }
    }

    void Pipes()
    {
        var pipe = Rig.Mat(C("8a6a3a"), .35f, .85f);
        var band = Rig.Mat(C("4a4a58"), .4f, .8f);
        for (int i = 0; i < 20; i++)
        {
            float deg = i * 18 + 9;
            var g = Group(Polar(deg, 28.5f, -.3f), deg);
            float y = i % 2 == 0 ? .6f : 2.4f;
            Add(Cyl(.42f, .42f, 9.2f, 10), pipe, new Vector3(0, y, 0), new Vector3(0, 0, Mathf.Pi / 2), g);
            foreach (var x in new[] { -3f, 0f, 3f }) Add(Cyl(.55f, .55f, .3f, 10), band, new Vector3(x, y, 0), new Vector3(0, 0, Mathf.Pi / 2), g);
            Add(Cyl(.2f, .26f, y, 6), band, new Vector3(1.5f, y / 2, 0), null, g);
            if (i % 4 == 0) { Add(Torus(.45f, .62f), band, new Vector3(0, y + .9f, 0), null, g); Add(Cyl(.08f, .08f, .9f, 6), band, new Vector3(0, y + .45f, 0), null, g); }
        }
    }

    void Steam()
    {
        for (int i = 0; i < 6; i++)
        {
            var g = Group(Polar(i * 60 + 30, 24.5f, -1));
            keep.Add(g);
            g.AddChild(new CpuParticles3D
            {
                Amount = new[] { 6, 12, 18 }[Save.Data.Quality], Lifetime = 3, Preprocess = 3, Mesh = Ball(.6f), MaterialOverride = Vfx.Glow(new Color(.75f, .95f, .9f, .07f)),
                Direction = Vector3.Up, Spread = 14, InitialVelocityMin = 1.5f, InitialVelocityMax = 3, Gravity = new Vector3(0, .5f, 0), ScaleAmountMin = .5f, ScaleAmountMax = 2.2f,
            });
        }
    }

    /// Floating isles with small shrines for sky and void stages.
    void Islands(Material rock, Material top, Material accent)
    {
        for (int i = 0; i < 20; i++)
        {
            float deg = i * 18 + R(-6, 6), size = R(2, 5);
            var g = Group(Polar(deg, R(29, 48), R(-6, 7)), deg);
            Add(Cyl(size, size * .85f, .8f, 9), top, Vector3.Zero, null, g);
            Add(Crag(size * .85f, size * 1.7f), rock, new Vector3(0, -.4f, 0), new Vector3(Mathf.Pi, R(0, 6), 0), g);
            if (i % 3 == 0)
            {
                foreach (var s in new[] { -1f, 1f }) Add(Cyl(.2f, .26f, size, 6), rock, new Vector3(s * size * .4f, size / 2, 0), null, g);
                Add(Box(size * 1.2f, .3f, .5f), rock, new Vector3(0, size + .1f, 0), null, g);
                Add(Ball(size * .12f), accent, new Vector3(0, size * .55f, 0), null, g);
            }
            else
                for (int k = 0; k < 3; k++) Add(Cyl(0, size * .12f, size * R(.4f, .9f), 5), k == 0 ? accent : rock, new Vector3(R(-size, size) * .6f, size * .3f, R(-size, size) * .6f), null, g);
            Float(g, 0, R(.2f, .7f));
        }
    }

    /// Thousands of tiny ground details drawn as a handful of instanced batches.
    void Clutter()
    {
        int q = Save.Data.Quality;
        float dense = q == 0 ? .2f : q == 1 ? .45f : 1;
        var stone = C(Def.FloorA).Darkened(.25f);
        var pebble = new BoxMesh { Size = new Vector3(.22f, .1f, .17f) };
        Scatter(pebble, Rig.Mat(stone, .95f), (int)(260 * dense), 2, 20.3f, .02f, .4f, 1.3f, true);
        if (!Floating) Scatter(pebble, Rig.Mat(stone.Darkened(.2f), .95f), (int)(420 * dense), Moat ? 27.5f : 22, 34, Moat ? -.4f : .02f, 1, 4.5f, true);
        var tuft = new CylinderMesh { TopRadius = 0, BottomRadius = .035f, Height = .34f, RadialSegments = 3, Rings = 1 };
        var flake = new BoxMesh { Size = new Vector3(.16f, .012f, .09f) };
        switch (Def.Props)
        {
            case "greattree" or "sanctuary" or "cavern":
                var green = Def.Props == "cavern" ? C("20a890") : C("6aa83c");
                Scatter(tuft, Rig.Mat(green, .9f), (int)(900 * dense), 4, 20.5f, .12f, .5f, 1.2f, false, 90);
                Scatter(tuft, Rig.Mat(green.Darkened(.25f), .9f), (int)(700 * dense), 22, 32, -.3f, 1.5f, 3, false, 60);
                Scatter(flake, Rig.Mat(Def.Props == "sanctuary" ? C("ffa8c4") : C("d8e860"), .9f, 0, .25f), (int)(260 * dense), 2, 20.5f, .02f, .6f, 1.2f, true);
                break;
            case "pyramid" or "glacier" or "airships" or "altar":
                Scatter(Ball(.16f), Rig.Mat(C(Def.FloorA).Lightened(.12f), .95f), (int)(160 * dense), 5, 20.4f, -.05f, .5f, 1.4f, true, 0, .45f);
                break;
            case "city" or "power" or "foundry" or "geothermal":
                Scatter(flake, Rig.Mat(C("707888"), .4f, .8f), (int)(240 * dense), 3, 20.5f, .02f, .5f, 2, true);
                Scatter(flake, Rig.Mat(C(Def.Accent), .4f, 0, 1.2f), (int)(60 * dense), 3, 20.5f, .02f, .3f, .7f, true);
                break;
            default:
                Scatter(tuft, Rig.Mat(C(Def.Accent), .2f, .2f, .9f), (int)(140 * dense), 9, 20.5f, .06f, .4f, 1, false, 0);
                break;
        }
    }

    void Scatter(Mesh mesh, Material mat, int count, float from, float to, float y, float minScale, float maxScale, bool flat, int clumps = 0, float squash = 1)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = count };
        var centers = new Vector3[Math.Max(1, clumps)];
        for (int i = 0; i < centers.Length; i++) centers[i] = Polar(R(0, 360), Mathf.Sqrt(R(from * from, to * to)), y);
        for (int i = 0; i < count; i++)
        {
            var at = clumps > 0 ? centers[i % centers.Length] + new Vector3(R(-.6f, .6f), 0, R(-.6f, .6f)) : Polar(R(0, 360), Mathf.Sqrt(R(from * from, to * to)), y);
            float s = R(minScale, maxScale);
            var basis = new Basis(Vector3.Up, R(0, 6.3f));
            if (!flat) basis *= new Basis(Vector3.Right, R(-.35f, .35f));
            mm.SetInstanceTransform(i, new Transform3D(basis * Basis.FromScale(new Vector3(s, s * squash, s)), at));
        }
        AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    // ---------- breakable objects ----------
    void Breakables()
    {
        var wood = Rig.Mat(C("8a5c34"), .9f);
        var band = Rig.Mat(C("3a3440"), .5f, .7f);
        var stone = Rig.Mat(C(Def.FloorA).Darkened(.1f).Lerp(C("808080"), .25f), .9f);
        var glow = Rig.Mat(C(Def.Accent), .15f, .2f, 1.3f);
        string style = Def.Props switch
        {
            "airships" or "foundry" or "power" or "geothermal" => "crate",
            "glacier" or "crystal" or "cavern" or "voidspire" or "city" => "crystal",
            "greattree" => "stump",
            _ => "pillar",
        };
        for (int i = 0; i < 12; i++)
        {
            float deg = i * 30 + R(-9, 9);
            var at = Polar(deg, i % 2 == 0 ? R(17.3f, 19) : R(13.5f, 15.5f));
            var g = Group(at, R(0, 360));
            keep.Add(g);
            Color chip;
            switch (style)
            {
                case "crate":
                    foreach (var (off, s) in new[] { (new Vector3(0, .5f, 0), 1f), (new Vector3(.95f, .35f, .2f), .7f), (new Vector3(.2f, 1.33f, 0), .66f) })
                    {
                        Add(Box(s, s, s), wood, off, new Vector3(0, R(-.3f, .3f), 0), g);
                        Add(Box(s * 1.04f, s * .1f, s * 1.04f), band, off + Vector3.Up * s * .3f, null, g);
                        Add(Box(s * 1.04f, s * .1f, s * 1.04f), band, off - Vector3.Up * s * .3f, null, g);
                    }
                    chip = C("8a5c34");
                    break;
                case "crystal":
                    for (int k = 0; k < 4; k++) Add(Cyl(0, k == 0 ? .42f : .24f, k == 0 ? 2.2f : R(.8f, 1.4f), 5), glow, new Vector3(k == 0 ? 0 : R(-.6f, .6f), k == 0 ? 1 : .45f, k == 0 ? 0 : R(-.6f, .6f)), k == 0 ? null : new Vector3(R(-.5f, .5f), 0, R(-.5f, .5f)), g);
                    chip = C(Def.Accent);
                    break;
                case "stump":
                    Add(Cyl(.55f, .8f, 1.1f, 9), wood, new Vector3(0, .55f, 0), null, g);
                    Add(Ball(.7f), Rig.Mat(C("58a840"), .9f), new Vector3(.2f, 1.3f, 0), null, g).Scale = new Vector3(1, .6f, 1);
                    chip = C("6a4828");
                    break;
                default:
                    Add(Box(1.1f, .3f, 1.1f), stone, new Vector3(0, .15f, 0), null, g);
                    Add(Cyl(.36f, .44f, 1.6f, 8), stone, new Vector3(0, 1.1f, 0), new Vector3(0, 0, R(-.07f, .07f)), g);
                    Add(Box(.9f, .22f, .9f), stone, new Vector3(0, 2, 0), null, g);
                    Add(Ball(.2f), glow, new Vector3(0, 2.3f, 0), null, g);
                    chip = C(Def.FloorA).Lerp(C("808080"), .3f);
                    break;
            }
            breakables.Add(new Breakable(g, at, chip, .9f));
        }
    }

    /// Smashes any breakable object inside the radius.
    public void Shatter(Vector3 at, float radius, Vfx vfx)
    {
        for (int i = breakables.Count - 1; i >= 0; i--)
        {
            var b = breakables[i];
            if (new Vector2(at.X - b.At.X, at.Z - b.At.Z).Length() > radius + b.Radius) continue;
            breakables.RemoveAt(i);
            b.Node.QueueFree();
            vfx.Debris(b.At + Vector3.Up, b.Chip, 16, 8, .36f);
            vfx.Flames(b.At, b.Chip.Lightened(.3f), .7f, 2, .7f, .5f, false);
            vfx.Shockwave(b.At, 2.2f, new Color(1, .95f, .85f, .6f));
            // Rubble stays behind.
            var mat = Rig.Mat(b.Chip.Darkened(.2f), .95f);
            for (int k = 0; k < 9; k++) Add(Box(R(.15f, .5f), R(.08f, .25f), R(.15f, .5f)), mat, b.At + new Vector3(R(-.9f, .9f), .06f, R(-.9f, .9f)), new Vector3(R(-.3f, .3f), R(0, 3), R(-.3f, .3f)));
            Audio.Play("break");
        }
    }

    // ---------- batching ----------
    /// Merges every static prop that shares a material into one mesh, so dense sets stay cheap to draw.
    void Bake()
    {
        var skip = new HashSet<Node>(keep);
        foreach (var m in moving) skip.Add(m.node);
        Merge(this, skip, true);
        // Moving and breakable groups are merged within themselves so they still move or vanish as one.
        foreach (var node in skip) if (node is Node3D n) Merge(n, new HashSet<Node>(), false);
    }

    static void Merge(Node3D root, HashSet<Node> skip, bool sectors)
    {
        var groups = new Dictionary<(Material, int), List<(MeshInstance3D node, Transform3D at)>>();
        void Walk(Node node, Transform3D xf)
        {
            foreach (var child in node.GetChildren())
            {
                if (skip.Contains(child) || child is not Node3D n3) continue;
                var at = xf * n3.Transform;
                if (child is MeshInstance3D mi && mi.MaterialOverride is StandardMaterial3D mat)
                {
                    // Four sectors so off-screen parts of the set can still be culled.
                    var o = at.Origin;
                    int sector = sectors ? (o.X >= 0 ? 1 : 0) + (o.Z >= 0 ? 2 : 0) : 0;
                    var key = ((Material)mat, sector);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
                    list.Add((mi, at));
                }
                Walk(child, at);
            }
        }
        Walk(root, Transform3D.Identity);
        foreach (var ((mat, _), list) in groups)
        {
            var st = new SurfaceTool();
            foreach (var (node, at) in list)
                for (int s = 0; s < node.Mesh.GetSurfaceCount(); s++) st.AppendFrom(node.Mesh, s, at);
            root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat });
            foreach (var (node, _) in list)
            {
                if (node.GetChildCount() == 0) node.QueueFree(); else node.Mesh = null;
            }
        }
    }
}
