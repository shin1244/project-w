#!/usr/bin/env python3
"""Synthesizes layered industrial steampunk WAV sound effects for Taka (UnitCatalog.Archer).

Outputs 44.1 kHz 16-bit mono PCM files into audio/sfx/:
  - taka-rebar.wav      : Mobile-mode pneumatic rebar railgun shot (crack + punch + flywheel zing + air hiss)
  - taka-rebar-hit.wav  : Mobile-mode rebar impact (sharp transient + steel clang + thud)
  - taka-mortar.wav     : Site-mode heavy mortar launch (deep tube thoom + brass ring + accumulator steam vent)
  - taka-mortar-hit.wav : Site-mode heavy mortar impact (sub-bass boom + iron/concrete shatter + debris)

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


def normalize_and_fade(samples, peak_target=0.92, fade_out_s=0.015):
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


def synth_taka_rebar():
    """Mobile-mode pneumatic rebar railgun launch."""
    dur = 0.34
    n = int(dur * SAMPLE_RATE)
    noise_raw = white_noise(n, seed=101)
    crack_noise = bandpass(noise_raw, 1400, 6200)
    hiss_noise = bandpass(white_noise(n, seed=102), 900, 4200)

    out = [0.0] * n
    phase_sub = 0.0
    phase_m1 = 0.0
    phase_m2 = 0.0
    phase_m3 = 0.0

    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Sharp pneumatic valve crack (0..28ms)
        env_crack = math.exp(-t / 0.008)
        crack = crack_noise[i] * env_crack * 1.15

        # 2. Sub-bass air cannon punch (230 Hz -> 52 Hz)
        f_sub = 52.0 + 178.0 * math.exp(-t / 0.018)
        phase_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        env_sub = (1.0 - math.exp(-t / 0.0018)) * math.exp(-t / 0.055)
        sub = math.sin(phase_sub) * env_sub * 1.10

        # 3. Steel rebar flywheel zing (inharmonic metallic modes)
        env_metal = math.exp(-max(0.0, t - 0.003) / 0.068) if t >= 0.003 else 0.0
        f1 = 740.0 + 180.0 * math.exp(-t / 0.025)
        f2 = 1285.0 + 210.0 * math.exp(-t / 0.020)
        f3 = 2190.0
        phase_m1 += 2.0 * math.pi * f1 / SAMPLE_RATE
        phase_m2 += 2.0 * math.pi * f2 / SAMPLE_RATE
        phase_m3 += 2.0 * math.pi * f3 / SAMPLE_RATE
        metal = (0.50 * math.sin(phase_m1) + 0.32 * math.sin(phase_m2) + 0.18 * math.sin(phase_m3)) * env_metal * 0.42

        # 4. Compressed air exhaust hiss (12ms..340ms)
        env_hiss = (1.0 - math.exp(-max(0.0, t - 0.010) / 0.012)) * math.exp(-max(0.0, t - 0.010) / 0.095) if t >= 0.010 else 0.0
        hiss = hiss_noise[i] * env_hiss * 0.55

        out[i] = soft_clip(crack + sub + metal + hiss, drive=1.55)

    return normalize_and_fade(out, peak_target=0.92, fade_out_s=0.02)


def synth_taka_rebar_hit():
    """Mobile-mode rebar impact on armor/steel."""
    dur = 0.25
    n = int(dur * SAMPLE_RATE)
    snap_noise = bandpass(white_noise(n, seed=201), 1600, 7500)

    out = [0.0] * n
    phase_thud = 0.0
    p1 = p2 = p3 = 0.0

    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Piercing metallic impact snap
        snap = snap_noise[i] * math.exp(-t / 0.0065) * 1.15

        # 2. Tight body thud (165 Hz -> 46 Hz)
        f_thud = 46.0 + 119.0 * math.exp(-t / 0.014)
        phase_thud += 2.0 * math.pi * f_thud / SAMPLE_RATE
        thud = math.sin(phase_thud) * math.exp(-t / 0.042) * 0.85

        # 3. Steel rebar clang (resonant metallic ping)
        env_clang = math.exp(-t / 0.075)
        p1 += 2.0 * math.pi * 920.0 / SAMPLE_RATE
        p2 += 2.0 * math.pi * 1575.0 / SAMPLE_RATE
        p3 += 2.0 * math.pi * 2460.0 / SAMPLE_RATE
        clang = (0.48 * math.sin(p1 + 0.6 * math.sin(p2)) + 0.34 * math.sin(p2) + 0.18 * math.sin(p3)) * env_clang * 0.48

        out[i] = soft_clip(snap + thud + clang, drive=1.45)

    return normalize_and_fade(out, peak_target=0.88, fade_out_s=0.02)


def synth_taka_mortar():
    """Site-mode heavy rebar mortar launch."""
    dur = 0.58
    n = int(dur * SAMPLE_RATE)
    blast_noise = lowpass(white_noise(n, seed=301), 2200)
    steam_noise = bandpass(white_noise(n, seed=302), 650, 3400)

    out = [0.0] * n
    phase_sub = 0.0
    phase_tube1 = 0.0
    phase_tube2 = 0.0

    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Heavy pneumatic breech blast transient
        blast = blast_noise[i] * math.exp(-t / 0.028) * 1.10

        # 2. Deep mortar tube THOOM (155 Hz -> 34 Hz)
        f_sub = 34.0 + 121.0 * math.exp(-t / 0.042)
        phase_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        env_sub = (1.0 - math.exp(-t / 0.0025)) * math.exp(-t / 0.135)
        sub = (math.sin(phase_sub) + 0.25 * math.sin(2.0 * phase_sub)) * env_sub * 1.25

        # 3. Hollow brass/iron mortar barrel resonance
        phase_tube1 += 2.0 * math.pi * (255.0 + 40.0 * math.exp(-t / 0.03)) / SAMPLE_RATE
        phase_tube2 += 2.0 * math.pi * 412.0 / SAMPLE_RATE
        env_tube = math.exp(-t / 0.115)
        tube = (0.62 * math.sin(phase_tube1) + 0.38 * math.sin(phase_tube2)) * env_tube * 0.36

        # 4. Dual accumulator flange steam vent (40ms..580ms)
        t_s = max(0.0, t - 0.035)
        env_steam = (1.0 - math.exp(-t_s / 0.025)) * math.exp(-t_s / 0.165) if t >= 0.035 else 0.0
        steam = steam_noise[i] * env_steam * 0.62

        out[i] = soft_clip(blast + sub + tube + steam, drive=1.75)

    return normalize_and_fade(out, peak_target=0.95, fade_out_s=0.03)


def synth_taka_mortar_hit():
    """Site-mode heavy mortar shell impact & iron/concrete shatter."""
    dur = 0.64
    n = int(dur * SAMPLE_RATE)
    rumble_noise = lowpass(white_noise(n, seed=401), 420)
    shatter_noise = bandpass(white_noise(n, seed=402), 850, 5200)
    debris_noise = bandpass(white_noise(n, seed=403), 1800, 6800)

    out = [0.0] * n
    phase_sub = 0.0
    p_ring1 = p_ring2 = 0.0

    # Deterministic debris crackle impulses (concrete & iron chips)
    rng = random.Random(404)
    crackle_times = sorted(rng.uniform(0.03, 0.34) for _ in range(14))

    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Ground-shaking sub-bass boom (118 Hz -> 27 Hz)
        f_sub = 27.0 + 91.0 * math.exp(-t / 0.055)
        phase_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        env_sub = (1.0 - math.exp(-t / 0.002)) * math.exp(-t / 0.175)
        sub = (math.sin(phase_sub) + 0.30 * math.sin(2.0 * phase_sub)) * env_sub * 1.35

        # 2. Low explosion rumble
        rumble = rumble_noise[i] * math.exp(-t / 0.21) * 1.05

        # 3. Initial impact shatter burst
        shatter = shatter_noise[i] * math.exp(-t / 0.048) * 0.95

        # 4. Metallic iron ring from heavy rebar shell
        p_ring1 += 2.0 * math.pi * 510.0 / SAMPLE_RATE
        p_ring2 += 2.0 * math.pi * 845.0 / SAMPLE_RATE
        ring = (0.55 * math.sin(p_ring1) + 0.45 * math.sin(p_ring2)) * math.exp(-t / 0.095) * 0.28

        # 5. Scattered debris crackles
        debris_env = 0.0
        for ct in crackle_times:
            dt = t - ct
            if 0.0 <= dt < 0.025:
                debris_env += math.exp(-dt / 0.005)
        debris = debris_noise[i] * min(1.0, debris_env) * 0.42

        out[i] = soft_clip(sub + rumble + shatter + ring + debris, drive=1.85)

    return normalize_and_fade(out, peak_target=0.95, fade_out_s=0.035)


def main():
    print(f"Synthesizing Taka SFX into {OUT_DIR}:")
    write_wav("taka-rebar", synth_taka_rebar())
    write_wav("taka-rebar-hit", synth_taka_rebar_hit())
    write_wav("taka-mortar", synth_taka_mortar())
    write_wav("taka-mortar-hit", synth_taka_mortar_hit())
    print("Done.")


if __name__ == "__main__":
    main()
