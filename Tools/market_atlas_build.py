"""60 家虚构小店店招图集烘焙（12-18 第 7 步：店招要有店名 + 品类小字 + 图标 + 简单设计，烘焙进 2K 图集保 90 帧性能）
输出到 ArtSource/Signs/market_atlas/：
  market_box_zh.png / _emis.png    (2048x2048, 5列×6行 = 30块横招)
  market_blade_zh.png / _emis.png  (2048x2048, 10列×3行 = 30块竖招)
  market_box_en.png / _emis.png    (英文横招 30块)
  market_blade_en.png / _emis.png  (英文竖招 30块)
"""
import pathlib, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = pathlib.Path('/Users/ld/Documents/ChatGPT/MonsterCity')
ICON_SRC = ROOT / 'ArtSource/Signs/market_icons/icons_grid_4x4.png'
OUT = ROOT / 'ArtSource/Signs/market_atlas'
OUT.mkdir(parents=True, exist_ok=True)
FONTS_DIR = ROOT / 'Assets/_Monster/Art/Fonts'

# 16 个图标索引 (row*4 + col)：
# 0面碗 1烤串 2奶茶 3糖水 4蒸笼包 5茶壶 6海鲜虾鱼 7铜火锅
# 8火焰炒锅 9鸡尾酒 10五金扳手 11照相机 12灯泡插头 13理发转灯 14药房葫芦 15红灯笼

# 30 家横招牌：(中文店名, 品类小字, 英文店名, 英文品类, 图标idx, 样式0..3, 字体键)
# 样式：0复古亮底灯箱 1深底霓虹双线框 2大排档撞色铁皮牌 3传统匾额描金框
BOX_SHOPS = [
    ("陈记肠粉", "石磨布拉肠", "CHEN'S ROLLS", "RICE NOODLE", 4, 0, "kuaile"),
    ("阿婆糖水", "红豆双皮奶", "GRANNY SWEET", "DESSERT BAR", 3, 0, "kuaile"),
    ("老周五金", "水电锁具", "ZHOU HARDWARE", "TOOLS & KEYS", 10, 2, "sans"),
    ("十三号烧烤", "炭火夜宵", "NO.13 BBQ", "CHARCOAL GRILL", 1, 1, "huangyou"),
    ("福兴云吞面", "竹升手打面", "FUXING NOODLE", "WONTON SOUP", 0, 3, "serif"),
    ("明记生猛海鲜", "现点现炒", "MING SEAFOOD", "FRESH CATCH", 6, 2, "sans"),
    ("阿强冰室", "冻柠茶菠萝油", "KEUNG CAFE", "HK TEA HOUSE", 2, 0, "huangyou"),
    ("南门炭火排档", "镬气小炒", "SOUTH GATE WOK", "NIGHT STALL", 8, 1, "mashan"),
    ("永发电器行", "家电维修", "YONGFA ELEC.", "APPLIANCE FIX", 12, 2, "sans"),
    ("红星照相馆", "快洗冲印", "RED STAR PHOTO", "FILM STUDIO", 11, 0, "serif"),
    ("春和堂药行", "凉茶草药", "CHUNHE HERBS", "APOTHECARY", 14, 3, "serif"),
    ("九爷老火锅", "牛油九宫格", "UNCLE 9 POT", "SPICY HOTPOT", 7, 1, "mashan"),
    ("林记手打奶茶", "港式丝袜", "LIN MILK TEA", "BOBA & TEA", 2, 1, "huangyou"),
    ("旺角鱼蛋王", "咖喱牛杂", "FISHBALL KING", "STREET SNACKS", 0, 0, "kuaile"),
    ("金龙大酒楼", "早茶晚饭", "GOLDEN DRAGON", "CANTONESE", 15, 3, "serif"),
    ("老街牛杂摊", "秘制萝卜", "OLD ST. STEW", "BEEF OFFAL", 8, 2, "kuaile"),
    ("蓝月酒廊", "精酿特调", "BLUE MOON BAR", "COCKTAILS", 9, 1, "huangyou"),
    ("祥记生煎包", "鲜肉小笼", "XIANG DUMPLING", "PAN FRIED", 4, 0, "mashan"),
    ("鸿运烧腊店", "明炉烧鹅", "LUCKY ROAST", "BBQ DUCK", 1, 2, "serif"),
    ("海风炒冰屋", "鲜果刨冰", "SEABREEZE ICE", "SHAVED ICE", 3, 1, "huangyou"),
    ("顺兴茶室", "功夫老茶", "SHUNXING TEA", "TEA PARLOR", 5, 3, "serif"),
    ("飞达快修店", "手机电器", "FEIDA REPAIR", "FAST TECH", 12, 2, "sans"),
    ("阿珍粥铺", "生滚艇仔粥", "ZHEN CONGEE", "HOT PORRIDGE", 0, 0, "kuaile"),
    ("街角理发室", "精剪复古头", "CORNER BARBER", "CLASSIC CUT", 13, 0, "sans"),
    ("老林麻辣烫", "自选串串", "LIN SKEWERS", "SPICY BROTH", 1, 1, "kuaile"),
    ("东升五金行", "焊具配件", "EAST HARDWARE", "METAL WORKS", 10, 2, "sans"),
    ("翠园茶餐厅", "通宵营业", "JADE DINER", "OPEN 24 HRS", 5, 0, "serif"),
    ("渔港大排档", "椒盐皮皮虾", "HARBOR STALL", "SEAFOOD WOK", 6, 1, "mashan"),
    ("夜猫子酒吧", "微醺音乐", "NIGHT OWL PUB", "LATE DRINKS", 9, 1, "huangyou"),
    ("百草凉茶铺", "清热祛湿", "HERBAL BREW", "COOLING TEA", 14, 3, "serif"),
]

