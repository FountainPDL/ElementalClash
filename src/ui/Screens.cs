using System;
using System.Collections.Generic;
using Godot;

/// Menu backdrop: a pre-painted ink picture plus a few drifting embers, so menus stay quick.
public partial class InkBackdrop : Control
{
    float t;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var art = new TextureRect { Texture = GD.Load<Texture2D>("res://art/backdrop.jpg"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore, ShowBehindParent = true };
        art.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(art);
    }

    public override void _Process(double delta)
    {
        t += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var rnd = new Random(11);
        for (int i = 0; i < 18; i++)
        {
            float x = (float)rnd.NextDouble(), y = (float)rnd.NextDouble(), v = .03f + (float)rnd.NextDouble() * .07f;
            float up = Mathf.PosMod(y - t * v, 1);
            var at = new Vector2((x + MathF.Sin(t * .7f + i) * .012f) * Size.X, up * Size.Y);
            DrawRect(new Rect2(at, new Vector2(3, 8)), new Color(1, .62f, .2f, .6f * up));
        }
    }
}

/// Roster on the left, the chosen fighter turning in 3D in the middle, stats and moves on the right.
public partial class FighterSelect : Control
{
    public Action Next, Back;
    int slot, shown;
    float yaw = 20;
    Rig rig;
    Node3D stage;
    Camera3D camera;
    readonly Button[] tiles = new Button[Fighters.All.Length];
    readonly Label[] badges = new Label[Fighters.All.Length];
    readonly Button[] slots = new Button[3];
    VBoxContainer info;

    static string Model(int i) => Fighters.All[i].Element.ToString().ToLowerInvariant();
    public static Texture2D Portrait(int i) => GD.Load<Texture2D>($"res://art/portraits/{Model(i)}.png");

    static StyleBoxFlat Frame(Color fill, Color edge, int width) => new()
    {
        BgColor = fill, BorderColor = edge, BorderWidthBottom = width, BorderWidthTop = width, BorderWidthLeft = width, BorderWidthRight = width,
        CornerRadiusTopLeft = 16, CornerRadiusBottomRight = 16,
    };

    static TextureRect Picture(Texture2D tex)
    {
        var r = new TextureRect { Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore };
        r.SetAnchorsPreset(LayoutPreset.FullRect);
        return r;
    }

