"""《霓虹巨兽》广播台词生成：BreezeBlue 文字转语音 → 按角色做音效处理 → Resources/Audio/vo_<语言>_<键>.wav
密钥：放在 ~/.unity/monster-tools/breeze_key.txt（只有本机用户可读，不在工程目录里、不会被打进包），或者环境变量 BREEZE_API_KEY。
用法：
    py3 Tools/voice_gen.py --list                    列出账号里的音色（不花额度）
    py3 Tools/voice_gen.py [--only start,leave1] [--dry]
  --dry 只列出要生成哪些、共多少字符，不发请求。
  每句的原始 MP3 存在 ArtSource/Voice/raw/<语言>_<键>.mp3，旁边的 .json 记着当时的文字 / 音色 / 语气提示；三样都没变就不重新请求（按字符计费）。
  每条只请求一次，失败不自动重试。
12-17 分四个角色（台词表里每句的 role），各用一个音色、各一套处理（纯 numpy）：
  cmd   防卫指挥官 —— 扩音器 / 城市喇叭：带通 350～3400Hz、轻微过载、空旷城市里的三道回声、开头一声“嘀”
  corp  霓虹动力集团 —— 企业公共广播：开头“叮——咚”两声钟琴提示音，频带宽（180～7000Hz）、轻压缩，大厅混响
  radio 警方 / 调度无线电 —— 对讲机：很窄（450～2700Hz）、削波更重、底下一层静电，开口前按键“咔”+ 一下噪声，说完松键一下噪声，没有回声
  news  新闻主播 —— 电视 / 电台插播：干净（120～8000Hz）、轻压缩、一点点房间感，开头三个音的新闻提示音"""
import sys, os, json, subprocess, pathlib, wave, urllib.request, argparse, ssl
import numpy as np
ROOT = pathlib.Path(__file__).resolve().parent.parent
RAW = ROOT / 'ArtSource' / 'Voice' / 'raw'; OUT = ROOT / 'Assets/_Monster' / 'Resources' / 'Audio'
ap = argparse.ArgumentParser(); ap.add_argument('--only', default=''); ap.add_argument('--lang', default=''); ap.add_argument('--force', action='store_true'); ap.add_argument('--dry', action='store_true'); ap.add_argument('--list', action='store_true'); ap.add_argument('--guidance', type=float, default=0.0)
a = ap.parse_args()
# 12-19 最终定稿四角色配置（中/英双语全套）：
#   1. 指挥官（cmd）：中文 = 星舰指挥官 (voc_q8d8a99gxa7f，沉稳中年威严铿锵)，英文 = Brock (voc_tqhb3hb57zem)
#   2. 无线电（radio）：中文 = 深思先生 (voc_reys5un5t4ed，原版男声)，英文 = Brock (voc_tqhb3hb57zem)
#   3. 集团女声（corp，强气场冷厉果断）：中文 = 睿智决策者 (voc_6sw953cf48q3)，英文 = Aurora (voc_m3judp35tt5c)
#   4. 新闻女主播（news，紧张急迫清晰）：中文 = 知绘小姐 (voc_rc894j8q2auu)，英文 = Alma (voc_6t4xfzxkq25c)
MALE_EN = 'voc_tqhb3hb57zem'
INS_MALE_EN = 'Stern, slightly angry, forceful and urgent'
ROLES = {
    'cmd': dict(zh='voc_q8d8a99gxa7f', en=MALE_EN,
                ins_zh='沉稳威严、铿锵有力、严肃紧迫、吐字干脆地指挥喊话',
                ins_en=INS_MALE_EN, guidance=1.15),
    'radio': dict(zh='voc_reys5un5t4ed', en=MALE_EN,
                  ins_zh='紧张急促、咬字清晰、沉稳有力地无线电调度',
                  ins_en=INS_MALE_EN, guidance=1.15),
    'corp': dict(zh='voc_6sw953cf48q3', en='voc_m3judp35tt5c',
                 ins_zh='冷厉果断、气场强硬、语速明快紧凑地发出警告',
                 ins_en='Cold, stern, forceful and brisk corporate warning', guidance=1.25),
    'news': dict(zh='voc_rc894j8q2auu', en='voc_6t4xfzxkq25c',
                 ins_zh='紧张急迫、有力清晰、语速紧凑地突发播报',
                 ins_en='Urgent, tense, crisp and energetic breaking news', guidance=1.2),
}
CTX = ssl.create_default_context(cafile='/etc/ssl/cert.pem') if os.path.exists('/etc/ssl/cert.pem') else ssl.create_default_context()
def api_key():
    k = os.environ.get('BREEZE_API_KEY', '').strip()
    f = pathlib.Path.home() / '.unity' / 'monster-tools' / 'breeze_key.txt'
    if not k and f.exists(): k = f.read_text(encoding='utf-8').strip()
    return k