# 30 家竖招牌：(中文店名, 品类小字, 英文短名, 英文品类, 图标idx, 样式0..3, 字体键)
BLADE_SHOPS = [
    ("陈记面馆", "手打", "CHEN", "NOODLE", 0, 0, "mashan"),
    ("老街烤串", "炭火", "GRILL", "BBQ", 1, 1, "kuaile"),
    ("阿旺茶楼", "早茶", "WONG", "TEA", 5, 3, "serif"),
    ("甜心糖水", "冰室", "SWEET", "BOWL", 3, 0, "huangyou"),
    ("霓湾火锅", "老灶", "HOTPOT", "SPICY", 7, 1, "mashan"),
    ("大发海鲜", "生猛", "DAFA", "FISH", 6, 2, "sans"),
    ("阿明烧腊", "明炉", "MING", "ROAST", 1, 3, "serif"),
    ("新记粥铺", "生滚", "XIN", "PORRIDGE", 0, 0, "kuaile"),
    ("福康药房", "国药", "HERBS", "DRUG", 14, 3, "serif"),
    ("强记五金", "锁匠", "TOOLS", "FIX", 10, 2, "sans"),
    ("时髦理发", "精剪", "BARBER", "CUT", 13, 0, "huangyou"),
    ("星光影楼", "冲印", "PHOTO", "FILM", 11, 1, "sans"),
    ("雷霆电器", "维修", "SPARK", "ELEC", 12, 2, "sans"),
    ("午夜酒吧", "特调", "LOUNGE", "BAR", 9, 1, "huangyou"),
    ("玲姐炒锅", "夜宵", "LING", "WOK", 8, 1, "kuaile"),
    ("宝记点心", "蒸笼", "BAO", "DIMSUM", 4, 0, "mashan"),
    ("珍奶工坊", "手作", "BOBA", "TEA", 2, 1, "huangyou"),
    ("鸿福酒家", "宴席", "PALACE", "DINE", 15, 3, "serif"),
    ("肥仔牛杂", "秘制", "STEW", "SNACK", 8, 2, "kuaile"),
    ("阿叔鱼丸", "弹牙", "BALLS", "SOUP", 0, 0, "kuaile"),
    ("云顶茶庄", "名茶", "CLOUD", "LEAF", 5, 3, "serif"),
    ("海味干货", "老号", "DRIED", "SEA", 6, 3, "serif"),
    ("霓虹冰厅", "冷饮", "CHILL", "ICE", 3, 1, "huangyou"),
    ("快手锁业", "配匙", "LOCKS", "24H", 10, 2, "sans"),
    ("红灯笼巷", "私房", "LANTERN", "INN", 15, 1, "mashan"),
    ("顺发水饺", "现包", "JIAOZI", "BOIL", 4, 0, "kuaile"),
    ("爵士微醺", "威士忌", "JAZZ", "PUB", 9, 1, "huangyou"),
    ("老张烫发", "复古", "SALON", "HAIR", 13, 0, "serif"),
    ("济世草堂", "凉茶", "TONIC", "HERB", 14, 3, "serif"),
    ("铁板鱿鱼", "热炒", "SQUID", "HOT", 1, 2, "kuaile"),
]

