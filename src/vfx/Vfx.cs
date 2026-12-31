using System.Collections.Generic;
using Godot;

/// Pooled, bounded combat effects. Nothing here affects gameplay or collision.
public partial class Vfx : Node3D
{
    record Fx(MeshInstance3D Node, StandardMaterial3D Mat) { public float T, Life, From, To, Rise; public Vector3 Axis; }
    readonly List<Fx> live = new();
    readonly Stack<Fx> free = new();
    readonly CpuParticles3D[] sparks = new CpuParticles3D[14];
    readonly Label3D[] numbers = new Label3D[20];
    readonly float[] numberT = new float[20];
    int sparkAt, numberAt;

    public static Mesh Ring, Ball, Column, Shard, Arc;
    static int Cap => new[] { 30, 60, 100 }[Save.Data.Quality];

    static void Init()
    {
        Ring ??= new TorusMesh { InnerRadius = .86f, OuterRadius = 1f, Rings = 32, RingSegments = 6 };
        Ball ??= new SphereMesh { Radius = 1, Height = 2, RadialSegments = 16, Rings = 8 };
        Column ??= new CylinderMesh { TopRadius = .6f, BottomRadius = 1, Height = 1, RadialSegments = 14, CapTop = false, CapBottom = false };
        Shard ??= new CylinderMesh { TopRadius = 0, BottomRadius = .35f, Height = 1.6f, RadialSegments = 5 };
        Arc ??= ArcMesh();
    }

    static Mesh ArcMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= 16; i++)
        {
            float k = i / 16f, a = Mathf.Lerp(-1.4f, 1.4f, k);
            var d = new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a));
            st.SetColor(new Color(1, 1, 1, k)); st.AddVertex(d * (1f - .42f * Mathf.Sin(k * Mathf.Pi)));
            st.SetColor(new Color(1, 1, 1, k)); st.AddVertex(d);
        }
        return st.Commit();
    }

    public static StandardMaterial3D Glow(Color c, bool additive = true) => new()
    {
        AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true,
    };

    public override void _Ready()
    {
        Init();
        var quad = new BoxMesh { Size = Vector3.One * 0.12f };
        for (int i = 0; i < sparks.Length; i++)
        {
            var m = Glow(Colors.White);
            sparks[i] = new CpuParticles3D
            {
                Emitting = false, OneShot = true, Amount = new[] { 8, 14, 22 }[Save.Data.Quality], Lifetime = .45, Explosiveness = 1,
                Mesh = quad, MaterialOverride = m, Direction = Vector3.Up, Spread = 180, InitialVelocityMin = 3, InitialVelocityMax = 8,
                Gravity = new Vector3(0, -14, 0), ScaleAmountMin = .5f, ScaleAmountMax = 1.4f, LocalCoords = false,
            };
            AddChild(sparks[i]);
        }
        for (int i = 0; i < numbers.Length; i++)
        {
            numbers[i] = new Label3D { Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FontSize = 64, OutlineSize = 16, PixelSize = .008f, Visible = false };
            AddChild(numbers[i]);
        }
    }

    public void Sparks(Vector3 at, Color c)
    {
        var p = sparks[sparkAt = (sparkAt + 1) % sparks.Length];
        p.Position = at;
        ((StandardMaterial3D)p.MaterialOverride).AlbedoColor = c;
        p.Restart();
        p.Emitting = true;
    }

    public void Number(Vector3 at, string text, Color c)
    {
        int i = numberAt = (numberAt + 1) % numbers.Length;
        numbers[i].Text = text;
        numbers[i].Modulate = c;
        numbers[i].Position = at + new Vector3((float)GD.RandRange(-.4, .4), 0, 0);
        numbers[i].Visible = true;
        numberT[i] = .7f;
    }

    /// Spawns a mesh that scales from..to over life while fading out.
    public MeshInstance3D Burst(Mesh mesh, Vector3 at, Color c, float from, float to, float life, float rise = 0, Vector3? axis = null)
    {
        if (live.Count >= Cap) Recycle(0);
        if (!free.TryPop(out var f))
        {
            var mat = Glow(c);
            f = new Fx(new MeshInstance3D { MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }, mat);
            AddChild(f.Node);
        }
        f.Node.Mesh = mesh;
        f.Node.Position = at;
        f.Node.Rotation = Vector3.Zero;
        f.Node.Visible = true;
        f.T = 0; f.Life = life; f.From = from; f.To = to; f.Rise = rise; f.Axis = axis ?? Vector3.One;
        f.Mat.AlbedoColor = c;
        f.Node.Scale = f.Axis * Mathf.Max(.01f, from);
        live.Add(f);
        return f.Node;
    }

    void Recycle(int i)
    {
        live[i].Node.Visible = false;
        free.Push(live[i]);
        live.RemoveAt(i);
    }

    public void Shockwave(Vector3 at, float radius, Color c) => Burst(Ring, at + Vector3.Up * .25f, c, .2f, radius, .35f);

    public void Slash(Vector3 at, float yaw, float reach, Color c, float roll = 0)
    {
        var n = Burst(Arc, at, c, reach * .7f, reach, .16f);
        n.Rotation = new Vector3(0, yaw, roll);
    }

    public void Pillar(Vector3 at, float radius, float height, Color c, float life = .5f)
        => Burst(Column, at + Vector3.Up * height / 2, new Color(c, c.A * .24f), 1, 1.25f, life, 0, new Vector3(radius, height, radius));

    public void Bolt(Vector3 from, Vector3 to, Color c)
    {
        var prev = from;
        for (int i = 1; i <= 4; i++)
        {
            var p = from.Lerp(to, i / 4f);
            if (i < 4) p += new Vector3((float)GD.RandRange(-.6, .6), (float)GD.RandRange(-.6, .6), (float)GD.RandRange(-.6, .6));
            Line(prev, p, .08f, c, .18f);
            prev = p;
        }
    }

    public void Line(Vector3 from, Vector3 to, float width, Color c, float life)
    {
        var d = to - from;
        float len = d.Length();
        if (len < .05f) return;
        var n = Burst(Column, (from + to) / 2, c, 1, .6f, life, 0, new Vector3(width, len, width));
        var y = d / len;
        var x = y.Cross(Mathf.Abs(y.Y) > .95f ? Vector3.Right : Vector3.Up).Normalized();
        n.Basis = new Basis(x * width, y * len, x.Cross(y) * width);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        StageShows(dt);
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var f = live[i];
            f.T += dt;
            float k = f.T / f.Life;
            if (k >= 1) { Recycle(i); continue; }
            // Bolts and lines keep their orientation basis; only fade them.
            if (f.Axis.Y <= 1.0001f || f.Node.Mesh != Column) f.Node.Scale = f.Axis * Mathf.Lerp(f.From, f.To, 1 - (1 - k) * (1 - k));
            f.Node.Position += Vector3.Up * f.Rise * dt;
            var c = f.Mat.AlbedoColor;
            c.A = Mathf.Min(c.A, 1 - k * k);
            f.Mat.AlbedoColor = c;
        }
        for (int i = 0; i < numbers.Length; i++)
        {
            if (!numbers[i].Visible) continue;
            numbers[i].Position += Vector3.Up * 1.6f * dt;
            if ((numberT[i] -= dt) <= 0) numbers[i].Visible = false;
        }
    }
}
