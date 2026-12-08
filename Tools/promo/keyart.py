#!/usr/bin/env python3
"""《霓虹巨兽》海报排字：AI 主视觉（Tripo banana_pro，模型不画字）+ 游戏标题招牌同一套霓虹灯管字（Resources/Title/sign_letters_zh|en，原样）
+ 自加的两层霓虹辉光 + TRIPO 标志与“Tripo XR 出品”。品牌规则：标志只有 TRIPO；品牌字体 Outfit；“出品”用思源黑体。
用法：keyart.py <主视觉> <输出.jpg> [--cx 0.25 --cy 0.3 --tw 1000 --en 0.62 --veil 0.45 --crop-y 0.5 --credit-x 0.045 --credit-y 0.93 --credit-align left|right --no-en]"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
W, H = 2560, 1440
argv = sys.argv[1:]
pos = [a for i, a in enumerate(argv) if not a.startswith('--') and (i == 0 or not argv[i - 1].startswith('--') or argv[i - 1] == '--no-en')]
opt = {argv[i][2:]: argv[i + 1] for i in range(len(argv) - 1) if argv[i].startswith('--') and argv[i] != '--no-en'}
src, out = pos[:2]
F = lambda k, d: float(opt.get(k, d))

bg = Image.open(src).convert('RGB')
s = max(W / bg.width, H / bg.height)
bg = bg.resize((round(bg.width * s), round(bg.height * s)), Image.LANCZOS)
l, t = (bg.width - W) // 2, round((bg.height - H) * F('crop-y', 0.5))
img = bg.crop((l, t, l + W, t + H)).convert('RGBA')

def tight(im, thr=8):
    a = np.asarray(im)[..., 3]; ys, xs = np.where(a > thr)
    return im.crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))

T = os.path.join(ROOT, 'Assets/_Monster/Resources/Title')
zh = tight(Image.open(os.path.join(T, 'sign_letters_zh.png')).convert('RGBA'))
# 英文字层底下自带一道浪花：按“空行”切开，只要字（NEON / BEHEMOTH 两行）
en = Image.open(os.path.join(T, 'sign_letters_en.png')).convert('RGBA')
a = np.asarray(en)[..., 3] > 8; rows = np.where(a.any(1))[0]
gaps = [(rows[i], rows[i + 1]) for i in range(len(rows) - 1) if rows[i + 1] - rows[i] > 20]
cut = gaps[-1][0] + 1 if gaps else en.height
en = tight(en.crop((0, 0, en.width, cut)))

tw = int(F('tw', 1000))
zh = zh.resize((tw, round(zh.height * tw / zh.width)), Image.LANCZOS)
blocks = [zh]
if 'no-en' not in argv:
    ew = round(tw * F('en', 0.62)); en = en.resize((ew, round(en.height * ew / en.width)), Image.LANCZOS); blocks.append(en)
gap = round(zh.height * F('gap', 0.10))
bw = max(b.width for b in blocks); bh = sum(b.height for b in blocks) + gap * (len(blocks) - 1)
title = Image.new('RGBA', (bw, bh), (0, 0, 0, 0)); y = 0
for b in blocks:
    title.alpha_composite(b, ((bw - b.width) // 2, y)); y += b.height + gap
tx, ty = round(F('cx', 0.25) * W - bw / 2), round(F('cy', 0.3) * H - bh / 2)

# 标题后面压一层暗晕（只压主视觉，保证亮处也读得出）
if F('veil', 0.45) > 0:
    veil = Image.new('L', (W, H), 0)
    ImageDraw.Draw(veil).ellipse((tx - 120, ty - 80, tx + bw + 120, ty + bh + 90), fill=round(255 * F('veil', 0.45)))
    veil = veil.filter(ImageFilter.GaussianBlur(140))
    img = Image.composite(Image.new('RGBA', (W, H), (8, 4, 20, 255)), img, veil)

# 霓虹辉光：字层本身的颜色模糊两档，加色叠在底图上（灯管照亮周围的空气）
layer = Image.new('RGBA', (W, H), (0, 0, 0, 0)); layer.alpha_composite(title, (tx, ty))
rgb = np.asarray(layer).astype(np.float32); al = rgb[..., 3:4] / 255
lit = Image.fromarray(np.clip(rgb[..., :3] * al, 0, 255).astype(np.uint8))
glow = np.zeros((H, W, 3), np.float32)
for r, k in ((18, 0.9), (60, 0.75), (150, 0.55)):
    glow += np.asarray(lit.filter(ImageFilter.GaussianBlur(r))).astype(np.float32) * k * F('glow', 1.0)
base = np.asarray(img).astype(np.float32)
base[..., :3] = 255 - (255 - base[..., :3]) * (1 - np.clip(glow, 0, 255) / 255)   # 滤色叠加，不会过曝成白块
img = Image.fromarray(base.astype(np.uint8), 'RGBA')
img.alpha_composite(layer)

# 署名：TRIPO 标志 + 细竖线 + “Tripo XR 出品”
B = os.path.join(ROOT, 'ArtSource/Brand/raw')
logo = Image.open(os.path.join(B, 'tripo_logo_h_800_white.png')).convert('RGBA'); logo = tight(logo)
lh = int(F('logo-h', 54)); logo = logo.resize((round(logo.width * lh / logo.height), lh), Image.LANCZOS)
fs = int(F('credit-size', 38))
f_lat = ImageFont.truetype(os.path.join(ROOT, 'ArtSource/Fonts/Outfit[wght].ttf'), fs)
try: f_lat.set_variation_by_axes([500])
except Exception: pass
f_cjk = ImageFont.truetype(os.path.join(ROOT, 'ArtSource/Fonts/NotoSansSC-Bold.otf'), round(fs * 0.94))
t1, t2 = 'Tripo XR ', '出品'; w1 = f_lat.getlength(t1); w2 = f_cjk.getlength(t2); g = 24
cw = logo.width + g * 2 + 3 + round(w1 + w2) + 8; ch = lh + 12
credit = Image.new('RGBA', (cw, ch), (0, 0, 0, 0)); credit.alpha_composite(logo, (0, 6))
d = ImageDraw.Draw(credit); x = logo.width + g
d.rectangle((x, 6 + round(lh * 0.2), x + 2, 6 + round(lh * 0.8)), fill=(255, 255, 255, 160)); x += 3 + g
d.text((x, 6 + lh / 2), t1, font=f_lat, fill=(255, 255, 255, 242), anchor='lm')
d.text((x + w1, 6 + lh / 2 + fs * 0.02), t2, font=f_cjk, fill=(255, 255, 255, 242), anchor='lm')
kx, ky = F('credit-x', 0.045), F('credit-y', 0.93)
cx_ = round(kx * W) if opt.get('credit-align', 'left') == 'left' else round(W - kx * W - cw)
cy_ = round(ky * H - ch / 2)
sh = Image.new('RGBA', (W, H), (0, 0, 0, 0)); sh.alpha_composite(credit, (cx_, cy_))
shadow = Image.new('RGBA', (W, H), (0, 0, 0, 0)); shadow.putalpha(sh.split()[3].point(lambda v: v * 0.55).filter(ImageFilter.GaussianBlur(10)))
img.alpha_composite(shadow); img.alpha_composite(sh)
img.convert('RGB').save(out, quality=94)
print(out, 'title box', (tx, ty, bw, bh), 'credit', (cx_, cy_, cw, ch))