# 配色方案 (底色, 边框色, 主字色, 副字色, 装饰条色, is_bright_box)
PALETTES = [
    # 0 复古亮底灯箱（多变体：奶黄/暖白/薄荷/浅粉）
    [
        ((244, 224, 168), (186, 46, 38), (38, 22, 24), (168, 42, 34), (218, 152, 42), True),
        ((232, 246, 238), (26, 118, 96), (22, 44, 48), (28, 128, 98), (235, 112, 62), True),
        ((252, 234, 218), (205, 68, 42), (42, 24, 22), (185, 58, 36), (48, 132, 168), True),
        ((248, 238, 194), (42, 62, 138), (28, 34, 68), (195, 54, 48), (226, 166, 48), True),
    ],
    # 1 深底霓虹管框
    [
        ((24, 18, 40), (255, 76, 172), (255, 222, 120), (88, 244, 255), (255, 76, 172), False),
        ((18, 26, 44), (66, 240, 255), (255, 112, 188), (255, 226, 112), (66, 240, 255), False),
        ((32, 18, 36), (255, 154, 58), (120, 252, 226), (255, 188, 98), (255, 86, 148), False),
        ((20, 24, 38), (156, 255, 112), (255, 246, 198), (120, 242, 255), (255, 108, 178), False),
    ],
    # 2 大排档/五金撞色铁皮牌
    [
        ((184, 38, 34), (250, 226, 142), (255, 244, 206), (255, 212, 92), (250, 226, 142), False),
        ((28, 66, 136), (248, 212, 74), (252, 248, 238), (255, 212, 78), (222, 62, 52), False),
        ((24, 96, 72), (246, 224, 152), (255, 244, 214), (255, 202, 86), (226, 86, 56), False),
        ((198, 84, 28), (255, 236, 176), (255, 250, 232), (255, 226, 122), (38, 42, 62), False),
    ],
    # 3 传统老字号暗金/朱红匾额
    [
        ((46, 22, 24), (228, 178, 78), (252, 218, 122), (236, 188, 112), (186, 48, 42), False),
        ((24, 36, 34), (222, 182, 94), (250, 226, 148), (168, 218, 186), (206, 156, 62), False),
        ((62, 24, 28), (242, 198, 96), (255, 232, 158), (245, 186, 118), (242, 198, 96), False),
        ((32, 26, 38), (235, 182, 84), (255, 222, 136), (222, 172, 118), (192, 62, 54), False),
    ],
]

FONT_FILES = {
    "sans": FONTS_DIR / "NotoSansSC-Bold.otf",
    "serif": FONTS_DIR / "NotoSerifSC-Bold.otf",
    "kuaile": FONTS_DIR / "ZCOOLKuaiLe-Regular.ttf",
    "huangyou": FONTS_DIR / "ZCOOLQingKeHuangYou-Regular.ttf",
    "mashan": FONTS_DIR / "MaShanZheng-Regular.ttf",
    "bangers": FONTS_DIR / "Bangers-Regular.ttf",
    "marker": FONTS_DIR / "PermanentMarker-Regular.ttf",
}

font_cache = {}
def get_font(key, size):
    k = (key, size)
    if k not in font_cache:
        font_cache[k] = ImageFont.truetype(str(FONT_FILES[key]), size)
    return font_cache[k]

# 切出 16 个图标，自动裁紧并做黑底转透明（保留亮霓虹色彩）
grid_im = Image.open(ICON_SRC).convert('RGB')
GW, GH = grid_im.size
cw, ch = GW // 4, GH // 4
ICONS = []
for r in range(4):
    for c in range(4):
        tile = grid_im.crop((c * cw, r * ch, (c + 1) * cw, (r + 1) * ch))
        arr = np.asarray(tile).astype(np.float32) / 255.0
        lum = arr.max(2)
        ys, xs = np.where(lum > 0.12)
        if len(xs) > 0:
            pad = 8
            x0, x1 = max(0, int(xs.min()) - pad), min(tile.width, int(xs.max()) + pad)
            y0, y1 = max(0, int(ys.min()) - pad), min(tile.height, int(ys.max()) + pad)
            tile = tile.crop((x0, y0, x1, y1))
            arr = np.asarray(tile).astype(np.float32) / 255.0
            lum = arr.max(2)
        # 用最大通道平滑算 alpha，纯黑变透明
        alpha = np.clip((lum - 0.05) / 0.22, 0.0, 1.0)
        rgba = np.dstack([arr * 255.0, alpha * 255.0]).astype(np.uint8)
        ICONS.append(Image.fromarray(rgba, 'RGBA'))

