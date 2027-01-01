using System;
using Godot;

/// The whole roster standing on a turning stage. Drag to spin it; tap to open character select.
public partial class Carousel : SubViewportContainer
{
    public Action Chosen;
    // Wider than deep, so the neighbours fan out to the sides.
    const float Radius = 3.0f, Wide = 1.12f;
    static int front;
    readonly Rig[] rigs = new Rig[Fighters.All.Length];
    SubViewport view;
    int tick;
    float angle;
    Label name;
    float turn, hold = 2.5f, dragged;
    bool held;

    float Step => Mathf.Tau / rigs.Length;

    public override void _Ready()
    {
        Stretch = true;
        // A slightly soft picture on lower tiers keeps the menu snappy.
        view = new SubViewport { TransparentBg = true, OwnWorld3D = true, Msaa3D = Save.Data.Quality > 1 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled, Scaling3DScale = Save.Data.Quality > 1 ? 1 : .75f };
        AddChild(view);
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, -30, 0), LightEnergy = 1.2f });
        var camera = new Camera3D { Position = new Vector3(0, 2.5f, Radius + 5.7f), Fov = 33, Current = true };
        camera.RotationDegrees = new Vector3(-10.5f, 0, 0);
        view.AddChild(camera);

        var floor = new CylinderMesh { TopRadius = Radius + .9f, BottomRadius = Radius + 1.05f, Height = .18f, RadialSegments = 48, Rings = 1 };
        view.AddChild(new MeshInstance3D { Mesh = floor, Position = new Vector3(0, -.1f, 0), Scale = new Vector3(Wide, 1, 1), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("1c1224"), Roughness = .7f } });
        foreach (var r in new[] { Radius + .9f, Radius - .75f })
            view.AddChild(new MeshInstance3D { Scale = new Vector3(Wide, 1, 1), Mesh = new TorusMesh { InnerRadius = r - .045f, OuterRadius = r, Rings = 64, RingSegments = 4 }, MaterialOverride = Vfx.Glow(new Color(Ui.Orange, .75f)) });

        for (int i = 0; i < rigs.Length; i++)
        {
            var f = Fighters.All[i];
            var rig = rigs[i] = Rig.Build(f.Element.ToString().ToLowerInvariant(), f.Color, 1, false);
            rig.Posing = true;
            view.AddChild(rig);
            rig.Inked(false);
        }

        name = Ui.Label("", 34, Ui.Paper);
        name.SetAnchorsPreset(LayoutPreset.BottomWide);
        name.OffsetTop = -56;
        var overlay = new Control { MouseFilter = MouseFilterEnum.Ignore };
        overlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(overlay);
        overlay.AddChild(name);
        turn = angle = -front * Step;
        Feature();
        Place(0);
    }

    void Feature()
    {
        var f = Fighters.All[front];
        name.Text = $"{f.Name.ToUpperInvariant()}  ·  {f.Title}";
        name.AddThemeColorOverride("font_color", f.Color.Lightened(.35f));
        // The fighter arriving in front shows a technique, then settles back into their stance.
        rigs[front].Perform("skill", .45f, 1.1f);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
        {
            if (click.Pressed) { held = true; dragged = 0; }
            else
            {
                if (held && dragged < 14) Chosen?.Invoke();
                held = false;
                hold = 3;
            }
        }
        else if (e is InputEventMouseMotion move && held)
        {
            dragged += Mathf.Abs(move.Relative.X);
            turn += move.Relative.X * .006f;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (!held)
        {
            if ((hold -= dt) <= 0) { turn -= Step; hold = 4; }
        }
        // Ease toward the nearest place so someone is always square to the camera.
        float rest = Mathf.Round(turn / Step) * Step;
        angle = Mathf.Lerp(angle, held ? turn : rest, 1 - Mathf.Exp(-7 * dt));
        if (!held) turn = rest;
        int now = Mathf.PosMod(Mathf.RoundToInt(-angle / Step), rigs.Length);
        if (now != front) { front = now; Feature(); }
        Place(dt);
        // The stage redraws every other frame, leaving the menu itself free to answer taps at full rate.
        if (++tick % 2 == 0) view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    void Place(float dt)
    {
        for (int i = 0; i < rigs.Length; i++)
        {
            float a = i * Step + angle;
            rigs[i].Position = new Vector3(Mathf.Sin(a) * Radius * Wide, 0, Mathf.Cos(a) * Radius);
            rigs[i].Rotation = new Vector3(0, a * .45f + Mathf.Pi, 0);
            rigs[i].Scale = Vector3.One * (i == front ? 1.2f : 1);
            // Only the front five are drawn; the ones round the back are mostly hidden anyway.
            int apart = Mathf.Abs(Mathf.PosMod(i - front + rigs.Length / 2, rigs.Length) - rigs.Length / 2);
            rigs[i].Visible = apart <= 2;
            if (rigs[i].Visible) rigs[i].Animate(dt, 0, false, false, false);
        }
    }
}
