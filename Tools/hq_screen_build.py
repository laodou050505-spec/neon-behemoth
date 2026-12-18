"""总部大屏 1024x1024 LED 画面生成（12-18 第 6 步：解决图 6 总部大屏无设计的问题）
输出到 ArtSource/Signs/hq_screen/：
  hq_corp_zh.png / hq_corp_en.png    常态企业标志 / 电网监控广播
  hq_alert_zh.png / hq_alert_en.png  警戒状态：红黑斜纹警示、扫描线、防线警告
"""
import math, pathlib
from PIL import Image, ImageDraw, ImageFont

ROOT = pathlib.Path('/Users/ld/Documents/ChatGPT/MonsterCity')
OUT = ROOT / 'ArtSource/Signs/hq_screen'
OUT.mkdir(parents=True, exist_ok=True)
FONTS = ROOT / 'Assets/_Monster/Art/Fonts'

def font(name, sz):
    return ImageFont.truetype(str(FONTS / name), sz)

def draw_stripes(d, x0, y0, x1, y1, c1, c2, step=36):
    d.rectangle([x0, y0, x1, y1], fill=c1)
    h = y1 - y0
    for x in range(x0 - h, x1 + h, step * 2):
        d.polygon([(x, y1), (x + step, y1), (x + step + h, y0), (x + h, y0)], fill=c2)

def draw_led_grid(img, strength=42):
    # 柔和半透明 LED 扫描线（alpha_composite，不切碎笔画、不产生强摩尔纹）
    W, H = img.size
    ov = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    od = ImageDraw.Draw(ov)
    for y in range(0, H, 8):
        od.rectangle([0, y, W, y + 1], fill=(0, 0, 0, strength))
    img.alpha_composite(ov)

def draw_hex_emblem(d, cx, cy, R, col_main, col_acc, alert=False):
    # 霓虹动力集团六边形核心徽记（干净硬朗工业标志，非通用科技圈）
    pts_out = [(cx + R * math.cos(math.radians(60 * i - 30)), cy + R * math.sin(math.radians(60 * i - 30))) for i in range(6)]
    pts_in = [(cx + R * 0.72 * math.cos(math.radians(60 * i - 30)), cy + R * 0.72 * math.sin(math.radians(60 * i - 30))) for i in range(6)]
    d.polygon(pts_out, outline=col_main, width=10)
    d.polygon(pts_in, outline=col_acc, width=5)
    # 中心闪电/能量柱符号
    if alert:
        # 粗感叹号警示核心
        d.polygon([(cx - 18, cy - R * 0.42), (cx + 18, cy - R * 0.42), (cx + 10, cy + R * 0.14), (cx - 10, cy + R * 0.14)], fill=col_main)
        d.rectangle([cx - 15, cy + R * 0.24, cx + 15, cy + R * 0.42], fill=col_main)
    else:
        bolt = [
            (cx + 14, cy - R * 0.46),
            (cx - 32, cy + 8),
            (cx - 2, cy + 8),
            (cx - 16, cy + R * 0.48),
            (cx + 34, cy - 10),
            (cx + 4, cy - 10),
        ]
        d.polygon(bolt, fill=col_main)

