"""Renders the game's original music and sound effects to art/audio/*.ogg.

Everything is synthesised here (no samples), so the audio is ours to ship.
    python3 tools/audio/make_audio.py
"""
import os, subprocess, wave
import numpy as np

SR = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "..", "art", "audio")
rng = np.random.default_rng(11)


# ---------- building blocks ----------
def t(n): return np.arange(n) / SR
def hz(midi): return 440 * 2 ** ((midi - 69) / 12)
def noise(n): return rng.uniform(-1, 1, n)

def filt(x, lo=None, hi=None, soft=0.25):
    """Smooth FFT band filter: keeps lo..hi Hz."""
    n = len(x)
    f = np.fft.rfftfreq(n, 1 / SR)
    g = np.ones_like(f)
    if lo: g *= 1 / (1 + (lo / np.maximum(f, 1)) ** 4)
    if hi: g *= 1 / (1 + (f / hi) ** 4)
    return np.fft.irfft(np.fft.rfft(x) * g, n)

def env(n, a, r, hold=None):
    """Attack / release envelope in seconds."""
    x = t(n)
    total = n / SR
    return np.clip(x / max(a, 1e-4), 0, 1) * np.clip((total - x) / max(r, 1e-4), 0, 1)

def decay(n, k): return np.exp(-t(n) * k)

def sweep(f0, f1, n, curve=1.0):
    f = f0 + (f1 - f0) * (t(n) / (n / SR)) ** curve
    return np.sin(2 * np.pi * np.cumsum(f) / SR)

def saw(freq, n, detune=(0,), vib=0.0, rate=5.2):
    """Band-limited-ish saw ensemble built from harmonics."""
    x = t(n)
    out = np.zeros(n)
    for d in detune:
        f = freq * 2 ** (d / 1200)
        ph = 2 * np.pi * f * x + rng.uniform(0, 6.28)
        if vib: ph = ph + vib * f / rate * np.sin(2 * np.pi * rate * x + rng.uniform(0, 6.28))
        k = 1
        while k <= 24 and f * k < 9000:
            out += np.sin(ph * k) / k
            k += 1
    return out / len(detune)

# ---------- orchestra ----------
def strings(m, dur, bright=3200):
    n = int(SR * dur)
    return filt(saw(hz(m), n, (-11, -4, 3, 9), vib=.012), 140, bright) * env(n, min(.12, dur / 3), min(.25, dur / 2)) * .5

def spiccato(m, dur=.16):
    n = int(SR * dur)
    return filt(saw(hz(m), n, (-7, 6)), 180, 3800) * env(n, .006, .04) * decay(n, 14) * .9

def brass(m, dur):
    n = int(SR * dur)
    raw = saw(hz(m), n, (-6, 0, 7), vib=.006)
    # Brass opens up as it swells.
    dark, lit = filt(raw, 90, 900), filt(raw, 90, 4200)
    k = np.clip(t(n) / .18, 0, 1)
    return np.tanh((dark * (1 - k) + lit * k) * 1.6) * env(n, .045, min(.2, dur / 2)) * .55

def choir(m, dur):
    n = int(SR * dur)
    raw = saw(hz(m), n, (-13, -5, 4, 12), vib=.018, rate=4.6)
    voice = filt(raw, 600, 1000) * 1.3 + filt(raw, 1000, 1400) * .8 + filt(raw, 2400, 3000) * .35 + filt(raw, None, 450) * .5
    return voice * env(n, min(.35, dur / 3), min(.5, dur / 2)) * .75

def horn(m, dur):
    n = int(SR * dur)
    x = t(n)
    f = hz(m) * (1 + .004 * np.sin(2 * np.pi * 5 * x))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + .5 * np.sin(2 * ph) + .25 * np.sin(3 * ph) + .1 * np.sin(4 * ph)) * env(n, .08, min(.3, dur / 2)) * .4

def bell(m, dur=1.6):
    n = int(SR * dur)
    f = hz(m)
    x = t(n)
    return sum(a * np.sin(2 * np.pi * f * r * x) * np.exp(-x * d) for r, a, d in ((1, 1, 3), (2.76, .5, 5), (5.4, .25, 8), (8.9, .12, 12))) * .25

def bass(m, dur):
    n = int(SR * dur)
    x = t(n)
    f = hz(m)
    return (np.sin(2 * np.pi * f * x) + .35 * filt(saw(f, n), None, 500)) * env(n, .01, min(.08, dur / 3)) * .6

