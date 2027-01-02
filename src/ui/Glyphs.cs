using Godot;

/// The element emblems, shared by the battle HUD and the menus.
public static class Glyphs
{
    static void Diamond(CanvasItem on, Vector2 at, float r, Color c) => on.DrawColoredPolygon(new[] { at + new Vector2(0, -r), at + new Vector2(r, 0), at + new Vector2(0, r), at + new Vector2(-r, 0) }, c);

    static void Poly(CanvasItem on, Vector2 at, float s, Color c, params float[] xy)
    {
        var pts = new Vector2[xy.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = at + new Vector2(xy[i * 2], xy[i * 2 + 1]) * s;
        on.DrawColoredPolygon(pts, c);
    }

    /// Simple emblem per element, drawn at radius s.
    public static void Emblem(CanvasItem on, Element e, Vector2 at, float s, Color c)
    {
        float w = Mathf.Max(2, s * .16f);
        switch (e)
        {
            case Element.Fire: Poly(on, at, s, c, 0, -1, .28f, -.45f, .62f, -.55f, .72f, .25f, .42f, .82f, 0, .95f, -.45f, .8f, -.72f, .25f, -.55f, -.35f, -.25f, -.05f); break;
            case Element.Water: Poly(on, at, s, c, 0, -1, .38f, -.35f, .66f, .2f, .6f, .62f, .32f, .9f, 0, .97f, -.32f, .9f, -.6f, .62f, -.66f, .2f, -.38f, -.35f); break;
            case Element.Lightning: Poly(on, at, s, c, .25f, -1, -.55f, .12f, -.05f, .12f, -.28f, 1, .58f, -.18f, .06f, -.18f); break;
            case Element.Ice:
                for (int i = 0; i < 6; i++)
                {
                    var d = Vector2.Up.Rotated(i * Mathf.Pi / 3);
                    on.DrawLine(at, at + d * s, c, w);
                    on.DrawLine(at + d * s * .55f, at + d * s * .85f + d.Orthogonal() * s * .28f, c, w * .7f);
                    on.DrawLine(at + d * s * .55f, at + d * s * .85f - d.Orthogonal() * s * .28f, c, w * .7f);
                }
                break;
            case Element.Nature: Poly(on, at, s, c, .75f, -.85f, .8f, -.05f, .45f, .55f, -.2f, .7f, -.75f, .95f, -.6f, .4f, -.7f, -.1f, -.3f, -.6f, .2f, -.78f); break;
            case Element.Earth: Diamond(on, at, s, c); Diamond(on, at, s * .5f, c.Darkened(.45f)); break;
            case Element.Wind:
                on.DrawArc(at + new Vector2(-s * .1f, -s * .3f), s * .5f, -Mathf.Pi, Mathf.Pi * .5f, 20, c, w);
                on.DrawArc(at + new Vector2(s * .15f, s * .32f), s * .42f, -Mathf.Pi * .55f, Mathf.Pi, 20, c, w);
                on.DrawLine(at + new Vector2(-s, s * .2f), at + new Vector2(s * .3f, s * .2f), c, w);
                break;
            case Element.Light:
                on.DrawCircle(at, s * .42f, c);
                for (int i = 0; i < 8; i++) { var d = Vector2.Up.Rotated(i * Mathf.Pi / 4); on.DrawLine(at + d * s * .62f, at + d * s, c, w); }
                break;
            case Element.Darkness: on.DrawArc(at, s * .7f, Mathf.Pi * .28f, Mathf.Pi * 1.72f, 24, c, s * .36f); on.DrawCircle(at + new Vector2(s * .45f, 0), s * .16f, c); break;
            case Element.Metal:
                on.DrawArc(at, s * .55f, 0, Mathf.Tau, 24, c, s * .32f);
                for (int i = 0; i < 8; i++) { var d = Vector2.Up.Rotated(i * Mathf.Pi / 4); on.DrawLine(at + d * s * .66f, at + d * s, c, s * .26f); }
                break;
            default: on.DrawArc(at, s * .82f, 0, Mathf.Tau, 32, c, w); on.DrawCircle(at, s * .38f, c); on.DrawArc(at, s * .6f, -.6f, 1.6f, 12, c, w); break;
        }
    }
}
