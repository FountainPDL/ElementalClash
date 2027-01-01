using System.Collections.Generic;
using System.Text.Json;
using Godot;

public class SaveData
{
    public int Version { get; set; } = 1;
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
    public int Difficulty { get; set; } = 1;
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
            var d = JsonSerializer.Deserialize<SaveData>(f.GetAsText());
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
