using System.Collections.Generic;
using Godot;

/// Plays the game's original audio (rendered by tools/audio/make_audio.py into art/audio).
public partial class Audio : Node
{
    public static Audio I;
    readonly Dictionary<string, List<AudioStream>> sounds = new();
    readonly Dictionary<string, AudioStreamOggVorbis> tracks = new();
    readonly Dictionary<string, ulong> last = new();
    readonly AudioStreamPlayer[] voices = new AudioStreamPlayer[16];
    AudioStreamPlayer music, fading;
    string track = "";
    int next;
    float fade = 1;

    static readonly string[] Names =
    {
        "swing", "hit", "heavy", "dodge", "jump", "block", "parry", "break", "skill", "burst", "awaken", "warn", "react", "switch", "hurt", "ko", "ui",
        "skill_fire", "skill_water", "skill_lightning", "skill_ice", "skill_nature", "skill_earth", "skill_wind", "skill_light",
        "skill_darkness", "skill_metal", "skill_void",
    };

    public override void _Ready()
    {
        I = this;
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < voices.Length; i++) AddChild(voices[i] = new AudioStreamPlayer());
        AddChild(music = new AudioStreamPlayer());
        AddChild(fading = new AudioStreamPlayer());
        foreach (var name in Names)
        {
            var list = new List<AudioStream>();
            // Some effects have numbered variants so repeated hits never sound identical.
            for (int i = 1; ResourceLoader.Exists($"res://art/audio/{name}{i}.ogg"); i++) list.Add(GD.Load<AudioStream>($"res://art/audio/{name}{i}.ogg"));
            if (list.Count == 0) list.Add(GD.Load<AudioStream>($"res://art/audio/{name}.ogg"));
            sounds[name] = list;
        }
        foreach (var name in new[] { "menu", "battle", "boss" })
        {
            var s = GD.Load<AudioStreamOggVorbis>($"res://art/audio/music_{name}.ogg");
            s.Loop = true;
            tracks[name] = s;
        }
    }

    public override void _Process(double delta)
    {
        if (fade >= 1) return;
        fade = Mathf.Min(1, fade + (float)(delta / System.Math.Max(.05, Engine.TimeScale)) / 1.2f);
        float vol = Mathf.Max(.0001f, Save.Data.Music);
        music.VolumeDb = Mathf.LinearToDb(vol * fade);
        fading.VolumeDb = Mathf.LinearToDb(Mathf.Max(.0001f, vol * (1 - fade)));
        if (fade >= 1) fading.Stop();
    }

    public static void Play(string name, float pitch = 1f)
    {
        var a = I;
        if (a == null || Save.Data.Sfx <= 0 || !a.sounds.TryGetValue(name, out var list)) return;
        ulong now = Time.GetTicksMsec();
        if (a.last.TryGetValue(name, out var was) && now - was < 45) return; // stops combo noise walls
        a.last[name] = now;
        var v = a.voices[a.next = (a.next + 1) % a.voices.Length];
        v.Stream = list[GD.RandRange(0, list.Count - 1)];
        v.PitchScale = pitch * (0.95f + GD.Randf() * 0.1f);
        v.VolumeDb = Mathf.LinearToDb(Save.Data.Sfx) - (name is "swing" or "jump" or "ui" ? 5 : 0);
        v.Play();
    }

    /// Cross-fades to another loop.
    public static void Music(string name)
    {
        var a = I;
        if (a == null) return;
        if (a.track == name && a.music.Playing) { a.music.VolumeDb = Mathf.LinearToDb(Mathf.Max(.0001f, Save.Data.Music)); return; }
        a.track = name;
        (a.music, a.fading) = (a.fading, a.music);
        a.music.Stream = a.tracks[name];
        a.music.VolumeDb = -60;
        a.music.Play();
        a.fade = 0;
    }
}