if a.list:
    key = api_key()
    if not key: sys.exit('还没有填密钥：~/.unity/monster-tools/breeze_key.txt')
    try:
        data = json.loads(urllib.request.urlopen(urllib.request.Request('https://api.breeze.blue/v1/voices?page_size=100', headers={'xi-api-key': key}), timeout=60, context=CTX).read())
    except Exception as e:
        sys.exit(f'列音色失败：{type(e).__name__} {getattr(e, "code", "")}')
    voices = data.get('voices', data if isinstance(data, list) else [])
    print(f'共 {len(voices)} 个音色')
    for v in voices: print(' ', v.get('voice_id'), '|', v.get('name'), '|', (v.get('description') or '')[:80].replace('\n', ' '))
    sys.exit(0)
lines = {k: v for k, v in json.load(open(ROOT / 'Tools' / 'voice_lines.json', encoding='utf-8')).items() if not k.startswith('_')}
only = set(x for x in a.only.split(',') if x)
def spec(k, lang):
    v = lines[k]; r = ROLES[v.get('role', 'cmd')]
    g = a.guidance if a.guidance > 0 else r.get('guidance', 1.2)
    return dict(text=v[lang], voice=r[lang], ins=v.get('ins_' + lang) or r['ins_' + lang], role=v.get('role', 'cmd'), guidance=g)
def fresh(k, lang):
    m = RAW / f'{lang}_{k}.json'; s = spec(k, lang)
    if not (RAW / f'{lang}_{k}.mp3').exists() or not m.exists(): return False
    o = json.loads(m.read_text(encoding='utf-8'))
    return o.get('text') == s['text'] and o.get('voice') == s['voice'] and o.get('ins') == s['ins'] and o.get('guidance') == s['guidance']
langs = [x for x in a.lang.split(',') if x] if a.lang else ['zh', 'en']
jobs = [(k, lang) for k in lines for lang in langs if not only or k in only]
todo = jobs if a.force else [(k, lang) for k, lang in jobs if not fresh(k, lang)]
print(f'台词 {len(lines)} 条；本次涉及 {len(jobs)} 句，其中要新请求 {len(todo)} 句，共 {sum(len(lines[k][lang]) for k, lang in todo)} 字符')
for k, lang in todo: print(f'   {lang}_{k} [{spec(k, lang)["role"]}]')
if a.dry: sys.exit(0)
key = api_key()
if todo and not key: sys.exit('还没有填密钥：~/.unity/monster-tools/breeze_key.txt')
RAW.mkdir(parents=True, exist_ok=True)
for k, lang in todo:
    s = spec(k, lang)
    body = {'text': s['text'], 'language_code': lang, 'model_id': 'breeze-tts-2', 'instructions': s['ins'], 'voice_settings': {'guidance_scale': s['guidance']}}
    req = urllib.request.Request(f'https://api.breeze.blue/v1/text-to-speech/{s["voice"]}?output_format=mp3_24000_64', data=json.dumps(body).encode(), headers={'xi-api-key': key, 'Content-Type': 'application/json'}, method='POST')
    try:
        buf = urllib.request.urlopen(req, timeout=120, context=CTX).read()
    except Exception as e:
        print(f'  × {lang}_{k} 请求失败（不重试）：{type(e).__name__} {getattr(e, "code", "")}'); continue
    if len(buf) < 500: print(f'  × {lang}_{k} 返回的不是有效音频'); continue
    (RAW / f'{lang}_{k}.mp3').write_bytes(buf)
    (RAW / f'{lang}_{k}.json').write_text(json.dumps(s, ensure_ascii=False), encoding='utf-8')
    print(f'  √ {lang}_{k}  {len(buf) // 1024}KB')

