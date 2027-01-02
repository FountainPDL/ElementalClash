using System.Collections.Generic;
using Godot;

public enum Swing { Right, Left, Thrust, Overhead, Spin, Kick }

/// A Blender-built stickman warrior (art/characters/*.glb) with toon shading, glow outline,
/// element aura, awakened form and hit-synchronised animation.
public partial class Rig : Node3D
{
    const string ToonCode = @"
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled;
uniform vec3 rim : source_color; uniform float shade = 1.0; uniform float emit = 0.1;
uniform float rim_power = 0.6; uniform float gloss = 0.0;
void vertex() {
    float w = UV.x;
    VERTEX.x += sin(TIME * 7.0 + VERTEX.y * 11.0) * 0.03 * w;
    VERTEX.z += cos(TIME * 6.0 + VERTEX.y * 9.0) * 0.03 * w;
}
void fragment() {
    vec3 c = COLOR.rgb * shade;
    float f = smoothstep(0.55, 0.78, 1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0));
    ALBEDO = c;
    // Flat cel base (no ambient) plus a crisp edge light: the anime look, and cheap.
    EMISSION = c * (0.38 + emit) + rim * f * rim_power;
}
void light() {
    float band = smoothstep(-0.03, 0.09, dot(NORMAL, LIGHT)) * step(0.5, ATTENUATION);
    DIFFUSE_LIGHT += LIGHT_COLOR * band * 0.22;
    float spec = smoothstep(0.5, 0.62, pow(max(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0), 24.0));
    SPECULAR_LIGHT += LIGHT_COLOR * spec * gloss * band;
}";

    const string GlowCode = @"
shader_type spatial;
render_mode cull_disabled, unshaded;
uniform float shade = 1.0;
void vertex() {
    float w = UV.x;
    VERTEX.x += sin(TIME * 9.0 + VERTEX.y * 13.0) * 0.04 * w;
    VERTEX.y += sin(TIME * 11.0 + VERTEX.x * 17.0) * 0.03 * w;
    VERTEX.z += cos(TIME * 8.0 + VERTEX.y * 10.0) * 0.04 * w;
}
void fragment() {
    float pulse = 1.0 + 0.12 * sin(TIME * 4.0 + UV.x * 6.0);
    ALBEDO = COLOR.rgb * mix(1.0, shade, 0.5) * 1.15 * pulse;
}";

    const string OutlineCode = @"