def taiko(power=1.0, pitch=62):
    n = int(SR * .9)
    body = sweep(pitch * 2.1, pitch * .8, n, .25) * decay(n, 5.5)
    skin = filt(noise(n), 80, 900) * decay(n, 22) * .7
    return np.tanh((body + skin) * 1.8 * power) * .85

def snare():
    n = int(SR * .3)
    return (filt(noise(n), 900, 7000) * decay(n, 18) * .7 + sweep(240, 170, n) * decay(n, 24) * .5)

def hat(open_=False):
    n = int(SR * (.25 if open_ else .07))
    return filt(noise(n), 7000, None) * decay(n, 12 if open_ else 60) * .28

def crash(dur=2.6):
    n = int(SR * dur)
    return filt(noise(n), 3000, 12000) * decay(n, 1.8) * env(n, .004, .4) * .4

def riser(dur):
    n = int(SR * dur)
    k = (t(n) / dur) ** 2
    return (filt(noise(n), 1500, 9000) * .5 + sweep(110, 880, n, 2) * .2) * k * env(n, .01, .03)

def reverb_ir(dur=2.2, decay_k=2.6, bright=5000):
    n = int(SR * dur)
    return filt(noise(n), 120, bright) * np.exp(-t(n) * decay_k * 1.4) * env(n, .012, .2) * .035

def convolve(x, ir):
    n = len(x) + len(ir)
    size = 1 << int(np.ceil(np.log2(n)))
    return np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(ir, size), size)[:n]


class Mix:
    """Stereo timeline whose tails wrap round, so loops are seamless."""
    def __init__(self, seconds):
        self.n = int(SR * seconds)
        self.dry = np.zeros((2, self.n))
        self.send = np.zeros((2, self.n))

    def add(self, at, sig, gain=1.0, pan=0.0, rev=.25):
        i = int(at * SR) % self.n
        g = np.array([np.sqrt((1 - pan) / 2), np.sqrt((1 + pan) / 2)]) * gain * 1.41
        idx = (i + np.arange(len(sig))) % self.n
        for c in range(2):
            np.add.at(self.dry[c], idx, sig * g[c])
            np.add.at(self.send[c], idx, sig * g[c] * rev)

    def render(self, ir_len=2.4):
        out = self.dry.copy()
        for c in range(2):
            wet = convolve(self.send[c], reverb_ir(ir_len))
            while len(wet):
                part = wet[:self.n]
                out[c, :len(part)] += part
                wet = wet[self.n:]
        return out


def save(name, data, peak=.92, quality=4, drive=1.0):
    if data.ndim == 1: data = data[None, :]
    data = data / (np.max(np.abs(data)) + 1e-9)
    if drive > 1: data = np.tanh(data * drive) / np.tanh(drive)
    data = data * peak
    pcm = (data.T * 32767).astype("<i2")
    wav = os.path.join(OUT, name + ".wav")
    with wave.open(wav, "wb") as w:
        w.setnchannels(data.shape[0]); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-c:a", "libvorbis", "-q:a", str(quality), os.path.join(OUT, name + ".ogg")], check=True)
    os.remove(wav)


# ---------- music ----------
# Chords as (bass note, triad) in MIDI numbers around D minor.
Dm = (38, (62, 65, 69)); Bb = (34, (58, 62, 65)); F = (41, (60, 65, 69)); C = (36, (60, 64, 67))
Gm = (43, (58, 62, 67)); A = (33, (57, 61, 64)); Eb = (39, (58, 63, 67))

