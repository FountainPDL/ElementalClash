using System.Collections.Generic;
using System.Text.Json;
using Godot;

public class SaveData
{
    public int Version { get; set; } = 2;
    public int Quality { get; set; } = 1;          // 0 low, 1 medium, 2 high
    public float Sfx { get; set; } = 0.8f;
    public float Music { get; set; } = 0.5f;
    public bool Shake { get; set; } = true;
    public bool Flash { get; set; } = true;
    public bool Cinematics { get; set; } = true;
    public bool AutoCamera { get; set; } = true;
    public bool LeftHanded { get; set; }
    public float CamDistance { get; set; } = 9.5f;
    public float CamHeight { get; set; } = 5.5f;
    public float Sensitivity { get; set; } = 1f;
    public float ButtonScale { get; set; } = 1f;
    public float ButtonOpacity { get; set; } = 0.5f;
    public Dictionary<string, float[]> Layout { get; set; } = new();
    public int[] Team { get; set; } = { 0, 1, 2 };
    public int Arena { get; set; }
    public int[] Xp { get; set; } = new int[Fighters.All.Length];
    public int BestWave { get; set; }
    public int ArcadeCleared { get; set; }
    public int BossRushCleared { get; set; }
    public int[] TrialStars { get; set; } = new int[12];
    public float[] BestTimes { get; set; } = new float[2];
    public int CupsWon { get; set; }
    public int Difficulty { get; set; }            // 0 easy, 1 normal, 2 hard
    public bool TutorialDone { get; set; }
    public int Wins { get; set; }
    public int DuelWins { get; set; }
    public int BestCombo { get; set; }
    public bool Duel { get; set; }
    public int DuelFighter { get; set; }
    public int FreeRule { get; set; }
}

public static class Save
{
    const string Path = "user://save.json";
    public static SaveData Data = new();

    public static void Load()
    {
        if (!FileAccess.FileExists(Path)) return;
        try
        {
            using var f = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
            var text = f.GetAsText();
            var d = JsonSerializer.Deserialize<SaveData>(text);
            if (d != null && !text.Contains("\"Version\"")) d.Version = 1;
            if (d == null || d.Xp == null || d.Team?.Length != 3) return;
            // Saves from before a roster change keep their progress.
            var xp = d.Xp;
            System.Array.Resize(ref xp, Fighters.All.Length);
            d.Xp = xp;
            d.Layout ??= new();
            var stars = d.TrialStars ?? new int[12];
            System.Array.Resize(ref stars, 12);
            d.TrialStars = stars;
            var times = d.BestTimes ?? new float[2];
            System.Array.Resize(ref times, 2);
            d.BestTimes = times;
            // Every mode was too hard before version 2, so older saves start again on Easy.
            if (d.Version < 2) { d.Difficulty = 0; d.Version = 2; }
            d.Difficulty = Mathf.Clamp(d.Difficulty, 0, 2);
            Data = d;
        }
        catch (System.Exception e) { GD.PushWarning("Save unreadable: " + e.Message); }
    }

    public static void Write()
    {
        try
        {
            using var f = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
            f?.StoreString(JsonSerializer.Serialize(Data));
        }
        catch (System.Exception e) { GD.PushWarning("Save failed: " + e.Message); }
    }

    public static int Level(int fighter) => Mathf.Min(20, 1 + (int)Mathf.Sqrt(Data.Xp[fighter] / 120f));
}

/// How forgiving the game is, by the difficulty setting.
public static class Balance
{
    static float Pick(float easy, float normal, float hard) => new[] { easy, normal, hard }[Save.Data.Difficulty];
    public static readonly string[] Names = { "EASY", "NORMAL", "HARD" };
    /// Damage your fighters take.
    public static float Incoming => Pick(.4f, .65f, 1f);
    /// Health of enemies and rivals.
    public static float FoeHealth => Pick(.65f, .85f, 1f);
    /// How long an enemy's warning lasts before the blow lands.
    public static float Windup => Pick(1.4f, 1.2f, 1f);
    /// How long an enemy waits between attacks.
    public static float Rest => Pick(1.8f, 1.35f, 1f);
    public static float TimeLimit => Pick(1.4f, 1.2f, 1f);
    public static float WaveHeal => Pick(35, 22, 12);
}
