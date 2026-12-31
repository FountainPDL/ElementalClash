using System;
using System.Collections.Generic;
using Godot;

/// Touch controls and combat HUD, drawn in one Control. Multi-touch is tracked per finger.
public partial class Hud : Control
{
    public Battle B;
    public Vector2 Stick;
    public bool Editing;
    public Action OnPause;
    int stickFinger = -1, lookFinger = -1, chargeFinger = -1, dragFinger = -1;
    Vector2 origin;
    string dragging;
    readonly Dictionary<int, string> pressed = new();

    // Anchor: offset from the bottom-right corner (mirrored for left-handed play).
    static readonly (string id, string label, float x, float y, float r)[] Defaults =
    {
        ("atk", "ATK", -140, -150, 78), ("heavy", "HEAVY", -300, -100, 56), ("dodge", "DODGE", -105, -310, 56),
        ("jump", "JUMP", -440, -80, 46), ("skill", "SKILL", -285, -240, 58), ("burst", "BURST", -200, -425, 56),
        ("awaken", "AWAKEN", -370, -370, 46), ("team", "TEAM\nTECH", -60, -470, 46), ("lock", "LOCK", -440, -210, 40),
    };

    float Scaled => Save.Data.ButtonScale;

    Vector2 At(string id)
    {
        var size = GetViewportRect().Size;
        if (Save.Data.Layout.TryGetValue(id, out var v) && v.Length == 2) return new Vector2(v[0] * size.X, v[1] * size.Y);
        foreach (var b in Defaults)
            if (b.id == id)
            {
                var p = size + new Vector2(b.x, b.y) * Scaled;
                return Save.Data.LeftHanded ? new Vector2(size.X - p.X, p.Y) : p;
            }
        return Vector2.Zero;
    }

    Rect2 Portrait(int i) => new(24, 22 + i * 82, 300, 72);
    Rect2 AssistRect(int i) => new(334, 30 + i * 82, 56, 56);
    Rect2 PauseRect => new(GetViewportRect().Size.X - 84, 18, 62, 62);

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Release()
    {
        Stick = Vector2.Zero;
        stickFinger = lookFinger = chargeFinger = dragFinger = -1;
        pressed.Clear();
    }

    public override void _Input(InputEvent ev)
    {
        if (!IsVisibleInTree()) return;
        if (ev is InputEventScreenTouch t)
        {
            if (t.Pressed) Down(t.Index, t.Position);
            else Up(t.Index);
        }
        else if (ev is InputEventScreenDrag d)
        {
            var size = GetViewportRect().Size;
            if (Editing) { if (d.Index == dragFinger) Save.Data.Layout[dragging] = new[] { d.Position.X / size.X, d.Position.Y / size.Y }; }
            else if (d.Index == stickFinger) Stick = ((d.Position - origin) / 90).LimitLength(1);
            else if (d.Index == lookFinger) B.Camera.Drag(d.Relative);
        }
        else if (ev is InputEventKey k && !k.Echo) Key(k);
    }

    public override void _UnhandledInput(InputEvent ev)
    {
        if (ev is InputEventJoypadButton j && B != null) Pad(j);
    }

    void Down(int finger, Vector2 pos)
    {
        var size = GetViewportRect().Size;
        foreach (var b in Defaults)
            if (pos.DistanceTo(At(b.id)) < b.r * Scaled * 1.08f)
            {
                if (Editing) { dragging = b.id; dragFinger = finger; return; }
                pressed[finger] = b.id;
                Act(b.id, true);
                if (b.id == "heavy") chargeFinger = finger;
                return;
            }
        if (Editing || B == null) return;
        if (PauseRect.HasPoint(pos)) { OnPause?.Invoke(); return; }
        for (int i = 0; i < 3; i++)
        {
            if (Portrait(i).HasPoint(pos)) { B.Switch(i); return; }
            if (i != B.ActiveIndex && AssistRect(i).HasPoint(pos)) { B.Assist(i); return; }
        }
        bool moveSide = Save.Data.LeftHanded ? pos.X > size.X * .6f : pos.X < size.X * .4f;
        if (moveSide && stickFinger < 0) { stickFinger = finger; origin = pos; }
        else if (lookFinger < 0) lookFinger = finger;
    }

    void Up(int finger)
    {
        if (finger == stickFinger) { stickFinger = -1; Stick = Vector2.Zero; }
        if (finger == lookFinger) lookFinger = -1;
        if (finger == dragFinger) dragFinger = -1;
        if (finger == chargeFinger) { chargeFinger = -1; B?.Active.Charge(false); }
        pressed.Remove(finger);
    }