def menu_theme():
    bpm = 76; beat = 60 / bpm; bar = beat * 4
    chords = [Dm, Bb, F, C, Dm, Bb, Gm, A] * 2
    melody = [(69, 2), (74, 2), (70, 3), (69, 1), (72, 2), (69, 2), (67, 4), (69, 2), (77, 2), (74, 3), (72, 1), (70, 2), (74, 2), (73, 4)]
    mix = Mix(bar * len(chords))
    for i, (root, triad) in enumerate(chords):
        at = i * bar
        for k, m in enumerate(triad): mix.add(at, strings(m, bar + .3, 2400), .42, (k - 1) * .5, .5)
        mix.add(at, strings(root + 12, bar + .3, 900), .6, 0, .3)
        mix.add(at, bass(root, bar), .45, 0, .1)
        arp = [triad[0], triad[1], triad[2], triad[0] + 12, triad[2], triad[1]]
        for k in range(8): mix.add(at + k * beat / 2, bell(arp[k % 6] + 12, 1.2), .22, np.sin(k) * .6, .7)
        if i >= 8:
            for k, m in enumerate(triad): mix.add(at, choir(m, bar + .4), .3, (1 - k) * .6, .7)
            mix.add(at, taiko(.7, 55), .5, 0, .5)
    pos = 0
    for m, beats in melody:
        mix.add(8 * bar + pos * beat, horn(m, beats * beat + .15), .75, -.15, .6)
        mix.add(pos * beat, bell(m + 12, 2.0), .28, .2, .8)
        pos += beats
    save("music_menu", mix.render(3.0), .85, 3)

def combat_theme(name, bpm, chords, melody, heavy):
    beat = 60 / bpm; bar = beat * 4
    mix = Mix(bar * len(chords) * 4)
    # Four passes: statement, full orchestra, a choir-and-drum breakdown, then the climax.
    for section in range(4):
        rep = 0 if section in (0, 2) else 1
        calm = section == 2
        for i, (root, triad) in enumerate(chords):
            at = (section * len(chords) + i) * bar
            # Driving string ostinato.
            pattern = [0, 0, 12, 0, 7, 0, 12, 0, 0, 0, 12, 0, 8 if i % 2 else 7, 7, 5, 7]
            for k, iv in enumerate(pattern):
                acc = 1.0 if k % 4 == 0 else .68
                mix.add(at + k * beat / 4, spiccato(root + 12 + iv, .17), .5 * acc, -.45, .22)
                if rep: mix.add(at + k * beat / 4, spiccato(root + 24 + iv, .13), .22 * acc, .45, .25)
            for k in range(8): mix.add(at + k * beat / 2, bass(root, beat / 2 * .9), .55, 0, .05)
            for k, m in enumerate(triad):
                mix.add(at, strings(m + 12, bar + .2, 3000), .2 + .08 * rep, (k - 1) * .65, .45)
                if heavy or rep or calm: mix.add(at, choir(m, bar + .3), .34 if heavy else .26, (1 - k) * .55, .6)
            # Low brass stabs.
            if not calm:
              for off, length in ((0, .5), (1.5, .35), (3, .7)) if heavy else ((0, .6), (2.5, .5)):
                mix.add(at + off * beat, brass(root + 12, length * beat * 1.6), .5, -.1, .35)
                mix.add(at + off * beat, brass(triad[0], length * beat * 1.6), .3, .15, .35)
            # War drums.
            for b, p in ((0, 1.0), (.75, .55), (1.5, .8), (2, .95), (2.75, .5), (3.25, .6), (3.5, .75)):
                if calm and b not in (0, 2): continue
                mix.add(at + b * beat, taiko(p, 58), .72 * p, .12 if b % 1 else -.05, .3)
            for b in (1, 3): mix.add(at + b * beat, snare(), .5, .1, .3)
            for k in range(8): mix.add(at + k * beat / 2, hat(k % 8 == 7), .35 if k % 2 else .5, .35, .08)
            if heavy:
                for k in range(8): mix.add(at + k * beat / 2 + beat / 4, taiko(.45, 88), .3, -.4, .2)
            if i % 4 == 0: mix.add(at, crash(), .5, -.2, .4)
            if i % 4 == 3:
                for k in range(8): mix.add(at + 2 * beat + k * beat / 4, taiko(.5 + k * .07, 70 + k * 4), .5, -.5 + k * .14, .25)
                mix.add(at + bar - 1.2, riser(1.2), .35, 0, .3)
            if calm:
                mix.add(at, horn(triad[2], bar), .55, -.2, .6)
                mix.add(at, bell(triad[0] + 24, 2.0), .3, .3, .8)
        pos = 0
        for m, beats in ([] if calm else melody):
            when = section * len(chords) * bar + pos * beat
            mix.add(when, brass(m, beats * beat * .98), .62, .1, .4)
            mix.add(when, horn(m - 12, beats * beat), .5, -.25, .45)
            if rep: mix.add(when, strings(m + 12, beats * beat + .1, 5000), .5, .3, .5)
            pos += beats
    save(name, mix.render(1.9), .95, 3, 1.6)


