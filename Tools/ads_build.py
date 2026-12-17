"""12-17 楼上广告招牌：Tripo 生成的源图（ArtSource/Signs/ads1217/<名>/*.png）→ Assets/_Monster/Resources/Signs/<名>.png + <名>_emis.png
  python3 Tools/ads_build.py <名> <类型 print|neon> [长边像素=2048]
自发光遮罩（CityToon 的 _EmissionMap）：
  print（印刷广告，靠射灯照亮）：整张画面微亮（底图 × 0.22），画面里又亮又艳的部分（灯管、高光）再亮一些
  neon（霓虹灯管招牌）：只有又亮又艳的像素发光（灯管），铁皮底板不发光
"""
import sys, pathlib
import numpy as np
from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent.parent
name, kind = sys.argv[1], sys.argv[2]; L = int(sys.argv[3]) if len(sys.argv) > 3 else 2048
CROP = float(sys.argv[4]) if len(sys.argv) > 4 else 0   # 目标宽高比（0 = 不裁）：裁掉白底之后，比例还不对就从中间裁
src = sorted((ROOT / 'ArtSource/Signs/ads1217' / name).glob('*.[pj][np]g'))[-1]
im = Image.open(src).convert('RGB')
# 裁掉生成图外圈的白底（框外的留白）：从四边往里，整行 / 整列都接近白色的去掉
a0 = np.asarray(im).astype(np.float32) / 255
white = (a0.min(2) > 0.9)
rows = np.where(white.mean(1) < 0.4)[0]; cols = np.where(white.mean(0) < 0.4)[0]   # 招牌本体：一行 / 一列里六成以上不是白底（伸出框外的火焰、灯头这类零星像素不算）
if len(rows) and len(cols):
    x0, y0, x1, y1 = int(cols[0]), int(rows[0]), int(cols[-1]) + 1, int(rows[-1]) + 1
    m = max(2, round(min(x1 - x0, y1 - y0) * 0.012))   # 再往里收一点：去掉边上抗锯齿留下的浅色细边
    im = im.crop((x0 + m, y0 + m, x1 - m, y1 - m))
if CROP > 0:
    w, h = im.size
    if w / h > CROP * 1.03: nw = round(h * CROP); im = im.crop(((w - nw) // 2, 0, (w - nw) // 2 + nw, h))
    elif w / h < CROP / 1.03: nh = round(w / CROP); im = im.crop((0, (h - nh) // 2, w, (h - nh) // 2 + nh))
# 圆角招牌的四个角外面还是白底：从四边连通的近白像素换成招牌底板（铁皮盒）的深色，贴在底板上看不出
from PIL import ImageDraw
im = im.copy(); W0, H0 = im.size
for seed in [(0, 0), (W0 - 1, 0), (0, H0 - 1), (W0 - 1, H0 - 1)]:
    if min(im.getpixel(seed)) > 215: ImageDraw.floodfill(im, seed, (42, 34, 56), thresh=60)
s = L / max(im.size); im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
a = np.asarray(im).astype(np.float32) / 255
mx, mn = a.max(2), a.min(2); sat = (mx - mn) / np.maximum(mx, 1e-4)
def ss(e0, e1, x): t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)
neon = ss(0.62, 0.9, mx) * ss(0.3, 0.6, sat)
if kind == 'neon':
    # 灯管 = 很亮（接近白芯）且周围有辉光；画出来的实物（寿司鱼肉这类）亮但不到白芯 → 亮度门槛提高，并要求邻域里也偏亮（辉光）
    from PIL import ImageFilter
    blur = np.asarray(Image.fromarray((mx * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(6))).astype(np.float32) / 255
    neon = ss(0.8, 0.97, mx) * ss(0.2, 0.5, sat + (mx > 0.95)) * ss(0.35, 0.6, blur)
if kind == 'print': k = 0.13 + 0.27 * ss(0.45, 0.95, mx)   # 射灯照着的印刷画面：越亮的地方（奶白的字、高光）越亮
else: k = neon
emis = a * k[..., None]
out = ROOT / 'Assets/_Monster/Resources/Signs'
im.save(out / f'{name}.png'); Image.fromarray((np.clip(emis, 0, 1) * 255).astype(np.uint8)).save(out / f'{name}_emis.png')
print(name, im.size, 'emis mean', round(float(emis.mean()), 3), 'src', src.name)
