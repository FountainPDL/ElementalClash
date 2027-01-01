using System;
using Godot;

public static class Ui
{
    static Theme theme;

    public static readonly Color Orange = new("ff8a1e"), Ink = new("120d16"), Paper = new("f6ead2");

    /// Slanted ink banner with a brush-orange spine.
    static StyleBoxFlat Box(string bg, string border, float skew = .22f) => new()
    {
        BgColor = new Color(bg), BorderColor = new Color(border), BorderWidthLeft = 10, BorderWidthBottom = 3, BorderWidthRight = 2, BorderWidthTop = 0,
        Skew = new Vector2(skew, 0), ShadowColor = new Color(0, 0, 0, .45f), ShadowSize = 4, ShadowOffset = new Vector2(3, 4),
        ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 8, ContentMarginBottom = 8,
    };

    static FontVariation heavy;
    /// Bold slanted display face, made from the engine font so nothing extra ships.
    public static Font Heavy => heavy ??= new FontVariation { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = .9f, VariationTransform = new Transform2D(1, .2f, 0, 1, 0, 0) };

    public static Theme Theme
    {
        get
        {
            if (theme != null) return theme;
            theme = new Theme { DefaultFontSize = 24 };
            theme.SetStylebox("normal", "Button", Box("140e18ee", "ff8a1e"));
            theme.SetStylebox("hover", "Button", Box("3a1c0cf2", "ffb040"));
            theme.SetStylebox("pressed", "Button", Box("ff8a1ef8", "fff2d0"));
            theme.SetStylebox("disabled", "Button", Box("17151bd0", "4a4650"));
            theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
            theme.SetFont("font", "Button", Heavy);
            theme.SetColor("font_color", "Button", Paper);
            theme.SetColor("font_hover_color", "Button", Colors.White);
            theme.SetColor("font_pressed_color", "Button", Ink);
            theme.SetColor("font_disabled_color", "Button", new Color("77707c"));
            var panel = Box("100b14ee", "ff8a1e", .04f);
            panel.ContentMarginTop = panel.ContentMarginBottom = 14;
            theme.SetStylebox("panel", "PanelContainer", panel);
            return theme;
        }
    }

    public static Button Button(string text, Action run, float width = 280, float height = 62)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(width, height), FocusMode = Control.FocusModeEnum.None, MouseFilter = Control.MouseFilterEnum.Pass };
        b.Pressed += () => { Audio.Play("ui"); run(); };
        return b;
    }

    /// Acts on touch-down instead of on release. Not for buttons inside scrolling lists.
    public static Button Quick(Button b) { b.ActionMode = BaseButton.ActionModeEnum.Press; return b; }

    public static Label Label(string text, int size = 24, Color? color = null, bool wrap = false)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Colors.White);
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, .9f));
        l.AddThemeConstantOverride("outline_size", size >= 30 ? 10 : 5);
        if (size >= 24) l.AddThemeFontOverride("font", Heavy);
        if (wrap) l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    public static VBoxContainer Column(params Control[] items) { var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 10); foreach (var i in items) v.AddChild(i); return v; }
    public static HBoxContainer Row(params Control[] items) { var h = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; h.AddThemeConstantOverride("separation", 10); foreach (var i in items) h.AddChild(i); return h; }
}
