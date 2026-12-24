#!/usr/bin/env python3
"""Synthesizes layered industrial steampunk WAV sound effects for Rammer (UnitCatalog.Knight).

Outputs 44.1 kHz 16-bit mono PCM files into audio/sfx/:
  - rammer-swing.wav    : Mobile-mode heavy winch piston whoosh + steel chain rattle during swing
  - rammer-slam.wav     : Mobile-mode cast-iron wrecking ball impact (sub-bass thud + heavy iron clang)
  - rammer-drop.wav     : Site-mode winch clutch release + rapid chain unspooling rattle
  - rammer-drop-hit.wav : Site-mode piledriver wrecking ball ground slam (deep crater boom + iron ring + rubble)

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


def synth_rammer_swing():
    """Heavy mechanical whoosh + steel chain clink during mobile swing."""
    dur = 0.34
    n = int(dur * SAMPLE_RATE)
    whoosh_noise = bandpass(white_noise(n, 901), 240, 1400)
    chain_noise = bandpass(white_noise(n, 902), 2200, 7200)
    rng = random.Random(903)
    clinks = sorted(rng.uniform(0.03, 0.25) for _ in range(7))

    out = [0.0] * n
    p_low = p_c1 = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # Swelling air/piston whoosh peaking at 0.20s
        env_w = math.sin(clamp(t / dur) * math.pi) ** 1.3
        w = whoosh_noise[i] * env_w * 0.95
        # Low hydraulic servo sweep (90 -> 150 -> 70 Hz)
        f_low = 75.0 + 70.0 * math.sin(clamp(t / dur) * math.pi)
        p_low += 2.0 * math.pi * f_low / SAMPLE_RATE
        low = math.sin(p_low) * env_w * 0.45
        # Steel chain link clinks
        c_env = 0.0
        for ct in clinks:
            dt = t - ct
            if 0.0 <= dt < 0.028:
                c_env += math.exp(-dt / 0.006)
        p_c1 += 2.0 * math.pi * 2450.0 / SAMPLE_RATE
        chain = (chain_noise[i] * 0.65 + math.sin(p_c1) * 0.35) * min(1.0, c_env) * 0.48
        out[i] = soft_clip(w + low + chain, drive=1.35)
    return normalize_and_fade(out, peak_target=0.86, fade_out_s=0.025)


def synth_rammer_slam():
    """Mobile-mode cast-iron wrecking ball impact (KOONG-CLANG!)."""
    dur = 0.50
    n = int(dur * SAMPLE_RATE)
    crunch = bandpass(white_noise(n, 1001), 900, 5200)
    grit = lowpass(white_noise(n, 1002), 450)

    out = [0.0] * n
    p_sub = p1 = p2 = p3 = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Heavy iron punch (148 Hz -> 36 Hz)
        f_sub = 36.0 + 112.0 * math.exp(-t / 0.032)
        p_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        env_sub = (1.0 - math.exp(-t / 0.0018)) * math.exp(-t / 0.13)
        sub = (math.sin(p_sub) + 0.30 * math.sin(2.0 * p_sub)) * env_sub * 1.35

        # 2. Cast-iron wrecking ball metallic clang (inharmonic FM bell modes)
        p1 += 2.0 * math.pi * 340.0 / SAMPLE_RATE
        p2 += 2.0 * math.pi * 795.0 / SAMPLE_RATE
        p3 += 2.0 * math.pi * 1490.0 / SAMPLE_RATE
        env_m = math.exp(-t / 0.145)
        clang = (0.45 * math.sin(p1 + 0.8 * math.sin(p2)) + 0.35 * math.sin(p2) + 0.20 * math.sin(p3)) * env_m * 0.58

        # 3. Impact crunch & grit
        cr = crunch[i] * math.exp(-t / 0.026) * 1.05
        gr = grit[i] * math.exp(-t / 0.11) * 0.72

        out[i] = soft_clip(sub + clang + cr + gr, drive=1.80)
    return normalize_and_fade(out, peak_target=0.94, fade_out_s=0.03)


def synth_rammer_drop():
    """Site-mode winch clutch release + fast steel chain unspooling."""
    dur = 0.30
    n = int(dur * SAMPLE_RATE)
    clack = bandpass(white_noise(n, 1101), 1400, 6800)
    chain = bandpass(white_noise(n, 1102), 1800, 6400)

    out = [0.0] * n
    p_latch = p_whir = 0.0
    # Rapid accelerating chain link clicks as ball free-falls
    clicks = [0.02 + (k / 11.0) ** 1.45 * 0.24 for k in range(11)]
    for i in range(n):
        t = i / SAMPLE_RATE
        # Initial heavy clutch release clack (0..25ms)
        p_latch += 2.0 * math.pi * (620.0 + 280.0 * math.exp(-t / 0.008)) / SAMPLE_RATE
        latch = (math.sin(p_latch) * 0.55 + clack[i] * 0.75) * math.exp(-t / 0.015) * 1.0
        # Spinning drum whir
        p_whir += 2.0 * math.pi * (180.0 + 260.0 * (t / dur)) / SAMPLE_RATE
        whir = math.sin(p_whir) * math.sin(clamp(t / dur) * math.pi) * 0.22
        # Chain unspooling rattle
        r_env = 0.0
        for ct in clicks:
            dt = t - ct
            if 0.0 <= dt < 0.018:
                r_env += math.exp(-dt / 0.0045)
        rattle = chain[i] * min(1.0, r_env) * 0.78
        out[i] = soft_clip(latch + whir + rattle, drive=1.45)
    return normalize_and_fade(out, peak_target=0.88, fade_out_s=0.02)


def synth_rammer_drop_hit():
    """Site-mode piledriver wrecking ball ground slam (KRA-KOOOM + heavy iron ring + rubble)."""
    dur = 0.72
    n = int(dur * SAMPLE_RATE)
    rumble = lowpass(white_noise(n, 1201), 360)
    shatter = bandpass(white_noise(n, 1202), 750, 5200)
    rubble = bandpass(white_noise(n, 1203), 1500, 6800)

    rng = random.Random(1204)
    rubble_times = sorted(rng.uniform(0.04, 0.48) for _ in range(18))

    out = [0.0] * n
    p_sub = p1 = p2 = 0.0
    for i in range(n):
        t = i / SAMPLE_RATE
        # 1. Earth-shaking piledriver sub-bass (112 Hz -> 25 Hz)
        f_sub = 25.0 + 87.0 * math.exp(-t / 0.060)
        p_sub += 2.0 * math.pi * f_sub / SAMPLE_RATE
        env_sub = (1.0 - math.exp(-t / 0.0018)) * math.exp(-t / 0.22)
        sub = (math.sin(p_sub) + 0.35 * math.sin(2.0 * p_sub)) * env_sub * 1.48

        # 2. Ground shockwave rumble
        rm = rumble[i] * math.exp(-t / 0.24) * 1.10

        # 3. Initial stone/iron impact shatter
        sh = shatter[i] * math.exp(-t / 0.045) * 1.05

        # 4. Deep cast-iron ball & chain resonance
        p1 += 2.0 * math.pi * 275.0 / SAMPLE_RATE
        p2 += 2.0 * math.pi * 645.0 / SAMPLE_RATE
        ring = (0.55 * math.sin(p1 + 0.5 * math.sin(p2)) + 0.45 * math.sin(p2)) * math.exp(-t / 0.19) * 0.46

        # 5. Chain settle & stone debris
        rb_env = 0.0
        for rt in rubble_times:
            dt = t - rt
            if 0.0 <= dt < 0.025:
                rb_env += math.exp(-dt / 0.006)
        rb = rubble[i] * min(1.0, rb_env) * 0.42

        out[i] = soft_clip(sub + rm + sh + ring + rb, drive=1.95)
    return normalize_and_fade(out, peak_target=0.96, fade_out_s=0.04)


def main():
    print(f"Synthesizing Rammer SFX into {OUT_DIR}:")
    write_wav("rammer-swing", synth_rammer_swing())
    write_wav("rammer-slam", synth_rammer_slam())
    write_wav("rammer-drop", synth_rammer_drop())
    write_wav("rammer-drop-hit", synth_rammer_drop_hit())
    print("Done.")


if __name__ == "__main__":
    main()