    void Act(string id, bool down)
    {
        if (B == null || B.Over) return;
        var f = B.Active;
        if (B.Clashing) { if (id == "atk") B.ClashTap(); return; }
        switch (id)
        {
            case "atk": f.Press(); break;
            case "heavy": f.Charge(down); break;
            case "dodge": f.Dodge(); break;
            case "jump": f.Hop(); break;
            case "skill": f.Skill(); break;
            case "burst": f.Burst(); break;
            case "awaken": f.Awakening(); break;
            case "team": B.TeamTechnique(); break;
            case "lock": B.CycleTarget(); break;
        }
    }

    // Keyboard and gamepad are optional extras; touch is the primary scheme.
    Vector2 keys;
    void Key(InputEventKey k)
    {
        int axis = k.Keycode switch { Godot.Key.A => 0, Godot.Key.D => 1, Godot.Key.W => 2, Godot.Key.S => 3, _ => -1 };
        if (axis >= 0)
        {
            float v = k.Pressed ? 1 : 0;
            if (axis == 0) keys.X = -v; else if (axis == 1) keys.X = v; else if (axis == 2) keys.Y = -v; else keys.Y = v;
            Stick = keys.LimitLength(1);
            return;
        }
        string id = k.Keycode switch { Godot.Key.J => "atk", Godot.Key.K => "heavy", Godot.Key.Shift => "dodge", Godot.Key.Space => "jump", Godot.Key.E => "skill", Godot.Key.Q => "burst", Godot.Key.R => "awaken", Godot.Key.T => "team", Godot.Key.Tab => "lock", _ => null };
        if (id == "heavy") Act(id, k.Pressed);
        else if (id != null && k.Pressed) Act(id, true);
        if (!k.Pressed || B == null) return;
        if (k.Keycode >= Godot.Key.Key1 && k.Keycode <= Godot.Key.Key3) B.Switch((int)(k.Keycode - Godot.Key.Key1));
    }

    void Pad(InputEventJoypadButton j)
    {
        string id = j.ButtonIndex switch { JoyButton.X => "atk", JoyButton.Y => "heavy", JoyButton.B => "dodge", JoyButton.A => "jump", JoyButton.RightShoulder => "skill", JoyButton.LeftShoulder => "burst", JoyButton.LeftStick => "awaken", JoyButton.Back => "team", JoyButton.RightStick => "lock", _ => null };
        if (id == "heavy") Act(id, j.Pressed);
        else if (id != null && j.Pressed) Act(id, true);
        if (j.Pressed && j.ButtonIndex is JoyButton.DpadLeft or JoyButton.DpadRight) B.Switch((B.ActiveIndex + (j.ButtonIndex == JoyButton.DpadRight ? 1 : 2)) % 3);
    }

    public override void _Process(double delta)
    {
        var pad = new Vector2(Input.GetJoyAxis(0, JoyAxis.LeftX), Input.GetJoyAxis(0, JoyAxis.LeftY));
        if (pad.Length() > .25f) Stick = pad.LimitLength(1);
        float look = Input.GetJoyAxis(0, JoyAxis.RightX);
        if (B != null && Mathf.Abs(look) > .25f) B.Camera.Drag(new Vector2(look * 500 * (float)delta, 0));
        QueueRedraw();
    }

