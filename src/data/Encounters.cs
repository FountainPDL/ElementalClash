using System.Collections.Generic;

public enum Mode { Training, Arcade, Survival, BossRush, Versus, Tournament, Trial, Domain, TimeAttack }
public enum Foe { Elementless, Caster, Bulwark, Flanker, Warden, Wisp, Elite, Clone, Titan, Catalyst, Dummy }

/// Story-ready records: a campaign can be a list of Encounters with its own dialogue and arena.
public record Line(string Speaker, string Text);
public record Encounter(string Title, int Arena, Foe[][] Waves, Line[] Intro)
{
    /// Fighters that the Clone entries in Waves stand for, in order; empty means random echoes.
    public int[] Rivals { get; init; }
    /// When set, every foe takes this element.
    public Element? Element { get; init; }
    public float Power { get; init; } = 1;
    public float TimeLimit { get; init; }
    public int Floor { get; init; }
    /// Versus only: your fighters, the health rule for both sides and how well the rival plays (0-2).
    public int[] Own { get; init; }
    public HealthRule Rule { get; init; }
    public int Skill { get; init; } = 1;
    /// The training yard with step-by-step instructions.
    public bool Lesson { get; init; }
    public bool Duel => Own is { Length: 1 };
}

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

    // ---------- generated modes ----------
    static Line[] Say(string text) => new[] { L("Announcer", text) };
    static Foe[][] Rounds(params int[] sizes) => System.Array.ConvertAll(sizes, n => { var w = new Foe[n]; System.Array.Fill(w, Foe.Clone); return w; });
    static string Name(int fighter) => Fighters.All[fighter].Name;

    /// A match against computer-controlled fighters: one on one, or a team against a team.
    public static Encounter Versus(int[] own, int[] rivals, int arena, int skill, HealthRule rule) =>
        new("Free Battle", arena, System.Array.Empty<Foe[]>(), Say($"Your challenger: {Name(rivals[0])}.")) { Own = own, Rivals = rivals, Skill = skill, Rule = rule };

    public static Encounter Tutorial() =>
        new("Tutorial", 0, System.Array.Empty<Foe[]>(), Say("Learn the moves one at a time.")) { Own = new[] { 0, 1, 2 }, Lesson = true };

    public static readonly string[] CupRounds = { "Quarter-final", "Semi-final", "Final" };

    /// Each round's opponent plays better. The team cup shares one bar per side.
    public static Encounter Tournament(int round, System.Random r, int[] own)
    {
        var rivals = new int[own.Length];
        var pool = new List<int>();
        for (int i = 0; i < Fighters.All.Length; i++) pool.Add(i);
        for (int i = 0; i < rivals.Length; i++) { int k = r.Next(pool.Count); rivals[i] = pool[k]; pool.RemoveAt(k); }
        return new(CupRounds[round], r.Next(Arenas.All.Length), System.Array.Empty<Foe[]>(), Say($"{CupRounds[round]}. {Name(rivals[0])} steps forward."))
            { Own = own, Rivals = rivals, Skill = Godot.Mathf.Min(2, Save.Data.Difficulty + (round == 2 ? 1 : 0)), Floor = round, Rule = own.Length == 1 ? HealthRule.Separate : HealthRule.Shared };
    }

    public const int Floors = 12;

    public static Encounter Trial(int floor)
    {
        var r = new System.Random(1000 + floor);
        var waves = new Foe[floor % 4 == 3 ? 3 : 2][];
        for (int i = 0; i < waves.Length; i++) waves[i] = Survival(2 + floor + i, r);
        if (floor % 4 == 3) waves[2] = W(floor == 11 ? Foe.Catalyst : floor == 7 ? Foe.Titan : Foe.Clone);
        return new($"Floor {floor + 1}", (floor * 5 + 2) % Arenas.All.Length, waves, Say("Beat the floor before the clock runs out.")) { Floor = floor, Power = .75f + floor * .06f, TimeLimit = 100 + floor * 8 };
    }

    public static Encounter Domain(Element element, int arena)
    {
        var r = new System.Random((int)element);
        return new($"{element} Domain", arena, new[] { Survival(3, r), Survival(6, r), W(El, Foe.Clone) }, Say($"Everything here is {element}. Answer it with another element."))
            { Element = element, Rivals = new[] { (int)element } };
    }

    public static readonly Encounter[] Timed =
    {
        new("Titan Sprint", 0, new[] { W(Foe.Titan) }, Say("The clock is running.")),
        new("Catalyst Sprint", 14, new[] { W(Foe.Catalyst) }, Say("The clock is running.")),
    };
}