shader_type spatial;
render_mode cull_front, unshaded;
uniform vec3 rim : source_color; uniform float width = 0.011;
void vertex() { VERTEX += NORMAL * width; }
void fragment() { ALBEDO = rim; }";

    static Shader toon, glow, outline;
    static readonly Dictionary<string, PackedScene> scenes = new();
    static readonly Dictionary<string, ShaderMaterial> materials = new();
    static readonly Dictionary<string, StandardMaterial3D> plain = new();

    /// Simple PBR material for arena props.
    public static StandardMaterial3D Mat(Color c, float rough = .7f, float metal = 0, float glowEnergy = 0)
    {
        string key = $"{c.ToHtml()}{rough}{metal}{glowEnergy}{Save.Data.Quality}";
        if (plain.TryGetValue(key, out var m)) return m;
        // Per-vertex lighting on lower tiers: props are flat colours, so it looks alike and costs far less.
        bool fine = Save.Data.Quality > 1;
        m = new StandardMaterial3D { AlbedoColor = c, Roughness = rough, Metallic = metal, RimEnabled = fine, Rim = .5f, RimTint = .6f,
            ShadingMode = fine ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.PerVertex };
        if (glowEnergy > 0) { m.EmissionEnabled = true; m.Emission = c; m.EmissionEnergyMultiplier = glowEnergy; }
        return plain[key] = m;
    }

    static ShaderMaterial Surface(string kind, Color rim, float shade)
    {
        string key = $"{kind}{rim.ToHtml()}{shade}{Save.Data.Quality}";
        if (materials.TryGetValue(key, out var m)) return m;
        toon ??= new Shader { Code = ToonCode };
        glow ??= new Shader { Code = GlowCode };
        outline ??= new Shader { Code = OutlineCode };
        m = new ShaderMaterial { Shader = kind == "glow" ? glow : toon };
        m.SetShaderParameter("shade", shade);
        if (kind != "glow")
        {
            m.SetShaderParameter("rim", rim);
            m.SetShaderParameter("emit", kind == "cloth" ? .34f : kind == "metal" ? .12f : .06f);
            m.SetShaderParameter("rim_power", kind == "body" ? .75f : .25f);
            m.SetShaderParameter("gloss", kind == "metal" ? .2f : 0f);
            // Coloured edge light around black bodies keeps silhouettes readable on any arena.
            if (Save.Data.Quality > (kind == "body" ? 0 : 1))
            {
                // Bodies get a glowing edge; on High, clothes and armour also get a thin ink line.
                var edge = new ShaderMaterial { Shader = outline };
                edge.SetShaderParameter("rim", kind == "body" ? rim.Darkened(.1f) : new Color("0b0710"));
                edge.SetShaderParameter("width", kind == "body" ? .011f : .007f);
                m.NextPass = edge;
            }
        }
        return materials[key] = m;
    }

    AnimationPlayer anim;
    MeshInstance3D body, awaken;
    CpuParticles3D aura, surge;
    StandardMaterial3D overlay;
    Color color, tint;
    bool overlayOn, hasTint;
    float attackT, startup, recover, flash, cast, pos, hurt;
    Swing swing;
    float perfT, perfRelease, perfTotal, perfMark, perfLength;
    string current = "";

    /// Turns the outlines off for crowds, where they cost more than they show.
    public void Inked(bool on)
    {
        if (on) return;
        foreach (var node in FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            if (mesh.Mesh == null) continue;
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                if (mesh.GetSurfaceOverrideMaterial(i) is ShaderMaterial { NextPass: not null } m)
                {
                    var bare = (ShaderMaterial)m.Duplicate();
                    bare.NextPass = null;
                    mesh.SetSurfaceOverrideMaterial(i, bare);
                }
        }
    }

    /// Menus hold the fighter in a display stance instead of the battle idle.
    public bool Posing;

    float demo;
    /// Menus play a looping clip (such as "victory") for a few seconds.
    public void Demo(string clip, float seconds) { demo = seconds; attackT = 0; perfT = 0; cast = 0; anim.Play(clip, .12); current = clip; }

    public static Rig Build(string model, Color rim, float shade = 1f, bool particles = true)
    {
        if (!scenes.TryGetValue(model, out var scene)) scenes[model] = scene = GD.Load<PackedScene>($"res://art/characters/{model}.glb");
        var r = new Rig { color = rim };
        var root = scene.Instantiate<Node3D>();
        r.AddChild(root);
        foreach (var node in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                mesh.SetSurfaceOverrideMaterial(i, Surface(mesh.Mesh.SurfaceGetMaterial(i).ResourceName, rim, shade));
            if (mesh.Name.ToString().StartsWith("Awaken")) r.awaken = mesh; else r.body = mesh;
        }
        r.awaken.Visible = false;
        r.anim = (AnimationPlayer)root.FindChild("AnimationPlayer", true, false);
        r.anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        foreach (var name in new[] { "idle", "run", "charge", "jump", "guard", "pose", "launched" })
            r.anim.GetAnimation(name).LoopMode = name == "jump" ? Animation.LoopModeEnum.None : Animation.LoopModeEnum.Linear;
        r.anim.Play("idle");
        r.anim.Advance(GD.Randf() * 2);
        r.current = "idle";
        if (particles) r.AddChild(r.aura = Particles(model, rim, false));
        // Real shadows are a High-only luxury; other tiers get a soft disc underfoot.
        if (Save.Data.Quality < 2) r.AddChild(r.blob = Blob());
        return r;
    }

    static StandardMaterial3D blobMaterial;
    MeshInstance3D blob;

    static MeshInstance3D Blob()
    {
        if (blobMaterial == null)
        {
            var fade = new Gradient { Offsets = new[] { 0f, .55f, 1f }, Colors = new[] { new Color(0, 0, 0, .55f), new Color(0, 0, 0, .35f), new Color(0, 0, 0, 0) } };
            blobMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoTexture = new GradientTexture2D { Gradient = fade, Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1, .5f) },
            };
        }
        return new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(1.3f, 1.3f) }, MaterialOverride = blobMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    static CpuParticles3D Particles(string model, Color c, bool awakened)
    {
        (Vector3 gravity, float speed, float size, float life, float radius) = model switch
        {
            "fire" => (new Vector3(0, 2.6f, 0), .5f, .075f, .7f, .32f),
            "water" => (new Vector3(0, -2.2f, 0), 1.3f, .06f, .7f, .4f),
            "lightning" => (Vector3.Zero, 2.4f, .05f, .22f, .45f),
            "ice" => (new Vector3(0, -.7f, 0), .25f, .06f, 1.1f, .5f),
            "nature" => (new Vector3(0, -.5f, 0), .7f, .08f, 1.2f, .48f),
            "earth" => (new Vector3(0, .7f, 0), .2f, .09f, .9f, .55f),
            "wind" => (new Vector3(1.2f, .6f, 0), 1.1f, .05f, .7f, .5f),
            "darkness" => (new Vector3(0, .9f, 0), .25f, .12f, 1f, .34f),
            "void" => (new Vector3(0, .25f, 0), .5f, .07f, 1.1f, .55f),
            _ => (new Vector3(0, .8f, 0), .3f, .05f, .9f, .45f),
        };
        int amount = new[] { 6, 12, 20 }[Save.Data.Quality] * (awakened ? 2 : 1);
        return new CpuParticles3D
        {
            Amount = amount, Lifetime = life, Position = new Vector3(0, .7f, 0),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = radius * (awakened ? 1.6f : 1),
            // Slim diamond motes rather than blocks.
            Mesh = new SphereMesh { Radius = size * .42f, Height = size * (awakened ? 2.8f : 2.2f), RadialSegments = 4, Rings = 1 },
            MaterialOverride = Vfx.Glow(new Color(c, .55f)), Direction = Vector3.Up, Spread = 180,
            InitialVelocityMin = 0, InitialVelocityMax = speed, Gravity = gravity, ScaleAmountMin = .4f, ScaleAmountMax = 1.2f,
            LocalCoords = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    public void Attack(Swing s, float windup, float follow)
    {
        perfT = 0;
        swing = s; startup = Mathf.Max(.02f, windup); recover = Mathf.Max(.05f, follow); attackT = .0001f;
        // Restart even when the same swing repeats in a combo.
        if (current == s.ToString()) anim.Stop(true);
        anim.Play(s.ToString(), .05);
        current = s.ToString(); pos = 0;
    }

    /// Plays a signature clip ("skill" or "burst"), retimed so its release pose lands on the move's own hit frame.
    public void Perform(string clip, float release, float total)
    {
        (perfMark, perfLength) = clip == "burst" ? (1.2f, 2f) : (.4f, 1f);
        perfRelease = release; perfTotal = Mathf.Max(total, release + .05f); perfT = .0001f;
        attackT = 0; cast = 0; pos = 0;
        if (current == clip) anim.Stop(true);
        anim.Play(clip, .08);
        current = clip;
    }

    public void Cast(float time)
    {
        cast = time; attackT = 0; perfT = 0;
        if (current == "cast") anim.Stop(true);
        anim.Play("cast", .08);
        current = "cast";
    }

    public void Hurt() => hurt = .25f;
    public void Flash() => flash = .09f;
    public void Tint(Color? c) { hasTint = c.HasValue; tint = c ?? default; }
    public void CancelAttack() { attackT = 0; perfT = 0; }

    /// Shows the transformation: awakened mesh and a heavier elemental aura.
    public void Aura(Color? c, string model = "")
    {
        awaken.Visible = c.HasValue;
        surge?.QueueFree();
        surge = null;
        if (c is Color col) AddChild(surge = Particles(model, col, true));
    }

    void Loop(string name, float speed, float dt, double blend = .14)
    {
        if (current != name) { anim.Play(name, blend); current = name; }
        anim.Advance(dt * speed);
    }

    public void Animate(float dt, float speed, bool airborne, bool dodging, bool charging, bool blocking = false)
    {
        if (finished) return;
        cast -= dt; hurt -= dt; land -= dt;
        // Only a real fall earns a landing squash; a hop over the threshold does not.
        if (airborne) airTime += dt;
        else { if (airTime > .25f) land = .22f; airTime = 0; }
        Bank(dt, speed);
        if (demo > 0) { demo -= dt; anim.Advance(dt); Overlay(dt); return; }
        // The disc stays on the floor while its owner jumps.
        if (blob != null && IsInsideTree()) blob.GlobalPosition = new Vector3(GlobalPosition.X, .04f, GlobalPosition.Z);
        if (dodging) { attackT = 0; perfT = 0; Loop("dodge", 1, dt, .05); }
        else if (perfT > 0)
        {
            perfT += dt;
            float target = perfT < perfRelease ? perfMark * perfT / perfRelease
                : Mathf.Lerp(perfMark, perfLength, Mathf.Min(1, (perfT - perfRelease) / (perfTotal - perfRelease)));
            anim.Advance(Mathf.Max(0, target - pos));
            pos = target;
            if (perfT > perfTotal) perfT = 0;
        }
        else if (attackT > 0)
        {
            attackT += dt;
            // Clip timing: wind-up ends at 0.4 s, contact is at 0.567 s. Retimed to the move's own frames.
            float t = attackT, lead = startup * .7f;
            float target = t < lead ? .4f * t / lead
                : t < startup ? Mathf.Lerp(.4f, .567f, (t - lead) / (startup - lead))
                : Mathf.Lerp(.567f, 1f, Mathf.Min(1, (t - startup) / recover));
            anim.Advance(Mathf.Max(0, target - pos));
            pos = target;
            if (attackT > startup + recover) attackT = 0;
        }
        else if (cast > 0) Loop("cast", 1, dt, .08);
        else if (hurt > 0 && airborne) Loop("launched", 1, dt, .08);
        else if (hurt > 0) Loop("hurt", 1.4f, dt, .04);
        else if (blocking) Loop("guard", 1, dt, .06);
        else if (charging) Loop("charge", 1, dt, .08);
        else if (airborne) Loop(current == "launched" ? "launched" : "jump", 1, dt, .1);
        else if (land > 0 && speed <= .12f) Loop("land", 1.3f, dt, .04);
        else if (speed > .12f) Loop("run", .7f + speed * .7f, dt);
        else Loop(Posing ? "pose" : "idle", 1, dt, .18);
        Overlay(dt);
        Trail();
    }

    float land, airTime, lastYaw, bank;
    bool finished;

    /// Leans the body into a turn while moving.
    void Bank(float dt, float speed)
    {
        if (!IsInsideTree() || dt <= 0) return;
        float yaw = GlobalRotation.Y;
        float turn = Mathf.Wrap(yaw - lastYaw, -Mathf.Pi, Mathf.Pi) / dt;
        lastYaw = yaw;
        bank = Mathf.Lerp(bank, speed > .12f ? Mathf.Clamp(turn * .035f, -.22f, .22f) : 0, Mathf.Min(1, dt * 8));
        var model = GetChild<Node3D>(0);
        model.Rotation = new Vector3(0, 0, bank);
    }

    /// Plays "victory" or "defeat" on its own clock once the fight has stopped driving this rig.
    public void Finale(string clip)
    {
        finished = true;
        if (blob != null) blob.Visible = clip == "victory";
        anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Idle;
        anim.Play(clip, .18);
    }

    // ---------- weapon trail ----------
    static StandardMaterial3D trailMaterial;
    readonly List<(Vector3 near, Vector3 far)> trail = new();
    Skeleton3D skeleton;
    ImmediateMesh ribbon;
    int weaponBone = -2;

    /// A fading ribbon in the element's colour behind the weapon while it swings.
    void Trail()
    {
        if (!IsInsideTree()) return;
        if (weaponBone == -2)
        {
            weaponBone = -1;
            skeleton = FindChildren("*", "Skeleton3D", true, false) is { Count: > 0 } found ? (Skeleton3D)found[0] : null;
            for (int i = 0; skeleton != null && i < skeleton.GetBoneCount(); i++)
                if (skeleton.GetBoneName(i).StartsWith("weapon") && skeleton.GetBoneName(i).EndsWith("R")) weaponBone = i;
        }
        if (weaponBone < 0) return;
        if (attackT > 0 || perfT > 0)
        {
            var bone = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(weaponBone);
            var along = bone.Basis.Y;
            trail.Add((bone.Origin + along * .3f, bone.Origin + along * 1.15f));
            if (trail.Count > 9) trail.RemoveAt(0);
        }
        else if (trail.Count > 0) trail.RemoveAt(0);
        else return;

        if (ribbon == null)
        {
            trailMaterial ??= new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true,
            };
            ribbon = new ImmediateMesh();
            AddChild(new MeshInstance3D { Mesh = ribbon, TopLevel = true, MaterialOverride = trailMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        ribbon.ClearSurfaces();
        if (trail.Count < 2) return;
        ribbon.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < trail.Count; i++)
        {
            float k = i / (float)(trail.Count - 1);
            ribbon.SurfaceSetColor(new Color(color, k * .25f));
            ribbon.SurfaceAddVertex(trail[i].near);
            ribbon.SurfaceSetColor(new Color(color.Lightened(.5f), k * .8f));
            ribbon.SurfaceAddVertex(trail[i].far);
        }
        ribbon.SurfaceEnd();
    }

    public void Overlay(float dt)
    {
        flash -= dt;
        bool want = flash > 0 || hasTint;
        if (want)
        {
            overlay ??= Vfx.Glow(Colors.White, false);
            overlay.VertexColorUseAsAlbedo = false;
            overlay.AlbedoColor = flash > 0 && Save.Data.Flash ? new Color(1, 1, 1, .7f) : hasTint ? tint : new Color(1, .5f, .4f, .4f);
        }
        if (want == overlayOn) return;
        overlayOn = want;
        body.MaterialOverlay = awaken.MaterialOverlay = want ? overlay : null;
    }
}
