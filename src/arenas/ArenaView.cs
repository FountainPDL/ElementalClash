using System;
using Godot;

/// Builds a whole arena from its definition: sky, lights, eroded terrain, fluids, landmarks and motes.
public partial class ArenaView : Node3D
{
    public ArenaDef Def;
    Random rng;
    readonly System.Collections.Generic.List<(Node3D node, float spin, float bob, Vector3 home)> moving = new();
    float clock;

    const string FloorCode = @"
shader_type spatial;
uniform vec3 a : source_color; uniform vec3 b : source_color;
uniform int style; uniform sampler2D noise : repeat_enable; uniform sampler2D bump : hint_normal, repeat_enable;
varying vec3 w;
void vertex() { w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 p = w.xz;
    float n = texture(noise, p * 0.045).r;
    float fine = texture(noise, p * 0.19).r;
    vec3 c = a * (0.75 + 0.5 * n);
    float rough = 0.85; float metal = 0.0; vec3 glow = vec3(0.0);
    float rings = smoothstep(0.06, 0.0, abs(length(p) - 7.0)) + smoothstep(0.1, 0.0, abs(length(p) - 19.2));
    if (style == 0) { vec2 t = abs(fract(p / 3.0) - 0.5); float g = smoothstep(0.47, 0.5, max(t.x, t.y)); c = mix(c, b, g); c *= 0.9 + 0.2 * fine; }
    else if (style == 1) { float crack = smoothstep(0.045, 0.0, abs(n - 0.5)); c = a * (0.6 + 0.8 * fine); glow = b * crack * (1.1 + 0.5 * sin(TIME * 2.0 + n * 20.0)); }
    else if (style == 2) { float dune = sin(p.x * 1.3 + n * 9.0) * 0.5 + 0.5; c = mix(a, b, dune * 0.45 + fine * 0.3); rough = 0.95; }
    else if (style == 3) { c = mix(a, b, smoothstep(0.45, 0.65, n)); rough = mix(0.8, 0.12, smoothstep(0.45, 0.65, n)); }
    else if (style == 4) { vec2 t = abs(fract(p / 4.0) - 0.5); float g = smoothstep(0.46, 0.5, max(t.x, t.y)); c = mix(a * (0.8 + 0.4 * fine), b, g); metal = 0.65; rough = 0.35 + 0.35 * n; }
    else if (style == 5) { c = mix(a, b.g > 0.7 ? a * 1.7 : b, smoothstep(0.35, 0.7, n)) * (0.8 + 0.4 * fine); glow = b * step(0.8, fine) * step(0.5, b.g - b.r) * 0.9; rough = 0.9; }
    else if (style == 6) { float f = smoothstep(0.03, 0.0, abs(fine - 0.5)); c = mix(a, b, f * 0.7); glow = b * f * 0.4; rough = 0.15; metal = 0.3; }
    else if (style == 7) { vec2 t = abs(fract(p / 5.0) - 0.5); float g = smoothstep(0.485, 0.5, max(t.x, t.y)); c = a * (0.7 + 0.5 * n); glow = b * g * (0.7 + 0.4 * sin(TIME * 1.5 - length(p) * 0.4)); rough = 0.3; }
    else { float plank = step(0.95, fract(p.x / 1.1)); c = mix(a * (0.8 + 0.35 * texture(noise, vec2(p.x * 0.3, p.y * 0.02)).r), b, plank); rough = 0.7; }
    // Worn patches, hairline cracks and a carved crest at the centre.
    float wear = texture(noise, p * 0.021 + vec2(0.37, 0.11)).r;
    c *= 0.72 + 0.56 * smoothstep(0.3, 0.7, wear);
    float crackle = smoothstep(0.018, 0.0, abs(texture(noise, p * 0.085 + vec2(0.6, 0.3)).r - 0.5)) * smoothstep(0.45, 0.6, wear);
    c *= 1.0 - 0.45 * crackle;
    float r = length(p); float ang = atan(p.y, p.x);
    float crest = smoothstep(0.09, 0.0, abs(r - 4.6)) + smoothstep(0.05, 0.0, abs(r - 4.1)) + smoothstep(0.05, 0.0, abs(r - 1.3));
    crest += step(1.3, r) * step(r, 4.1) * smoothstep(0.035, 0.0, abs(sin(ang * 4.0)) * r / 4.0);
    crest += step(4.15, r) * step(r, 4.55) * step(0.55, fract(ang * 24.0 / 6.28318)) * step(fract(ang * 24.0 / 6.28318), 0.8);
    crest += smoothstep(0.07, 0.0, abs(r - (2.7 + 0.7 * cos(ang * 8.0))));
    c = mix(c, b * 1.3, clamp(crest, 0.0, 1.0) * 0.55);
    glow += b * clamp(crest, 0.0, 1.0) * 0.12;
    if (r < 21.6) c *= mix(1.0, 0.7, smoothstep(17.0, 21.4, r));
    ALBEDO = mix(c, b * 1.4, rings * 0.5);
    ROUGHNESS = rough; METALLIC = metal; EMISSION = glow;
    NORMAL_MAP = texture(bump, p * 0.12).rgb; NORMAL_MAP_DEPTH = style == 3 || style == 6 ? 0.25 : 0.7;
}";

