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
  MageFireCast.wav  法师：火球出手（0.46s 火焰扫频 + 火焰咆哮 + 噼啪颗粒）
  MageFireBoom.wav  法师：火球爆炸主声（0.78s 低频冲击 + 宽爆风 + 闷碎屑，RMS 5100）
  MageFireTail.wav  法师：爆炸余波（0.80s 低频残响 + 中频尘土，RMS 2100）
  NecroCast.wav     死灵：暗影弹出手（0.32s 带风扫频 2000→480Hz + 空洞暗色，RMS 2300）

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
    n = int(0.46 * SR)
    buf = [0.0] * n

    # 火焰声三要素：① 火焰"呼"的宽带扫频 ② 中低频火焰咆哮(150-500Hz, 带扑动)
    # ③ 噼啪颗粒（火焰的辨识度来自断断续续的脆裂声）
    # 第五版：上一版只有 ①+少量 ②，用户反馈"少了一点火焰的感觉" → 本轮加强 ②③

    # ① 火焰主体：带通扫频噪声（520→1350→380Hz），带"火焰扑动"
    env = exp_env(n, 0.010, 0.115)
    flutter = svf(white(n, rng), 24.0, 0.7, "low")
    fmscale = 0.20 * (max(abs(x) for x in flutter) or 1.0)
    env_fl = [env[i] * (1.0 + 0.22 * flutter[i] / fmscale * 0.6) for i in range(n)]

    def fc_whoosh(t):
        if t < 0.06:
            return 520 + (1350 - 520) * (t / 0.06)
        return 380 + (1350 - 380) * math.exp(-(t - 0.06) / 0.15)

    layer = [0.0] * n
    y = svf(white(n, rng), fc_whoosh, 1.05, "band")
    for i in range(n):
        layer[i] = y[i] * env_fl[i]
    pk = max(abs(x) for x in layer) or 1.0
    buf = [buf[i] + 1.15 * layer[i] / pk for i in range(n)]

    # ② 火焰咆哮：150-500Hz 带通（430Hz，宽 Q），带扑动 → 火"轰"的厚底
    env_roar = [env_fl[i] * (1.0 + 0.25 * math.sin(i / SR * 37.0)) for i in range(n)]
    add_noise_layer(buf, rng, 430.0, 0.75, env_roar, 2.2)

    # ③ 中低频体感层（300Hz）：给火焰"肚"
    env_mid = exp_env(n, 0.006, 0.085)
    add_noise_layer(buf, rng, 300.0, 0.85, env_mid, 1.0)

    # ④ 高频"空气感"短层：2.5kHz 带通，0.045s 衰减 → 清脆但不刺
    env_air = exp_env(n, 0.004, 0.045)
    add_noise_layer(buf, rng, 2200.0, 0.9, env_air, 0.45)

    # ⑤ 低频体感：150→70Hz 短正弦，火焰的低频"呼"
    add_sine(buf, 150.0, 70.0, 0.080, 0.16, attack=0.004, glide=0.06)

    # ⑥ 起音脆点：5ms 带通噪声（"呼"的瞬态，火焰点着那一下）
    add_grain(buf, rng, 0.0, 5.0, 1900.0, 1.1, 0.85)

    # ⑦ 火焰噼啪颗粒：约 85 颗，前密后疏（火焰的核心辨识度）
    for _ in range(85):
        t0 = rng.expovariate(1.0 / 0.14)
        if t0 > 0.42:
            continue
        dur = rng.uniform(1.2, 4.5)
        fc = rng.uniform(1100.0, 3400.0)
        amp = rng.uniform(0.10, 0.36) * math.exp(-t0 / 0.24)
        add_grain(buf, rng, t0, dur, fc, 1.3, amp)

    return finalize(buf, target_rms=2950)


