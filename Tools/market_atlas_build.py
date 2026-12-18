"""60 家虚构小店实体街头风店招 2K 图集烘焙（高颜值实景重绘版）
输出到 ArtSource/Signs/market_atlas/：
  market_box_zh.png / _emis.png    (2048x2048, 4列×8行, 每格 512x256, 2.0:1 经典实体横门头比例)
  market_blade_zh.png / _emis.png  (2048x2048, 10列×3行, 每格 204x682, 0.30:1 经典港式竖招牌)
  market_box_en.png / _emis.png    (英文横招 30块)
  market_blade_en.png / _emis.png  (英文竖招 30块)

四种真实街铺实物工艺：
  0 经典港式白/米底压克力灯箱（四角微暗灯管感 + 直角双线硬框 + 贯通实色底带 + 同色印刷单色剪影徽记，绝无黑块）
  1 暗夜港式霓虹管招牌（角铁格栅暗底 + 真高斯外发光霓虹字与透明发光图标）
  2 大排档/五金行复古撞色烤漆铁皮门头（上下双色实栏 + 粗壮立体大字 + 微小铆钉）
  3 传统老字号深木/朱漆描金匾额（微妙木纹 + 回纹直角金框 + 书法描金大字 + 朱红阴刻小方印）
"""
import pathlib
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = pathlib.Path('/Users/ld/Documents/ChatGPT/MonsterCity')
ICON_SRC = ROOT / 'ArtSource/Signs/market_icons/icons_grid_4x4.png'
OUT = ROOT / 'ArtSource/Signs/market_atlas'
OUT.mkdir(parents=True, exist_ok=True)
FONTS_DIR = ROOT / 'Assets/_Monster/Art/Fonts'

# 30 家横招牌：(中文店名, 品类小字, 英文店名, 英文品类, 图标idx, 样式0..3, 字体键)
BOX_SHOPS = [
    ("陈记肠粉", "石磨布拉肠 · 早午茶", "CHEN'S ROLLS", "RICE NOODLE", 4, 0, "serif"),
    ("阿婆糖水", "红豆双皮奶 · 炖品", "GRANNY SWEET", "DESSERT HOUSE", 3, 0, "kuaile"),
    ("老周五金", "水电锁具 · 工程配料", "ZHOU HARDWARE", "TOOLS & LOCKS", 10, 2, "sans"),
    ("十三号烧烤", "炭火夜宵 · 啤酒", "NO.13 BBQ", "CHARCOAL GRILL", 1, 1, "huangyou"),
    ("福兴云吞面", "竹升手打 · 传统老号", "FUXING NOODLE", "WONTON SOUP", 0, 3, "serif"),
    ("明记生猛海鲜", "现点现炒 · 渔港直送", "MING SEAFOOD", "FRESH CATCH", 6, 2, "sans"),
    ("阿强冰室", "冻柠茶 · 菠萝油", "KEUNG CAFE", "HK TEA HOUSE", 2, 0, "huangyou"),
    ("南门炭火排档", "镬气小炒 · 深夜食堂", "SOUTH GATE WOK", "NIGHT STALL", 8, 1, "mashan"),
    ("永发电器行", "家电精修 · 配件批发", "YONGFA ELEC.", "APPLIANCE FIX", 12, 2, "sans"),
    ("红星照相馆", "快洗冲印 · 证件快照", "RED STAR PHOTO", "FILM STUDIO", 11, 0, "serif"),
    ("春和堂药行", "参茸燕窝 · 凉茶草药", "CHUNHE HERBS", "APOTHECARY", 14, 3, "serif"),
    ("九爷老火锅", "牛油九宫格 · 鲜毛肚", "UNCLE 9 POT", "SPICY HOTPOT", 7, 1, "mashan"),
    ("林记手打奶茶", "港式丝袜 · 现煮茶底", "LIN MILK TEA", "BOBA & TEA", 2, 1, "huangyou"),
    ("旺角鱼蛋王", "咖喱牛杂 · 街头老味", "FISHBALL KING", "STREET SNACKS", 0, 0, "sans"),
    ("金龙大酒楼", "广式早茶 · 海鲜宴席", "GOLDEN DRAGON", "CANTONESE", 15, 3, "serif"),
    ("老街牛杂摊", "秘制萝卜 · 二十年老汤", "OLD ST. STEW", "BEEF OFFAL", 8, 2, "sans"),
    ("蓝月酒廊", "精酿特调 · 现场音乐", "BLUE MOON BAR", "COCKTAILS", 9, 1, "huangyou"),
    ("祥记生煎包", "鲜肉小笼 · 现包现煎", "XIANG DUMPLING", "PAN FRIED", 4, 0, "mashan"),
    ("鸿运烧腊店", "明炉烧鹅 · 叉烧切鸡", "LUCKY ROAST", "BBQ DUCK", 1, 2, "serif"),
    ("海风炒冰屋", "鲜果刨冰 · 招牌椰奶", "SEABREEZE ICE", "SHAVED ICE", 3, 1, "huangyou"),
    ("顺兴茶室", "功夫老茶 · 茗茶品鉴", "SHUNXING TEA", "TEA PARLOR", 5, 3, "serif"),
    ("飞达快修店", "手机电脑 · 立等可取", "FEIDA REPAIR", "FAST TECH", 12, 2, "sans"),
    ("阿珍粥铺", "生滚艇仔粥 · 肠粉", "ZHEN CONGEE", "HOT PORRIDGE", 0, 0, "serif"),
    ("街角理发室", "复古油头 · 精剪修面", "CORNER BARBER", "CLASSIC CUT", 13, 0, "sans"),
    ("老林麻辣烫", "秘制骨汤 · 自选串串", "LIN SKEWERS", "SPICY BROTH", 1, 1, "kuaile"),
    ("东升五金行", "电焊器材 · 工业五金", "EAST HARDWARE", "METAL WORKS", 10, 2, "sans"),
    ("翠园茶餐厅", "通宵营业 · 港式简餐", "JADE DINER", "OPEN 24 HRS", 5, 0, "serif"),
    ("渔港大排档", "椒盐皮皮虾 · 避风塘炒蟹", "HARBOR STALL", "SEAFOOD WOK", 6, 1, "mashan"),
    ("夜猫子酒吧", "微醺特调 · 深夜小酌", "NIGHT OWL PUB", "LATE DRINKS", 9, 1, "huangyou"),
    ("百草凉茶铺", "古法熬制 · 清热祛湿", "HERBAL BREW", "COOLING TEA", 14, 3, "serif"),
]

