# -*- coding: utf-8 -*-
"""
音效规格与音色分析（复现 docs/07_角色音效方案.md 附录的实测数据）。

用法（在 Art/10_SFX 目录下或传入路径）：
    python docs/audio_analysis.py "Assets/_Project/Art/10_SFX"
    python docs/audio_analysis.py "Assets/_Project/Art/10_SFX" --filter Fireball

输出每一行：文件 | 时长 | 频谱质心(Hz) | 低频(<300Hz)% | 高频(>3kHz)% | 过零率 | 起音(s) | RMS
零依赖：只用标准库 wave / struct / math。
"""
import sys, os, glob, wave, struct, math

TARGET = sys.argv[1] if len(sys.argv) > 1 else "."
FILTER = None
if "--filter" in sys.argv:
    FILTER = sys.argv[sys.argv.index("--filter") + 1]


def load_mono(path, max_sec=1.0):
    """读 wav 前 max_sec 秒，混成单声道 float 列表。"""
    with wave.open(path, 'rb') as w:
        n, ch, sw, sr = w.getnframes(), w.getnchannels(), w.getsampwidth(), w.getframerate()
        raw = w.readframes(min(n, int(sr * max_sec)))
    if sw != 2:
        return [], sr
    vals = struct.unpack('<' + 'h' * (len(raw) // 2), raw)
    if ch == 2:
        m = [(vals[i] + vals[i + 1]) / 2.0 for i in range(0, len(vals) - 1, 2)]
    else:
        m = list(vals)
    return m, sr


def fft(a):
    """迭代 radix-2 FFT（原地）。长度须为 2 的幂。"""
    n = len(a)
    j = 0
    for i in range(1, n):
        bit = n >> 1
        while j & bit:
            j ^= bit
            bit >>= 1
        j ^= bit
        if i < j:
            a[i], a[j] = a[j], a[i]
    length = 2
    while length <= n:
        ang = -2 * math.pi / length
        wlen = complex(math.cos(ang), math.sin(ang))
        half = length // 2
        for i in range(0, n, length):
            w = 1 + 0j
            for k in range(i, i + half):
                u = a[k]
                v = a[k + half] * w
                a[k] = u + v
                a[k + half] = u - v
                w *= wlen
        length <<= 1
    return a


def analyze(path):
    m, sr = load_mono(path)
    if not m:
        return None
    peak = max(abs(x) for x in m) or 1
    rms = math.sqrt(sum(x * x for x in m) / len(m))
    zc = sum(1 for i in range(1, len(m)) if (m[i - 1] < 0) != (m[i] < 0))
    zcr = zc / (len(m) / sr)
    thr = peak * 0.9
    att = next((i / sr for i, x in enumerate(m) if abs(x) >= thr), len(m) / sr)

    # 取峰值附近 2048 点做频谱：质心 + 低频/高频能量占比
    pi = max(range(len(m)), key=lambda i: abs(m[i]))
    seg = m[max(0, pi - 512):][:2048]
    seg = list(seg) + [0] * (2048 - len(seg))
    X = fft([complex(x, 0) for x in seg])
    mags = [abs(X[k]) for k in range(1, 1025)]
    freqs = [k * sr / 2048 for k in range(1, 1025)]
    tot = sum(mags) or 1e-9
    centroid = sum(f * mg for f, mg in zip(freqs, mags)) / tot
    low = sum(mg for f, mg in zip(freqs, mags) if f < 300) / tot
    high = sum(mg for f, mg in zip(freqs, mags) if f > 3000) / tot
    return dict(dur=len(m) / sr, centroid=centroid, low=low, high=high,
                zcr=zcr, att=att, rms=rms)


def main():
    paths = sorted(glob.glob(os.path.join(TARGET, "**", "*.wav"), recursive=True))
    if FILTER:
        paths = [p for p in paths if FILTER.lower() in p.lower()]
    print(f"{'file':40s} {'dur':>5s} {'cent':>6s} {'lo%':>4s} {'hi%':>4s} {'zcr':>6s} {'att':>5s} {'rms':>6s}")
    for p in paths:
        r = analyze(p)
        if r:
            rel = os.path.relpath(p, TARGET)
            print(f"{rel:40s} {r['dur']:5.2f} {r['centroid']:6.0f} {r['low']*100:4.0f} {r['high']*100:4.0f} "
                  f"{r['zcr']:6.0f} {r['att']:5.2f} {r['rms']:6.0f}")


if __name__ == "__main__":
    main()
