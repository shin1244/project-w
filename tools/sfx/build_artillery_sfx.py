#!/usr/bin/env python3
"""Synthesizes layered industrial steampunk WAV sound effects for Steam Artillery (UnitCatalog.SteamArtillery).

Outputs 44.1 kHz 16-bit mono PCM files into audio/sfx/:
  - artillery-mobile.wav     : Mobile-mode light turret cannon bark + brass hiss
  - artillery-mobile-hit.wav : Mobile-mode shell impact thump + gravel/concrete crunch
  - artillery-siege.wav      : Site-mode massive steam siege cannon boom + cast-iron ring + boiler steam blowout
  - artillery-siege-hit.wav  : Site-mode colossal concrete AoE detonation + shockwave + rubble rain

Pure Python stdlib (no external audio dependencies required).
"""

import math
import os
import random
import struct
import wave

SAMPLE_RATE = 44100
OUT_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), "audio", "sfx")


def clamp(v, lo=-1.0, hi=1.0):
    return lo if v < lo else (hi if v > hi else v)


def soft_clip(v, drive=1.0):
    return math.tanh(v * drive) / math.tanh(drive) if drive > 0 else v


def lowpass(samples, cutoff_hz):
    rc = 1.0 / (2.0 * math.pi * cutoff_hz)
    dt = 1.0 / SAMPLE_RATE
    alpha = dt / (rc + dt)
    out = [0.0] * len(samples)
    y = 0.0
    for i, x in enumerate(samples):
        y += alpha * (x - y)
        out[i] = y
    return out


def highpass(samples, cutoff_hz):
    rc = 1.0 / (2.0 * math.pi * cutoff_hz)
    dt = 1.0 / SAMPLE_RATE
    alpha = rc / (rc + dt)
    out = [0.0] * len(samples)
    y = 0.0
    prev_x = 0.0
    for i, x in enumerate(samples):
        y = alpha * (y + x - prev_x)
        prev_x = x
        out[i] = y
    return out


def bandpass(samples, lo_hz, hi_hz):
    return lowpass(highpass(samples, lo_hz), hi_hz)


def white_noise(n, seed):
    rng = random.Random(seed)
    return [rng.uniform(-1.0, 1.0) for _ in range(n)]


def normalize_and_fade(samples, peak_target=0.94, fade_out_s=0.025):
    peak = max((abs(s) for s in samples), default=1.0)
    scale = peak_target / peak if peak > 1e-6 else 1.0
    n = len(samples)
    fade_n = min(n, int(fade_out_s * SAMPLE_RATE))
    out = []
    for i, s in enumerate(samples):
        v = s * scale
        if i >= n - fade_n:
            v *= (n - 1 - i) / max(1, fade_n)
        out.append(clamp(v, -1.0, 1.0))
    return out


def write_wav(name, samples):
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, f"{name}.wav")
    pcm = bytearray()
    for s in samples:
        pcm += struct.pack("<h", int(clamp(s, -1.0, 1.0) * 32767))
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        wf.writeframes(pcm)
    rms = math.sqrt(sum(s * s for s in samples) / max(1, len(samples)))
    peak = max(abs(s) for s in samples)
    print(f"  wrote {name}.wav  ({len(samples)/SAMPLE_RATE:.3f}s, peak={20*math.log10(max(peak,1e-6)):+.1f} dB, rms={20*math.log10(max(rms,1e-6)):+.1f} dB)")


def synth_artillery_mobile():
    """Mobile-mode light turret cannon shot."""
    dur = 0.38
    n = int(dur * SAMPLE_RATE)
    crack = bandpass(white_noise(n, 501), 900, 4800)
    hiss = bandpass(white_noise(n, 502), 700, 3200)

    out = [0.0] * n
    p_sub = p_ring = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # Breech bark
        c = crack[i] * math.exp(-t / 0.014) * 1.15
        # Punchy cannon pop (205 Hz -> 56 Hz)
        f_sub = 56.0 + 149.0 * math.exp(-t / 0.024)
        p_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        sub = (math.sin(p_sub) + 0.25 * math.sin(2.0 * p_sub)) * (1.0 - math.exp(-t / 0.002)) * math.exp(-t / 0.075) * 1.15
        # Short brass barrel resonance
        p_ring += 2.0 * math.pi * 410.0 / SAMPLE_RATE
        ring = math.sin(p_ring) * math.exp(-t / 0.065) * 0.30
        # Steam exhaust
        ts = max(0.0, t - 0.015)
        h = hiss[i] * ((1.0 - math.exp(-ts / 0.018)) * math.exp(-ts / 0.11) if t >= 0.015 else 0.0) * 0.45
        out[i] = soft_clip(c + sub + ring + h, drive=1.65)
    return normalize_and_fade(out, peak_target=0.92, fade_out_s=0.02)


