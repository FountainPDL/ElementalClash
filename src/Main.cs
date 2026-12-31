using System;
using Godot;

/// Screen router: title, team select, encounter select, settings, training guide, battle, pause and results.
public partial class Main : Node
{
    public Hud Hud;
    Battle battle;
    CanvasLayer layer, hudLayer;
    Control screen;
    Texture2D art;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        // A steady 60 beats an uneven 90-120 and keeps the phone cooler.
        Engine.MaxFps = 60;
        Save.Load();
        AddChild(new Audio());
        art = GD.Load<Texture2D>("res://art/title.jpg");
        hudLayer = new CanvasLayer { Layer = 1 };
        AddChild(hudLayer);
        Hud = new Hud { ProcessMode = ProcessModeEnum.Pausable, Visible = false, OnPause = Pause };
        hudLayer.AddChild(Hud);
        layer = new CanvasLayer { Layer = 2 };
        AddChild(layer);
        Title();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest)
        {
            if (battle != null && screen == null) Pause();
            else if (battle != null) Resume();
            else Title();
        }
        else if (what == NotificationApplicationPaused && battle != null && screen == null && !battle.Over) Pause();
    }

    // ---------- screen helpers ----------
    Control Screen(bool backdrop = true)
    {
        screen?.QueueFree();
        screen = new Control { Theme = Ui.Theme };
        screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(screen);
        if (backdrop)
        {
            screen.AddChild(new InkBackdrop());
        }
        else
        {
            var shade = new ColorRect { Color = new Color(0, 0, 0, .55f) };
            shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            screen.AddChild(shade);
        }
        return screen;
    }

    VBoxContainer Body(string title, bool backdrop = true, int side_ = 60)
    {
        var s = Screen(backdrop);
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right" }) margin.AddThemeConstantOverride("margin_" + side, side_);
        foreach (var side in new[] { "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 22);
        s.AddChild(margin);
        var v = Ui.Column(Ui.Label(title, 44, Ui.Orange));
        margin.AddChild(v);
        return v;
    }

    static VBoxContainer Scroll(VBoxContainer parent)
    {
        var sc = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        parent.AddChild(sc);
        var v = Ui.Column();
        v.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        sc.AddChild(v);
        return v;
    }

    public void Title()
    {
        EndBattle();
        Audio.Music("menu");
        var s = Screen(false);
        s.AddChild(new InkBackdrop());
        // Full artwork, uncropped, on the left; menu banners on the right.
        var logo = new TextureRect { Texture = art, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        logo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        logo.AnchorRight = .6f;
        logo.OffsetLeft = logo.OffsetTop = 24;
        logo.OffsetBottom = -24;
        s.AddChild(logo);
        var menu = Ui.Column(
            Banner("ARCADE", "Fight your way through the realms", Arcade),
            Banner("SURVIVAL", "Endless waves", () => FighterSelect(() => StageSelect(() => Start(Mode.Survival, null, Save.Data.Arena)), Title)),
            Banner("BOSS RUSH", "Only the strongest", BossRush),
            Banner("TRAINING", "Learn every move", Guide),
            Banner("FIGHTERS", "Build your team of three", () => FighterSelect(() => StageSelect(Title, "DONE"), Title)),
            Banner("SETTINGS", "Quality, sound, controls", () => Settings(false)));
        menu.SetAnchorsPreset(Control.LayoutPreset.CenterRight);
        menu.GrowHorizontal = Control.GrowDirection.Begin;
        menu.GrowVertical = Control.GrowDirection.Both;
        menu.OffsetRight = -64;
        s.AddChild(menu);
        for (int i = 0; i < menu.GetChildCount(); i++)
        {
            // Banners snap in one after another.
            var item = menu.GetChild<Control>(i);
            item.Modulate = new Color(1, 1, 1, 0);
            var tween = item.CreateTween();
            tween.TweenInterval(.05 + i * .05);
            tween.TweenProperty(item, "modulate:a", 1f, .18);
        }
    }

    static Button Banner(string title, string note, Action run)
    {
        var b = Ui.Button("", run, 420, 78);
        var name = Ui.Label(title, 32, Ui.Paper);
        name.HorizontalAlignment = HorizontalAlignment.Left;
        var small = Ui.Label(note, 17, new Color("ffc27a"));
        small.HorizontalAlignment = HorizontalAlignment.Left;
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", -4);
        box.AddChild(name);
        box.AddChild(small);
        box.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        box.OffsetLeft = 34;
        b.AddChild(box);
        return b;
    }

    void FighterSelect(Action next, Action back)
    {
        var s = Screen();
        s.AddChild(new FighterSelect { Next = next, Back = back });
    }

    void StageSelect(Action go, string goText = "FIGHT!")
    {
        var s = Screen();
        s.AddChild(new StageSelect { Go = go, GoText = goText, Back = () => FighterSelect(() => StageSelect(go, goText), Title) });
    }

    void Arcade()
    {
        var list = Scroll(Body("ARCADE"));
        for (int i = 0; i < Encounters.Arcade.Length; i++)
        {
            var e = Encounters.Arcade[i];
            var b = Ui.Button($"{i + 1}. {e.Title}  -  {Arenas.All[e.Arena].Name}{(i < Save.Data.ArcadeCleared ? "   [CLEARED]" : "")}", () => Start(Mode.Arcade, e, e.Arena), 720);
            b.Disabled = i > Save.Data.ArcadeCleared;
            b.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            list.AddChild(b);
        }
        list.AddChild(Ui.Row(Ui.Button("CHANGE TEAM", () => FighterSelect(Arcade, Arcade), 280), Ui.Button("BACK", Title, 200)));
    }

    void BossRush()
    {
        var v = Body("BOSS RUSH");
        foreach (var e in Encounters.BossRush)
            v.AddChild(Ui.Row(Ui.Button($"{e.Title}  -  {Arenas.All[e.Arena].Name}", () => Start(Mode.BossRush, e, e.Arena), 620)));
        v.AddChild(Ui.Row(Ui.Button("CHANGE TEAM", () => FighterSelect(BossRush, BossRush), 280), Ui.Button("BACK", Title, 200)));
    }

    public const string Manual =
        "Move: drag the left side.  Camera: drag the right side.\n" +
        "ATTACK: combo (tap again during a hit to chain). In the air it slams down.\n" +
        "HEAVY: hold to charge, release to strike. Breaks shields and shatters frozen foes.\n" +
        "BLOCK: hold to guard. It drains stamina; raise it just before a hit to PARRY.\n" +
        "DASH: just before a hit gives a PERFECT DODGE. When held or rooted it escapes for 25 energy.\n" +
        "SKILL: your element's technique.  BURST: ultimate when the ring is full.\n" +
        "Tap a portrait to switch.  AID calls that reserve for a support move.\n" +
        "AWAKEN: gold gauge, 14 seconds of power.  TEAM TECH: all three strike together.\n" +
        "Reactions: hit a marked foe with a second element (Fire+Nature, Water+Lightning, Light+Darkness...).\n" +
        "Red/orange ground shows where an attack lands. Green means safe.\n" +
        "When a boss charges its ultimate, BURST to start a clash, then tap ATTACK.";

    void Guide()
    {
        var v = Body("TRAINING");
        v.AddChild(Ui.Label(Manual, 21, Colors.White, true));
        v.AddChild(Ui.Row(Ui.Button("ENTER TRAINING", () => FighterSelect(() => StageSelect(() => Start(Mode.Training, null, Save.Data.Arena)), Title), 340), Ui.Button("BACK", Title, 200)));
    }

    void Settings(bool inBattle)
    {
        var root = Body("SETTINGS", !inBattle);
        var v = Scroll(root);
        var d = Save.Data;
        Control Line(string name, Button button) => Ui.Row(Fixed(name), button);
        static Label Fixed(string s) { var l = Ui.Label(s, 24); l.CustomMinimumSize = new Vector2(330, 0); return l; }
        Button Cycle(Func<string> show, Action step)
        {
            Button b = null;
            b = Ui.Button(show(), () => { step(); b.Text = show(); Save.Write(); }, 300, 54);
            return b;
        }
        static float Next(float now, float[] values) { foreach (var x in values) if (x > now + .01f) return x; return values[0]; }
        string OnOff(bool b) => b ? "On" : "Off";
        v.AddChild(Line("Quality", Cycle(() => new[] { "Low", "Medium", "High" }[d.Quality], () => { d.Quality = (d.Quality + 1) % 3; ApplyQuality(); })));
        v.AddChild(Line("Sound effects", Cycle(() => $"{d.Sfx * 100:0}%", () => d.Sfx = Next(d.Sfx, new[] { 0f, .25f, .5f, .8f, 1f }))));
        v.AddChild(Line("Music", Cycle(() => $"{d.Music * 100:0}%", () => { d.Music = Next(d.Music, new[] { 0f, .25f, .5f, .8f, 1f }); Audio.Music(battle == null ? "menu" : "battle"); })));
        v.AddChild(Line("Screen shake", Cycle(() => OnOff(d.Shake), () => d.Shake = !d.Shake)));
        v.AddChild(Line("Hit flashes", Cycle(() => OnOff(d.Flash), () => d.Flash = !d.Flash)));
        v.AddChild(Line("Cinematic camera", Cycle(() => OnOff(d.Cinematics), () => d.Cinematics = !d.Cinematics)));
        v.AddChild(Line("Auto recenter camera", Cycle(() => OnOff(d.AutoCamera), () => d.AutoCamera = !d.AutoCamera)));
        v.AddChild(Line("Camera distance", Cycle(() => $"{d.CamDistance:0.0}", () => d.CamDistance = Next(d.CamDistance, new[] { 7f, 8f, 9.5f, 11f, 13f }))));
        v.AddChild(Line("Camera height", Cycle(() => $"{d.CamHeight:0.0}", () => d.CamHeight = Next(d.CamHeight, new[] { 3.5f, 4.5f, 5.5f, 7f, 9f }))));
        v.AddChild(Line("Camera sensitivity", Cycle(() => $"{d.Sensitivity:0.00}", () => d.Sensitivity = Next(d.Sensitivity, new[] { .5f, .75f, 1f, 1.5f, 2f }))));
        v.AddChild(Line("Button size", Cycle(() => $"{d.ButtonScale * 100:0}%", () => d.ButtonScale = Next(d.ButtonScale, new[] { .8f, .9f, 1f, 1.15f }))));
        v.AddChild(Line("Button opacity", Cycle(() => $"{d.ButtonOpacity * 100:0}%", () => d.ButtonOpacity = Next(d.ButtonOpacity, new[] { .3f, .5f, .7f, .9f }))));
        v.AddChild(Line("Left-handed", Cycle(() => OnOff(d.LeftHanded), () => { d.LeftHanded = !d.LeftHanded; d.Layout.Clear(); })));
        v.AddChild(Ui.Row(
            Ui.Button("MOVE BUTTONS", () => EditLayout(inBattle), 260),
            Ui.Button("RESET BUTTONS", () => { d.Layout.Clear(); Save.Write(); }, 260),
            Ui.Button("BACK", () => { if (inBattle) Pause(); else Title(); }, 200)));
    }

    void EditLayout(bool inBattle)
    {
        screen.QueueFree();
        screen = new Control { Theme = Ui.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(screen);
        Hud.Editing = true;
        Hud.Visible = true;
        Hud.ProcessMode = ProcessModeEnum.Always;
        var done = Ui.Button("DONE", () => { Hud.Editing = false; Hud.ProcessMode = ProcessModeEnum.Pausable; Hud.Visible = inBattle; Save.Write(); Settings(inBattle); }, 240);
        var box = Ui.Column(Ui.Label("Drag any button, then press DONE", 24), done);
        box.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        box.GrowHorizontal = Control.GrowDirection.Both;
        box.OffsetTop = 30;
        screen.AddChild(box);
    }

    static float TopScale => new[] { .6f, .75f, .9f }[Save.Data.Quality];
    void ApplyQuality() => GetViewport().Scaling3DScale = scale = TopScale;

    float scale = .75f, sampleTime;
    int sampleFrames;
    ulong sampleStart;

    /// Dynamic resolution: gives up sharpness before it gives up frame rate.
    public override void _Process(double delta)
    {
        if (battle == null || screen != null) { sampleFrames = 0; return; }
        ulong now = Time.GetTicksMsec();
        if (sampleFrames++ == 0) { sampleStart = now; return; }
        if (now - sampleStart < 1500) return;
        float fps = (sampleFrames - 1) * 1000f / (now - sampleStart);
        sampleFrames = 0;
        float next = fps < 48 ? scale - .1f : fps > 57 ? scale + .05f : scale;
        next = Mathf.Clamp(next, .45f, TopScale);
        if (!Mathf.IsEqualApprox(next, scale)) GetViewport().Scaling3DScale = scale = next;
    }

    public void Start(Mode mode, Encounter encounter, int arena)
    {
        EndBattle();
        screen?.QueueFree();
        screen = null;
        ApplyQuality();
        battle = new Battle { Game = this, Mode = mode, Encounter = encounter, ArenaIndex = arena, ProcessMode = ProcessModeEnum.Pausable };
        AddChild(battle);
        Hud.B = battle;
        Hud.Release();
        Hud.Visible = true;
        battle.Intro();
    }

    void EndBattle()
    {
        GetTree().Paused = false;
        Engine.TimeScale = 1;
        Hud.B = null;
        Hud.Visible = false;
        battle?.QueueFree();
        battle = null;
    }

    void Pause()
    {
        if (battle == null || battle.Over) return;
        GetTree().Paused = true;
        Hud.Release();
        var v = Body("PAUSED", false);
        v.Alignment = BoxContainer.AlignmentMode.Center;
        v.AddChild(Ui.Row(Ui.Button("RESUME", Resume)));
        v.AddChild(Ui.Row(Ui.Button("SETTINGS", () => Settings(true))));
        v.AddChild(Ui.Row(Ui.Button("QUIT TO MENU", () => { Save.Write(); Title(); })));
        v.AddChild(Ui.Label(Manual, 18, Colors.LightGray, true));
    }

    void Resume()
    {
        Hud.Editing = false;
        screen?.QueueFree();
        screen = null;
        GetTree().Paused = false;
    }

    public void Results(bool won, Battle from)
    {
        if (from != battle) return;
        var mode = from.Mode;
        var encounter = from.Encounter;
        int arena = from.ArenaIndex;
        var d = Save.Data;
        int index = -1;
        if (mode == Mode.Arcade)
        {
            index = System.Array.IndexOf(Encounters.Arcade, encounter);
            if (won) d.ArcadeCleared = Mathf.Max(d.ArcadeCleared, index + 1);
        }
        if (mode == Mode.BossRush && won) d.BossRushCleared++;
        Save.Write();
        GetTree().Paused = true;
        Hud.Visible = false;
        var v = Body(won ? "VICTORY" : mode == Mode.Survival ? "SURVIVAL OVER" : "DEFEATED", false);
        v.Alignment = BoxContainer.AlignmentMode.Center;
        v.AddChild(Ui.Label($"Time {from.Elapsed:0}s    Best combo {from.BestCombo}" + (mode == Mode.Survival ? $"    Waves cleared {from.Wave - 1} (best {d.BestWave})" : ""), 26));
        if (won && index >= 0 && index + 1 < Encounters.Arcade.Length)
        {
            var next = Encounters.Arcade[index + 1];
            v.AddChild(Ui.Row(Ui.Button("NEXT: " + next.Title, () => Start(Mode.Arcade, next, next.Arena), 420)));
        }
        v.AddChild(Ui.Row(Ui.Button("RETRY", () => Start(mode, encounter, arena)), Ui.Button("MAIN MENU", Title)));
    }
}