def fit_font(text, key, max_w, max_h, start_sz):
    for sz in range(start_sz, 14, -2):
        f = get_font(key, sz)
        bb = f.getbbox(text)
        tw, th = bb[2] - bb[0], bb[3] - bb[1]
        if tw <= max_w and th <= max_h:
            return f, tw, th, bb
    f = get_font(key, 14)
    bb = f.getbbox(text)
    return f, bb[2] - bb[0], bb[3] - bb[1], bb

def paste_icon(canvas, icon_idx, cx, cy, box_sz, on_bright):
    ic = ICONS[icon_idx]
    s = min(box_sz / ic.width, box_sz / ic.height)
    nw, nh = max(8, round(ic.width * s)), max(8, round(ic.height * s))
    ic_r = ic.resize((nw, nh), Image.LANCZOS)
    if on_bright:
        # 亮底灯箱：给图标衬一个圆角深色徽章底，确保霓虹线条清晰高对比
        badge = Image.new('RGBA', (box_sz + 14, box_sz + 14), (0, 0, 0, 0))
        bd = ImageDraw.Draw(badge)
        bd.rounded_rectangle([0, 0, box_sz + 13, box_sz + 13], radius=18, fill=(28, 22, 34, 245))
        canvas.alpha_composite(badge, (cx - (box_sz + 14) // 2, cy - (box_sz + 14) // 2))
    canvas.alpha_composite(ic_r, (cx - nw // 2, cy - nh // 2))

def draw_corner_ornaments(d, x0, y0, x1, y1, col, w=3, sz=14):
    # 传统/复古内角装饰线
    for sx, sy, ax, ay in [(x0, y0, 1, 1), (x1, y0, -1, 1), (x0, y1, 1, -1), (x1, y1, -1, -1)]:
        d.line([(sx, sy), (sx + ax * sz, sy)], fill=col, width=w)
        d.line([(sx, sy), (sx, sy + ay * sz)], fill=col, width=w)

def build_box_atlas(lang):
    W, H = 2048, 2048
    COLS, ROWS = 5, 6
    cw, ch = W // COLS, H // ROWS
    img = Image.new('RGBA', (W, H), (22, 18, 28, 255))
    emis = Image.new('RGBA', (W, H), (0, 0, 0, 255))

    for i, (zh, sub_zh, en, sub_en, ic_idx, style, fkey) in enumerate(BOX_SHOPS):
        col_i, row_i = i % COLS, i // COLS
        x0, y0 = col_i * cw, row_i * ch
        pal = PALETTES[style][i % len(PALETTES[style])]
        bg, border, fg, sub_fg, acc, is_bright = pal

        cell = Image.new('RGBA', (cw, ch), bg + (255,))
        d = ImageDraw.Draw(cell)
        pad = 14
        # 细微纹理/条纹层次
        if style == 2:
            d.rectangle([0, ch - 46, cw, ch], fill=tuple(max(0, c - 26) for c in bg) + (255,))
        elif style == 3:
            d.rectangle([pad + 8, pad + 8, cw - pad - 8, ch - pad - 8], outline=border + (180,), width=2)
            draw_corner_ornaments(d, pad + 14, pad + 14, cw - pad - 14, ch - pad - 14, border + (255,), w=4, sz=18)
        # 外框：霓虹双线 / 灯箱粗框 / 铁皮铆钉
        if style == 1:
            d.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=22, outline=border + (255,), width=7)
            d.rounded_rectangle([pad + 10, pad + 10, cw - pad - 10, ch - pad - 10], radius=16, outline=acc + (170,), width=3)
        elif style == 0:
            d.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=16, outline=border + (255,), width=9)
            d.rectangle([pad + 14, ch - 70, cw - pad - 14, ch - 65], fill=acc + (255,))
        else:
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=6)
            for rx, ry in [(pad + 12, pad + 12), (cw - pad - 12, pad + 12), (pad + 12, ch - pad - 12), (cw - pad - 12, ch - pad - 12)]:
                d.ellipse([rx - 4, ry - 4, rx + 4, ry + 4], fill=border + (230,))

        # 左侧放图标（交替放左或右增加变化）
        ic_right = (i % 3 == 2)
        ic_sz = 122
        ic_cx = (cw - pad - 80) if ic_right else (pad + 80)
        ic_cy = ch // 2 - 4
        paste_icon(cell, ic_idx, ic_cx, ic_cy, ic_sz, is_bright)

        # 右侧/左侧排主店名 + 品类小字标签
        tx0 = (pad + 26) if ic_right else (pad + 154)
        tx1 = (cw - pad - 154) if ic_right else (cw - pad - 24)
        tw_max = tx1 - tx0
        title = zh if lang == 'zh' else en
        sub = sub_zh if lang == 'zh' else sub_en
        tf_key = fkey if lang == 'zh' else ('bangers' if style == 1 else 'sans')
        sf_key = 'sans'

        f_main, mw, mh, mbb = fit_font(title, tf_key, tw_max, 118, 76 if lang == 'zh' else 54)
        mx = tx0 + (tw_max - mw) // 2 - mbb[0]
        my = int(ch * 0.36) - mh // 2 - mbb[1]
        # 轻投影增强实体厚感
        if not is_bright:
            d.text((mx + 3, my + 4), title, font=f_main, fill=(10, 8, 16, 200))
        d.text((mx, my), title, font=f_main, fill=fg + (255,))

        # 品类小字（带细分隔线或复古印章条）
        f_sub, sw, sh, sbb = fit_font(sub, sf_key, tw_max - 16, 44, 30 if lang == 'zh' else 24)
        sx = tx0 + (tw_max - sw) // 2 - sbb[0]
        sy = int(ch * 0.72) - sh // 2 - sbb[1]
        pill_x0, pill_x1 = tx0 + (tw_max - sw) // 2 - 14, tx0 + (tw_max + sw) // 2 + 14
        pill_y0, pill_y1 = int(ch * 0.72) - sh // 2 - 7, int(ch * 0.72) + sh // 2 + 9
        if is_bright:
            d.rounded_rectangle([pill_x0, pill_y0, pill_x1, pill_y1], radius=8, fill=border + (255,))
            d.text((sx, sy), sub, font=f_sub, fill=(252, 246, 234, 255))
        else:
            d.line([(tx0 + 8, pill_y0 - 6), (tx1 - 8, pill_y0 - 6)], fill=acc + (190,), width=3)
            d.text((sx, sy), sub, font=f_sub, fill=sub_fg + (255,))

        img.paste(cell, (x0, y0))

        # 生成自发光遮罩：亮底灯箱整面透亮；深底霓虹/铁皮只亮边框、文字、图标
        a = np.asarray(cell.convert('RGB')).astype(np.float32) / 255.0
        mx_c = a.max(2); mn_c = a.min(2); sat = (mx_c - mn_c) / np.maximum(mx_c, 1e-4)
        if is_bright:
            # 亮灯箱：背景温和透光，深字不发光形成剪影对比
            em = a * (0.48 * np.clip((mx_c - 0.25) / 0.5, 0, 1))[..., None]
        else:
            # 深底霓虹/匾额：高亮度或高饱和部分强自发光，深底接近 0
            k = np.clip((mx_c - 0.36) / 0.42, 0, 1) * (0.55 + 0.45 * np.clip(sat / 0.4, 0, 1))
            em = a * (k * 0.95)[..., None]
        em_im = Image.fromarray((np.clip(em, 0, 1) * 255).astype(np.uint8), 'RGB').convert('RGBA')
        emis.paste(em_im, (x0, y0))

    img.convert('RGB').save(OUT / f'market_box_{lang}.png')
    emis.convert('RGB').save(OUT / f'market_box_{lang}_emis.png')
    print(f'saved market_box_{lang}.png + _emis.png')

def build_blade_atlas(lang):
    W, H = 2048, 2048
    COLS, ROWS = 10, 3
    cw, ch = W // COLS, H // ROWS
    img = Image.new('RGBA', (W, H), (22, 18, 28, 255))
    emis = Image.new('RGBA', (W, H), (0, 0, 0, 255))

    for i, (zh, sub_zh, en, sub_en, ic_idx, style, fkey) in enumerate(BLADE_SHOPS):
        col_i, row_i = i % COLS, i // COLS
        x0, y0 = col_i * cw, row_i * ch
        pal = PALETTES[style][i % len(PALETTES[style])]
        bg, border, fg, sub_fg, acc, is_bright = pal

        cell = Image.new('RGBA', (cw, ch), bg + (255,))
        d = ImageDraw.Draw(cell)
        pad = 10
        if style == 1:
            d.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=16, outline=border + (255,), width=6)
            d.rounded_rectangle([pad + 8, pad + 8, cw - pad - 8, ch - pad - 8], radius=11, outline=acc + (160,), width=2)
        elif style == 0:
            d.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=12, outline=border + (255,), width=7)
        else:
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=5)
            draw_corner_ornaments(d, pad + 8, pad + 8, cw - pad - 8, ch - pad - 8, border + (255,), w=3, sz=14)

        # 顶部放图标
        paste_icon(cell, ic_idx, cw // 2, 86, 108, is_bright)
        d.line([(pad + 18, 154), (cw - pad - 18, 154)], fill=acc + (210,), width=3)

        # 中间竖排店名
        title = zh if lang == 'zh' else en
        chars = list(title)
        top_y, bot_y = 172, ch - 102
        avail_h = bot_y - top_y
        n_ch = max(1, len(chars))
        tf_key = fkey if lang == 'zh' else ('bangers' if style == 1 else 'sans')
        char_sz = min(92 if lang == 'zh' else 62, max(26, int(avail_h / n_ch * 0.86)))
        f_ch = get_font(tf_key, char_sz)
        step = avail_h / n_ch
        for ci, ch_txt in enumerate(chars):
            bb = f_ch.getbbox(ch_txt)
            tw, th = bb[2] - bb[0], bb[3] - bb[1]
            cx = cw // 2 - tw // 2 - bb[0]
            cy = int(top_y + (ci + 0.5) * step) - th // 2 - bb[1]
            if not is_bright:
                d.text((cx + 2, cy + 3), ch_txt, font=f_ch, fill=(10, 8, 16, 190))
            d.text((cx, cy), ch_txt, font=f_ch, fill=fg + (255,))

        # 底部印章/品类小字
        sub = sub_zh if lang == 'zh' else sub_en
        f_sub, sw, sh, sbb = fit_font(sub, 'sans', cw - 36, 46, 32 if lang == 'zh' else 24)
        bx0, by0, bx1, by1 = cw // 2 - sw // 2 - 12, ch - 62 - sh // 2 - 6, cw // 2 + sw // 2 + 12, ch - 62 + sh // 2 + 8
        if is_bright:
            d.rounded_rectangle([bx0, by0, bx1, by1], radius=8, fill=border + (255,))
            d.text((cw // 2 - sw // 2 - sbb[0], ch - 62 - sh // 2 - sbb[1]), sub, font=f_sub, fill=(252, 246, 234, 255))
        else:
            d.rounded_rectangle([bx0, by0, bx1, by1], radius=8, outline=acc + (240,), width=3)
            d.text((cw // 2 - sw // 2 - sbb[0], ch - 62 - sh // 2 - sbb[1]), sub, font=f_sub, fill=sub_fg + (255,))

        img.paste(cell, (x0, y0))

        a = np.asarray(cell.convert('RGB')).astype(np.float32) / 255.0
        mx_c = a.max(2); mn_c = a.min(2); sat = (mx_c - mn_c) / np.maximum(mx_c, 1e-4)
        if is_bright:
            em = a * (0.48 * np.clip((mx_c - 0.25) / 0.5, 0, 1))[..., None]
        else:
            k = np.clip((mx_c - 0.36) / 0.42, 0, 1) * (0.55 + 0.45 * np.clip(sat / 0.4, 0, 1))
            em = a * (k * 0.95)[..., None]
        em_im = Image.fromarray((np.clip(em, 0, 1) * 255).astype(np.uint8), 'RGB').convert('RGBA')
        emis.paste(em_im, (x0, y0))

    img.convert('RGB').save(OUT / f'market_blade_{lang}.png')
    emis.convert('RGB').save(OUT / f'market_blade_{lang}_emis.png')
    print(f'saved market_blade_{lang}.png + _emis.png')

for lg in ('zh', 'en'):
    build_box_atlas(lg)
    build_blade_atlas(lg)
