using System;
using System.Collections.Generic;
using Godot;

static class Tips
{
    static readonly string[] All =
    {
        "Raise BLOCK just before a hit to parry it.",
        "DASH at the last moment for a perfect dodge.",
        "Marking a foe with one element, then hitting with another, causes a reaction.",
        "Charged HEAVY attacks break shields.",
        "Switching fighters strikes as you arrive.",
        "When a boss charges its ultimate, answer with BURST to clash.",
        "Green ground is safe. Red ground is not.",
    };
    public static string Any() => All[GD.RandRange(0, All.Length - 1)];
}

/// Shared parts of the loading screens: a progress bar and a fade-out.
public abstract partial class LoadingBase : Control
{
    protected float progress;
    bool leaving;

    protected TextureRect Picture(Texture2D tex, TextureRect.StretchModeEnum mode)
    {
        var r = new TextureRect { Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = mode, MouseFilter = MouseFilterEnum.Ignore };
        r.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(r);
        return r;
    }

    protected void Frame()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // Swallows taps so nothing underneath reacts while loading.
        MouseFilter = MouseFilterEnum.Stop;
        ProcessMode = ProcessModeEnum.Always;
    }

    protected void Caption(string title, string tip)
    {
        var bar = new Bar { Owner_ = this };
        bar.SetAnchorsPreset(LayoutPreset.BottomWide);
        bar.OffsetTop = -120;
        AddChild(bar);
        var text = Ui.Label(title, 34, Ui.Orange);
        text.SetAnchorsPreset(LayoutPreset.BottomWide);
        text.OffsetTop = -112;
        text.OffsetBottom = -66;
        AddChild(text);
        var hint = Ui.Label(tip, 20, Ui.Paper);
        hint.SetAnchorsPreset(LayoutPreset.BottomWide);
        hint.OffsetTop = -36;
        AddChild(hint);
    }

    public void FadeAway()
    {
        if (leaving) return;
        leaving = true;
        MouseFilter = MouseFilterEnum.Ignore;
        var t = CreateTween().SetIgnoreTimeScale();
        t.TweenInterval(.2);
        t.TweenProperty(this, "modulate:a", 0f, .35);
        t.TweenCallback(Callable.From(QueueFree));
    }

    partial class Bar : Control
    {
        public LoadingBase Owner_;
        public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;
        public override void _Process(double delta) => QueueRedraw();
        public override void _Draw()
        {
            DrawPolygon(new[] { new Vector2(0, 0), new Vector2(Size.X, 0), Size, new Vector2(0, Size.Y) },
                new[] { new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), new Color(0, 0, 0, .92f), new Color(0, 0, 0, .92f) });
            float w = Size.X * .6f, x = (Size.X - w) / 2, y = 62;
            DrawColoredPolygon(Slant(x, y, w, 14), new Color(1, 1, 1, .16f));
            if (Owner_.progress > .01f) DrawColoredPolygon(Slant(x, y, w * Owner_.progress, 14), Ui.Orange);
        }
        static Vector2[] Slant(float x, float y, float w, float h) =>
            new[] { new Vector2(x + 8, y), new Vector2(x + w + 8, y), new Vector2(x + w, y + h), new Vector2(x, y + h) };
    }
}

/// First screen: the title art while every model and picture is loaded in the background.
public partial class BootScreen : LoadingBase
{
    public Action Done;
    // Holding the references keeps them cached for the whole run.
    static readonly List<Resource> kept = new();
    readonly List<string> wanted = new();
    int finished, warm;
    bool called;

    public override void _Ready()
    {
        Frame();
        AddChild(new ColorRect { Color = new Color("0a0519"), MouseFilter = MouseFilterEnum.Ignore });
        GetChild<ColorRect>(0).SetAnchorsPreset(LayoutPreset.FullRect);
        var art = GD.Load<Texture2D>("res://art/title_story.jpg");
        var wide = Picture(art, TextureRect.StretchModeEnum.KeepAspectCovered);
        wide.Modulate = new Color(.22f, .18f, .35f);
        var main = Picture(art, TextureRect.StretchModeEnum.KeepAspectCentered);
        main.PivotOffset = GetViewportRect().Size / 2;
        // A slow push in keeps the wait alive.
        CreateTween().TweenProperty(main, "scale", Vector2.One * 1.06f, 6);
        Caption("LOADING", Tips.Any());

        foreach (var f in Fighters.All)
        {
            var model = f.Element.ToString().ToLowerInvariant();
            wanted.Add($"res://art/characters/{model}.glb");
            wanted.Add($"res://art/portraits/{model}.png");
        }
        foreach (var foe in new[] { "elementless", "caster", "bulwark", "flanker", "warden", "wisp", "elite", "titan", "catalyst", "dummy" })
            wanted.Add($"res://art/characters/{foe}.glb");
        for (int i = 0; i < Arenas.All.Length; i++) wanted.Add($"res://art/stages/{i:00}.jpg");
        wanted.Add("res://art/backdrop.jpg");
        wanted.Add("res://art/logo.png");
        foreach (var path in wanted) ResourceLoader.LoadThreadedRequest(path);
    }

    public override void _Process(double delta)
    {
        if (called) return;
        while (finished < wanted.Count && ResourceLoader.LoadThreadedGetStatus(wanted[finished]) != ResourceLoader.ThreadLoadStatus.InProgress)
        {
            var res = ResourceLoader.LoadThreadedGet(wanted[finished]);
            if (res != null) kept.Add(res);
            finished++;
        }
        progress = Mathf.MoveToward(progress, (float)finished / wanted.Count, (float)delta * 1.6f);
        if (finished < wanted.Count || progress < .999f || ++warm < 3) return;
        called = true;
        Done();
    }
}

/// Between the menu and a fight: the stage, your team and a tip.
public partial class LoadingCard : LoadingBase
{
    public int Arena;
    public string Title;
    /// Set for versus matches, to show both sides.
    public int[] Own, Rivals;

    public override void _Ready()
    {
        Frame();
        var back = Picture(GD.Load<Texture2D>($"res://art/stages/{Arena:00}.jpg"), TextureRect.StretchModeEnum.KeepAspectCovered);
        back.Modulate = new Color(.6f, .55f, .7f);
        var team = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        team.AddThemeConstantOverride("separation", 10);
        float size = Rivals == null ? 260 : 170;
        void Face(int i) => team.AddChild(new TextureRect { Texture = FighterSelect.Portrait(i), CustomMinimumSize = new Vector2(size, size), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore });
        foreach (var i in Own ?? Save.Data.Team) Face(i);
        if (Rivals != null)
        {
            team.AddChild(Ui.Label("VS", 64, Ui.Orange));
            foreach (var i in Rivals) Face(i);
        }
        team.SetAnchorsPreset(LayoutPreset.Center);
        team.GrowHorizontal = GrowDirection.Both;
        team.GrowVertical = GrowDirection.Both;
        AddChild(team);
        var name = Ui.Label($"{Title}\n{Arenas.All[Arena].Name}", 40, Ui.Paper);
        name.SetAnchorsPreset(LayoutPreset.TopWide);
        name.OffsetTop = 40;
        AddChild(name);
        Caption("LOADING", Tips.Any());
        progress = .35f;
    }

    public override void _Process(double delta) => progress = Mathf.MoveToward(progress, 1, (float)delta * 2);
}
