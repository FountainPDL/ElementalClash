using System.Collections.Generic;
using Godot;

public partial class Hud : Control
{
    public Main Game;
    public Vector2 Stick;
    public string Message = "";
    public float MessageTime;
    int stickFinger = -1;
    Vector2 origin;

    record Button(string Name, Vector2 Offset, float Radius, System.Action Run);
    readonly List<Button> buttons = new();

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var p = Game.Player;
        buttons.Add(new("ATK", new(-140, -140), 80, p.Attack));
        buttons.Add(new("DODGE", new(-320, -100), 58, p.Dodge));
        buttons.Add(new("SKILL", new(-290, -250), 58, p.Skill));
        buttons.Add(new("BURST", new(-140, -320), 58, p.Burst));
        buttons.Add(new("JUMP", new(-450, -90), 50, p.Jump));
        buttons.Add(new("SWAP", new(-100, -480), 50, () => p.Switch()));
        buttons.Add(new("TEAM", new(-100, -630), 45, p.NextTeam));
    }

    public override void _Input(InputEvent ev)
    {
        var size = GetViewportRect().Size;
        if (ev is InputEventScreenTouch t)
        {
            if (!t.Pressed) { if (t.Index == stickFinger) { stickFinger = -1; Stick = Vector2.Zero; } return; }
            foreach (var b in buttons)
                if (t.Position.DistanceTo(size + b.Offset) < b.Radius) { b.Run(); return; }
            if (t.Position.X < size.X * 0.4f) { stickFinger = t.Index; origin = t.Position; }
        }
        else if (ev is InputEventScreenDrag d)
        {
            if (d.Index == stickFinger) Stick = ((d.Position - origin) / 90).LimitLength(1);
            else Game.Yaw -= d.Relative.X * 0.006f;
        }
    }

    void Text(string s, Vector2 center, int size, Color c) =>
        DrawString(ThemeDB.FallbackFont, center + new Vector2(-300, size / 3f), s, HorizontalAlignment.Center, 600, size, c);

    public override void _Process(double delta) { MessageTime -= (float)delta; QueueRedraw(); }

    public override void _Draw()
    {
        var size = GetViewportRect().Size;
        var p = Game.Player;
        foreach (var b in buttons)
        {
            var at = size + b.Offset;
            bool ready = !(b.Name == "SKILL" && p.SkillCd > 0) && !(b.Name == "BURST" && p.Energy < 100);
            DrawCircle(at, b.Radius, new Color(p.Data.Color, ready ? 0.45f : 0.12f));
            Text(b.Name, at, 22, Colors.White);
        }
        if (stickFinger >= 0) { DrawCircle(origin, 90, new Color(1, 1, 1, 0.15f)); DrawCircle(origin + Stick * 90, 35, new Color(1, 1, 1, 0.5f)); }
        for (int i = 0; i < 3; i++)
        {
            var f = Elements.Roster[p.Team[i]];
            var at = new Vector2(30, 30 + i * 38);
            DrawRect(new Rect2(at, new Vector2(Mathf.Max(0, p.Hp[i]) * 3, 26)), f.Color.Darkened(i == p.Active ? 0f : 0.55f));
            DrawString(ThemeDB.FallbackFont, at + new Vector2(312, 21), f.Element.ToString(), HorizontalAlignment.Left, -1, 22);
        }
        DrawRect(new Rect2(30, 148, p.Energy * 3, 10), Colors.White);
        Text($"WAVE {Game.Wave}", new Vector2(size.X / 2, 40), 34, Colors.White);
        if (MessageTime > 0) Text(Message, new Vector2(size.X / 2, 130), 46, Colors.Orange);
    }
}
