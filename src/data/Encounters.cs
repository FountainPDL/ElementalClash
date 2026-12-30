using System.Collections.Generic;

public enum Mode { Training, Arcade, Survival, BossRush }
public enum Foe { Elementless, Caster, Bulwark, Flanker, Warden, Wisp, Elite, Clone, Titan, Catalyst, Dummy }

/// Story-ready records: a campaign can be a list of Encounters with its own dialogue and arena.
public record Line(string Speaker, string Text);
public record Encounter(string Title, int Arena, Foe[][] Waves, Line[] Intro);

public static class Encounters
{
    static Line L(string s, string t) => new(s, t);
    static Foe[] W(params Foe[] f) => f;
    const Foe E = Foe.Elementless, C = Foe.Caster, B = Foe.Bulwark, F = Foe.Flanker, Wd = Foe.Warden, Wi = Foe.Wisp, El = Foe.Elite;

    public static readonly Encounter[] Arcade =
    {
        new("The Elementless", 7, new[] { W(E, E, E), W(E, E, E, E, C) }, new[] { L("Announcer", "Hollow ones at the sanctuary gate. Break them.") }),
        new("Drowned Watch", 1, new[] { W(E, E, C, C), W(B, E, E, Wi) }, new[] { L("Announcer", "Shields break to charged attacks.") }),
        new("Ambush in the Dunes", 2, new[] { W(F, F, E, E), W(F, F, F, C, C) }, new[] { L("Announcer", "Flankers circle before they lunge.") }),
        new("Mirror of Shade", 8, new[] { W(Wd, E, E, E), W(Foe.Clone) }, new[] { L("Announcer", "A corrupted echo of your own power approaches.") }),
        new("Keeper of Elements", 0, new[] { W(Foe.Titan) }, new[] { L("Ancient Titan", "Small flames. Prove you can move a mountain.") }),
        new("Iron Gauntlet", 9, new[] { W(El, B, C, C), W(El, El, Wi, Wi, Wd) }, new[] { L("Announcer", "The foundry wakes its finest.") }),
        new("Twin Echoes", 13, new[] { W(Foe.Clone, Foe.Clone) }, new[] { L("Announcer", "Two echoes. Use your reserves.") }),
        new("The Catalyst", 14, new[] { W(Foe.Catalyst) }, new[] { L("The Catalyst", "Ten elements. One will. Mine.") }),
    };

    public static readonly Encounter[] BossRush =
    {
        new("Ancient Titan", 0, new[] { W(Foe.Titan) }, new[] { L("Ancient Titan", "Stand, and be measured.") }),
        new("Corrupted Trio", 13, new[] { W(Foe.Clone), W(Foe.Clone, Foe.Clone) }, new[] { L("Announcer", "The echoes return.") }),
        new("The Catalyst", 14, new[] { W(Foe.Catalyst) }, new[] { L("The Catalyst", "Again? Good.") }),
    };

    public static Foe[] Survival(int wave, System.Random r)
    {
        if (wave % 10 == 0) return W(wave % 20 == 0 ? Foe.Catalyst : Foe.Titan);
        if (wave % 5 == 0) return W(Foe.Clone, E, E);
        var pool = new List<Foe> { E, E };
        if (wave >= 2) pool.Add(C);
        if (wave >= 3) pool.Add(F);
        if (wave >= 4) pool.Add(B);
        if (wave >= 6) { pool.Add(Wi); pool.Add(Wd); }
        if (wave >= 8) pool.Add(El);
        var list = new Foe[System.Math.Min(2 + wave / 2 + 1, 8)];
        for (int i = 0; i < list.Length; i++) list[i] = pool[r.Next(pool.Count)];
        return list;
    }
}
