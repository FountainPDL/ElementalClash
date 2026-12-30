using System;
using Godot;

public static class Ui
{
    static Theme theme;

    static StyleBoxFlat Box(string bg, string border, int radius = 14) => new()
    {
        BgColor = new Color(bg), BorderColor = new Color(border), BorderWidthBottom = 2, BorderWidthTop = 2, BorderWidthLeft = 2, BorderWidthRight = 2,
        CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
        ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 10, ContentMarginBottom = 10,
    };

    public static Theme Theme
    {
        get
        {
            if (theme != null) return theme;
            theme = new Theme { DefaultFontSize = 24 };
            theme.SetStylebox("normal", "Button", Box("1c1240e0", "6a4ac8"));
            theme.SetStylebox("hover", "Button", Box("2a1a5ce8", "9a7cff"));
            theme.SetStylebox("pressed", "Button", Box("5a34c0f0", "ffd070"));
            theme.SetStylebox("disabled", "Button", Box("14101ec0", "34304a"));
            theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
            theme.SetStylebox("panel", "PanelContainer", Box("0e0a22ea", "4a3a8a", 18));
            return theme;
        }
    }

    public static Button Button(string text, Action run, float width = 280, float height = 62)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(width, height), FocusMode = Control.FocusModeEnum.None, MouseFilter = Control.MouseFilterEnum.Pass };
        b.Pressed += () => { Audio.Play("ui"); run(); };
        return b;
    }

    public static Label Label(string text, int size = 24, Color? color = null, bool wrap = false)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Colors.White);
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, .8f));
        l.AddThemeConstantOverride("outline_size", 6);
        if (wrap) l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    public static VBoxContainer Column(params Control[] items) { var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 10); foreach (var i in items) v.AddChild(i); return v; }
    public static HBoxContainer Row(params Control[] items) { var h = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; h.AddThemeConstantOverride("separation", 10); foreach (var i in items) h.AddChild(i); return h; }
}
