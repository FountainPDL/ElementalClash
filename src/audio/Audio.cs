using System;
using System.Collections.Generic;
using Godot;

/// All sound is synthesised at startup, so the game ships no third-party audio.
public partial class Audio : Node
{
    public static Audio I;
    const int Rate = 22050;
    readonly Dictionary<string, AudioStreamWav> sounds = new();
    readonly Dictionary<string, ulong> last = new();
    readonly AudioStreamPlayer[] voices = new AudioStreamPlayer[10];
    AudioStreamPlayer music;
    string track = "";
    int next;
    readonly Random rng = new(7);

    public override void _Ready()
    {
        I = this;
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < voices.Length; i++) AddChild(voices[i] = new AudioStreamPlayer());
        AddChild(music = new AudioStreamPlayer());
        Make("swing", .12f, t => Noise() * Env(t, .12f) * .25f * MathF.Sin(t * 26));
        Make("hit", .14f, t => (Noise() * .5f + Sine(160 - t * 500, t)) * Env(t, .14f) * .6f);
        Make("heavy", .35f, t => (Noise() * .35f + Sine(90 - t * 120, t)) * Env(t, .35f) * .9f);
        Make("dodge", .18f, t => Noise() * MathF.Sin(t / .18f * MathF.PI) * .2f);
        Make("jump", .15f, t => Sine(300 + t * 900, t) * Env(t, .15f) * .3f);
        Make("skill", .4f, t => (Sine(420 + t * 700, t) + Sine(630 + t * 900, t) * .5f) * Env(t, .4f) * .35f);
        Make("burst", 1.1f, t => (Sine(60 + t * 40, t) + Noise() * .3f + Sine(220 + t * 300, t) * .4f) * MathF.Min(1, t * 6) * Env(t, 1.1f) * .7f);
        Make("awaken", .9f, t => (Sine(220, t) + Sine(277, t) + Sine(330 + t * 200, t)) * MathF.Sin(t / .9f * MathF.PI) * .25f);
        Make("warn", .22f, t => MathF.Sign(Sine(740, t)) * Env(t, .22f) * .16f);
        Make("react", .3f, t => (Sine(880, t) + Sine(1320, t) * .6f) * Env(t, .3f) * .3f);
        Make("switch", .2f, t => Sine(500 + MathF.Floor(t * 20) * 130, t) * Env(t, .2f) * .3f);
        Make("hurt", .2f, t => (Sine(130, t) + Noise() * .4f) * Env(t, .2f) * .5f);
        Make("ko", .5f, t => Sine(300 - t * 480, t) * Env(t, .5f) * .4f);
        Make("ui", .08f, t => Sine(900, t) * Env(t, .08f) * .25f);
        Loop("menu", 84, new[] { 0, -4, 3, -2 }, false);
        Loop("battle", 132, new[] { 0, 0, -4, -2 }, true);
        Loop("boss", 152, new[] { -5, -4, -5, -2 }, true);
    }

    float Noise() => (float)rng.NextDouble() * 2 - 1;
    static float Sine(float f, float t) => MathF.Sin(MathF.Tau * f * t);
    static float Env(float t, float len) => MathF.Pow(1 - t / len, 2);

    static AudioStreamWav Wav(float[] s)
    {
        var bytes = new byte[s.Length * 2];
        for (int i = 0; i < s.Length; i++)
        {
            short v = (short)(Math.Clamp(s[i], -1f, 1f) * 32000);
            bytes[i * 2] = (byte)v; bytes[i * 2 + 1] = (byte)(v >> 8);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = bytes };
    }

    void Make(string name, float len, Func<float, float> f)
    {
        var s = new float[(int)(len * Rate)];
        for (int i = 0; i < s.Length; i++) s[i] = f(i / (float)Rate);
        sounds[name] = Wav(s);
    }

    void Loop(string name, int bpm, int[] roots, bool drums)
    {
        float beat = 60f / bpm, bar = beat * 4;
        var s = new float[(int)(bar * roots.Length * Rate)];
        int[] arp = { 0, 7, 12, 15, 12, 7, 3, 7 };
        for (int i = 0; i < s.Length; i++)
        {
            float t = i / (float)Rate;
            int r = roots[(int)(t / bar) % roots.Length];
            float root = 110 * MathF.Pow(2, r / 12f);
            float eighth = t % (beat / 2);
            float note = root * 2 * MathF.Pow(2, arp[(int)(t / (beat / 2)) % arp.Length] / 12f);
            float v = Sine(root / 2, t) * .22f + (Sine(note, t) + .3f * Sine(note * 2, t)) * MathF.Exp(-eighth * 9) * .14f;
            v += (Sine(root, t) + Sine(root * 1.5f, t)) * .045f;
            if (drums)
            {
                float b = t % beat;
                v += Sine(55 + 60 * MathF.Exp(-b * 30), b) * MathF.Exp(-b * 12) * .4f;
                if ((int)(t / beat) % 2 == 1) v += Noise() * MathF.Exp(-b * 22) * .16f;
                v += Noise() * MathF.Exp(-eighth * 70) * .05f;
            }
            s[i] = v;
        }
        var w = Wav(s);
        w.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        w.LoopEnd = s.Length;
        sounds[name] = w;
    }

    public static void Play(string name, float pitch = 1f)
    {
        var a = I;
        if (a == null || Save.Data.Sfx <= 0) return;
        ulong now = Time.GetTicksMsec();
        if (a.last.TryGetValue(name, out var was) && now - was < 45) return; // stops combo noise walls
        a.last[name] = now;
        var v = a.voices[a.next = (a.next + 1) % a.voices.Length];
        v.Stream = a.sounds[name];
        v.PitchScale = pitch * (0.95f + GD.Randf() * 0.1f);
        v.VolumeDb = Mathf.LinearToDb(Save.Data.Sfx);
        v.Play();
    }

    public static void Music(string name)
    {
        var a = I;
        if (a == null) return;
        a.music.VolumeDb = Mathf.LinearToDb(Mathf.Max(0.0001f, Save.Data.Music));
        if (a.track == name && a.music.Playing) return;
        a.track = name;
        a.music.Stream = a.sounds[name];
        a.music.Play();
    }
}