# ───── 音效处理（12-19 温和保真版：保留原声一致声纹 + 轻微临场提亮） ─────
def band(x, sr, lo, hi, order=4):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / sr)
    g = 1 / np.sqrt(1 + (lo / np.maximum(f, 1)) ** order) / np.sqrt(1 + (f / hi) ** order)
    return np.fft.irfft(X * g, len(x))
def presence(x, sr, center=2600.0, boost=0.25):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / sr)
    bell = np.exp(-0.5 * ((f - center) / 900.0) ** 2)
    return np.fft.irfft(X * (1.0 + boost * bell), len(x))
def norm(x, k=1.0): return x / (np.max(np.abs(x)) or 1) * k
def comp(x, drive): return np.tanh(x * drive) / np.tanh(drive)
def taps(x, sr, pairs, tail):
    y = np.concatenate([x, np.zeros(int(sr * tail))])
    for d, g in pairs:
        n = int(sr * d); y[n:] += np.concatenate([x, np.zeros(int(sr * tail))])[:len(y) - n] * g
    return y
def tone(sr, f, dur, decay, harm=((1, 1),), amp=0.5):
    t = np.arange(int(sr * dur)) / sr
    s = sum(g * np.sin(2 * np.pi * f * h * t) for h, g in harm)
    return s * np.exp(-t / decay) * np.minimum(1, t / 0.004) * amp
def cmd(x, sr):
    # 放宽低频到 130Hz 保留成熟男声胸腔浑厚感，轻提中高频不发尖
    x = norm(presence(band(x, sr, 130, 4800, 4), sr, 2500, 0.14)); x = comp(x, 1.40)
    y = taps(x, sr, ((0.095, 0.18), (0.20, 0.09)), 0.30)
    t = np.arange(int(sr * 0.13)) / sr
    beep = np.sin(2 * np.pi * 1120 * t) * np.minimum(1, t / 0.005) * np.minimum(1, (0.13 - t) / 0.03) * 0.38
    return norm(np.concatenate([beep, np.zeros(int(sr * 0.07)), y]), 0.86)
def corp(x, sr):
    x = norm(presence(band(x, sr, 150, 7600, 4), sr, 2800, 0.25)); x = comp(x, 1.40)
    rng = np.random.default_rng(7)   # 干脆利落的大厅短反射
    pairs = [(d, 0.14 * np.exp(-d / 0.24) * rng.uniform(0.6, 1.0)) for d in np.sort(rng.uniform(0.025, 0.55, 16))]
    y = band(taps(x, sr, pairs, 0.55), sr, 140, 7800, 4)
    bell = ((1, 1), (2.76, 0.25), (5.4, 0.08))   # 利落 0.78s 双音钟琴
    chime = tone(sr, 1046.5, 0.34, 0.22, bell)
    dong = tone(sr, 784.0, 0.52, 0.32, bell)
    ch = np.zeros(int(sr * 0.78)); ch[:len(chime)] += chime; o = int(sr * 0.26); ch[o:o + len(dong)] += dong[:len(ch) - o]
    y = np.concatenate([ch * 0.48 / (np.max(np.abs(ch)) or 1), np.zeros(int(sr * 0.03)), norm(y)])
    return norm(y, 0.86)
def radio(x, sr):
    # 放宽低频到 200Hz 保留人声自然厚度，只留轻微对讲机轮廓与按键声
    rng = np.random.default_rng(3)
    x = norm(presence(band(x, sr, 200, 3500, 4), sr, 2200, 0.14)); x = comp(x, 1.55)
    def burst(d, k): n = int(sr * d); e = np.linspace(1, 0, n) ** 1.5; return band(rng.normal(0, 1, n), sr, 900, 4200) * e * k
    click = np.zeros(int(sr * 0.012)); click[:30] = np.linspace(0.65, 0, 30)
    y = np.concatenate([click, burst(0.09, 0.20), np.zeros(int(sr * 0.035)), x, np.zeros(int(sr * 0.045)), burst(0.13, 0.26)])
    hiss = band(rng.normal(0, 1, len(y)), sr, 1200, 3800) * 0.016
    return norm(band(y + hiss, sr, 180, 3800, 4), 0.85)
