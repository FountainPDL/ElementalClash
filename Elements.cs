using Godot;

public enum Element { Fire, Ice, Lightning, Nature, Water, Earth, Wind, Light, Darkness, Metal }

public record FighterData(Element Element, Color Color, float Speed, float Damage, float Reach, float SkillRadius);

public static class Elements
{
    public static readonly FighterData[] Roster =
    {
        new(Element.Fire, new Color("ff4a1c"), 7f, 14, 2.4f, 4f),
        new(Element.Water, new Color("1e90ff"), 7f, 11, 2.8f, 5f),
        new(Element.Lightning, new Color("ffd21e"), 9f, 10, 2.2f, 3.5f),
        new(Element.Ice, new Color("9be8ff"), 6.5f, 12, 2.6f, 4.5f),
        new(Element.Nature, new Color("3ccf4e"), 7f, 11, 2.8f, 5f),
        new(Element.Earth, new Color("b07a30"), 5.5f, 18, 2.6f, 4f),
        new(Element.Wind, new Color("7fffd4"), 8.5f, 9, 2.6f, 6f),
        new(Element.Light, new Color("fff3b0"), 7.5f, 12, 3f, 4f),
        new(Element.Darkness, new Color("8a2be2"), 7.5f, 13, 2.5f, 4.5f),
        new(Element.Metal, new Color("b8c0cc"), 5.5f, 17, 2.4f, 3.5f),
    };

    // Returns a damage multiplier and reaction name for a second element hitting a marked target.
    public static (float, string) React(Element a, Element b)
    {
        bool Pair(Element x, Element y) => (a == x && b == y) || (a == y && b == x);
        if (Pair(Element.Fire, Element.Nature)) return (1.8f, "WILDFIRE");
        if (Pair(Element.Fire, Element.Ice)) return (1.7f, "STEAMBURST");
        if (Pair(Element.Water, Element.Lightning)) return (1.8f, "CONDUCT");
        if (Pair(Element.Water, Element.Ice)) return (1.4f, "DEEP FREEZE");
        if (Pair(Element.Earth, Element.Metal)) return (1.5f, "SHRAPNEL");
        if (Pair(Element.Light, Element.Darkness)) return (2f, "ECLIPSE");
        if (a != b && (a == Element.Wind || b == Element.Wind)) return (1.3f, "SCATTER");
        return (1f, "");
    }
}
