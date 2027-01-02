using Godot;

public enum Element { Fire, Water, Lightning, Ice, Nature, Earth, Wind, Light, Darkness, Metal, Void }
/// One authored hit: timing, shape and impact. Arc is the minimum dot product with facing (-1 = all around).
public record Hit(Swing Swing, float Damage, float Reach, float Arc, float Startup, float Recover,
    float Lunge = 2f, float Knock = 3f, float Launch = 0f, float Poise = 10f);

public record FighterDef(Element Element, string Name, string Title, string Hex, string TrimHex, float Hp, float Speed,
    float Bulk, float Height, Hit[] Combo, Hit Charged, string Skill, float SkillCd,
    string Burst, string Assist, string Awaken, float AwakenSpeed, float AwakenDamage, float AwakenArmor)
{
    public Color Color => new(Hex);
    public Color Trim => new(TrimHex);
}

public static class Fighters
{
    static Hit H(Swing s, float d, float r, float a, float st, float rc, float lunge = 2, float knock = 3, float launch = 0, float poise = 10)
        => new(s, d, r, a, st, rc, lunge, knock, launch, poise);

    public static readonly FighterDef[] All =
    {
        new(Element.Fire, "Kael", "Flame Sovereign", "ff4a1c", "3a1410", 105, 7.4f, 1.0f, 1.0f,
            new[] { H(Swing.Right, 11, 2.3f, .3f, .08f, .13f, 4), H(Swing.Left, 11, 2.3f, .3f, .07f, .13f, 4), H(Swing.Kick, 14, 2.6f, .2f, .1f, .16f, 4), H(Swing.Overhead, 26, 2.8f, 0, .16f, .3f, 6, 9, 0, 30) },
            H(Swing.Thrust, 42, 3.4f, .2f, .12f, .35f, 14, 12, 3, 50), "Flame Rush", 6, "Caldera Eruption", "Cinder Strike", "Inferno Heart", 1.15f, 1.35f, 0),
        new(Element.Water, "Nerisse", "Aqua Dancer", "2a8cff", "0c2c5c", 100, 7.2f, 0.9f, 1.0f,
            new[] { H(Swing.Thrust, 10, 3.2f, .6f, .08f, .14f), H(Swing.Right, 10, 3.0f, -.1f, .09f, .15f), H(Swing.Spin, 22, 3.1f, -1, .15f, .28f, 2, 6, 0, 22) },
            H(Swing.Thrust, 34, 4.6f, .7f, .14f, .32f, 6, 10, 0, 35), "Undertow Wave", 7, "Abyssal Tsunami", "Healing Rain", "Moon Tide", 1.15f, 1.2f, .2f),
        new(Element.Lightning, "Tavi", "Thunder Reaper", "ffd21e", "3b2f08", 90, 9.0f, 0.85f, 0.96f,
            new[] { H(Swing.Right, 7, 2.2f, .3f, .05f, .08f, 5), H(Swing.Left, 7, 2.2f, .3f, .04f, .08f, 5), H(Swing.Right, 7, 2.2f, .3f, .04f, .08f, 5), H(Swing.Left, 7, 2.2f, .3f, .04f, .08f, 5), H(Swing.Spin, 18, 2.6f, -1, .08f, .25f, 6, 7, 0, 20) },
            H(Swing.Thrust, 30, 3.0f, .3f, .06f, .25f, 22, 8, 0, 30), "Volt Step", 5, "Thousand Bolts", "Chain Shock", "Stormform", 1.4f, 1.2f, 0),
        new(Element.Ice, "Sorin", "Frost Sentinel", "7fd0ff", "26485e", 100, 6.6f, 0.95f, 1.04f,
            new[] { H(Swing.Thrust, 12, 3.4f, .65f, .1f, .16f), H(Swing.Thrust, 12, 3.4f, .65f, .08f, .16f), H(Swing.Overhead, 24, 3.2f, .3f, .18f, .3f, 2, 6, 0, 30) },
            H(Swing.Spin, 36, 3.8f, -1, .2f, .35f, 0, 8, 0, 45), "Crystal Volley", 7, "Glacial Throne", "Frost Ward", "Crystalline Mantle", 1.05f, 1.25f, .35f),
        new(Element.Nature, "Wren", "Verdant Guardian", "4fe04a", "17401f", 110, 7.0f, 0.92f, 0.98f,
            new[] { H(Swing.Right, 10, 2.9f, .1f, .09f, .15f), H(Swing.Left, 10, 2.9f, .1f, .08f, .15f), H(Swing.Spin, 22, 3.0f, -1, .16f, .3f, 1, 5, 0, 24) },
            H(Swing.Overhead, 32, 3.6f, .1f, .2f, .35f, 0, 4, 9, 35), "Root Snare", 8, "World Bloom", "Verdant Gift", "Living Terrain", 1.1f, 1.25f, .25f),
        new(Element.Earth, "Brann", "Terra Colossus", "e0a040", "3f2a14", 140, 5.6f, 1.45f, 1.08f,
            new[] { H(Swing.Right, 20, 2.9f, 0, .18f, .24f, 2, 6, 0, 30), H(Swing.Left, 20, 2.9f, 0, .16f, .24f, 2, 6, 0, 30), H(Swing.Overhead, 38, 3.4f, -1, .28f, .42f, 1, 8, 7, 60) },
            H(Swing.Overhead, 60, 4.4f, -1, .3f, .5f, 0, 10, 11, 90), "Seismic Pillar", 8, "Mountain Fall", "Stone Bulwark", "Colossus", 0.95f, 1.45f, .5f),
        new(Element.Wind, "Aeri", "Sky Dancer", "d8ecff", "3a4a70", 90, 8.6f, 0.82f, 0.98f,
            new[] { H(Swing.Right, 8, 2.8f, -.1f, .06f, .1f, 3), H(Swing.Left, 8, 2.8f, -.1f, .05f, .1f, 3), H(Swing.Spin, 10, 3.0f, -1, .07f, .12f, 3), H(Swing.Kick, 17, 2.8f, .1f, .1f, .22f, 3, 2, 11, 25) },
            H(Swing.Spin, 28, 3.8f, -1, .14f, .3f, 0, 2, 13, 35), "Vortex", 7, "Tempest Crown", "Updraft", "Skybound", 1.3f, 1.2f, 0),
        new(Element.Light, "Sola", "Radiant Blade", "ffe98a", "5a4a1c", 105, 7.5f, 0.95f, 1.02f,
            new[] { H(Swing.Right, 12, 2.9f, .2f, .08f, .13f, 3), H(Swing.Left, 12, 2.9f, .2f, .07f, .13f, 3), H(Swing.Thrust, 25, 3.8f, .7f, .13f, .28f, 9, 8, 0, 26) },
            H(Swing.Overhead, 40, 3.8f, .1f, .18f, .34f, 4, 10, 0, 45), "Radiant Beam", 7, "Solar Verdict", "Blinding Flash", "Seraph Dawn", 1.2f, 1.3f, .15f),
        new(Element.Darkness, "Nyx", "Shade Trickster", "9b45ff", "1d0b33", 95, 7.8f, 0.88f, 1.0f,
            new[] { H(Swing.Right, 13, 3.1f, -.2f, .11f, .14f), H(Swing.Left, 13, 3.1f, -.2f, .1f, .14f), H(Swing.Spin, 26, 3.4f, -1, .17f, .3f, 2, 4, 0, 28) },
            H(Swing.Spin, 38, 3.9f, -1, .2f, .35f, 3, -9, 0, 40), "Void Snare", 7, "Eclipse Maw", "Shadow Bind", "Void Shape", 1.25f, 1.3f, 0),
        new(Element.Metal, "Ferro", "Iron Vanguard", "aab8d0", "2c333d", 135, 5.8f, 1.35f, 1.06f,
            new[] { H(Swing.Right, 18, 3.1f, 0, .17f, .22f, 2, 5, 0, 35), H(Swing.Overhead, 22, 3.0f, .3f, .17f, .24f, 2, 5, 0, 40), H(Swing.Spin, 34, 3.4f, -1, .24f, .4f, 1, 9, 0, 55) },
            H(Swing.Overhead, 55, 3.8f, .2f, .28f, .45f, 5, 12, 6, 100), "Magnet Pull", 8, "Iron Judgment", "Gear Guard", "War Engine", 1.0f, 1.35f, .55f),
        new(Element.Void, "Zeph", "Hollow Oracle", "e040ff", "1a0830", 92, 7.6f, 0.9f, 1.0f,
            new[] { H(Swing.Right, 11, 3.0f, -.1f, .09f, .13f), H(Swing.Left, 11, 3.0f, -.1f, .08f, .13f), H(Swing.Thrust, 13, 3.6f, .6f, .1f, .16f), H(Swing.Spin, 24, 3.3f, -1, .15f, .3f, 1, -6, 0, 26) },
            H(Swing.Overhead, 40, 4.2f, -1, .24f, .36f, 0, -10, 0, 45), "Singularity", 8, "Event Horizon", "Gravity Well", "Hollow Crown", 1.2f, 1.35f, .1f),
    };