def make_mage_boom(seed=202):
    rng = random.Random(seed)
    n = int(0.78 * SR)
    buf = [0.0] * n

    # 【12-17 第五版】用户反馈上一版"不像爆炸像放鞭炮"：
    #   根因 = 高频短颗粒（70 颗 600-2200Hz）+ 11ms 衰减的 crack 层是"鞭炮"的声学模型；
    #   真正的爆炸 = 持续 0.3s 以上的低频冲击 + 宽带爆风 + 缓慢消散的低频余波。
    #   这版撤掉高频 crack 与大部分噼啪颗粒，改成"低频冲击 + 宽爆风 + 极少量闷碎屑"。

    # ① 起音"膨"：1100→350Hz 带通，τ 0.026（比上一版低频、慢，不是"啪"）
    env_crack = exp_env(n, 0.0015, 0.026)

    def fc_crack(t):
        return 350.0 + 750.0 * math.exp(-t / 0.045)

    add_noise_layer(buf, rng, fc_crack, 0.80, env_crack, 1.25)

    # ② 主爆风：宽带噪声带通 210→450Hz，τ 0.18（更长、更厚，是"轰"的主体）
    env_body = exp_env(n, 0.002, 0.180)

    def fc_body(t):
        return 210.0 + 240.0 * math.exp(-t / 0.14)

    add_noise_layer(buf, rng, fc_body, 0.72, env_body, 3.2)

    # ③ 低频冲击：95→38Hz 正弦，τ 0.15、glide 0.12 → 有下潜、有体积的"轰"
    add_sine(buf, 95.0, 38.0, 0.150, 0.20, attack=0.003, glide=0.12)

    # ④ 超低频噪声（low 模式 160Hz）：补"腹"，爆炸与鞭炮的分界
    env_low = exp_env(n, 0.004, 0.16)
    add_noise_layer(buf, rng, 160.0, 0.75, env_low, 0.55, "low")

    # ⑤ 闷碎屑：只留约 22 颗，频率压到 300-900Hz（"石块落地"，不是鞭炮脆响）
    for _ in range(22):
        t0 = rng.expovariate(1.0 / 0.22)
        if t0 > 0.62:
            continue
        dur = rng.uniform(3.0, 8.0)
        fc = rng.uniform(300.0, 900.0)
        amp = rng.uniform(0.04, 0.10) * math.exp(-t0 / 0.30)
        add_grain(buf, rng, t0, dur, fc, 1.1, amp)

    # ⑥ 空气扩散层：800→400Hz 带通，40ms 起音、τ 0.22（炸开的空间感，不刺）
    env_air = [0.0] * n
    for i in range(n):
        t = i / SR
        if t < 0.04:
            env_air[i] = (t / 0.04) ** 2
        else:
            env_air[i] = math.exp(-(t - 0.04) / 0.22)
    add_noise_layer(buf, rng, 800.0, 0.7, env_air, 0.80)

    return finalize(buf, target_rms=5100)


def make_mage_tail(seed=303):
    rng = random.Random(seed)
    n = int(0.80 * SR)
    buf = [0.0] * n

    # 第五版：爆炸余波要有低频残响（72→36Hz 慢衰减）+ 中频尘土，而不是纯空气嘶声；
    # 接在 MageFireBoom 后面听起来是"轰——"拖尾，而不是"嘶——"。

    # ① 低频余波
    add_sine(buf, 72.0, 36.0, 0.28, 0.14, attack=0.02, glide=0.25)
    env_low = [0.0] * n
    for i in range(n):
        t = i / SR
        env_low[i] = (t / 0.05) ** 2 if t < 0.05 else math.exp(-(t - 0.05) / 0.24)
    add_noise_layer(buf, rng, 150.0, 0.7, env_low, 0.32, "low")

    # ② 中频尘土/空气尾（280→800Hz 衰减）
    env = [0.0] * n
    for i in range(n):
        t = i / SR
        env[i] = (t / 0.055) ** 2 if t < 0.055 else math.exp(-(t - 0.055) / 0.22)

    def fc_tail(t):
        return 280.0 + 520.0 * math.exp(-t / 0.30)

    add_noise_layer(buf, rng, fc_tail, 0.72, env, 2.2)

    # ③ 稀疏闷碎屑（低频，少）
    for _ in range(14):
        t0 = rng.uniform(0.04, 0.72)
        dur = rng.uniform(3.0, 7.0)
        fc = rng.uniform(280.0, 750.0)
        amp = rng.uniform(0.04, 0.10) * math.exp(-t0 / 0.32)
        add_grain(buf, rng, t0, dur, fc, 1.1, amp)

    return finalize(buf, target_rms=2100)


