# -*- coding: utf-8 -*-
"""
四角色音效补充合成脚本（12-17 第四版）

为什么合成而不是继续用 10_SFX 里的素材：
  docs/audio_analysis.py 实测 Explosion/Fire3.wav 有 91% 的能量在 500Hz 以下
  （0-150Hz 60.8%、150-500Hz 30.3%），1.5kHz 以上合计不到 3% —— 不管怎么加低通
  都只剩低频轰鸣（闷），无法做出"清脆的火球出手"。
  Explosion/Fire2.wav 76.5% 在 150Hz 以下，同理是纯低频团块。
  既然现有 CC0 包里没有可匹配的"清脆火焰/爆炸/暗影弹"素材，就按目标频段
  重新合成（噪声 + SVF 扫频带通 + 短正弦体感 + 噼啪颗粒），无第三方版权。

合成对象（写入 Assets/_Project/Art/10_SFX/Skill/）：
  MageFireCast.wav  法师：火球出手（火焰喷出 + 噼啪，0.42s）
  MageFireBoom.wav  法师：火球爆炸主声（瞬态 crack + 中低频 body + 碎屑，0.55s）
  MageFireTail.wav  法师：爆炸扩散尾音（空气/碎屑，无低频，0.70s）
  NecroCast.wav     死灵：暗影弹出手（空洞中频 + 短瞬态，0.26s，无爆炸尾音）

每个文件：48kHz / 16bit / 单声道 / 峰值≤0.90 FS，RMS 按目标值对齐。
.tb 里的 GUID 用文件名 md5 固定，重跑脚本结果一致。
"""
import hashlib
import math
import os
import random
import struct
import wave

SR = 48000
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                       "..", "Assets", "_Project", "Art", "10_SFX", "Skill")

META_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 48000
    compressionFormat: 1
    quality: 0.5
    conversionMode: 0
    preloadAudioData: 0
  platformSettingOverrides: {{}}
  forceToMono: 1
  normalize: 1
  loadInBackground: 1
  ambisonic: 0
  3D: 1
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


# ---------------------------------------------------------------- 基础工具
def svf(sig, fc, q, mode="band"):
    """Chamberlin 状态变量滤波器。fc 可为常数或 t->Hz 的函数。"""
    low = 0.0
    band = 0.0
    damp = 1.0 / q
    out = [0.0] * len(sig)
    for i, x in enumerate(sig):
        t = i / SR
        f_hz = fc(t) if callable(fc) else fc
        f = 2.0 * math.sin(math.pi * min(f_hz, SR / 6.0) / SR)
        high = x - low - damp * band
        band += f * high
        low += f * band
        out[i] = band if mode == "band" else (low if mode == "low" else high)
    return out


def white(n, rng):
    return [rng.uniform(-1.0, 1.0) for _ in range(n)]


def exp_env(n, attack, tau):
    """attack 秒线性起音，之后 exp(-(t-attack)/tau) 衰减。"""
    a = max(1, int(attack * SR))
    out = [0.0] * n
    for i in range(n):
        t = i / SR
        out[i] = (i / a) if i < a else math.exp(-(t - attack) / tau)
    return out


def add_sine(buf, f_start, f_end, tau, amp, attack=0.003, glide=0.08, start=0):
    """下滑正弦（体感低频/空洞共鸣）。f_start→f_end 指数滑落，时间常数 glide。"""
    n = len(buf)
    ph = 0.0
    a = max(1, int(attack * SR))
    for i in range(start, n):
        t = (i - start) / SR
        f = f_end + (f_start - f_end) * math.exp(-t / glide)
        ph += 2.0 * math.pi * f / SR
        env = (i - start) / a if (i - start) < a else math.exp(-(t - attack) / tau)
        buf[i] += amp * env * math.sin(ph)


def add_noise_layer(buf, rng, fc, q, env, amp, mode="band"):
    n = len(buf)
    src = white(n, rng)
    y = svf(src, fc, q, mode)
    for i in range(n):
        buf[i] += amp * env[i] * y[i]