    const string FluidCode = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec3 a : source_color; uniform vec3 b : source_color;
uniform float glow; uniform float speed; uniform float alpha;
uniform sampler2D noise : repeat_enable;
varying vec3 w;
void vertex() {
    w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    VERTEX.y += sin(w.x * 0.4 + TIME * speed * 3.0) * 0.18 + cos(w.z * 0.5 + TIME * speed * 2.0) * 0.14;
}
void fragment() {
    float n1 = texture(noise, w.xz * 0.025 + vec2(TIME * speed * 0.05, 0.0)).r;
    float n2 = texture(noise, w.xz * 0.06 - vec2(0.0, TIME * speed * 0.08)).r;
    float foam = smoothstep(0.55, 0.75, (n1 + n2) * 0.5);
    float edge = smoothstep(1.6, 0.0, length(w.xz) - 22.0);
    vec3 c = mix(a, b, foam + edge * 0.4);
    float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
    ALBEDO = c; ROUGHNESS = 0.15; METALLIC = 0.2;
    EMISSION = c * glow + b * fres * 0.25;
    ALPHA = alpha < 1.0 ? alpha * (0.3 + foam) : 1.0;
}";

    const string SkyCode = @"
shader_type sky;
uniform vec3 top : source_color; uniform vec3 low : source_color;
uniform sampler2D noise : repeat_enable; uniform float stars;
void sky() {
    float h = clamp(EYEDIR.y, 0.0, 1.0);
    vec3 c = mix(low, top, pow(h, 0.45));
    vec2 uv = EYEDIR.xz / (abs(EYEDIR.y) + 0.25);
    float cl = texture(noise, uv * 0.14 + vec2(TIME * 0.004, 0.0)).r * texture(noise, uv * 0.37 - vec2(0.0, TIME * 0.006)).r;
    c = mix(c, low * 1.5 + 0.08, smoothstep(0.22, 0.5, cl) * smoothstep(-0.02, 0.2, EYEDIR.y) * 0.75);
    float s = texture(noise, uv * 2.7).r * texture(noise, uv.yx * 4.1).r;
    c += vec3(smoothstep(0.62, 0.75, s)) * stars;
    COLOR = c;
}";

    static NoiseTexture2D noiseTex, bumpTex;
    static Shader floorShader, fluidShader, skyShader;

