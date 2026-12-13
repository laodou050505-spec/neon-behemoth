"""《霓虹巨兽》场景二霓虹港湾补充音效（12-12）：全部程序合成（numpy），原创、无任何采样和版权素材。
    python3 Tools/audio_synth_docks.py <输出目录>
sfx_horn 货轮汽笛（2-1 开场：远处海面一声长鸣，两个低音叠成的和音，带港湾回声）/ sfx_creak 集装箱被手勾住时的金属吱呀"""
import sys, wave, pathlib
import numpy as np
SR = 44100
OUT = pathlib.Path(sys.argv[1]); OUT.mkdir(parents=True, exist_ok=True)
rng = np.random.default_rng(1212)
def t_(d): return np.arange(int(SR * d)) / SR
def lpf(x, cut):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR); X[f > cut] = 0; return np.fft.irfft(X, len(x))
def bpf(x, lo, hi):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR); X[(f < lo) | (f > hi)] = 0; return np.fft.irfft(X, len(x))
def noise(n): return rng.standard_normal(n)
def save(name, x, gain=0.8):
    x = np.asarray(x, float); x = x / (np.max(np.abs(x)) or 1) * gain
    with wave.open(str(OUT / f'{name}.wav'), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x * 32767).astype(np.int16).tobytes())
    print(name, round(len(x) / SR, 2), 's')
def echo(x, delays, gains):
    out = x.copy()
    for d, g in zip(delays, gains):
        k = int(d * SR); out[k:] += x[:len(x) - k] * g
    return out
def horn():           # 汽笛：87 / 110 Hz 两个锯齿波（谐波丰富的铜管味）慢起、拖长，再低通成“隔着海”的闷；后面两道港湾回声
    d = 5.2; n = int(SR * d); t = t_(d)
    body = np.zeros(n)
    for f0, a in [(87.3, 1.0), (110.0, 0.8)]:
        f = f0 * (1 + 0.004 * np.sin(2 * np.pi * 0.7 * t))   # 一点点颤
        ph = np.cumsum(f) / SR
        saw = 2 * (ph % 1) - 1
        body += saw * a
    on = np.clip(t / 0.35, 0, 1) * np.clip((3.0 - t) / 0.6, 0, 1)   # 0.35 秒起、响到 2.4 秒、0.6 秒收
    breath = lpf(noise(n), 900) * 0.06                              # 气流声
    x = lpf((body + breath) * on, 700)
    x = echo(x, [0.42, 0.95], [0.35, 0.18])                         # 对岸楼群回来的两道回声
    return x * np.clip((d - t) / 1.2, 0, 1)
def creak():          # 金属吱呀：一条音高慢慢起伏的带通噪声（钢缆和箱角摩擦），0.8 秒
    d = 0.8; n = int(SR * d); t = t_(d)
    f = 420 + 160 * np.sin(2 * np.pi * 1.6 * t) + 60 * np.sin(2 * np.pi * 5.3 * t)
    tone = np.sin(2 * np.pi * np.cumsum(f) / SR) * (0.6 + 0.4 * np.sin(2 * np.pi * 23 * t))   # 一顿一顿的摩擦
    grit = bpf(noise(n), 300, 2200) * 0.35
    e = np.clip(t / 0.06, 0, 1) * np.clip((d - t) / 0.25, 0, 1)
    return (tone + grit) * e
save('sfx_horn', horn(), 0.85); save('sfx_creak', creak(), 0.55)
