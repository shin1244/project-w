#!/usr/bin/env python3
"""Synthesizes layered steampunk-hextech WAV sound effects for ASH (UnitCatalog.Medic).

Outputs 44.1 kHz 16-bit mono PCM files into audio/sfx/:
  - ash-weld.wav         : Mobile-mode welding torch ignition + electric arc crackle + teal harmonic hum
  - ash-crane-tether.wav : Site-mode crane hook latch clank + rising alchemical/hextech buff chime + steam hiss
  - ash-deploy.wav       : Site-mode outrigger hydraulic whine + steel crane truss lock clank + steam release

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


def normalize_and_fade(samples, peak_target=0.88, fade_out_s=0.025):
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


def synth_ash_weld():
    """Mobile-mode welding torch spark lock-on + alchemical hum."""
    dur = 0.36
    n = int(dur * SAMPLE_RATE)
    arc_noise = bandpass(white_noise(n, 1301), 2200, 7800)
    hiss_noise = bandpass(white_noise(n, 1302), 1100, 4200)
    rng = random.Random(1303)
    crackles = sorted(rng.uniform(0.01, 0.28) for _ in range(12))

    out = [0.0] * n
    p1 = p2 = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # Electric welding arc crackles
        c_env = 0.0
        for ct in crackles:
            dt = t - ct
            if 0.0 <= dt < 0.016:
                c_env += math.exp(-dt / 0.0035)
        arc = arc_noise[i] * min(1.0, c_env) * 0.95
        # Soft pneumatic torch hiss
        hiss = hiss_noise[i] * (1.0 - math.exp(-t / 0.012)) * math.exp(-t / 0.14) * 0.42
        # Warm alchemical teal hum (520 Hz + fifth 780 Hz)
        p1 += 2.0 * math.pi * 520.0 / SAMPLE_RATE
        p2 += 2.0 * math.pi * 780.0 / SAMPLE_RATE
        hum = (0.65 * math.sin(p1) + 0.35 * math.sin(p2)) * (1.0 - math.exp(-t / 0.02)) * math.exp(-t / 0.15) * 0.50
        out[i] = soft_clip(arc + hiss + hum, drive=1.25)
    return normalize_and_fade(out, peak_target=0.86, fade_out_s=0.025)


def synth_ash_crane_tether():
    """Site-mode crane hook latch clank + rising alchemical-gold buff chime + steam hiss."""
    dur = 0.50
    n = int(dur * SAMPLE_RATE)
    clank_noise = bandpass(white_noise(n, 1401), 1200, 5600)
    steam_noise = bandpass(white_noise(n, 1402), 800, 3400)

    out = [0.0] * n
    p_m1 = p_m2 = p_c1 = p_c2 = p_c3 = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Heavy steel hook latch clank (0..45ms)
        p_m1 += 2.0 * math.pi * 430.0 / SAMPLE_RATE
        p_m2 += 2.0 * math.pi * 890.0 / SAMPLE_RATE
        clank = (clank_noise[i] * 0.75 + (0.6 * math.sin(p_m1) + 0.4 * math.sin(p_m2)) * 0.65) * math.exp(-t / 0.022) * 0.90

        # 2. Rising hextech/alchemical triad chime (G4 -> D5 -> G5) signaling Armor + ATK buff!
        p_c1 += 2.0 * math.pi * 392.0 / SAMPLE_RATE
        p_c2 += 2.0 * math.pi * 587.3 / SAMPLE_RATE
        p_c3 += 2.0 * math.pi * 784.0 / SAMPLE_RATE
        e1 = (1.0 - math.exp(-max(0.0, t - 0.015) / 0.012)) * math.exp(-max(0.0, t - 0.015) / 0.18) if t >= 0.015 else 0.0
        e2 = (1.0 - math.exp(-max(0.0, t - 0.055) / 0.014)) * math.exp(-max(0.0, t - 0.055) / 0.20) if t >= 0.055 else 0.0
        e3 = (1.0 - math.exp(-max(0.0, t - 0.105) / 0.016)) * math.exp(-max(0.0, t - 0.105) / 0.22) if t >= 0.105 else 0.0
        chime = (math.sin(p_c1) * e1 * 0.55 + math.sin(p_c2) * e2 * 0.52 + math.sin(p_c3) * e3 * 0.48)

        # 3. Gentle steam valve pressure sigh
        ts = max(0.0, t - 0.04)
        steam = steam_noise[i] * ((1.0 - math.exp(-ts / 0.03)) * math.exp(-ts / 0.18) if t >= 0.04 else 0.0) * 0.35

        out[i] = soft_clip(clank + chime + steam, drive=1.20)
    return normalize_and_fade(out, peak_target=0.88, fade_out_s=0.03)


def synth_ash_deploy():
    """Site-mode hydraulic crane deploy whine + steel truss lock + steam release."""
    dur = 0.54
    n = int(dur * SAMPLE_RATE)
    lock_noise = bandpass(white_noise(n, 1501), 700, 4200)
    steam_noise = bandpass(white_noise(n, 1502), 650, 3200)

    out = [0.0] * n
    p_servo = p_thud = p_ring = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Rising hydraulic crane servo whine (0..260ms)
        f_s = 160.0 + 210.0 * clamp(t / 0.26)
        p_servo += 2.0 * math.pi * f_s / SAMPLE_RATE
        servo = math.sin(p_servo) * math.sin(clamp(t / 0.28) * math.pi) * 0.45

        # 2. Heavy steel truss lock clank at t=0.22s
        tl = t - 0.22
        lock = 0.0
        if tl >= 0.0:
            f_th = 48.0 + 95.0 * math.exp(-tl / 0.020)
            p_thud += 2.0 * math.pi * f_th / SAMPLE_RATE
            p_ring += 2.0 * math.pi * 610.0 / SAMPLE_RATE
            lock = (math.sin(p_thud) * math.exp(-tl / 0.07) * 0.95
                    + math.sin(p_ring) * math.exp(-tl / 0.08) * 0.35
                    + lock_noise[i] * math.exp(-tl / 0.025) * 0.75)

        # 3. Steam release hiss after lock (0.24s..0.54s)
        ts = max(0.0, t - 0.24)
        steam = steam_noise[i] * ((1.0 - math.exp(-ts / 0.02)) * math.exp(-ts / 0.14) if t >= 0.24 else 0.0) * 0.52

        out[i] = soft_clip(servo + lock + steam, drive=1.40)
    return normalize_and_fade(out, peak_target=0.88, fade_out_s=0.03)


def main():
    print(f"Synthesizing ASH SFX into {OUT_DIR}:")
    write_wav("ash-weld", synth_ash_weld())
    write_wav("ash-crane-tether", synth_ash_crane_tether())
    write_wav("ash-deploy", synth_ash_deploy())
    print("Done.")


if __name__ == "__main__":
    main()