    // ---------- drawing ----------
    void Text(string s, Vector2 center, int size, Color c, float width = 900)
    {
        var font = ThemeDB.FallbackFont;
        var lines = s.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var at = center + new Vector2(-width / 2, size * .35f + (i - (lines.Length - 1) / 2f) * size);
            DrawStringOutline(font, at, lines[i], HorizontalAlignment.Center, width, size, 6, new Color(0, 0, 0, .7f));
            DrawString(font, at, lines[i], HorizontalAlignment.Center, width, size, c);
        }
    }

    void Label(string s, Vector2 at, int size, Color c)
    {
        DrawStringOutline(ThemeDB.FallbackFont, at, s, HorizontalAlignment.Left, -1, size, 5, new Color(0, 0, 0, .7f));
        DrawString(ThemeDB.FallbackFont, at, s, HorizontalAlignment.Left, -1, size, c);
    }

    void Bar(Vector2 at, float w, float h, float k, Color c)
    {
        DrawRect(new Rect2(at, new Vector2(w, h)), new Color(0, 0, 0, .55f));
        DrawRect(new Rect2(at, new Vector2(w * Mathf.Clamp(k, 0, 1), h)), c);
    }

    public override void _Draw()
    {
        var size = GetViewportRect().Size;
        var f = B?.Active;
        DrawButtons(f);
        if (stickFinger >= 0) { DrawCircle(origin, 90, new Color(1, 1, 1, .12f)); DrawArc(origin, 90, 0, Mathf.Tau, 48, new Color(1, 1, 1, .4f), 3); DrawCircle(origin + Stick * 90, 36, new Color(1, 1, 1, .55f)); }
        if (B == null) return;
        DrawTeam();
        DrawEnemies(size);

        var pr = PauseRect;
        DrawCircle(pr.GetCenter(), 31, new Color(0, 0, 0, .45f));
        DrawRect(new Rect2(pr.GetCenter() - new Vector2(11, 13), new Vector2(7, 26)), Colors.White);
        DrawRect(new Rect2(pr.GetCenter() + new Vector2(4, -13), new Vector2(7, 26)), Colors.White);

        if (B.Mode != Mode.Training && B.Wave > 0) Text($"WAVE {B.Wave}", new Vector2(size.X / 2, 26), 24, Colors.White);
        if (B.Combo > 1) Text($"{B.Combo} HITS", new Vector2(size.X - 130, 120), 34, Colors.Gold, 240);
        if (B.BannerTime > 0) Text(B.Banner, new Vector2(size.X / 2, size.Y * .31f), 36, B.BannerColor);
        if (B.CutInTime > 0)
        {
            float slide = Mathf.Clamp((1.3f - B.CutInTime) * 5, 0, 1);
            var y = size.Y * .34f;
            DrawColoredPolygon(new[] { new Vector2(0, y + 20), new Vector2(size.X * slide, y - 20), new Vector2(size.X * slide, y + 80), new Vector2(0, y + 120) }, new Color(B.CutInColor.Darkened(.55f), .8f));
            DrawLine(new Vector2(0, y + 20), new Vector2(size.X * slide, y - 20), B.CutInColor, 5);
            DrawLine(new Vector2(0, y + 120), new Vector2(size.X * slide, y + 80), B.CutInColor, 5);
            Text(B.CutIn, new Vector2(size.X * .5f * slide, y + 50), 60, Colors.White);
        }
        if (B.Clashing)
        {
            var at = new Vector2(size.X / 2 - 300, size.Y * .7f);
            Bar(at, 600, 28, B.ClashPush, f.Def.Color);
            DrawLine(at + new Vector2(300, -6), at + new Vector2(300, 34), Colors.White, 3);
            Text($"TAP ATK!  {B.ClashTime:0.0}", at + new Vector2(300, -26), 30, Colors.Gold);
        }
        if (B.Dialogue != "")
        {
            var box = new Rect2(size.X * .28f, 112, size.X * .44f, 84);
            DrawRect(box, new Color(0, 0, 0, .65f));
            Label(B.Speaker, box.Position + new Vector2(18, 28), 20, Colors.Gold);
            DrawMultilineString(ThemeDB.FallbackFont, box.Position + new Vector2(18, 56), B.Dialogue, HorizontalAlignment.Left, box.Size.X - 36, 20, 2);
        }
    }

    void DrawButtons(Fighter f)
    {
        foreach (var b in Defaults)
        {
            var at = At(b.id);
            float r = b.r * Scaled;
            var color = f?.Def.Color ?? new Color("8a5cff");
            float fill = 1; bool ready = true;
            string label = b.label;
            if (f != null)
            {
                switch (b.id)
                {
                    case "skill": fill = 1 - Mathf.Clamp(f.SkillCd / f.Def.SkillCd, 0, 1); ready = f.SkillCd <= 0; if (!ready) label = $"{f.SkillCd:0.0}"; break;
                    case "burst": fill = f.Energy / 100; ready = f.Energy >= 100; break;
                    case "awaken": fill = f.Awakened ? f.AwakenTime / 14 : f.Awaken / 100; ready = f.Awaken >= 100 || f.Awakened; break;
                    case "team": fill = B.TeamGauge / 100; ready = B.TeamReady; break;
                    case "dodge": ready = f.DodgeCd <= 0; break;
                    case "lock": if (B.Locked) label = "LOCKED"; ready = B.Locked; break;
                }
            }
            bool down = pressed.ContainsValue(b.id);
            float a = Save.Data.ButtonOpacity;
            DrawCircle(at, r, new Color(.05f, .03f, .1f, a * .7f));
            DrawCircle(at, r * (down ? .98f : .9f), new Color(color, a * (down ? 1.4f : ready ? .85f : .25f)));
            DrawArc(at, r, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * fill, 40, ready ? Colors.White : color.Lightened(.3f), ready ? 4 : 6);
            Text(label, at, (int)(20 * Scaled), Colors.White, 200);
            if (Editing) DrawArc(at, r + 6, 0, Mathf.Tau, 32, Colors.Yellow, 3);
        }
    }

    void DrawTeam()
    {
        for (int i = 0; i < 3; i++)
        {
            var f = B.Team[i];
            var rect = Portrait(i);
            bool active = i == B.ActiveIndex;
            var c = f.Def.Color;
            DrawRect(rect, new Color(0, 0, 0, active ? .6f : .35f));
            DrawRect(new Rect2(rect.Position, new Vector2(6, rect.Size.Y)), c);
            var badge = rect.Position + new Vector2(38, 36);
            DrawCircle(badge, 26, f.Dead ? Colors.DimGray : c.Darkened(.25f));
            Text(f.Def.Name[..1], badge, 28, Colors.White, 60);
            Label($"{f.Def.Name}  Lv{Save.Level(f.Index)}", rect.Position + new Vector2(74, 24), 20, f.Dead ? Colors.Gray : Colors.White);
            Bar(rect.Position + new Vector2(74, 33), 212, 14, f.Hp / f.MaxHp, f.Hp < f.MaxHp * .3f ? Colors.OrangeRed : new Color("5ae06a"));
            if (f.Shield > 0) Bar(rect.Position + new Vector2(74, 33), 212 * Mathf.Min(1, f.Shield / 60), 4, 1, Colors.White);
            Bar(rect.Position + new Vector2(74, 52), 104, 7, f.Energy / 100, c.Lightened(.2f));
            Bar(rect.Position + new Vector2(182, 52), 104, 7, f.Awakened ? f.AwakenTime / 14 : f.Awaken / 100, Colors.Gold);
            if (active) { DrawRect(rect, c, false, 3); continue; }
            var a = AssistRect(i);
            bool ready = f.AssistCd <= 0 && !f.Dead;
            DrawCircle(a.GetCenter(), 30, new Color(c, ready ? .75f : .18f));
            Text(ready ? "AID" : f.Dead ? "KO" : $"{f.AssistCd:0}", a.GetCenter(), 18, Colors.White, 70);
        }
    }

    void DrawEnemies(Vector2 size)
    {
        var cam = B.Camera;
        Enemy boss = null;
        foreach (var e in B.Enemies)
        {
            if (e.Boss && boss == null) { boss = e; continue; }
            var head = e.Position + Vector3.Up * (e.Tall + .5f);
            if (cam.IsPositionBehind(head)) continue;
            var at = cam.UnprojectPosition(head) - new Vector2(40, 0);
            Bar(at, 80, 8, e.Hp / e.MaxHp, Colors.OrangeRed);
            if (e.ShieldHp > 0) Bar(at + new Vector2(0, -7), 80, 5, e.ShieldHp / e.ShieldMax, Colors.LightSteelBlue);
            Bar(at + new Vector2(0, 10), 80, 4, e.Broken > 0 ? 1 : e.Poise / e.PoiseMax, Colors.Gold);
            if (e.Mark is Element m) DrawCircle(at + new Vector2(-10, 4), 7, Fighters.Of(m).Color);
        }
        if (B.Locked && B.Target != null && !cam.IsPositionBehind(B.Target.Center))
        {
            var p = cam.UnprojectPosition(B.Target.Center);
            DrawArc(p, 26, 0, Mathf.Tau, 32, Colors.White, 3);
            for (int i = 0; i < 4; i++) { var d = Vector2.Right.Rotated(i * Mathf.Pi / 2); DrawLine(p + d * 20, p + d * 36, Colors.White, 3); }
        }
        if (boss == null) return;
        float w = size.X * .44f;
        var pos = new Vector2(size.X / 2 - w / 2, 46);
        Bar(pos, w, 18, boss.Hp / boss.MaxHp, new Color("e8403a"));
        Bar(pos + new Vector2(0, 21), w, 7, boss.Broken > 0 ? 1 : boss.Poise / boss.PoiseMax, Colors.Gold);
        Label($"{boss.Title}   Phase {boss.Phase}   {boss.Element}", pos + new Vector2(0, 48), 18, Fighters.Of(boss.Element).Color.Lightened(.3f));
        if (boss.Mark is Element bm) DrawCircle(pos + new Vector2(w + 18, 9), 10, Fighters.Of(bm).Color);
    }
}