# 30 家竖招牌：(中文店名, 品类小字, 英文短名, 英文品类, 图标idx, 样式0..3, 字体键)
BLADE_SHOPS = [
    ("陈记面馆", "手打", "CHEN", "NOODLE", 0, 0, "mashan"),
    ("老街烤串", "炭火", "GRILL", "BBQ", 1, 1, "kuaile"),
    ("阿旺茶楼", "早茶", "WONG", "TEA", 5, 3, "serif"),
    ("甜心糖水", "冰室", "SWEET", "BOWL", 3, 0, "serif"),
    ("霓湾火锅", "老灶", "HOTPOT", "SPICY", 7, 1, "mashan"),
    ("大发海鲜", "生猛", "DAFA", "FISH", 6, 2, "sans"),
    ("阿明烧腊", "明炉", "MING", "ROAST", 1, 3, "serif"),
    ("新记粥铺", "生滚", "XIN", "PORRIDGE", 0, 0, "serif"),
    ("福康药房", "国药", "HERBS", "DRUG", 14, 3, "serif"),
    ("强记五金", "锁匠", "TOOLS", "FIX", 10, 2, "sans"),
    ("时髦理发", "精剪", "BARBER", "CUT", 13, 0, "sans"),
    ("星光影楼", "冲印", "PHOTO", "FILM", 11, 1, "sans"),
    ("雷霆电器", "维修", "SPARK", "ELEC", 12, 2, "sans"),
    ("午夜酒吧", "特调", "LOUNGE", "BAR", 9, 1, "huangyou"),
    ("玲姐炒锅", "夜宵", "LING", "WOK", 8, 1, "kuaile"),
    ("宝记点心", "蒸笼", "BAO", "DIMSUM", 4, 0, "mashan"),
    ("珍奶工坊", "手作", "BOBA", "TEA", 2, 1, "huangyou"),
    ("鸿福酒家", "宴席", "PALACE", "DINE", 15, 3, "serif"),
    ("肥仔牛杂", "秘制", "STEW", "SNACK", 8, 2, "sans"),
    ("阿叔鱼丸", "弹牙", "BALLS", "SOUP", 0, 0, "sans"),
    ("云顶茶庄", "名茶", "CLOUD", "LEAF", 5, 3, "serif"),
    ("海味干货", "老号", "DRIED", "SEA", 6, 3, "serif"),
    ("霓虹冰厅", "冷饮", "CHILL", "ICE", 3, 1, "huangyou"),
    ("快手锁业", "配匙", "LOCKS", "24H", 10, 2, "sans"),
    ("红灯笼巷", "私房", "LANTERN", "INN", 15, 1, "mashan"),
    ("顺发水饺", "现包", "JIAOZI", "BOIL", 4, 0, "serif"),
    ("爵士微醺", "威士忌", "JAZZ", "PUB", 9, 1, "huangyou"),
    ("老张烫发", "复古", "SALON", "HAIR", 13, 0, "serif"),
    ("济世草堂", "凉茶", "TONIC", "HERB", 14, 3, "serif"),
    ("铁板鱿鱼", "热炒", "SQUID", "HOT", 1, 2, "sans"),
]