# ---------- effects ----------
def sfx(name, sig, rev=.18, ir=1.0, peak=.9, drive=1.3):
    if rev:
        wet = convolve(sig, reverb_ir(ir, 3.5, 6000))
        wet[:len(sig)] += sig / rev * .18 if False else 0
        out = np.concatenate([sig, np.zeros(len(wet) - len(sig))]) + wet * rev * 4
        # Trim the silent tail.
        loud = np.nonzero(np.abs(out) > .004 * np.max(np.abs(out)))[0]
        sig = out[:loud[-1] + 1]
    fade = min(len(sig), 600)
    sig[-fade:] *= np.linspace(1, 0, fade)
    save(name, sig, peak, 4, drive)

def layer(dur, *parts):
    """Sum (delay_seconds, signal, gain) parts into one buffer."""
    out = np.zeros(int(SR * dur))
    for at, sig, g in parts:
        i = int(at * SR)
        m = min(len(sig), len(out) - i)
        if m > 0: out[i:i + m] += sig[:m] * g
    return out

def N(d): return int(SR * d)

def whoosh(dur, lo, hi, peak_at=.5):
    n = N(dur)
    k = t(n) / dur
    shape = np.exp(-((k - peak_at) / .22) ** 2)
    a, b = filt(noise(n), lo * .6, lo * 2), filt(noise(n), hi * .6, hi * 1.8)
    return (a * (1 - k) + b * k) * shape * env(n, .005, .03) * 2.2

def thump(dur, f0, f1, k): n = N(dur); return sweep(f0, f1, n, .35) * decay(n, k)
def crack(dur, lo, hi, k): n = N(dur); return filt(noise(n), lo, hi) * decay(n, k)
def ping(f, dur, k): n = N(dur); return np.sin(2 * np.pi * f * t(n)) * decay(n, k)

def grains(dur, rate, lo, hi, k=90):
    """Scattered clicks: debris, crackle, splinters."""
    out = np.zeros(N(dur))
    for _ in range(int(rate * dur)):
        i = rng.integers(0, len(out) - 500)
        g = crack(.03, lo, hi, k) * rng.uniform(.2, 1) * (1 - i / len(out))
        m = min(len(g), len(out) - i)
        out[i:i + m] += g[:m]
    return out