    static void Style(Button b, Color fill, Color edge, int width)
    {
        foreach (var state in new[] { "normal", "hover", "pressed" }) b.AddThemeStyleboxOverride(state, Frame(fill, edge, width));
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right" }) margin.AddThemeConstantOverride("margin_" + side, 40);
        foreach (var side in new[] { "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 12);
        AddChild(margin);
        var page = Ui.Column();
        margin.AddChild(page);
        var title = Ui.Label("CHOOSE YOUR FIGHTERS", 40, Ui.Orange);
        title.HorizontalAlignment = HorizontalAlignment.Left;
        page.AddChild(title);

        var middle = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        middle.AddThemeConstantOverride("separation", 16);
        page.AddChild(middle);

        var grid = new GridContainer { Columns = 3, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        for (int i = 0; i < Fighters.All.Length; i++)
        {
            int k = i;
            var b = Ui.Quick(Ui.Button("", () => Pick(k), 112, 112));
            b.AddChild(Picture(Portrait(i)));
            var name = Ui.Label(Fighters.All[i].Name, 17, Colors.White);
            name.SetAnchorsPreset(LayoutPreset.BottomWide);
            name.OffsetTop = -24;
            b.AddChild(name);
            badges[i] = Ui.Label("", 24, Ui.Orange);
            badges[i].Position = new Vector2(8, 2);
            b.AddChild(badges[i]);
            tiles[i] = b;
            grid.AddChild(b);
        }
        middle.AddChild(grid);
        middle.AddChild(Preview());

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(370, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        info = Ui.Column();
        info.AddThemeConstantOverride("separation", 4);
        panel.AddChild(info);
        middle.AddChild(panel);

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 18);
        page.AddChild(bottom);
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            slots[i] = Ui.Quick(Ui.Button("", () => { slot = k; Show(Save.Data.Team[k]); Refresh(); }, 208, 88));
            bottom.AddChild(slots[i]);
        }
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        var back = Ui.Quick(Ui.Button("BACK", () => Back(), 160, 70));
        var next = Ui.Quick(Ui.Button("NEXT  >>", () => Next(), 240, 70));
        back.SizeFlagsVertical = next.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        next.AddThemeFontSizeOverride("font_size", 30);
        bottom.AddChild(back);
        bottom.AddChild(next);

        Show(Save.Data.Team[0]);
        Refresh();
    }

    SubViewportContainer Preview()
    {
        var holder = new SubViewportContainer { Stretch = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        var view = new SubViewport { TransparentBg = true, OwnWorld3D = true, Msaa3D = Save.Data.Quality > 1 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled };
        holder.AddChild(view);
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, -40, 0), LightEnergy = 1.2f });
        stage = new Node3D();
        view.AddChild(stage);
        // Summoning circle under the fighter's feet.
        foreach (var (radius, thick) in new[] { (1.0f, .035f), (.72f, .015f) })
            stage.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = radius - thick, OuterRadius = radius, Rings = 48, RingSegments = 4 }, MaterialOverride = Vfx.Glow(new Color(Ui.Orange, .8f)) });
        camera = new Camera3D { Position = new Vector3(0, 1.55f, 4.7f), Fov = 34, Current = true };
        camera.RotationDegrees = new Vector3(-6, 0, 0);
        view.AddChild(camera);
        // Drag across the fighter to turn them.
        holder.GuiInput += e => { if (e is InputEventScreenDrag d) yaw += d.Relative.X * .6f; };
        return holder;
    }

    void Pick(int fighter)
    {
        var team = Save.Data.Team;
        int already = Array.IndexOf(team, fighter);
        if (already >= 0) (team[slot], team[already]) = (team[already], team[slot]);
        else team[slot] = fighter;
        Save.Write();
        slot = (slot + 1) % 3;
        Show(fighter);
        Refresh();
    }

    void Show(int fighter)
    {
        shown = fighter;
        var f = Fighters.All[fighter];
        rig?.QueueFree();
        rig = Rig.Build(Model(fighter), f.Color);
        stage.AddChild(rig);
        rig.Perform("skill", .45f, 1.1f);
        rig.Posing = true;
        yaw = 20;
        // Broad fighters need the camera a step further back.
        camera.Position = new Vector3(0, 1.55f, 4.4f + (f.Bulk - 1) * 1.6f);

        foreach (var child in info.GetChildren()) child.QueueFree();
        Label Left(string text, int size, Color color, bool wrap = false)
        {
            var l = Ui.Label(text, size, color, wrap);
            l.HorizontalAlignment = HorizontalAlignment.Left;
            info.AddChild(l);
            return l;
        }
        Left(f.Name.ToUpperInvariant(), 46, f.Color.Lightened(.25f));
        Left($"{f.Element}  /  {f.Title}  /  Lv {Save.Level(fighter)}", 19, Ui.Paper);
        float damage = 0, reach = 0;
        foreach (var h in f.Combo) { damage += h.Damage / (h.Startup + h.Recover); reach += h.Reach; }
        Stat("Health", (f.Hp - 70) / 70, f.Color);
        Stat("Speed", (f.Speed - 4.5f) / 4.5f, f.Color);
        Stat("Power", damage / f.Combo.Length / 85, f.Color);
        Stat("Reach", (reach / f.Combo.Length - 1.6f) / 1.8f, f.Color);
        void Move(string kind, string name)
        {
            var row = new HBoxContainer();
            var k = Ui.Label(kind, 16, Ui.Orange);
            k.CustomMinimumSize = new Vector2(100, 0);
            k.HorizontalAlignment = HorizontalAlignment.Left;
            row.AddChild(k);
            row.AddChild(Ui.Label(name, 20, Colors.White));
            info.AddChild(row);
        }
        Move("SKILL", f.Skill);
        Move("ULTIMATE", f.Burst);
        Move("ASSIST", f.Assist);
        Move("AWAKENING", f.Awaken);
    }

    void Stat(string name, float value, Color color)
    {
        var row = new HBoxContainer();
        var label = Ui.Label(name, 17, Colors.LightGray);
        label.CustomMinimumSize = new Vector2(100, 0);
        label.HorizontalAlignment = HorizontalAlignment.Left;
        row.AddChild(label);
        for (int i = 0; i < 10; i++)
            row.AddChild(new ColorRect { CustomMinimumSize = new Vector2(18, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter,
                Color = i < Mathf.Clamp(Mathf.RoundToInt(value * 10), 1, 10) ? color.Lightened(.1f) : new Color(1, 1, 1, .12f) });
        info.AddChild(row);
    }

    void Refresh()
    {
        var team = Save.Data.Team;
        for (int i = 0; i < tiles.Length; i++)
        {
            var f = Fighters.All[i];
            int at = Array.IndexOf(team, i);
            Style(tiles[i], f.Color.Darkened(i == shown ? .45f : .78f), i == shown ? Colors.White : at >= 0 ? Ui.Orange : f.Color.Darkened(.3f), i == shown || at >= 0 ? 4 : 2);
            badges[i].Text = at >= 0 ? (at + 1).ToString() : "";
        }
        for (int i = 0; i < 3; i++)
        {
            var f = Fighters.All[team[i]];
            var b = slots[i];
            Style(b, f.Color.Darkened(.7f), i == slot ? Colors.White : f.Color.Darkened(.2f), i == slot ? 5 : 2);
            foreach (var child in b.GetChildren()) child.QueueFree();
            var face = Picture(Portrait(team[i]));
            face.AnchorRight = .42f;
            b.AddChild(face);
            var text = Ui.Label($"{(i == 0 ? "LEADER" : i == 1 ? "SECOND" : "THIRD")}\n{f.Name}", 18, Colors.White);
            text.SetAnchorsPreset(LayoutPreset.FullRect);
            text.AnchorLeft = .42f;
            text.VerticalAlignment = VerticalAlignment.Center;
            b.AddChild(text);
        }
    }

    public override void _Process(double delta)
    {
        if (rig == null) return;
        rig.RotationDegrees = new Vector3(0, 180 + yaw, 0);
        rig.Animate((float)delta, 0, false, false, false);
    }
}