# 配色表（全部参考真实香港/广府/台湾街头老招牌的高级经典配色）
# (底色, 边框/底带色, 主字色, 副字色, 点缀色, is_bright_box)
PALETTES = [
    # 0 港式经典白/米黄透光压克力大灯箱（高对比大红/墨绿/靛蓝字，底带同色反白）
    [
        ((246, 238, 214), (186, 34, 30), (176, 26, 24), (252, 246, 232), (218, 152, 36), True),
        ((242, 246, 236), (18, 102, 74), (16, 86, 62), (246, 250, 240), (206, 56, 38), True),
        ((248, 242, 224), (26, 56, 128), (22, 46, 112), (248, 244, 232), (196, 44, 36), True),
        ((252, 234, 176), (176, 32, 28), (34, 24, 24), (254, 242, 206), (176, 32, 28), True),
    ],
    # 1 暗夜港式双管霓虹（深铁蓝/酒红底 + 饱和霓虹大字与外发光）
    [
        ((18, 16, 30), (255, 62, 146), (255, 228, 118), (94, 246, 255), (255, 62, 146), False),
        ((14, 22, 34), (62, 238, 255), (255, 96, 172), (255, 230, 122), (62, 238, 255), False),
        ((26, 14, 24), (255, 142, 46), (118, 252, 218), (255, 198, 92), (255, 76, 126), False),
        ((16, 24, 28), (114, 255, 142), (255, 244, 186), (112, 236, 255), (255, 108, 162), False),
    ],
    # 2 大排档/五金复古撞色烤漆铁皮（实色大红/宝蓝/复古绿/暖橙 + 底部撞色实栏）
    [
        ((178, 32, 28), (246, 202, 76), (255, 248, 224), (42, 22, 18), (246, 202, 76), False),
        ((24, 62, 128), (248, 206, 64), (254, 250, 238), (22, 36, 68), (218, 56, 42), False),
        ((20, 92, 68), (242, 218, 146), (254, 248, 226), (20, 56, 44), (214, 72, 42), False),
        ((194, 78, 24), (252, 230, 152), (255, 250, 234), (56, 28, 16), (34, 42, 68), False),
    ],
    # 3 传统老字号深胡桃木/墨绿/朱漆描金匾额
    [
        ((44, 18, 20), (226, 176, 76), (252, 218, 118), (232, 194, 124), (178, 34, 30), False),
        ((18, 38, 32), (224, 184, 92), (250, 224, 138), (186, 220, 192), (182, 38, 32), False),
        ((66, 20, 22), (240, 196, 88), (255, 232, 146), (242, 196, 132), (196, 42, 34), False),
        ((26, 22, 24), (232, 182, 82), (252, 222, 132), (220, 184, 126), (176, 36, 32), False),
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

# 切出 16 个图标：提供两种版本
#   ICONS_NEON: 彩色透明底霓虹图标（用于深底霓虹招牌，完全透明融底，绝无黑块）
#   ICONS_MASK: 干净单色 Alpha 剪影（用于亮底灯箱/铁皮牌，着主色印成复古实体印刷徽记，绝无黑块）
grid_im = Image.open(ICON_SRC).convert('RGB')
GW, GH = grid_im.size
ic_cw, ic_ch = GW // 4, GH // 4
ICONS_NEON = []
ICONS_MASK = []
for r in range(4):
    for c in range(4):
        tile = grid_im.crop((c * ic_cw, r * ic_ch, (c + 1) * ic_cw, (r + 1) * ic_ch))
        arr = np.asarray(tile).astype(np.float32) / 255.0
        lum = arr.max(2)
        ys, xs = np.where(lum > 0.14)
        if len(xs) > 0:
            pad = 6
            x0, x1 = max(0, int(xs.min()) - pad), min(tile.width, int(xs.max()) + pad)
            y0, y1 = max(0, int(ys.min()) - pad), min(tile.height, int(ys.max()) + pad)
            tile = tile.crop((x0, y0, x1, y1))
            arr = np.asarray(tile).astype(np.float32) / 255.0
            lum = arr.max(2)
        alpha = np.clip((lum - 0.08) / 0.28, 0.0, 1.0)
        # 提纯亮色避免半透明暗黑边
        boost = np.clip(arr / np.maximum(lum[..., None], 0.12), 0.0, 1.0) * np.clip(lum[..., None] * 1.35, 0.0, 1.0)
        rgba = np.dstack([boost * 255.0, alpha * 255.0]).astype(np.uint8)
        ICONS_NEON.append(Image.fromarray(rgba, 'RGBA'))
        # 剪影遮罩（用于实体单色印刷徽章）
        mask_a = np.clip((lum - 0.14) / 0.34, 0.0, 1.0)
        ICONS_MASK.append(Image.fromarray((mask_a * 255.0).astype(np.uint8), 'L'))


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


def make_textured_bg(cw, ch, bg, style):
    """制作带有真实材质微肌理的招牌底板（灯箱四周暗角 / 霓虹铁架格栅 / 木匾木纹 / 铁皮微渐变）"""
    yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
    nx = (xx / max(1, cw - 1)) * 2.0 - 1.0
    ny = (yy / max(1, ch - 1)) * 2.0 - 1.0
    base = np.zeros((ch, cw, 3), dtype=np.float32)
    base[..., 0], base[..., 1], base[..., 2] = bg[0], bg[1], bg[2]

    if style == 0:
        # 压克力灯箱：中心日光灯管偏亮，四周边缘轻微衰减，绝不死白
        vig = 1.0 - 0.11 * (nx * nx * 0.65 + ny * ny * 0.85)
        base *= vig[..., None]
    elif style == 1:
        # 霓虹招牌暗底：细微角铁格栅条纹
        gx = ((xx.astype(np.int32) % 28) == 0).astype(np.float32)
        gy = ((yy.astype(np.int32) % 28) == 0).astype(np.float32)
        grid = np.maximum(gx, gy) * 9.0
        base = np.clip(base + grid[..., None], 0, 255)
    elif style == 2:
        # 烤漆铁皮：顶到底柔和光泽渐变
        grad = 1.05 - 0.14 * (yy / max(1, ch - 1))
        base *= grad[..., None]
    else:
        # 老字号木匾：细微横向木纹 + 四周收深
        grain = np.sin(yy * 0.42 + np.sin(xx * 0.04) * 1.8) * 3.5 + np.sin(yy * 1.15) * 1.8
        vig = 1.0 - 0.16 * (nx * nx * 0.6 + ny * ny * 0.7)
        base = base * vig[..., None] + grain[..., None]

    arr = np.clip(base, 0, 255).astype(np.uint8)
    alpha = np.full((ch, cw, 1), 255, dtype=np.uint8)
    return Image.fromarray(np.concatenate([arr, alpha], axis=2), 'RGBA')


def paste_neon_icon(canvas, icon_idx, cx, cy, box_sz):
    """透明叠加霓虹彩绘图标 + 柔和霓虹光晕（绝不垫黑底块）"""
    ic = ICONS_NEON[icon_idx]
    s = min(box_sz / ic.width, box_sz / ic.height)
    nw, nh = max(8, round(ic.width * s)), max(8, round(ic.height * s))
    ic_r = ic.resize((nw, nh), Image.LANCZOS)
    # 柔和外光晕
    pad = 14
    glow_layer = Image.new('RGBA', (nw + pad * 2, nh + pad * 2), (0, 0, 0, 0))
    glow_layer.paste(ic_r, (pad, pad))
    glow_layer = glow_layer.filter(ImageFilter.GaussianBlur(radius=5))
    canvas.alpha_composite(glow_layer, (cx - nw // 2 - pad, cy - nh // 2 - pad))
    canvas.alpha_composite(ic_r, (cx - nw // 2, cy - nh // 2))


def paste_stamp_icon(canvas, icon_idx, cx, cy, box_sz, ink_rgb, ring_rgb=None, alpha_mul=0.92):
    """单色印刷实体徽记（用于亮底灯箱/铁皮门头：直接用主色印在灯箱面上，零黑方块违和感）"""
    if ring_rgb is not None:
        d = ImageDraw.Draw(canvas)
        r = box_sz // 2 + 8
        d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=ring_rgb + (235,), width=4)
        d.ellipse([cx - r + 6, cy - r + 6, cx + r - 6, cy + r - 6], outline=ring_rgb + (130,), width=2)
    m = ICONS_MASK[icon_idx]
    s = min(box_sz / m.width, box_sz / m.height)
    nw, nh = max(8, round(m.width * s)), max(8, round(m.height * s))
    m_r = m.resize((nw, nh), Image.LANCZOS)
    ma = (np.asarray(m_r).astype(np.float32) * alpha_mul).astype(np.uint8)
    tinted = Image.new('RGBA', (nw, nh), ink_rgb + (255,))
    tinted.putalpha(Image.fromarray(ma, 'L'))
    canvas.alpha_composite(tinted, (cx - nw // 2, cy - nh // 2))


def draw_neon_text(canvas, pos, text, font, core_rgb, glow_rgb, blur=6):
    """真霓虹发光文字：外层彩色柔光晕 + 内层高亮度管芯"""
    glow = Image.new('RGBA', canvas.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.text(pos, text, font=font, fill=glow_rgb + (245,))
    glow = glow.filter(ImageFilter.GaussianBlur(radius=blur))
    canvas.alpha_composite(glow)
    # 管芯提白一点更像真玻璃灯管
    bright = tuple(min(255, int(c * 0.75 + 64)) for c in core_rgb)
    d = ImageDraw.Draw(canvas)
    d.text(pos, text, font=font, fill=bright + (255,))


def draw_huiwen_corners(d, x0, y0, x1, y1, col, w=3, sz=16):
    """传统老字号回字角纹"""
    for sx, sy, ax, ay in [(x0, y0, 1, 1), (x1, y0, -1, 1), (x0, y1, 1, -1), (x1, y1, -1, -1)]:
        d.line([(sx, sy), (sx + ax * sz, sy)], fill=col, width=w)
        d.line([(sx, sy), (sx, sy + ay * sz)], fill=col, width=w)
        d.line([(sx + ax * 6, sy + ay * 6), (sx + ax * sz, sy + ay * 6)], fill=col, width=max(2, w - 1))
        d.line([(sx + ax * 6, sy + ay * 6), (sx + ax * 6, sy + ay * sz)], fill=col, width=max(2, w - 1))


def draw_red_seal(canvas, cx, cy, sz, ch_str, col=(182, 34, 28)):
    """传统朱红阴刻小方印章"""
    d = ImageDraw.Draw(canvas)
    h = sz // 2
    d.rectangle([cx - h, cy - h, cx + h, cy + h], fill=col + (245,), outline=(248, 214, 128, 210), width=2)
    f = get_font('serif', max(14, int(sz * 0.42)))
    txt = ch_str[:2]
    if len(txt) == 2:
        for idx, c in enumerate(txt):
            bb = f.getbbox(c)
            tw, th = bb[2] - bb[0], bb[3] - bb[1]
            tx = cx - tw // 2 - bb[0]
            ty = cy - h + int((idx + 0.5) * (sz / 2)) - th // 2 - bb[1]
            d.text((tx, ty), c, font=f, fill=(252, 236, 198, 255))
    else:
        bb = f.getbbox(txt)
        tw, th = bb[2] - bb[0], bb[3] - bb[1]
        d.text((cx - tw // 2 - bb[0], cy - th // 2 - bb[1]), txt, font=f, fill=(252, 236, 198, 255))


def build_box_atlas(lang):
    W, H = 2048, 2048
    COLS, ROWS = 4, 8   # 32 格放 30 家，每格精确 512×256（2.0:1 黄金实体横牌比例）
    cw, ch = W // COLS, H // ROWS
    img = Image.new('RGBA', (W, H), (22, 18, 28, 255))
    emis = Image.new('RGBA', (W, H), (0, 0, 0, 255))

    for i, (zh, sub_zh, en, sub_en, ic_idx, style, fkey) in enumerate(BOX_SHOPS):
        col_i, row_i = i % COLS, i // COLS
        x0, y0 = col_i * cw, row_i * ch
        pal = PALETTES[style][i % len(PALETTES[style])]
        bg, border, fg, sub_fg, acc, is_bright = pal

        cell = make_textured_bg(cw, ch, bg, style)
        d = ImageDraw.Draw(cell)
        title = zh if lang == 'zh' else en
        sub = sub_zh if lang == 'zh' else sub_en
        tf_key = fkey if lang == 'zh' else ('bangers' if style == 1 else ('serif' if style == 3 else 'sans'))

        if style == 0:
            # ── 样式 0：港式经典压克力透光灯箱（直角红/绿/蓝双线框 + 贯通实色底带 + 单色印刷徽记）──
            pad = 10
            band_h = 56
            # 贯通到底部的实色底带（像真实茶餐厅/粥铺灯箱下栏）
            d.rectangle([pad, ch - pad - band_h, cw - pad, ch - pad], fill=border + (255,))
            # 外粗内细硬朗直角边框
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=7)
            d.rectangle([pad + 10, pad + 10, cw - pad - 10, ch - pad - band_h - 6], outline=border + (145,), width=2)

            # 左侧印一枚与主色一致的复古单色圆形徽记（零黑块！）
            show_ic = (i % 2 == 0)
            if show_ic:
                paste_stamp_icon(cell, ic_idx, pad + 66, (ch - band_h) // 2 + 2, 74, fg, ring_rgb=border, alpha_mul=0.92)
                tx0, tx1 = pad + 124, cw - pad - 20
            else:
                tx0, tx1 = pad + 24, cw - pad - 24

            # 超大饱满主店名占满上半区
            tw_max = tx1 - tx0
            f_main, mw, mh, mbb = fit_font(title, tf_key, tw_max, 126, 98 if lang == 'zh' else 66)
            mx = tx0 + (tw_max - mw) // 2 - mbb[0]
            my = (ch - pad - band_h + pad) // 2 - mh // 2 - mbb[1] - 2
            # 细微立体底边压克力厚感
            d.text((mx + 2, my + 3), title, font=f_main, fill=(min(255, bg[0] - 48), min(255, bg[1] - 48), min(255, bg[2] - 44), 160))
            d.text((mx, my), title, font=f_main, fill=fg + (255,))

            # 底部实色带内排反白品类字
            f_sub, sw, sh, sbb = fit_font(sub, 'sans', cw - pad * 2 - 36, 36, 28 if lang == 'zh' else 24)
            sx = cw // 2 - sw // 2 - sbb[0]
            sy = ch - pad - band_h // 2 - sh // 2 - sbb[1]
            d.text((sx, sy), sub, font=f_sub, fill=sub_fg + (255,))

        elif style == 1:
            # ── 样式 1：暗夜港式真发光霓虹管牌（外发光管框 + 透明融合发光图标 + 霓虹大字）──
            pad = 12
            # 霓虹管外发光框
            glow_b = Image.new('RGBA', (cw, ch), (0, 0, 0, 0))
            gb = ImageDraw.Draw(glow_b)
            gb.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=18, outline=border + (240,), width=7)
            glow_b = glow_b.filter(ImageFilter.GaussianBlur(radius=5))
            cell.alpha_composite(glow_b)
            d = ImageDraw.Draw(cell)
            bright_b = tuple(min(255, int(c * 0.72 + 72)) for c in border)
            d.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=18, outline=bright_b + (255,), width=4)
            d.rounded_rectangle([pad + 9, pad + 9, cw - pad - 9, ch - pad - 9], radius=12, outline=acc + (155,), width=2)

            ic_right = (i % 2 == 1)
            ic_cx = (cw - pad - 68) if ic_right else (pad + 68)
            paste_neon_icon(cell, ic_idx, ic_cx, ch // 2, 92)

            tx0 = (pad + 24) if ic_right else (pad + 128)
            tx1 = (cw - pad - 128) if ic_right else (cw - pad - 24)
            tw_max = tx1 - tx0
            f_main, mw, mh, mbb = fit_font(title, tf_key, tw_max, 118, 88 if lang == 'zh' else 62)
            mx = tx0 + (tw_max - mw) // 2 - mbb[0]
            my = int(ch * 0.38) - mh // 2 - mbb[1]
            draw_neon_text(cell, (mx, my), title, f_main, fg, fg, blur=6)

            f_sub, sw, sh, sbb = fit_font(sub, 'sans', tw_max - 12, 36, 26 if lang == 'zh' else 22)
            sx = tx0 + (tw_max - sw) // 2 - sbb[0]
            sy = int(ch * 0.76) - sh // 2 - sbb[1]
            draw_neon_text(cell, (sx, sy), sub, f_sub, sub_fg, sub_fg, blur=3)

        elif style == 2:
            # ── 样式 2：大排档/五金行复古撞色烤漆铁皮门头（上下双色实栏 + 粗大错层投影字）──
            pad = 8
            band_h = 62
            # 底部明亮撞色实栏
            d.rectangle([pad, ch - pad - band_h, cw - pad, ch - pad], fill=border + (255,))
            # 外金属粗边 + 四角微铆钉
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=6)
            for rx, ry in [(pad + 12, pad + 12), (cw - pad - 12, pad + 12), (pad + 12, ch - pad - 12), (cw - pad - 12, ch - pad - 12)]:
                d.ellipse([rx - 4, ry - 4, rx + 4, ry + 4], fill=(245, 236, 210, 210))

            # 左侧印一个复古浅色单色图标（完全融在铁皮底上，不垫黑块）
            paste_stamp_icon(cell, ic_idx, pad + 64, (ch - band_h) // 2 + 2, 76, border, ring_rgb=None, alpha_mul=0.88)
            tx0, tx1 = pad + 118, cw - pad - 22
            tw_max = tx1 - tx0

            f_main, mw, mh, mbb = fit_font(title, tf_key, tw_max, 122, 92 if lang == 'zh' else 64)
            mx = tx0 + (tw_max - mw) // 2 - mbb[0]
            my = (ch - pad - band_h + pad) // 2 - mh // 2 - mbb[1] - 2
            d.text((mx + 4, my + 4), title, font=f_main, fill=(14, 10, 12, 210))
            d.text((mx, my), title, font=f_main, fill=fg + (255,))

            f_sub, sw, sh, sbb = fit_font(sub, 'sans', cw - pad * 2 - 48, 38, 28 if lang == 'zh' else 24)
            sx = cw // 2 - sw // 2 - sbb[0]
            sy = ch - pad - band_h // 2 - sh // 2 - sbb[1]
            d.text((sx, sy), sub, font=f_sub, fill=sub_fg + (255,))

        else:
            # ── 样式 3：传统老字号深漆描金木匾（回纹金框 + 书法描金大字 + 朱红阴刻小方印）──
            pad = 10
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=5)
            d.rectangle([pad + 9, pad + 9, cw - pad - 9, ch - pad - 9], outline=border + (185,), width=2)
            draw_huiwen_corners(d, pad + 14, pad + 14, cw - pad - 14, ch - pad - 14, border + (245,), w=3, sz=18)

            # 右侧放一枚传统朱红小方印章（取品类前两字）
            seal_txt = sub_zh[:2] if lang == 'zh' else "老号"
            draw_red_seal(cell, cw - pad - 54, int(ch * 0.43), 56, seal_txt, col=acc)

            tx0, tx1 = pad + 28, cw - pad - 92
            tw_max = tx1 - tx0
            f_main, mw, mh, mbb = fit_font(title, tf_key, tw_max, 124, 96 if lang == 'zh' else 60)
            mx = tx0 + (tw_max - mw) // 2 - mbb[0]
            my = int(ch * 0.42) - mh // 2 - mbb[1]
            d.text((mx + 3, my + 4), title, font=f_main, fill=(12, 6, 8, 220))
            d.text((mx, my), title, font=f_main, fill=fg + (255,))

            # 底部低调金线 + 典雅小号金字品类
            d.line([(pad + 44, ch - 62), (cw - pad - 44, ch - 62)], fill=border + (140,), width=2)
            f_sub, sw, sh, sbb = fit_font(sub, 'serif' if lang == 'zh' else 'sans', cw - 96, 32, 24 if lang == 'zh' else 20)
            sx = cw // 2 - sw // 2 - sbb[0]
            sy = ch - 38 - sh // 2 - sbb[1]
            d.text((sx, sy), sub, font=f_sub, fill=sub_fg + (255,))

        img.paste(cell, (x0, y0))

        # 生成精准自发光遮罩
        a = np.asarray(cell.convert('RGB')).astype(np.float32) / 255.0
        mx_c = a.max(2); mn_c = a.min(2); sat = (mx_c - mn_c) / np.maximum(mx_c, 1e-4)
        if is_bright:
            # 亮底压克力灯箱：整面温和透亮，深色字体剪影更锐利
            em = a * (0.44 * np.clip((mx_c - 0.18) / 0.55, 0, 1))[..., None]
        elif style == 1:
            # 霓虹招牌：发光字、光晕与灯管高自发光，暗底完全不发亮
            k = np.clip((mx_c - 0.24) / 0.42, 0, 1) * (0.65 + 0.35 * np.clip(sat / 0.35, 0, 1))
            em = a * (k * 1.0)[..., None]
        else:
            # 铁皮/木匾：金字白字与亮底带温和受光自发光，深底暗沉有实体感
            k = np.clip((mx_c - 0.40) / 0.42, 0, 1)
            em = a * (k * 0.72)[..., None]
        em_im = Image.fromarray((np.clip(em, 0, 1) * 255).astype(np.uint8), 'RGB').convert('RGBA')
        emis.paste(em_im, (x0, y0))

    img.convert('RGB').save(OUT / f'market_box_{lang}.png')
    emis.convert('RGB').save(OUT / f'market_box_{lang}_emis.png')
    print(f'saved market_box_{lang}.png + _emis.png (4x8, 512x256)')


def build_blade_atlas(lang):
    W, H = 2048, 2048
    COLS, ROWS = 10, 3  # 30 格，每格 204×682（0.30:1 经典港式细长竖招）
    cw, ch = W // COLS, H // ROWS
    img = Image.new('RGBA', (W, H), (22, 18, 28, 255))
    emis = Image.new('RGBA', (W, H), (0, 0, 0, 255))

    for i, (zh, sub_zh, en, sub_en, ic_idx, style, fkey) in enumerate(BLADE_SHOPS):
        col_i, row_i = i % COLS, i // COLS
        x0, y0 = col_i * cw, row_i * ch
        pal = PALETTES[style][i % len(PALETTES[style])]
        bg, border, fg, sub_fg, acc, is_bright = pal

        cell = make_textured_bg(cw, ch, bg, style)
        d = ImageDraw.Draw(cell)
        title = zh if lang == 'zh' else en
        sub = sub_zh if lang == 'zh' else sub_en
        tf_key = fkey if lang == 'zh' else ('bangers' if style == 1 else ('serif' if style == 3 else 'sans'))

        pad = 9
        band_h = 74
        if style == 0:
            # 亮底灯箱竖招：贯通实色底带 + 直角红/绿/蓝硬框 + 顶部单色印刷图标（无黑块）
            d.rectangle([pad, ch - pad - band_h, cw - pad, ch - pad], fill=border + (255,))
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=6)
            d.rectangle([pad + 8, pad + 8, cw - pad - 8, ch - pad - band_h - 5], outline=border + (135,), width=2)
            paste_stamp_icon(cell, ic_idx, cw // 2, 76, 76, fg, ring_rgb=border, alpha_mul=0.92)
        elif style == 1:
            # 霓虹竖招：高斯模糊外发光灯管框 + 顶部透明融合霓虹图标
            glow_b = Image.new('RGBA', (cw, ch), (0, 0, 0, 0))
            gb = ImageDraw.Draw(glow_b)
            gb.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=16, outline=border + (240,), width=6)
            glow_b = glow_b.filter(ImageFilter.GaussianBlur(radius=4))
            cell.alpha_composite(glow_b)
            d = ImageDraw.Draw(cell)
            bright_b = tuple(min(255, int(c * 0.72 + 72)) for c in border)
            d.rounded_rectangle([pad, pad, cw - pad, ch - pad], radius=16, outline=bright_b + (255,), width=4)
            paste_neon_icon(cell, ic_idx, cw // 2, 82, 88)
        elif style == 2:
            # 烤漆铁皮竖招：上下撞色实栏 + 顶部浅色单色图标
            d.rectangle([pad, ch - pad - band_h, cw - pad, ch - pad], fill=border + (255,))
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=5)
            paste_stamp_icon(cell, ic_idx, cw // 2, 76, 76, border, ring_rgb=None, alpha_mul=0.90)
        else:
            # 传统老字号木匾竖招：回纹金框 + 顶部低调小金纹（留出大字气势）
            d.rectangle([pad, pad, cw - pad, ch - pad], outline=border + (255,), width=5)
            d.rectangle([pad + 7, pad + 7, cw - pad - 7, ch - pad - 7], outline=border + (175,), width=2)
            draw_huiwen_corners(d, pad + 11, pad + 11, cw - pad - 11, ch - pad - 11, border + (240,), w=2, sz=13)
            paste_stamp_icon(cell, ic_idx, cw // 2, 72, 68, border, ring_rgb=None, alpha_mul=0.72)

        # 中央竖排超大饱满店名
        chars = list(title)
        top_y = 144
        bot_y = ch - pad - band_h - 14
        avail_h = bot_y - top_y
        n_ch = max(1, len(chars))
        char_sz = min(108 if lang == 'zh' else 66, max(28, int(avail_h / n_ch * 0.88)))
        f_ch = get_font(tf_key, char_sz)
        step = avail_h / n_ch
        for ci, ch_txt in enumerate(chars):
            bb = f_ch.getbbox(ch_txt)
            tw, th = bb[2] - bb[0], bb[3] - bb[1]
            cx = cw // 2 - tw // 2 - bb[0]
            cy = int(top_y + (ci + 0.5) * step) - th // 2 - bb[1]
            if style == 1:
                draw_neon_text(cell, (cx, cy), ch_txt, f_ch, fg, fg, blur=5)
            else:
                if not is_bright:
                    d.text((cx + 3, cy + 4), ch_txt, font=f_ch, fill=(10, 8, 12, 200))
                d.text((cx, cy), ch_txt, font=f_ch, fill=fg + (255,))

        # 底部品类区（灯箱/铁皮用贯通实色带反白字；木匾用朱红方印；霓虹用亮色霓虹副标）
        f_sub, sw, sh, sbb = fit_font(sub, 'sans', cw - 30, 44, 34 if lang == 'zh' else 24)
        sx = cw // 2 - sw // 2 - sbb[0]
        sy = ch - pad - band_h // 2 - sh // 2 - sbb[1]
        if style in (0, 2):
            d.text((sx, sy), sub, font=f_sub, fill=sub_fg + (255,))
        elif style == 3:
            draw_red_seal(cell, cw // 2, ch - pad - band_h // 2 - 2, 56, sub_zh[:2] if lang == 'zh' else "老号", col=acc)
        else:
            d.line([(pad + 22, ch - pad - band_h), (cw - pad - 22, ch - pad - band_h)], fill=acc + (210,), width=3)
            draw_neon_text(cell, (sx, sy), sub, f_sub, sub_fg, sub_fg, blur=3)

        img.paste(cell, (x0, y0))

        a = np.asarray(cell.convert('RGB')).astype(np.float32) / 255.0
        mx_c = a.max(2); mn_c = a.min(2); sat = (mx_c - mn_c) / np.maximum(mx_c, 1e-4)
        if is_bright:
            em = a * (0.44 * np.clip((mx_c - 0.18) / 0.55, 0, 1))[..., None]
        elif style == 1:
            k = np.clip((mx_c - 0.24) / 0.42, 0, 1) * (0.65 + 0.35 * np.clip(sat / 0.35, 0, 1))
            em = a * (k * 1.0)[..., None]
        else:
            k = np.clip((mx_c - 0.40) / 0.42, 0, 1)
            em = a * (k * 0.72)[..., None]
        em_im = Image.fromarray((np.clip(em, 0, 1) * 255).astype(np.uint8), 'RGB').convert('RGBA')
        emis.paste(em_im, (x0, y0))

    img.convert('RGB').save(OUT / f'market_blade_{lang}.png')
    emis.convert('RGB').save(OUT / f'market_blade_{lang}_emis.png')
    print(f'saved market_blade_{lang}.png + _emis.png (10x3, 204x682)')


for lg in ('zh', 'en'):
    build_box_atlas(lg)
    build_blade_atlas(lg)