def center_text(d, y, text, f, fill, W=1024):
    bb = f.getbbox(text)
    tw, th = bb[2] - bb[0], bb[3] - bb[1]
    d.text(((W - tw) // 2 - bb[0], y - th // 2 - bb[1]), text, font=f, fill=fill)

def make_corp(lang):
    W, H = 1024, 1024
    im = Image.new('RGBA', (W, H), (10, 14, 28, 255))
    d = ImageDraw.Draw(im)
    # 细暗蓝坐标格底
    for x in range(64, W, 64):
        d.line([(x, 88), (x, H - 88)], fill=(20, 34, 62, 160), width=2)
    for y in range(128, H - 88, 64):
        d.line([(36, y), (W - 36, y)], fill=(20, 34, 62, 160), width=2)

    # 顶栏与底栏企业色带
    d.rectangle([0, 0, W, 86], fill=(18, 30, 56, 255))
    d.rectangle([0, 82, W, 88], fill=(56, 232, 255, 255))
    d.rectangle([0, H - 88, W, H], fill=(16, 24, 46, 255))
    d.rectangle([0, H - 92, W, H - 86], fill=(255, 72, 174, 255))

    f_top = font('NotoSansSC-Bold.otf', 34)
    top_txt = 'NEON POWER · 霓湾能源总控' if lang == 'zh' else 'NEON POWER · NIWAN GRID CONTROL'
    d.text((40, 22), top_txt, font=f_top, fill=(140, 238, 255, 255))
    # 重画右上角标签居中
    d.rounded_rectangle([W - 196, 18, W - 34, 66], radius=6, fill=(255, 72, 174, 255))
    lb = '在线' if lang == 'zh' else 'LIVE'
    flb = font('NotoSansSC-Bold.otf', 28)
    bb = flb.getbbox(lb)
    d.text((W - 115 - (bb[2] - bb[0]) // 2 - bb[0], 42 - (bb[3] - bb[1]) // 2 - bb[1]), lb, font=flb, fill=(18, 12, 24, 255))

    # 中央集团能量徽记
    draw_hex_emblem(d, W // 2, 310, 148, (56, 240, 255, 255), (255, 72, 174, 255), alert=False)

    # 主标题（留出干净高对比区域，与底部波形条平衡）
    if lang == 'zh':
        center_text(d, 555, '霓虹动力集团', font('NotoSansSC-Bold.otf', 108), (244, 250, 255, 255))
        center_text(d, 650, '全城防御电网 · 稳定供电中', font('NotoSansSC-Bold.otf', 44), (82, 242, 255, 255))
    else:
        center_text(d, 555, 'NEON POWER', font('Bangers-Regular.ttf', 124), (244, 250, 255, 255))
        center_text(d, 655, 'CITY DEFENSE GRID · ONLINE', font('NotoSansSC-Bold.otf', 40), (82, 242, 255, 255))

    # 底部功率柱状波（实体广播监控感）
    bar_x0, bar_w, gap = 72, 26, 14
    heights = [36, 54, 72, 60, 88, 110, 96, 122, 108, 92, 118, 130, 102, 84, 114, 126, 94, 78, 90, 68, 52, 40]
    for i, bh in enumerate(heights):
        bx = bar_x0 + i * (bar_w + gap)
        if bx + bar_w > W - 72: break
        col = (255, 78, 176, 255) if i in (7, 11, 15) else (48, 224, 246, 235)
        d.rectangle([bx, H - 122 - bh, bx + bar_w, H - 122], fill=col)

    # 底栏滚动文字感
    bot_txt = 'NIWAN POWER GRID  //  SECTOR 01-05 NOMINAL  //  霓湾市能源网络' if lang == 'zh' else 'NIWAN POWER GRID  //  ALL SECTORS NOMINAL  //  CORP BROADCAST'
    center_text(d, H - 44, bot_txt, font('NotoSansSC-Bold.otf', 26), (172, 198, 232, 255))

    draw_led_grid(im, 26)
    im.convert('RGB').save(OUT / f'hq_corp_{lang}.png')

def make_alert(lang):
    W, H = 1024, 1024
    im = Image.new('RGBA', (W, H), (28, 6, 10, 255))
    d = ImageDraw.Draw(im)
    # 暗红横向警示底带
    for y in range(110, H - 110, 48):
        d.rectangle([0, y, W, y + 18], fill=(54, 10, 16, 180))

    # 上下红黑警戒斜纹带
    draw_stripes(d, 0, 0, W, 94, (220, 34, 42, 255), (26, 8, 12, 255), step=42)
    draw_stripes(d, 0, H - 94, W, H, (220, 34, 42, 255), (26, 8, 12, 255), step=42)
    d.rectangle([0, 94, W, 104], fill=(255, 198, 58, 255))
    d.rectangle([0, H - 104, W, H - 94], fill=(255, 198, 58, 255))

    # 中央高危警告六边形标志
    draw_hex_emblem(d, W // 2, 285, 136, (255, 58, 66, 255), (255, 206, 68, 255), alert=True)

    # 醒目红底条 + 大字
    d.rectangle([52, 466, W - 52, 626], fill=(208, 24, 38, 255))
    d.rectangle([52, 466, W - 52, 474], fill=(255, 214, 92, 255))
    d.rectangle([52, 618, W - 52, 626], fill=(255, 214, 92, 255))

    if lang == 'zh':
        center_text(d, 546, '最 终 防 线', font('NotoSansSC-Bold.otf', 120), (255, 246, 232, 255))
        center_text(d, 706, '霓虹动力 · 最高级战时警戒', font('NotoSansSC-Bold.otf', 52), (255, 198, 86, 255))
        center_text(d, 792, '所有防御塔满载运行 · 严禁靠近核心', font('NotoSansSC-Bold.otf', 36), (255, 128, 128, 255))
    else:
        center_text(d, 546, 'FINAL DEFENSE', font('Bangers-Regular.ttf', 132), (255, 246, 232, 255))
        center_text(d, 706, 'NEON POWER · RED ALERT', font('NotoSansSC-Bold.otf', 50), (255, 198, 86, 255))
        center_text(d, 792, 'ALL DEFENSE TOWERS LOCKED · CORE ACTIVE', font('NotoSansSC-Bold.otf', 32), (255, 128, 128, 255))

    # 底部状态块
    d.rectangle([52, 846, W - 52, 896], fill=(48, 10, 14, 255), outline=(255, 68, 72, 255), width=4)
    st = 'ALERT LEVEL 5  //  DEFENSE SHIELD ACTIVE  //  NIWAN HQ'
    center_text(d, 871, st, font('NotoSansSC-Bold.otf', 26), (255, 206, 118, 255))

    draw_led_grid(im, 32)
    im.convert('RGB').save(OUT / f'hq_alert_{lang}.png')

for lg in ('zh', 'en'):
    make_corp(lg)
    make_alert(lg)
print('HQ_SCREENS_DONE')