def add_grain(buf, rng, t0, dur_ms, fc, q, amp):
    """短促噼啪颗粒。"""
    start = int(t0 * SR)
    n = int(dur_ms * 0.001 * SR)
    if start >= len(buf):
        return
    n = min(n, len(buf) - start)
    if n <= 0:
        return
    src = white(n, rng)
    y = svf(src, fc, q, "band")
    for i in range(n):
        t = i / SR
        env = math.exp(-t / (dur_ms * 0.00025))
        buf[start + i] += amp * env * y[i]


def finalize(buf, target_rms, peak_limit=0.90, fade_in=0.001, fade_out=0.012):
    n = len(buf)
    # 去直流
    dc = sum(buf) / n
    buf = [x - dc for x in buf]
    # 淡入 / 淡出（防止边界爆点）
    fi = int(fade_in * SR)
    fo = int(fade_out * SR)
    for i in range(fi):
        buf[i] *= i / fi
    for i in range(fo):
        buf[n - 1 - i] *= i / fo
    # 按 RMS 缩放；若峰值超限，用 tanh 软限幅压瞬态（保留响度，不产生削波毛刺）
    for _ in range(4):
        rms = math.sqrt(sum(x * x for x in buf) / n) or 1e-9
        g = (target_rms / 32767.0) / rms
        buf = [x * g for x in buf]
        pk = max(abs(x) for x in buf) or 1e-9
        if pk <= peak_limit:
            break
        buf = [peak_limit * math.tanh(x / peak_limit) for x in buf]
    return buf


