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
ap = argparse.ArgumentParser(); ap.add_argument('--only', default=''); ap.add_argument('--lang', default=''); ap.add_argument('--force', action='store_true'); ap.add_argument('--dry', action='store_true'); ap.add_argument('--list', action='store_true'); ap.add_argument('--guidance', type=float, default=1.9)
a = ap.parse_args()
# 12-19 三角色绝对统一音色方案（全部男声回归最初 MR 原版深思先生 voc_reys5un5t4ed，集团女声统一香农小姐，新闻主播统一知绘小姐）：
# 使用简洁纯粹的正向指令 + 稳态 guidance=1.9，彻底杜绝否定词诱发的怪腔/叹气与跨批次音色漂移。
MALE_ZH = 'voc_reys5un5t4ed'
ROLES = {
    'cmd': dict(zh=MALE_ZH, en='voc_tqhb3hb57zem',
                ins_zh='防卫指挥官通过城市应急广播朝巨兽喊话：沉稳有力的成年男声，洪亮严厉、语速紧凑利落、吐字干脆、每句斩钉截铁，像真实的战时防空应急广播。',
                ins_en='A defense commander shouting urgent combat orders through a city loudspeaker: loud, stern, authoritative male voice, brisk urgent pace within each sentence with clear natural pauses between sentences, never slow or monotone'),
    'corp': dict(zh='voc_b86bfwct4cjn', en='voc_b86bfwct4cjn',
                 ins_zh='大型能源集团应急大厅播报女声：标准普通话，声音清冷克制、果断威严、咬字清晰流畅，节奏平稳略紧，像真实的机场与集团高危戒严通告。',
                 ins_en='A cool, crisp, authoritative female corporate crisis announcer delivering a high-alert emergency lockdown notice: brisk, tight pace inside each sentence with clean natural pauses between sentences, tense and commanding'),
    'radio': dict(zh=MALE_ZH, en='voc_p63pbjfvsuwb',
                  ins_zh='防卫指挥官通过战术无线电对讲机向各单位下达紧急指令：沉稳有力的成年男声，紧凑急促、吐字干脆利落、充满战时紧迫感，末尾完毕干脆收尾。',
                  ins_en='A tense male police tactical radio dispatcher on a live combat channel: fast, urgent, clipped short orders within each phrase, clear brief tactical pauses between sentences, crisp "over" at the end'),
    'news': dict(zh='voc_rc894j8q2auu', en='voc_rc894j8q2auu',
                 ins_zh='电视台突发事件直播新闻女主播：标准普通话新闻播音腔，声音端庄清晰、干脆流畅、语速适中偏快、带着突发险情的专业紧张感，句间停顿自然利落。',
                 ins_en='A sharp, articulate female TV breaking-news anchor reporting a live city disaster: brisk fluent broadcast pace with genuine urgency inside each sentence, clear professional pauses between sentences'),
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
    return dict(text=v[lang], voice=r[lang], ins=v.get('ins_' + lang) or r['ins_' + lang], role=v.get('role', 'cmd'))
def fresh(k, lang):
    m = RAW / f'{lang}_{k}.json'; s = spec(k, lang)
    if not (RAW / f'{lang}_{k}.mp3').exists() or not m.exists(): return False
    o = json.loads(m.read_text(encoding='utf-8'))
    return o.get('text') == s['text'] and o.get('voice') == s['voice'] and o.get('ins') == s['ins']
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
    body = {'text': s['text'], 'language_code': lang, 'model_id': 'breeze-tts-2', 'instructions': s['ins'], 'voice_settings': {'guidance_scale': a.guidance}}
    req = urllib.request.Request(f'https://api.breeze.blue/v1/text-to-speech/{s["voice"]}?output_format=mp3_24000_64', data=json.dumps(body).encode(), headers={'xi-api-key': key, 'Content-Type': 'application/json'}, method='POST')
    try:
        buf = urllib.request.urlopen(req, timeout=120, context=CTX).read()
    except Exception as e:
        print(f'  × {lang}_{k} 请求失败（不重试）：{type(e).__name__} {getattr(e, "code", "")}'); continue
    if len(buf) < 500: print(f'  × {lang}_{k} 返回的不是有效音频'); continue
    (RAW / f'{lang}_{k}.mp3').write_bytes(buf)
    (RAW / f'{lang}_{k}.json').write_text(json.dumps(s, ensure_ascii=False), encoding='utf-8')
    print(f'  √ {lang}_{k}  {len(buf) // 1024}KB')

# ───── 音效处理 ─────
def band(x, sr, lo, hi, order=6):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / sr)
    g = 1 / np.sqrt(1 + (lo / np.maximum(f, 1)) ** order) / np.sqrt(1 + (f / hi) ** order)
    return np.fft.irfft(X * g, len(x))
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
    x = norm(band(x, sr, 350, 3400)); x = comp(x, 2.6)
    y = taps(x, sr, ((0.11, 0.32), (0.23, 0.18), (0.41, 0.08)), 0.5)
    t = np.arange(int(sr * 0.16)) / sr
    beep = np.sin(2 * np.pi * 1180 * t) * np.minimum(1, t / 0.005) * np.minimum(1, (0.16 - t) / 0.03) * 0.5
    y = np.concatenate([beep, np.zeros(int(sr * 0.09)), y]); y = band(y, sr, 300, 3600)
    return norm(y, 0.85)
