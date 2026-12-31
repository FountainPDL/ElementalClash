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
            var bg = new TextureRect { Texture = art, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, Modulate = new Color(.3f, .28f, .38f) };
            bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            screen.AddChild(bg);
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
        var v = Ui.Column(Ui.Label(title, 38, Colors.Gold));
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
        var bg = new TextureRect { Texture = art, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, Modulate = new Color(.22f, .2f, .3f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        s.AddChild(bg);
        // Full artwork, uncropped, on the left; menu on the right.
        var logo = new TextureRect { Texture = art, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        logo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        logo.AnchorRight = .62f;
        s.AddChild(logo);
        var menu = Ui.Column(
            Ui.Button("ARCADE", () => Arcade(), 340),
            Ui.Button("SURVIVAL", () => Start(Mode.Survival, null, Save.Data.Arena), 340),
            Ui.Button("BOSS RUSH", () => BossRush(), 340),
            Ui.Button("TRAINING", () => Guide(), 340),
            Ui.Button("TEAM & ARENA", () => Team(), 340),
            Ui.Button("SETTINGS", () => Settings(false), 340));
        menu.SetAnchorsPreset(Control.LayoutPreset.CenterRight);
        menu.GrowHorizontal = Control.GrowDirection.Begin;
        menu.GrowVertical = Control.GrowDirection.Both;
        menu.OffsetRight = -70;
        s.AddChild(menu);
    }

    void Team()
    {
        var v = Body("CHOOSE YOUR THREE", true, 16);
        var d = Save.Data;
        var info = Ui.Label("Tap a fighter to add it to the team. The oldest pick drops out.", 20, Colors.LightGray, true);
        var grid = new GridContainer { Columns = 6, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        var order = Ui.Label("", 24);
        void Refresh()
        {
            order.Text = $"Team: {Fighters.All[d.Team[0]].Name} (lead), {Fighters.All[d.Team[1]].Name}, {Fighters.All[d.Team[2]].Name}";
            for (int i = 0; i < Fighters.All.Length; i++)
            {
                var b = grid.GetChild<Button>(i);
                int slot = System.Array.IndexOf(d.Team, i);
                var f = Fighters.All[i];
                b.Text = $"{(slot >= 0 ? $"[{slot + 1}] " : "")}{f.Name}  Lv{Save.Level(i)}\n{f.Element} - {f.Title}";
                b.Modulate = slot >= 0 ? Colors.White : new Color(.75f, .75f, .8f);
            }
        }
        for (int i = 0; i < Fighters.All.Length; i++)
        {
            int k = i;
            var f = Fighters.All[i];
            var b = Ui.Button("", () =>
            {
                if (System.Array.IndexOf(d.Team, k) >= 0) { int at = System.Array.IndexOf(d.Team, k); (d.Team[0], d.Team[at]) = (d.Team[at], d.Team[0]); }
                else d.Team = new[] { d.Team[1], d.Team[2], k };
                info.Text = $"{f.Name}: skill {f.Skill}, burst {f.Burst}, assist {f.Assist}, awakening {f.Awaken}";
                info.AddThemeColorOverride("font_color", f.Color.Lightened(.3f));
                Save.Write();
                Refresh();
            }, 204, 76);
            b.AddThemeFontSizeOverride("font_size", 15);
            b.AddThemeColorOverride("font_color", f.Color.Lightened(.35f));
            grid.AddChild(b);
        }
        v.AddChild(grid);
        v.AddChild(order);
        v.AddChild(info);
        var arena = Ui.Button("", () => { }, 520);
        void Name() => arena.Text = $"Arena {d.Arena + 1}/16: {Arenas.All[d.Arena].Name}";
        void Step(int by) { d.Arena = (d.Arena + by + Arenas.All.Length) % Arenas.All.Length; Name(); Save.Write(); }
        Name();
        v.AddChild(Ui.Row(Ui.Button("<", () => Step(-1), 90), arena, Ui.Button(">", () => Step(1), 90), Ui.Button("BACK", Title, 180)));
        Refresh();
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
        list.AddChild(Ui.Row(Ui.Button("BACK", Title, 200)));
    }

    void BossRush()
    {
        var v = Body("BOSS RUSH");
        foreach (var e in Encounters.BossRush)
            v.AddChild(Ui.Row(Ui.Button($"{e.Title}  -  {Arenas.All[e.Arena].Name}", () => Start(Mode.BossRush, e, e.Arena), 620)));
        v.AddChild(Ui.Row(Ui.Button("BACK", Title, 200)));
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
        v.AddChild(Ui.Row(Ui.Button("ENTER TRAINING", () => Start(Mode.Training, null, Save.Data.Arena), 340), Ui.Button("BACK", Title, 200)));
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

    void ApplyQuality() => GetViewport().Scaling3DScale = new[] { .65f, .85f, 1f }[Save.Data.Quality];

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