/// Stage picker: a wall of arena pictures with a large view of the chosen one.
public partial class StageSelect : Control
{
    public Action Go, Back;
    public string GoText = "FIGHT!";
    readonly Panel[] marks = new Panel[Arenas.All.Length];
    TextureRect large;
    Label caption;

    static Texture2D Shot(int i) => GD.Load<Texture2D>($"res://art/stages/{i:00}.jpg");

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var page = Ui.Column();
        page.SetAnchorsPreset(LayoutPreset.FullRect);
        page.Alignment = BoxContainer.AlignmentMode.Center;
        AddChild(page);
        page.AddChild(Ui.Label("CHOOSE THE BATTLEFIELD", 40, Ui.Orange));
        var row = Ui.Row();
        row.AddThemeConstantOverride("separation", 28);
        page.AddChild(row);

        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        row.AddChild(grid);
        for (int i = 0; i < Arenas.All.Length; i++)
        {
            int k = i;
            var b = Ui.Quick(Ui.Button("", () => Pick(k), 184, 104));
            var pic = new TextureRect { Texture = Shot(i), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore };
            pic.SetAnchorsPreset(LayoutPreset.FullRect);
            b.AddChild(pic);
            foreach (var state in new[] { "normal", "hover", "pressed" }) b.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            marks[i] = new Panel { MouseFilter = MouseFilterEnum.Ignore };
            marks[i].SetAnchorsPreset(LayoutPreset.FullRect);
            b.AddChild(marks[i]);
            grid.AddChild(b);
        }