    static void Shared()
    {
        if (noiseTex != null) return;
        noiseTex = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, Noise = new FastNoiseLite { Frequency = .02f, FractalOctaves = 4 } };
        bumpTex = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 6, Noise = new FastNoiseLite { Seed = 4, Frequency = .03f, FractalOctaves = 4 } };
        floorShader = new Shader { Code = FloorCode };
        fluidShader = new Shader { Code = FluidCode };
        skyShader = new Shader { Code = SkyCode };
    }

    float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    static Color C(string h) => new(h);
    static Vector3 Polar(float deg, float r, float y = 0) => new Vector3(0, y, -r).Rotated(Vector3.Up, Mathf.DegToRad(deg));

    public override void _Ready()
    {
        Shared();
        rng = new Random(Def.Name.Length * 977 + Def.Floor);
        int q = Save.Data.Quality;

        var sky = new ShaderMaterial { Shader = skyShader };
        sky.SetShaderParameter("top", C(Def.SkyTop));
        sky.SetShaderParameter("low", C(Def.SkyLow));
        sky.SetShaderParameter("noise", noiseTex);
        sky.SetShaderParameter("stars", Def.Motes is "star" or "mote" ? 1f : 0f);
        // Pale sand, snow and marble need less light or they wash out.
        bool pale = C(Def.FloorA).Luminance > .45f;
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky, RadianceSize = Sky.RadianceSizeEnum.Size64 },
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = C(Def.Ambient), AmbientLightEnergy = pale ? .38f : .55f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic, TonemapExposure = pale ? .66f : .85f, TonemapWhite = 1.6f,
            FogEnabled = true, FogLightColor = C(Def.Fog), FogDensity = Def.FogDensity * .34f, FogSkyAffect = .15f,
            GlowEnabled = q > 0, GlowIntensity = .4f, GlowBloom = 0f, GlowHdrThreshold = 1.1f,
            AdjustmentEnabled = q > 0, AdjustmentContrast = pale ? 1.18f : 1.1f, AdjustmentSaturation = 1.1f,
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(Def.SunPitch, 35, 0), LightColor = C(Def.Sun), LightEnergy = Def.SunEnergy * (pale ? .58f : .72f),
            ShadowEnabled = q > 0, DirectionalShadowMaxDistance = q > 1 ? 55 : 32, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-20, 215, 0), LightColor = C(Def.Accent), LightEnergy = .25f });

        // Combat plane: flat and predictable.
        var floor = new ShaderMaterial { Shader = floorShader };
        floor.SetShaderParameter("a", C(Def.FloorA));
        floor.SetShaderParameter("b", C(Def.FloorB));
        floor.SetShaderParameter("style", Def.Floor);
        floor.SetShaderParameter("noise", noiseTex);
        floor.SetShaderParameter("bump", bumpTex);
        var body = new StaticBody3D { CollisionLayer = 1 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(60, 2, 60) }, Position = new Vector3(0, -1, 0) });
        AddChild(body);
        Add(new CylinderMesh { TopRadius = 21.5f, BottomRadius = 19, Height = 2.5f, RadialSegments = 64, CapBottom = false }, floor, new Vector3(0, -1.25f, 0));
        var rock = Rig.Mat(C(Def.FloorA).Darkened(.45f), .95f);
        Add(new CylinderMesh { TopRadius = 19, BottomRadius = 3, Height = 14, RadialSegments = 18, CapTop = false }, rock, new Vector3(0, -9.4f, 0));

        if (Def.Fluid != "") Fluid();
        Mountains(rock);
        // Rim boulders break up the silhouette of the platform edge.
        for (int i = 0; i < 26; i++)
            Add(Crag(R(.5f, 1.2f), R(.7f, 1.8f)), rock, Polar(i * 13.8f + R(-4, 4), R(21.6f, 22.8f), R(-.6f, .1f)), new Vector3(0, R(0, 6), 0));
        Landmarks();
        Dressing();
        Bake();
        Motes();
    }

    MeshInstance3D Add(Mesh m, Material mat, Vector3 at, Vector3? rot = null, Node3D parent = null)
    {
        var n = new MeshInstance3D { Mesh = m, MaterialOverride = mat, Position = at, Rotation = rot ?? Vector3.Zero };
        (parent ?? this).AddChild(n);
        return n;
    }

    static BoxMesh Box(float x, float y, float z) => new() { Size = new Vector3(x, y, z) };
    static CylinderMesh Cyl(float top, float bottom, float h, int seg = 10) => new() { TopRadius = top, BottomRadius = bottom, Height = h, RadialSegments = seg, Rings = 1 };
    static TorusMesh Torus(float inner, float outer) => new() { InnerRadius = inner, OuterRadius = outer, Rings = 40, RingSegments = 8 };
    static SphereMesh Ball(float r) => new() { Radius = r, Height = r * 2, RadialSegments = 16, Rings = 9 };

    /// Noise-eroded rock column.
    ArrayMesh Crag(float radius, float height)
    {
        var noise = new FastNoiseLite { Seed = rng.Next(), Frequency = .45f };
        const int Seg = 10, Rows = 6;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 P(int i, int j)
        {
            float k = j / (float)Rows, a = i % Seg * Mathf.Tau / Seg;
            float r = radius * Mathf.Lerp(1f, .12f, Mathf.Pow(k, 1.3f)) * (1 + noise.GetNoise2D(i % Seg * 3, j * 3) * .8f);
            return new Vector3(Mathf.Cos(a) * r, k * height + noise.GetNoise2D(j * 5, i % Seg) * height * .06f, Mathf.Sin(a) * r);
        }
        void V(Vector3 v) => st.AddVertex(v);
        for (int i = 0; i < Seg; i++)
            for (int j = 0; j < Rows; j++)
            {
                V(P(i, j)); V(P(i + 1, j)); V(P(i + 1, j + 1));
                V(P(i, j)); V(P(i + 1, j + 1)); V(P(i, j + 1));
            }
        st.SetSmoothGroup(uint.MaxValue);
        st.GenerateNormals();
        return st.Commit();
    }

    void Mountains(Material rock)
    {
        if (Def.Floor == 7) return;
        var far = Rig.Mat(C(Def.FloorA).Lerp(C(Def.SkyLow), .45f).Darkened(.2f), 1);
        for (int i = 0; i < 16; i++)
            Add(Crag(R(8, 15), R(9, 24)), far, Polar(i * 22.5f + R(-8, 8), R(55, 75), R(-14, -8)), new Vector3(0, R(0, 6), 0));
    }

    void Fluid()
    {
        var m = new ShaderMaterial { Shader = fluidShader };
        (string a, string b, float glow, float speed, float alpha, float y) = Def.Fluid switch
        {
            "lava" => ("8a1800", "ffb020", 1.0f, .5f, 1f, -1.6f),
            "water" => ("0c3a5a", "7ad8e8", .12f, 1f, 1f, -1.3f),
            "void" => ("06000e", "8a30ff", .7f, .7f, 1f, -6f),
            _ => ("e8f0ff", "ffffff", .35f, .4f, .75f, -7f),
        };
        m.SetShaderParameter("a", C(a)); m.SetShaderParameter("b", C(b));
        m.SetShaderParameter("glow", glow); m.SetShaderParameter("speed", speed); m.SetShaderParameter("alpha", alpha);
        m.SetShaderParameter("noise", noiseTex);
        Add(new PlaneMesh { Size = new Vector2(160, 160), SubdivideWidth = 48, SubdivideDepth = 48 }, m, new Vector3(0, y, 0));
    }

    void Float(Node3D n, float spin, float bob) => moving.Add((n, spin, bob, n.Position));

    Node3D Group(Vector3 at, float yawDeg = 0)
    {
        var n = new Node3D { Position = at, RotationDegrees = new Vector3(0, yawDeg, 0) };
        AddChild(n);
        return n;
    }

    void Ring(Action<Node3D, int> build, int count, float radius, float y = 0, float offset = 0)
    {
        for (int i = 0; i < count; i++)
        {
            float deg = offset + i * 360f / count;
            build(Group(Polar(deg, radius, y), deg), i);
        }
    }

    void Column(Node3D g, Material m, float h, float r)
    {
        Add(Cyl(r * .8f, r, h), m, new Vector3(0, h / 2, 0), null, g);
        Add(Box(r * 2.8f, .5f, r * 2.8f), m, new Vector3(0, h + .2f, 0), null, g);
        Add(Box(r * 2.6f, .5f, r * 2.6f), m, new Vector3(0, .1f, 0), null, g);
    }

    void Pagoda(Node3D g, Material wall, Material roof, int tiers, float s)
    {
        for (int i = 0; i < tiers; i++)
        {
            float w = s * (1 - i * .18f), y = i * s * .75f;
            Add(Box(w, s * .5f, w), wall, new Vector3(0, y + s * .25f, 0), null, g);
            Add(Cyl(w * .25f, w * 1.0f, s * .3f, 4), roof, new Vector3(0, y + s * .62f, 0), new Vector3(0, Mathf.Pi / 4, 0), g);
        }
    }

    void Gear(Node3D g, Material m, float r, Vector3 at, float spin)
    {
        var wheel = new Node3D { Position = at };
        g.AddChild(wheel);
        Add(Torus(r * .7f, r), m, Vector3.Zero, new Vector3(Mathf.Pi / 2, 0, 0), wheel);
        for (int i = 0; i < 10; i++)
        {
            var dir = Vector3.Right.Rotated(Vector3.Back, i * Mathf.Tau / 10);
            Add(Box(r * .34f, r * .2f, r * .22f), m, dir * r * 1.06f, new Vector3(0, 0, i * Mathf.Tau / 10), wheel);
        }
        Add(Box(r * 1.6f, r * .16f, r * .16f), m, Vector3.Zero, null, wheel);
        Add(Box(r * .16f, r * 1.6f, r * .16f), m, Vector3.Zero, null, wheel);
        moving.Add((wheel, spin, -1, at));
    }

    void Tree(Node3D g, Material bark, Material leaf, float s)
    {
        Add(Cyl(s * .25f, s * .5f, s * 3), bark, new Vector3(0, s * 1.5f, 0), null, g);
        for (int i = 0; i < 5; i++)
            Add(Ball(s * R(.8f, 1.3f)), leaf, new Vector3(R(-s, s), s * R(3, 4.2f), R(-s, s)), null, g);
    }

    void Landmarks()
    {
        var stone = Rig.Mat(C(Def.FloorA).Darkened(.15f), .9f);
        var dark = Rig.Mat(C(Def.FloorA).Darkened(.55f), .9f);
        var accent = Rig.Mat(C(Def.Accent), .3f, .2f, 1.8f);
        var metal = Rig.Mat(C("b89050"), .35f, .85f);
        var iron = Rig.Mat(C("5a6070"), .45f, .8f);
        var wood = Rig.Mat(C("5a3a24"), .9f);
        var leaf = Rig.Mat(C("3f8a3a"), .9f);
        switch (Def.Props)
        {
            case "volcano":
                Add(Cyl(5, 24, 30, 20), dark, Polar(0, 62, 6));
                Add(Cyl(4.6f, 4.8f, 1, 20), accent, Polar(0, 62, 21));
                Ring((g, i) => { Add(Crag(2, R(5, 9)), dark, new Vector3(0, -1.5f, 0), null, g); Add(Ball(.5f), accent, new Vector3(0, .3f, 1.8f), null, g); }, 8, 27);
                break;
            case "ruins":
                Ring((g, i) => { Column(g, stone, i % 3 == 0 ? R(3, 4) : R(7, 9), .9f); if (i % 3 == 0) Add(Cyl(.7f, .7f, 4), stone, new Vector3(1.5f, .4f, 0), new Vector3(0, 0, 1.5f), g); }, 14, 24, -1.5f);
                Ring((g, i) => Add(Cyl(.3f, 2.2f, 30, 8), Vfx.Glow(new Color(.6f, 1, .9f, .08f)), new Vector3(0, 12, 0), new Vector3(0, 0, .3f), g), 5, 18);
                break;
            case "pyramid":
                Add(Cyl(0, 28, 26, 4), stone, Polar(0, 62, 9), new Vector3(0, Mathf.Pi / 4, 0));
                Add(Cyl(0, 3, 3, 4), accent, Polar(0, 62, 23), new Vector3(0, Mathf.Pi / 4, 0));
                Add(Cyl(0, 15, 14, 4), dark, Polar(55, 56, 3));
                Ring((g, i) => { Add(Box(1.4f, 8, 1.4f), stone, new Vector3(0, 3, 0), null, g); Add(Cyl(0, 1, 1.4f, 4), accent, new Vector3(0, 7.7f, 0), new Vector3(0, Mathf.Pi / 4, 0), g); }, 8, 25, 0, 22.5f);
                break;
            case "airships":
                Ring((g, i) =>
                {
                    Add(Ball(3), Rig.Mat(C(i % 2 == 0 ? "c84a3a" : "3a6ab8"), .7f), new Vector3(0, 6, 0), null, g).Scale = new Vector3(2.2f, 1, 1);
                    Add(Box(6, 1.6f, 2.4f), wood, new Vector3(0, 1.6f, 0), null, g);
                    Add(Box(.15f, 3, .15f), metal, new Vector3(2, 3.4f, 0), null, g); Add(Box(.15f, 3, .15f), metal, new Vector3(-2, 3.4f, 0), null, g);
                    Float(g, 0, .9f);
                }, 4, 36, -1, 20);
                Ring((g, i) => { Add(Cyl(.25f, .25f, 3), wood, new Vector3(0, 1.2f, 0), null, g); Add(Box(5.2f, .2f, .2f), wood, new Vector3(0, 2.4f, 0), null, g); }, 18, 22.3f);
                break;
            case "glacier":
                Add(Box(10, 3, 5), stone, Polar(0, 27, .5f));
                Add(Box(6, 12, 1.5f), stone, Polar(0, 29, 6));
                for (int s = -1; s <= 1; s += 2) Add(Cyl(0, 1.4f, 14, 5), accent, Polar(s * 9, 28, 7));
                Ring((g, i) => { for (int k = 0; k < 3; k++) Add(Cyl(0, R(.5f, 1.3f), R(3, 8), 5), Rig.Mat(C("b8e4ff"), .08f, .3f, .25f), new Vector3(R(-2, 2), 1.5f, R(-1, 1)), new Vector3(R(-.3f, .3f), 0, R(-.3f, .3f)), g); }, 11, 26, -1, 25);
                break;
            case "power":
                Ring((g, i) =>
                {
                    Add(Cyl(.3f, 1.1f, 11, 4), iron, new Vector3(0, 5, 0), null, g);
                    for (int k = 0; k < 3; k++) Add(Torus(.7f, 1.0f), metal, new Vector3(0, 7 + k * 1.3f, 0), null, g);
                    Add(Ball(.8f), accent, new Vector3(0, 11.4f, 0), null, g);
                }, 6, 26, 0, 30);
                Ring((g, i) => Add(Box(14, R(14, 26), 8), dark, new Vector3(0, 2, 0), null, g), 10, 42);
                break;
            case "greattree":
                var trunk = Group(Polar(0, 40));
                Add(Cyl(5, 9, 30, 12), wood, new Vector3(0, 10, 0), null, trunk);
                for (int i = 0; i < 9; i++) Add(Ball(R(6, 9)), leaf, new Vector3(R(-12, 12), R(22, 30), R(-6, 6)), null, trunk);
                for (int i = -2; i <= 2; i++) Add(Cyl(.4f, 1.8f, 16, 7), wood, new Vector3(i * 6, -.5f, 8), new Vector3(1.35f, i * -.4f, 0), trunk);
                Ring((g, i) => Tree(g, wood, leaf, R(1, 1.6f)), 9, 27, -1.5f, 40);
                break;
            case "sanctuary":
                var red = Rig.Mat(C("b83a30"), .7f);
                var roof = Rig.Mat(C("33405a"), .5f, .3f);
                for (int s = -1; s <= 1; s += 2) Add(Cyl(.45f, .55f, 8), red, Polar(s * 8, 24, 3.6f));
                Add(Box(9, .7f, 1), red, Polar(0, 23.8f, 7.6f)); Add(Box(7.5f, .4f, .7f), roof, Polar(0, 23.8f, 6.4f));
                foreach (var deg in new[] { -50f, 55f, 130f, 230f }) Pagoda(Group(Polar(deg, 34, 0), deg), stone, roof, 3, 5);
                Ring((g, i) => Tree(g, wood, Rig.Mat(C("ff9ab8"), .9f), .8f), 6, 25, -.5f, 30);
                break;
            case "city":
                Ring((g, i) =>
                {
                    float h = R(12, 28);
                    Add(Box(R(5, 8), h, R(5, 8)), dark, new Vector3(0, h / 2 - 5, 0), new Vector3(R(-.08f, .08f), 0, R(-.08f, .08f)), g);
                    for (int k = 0; k < 4; k++) Add(Box(R(.3f, 2.5f), .25f, .1f), accent, new Vector3(R(-2, 2), R(0, h - 8), 4.1f), null, g);
                }, 16, 34);
                Ring((g, i) => { Add(Cyl(0, .8f, R(3, 6), 5), accent, new Vector3(0, 1, 0), new Vector3(R(-.4f, .4f), 0, R(-.4f, .4f)), g); }, 7, 23.5f, -.5f, 10);
                break;
            case "foundry":
                Ring((g, i) => Gear(g, i % 2 == 0 ? metal : iron, R(3, 5), new Vector3(0, R(2, 6), 0), i % 2 == 0 ? .4f : -.6f), 7, 28);
                Ring((g, i) => { Add(Cyl(1.2f, 1.6f, 16), dark, new Vector3(0, 5, 0), null, g); Add(Torus(1.1f, 1.5f), accent, new Vector3(0, 13, 0), null, g); }, 5, 37, 0, 36);
                break;
            case "geothermal":
                Ring((g, i) =>
                {
                    Add(Cyl(2, 2, 7, 14), iron, new Vector3(0, 2.5f, 0), null, g);
                    Add(Ball(2), iron, new Vector3(0, 6, 0), null, g).Scale = new Vector3(1, .5f, 1);
                    Add(Cyl(.5f, .5f, 11), metal, new Vector3(0, 4.5f, 0), new Vector3(0, 0, Mathf.Pi / 2), g);
                    Add(Torus(2, 2.2f), accent, new Vector3(0, 4, 0), null, g);
                }, 7, 28, -1, 15);
                break;
            case "observatory":
                Ring((g, i) => { Column(g, stone, 5, .5f); Add(Ball(.5f), accent, new Vector3(0, 5.9f, 0), null, g); }, 12, 23.5f, 0, 15);
                for (int i = 0; i < 3; i++) { var o = Group(Polar(0, 36, 12)); Add(Torus(9 + i * 2.5f, 9.4f + i * 2.5f), metal, Vector3.Zero, new Vector3(1.2f + i * .5f, 0, i * .7f), o); Float(o, .15f * (i + 1), 0); }
                Add(Ball(3.5f), accent, Polar(0, 36, 12));
                break;
            case "cavern":
                Ring((g, i) =>
                {
                    Add(Crag(R(2, 4), R(10, 18)), dark, new Vector3(0, -2, 0), null, g);
                    Add(Crag(R(1.5f, 3), R(6, 10)), dark, new Vector3(3, 18, 0), new Vector3(Mathf.Pi, 0, 0), g);
                }, 14, 29);
                Ring((g, i) =>
                {
                    float h = R(1, 3.5f);
                    Add(Cyl(.12f, .2f, h), stone, new Vector3(0, h / 2, 0), null, g);
                    Add(Ball(R(.5f, 1.1f)), Rig.Mat(C(i % 2 == 0 ? "20ffd0" : "7a70ff"), .4f, 0, 1.6f), new Vector3(0, h, 0), null, g).Scale = new Vector3(1, .45f, 1);
                }, 18, 23.5f, -.3f);
                break;
            case "voidspire":
                Add(Cyl(0, 5, 40, 6), dark, Polar(0, 48, 8)); Add(Ball(1.5f), accent, Polar(0, 48, 30));
                for (int i = 0; i < 22; i++)
                {
                    var g = Group(Polar(i * 16.4f, R(27, 44), R(-4, 14)));
                    Add(Crag(R(.8f, 2.6f), R(2, 5)), dark, Vector3.Zero, new Vector3(R(-1, 1), R(0, 6), R(-1, 1)), g);
                    Add(Box(.2f, R(1, 2), .2f), accent, new Vector3(0, -1, 0), null, g);
                    Float(g, R(-.3f, .3f), R(.4f, 1.4f));
                }
                break;
            case "altar":
                Ring((g, i) => { Column(g, stone, 7, .7f); Add(Ball(.6f), accent, new Vector3(0, 8, 0), null, g); }, 8, 24, 0, 22.5f);
                Gear(this, metal, 11, Polar(0, 40, 12), .2f);
                Gear(this, metal, 5, Polar(22, 38, 6), -.44f);
                Gear(this, metal, 6, Polar(-22, 38, 18), -.36f);
                break;
            default: // crystal
                var trunk2 = Group(Polar(0, 32));
                var crystal = Rig.Mat(C("9ae8ff"), .05f, .4f, .6f);
                Add(Cyl(1.2f, 3.5f, 14, 6), crystal, new Vector3(0, 5, 0), null, trunk2);
                for (int i = 0; i < 26; i++) Add(Cyl(0, R(.6f, 1.4f), R(3, 7), 5), i % 3 == 0 ? accent : crystal, new Vector3(R(-9, 9), R(11, 18), R(-4, 4)), new Vector3(R(-1.2f, 1.2f), 0, R(-1.2f, 1.2f)), trunk2);
                Ring((g, i) => Add(Cyl(0, R(.6f, 1.2f), R(3, 7), 5), crystal, new Vector3(0, 1, 0), new Vector3(R(-.3f, .3f), 0, R(-.3f, .3f)), g), 12, 25, -.5f, 15);
                break;
        }
    }

    void Motes()
    {
        (string color, float speed, Vector3 gravity, float size) = Def.Motes switch
        {
            "ember" => ("ff8030", 1f, new Vector3(0, 1.2f, 0), .09f),
            "bubble" => ("a0f0ff", .5f, new Vector3(0, .8f, 0), .09f),
            "dust" => ("ffe0a0", 1.5f, new Vector3(.8f, 0, 0), .06f),
            "snow" => ("ffffff", .6f, new Vector3(.6f, -1.5f, 0), .08f),
            "spark" => ("ffe050", 2f, new Vector3(0, -2, 0), .06f),
            "leaf" => ("8aff60", .8f, new Vector3(.5f, -.7f, 0), .14f),
            "petal" => ("ffb0c8", .8f, new Vector3(.6f, -.6f, 0), .13f),
            "steam" => ("d0fff0", .4f, new Vector3(0, .9f, 0), .2f),
            _ => (Def.Accent, .3f, new Vector3(0, .1f, 0), .08f),
        };
        AddChild(new CpuParticles3D
        {
            Amount = new[] { 40, 110, 220 }[Save.Data.Quality], Lifetime = 7, Preprocess = 7, Position = new Vector3(0, 5, 0),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(22, 5, 22),
            Mesh = new SphereMesh { Radius = size * .35f, Height = size * .9f, RadialSegments = 4, Rings = 1 }, MaterialOverride = Vfx.Glow(new Color(C(color), .5f)),
            Direction = Vector3.Up, Spread = 180, InitialVelocityMin = 0, InitialVelocityMax = speed, Gravity = gravity,
        });
    }

    public override void _Process(double delta)
    {
        clock += (float)delta;
        foreach (var (node, spin, bob, home) in moving)
        {
            if (bob < 0) node.RotateZ(spin * (float)delta);
            else
            {
                node.RotateY(spin * (float)delta);
                if (bob > 0) node.Position = home + Vector3.Up * Mathf.Sin(clock * .6f + home.X) * bob;
            }
        }
    }
}