def make_necro_cast(seed=404):
    rng = random.Random(seed)
    n = int(0.32 * SR)
    buf = [0.0] * n

    # 【12-17 第五版】用户反馈"少了一点发射的带风感觉"：
    #   上一版只有 650-1400Hz 的带通扫频 + 空洞正弦（偏"嗡"），没有风掠过的"嗖"。
    #   补法：① 主风层频率拉高（2000→480Hz 快速滑落）、12ms 上升再衰减（空气被推开的形状）
    #         ② 第二层更宽频的"气息"（1700Hz，低幅）→ 风的边缘细节
    #         ③ 空洞暗色只留一点（保住"死灵"身份），不再抢主体

    # ① 起音：短促中高频 tick
    add_grain(buf, rng, 0.0, 6.0, 1400.0, 1.25, 0.80)

    # ② 主风层："嗖"——带通噪声 2000→480Hz 快速滑落；12ms 起音 + τ 0.065
    env_wind = [0.0] * n
    for i in range(n):
        t = i / SR
        env_wind[i] = (t / 0.012) if t < 0.012 else math.exp(-(t - 0.012) / 0.065)

    def fc_wind(t):
        return 420.0 + 1100.0 * math.exp(-t / 0.060)

    add_noise_layer(buf, rng, fc_wind, 0.95, env_wind, 2.3)

    # ③ 气息细节：宽频中高频 1700Hz（风边缘的"嘶"），低幅、稍晚 8ms 起
    env_breath = [0.0] * n
    for i in range(n):
        t = i / SR
        if t < 0.008:
            env_breath[i] = 0.0
        elif t < 0.018:
            env_breath[i] = ((t - 0.008) / 0.010) ** 2
        else:
            env_breath[i] = math.exp(-(t - 0.018) / 0.050)
    add_noise_layer(buf, rng, 1500.0, 0.85, env_breath, 0.32)

    # ④ 空洞暗色层：带通 520Hz（比主风低），τ 0.065，保住"阴冷/空洞"身份
    env_dark = exp_env(n, 0.006, 0.065)
    add_noise_layer(buf, rng, 520.0, 1.15, env_dark, 2.3)

    # ⑤ 空洞共鸣：两个非谐正弦（轻微，只做底，不抢风）
    add_sine(buf, 198.0, 158.0, 0.070, 0.08, attack=0.006, glide=0.09)
    add_sine(buf, 303.0, 242.0, 0.055, 0.04, attack=0.006, glide=0.09)

    # ⑥ 很轻的低频体感（不轰）
    add_sine(buf, 105.0, 70.0, 0.040, 0.07, attack=0.003, glide=0.04)

    # ⑦ 尾段几颗干涩的"骨沙"颗粒（低频段，不亮）
    for _ in range(8):
        t0 = rng.uniform(0.05, 0.26)
        dur = rng.uniform(1.5, 4.0)
        fc = rng.uniform(800.0, 1700.0)
        amp = rng.uniform(0.03, 0.07) * math.exp(-t0 / 0.14)
        add_grain(buf, rng, t0, dur, fc, 1.2, amp)

    return finalize(buf, target_rms=2300)


if __name__ == "__main__":
    os.makedirs(OUT_DIR, exist_ok=True)
    print("输出目录:", os.path.normpath(OUT_DIR))
    write_wav("MageFireCast", make_mage_cast())
    write_wav("MageFireBoom", make_mage_boom())
    write_wav("MageFireTail", make_mage_tail())
    write_wav("NecroCast", make_necro_cast())