def synth_artillery_mobile_hit():
    """Mobile-mode shell impact."""
    dur = 0.34
    n = int(dur * SAMPLE_RATE)
    crunch = bandpass(white_noise(n, 601), 650, 4600)
    low = lowpass(white_noise(n, 602), 380)

    out = [0.0] * n
    p_sub = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        f_sub = 42.0 + 108.0 * math.exp(-t / 0.025)
        p_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        sub = math.sin(p_sub) * (1.0 - math.exp(-t / 0.002)) * math.exp(-t / 0.095) * 1.15
        cr = crunch[i] * math.exp(-t / 0.032) * 0.95
        rm = low[i] * math.exp(-t / 0.12) * 0.85
        out[i] = soft_clip(sub + cr + rm, drive=1.65)
    return normalize_and_fade(out, peak_target=0.90, fade_out_s=0.025)


def synth_artillery_siege():
    """Site-mode massive steam siege cannon launch (KRA-THOOM + pressurized steam blowout)."""
    dur = 0.90
    n = int(dur * SAMPLE_RATE)
    blast = lowpass(white_noise(n, 701), 1900)
    snap = bandpass(white_noise(n, 702), 1400, 6200)
    steam = bandpass(white_noise(n, 703), 550, 3100)

    out = [0.0] * n
    p_sub = p_iron1 = p_iron2 = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Heavy metallic breech hammer + ignition snap
        s = snap[i] * math.exp(-t / 0.015) * 1.05
        b = blast[i] * math.exp(-t / 0.075) * 1.20

        # 2. Earth-rattling sub-bass cannon boom (132 Hz -> 26 Hz)
        f_sub = 26.0 + 106.0 * math.exp(-t / 0.068)
        p_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        env_sub = (1.0 - math.exp(-t / 0.0025)) * math.exp(-t / 0.24)
        sub = (math.sin(p_sub) + 0.35 * math.sin(2.0 * p_sub) + 0.15 * math.sin(3.0 * p_sub)) * env_sub * 1.45

        # 3. Cast-iron siege barrel hollow resonance
        p_iron1 += 2.0 * math.pi * (195.0 + 35.0 * math.exp(-t / 0.04)) / SAMPLE_RATE
        p_iron2 += 2.0 * math.pi * 318.0 / SAMPLE_RATE
        iron = (0.60 * math.sin(p_iron1) + 0.40 * math.sin(p_iron2)) * math.exp(-t / 0.16) * 0.36

        # 4. Pressurized boiler steam blowout as barrel slams back (65ms..900ms)
        ts = max(0.0, t - 0.065)
        env_steam = (1.0 - math.exp(-ts / 0.04)) * math.exp(-ts / 0.28) if t >= 0.065 else 0.0
        st = steam[i] * env_steam * 0.65

        out[i] = soft_clip(s + b + sub + iron + st, drive=1.95)
    return normalize_and_fade(out, peak_target=0.96, fade_out_s=0.04)


def synth_artillery_siege_hit():
    """Site-mode colossal concrete AoE detonation."""
    dur = 0.96
    n = int(dur * SAMPLE_RATE)
    rumble = lowpass(white_noise(n, 801), 340)
    shatter = bandpass(white_noise(n, 802), 650, 4800)
    rubble = bandpass(white_noise(n, 803), 1200, 6500)

    rng = random.Random(804)
    rubble_times = sorted(rng.uniform(0.05, 0.68) for _ in range(24))

    out = [0.0] * n
    p_sub = p_ring = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Colossal sub-bass detonation (102 Hz -> 22 Hz)
        f_sub = 22.0 + 80.0 * math.exp(-t / 0.085)
        p_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        env_sub = (1.0 - math.exp(-t / 0.002)) * math.exp(-t / 0.29)
        sub = (math.sin(p_sub) + 0.38 * math.sin(2.0 * p_sub)) * env_sub * 1.50

        # 2. Deep ground rumble tail
        rm = rumble[i] * (1.0 - math.exp(-t / 0.006)) * math.exp(-t / 0.34) * 1.25

        # 3. Initial concrete/iron shatter blast
        sh = shatter[i] * math.exp(-t / 0.072) * 1.10

        # 4. Metallic shock ring
        p_ring += 2.0 * math.pi * 380.0 / SAMPLE_RATE
        ring = math.sin(p_ring) * math.exp(-t / 0.12) * 0.22

        # 5. Concrete & iron rubble rain
        rb_env = 0.0
        for rt in rubble_times:
            dt = t - rt
            if 0.0 <= dt < 0.032:
                rb_env += math.exp(-dt / 0.007)
        rb = rubble[i] * min(1.0, rb_env) * 0.44

        out[i] = soft_clip(sub + rm + sh + ring + rb, drive=2.05)
    return normalize_and_fade(out, peak_target=0.96, fade_out_s=0.05)


def main():
    print(f"Synthesizing Steam Artillery SFX into {OUT_DIR}:")
    write_wav("artillery-mobile", synth_artillery_mobile())
    write_wav("artillery-mobile-hit", synth_artillery_mobile_hit())
    write_wav("artillery-siege", synth_artillery_siege())
    write_wav("artillery-siege-hit", synth_artillery_siege_hit())
    print("Done.")


if __name__ == "__main__":
    main()