def effects():
    for i, (lo, hi) in enumerate(((500, 3200), (700, 4200), (400, 2600)), 1):
        sfx(f"swing{i}", layer(.3, (0, whoosh(.24, lo, hi, .45), 1), (.04, whoosh(.16, lo * 3, hi * 2), .35)), .1, .5, .6)
    for i, f in enumerate((185, 160, 210), 1):
        sfx(f"hit{i}", layer(.35, (0, crack(.05, 1800, 9000, 110), .9), (0, thump(.22, f * 1.8, 55, 18), 1.1), (.006, crack(.18, 200, 1600, 28), .8), (0, ping(f * 9, .1, 45), .15)), .14, .6, .9, 2.2)
        sfx(f"heavy{i}", layer(.9, (0, crack(.08, 1200, 10000, 70), 1), (0, thump(.7, f * .9, 32, 6), 1.5), (.01, crack(.4, 90, 900, 11), 1), (.03, grains(.5, 60, 1500, 7000), .5), (0, ping(f * 4.3, .3, 14), .12)), .22, 1.2, .97, 2.6)
    sfx("dodge", layer(.4, (0, whoosh(.3, 300, 2500, .3), 1), (.05, whoosh(.2, 2500, 8000), .4)), .15, .7, .6)
    sfx("jump", layer(.3, (0, whoosh(.22, 250, 1800, .35), 1), (0, thump(.12, 140, 70, 30), .7)), .1, .5, .55)
    sfx("block", layer(.5, (0, crack(.04, 2000, 11000, 120), .8), (0, ping(820, .35, 14), .5), (0, ping(1337, .3, 17), .35), (0, ping(2410, .22, 22), .2), (0, thump(.15, 220, 80, 24), .9)), .2, .8, .85, 1.8)
    sfx("parry", layer(1.3, (0, crack(.05, 3000, 14000, 100), .9), (0, ping(1568, 1.1, 3.6), .5), (0, ping(2349, 1.0, 4.2), .4), (0, ping(3951, .7, 6), .25), (0, thump(.3, 300, 60, 14), 1), (.02, whoosh(.5, 2000, 9000, .2), .4)), .45, 1.8, .95)
    sfx("break", layer(1.1, (0, crack(.1, 800, 9000, 45), 1), (0, thump(.5, 170, 35, 9), 1.2), (.03, grains(.9, 110, 600, 6000, 60), 1.1)), .25, 1.2, .92, 2)
    sfx("skill", layer(.8, (0, whoosh(.5, 300, 5000, .7), .8), (.05, sweep(220, 880, N(.5), 1.5) * env(N(.5), .1, .25), .35)), .4, 1.4, .8)
    boom = layer(2.4, (0, riser(.4), 1.0), (.4, thump(1.6, 150, 26, 2.6), 1.8), (.4, crack(.9, 60, 1400, 5), 1.1), (.4, crash(1.8), .9), (.42, grains(1.2, 80, 800, 7000), .5),
                 (.4, brass(38, 1.5), .5), (.4, brass(50, 1.4), .35))
    sfx("burst", boom, .35, 2.2, .97, 2.2)
    sfx("awaken", layer(2.2, (0, riser(.55), .8), (.5, thump(1.0, 110, 30, 4), 1.4), (.5, choir(50, 1.5), .8), (.5, choir(57, 1.5), .6), (.5, choir(62, 1.5), .5), (.5, brass(38, 1.3), .5), (.5, crash(1.6), .6), (.5, bell(86, 1.5), .5)), .45, 2.2, .95)
    sfx("warn", layer(.5, (0, ping(740, .14, 14), .6), (.16, ping(988, .2, 12), .7), (0, ping(1480, .12, 20), .25)), .2, .8, .6)
    sfx("react", layer(.9, (0, crack(.06, 2500, 12000, 80), .5), (0, bell(81, .8), .9), (.03, bell(88, .7), .7), (0, thump(.25, 260, 70, 16), .8), (0, whoosh(.35, 900, 7000, .2), .5)), .4, 1.4, .85)
    sfx("switch", layer(.6, (0, whoosh(.3, 600, 6000, .55), .8), (.08, bell(76, .4), .6), (.14, bell(83, .4), .6)), .35, 1.0, .7)
    sfx("hurt", layer(.35, (0, thump(.25, 190, 60, 16), 1.2), (0, crack(.14, 300, 2400, 35), .8)), .12, .5, .8, 2)
    sfx("ko", layer(1.4, (0, sweep(420, 60, N(.9), .6) * decay(N(.9), 2.5), .5), (0, thump(.8, 100, 30, 5), 1.3), (0, choir(45, 1.2), .5), (.05, grains(.6, 40, 500, 4000), .4)), .4, 1.6, .85)
    sfx("ui", layer(.2, (0, ping(1175, .12, 34), .7), (.02, ping(1760, .1, 40), .5)), .2, .6, .45)

    # One signature sound per element.
    n = N(1.0)
    wob = 1 + .5 * np.sin(2 * np.pi * 17 * t(n))
    sfx("skill_fire", layer(1.2, (0, filt(noise(n), 150, 2400) * env(n, .05, .5) * wob, 1.1), (0, grains(.9, 90, 2000, 9000), .7), (0, thump(.5, 120, 45, 7), .9), (0, whoosh(.45, 200, 3000), .8)), .25, 1.2, .9, 2)
    water = np.zeros(N(.9))
    for _ in range(60):
        i = rng.integers(0, N(.7)); d = rng.uniform(.03, .09); f = rng.uniform(300, 1400)
        g = sweep(f, f * 2.2, N(d)) * env(N(d), .008, d * .7) * rng.uniform(.15, .5)
        water[i:i + len(g)] += g
    sfx("skill_water", layer(1.2, (0, water, .9), (0, whoosh(.9, 250, 2200, .4), 1.3), (0, thump(.4, 130, 55, 9), .7)), .4, 1.5, .85)
    zap = np.sign(np.sin(2 * np.pi * np.cumsum(rng.uniform(80, 1600, 90).repeat(N(.6) // 90 + 1)[:N(.6)]) / SR))
    sfx("skill_lightning", layer(1.0, (0, crack(.07, 2500, 15000, 55), 1.4), (0, filt(zap, 500, 8000) * decay(N(.6), 5), .7), (.02, grains(.6, 130, 3000, 12000, 140), 1), (.03, thump(.6, 90, 35, 6), 1.2)), .3, 1.4, .92, 2)
    sfx("skill_ice", layer(1.3, (0, grains(.5, 90, 4000, 14000, 130), 1), (0, bell(93, .9), .6), (.06, bell(98, .9), .5), (.13, bell(103, .8), .4), (.02, crack(.25, 1500, 8000, 18), .7), (0, thump(.35, 180, 60, 11), .8)), .5, 1.8, .85)
    sfx("skill_nature", layer(1.2, (0, grains(.8, 100, 300, 2500, 70), .9), (0, whoosh(.7, 180, 1400, .5), 1), (.1, bell(74, .8), .4), (.18, bell(81, .8), .35), (0, thump(.45, 110, 45, 8), 1)), .35, 1.4, .85)
    sfx("skill_earth", layer(1.5, (0, thump(1.0, 90, 24, 3.5), 1.8), (0, crack(.9, 40, 500, 4.5), 1.3), (.04, grains(1.0, 80, 300, 3500, 60), 1.1), (.1, thump(.6, 70, 30, 6), 1)), .25, 1.4, .97, 2.6)
    sfx("skill_wind", layer(1.6, (0, whoosh(1.4, 300, 2600, .4), 1.5), (.1, whoosh(1.1, 1200, 6000, .55), .7), (0, sweep(500, 900, N(1.2), 1) * env(N(1.2), .3, .6) * (1 + np.sin(2 * np.pi * 9 * t(N(1.2)))), .08)), .35, 1.5, .8)
    sfx("skill_light", layer(1.6, (0, bell(81, 1.4), .8), (0, bell(85, 1.4), .6), (.03, bell(88, 1.4), .6), (0, choir(69, 1.0), .7), (0, whoosh(.5, 1500, 10000, .25), .8), (0, thump(.4, 240, 70, 10), .8)), .55, 2.2, .85)
    sfx("skill_darkness", layer(1.4, (0, filt(saw(hz(33), N(1.1), (-30, 0, 25)), None, 700) * env(N(1.1), .15, .5), .9), (0, riser(.6)[::-1], .8), (.55, thump(.7, 120, 28, 5), 1.5), (.55, crack(.4, 100, 1200, 9), .7)), .4, 1.8, .9, 2)
    sfx("skill_metal", layer(1.3, (0, crack(.06, 2000, 12000, 80), 1), (0, ping(427, 1.0, 4.5), .5), (0, ping(671, .9, 5), .4), (0, ping(1129, .8, 6), .35), (0, ping(1873, .6, 8), .25), (0, thump(.4, 200, 45, 9), 1.3), (.03, grains(.4, 50, 2500, 9000), .4)), .35, 1.5, .92, 2)
    hum = np.sin(2 * np.pi * np.cumsum(55 + 25 * np.sin(2 * np.pi * 3 * t(N(1.2)))) / SR)
    sfx("skill_void", layer(1.8, (0, hum * env(N(1.2), .4, .3), .9), (0, riser(1.0), .7), (.1, sweep(1800, 120, N(.9), .4) * env(N(.9), .05, .4), .25), (1.0, thump(.8, 140, 22, 4), 1.6), (1.0, crash(.8), .4)), .5, 2.0, .92, 1.8)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    effects()
    menu_theme()
    combat_theme("music_battle", 142, [Dm, Dm, Bb, C, Dm, F, Gm, A],
                 [(74, 1.5), (77, .5), (81, 2), (79, 1), (77, 1), (76, 2), (77, 1.5), (74, .5), (70, 2), (72, 1), (74, 1), (76, 2),
                  (81, 1.5), (79, .5), (77, 2), (81, 2), (84, 2), (82, 1.5), (81, .5), (79, 2), (81, 2), (73, 2)], False)
    combat_theme("music_boss", 156, [Dm, Eb, Dm, A, Gm, Eb, Bb, A],
                 [(62, 2), (69, 2), (70, 2), (67, 2), (69, 1), (65, 1), (62, 2), (73, 3), (69, 1), (74, 2), (70, 2), (75, 2), (79, 2),
                  (77, 1), (74, 1), (70, 2), (73, 1), (76, 1), (81, 2)], True)
    print("rendered", len(os.listdir(OUT)), "files")