def news(x, sr):
    x = norm(presence(band(x, sr, 120, 8200, 4), sr, 2800, 0.22)); x = comp(x, 1.25)
    y = taps(x, sr, ((0.012, 0.04), (0.027, 0.02)), 0.08)
    sting = np.zeros(int(sr * 0.65))
    for i, f in enumerate((659.3, 784.0, 1046.5)):                         # 新闻提示音：三个音往上走
        s = tone(sr, f, 0.45, 0.16, ((1, 1), (2, 0.3), (3, 0.1)), 0.42); o = int(sr * 0.12 * i); sting[o:o + len(s)] += s[:len(sting) - o]
    return norm(np.concatenate([norm(sting, 0.45), np.zeros(int(sr * 0.06)), norm(y)]), 0.86)
FX = dict(cmd=cmd, corp=corp, radio=radio, news=news)
def clean_pauses(x, sr, role='cmd'):
    # 12-19 裁掉首尾多余空白，收紧过长停顿，并自动裁除句尾低能量孤立呼气/杂音（不伤“完毕/Over”等正常强收尾词）
    win = max(1, int(sr * 0.018))
    rms = np.sqrt(np.convolve(x * x, np.ones(win) / win, mode='same'))
    peak_rms = float(np.max(rms)) or 1.0
    th = max(0.010, peak_rms * 0.042)
    voiced = rms > th
    idx = np.where(voiced)[0]
    if len(idx) == 0: return x
    # 提取全部语音岛，检测末尾是否为低能量孤立呼吸/语气尾音
    islands, i, n_all = [], 0, len(voiced)
    while i < n_all:
        if voiced[i]:
            j = i
            while j < n_all and voiced[j]: j += 1
            islands.append((i, j)); i = j
        else:
            i += 1
    while len(islands) >= 2:
        prev_end = islands[-2][1]
        cur_s, cur_e = islands[-1]
        gap = (cur_s - prev_end) / sr
        dur = (cur_e - cur_s) / sr
        tail_rms = float(np.max(rms[cur_s:cur_e]))
        # 句尾隔了 >=0.16s 又冒出一小坨很轻(<32%主音量)且短(<0.38s)的呼吸/语气词 -> 裁掉
        if gap >= 0.16 and dur < 0.38 and tail_rms < peak_rms * 0.32:
            islands.pop()
        else:
            break
    pad_l, pad_r = int(sr * 0.03), int(sr * 0.045)
    s0 = max(0, islands[0][0] - pad_l)
    s1 = min(len(x), islands[-1][1] + pad_r)
    x = x[s0:s1]
    voiced = voiced[s0:s1]
    out, i, n = [], 0, len(x)
    max_gap = int(sr * (0.24 if role == 'corp' else 0.30))
    keep_gap = int(sr * (0.20 if role == 'corp' else 0.22))
    xf = int(sr * 0.010)
    while i < n:
        if voiced[i]:
            j = i
            while j < n and voiced[j]: j += 1
            out.append(x[i:j]); i = j
        else:
            j = i
            while j < n and not voiced[j]: j += 1
            seg = x[i:j]
            if len(seg) > max_gap and i > 0 and j < n:
                h = keep_gap // 2
                head, tail = seg[:h].copy(), seg[-h:].copy()
                if xf > 0 and h > xf:
                    w = np.linspace(1.0, 0.0, xf)
                    head[-xf:] *= w; tail[:xf] *= (1.0 - w)
                out.append(np.concatenate([head, tail]))
            else:
                out.append(seg)
            i = j
    return np.concatenate(out) if out else x

n = 0
for k, lang in jobs:
    mp3 = RAW / f'{lang}_{k}.mp3'
    if not mp3.exists(): print(f'  ! 缺 {mp3.name}'); continue
    tmp = RAW / (mp3.stem + '.tmp.wav')
    subprocess.run(['afconvert', '-f', 'WAVE', '-d', 'LEI16@24000', '-c', '1', str(mp3), str(tmp)], check=True)
    with wave.open(str(tmp)) as w: sr = w.getframerate(); x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(float) / 32768
    tmp.unlink(); role = spec(k, lang)['role']; x = clean_pauses(x, sr, role); y = FX[role](x, sr)
    with wave.open(str(OUT / f'vo_{lang}_{k}.wav'), 'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes((y * 32767).astype(np.int16).tobytes())
    n += 1
print(f'已处理 {n} 条 → {OUT}')