    public static FighterDef Of(Element e) => All[(int)e];

    /// One or two lines for the character screen, in roster order.
    public static readonly string[] Bios =
    {
        "Fights from the front and burns whatever stands still. Quick strings that end in a heavy blast.",
        "Keeps foes at ring's length, pulls them where she wants them and mends her team with rain.",
        "The fastest of them all. Many small strikes, then gone before the answer arrives.",
        "Patient and exact. Long thrusts, crystal volleys and a ward that holds the line.",
        "Roots the field and grows it against you. Reaches far and keeps allies standing.",
        "Slow to start and very hard to stop. Every blow staggers, and the ground joins in.",
        "Never stays on the floor for long. Gathers foes, lifts them and follows them up.",
        "A precise blade with a long lunge, radiant beams and a flash that blinds.",
        "Wide scythe arcs, snares and late strikes from angles nobody is watching.",
        "Armour first. Heavy, guard-breaking swings and a magnet that drags prey into them.",
        "Bends the space around the orb, drawing enemies in before it bursts.",
    };
}

public static class Reactions
{
    /// Damage multiplier and name when element b lands on a target marked with a.
    public static (float mult, string name) React(Element a, Element b)
    {
        bool P(Element x, Element y) => (a == x && b == y) || (a == y && b == x);
        if (a == b) return (1f, "");
        if (P(Element.Fire, Element.Nature)) return (1.6f, "WILDFIRE");
        if (P(Element.Fire, Element.Ice)) return (1.7f, "STEAMBURST");
        if (P(Element.Water, Element.Lightning)) return (1.6f, "CONDUCT");
        if (P(Element.Water, Element.Ice)) return (1.3f, "DEEP FREEZE");
        if (P(Element.Water, Element.Nature)) return (1.3f, "OVERGROWTH");
        if (P(Element.Fire, Element.Earth)) return (1.5f, "MAGMA BREAK");
        if (P(Element.Earth, Element.Metal)) return (1.5f, "SHRAPNEL");
        if (P(Element.Lightning, Element.Metal)) return (1.5f, "MAGNETIZE");
        if (P(Element.Light, Element.Darkness)) return (2f, "ECLIPSE");
        if (P(Element.Void, Element.Light)) return (2f, "ANNIHILATION");
        if (a == Element.Void || b == Element.Void) return (1.35f, "UNRAVEL");
        if (a == Element.Wind || b == Element.Wind) return (1.25f, "SCATTER");
        return (1f, "");
    }

    /// Projectile clash weight. Earth and Metal are dense; opposites are resolved by React.
    public static float Weight(Element e) => e is Element.Earth or Element.Metal ? 2f : e is Element.Wind or Element.Lightning ? 0.8f : 1f;
}
