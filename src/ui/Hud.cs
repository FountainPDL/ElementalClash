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
        ("atk", "Attack", -150, -140, 76), ("skill", "Skill", -300, -90, 54), ("burst", "Burst", -432, -82, 62),
        ("dodge", "Dash", -230, -272, 52), ("block", "Block", -345, -212, 52), ("jump", "Jump", -90, -288, 46),
        ("heavy", "Heavy", -458, -202, 46), ("awaken", "Awaken", -562, -80, 44), ("team", "Trinity", -566, -192, 40),
        ("lock", "Lock", -362, -334, 34),
    };

    public bool BlockHeld => !Editing && (keyBlock || pressed.ContainsValue("block"));
    bool keyBlock;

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

    Rect2 Lesson => new(GetViewportRect().Size.X / 2 - 330, 16, 660, 118);

    /// The current tutorial step, with a pulsing ring on whatever needs pressing.
    void DrawLesson(Vector2 size)
    {
        var step = B.Tutorial?.Current;
        if (step == null) return;
        bool done = B.Tutorial.Passed;
        var card = Lesson;
        DrawRect(card, new Color(Panel, .88f));
        DrawRect(card, done ? new Color("70ff90") : Gold, false, 2);
        Text($"{B.Tutorial.Index + 1}/{Tutorial.Steps.Length}   {step.Title}{(step.Count > 1 && step.Id != "move" ? $"   {(int)B.Tutorial.Progress}/{step.Count}" : "")}", new Vector2(size.X / 2, card.Position.Y + 30), 24, done ? new Color("70ff90") : Gold);
        Text(step.Text, new Vector2(size.X / 2, card.Position.Y + 66), 18, Ivory);
        Text("tap this card to skip the step", new Vector2(size.X / 2, card.Position.Y + 100), 14, Colors.Gray);
        if (done) return;
        float pulse = .5f + .5f * Mathf.Sin(Time.GetTicksMsec() / 160f);
        var ring = new Color(1, .82f, .3f, .55f + .45f * pulse);
        void Circle(Vector2 at, float r) => DrawArc(at, r + 8 + pulse * 8, 0, Mathf.Tau, 48, ring, 5);
        void Box(Rect2 r) => DrawRect(r.Grow(4 + pulse * 6), ring, false, 4);
        int mate = (B.ActiveIndex + 1) % B.Team.Length;
        switch (step.Button)
        {
            case "stick": Circle(new Vector2(Save.Data.LeftHanded ? size.X - 190 : 190, size.Y - 160), 62); break;
            case "portrait": Box(Portrait(mate)); break;
            case "assist": Box(AssistRect(mate)); break;
            default:
                foreach (var b in Defaults) if (b.id == step.Button) Circle(At(b.id), b.r * Scaled);
                break;
        }
        if (step.Id == "pursuit" && B.Active.CanPursue) Text("NOW PRESS JUMP", new Vector2(size.X / 2, size.Y * .4f), 34, Gold);
    }

    Rect2 Portrait(int i) => new(GetViewportRect().Size.X - 236, 104 + i * 76, 220, 66);
    Rect2 AssistRect(int i) => new(GetViewportRect().Size.X - 300, 109 + i * 76, 56, 56);
    static Rect2 PauseRect => new(182, 20, 56, 56);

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
        keyBlock = false;
        Stick = keys = Vector2.Zero;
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
        if (B.Tutorial?.Current != null && Lesson.HasPoint(pos)) { B.Tutorial.Skip(); return; }
        for (int i = 0; i < B.Team.Length; i++)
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
        if (k.Keycode == Godot.Key.L) { keyBlock = k.Pressed; return; }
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
        if (j.ButtonIndex == JoyButton.DpadDown) { keyBlock = j.Pressed; return; }
        string id = j.ButtonIndex switch { JoyButton.X => "atk", JoyButton.Y => "heavy", JoyButton.B => "dodge", JoyButton.A => "jump", JoyButton.RightShoulder => "skill", JoyButton.LeftShoulder => "burst", JoyButton.LeftStick => "awaken", JoyButton.Back => "team", JoyButton.RightStick => "lock", _ => null };
        if (id == "heavy") Act(id, j.Pressed);
        else if (id != null && j.Pressed) Act(id, true);
        if (B != null && j.Pressed && j.ButtonIndex is JoyButton.DpadLeft or JoyButton.DpadRight) B.Switch((B.ActiveIndex + (j.ButtonIndex == JoyButton.DpadRight ? 1 : B.Team.Length - 1)) % B.Team.Length);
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

    static readonly Color Gold = new("f4d58a"), Panel = new(.07f, .09f, .15f, .55f), Ivory = new("f7f1e3");

    void Bar(Vector2 at, float w, float h, float k, Color c)
    {
        Pill(new Rect2(at - new Vector2(1.5f, 1.5f), new Vector2(w + 3, h + 3)), new Color(0, 0, 0, .55f));
        if (k > 0) Pill(new Rect2(at, new Vector2(Mathf.Max(h, w * Mathf.Clamp(k, 0, 1)), h)), c);
    }

    void Pill(Rect2 r, Color c)
    {
        float rad = r.Size.Y / 2;
        DrawRect(new Rect2(r.Position + new Vector2(rad, 0), new Vector2(Mathf.Max(0, r.Size.X - rad * 2), r.Size.Y)), c);
        DrawArc(r.Position + new Vector2(rad, rad), rad / 2, Mathf.Pi / 2, Mathf.Pi * 1.5f, 8, c, rad);
        DrawArc(r.Position + new Vector2(r.Size.X - rad, rad), rad / 2, -Mathf.Pi / 2, Mathf.Pi / 2, 8, c, rad);
    }

    void Diamond(Vector2 at, float r, Color c) => DrawColoredPolygon(new[] { at + new Vector2(0, -r), at + new Vector2(r, 0), at + new Vector2(0, r), at + new Vector2(-r, 0) }, c);

    void Poly(Vector2 at, float s, Color c, params float[] xy)
    {
        var pts = new Vector2[xy.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = at + new Vector2(xy[i * 2], xy[i * 2 + 1]) * s;
        DrawColoredPolygon(pts, c);
    }

    /// Simple emblem per element, drawn at radius s.
    void Emblem(Element e, Vector2 at, float s, Color c)
    {
        float w = Mathf.Max(2, s * .16f);
        switch (e)
        {
            case Element.Fire: Poly(at, s, c, 0, -1, .28f, -.45f, .62f, -.55f, .72f, .25f, .42f, .82f, 0, .95f, -.45f, .8f, -.72f, .25f, -.55f, -.35f, -.25f, -.05f); break;
            case Element.Water: Poly(at, s, c, 0, -1, .38f, -.35f, .66f, .2f, .6f, .62f, .32f, .9f, 0, .97f, -.32f, .9f, -.6f, .62f, -.66f, .2f, -.38f, -.35f); break;
            case Element.Lightning: Poly(at, s, c, .25f, -1, -.55f, .12f, -.05f, .12f, -.28f, 1, .58f, -.18f, .06f, -.18f); break;
            case Element.Ice:
                for (int i = 0; i < 6; i++)
                {
                    var d = Vector2.Up.Rotated(i * Mathf.Pi / 3);
                    DrawLine(at, at + d * s, c, w);
                    DrawLine(at + d * s * .55f, at + d * s * .85f + d.Orthogonal() * s * .28f, c, w * .7f);
                    DrawLine(at + d * s * .55f, at + d * s * .85f - d.Orthogonal() * s * .28f, c, w * .7f);
                }
                break;
            case Element.Nature: Poly(at, s, c, .75f, -.85f, .8f, -.05f, .45f, .55f, -.2f, .7f, -.75f, .95f, -.6f, .4f, -.7f, -.1f, -.3f, -.6f, .2f, -.78f); break;
            case Element.Earth: Diamond(at, s, c); Diamond(at, s * .5f, c.Darkened(.45f)); break;
            case Element.Wind:
                DrawArc(at + new Vector2(-s * .1f, -s * .3f), s * .5f, -Mathf.Pi, Mathf.Pi * .5f, 20, c, w);
                DrawArc(at + new Vector2(s * .15f, s * .32f), s * .42f, -Mathf.Pi * .55f, Mathf.Pi, 20, c, w);
                DrawLine(at + new Vector2(-s, s * .2f), at + new Vector2(s * .3f, s * .2f), c, w);
                break;
            case Element.Light:
                DrawCircle(at, s * .42f, c);
                for (int i = 0; i < 8; i++) { var d = Vector2.Up.Rotated(i * Mathf.Pi / 4); DrawLine(at + d * s * .62f, at + d * s, c, w); }
                break;
            case Element.Darkness: DrawArc(at, s * .7f, Mathf.Pi * .28f, Mathf.Pi * 1.72f, 24, c, s * .36f); DrawCircle(at + new Vector2(s * .45f, 0), s * .16f, c); break;
            case Element.Metal:
                DrawArc(at, s * .55f, 0, Mathf.Tau, 24, c, s * .32f);
                for (int i = 0; i < 8; i++) { var d = Vector2.Up.Rotated(i * Mathf.Pi / 4); DrawLine(at + d * s * .66f, at + d * s, c, s * .26f); }
                break;
            default: DrawArc(at, s * .82f, 0, Mathf.Tau, 32, c, w); DrawCircle(at, s * .38f, c); DrawArc(at, s * .6f, -.6f, 1.6f, 12, c, w); break;
        }
    }

    void Icon(string id, Vector2 at, float s, Color c, Fighter f)
    {
        float w = Mathf.Max(3, s * .17f);
        Vector2 P(float x, float y) => at + new Vector2(x, y) * s;
        switch (id)
        {
            case "atk": Poly(at, s, c, .72f, -.9f, .9f, -.72f, -.12f, .42f, -.42f, .12f); DrawLine(P(-.62f, .02f), P(.02f, .66f), c, w); DrawLine(P(-.3f, .34f), P(-.72f, .78f), c, w * 1.2f); break;
            case "heavy": Poly(at, s, c, 0, -1, .26f, -.3f, .95f, -.3f, .4f, .15f, .62f, .9f, 0, .45f, -.62f, .9f, -.4f, .15f, -.95f, -.3f, -.26f, -.3f); break;
            case "block": Poly(at, s, c, 0, -.95f, .82f, -.6f, .7f, .25f, .4f, .7f, 0, .98f, -.4f, .7f, -.7f, .25f, -.82f, -.6f); DrawLine(P(0, -.55f), P(0, .55f), new Color(0, 0, 0, .35f), w); DrawLine(P(-.45f, -.15f), P(.45f, -.15f), new Color(0, 0, 0, .35f), w); break;
            case "dodge": for (int i = 0; i < 3; i++) { float x = -.6f + i * .55f; DrawPolyline(new[] { P(x - .2f, -.55f), P(x + .25f, 0), P(x - .2f, .55f) }, new Color(c, .45f + i * .27f), w); } break;
            case "jump": DrawPolyline(new[] { P(-.65f, .05f), P(0, -.65f), P(.65f, .05f) }, c, w * 1.2f); DrawLine(P(0, -.55f), P(0, .45f), c, w * 1.2f); DrawLine(P(-.55f, .8f), P(.55f, .8f), c, w); break;
            case "skill": Emblem(f?.Def.Element ?? Element.Fire, at, s, c); break;
            case "burst": Emblem(f?.Def.Element ?? Element.Fire, at, s * .8f, c); for (int i = 0; i < 12; i++) { var d = Vector2.Up.Rotated(i * Mathf.Pi / 6); DrawLine(at + d * s * .98f, at + d * s * 1.18f, c, 2); } break;
            case "awaken": Poly(at, s, c, 0, -1, .2f, -.2f, 0, .1f, -.2f, -.2f); Poly(at, s, c, -.12f, .2f, -1, -.55f, -.72f, .2f, -.9f, .3f, -.45f, .55f, -.12f, .72f); Poly(at, s, c, .12f, .2f, 1, -.55f, .72f, .2f, .9f, .3f, .45f, .55f, .12f, .72f); break;
            case "team": Diamond(P(0, -.5f), s * .42f, c); Diamond(P(-.55f, .4f), s * .42f, c); Diamond(P(.55f, .4f), s * .42f, c); break;
            case "lock": DrawArc(at, s * .5f, 0, Mathf.Tau, 24, c, 2.5f); for (int i = 0; i < 4; i++) { var d = Vector2.Up.Rotated(i * Mathf.Pi / 2); DrawLine(at + d * s * .3f, at + d * s, c, 2.5f); } break;
        }
    }

    float time;

    public override void _Draw()
    {
        var size = GetViewportRect().Size;
        var f = B?.Active;
        time = Time.GetTicksMsec() / 1000f;
        DrawButtons(f);
        if (stickFinger >= 0)
        {
            DrawCircle(origin, 90, new Color(0, 0, 0, .18f));
            DrawArc(origin, 90, 0, Mathf.Tau, 64, new Color(Ivory, .45f), 2);
            if (Stick.Length() > .1f) { var d = Stick.Normalized(); Poly(origin + d * 104, 14, Ivory, d.X, d.Y, -d.Y * .8f - d.X * .2f, d.X * .8f - d.Y * .2f, d.Y * .8f - d.X * .2f, -d.X * .8f - d.Y * .2f); }
            DrawCircle(origin + Stick * 70, 34, new Color(Ivory, .75f));
            DrawArc(origin + Stick * 70, 40, 0, Mathf.Tau, 40, new Color(Ivory, .35f), 2);
        }
        else if (B != null && !Editing)
        {
            var rest = new Vector2(Save.Data.LeftHanded ? size.X - 190 : 190, size.Y - 160);
            DrawArc(rest, 62, 0, Mathf.Tau, 48, new Color(Ivory, .18f), 2);
            DrawCircle(rest, 24, new Color(Ivory, .2f));
        }
        if (B == null) return;
        DrawMinimap();
        DrawTeam();
        DrawStatus(size, f);
        DrawEnemies(size);

        var pr = PauseRect.GetCenter();
        DrawCircle(pr, 27, Panel);
        DrawArc(pr, 27, 0, Mathf.Tau, 32, new Color(Gold, .8f), 2);
        DrawRect(new Rect2(pr - new Vector2(9, 11), new Vector2(6, 22)), Ivory);
        DrawRect(new Rect2(pr + new Vector2(3, -11), new Vector2(6, 22)), Ivory);

        // Objective tracker under the map.
        int foes = B.Enemies.Count;
        Diamond(new Vector2(34, 196), 9, Gold);
        var objective = B.Theirs != null ? $"{B.Encounter.Title}  ·  {(B.Team.Length == 1 ? "Duel" : "Team battle")}" : B.Mode == Mode.Training ? "Training" : B.Mode == Mode.Survival ? $"Survival  ·  Wave {B.Wave}" : B.TimeLimit > 0 ? $"{B.Encounter.Title}  ·  {Mathf.Max(0, Mathf.CeilToInt(B.TimeLimit - B.Elapsed))}s" : B.Mode == Mode.TimeAttack ? $"Time  {B.Elapsed:0.0}" : $"Wave {B.Wave}";
        Label(objective, new Vector2(52, 203), 20, Gold);
        if (B.Theirs != null) Label($"Defeat {B.Theirs.Active.Def.Name}", new Vector2(52, 228), 17, Ivory);
        else if (B.Mode != Mode.Training) Label(foes > 0 ? $"Defeat the enemies ({foes} left)" : "Stand ready", new Vector2(52, 228), 17, Ivory);

        if (B.Combo > 1) { Text($"{B.Combo}", new Vector2(size.X - 380, 130), 46, Gold, 200); Text("HITS", new Vector2(size.X - 380, 164), 18, Ivory, 200); }
        DrawLesson(size);
        if (B.Tutorial == null && B.Active.CanPursue) Text("JUMP TO CHASE", new Vector2(size.X / 2, size.Y * .4f), 24, Gold);
        if (B.BannerTime > 0) Text(B.Banner, new Vector2(size.X / 2, size.Y * .31f), 36, B.BannerColor);
        if (B.CutInTime > 0)
        {
            float slide = Mathf.Clamp((1.3f - B.CutInTime) * 5, 0, 1);
            var y = size.Y * .34f;
            DrawRect(new Rect2(0, 0, size.X, 54 * slide), new Color(0, 0, 0, .85f));
            DrawRect(new Rect2(0, size.Y - 54 * slide, size.X, 54 * slide), new Color(0, 0, 0, .85f));
            DrawColoredPolygon(new[] { new Vector2(0, y + 20), new Vector2(size.X * slide, y - 20), new Vector2(size.X * slide, y + 80), new Vector2(0, y + 120) }, new Color(B.CutInColor.Darkened(.55f), .8f));
            DrawLine(new Vector2(0, y + 20), new Vector2(size.X * slide, y - 20), B.CutInColor, 5);
            DrawLine(new Vector2(0, y + 120), new Vector2(size.X * slide, y + 80), B.CutInColor, 5);
            // Speed lines racing across the band, then the fighter's face punching in.
            for (int i = 0; i < 14; i++)
            {
                float sx = Mathf.PosMod(i * 211 - B.CutInTime * 2600, size.X), sy = y + 6 + i * 7 - sx / size.X * 40;
                DrawLine(new Vector2(sx, sy), new Vector2(sx + 90 + i * 9, sy - 4), new Color(1, 1, 1, .28f), 2);
            }
            DrawTextureRect(FighterSelect.Portrait(B.CutInIndex), new Rect2(size.X * .5f * slide - 500, y - 100, 250, 250), false);
            Text(B.CutIn, new Vector2(size.X * .5f * slide, y + 50), 60, Colors.White);
        }
        if (B.Clashing)
        {
            var at = new Vector2(size.X / 2 - 300, size.Y * .7f);
            Bar(at, 600, 24, B.ClashPush, f.Def.Color);
            DrawLine(at + new Vector2(300, -6), at + new Vector2(300, 30), Colors.White, 3);
            Text($"TAP ATTACK!  {B.ClashTime:0.0}", at + new Vector2(300, -26), 30, Gold);
        }
        if (B.Dialogue != "")
        {
            var box = new Rect2(size.X * .28f, 112, size.X * .44f, 84);
            DrawRect(box, Panel);
            DrawLine(box.Position, box.Position + new Vector2(box.Size.X, 0), new Color(Gold, .8f), 2);
            Label(B.Speaker, box.Position + new Vector2(18, 28), 20, Gold);
            DrawMultilineString(ThemeDB.FallbackFont, box.Position + new Vector2(18, 56), B.Dialogue, HorizontalAlignment.Left, box.Size.X - 36, 20, 2);
        }
    }

    void DrawButtons(Fighter f)
    {
        foreach (var b in Defaults)
        {
            // A lone fighter has no team technique.
            if (b.id == "team" && !Editing && B != null && B.Team.Length == 1) continue;
            var at = At(b.id);
            float r = b.r * Scaled;
            var color = f?.Def.Color ?? new Color("8a5cff");
            float fill = 1; bool ready = true;
            string under = "";
            if (f != null)
            {
                switch (b.id)
                {
                    case "skill": fill = 1 - Mathf.Clamp(f.SkillCd / f.Def.SkillCd, 0, 1); ready = f.SkillCd <= 0; if (!ready) under = $"{f.SkillCd:0.0}"; break;
                    case "burst": fill = f.Energy / 100; ready = f.Energy >= 100; break;
                    case "awaken": fill = f.Awakened ? f.AwakenTime / 14 : f.Awaken / 100; ready = f.Awaken >= 100 || f.Awakened; break;
                    case "team": fill = B.TeamGauge / 100; ready = B.TeamReady(B.Mine); break;
                    case "dodge": ready = f.DodgeCd <= 0; break;
                    case "block": fill = f.Stamina / 100; break;
                    case "lock": ready = B.Locked; break;
                }
            }
            bool down = pressed.ContainsValue(b.id);
            if (down) r *= .93f;
            float a = Mathf.Clamp(Save.Data.ButtonOpacity + .2f, .3f, 1);
            bool charged = b.id is "burst" or "awaken" or "team";
            DrawCircle(at, r, new Color(.07f, .09f, .15f, a * .65f));
            if (down) DrawCircle(at, r, new Color(Ivory, .3f));
            if (charged)
            {
                // Energy rises inside the orb like liquid.
                float level = r - 2 * (r - 3) * Mathf.Clamp(fill, 0, 1) - 3;
                for (float y = r - 3; y > level; y -= 3)
                {
                    float half = Mathf.Sqrt(Mathf.Max(0, (r - 3) * (r - 3) - y * y));
                    DrawRect(new Rect2(at + new Vector2(-half, y - 3), new Vector2(half * 2, 3)), new Color(color, a * (ready ? .95f : .5f)));
                }
                if (ready) DrawArc(at, r + 5 + Mathf.Sin(time * 5) * 2, 0, Mathf.Tau, 48, new Color(color.Lightened(.4f), .8f), 4);
            }
            DrawArc(at, r, 0, Mathf.Tau, 48, new Color(Ivory, a * .75f), 2);
            var ink = ready ? Ivory : new Color(Ivory, .38f);
            if (b.id == "skill") { DrawCircle(at, r * .82f, new Color(color.Darkened(.45f), a * (ready ? .9f : .4f))); if (!ready) DrawArc(at, r * .91f, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * fill, 40, color.Lightened(.3f), 5); }
            if (b.id == "block" && fill < .999f) DrawArc(at, r - 5, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * fill, 40, fill < .3f ? Colors.OrangeRed : Gold, 4);
            Icon(b.id, at, r * (b.id == "lock" ? .62f : .5f), under == "" ? ink : new Color(Ivory, .25f), f);
            if (under != "") Text(under, at, (int)(26 * Scaled), Ivory, 160);
            if (Editing) { DrawArc(at, r + 6, 0, Mathf.Tau, 32, Colors.Yellow, 3); Text(b.label, at + new Vector2(0, r * .65f), 15, Ivory, 160); }
        }
    }

    /// Round radar: arena edge, breakable-free view of foes and the active fighter, rotated with the camera.
    void DrawMinimap()
    {
        var c = new Vector2(96, 98);
        const float R = 72;
        DrawCircle(c, R, Panel);
        DrawArc(c, R, 0, Mathf.Tau, 64, new Color(Gold, .85f), 3);
        DrawArc(c, R - 5, 0, Mathf.Tau, 64, new Color(Ivory, .2f), 1);
        var me = B.Active.Position;
        float yaw = B.Camera.Yaw, scale = (R - 8) / 26f;
        Vector2 Map(Vector3 w) { var d = w - me; return (new Vector2(d.X, d.Z).Rotated(yaw) * scale).LimitLength(R - 9) + c; }
        var centre = Map(Vector3.Zero);
        var ring = new List<Vector2>();
        for (int i = 0; i <= 48; i++)
        {
            var p = Map(Vector3.Forward.Rotated(Vector3.Up, i * Mathf.Tau / 48) * Battle.Bound);
            ring.Add(p);
        }
        DrawPolyline(ring.ToArray(), new Color(Ivory, .35f), 2);
        foreach (var e in B.Enemies)
        {
            if (e.Dead) continue;
            if (e.Boss || e is Fighter) Diamond(Map(e.Position), 9, new Color("ff5a4a"));
            else DrawCircle(Map(e.Position), 5, new Color("ff6a5a"));
        }
        var face = B.Active.Facing;
        var dir = new Vector2(face.X, face.Z).Rotated(yaw).Normalized();
        Poly(c, 1, new Color("8ad8ff"), dir.X * 11, dir.Y * 11, -dir.X * 7 - dir.Y * 7, -dir.Y * 7 + dir.X * 7, -dir.X * 7 + dir.Y * 7, -dir.Y * 7 - dir.X * 7);
        Text("N", c + new Vector2(0, -1).Rotated(yaw) * (R - 1), 15, Gold, 30);
    }

    /// Party list down the right side.
    void DrawTeam()
    {
        for (int i = 0; i < B.Team.Length; i++)
        {
            var f = B.Team[i];
            var rect = Portrait(i);
            if (i >= B.Mine.Joined)
            {
                // Not yet in the fight on a growing bar.
                Pill(new Rect2(rect.Position + new Vector2(18, 6), new Vector2(188, 54)), new Color(Panel, .3f));
                Label(f.Def.Name, rect.Position + new Vector2(42, 30), 20, Colors.Gray);
                Label("joins soon", rect.Position + new Vector2(42, 52), 15, new Color(Gold, .7f));
                Emblem(f.Def.Element, new Vector2(rect.End.X - 34, rect.Position.Y + 33), 17, Colors.Gray);
                continue;
            }
            bool active = i == B.ActiveIndex;
            var c = f.Def.Color;
            float shift = active ? 16 : 0;
            var badge = new Vector2(rect.End.X - 34, rect.Position.Y + 33);
            Pill(new Rect2(rect.Position + new Vector2(18 - shift, 6), new Vector2(188 + shift, 54)), new Color(Panel, active ? .75f : .4f));
            Label(f.Def.Name, rect.Position + new Vector2(42 - shift, 30), 20, f.Dead ? Colors.Gray : active ? Colors.White : new Color(Ivory, .85f));
            if (B.Mine.Pool == null) Bar(rect.Position + new Vector2(42 - shift, 40), 112 + shift, 7, f.Hp / f.MaxHp, f.Hp < f.MaxHp * .3f ? Colors.OrangeRed : new Color("96e05a"));
            Bar(rect.Position + new Vector2(42 - shift, 52), 112 + shift, 3, f.Energy / 100, c.Lightened(.2f));
            DrawCircle(badge, 30, f.Dead ? Colors.DimGray : c.Darkened(.5f));
            Emblem(f.Def.Element, badge, 17, f.Dead ? Colors.Gray : c.Lightened(.45f));
            DrawArc(badge, 30, 0, Mathf.Tau, 40, active ? Gold : new Color(Ivory, .55f), active ? 3 : 2);
            if (f.Energy >= 100 && !f.Dead) DrawArc(badge, 35 + Mathf.Sin(time * 5), 0, Mathf.Tau, 40, c.Lightened(.3f), 3);
            if (active) continue;
            var a = AssistRect(i).GetCenter();
            bool ready = f.AssistCd <= 0 && !f.Dead;
            DrawCircle(a, 25, new Color(c.Darkened(.4f), ready ? .85f : .25f));
            DrawArc(a, 25, 0, Mathf.Tau, 32, new Color(Ivory, ready ? .8f : .25f), 2);
            Text(ready ? "AID" : f.Dead ? "KO" : $"{f.AssistCd:0}", a, 16, new Color(Ivory, ready ? 1 : .5f), 70);
        }
    }

    /// Active fighter's health along the bottom, and the stamina arc beside them.
    void DrawStatus(Vector2 size, Fighter f)
    {
        float w = Mathf.Min(360, size.X * .27f);
        var at = new Vector2(size.X * (Save.Data.LeftHanded ? .6f : .42f) - w / 2, size.Y - 30);
        Text(B.Mine.Pool != null ? $"TEAM HEALTH   ·   {f.Def.Name}" : $"Lv. {f.Level}   {f.Def.Title}", at + new Vector2(w / 2, -16), 16, new Color(Ivory, .9f));
        Bar(at, w, 12, f.Hp / f.MaxHp, f.Hp < f.MaxHp * .3f ? Colors.OrangeRed : new Color("96e05a"));
        if (f.Shield > 0) Pill(new Rect2(at, new Vector2(Mathf.Max(5, w * Mathf.Min(1, f.Shield / f.MaxHp)), 5)), new Color(1, .92f, .6f));
        Text($"{Mathf.CeilToInt(f.Hp)} / {Mathf.CeilToInt(f.MaxHp)}", at + new Vector2(w / 2, 6), 14, Colors.White);
        Diamond(at + new Vector2(-20, 6), 11, f.Def.Color);

        var body = f.Position + Vector3.Up * 1.3f;
        if (f.Stamina >= 99.5f || B.Camera.IsPositionBehind(body)) return;
        var p = B.Camera.UnprojectPosition(body) + new Vector2(58, 0);
        DrawArc(p - new Vector2(30, 0), 40, -.9f, .9f, 24, new Color(0, 0, 0, .5f), 10);
        DrawArc(p - new Vector2(30, 0), 40, .9f - 1.8f * f.Stamina / 100, .9f, 24, f.Stamina < 30 ? Colors.OrangeRed : Gold, 6);
    }

    /// The rival's bar, energy and reserves across the top, as another player would have them.
    void DrawRival(Vector2 size)
    {
        var s = B.Theirs;
        var f = s.Active;
        float w = size.X * .36f;
        var pos = new Vector2(size.X / 2 - w / 2, 48);
        Text(s.Pool != null ? $"{f.Def.Name}   ·   TEAM HEALTH" : f.Def.Name, new Vector2(size.X / 2, 30), 22, Ivory);
        Bar(pos, w, 14, f.Hp / f.MaxHp, new Color("e8504a"));
        Bar(pos + new Vector2(0, 20), w * .6f, 4, f.Energy / 100, f.Def.Color.Lightened(.2f));
        var badge = pos + new Vector2(-28, 7);
        DrawCircle(badge, 18, Panel);
        Emblem(f.Def.Element, badge, 12, f.Def.Color.Lightened(.3f));
        if (f.Mark is Element m) Emblem(m, pos + new Vector2(w + 24, 7), 11, Fighters.Of(m).Color);
        if (s.Team.Length > 1)
            for (int i = 0; i < s.Team.Length; i++)
            {
                var t = s.Team[i];
                var at = pos + new Vector2(w - 12 - (s.Team.Length - 1 - i) * 34, 34);
                bool out_ = t.Dead || i >= s.Joined;
                DrawCircle(at, 13, out_ ? Colors.DimGray : t.Def.Color.Darkened(.45f));
                Emblem(t.Def.Element, at, 8, out_ ? Colors.Gray : t.Def.Color.Lightened(.45f));
                if (i == s.ActiveIndex) DrawArc(at, 15, 0, Mathf.Tau, 24, Gold, 2);
                else if (s.Pool == null && !out_) Bar(at + new Vector2(-12, 16), 24, 3, t.Hp / t.MaxHp, new Color("e8504a"));
            }
        var head = f.Position + Vector3.Up * (f.Tall + .45f);
        if (!f.Dead && !B.Camera.IsPositionBehind(head) && B.Camera.UnprojectPosition(head).Y > 110) Text("RIVAL", B.Camera.UnprojectPosition(head), 15, new Color("ff8a7a"), 90);
    }

    void DrawEnemies(Vector2 size)
    {
        var cam = B.Camera;
        if (B.Theirs != null) DrawRival(size);
        Enemy boss = null;
        foreach (var actor in B.Enemies)
        {
            if (actor is not Enemy e) continue;
            if (e.Boss && boss == null) { boss = e; continue; }
            var head = e.Position + Vector3.Up * (e.Tall + .5f);
            if (cam.IsPositionBehind(head)) continue;
            var at = cam.UnprojectPosition(head) - new Vector2(40, 0);
            Bar(at, 80, 6, e.Hp / e.MaxHp, new Color("ee5a4a"));
            if (e.ShieldHp > 0) Bar(at + new Vector2(0, -8), 80, 4, e.ShieldHp / e.ShieldMax, Colors.LightSteelBlue);
            Bar(at + new Vector2(0, 10), 80, 3, e.Broken > 0 ? 1 : e.Poise / e.PoiseMax, Gold);
            if (e.Mark is Element m) { DrawCircle(at + new Vector2(40, -20), 12, new Color(0, 0, 0, .5f)); Emblem(m, at + new Vector2(40, -20), 9, Fighters.Of(m).Color); }
        }
        if (B.Locked && B.Target != null && !cam.IsPositionBehind(B.Target.Center))
        {
            var p = cam.UnprojectPosition(B.Target.Center);
            DrawArc(p, 26, 0, Mathf.Tau, 32, new Color(Gold, .9f), 2);
            for (int i = 0; i < 4; i++) { var d = Vector2.Right.Rotated(i * Mathf.Pi / 2 + time); Diamond(p + d * 34, 6, Gold); }
        }
        if (boss == null) return;
        float w = size.X * .38f;
        var pos = new Vector2(size.X / 2 - w / 2, 48);
        Text($"{boss.Title}   ·   Phase {boss.Phase}", new Vector2(size.X / 2, 30), 22, Ivory);
        Bar(pos, w, 14, boss.Hp / boss.MaxHp, new Color("e8504a"));
        Bar(pos + new Vector2(0, 20), w, 5, boss.Broken > 0 ? 1 : boss.Poise / boss.PoiseMax, Gold);
        var badge = pos + new Vector2(-28, 7);
        DrawCircle(badge, 18, Panel);
        Emblem(boss.Element, badge, 12, Fighters.Of(boss.Element).Color.Lightened(.3f));
        if (boss.Mark is Element bm) Emblem(bm, pos + new Vector2(w + 24, 7), 11, Fighters.Of(bm).Color);
    }
}