def band_report(buf):
    """统计 8 个频段的能量占比（%）。"""
    bands = [(0, 150), (150, 500), (500, 1500), (1500, 3000),
             (3000, 5000), (5000, 8000), (8000, 12000), (12000, 24000)]
    N = 4096
    acc = [0.0] * (N // 2)
    frames = 0
    for st in range(0, max(1, len(buf) - N), N // 2):
        seg = buf[st:st + N]
        if len(seg) < N:
            seg = seg + [0.0] * (N - len(seg))
        # 简易 FFT
        a = [complex(x, 0.0) for x in seg]
        j = 0
        for i in range(1, N):
            bit = N >> 1
            while j & bit:
                j ^= bit
                bit >>= 1
            j ^= bit
            if i < j:
                a[i], a[j] = a[j], a[i]
        length = 2
        while length <= N:
            ang = -2.0 * math.pi / length
            wl = complex(math.cos(ang), math.sin(ang))
            h = length // 2
            for i in range(0, N, length):
                w = 1 + 0j
                for k in range(i, i + h):
                    u = a[k]
                    v = a[k + h] * w
                    a[k] = u + v
                    a[k + h] = u - v
                    w *= wl
            length <<= 1
        for k in range(N // 2):
            acc[k] += abs(a[k]) ** 2
        frames += 1
    tot = sum(acc) or 1.0
    out = []
    for lo, hi in bands:
        e = sum(acc[k] for k in range(N // 2) if lo <= k * SR / N < hi)
        out.append(e / tot * 100.0)
    return out


def write_wav(name, buf):
    path = os.path.join(OUT_DIR, name + ".wav")
    pcm = b"".join(struct.pack("<h", max(-32767, min(32767, int(round(v * 32767)))))
                   for v in buf)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm)

    guid = hashlib.md5(name.encode("utf-8")).hexdigest()
    with open(path + ".meta", "w", encoding="utf-8", newline="\n") as f:
        f.write(META_TEMPLATE.format(guid=guid))

    rms = math.sqrt(sum(x * x for x in buf) / len(buf)) * 32767
    pk = max(abs(x) for x in buf)
    b = band_report(buf)
    print(f"{name:16s} dur={len(buf)/SR:.2f}s guid={guid} rms={rms:5.0f} peak={pk:.2f}FS")
    print("   bands: " + " ".join(f"{lo/1000:.2f}-{hi/1000:.1f}k={v:4.1f}%"
                                for (lo, hi), v in zip(
        [(0, 150), (150, 500), (500, 1500), (1500, 3000),
         (3000, 5000), (5000, 8000), (8000, 12000), (12000, 24000)], b)))
    return guid


# ---------------------------------------------------------------- 1. 法师出手
def make_mage_cast(seed=101):
    rng = random.Random(seed)
    n = int(0.42 * SR)
    buf = [0.0] * n

    # ① 火焰主体：带通扫频噪声（出口 700Hz 冲到 ~2100Hz 再回落），带"火焰扑动"
    env = exp_env(n, 0.010, 0.105)
    flutter_src = white(n, rng)
    flutter = svf(flutter_src, 28.0, 0.7, "low")
    fmscale = 0.20 * (max(abs(x) for x in flutter) or 1.0)
    env_fl = [env[i] * (1.0 + 0.18 * flutter[i] / fmscale * 0.6) for i in range(n)]

    def fc_whoosh(t):
        if t < 0.06:
            return 520 + (1350 - 520) * (t / 0.06)
        return 380 + (1350 - 380) * math.exp(-(t - 0.06) / 0.15)

    layer = [0.0] * n
    src = white(n, rng)
    y = svf(src, fc_whoosh, 1.05, "band")
    for i in range(n):
        layer[i] = y[i] * env_fl[i]
    # 归一到 1.0 峰值方便调权重
    pk = max(abs(x) for x in layer) or 1.0
    buf = [buf[i] + 1.0 * layer[i] / pk for i in range(n)]

    # ② 中低频体感层（300Hz 带通）：让火焰有"厚"的底，不是纯高频嘶声
    env_mid = exp_env(n, 0.006, 0.075)
    add_noise_layer(buf, rng, 310.0, 0.9, env_mid, 2.4)

    # ③ 高频"空气感"短层：2.5kHz 带通，0.05s 衰减 → 清脆但不刺
    env_air = exp_env(n, 0.004, 0.045)
    add_noise_layer(buf, rng, 2500.0, 0.9, env_air, 0.06)

    # ③ 低频体感：150→75Hz 短正弦，不轰
    add_sine(buf, 150.0, 75.0, 0.060, 0.24, attack=0.004, glide=0.05)

    # ④ 起音脆点：4ms 带通噪声 1.8-3.8kHz（"呼"的瞬态）
    add_grain(buf, rng, 0.0, 5.0, 1900.0, 1.1, 0.80)

    # ⑤ 火焰噼啪颗粒：约 48 颗，前密后疏
    for _ in range(48):
        t0 = rng.expovariate(1.0 / 0.13)
        if t0 > 0.38:
            continue
        dur = rng.uniform(1.5, 5.0)
        fc = rng.uniform(900.0, 2600.0)
        amp = rng.uniform(0.05, 0.20) * math.exp(-t0 / 0.22)
        add_grain(buf, rng, t0, dur, fc, 1.3, amp)

    return finalize(buf, target_rms=2950)


# ---------------------------------------------------------------- 2. 法师爆炸
def make_mage_boom(seed=202):
    rng = random.Random(seed)
    n = int(0.55 * SR)
    buf = [0.0] * n

    # ① 起音 crack：高频噪声快速下滑（"咔"）
    env_crack = exp_env(n, 0.001, 0.011)

    def fc_crack(t):
        return 450.0 + 1400.0 * math.exp(-t / 0.030)

    add_noise_layer(buf, rng, fc_crack, 0.85, env_crack, 0.80)

    # ② 主体：宽带噪声带通 420→260Hz（中低频 body，不是纯轰）
    env_body = exp_env(n, 0.002, 0.105)

    def fc_body(t):
        return 300.0 + 230.0 * math.exp(-t / 0.10)

    add_noise_layer(buf, rng, fc_body, 0.78, env_body, 2.0)

    # ③ 冲击低频：110→45Hz，短促
    add_sine(buf, 112.0, 45.0, 0.085, 0.10, attack=0.003, glide=0.07)

    # ④ 碎屑噼啪：约 70 颗，随时间递减
    for _ in range(70):
        t0 = rng.expovariate(1.0 / 0.16)
        if t0 > 0.50:
            continue
        dur = rng.uniform(1.2, 4.0)
        fc = rng.uniform(600.0, 2200.0)
        amp = rng.uniform(0.05, 0.18) * math.exp(-t0 / 0.25)
        add_grain(buf, rng, t0, dur, fc, 1.2, amp)

    # ⑤ 空气扩散层：1.2kHz 带通，30ms 起音、τ 0.16 → 有"炸开"的空间感但不刺
    env_air = [0.0] * n
    for i in range(n):
        t = i / SR
        if t < 0.03:
            env_air[i] = (t / 0.03) ** 2
        else:
            env_air[i] = math.exp(-(t - 0.03) / 0.16)
    add_noise_layer(buf, rng, 1050.0, 0.8, env_air, 0.24)

    return finalize(buf, target_rms=5000)


# ---------------------------------------------------------------- 3. 爆炸尾音
def make_mage_tail(seed=303):
    rng = random.Random(seed)
    n = int(0.70 * SR)
    buf = [0.0] * n

    # 主体：中高频空气尾（1600→480Hz 衰减），无低频 → 不会闷
    env = [0.0] * n
    for i in range(n):
        t = i / SR
        env[i] = (t / 0.055) ** 2 if t < 0.055 else math.exp(-(t - 0.055) / 0.21)

    def fc_tail(t):
        return 300.0 + 650.0 * math.exp(-t / 0.30)

    add_noise_layer(buf, rng, fc_tail, 0.72, env, 1.0)

    # 稀疏余烬颗粒
    for _ in range(32):
        t0 = rng.uniform(0.02, 0.64)
        dur = rng.uniform(1.5, 4.5)
        fc = rng.uniform(950.0, 2100.0)
        amp = rng.uniform(0.04, 0.15) * math.exp(-t0 / 0.30)
        add_grain(buf, rng, t0, dur, fc, 1.2, amp)

    return finalize(buf, target_rms=1750)


# ---------------------------------------------------------------- 4. 死灵出手
def make_necro_cast(seed=404):
    rng = random.Random(seed)
    n = int(0.26 * SR)
    buf = [0.0] * n

    # ① 起音：短促中高频 tick（清楚但暗）
    add_grain(buf, rng, 0.0, 7.0, 1300.0, 1.25, 0.95)

    # ② 主体：带通噪声 1050→470Hz 快速滑落，干、短
    env = exp_env(n, 0.004, 0.050)

    def fc_whoosh(t):
        return 650.0 + 750.0 * math.exp(-t / 0.085)

    add_noise_layer(buf, rng, fc_whoosh, 1.20, env, 1.45)

    # ③ 空洞共鸣：两个非谐正弦（195→160Hz 与 ×1.53），像"空腔呜咽"但不拖
    add_sine(buf, 198.0, 158.0, 0.070, 0.12, attack=0.006, glide=0.09)
    add_sine(buf, 303.0, 242.0, 0.055, 0.06, attack=0.006, glide=0.09)

    # ④ 很轻的低频体感（不轰）
    add_sine(buf, 105.0, 70.0, 0.040, 0.09, attack=0.003, glide=0.04)

    # ⑤ 尾段几颗干涩的"骨沙"颗粒（低频段，不亮）
    for _ in range(9):
        t0 = rng.uniform(0.03, 0.20)
        dur = rng.uniform(1.5, 4.0)
        fc = rng.uniform(700.0, 1500.0)
        amp = rng.uniform(0.03, 0.08) * math.exp(-t0 / 0.12)
        add_grain(buf, rng, t0, dur, fc, 1.2, amp)

    return finalize(buf, target_rms=2200)


if __name__ == "__main__":
    os.makedirs(OUT_DIR, exist_ok=True)
    print("输出目录:", os.path.normpath(OUT_DIR))
    write_wav("MageFireCast", make_mage_cast())
    write_wav("MageFireBoom", make_mage_boom())
    write_wav("MageFireTail", make_mage_tail())
    write_wav("NecroCast", make_necro_cast())