def corp(x, sr):
    x = norm(band(x, sr, 180, 7000, 4)); x = comp(x, 1.5)
    rng = np.random.default_rng(7)   # 大厅混响：一串越来越密、越来越弱的反射
    pairs = [(d, 0.22 * np.exp(-d / 0.32) * rng.uniform(0.6, 1.0)) for d in np.sort(rng.uniform(0.03, 0.9, 26))]
    y = band(taps(x, sr, pairs, 1.0), sr, 150, 7500, 4)
    bell = ((1, 1), (2.76, 0.25), (5.4, 0.08))   # 钟琴：基音 + 两个不和谐泛音
    chime = np.concatenate([tone(sr, 1046.5, 0.55, 0.35, bell), np.zeros(int(sr * 0.0))])
    dong = tone(sr, 784.0, 1.1, 0.6, bell)
    ch = np.zeros(int(sr * 1.5)); ch[:len(chime)] += chime; o = int(sr * 0.42); ch[o:o + len(dong)] += dong[:len(ch) - o]
    ch = taps(ch, sr, ((0.12, 0.25), (0.27, 0.14), (0.5, 0.07)), 0.6)
    y = np.concatenate([ch * 0.55 / (np.max(np.abs(ch)) or 1), np.zeros(int(sr * 0.05)), norm(y)])
    return norm(y, 0.82)
def radio(x, sr):
    rng = np.random.default_rng(3)
    x = norm(band(x, sr, 450, 2700, 8)); x = comp(x, 4.0)
    x = np.round(x * 48) / 48                                              # 轻微数码颗粒
    def burst(d, k): n = int(sr * d); e = np.linspace(1, 0, n) ** 1.5; return band(rng.normal(0, 1, n), sr, 900, 5000) * e * k
    click = np.zeros(int(sr * 0.012)); click[:30] = np.linspace(0.9, 0, 30)
    y = np.concatenate([click, burst(0.14, 0.35), np.zeros(int(sr * 0.05)), x, np.zeros(int(sr * 0.06)), burst(0.22, 0.45)])
    hiss = band(rng.normal(0, 1, len(y)), sr, 1200, 4500) * 0.035           # 一直在的底噪
    y = y + hiss
    return norm(band(y, sr, 300, 3400), 0.8)
def news(x, sr):
    x = norm(band(x, sr, 120, 8000, 4)); x = comp(x, 1.3)
    y = taps(x, sr, ((0.012, 0.06), (0.027, 0.035)), 0.1)
    sting = np.zeros(int(sr * 0.75))
    for i, f in enumerate((659.3, 784.0, 1046.5)):                         # 新闻提示音：三个音往上走
        s = tone(sr, f, 0.5, 0.18, ((1, 1), (2, 0.3), (3, 0.1)), 0.45); o = int(sr * 0.13 * i); sting[o:o + len(s)] += s[:len(sting) - o]
    y = np.concatenate([norm(sting, 0.5), np.zeros(int(sr * 0.08)), norm(y)])
    return norm(y, 0.85)
FX = dict(cmd=cmd, corp=corp, radio=radio, news=news)
def clean_pauses(x, sr):
    # 12-19 温和修整原声首尾多余空白，并把句间超过 0.36s 的异常长停顿平滑收紧到 ~0.24s（不吞字头字尾，保留自然断句）
    win = max(1, int(sr * 0.015))
    rms = np.sqrt(np.convolve(x * x, np.ones(win) / win, mode='same'))
    th = max(0.008, float(np.max(rms)) * 0.032)
    voiced = rms > th
    idx = np.where(voiced)[0]
    if len(idx) == 0: return x
    pad_l, pad_r = int(sr * 0.035), int(sr * 0.06)
    s0, s1 = max(0, idx[0] - pad_l), min(len(x), idx[-1] + pad_r)
    x = x[s0:s1]
    voiced = voiced[s0:s1]
    out, i, n = [], 0, len(x)
    max_gap, keep_gap, xf = int(sr * 0.36), int(sr * 0.24), int(sr * 0.012)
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
    tmp.unlink(); x = clean_pauses(x, sr); y = FX[spec(k, lang)['role']](x, sr)
    with wave.open(str(OUT / f'vo_{lang}_{k}.wav'), 'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes((y * 32767).astype(np.int16).tobytes())
    n += 1
print(f'已处理 {n} 条 → {OUT}')