        var side = Ui.Column();
        side.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(side);
        large = new TextureRect { CustomMinimumSize = new Vector2(400, 225), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered };
        side.AddChild(large);
        caption = Ui.Label("", 30, Ui.Paper, true);
        caption.CustomMinimumSize = new Vector2(400, 80);
        side.AddChild(caption);
        var fight = Ui.Button(GoText, () => Go(), 400, 84);
        fight.AddThemeFontSizeOverride("font_size", 40);
        side.AddChild(fight);
        side.AddChild(Ui.Button("BACK", () => Back(), 400, 60));
        Pick(Save.Data.Arena);
    }

    void Pick(int arena)
    {
        Save.Data.Arena = arena;
        Save.Write();
        large.Texture = Shot(arena);
        caption.Text = Arenas.All[arena].Name;
        for (int i = 0; i < marks.Length; i++)
        {
            var frame = new StyleBoxFlat { DrawCenter = false, BorderColor = i == arena ? Ui.Orange : new Color(0, 0, 0, .7f) };
            frame.SetBorderWidthAll(i == arena ? 6 : 2);
            marks[i].AddThemeStyleboxOverride("panel", frame);
        }
    }
}

/// Free battle: tap up to three rivals in the order you want to face them.
public partial class RivalSelect : Control
{
    public Action<int[]> Go;
    public Action Back;
    readonly List<int> picked = new();
    readonly Button[] tiles = new Button[Fighters.All.Length];
    readonly Label[] badges = new Label[Fighters.All.Length];
    Button next, difficulty;
    static readonly string[] Levels = { "EASY", "NORMAL", "HARD" };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var page = Ui.Column();
        page.SetAnchorsPreset(LayoutPreset.FullRect);
        page.Alignment = BoxContainer.AlignmentMode.Center;
        AddChild(page);
        page.AddChild(Ui.Label("CHOOSE YOUR RIVALS", 40, Ui.Orange));
        page.AddChild(Ui.Label("Up to three, fought one after another", 20, Ui.Paper));
        var grid = new GridContainer { Columns = 6, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        page.AddChild(grid);
        for (int i = 0; i < Fighters.All.Length; i++)
        {
            int k = i;
            var b = Ui.Quick(Ui.Button("", () => Toggle(k), 160, 160));
            var face = new TextureRect { Texture = FighterSelect.Portrait(i), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore };
            face.SetAnchorsPreset(LayoutPreset.FullRect);
            b.AddChild(face);
            var name = Ui.Label(Fighters.All[i].Name, 20, Colors.White);
            name.SetAnchorsPreset(LayoutPreset.BottomWide);
            name.OffsetTop = -30;
            b.AddChild(name);
            badges[i] = Ui.Label("", 34, Ui.Orange);
            badges[i].Position = new Vector2(10, 2);
            b.AddChild(badges[i]);
            tiles[i] = b;
            grid.AddChild(b);
        }
        difficulty = Ui.Quick(Ui.Button("", () => { Save.Data.Difficulty = (Save.Data.Difficulty + 1) % 3; Save.Write(); Refresh(); }, 240, 72));
        next = Ui.Quick(Ui.Button("NEXT  >>", () => Go(picked.ToArray()), 260, 72));
        page.AddChild(Ui.Row(Ui.Quick(Ui.Button("BACK", () => Back(), 180, 72)), difficulty,
            Ui.Quick(Ui.Button("RANDOM", () => { picked.Clear(); for (int i = 0; i < 3; i++) picked.Add(GD.RandRange(0, Fighters.All.Length - 1)); Refresh(); }, 220, 72)), next));
        Refresh();
    }

    void Toggle(int fighter)
    {
        if (!picked.Remove(fighter) && picked.Count < 3) picked.Add(fighter);
        Refresh();
    }

    void Refresh()
    {
        for (int i = 0; i < tiles.Length; i++)
        {
            var f = Fighters.All[i];
            int at = picked.IndexOf(i);
            var frame = new StyleBoxFlat { BgColor = f.Color.Darkened(at >= 0 ? .45f : .78f), BorderColor = at >= 0 ? Colors.White : f.Color.Darkened(.3f), CornerRadiusTopLeft = 18, CornerRadiusBottomRight = 18 };
            frame.SetBorderWidthAll(at >= 0 ? 5 : 2);
            foreach (var state in new[] { "normal", "hover", "pressed" }) tiles[i].AddThemeStyleboxOverride(state, frame);
            badges[i].Text = at >= 0 ? (at + 1).ToString() : "";
        }
        difficulty.Text = Levels[Save.Data.Difficulty];
        next.Disabled = picked.Count == 0;
    }
}
