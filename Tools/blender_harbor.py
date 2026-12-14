"""《我是怪兽》 · 港口：船（游艇 / 拖轮 / 快艇 / 集装箱驳船）+ 岸桥（集装箱吊车）+ 集装箱。真实尺寸米、色板 UV（同车的 16 色板：0 船身色由 Unity 换）
    Blender -b -P Tools/blender_harbor.py -- <输出目录>
船体 = 平面轮廓（尖船头）竖直挤出，上沿比下沿宽一点（外飘），水线以上一段船身色、下面一圈深色；上层建筑一层层退台。"""
import bpy, bmesh, sys, json, math, pathlib
from mathutils import Vector, Matrix

OUT = pathlib.Path(sys.argv[sys.argv.index('--') + 1])
OUT.mkdir(parents=True, exist_ok=True)
exec(open(pathlib.Path(__file__).with_name('blender_mesh_checks.py'), encoding='utf-8').read())
exec(open(pathlib.Path(__file__).with_name('blender_part.py'), encoding='utf-8').read())
# 车色板格：0 车身色（Unity 换） 9 深玻璃 10 黑 11 前灯（夜亮） 12 尾灯（夜亮） 13 暖黄灯（夜亮） 14 深灰 15 浅金属
BODY, GLASS, BLACK, HEAD, TAIL, LAMP, TRIM, CHROME = 0, 9, 10, 11, 12, 13, 14, 15
WHITE = 0   # 游艇船身用车身格，Unity 给白色
WHITEW = 6   # 船楼：车色板 6 = 浅灰白
STEELC = 14  # 钢构
LAMP2 = 13   # 救生艇（亮黄橙）


def hull_plan(L, W, bow=0.3):
    """船平面（逆时针），船头朝 -y"""
    y0, y1 = -L / 2, L / 2
    return [(0, y0), (W * 0.35, y0 + L * bow * 0.35), (W / 2, y0 + L * bow), (W / 2, y1 - 0.3), (W / 2 - 0.3, y1), (-W / 2 + 0.3, y1), (-W / 2, y1 - 0.3), (-W / 2, y0 + L * bow), (-W * 0.35, y0 + L * bow * 0.35)]


def hull(m, L, W, h, pal, flare=1.08):
    plan = hull_plan(L, W)
    S = lambda k: [(x * k, y * k) for (x, y) in plan]   # 等比缩放：侧面四边形保持平面（x、y 不同比例会扭曲出反面）
    m.prism(S(0.93), 0.0, 0.35, BLACK, S(0.96))         # 水线下的深色一圈
    m.prism(S(0.96), 0.35, 0.55, WHITEW, S(0.9622))      # 12-14 水线带（船壳上一道浅色细线）
    m.prism(S(0.9622), 0.55, h, pal, S(1.0))
    m.prism(S(0.985), h, h + 0.08, CHROME)              # 甲板


def beam(m, a, b, w, h, pal, up=(0, 0, 1)):
    """12-14 任意方向的方截面杆 a→b（斜撑、A 字架、楼梯梯段、拉杆）：截面 w（水平）× h"""
    a, b = Vector(a), Vector(b); d = (b - a).normalized(); u = Vector(up)
    if abs(d.dot(u)) > 0.95: u = Vector((1, 0, 0)) if abs(d.x) < 0.9 else Vector((0, 1, 0))
    s = d.cross(u).normalized() * (w / 2); t = s.cross(d).normalized() * (h / 2)
    c = [a - s - t, a + s - t, a + s + t, a - s + t, b - s - t, b + s - t, b + s + t, b - s + t]
    m.hexa([tuple(v) for v in c], pal)


def acyl(m, a, b, r, seg, pal):
    """12-14 任意轴向的圆柱 a→b（车轮、护舷轮胎、卷筒）"""
    a, b = Vector(a), Vector(b); d = (b - a).normalized()
    u = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
    s = d.cross(u).normalized(); t = s.cross(d).normalized()
    ring = [s * math.cos(2 * math.pi * (k + 0.5) / seg) * r + t * math.sin(2 * math.pi * (k + 0.5) / seg) * r for k in range(seg)]
    g = []
    for i in range(seg):
        j = (i + 1) % seg
        m.face([tuple(a + ring[i]), tuple(a + ring[j]), tuple(b + ring[j]), tuple(b + ring[i])], pal, g)
    m.face([tuple(a + v) for v in ring[::-1]], pal, g)
    m.face([tuple(b + v) for v in ring], pal, g)
    m.groups.append(g)


def railing(m, a, b, h, pal, step=3.0, t=0.16):
    """12-14 栏杆：a→b 沿线每 step 米一根立柱 + 顶上一根扶手（截面不小于 0.16 米：缩到城市比例后还看得见、不闪）"""
    a, b = Vector(a), Vector(b); L = (b - a).length; n = max(1, int(round(L / step)))
    for i in range(n + 1):
        p = a + (b - a) * (i / n)
        m.box(p.x - t / 2, p.y - t / 2, p.z, p.x + t / 2, p.y + t / 2, p.z + h, pal)
    beam(m, tuple(a + Vector((0, 0, h))), tuple(b + Vector((0, 0, h))), t, t, pal)


def yacht():
    m = Part()
    L, W = 14.0, 4.2
    hull(m, L, W, 1.6, WHITE)
    m.prism(hull_plan(L * 0.62, W * 0.82), 1.68, 3.1, WHITE)
    m.box(-W * 0.4, -L * 0.26, 2.0, W * 0.4, L * 0.25, 2.8, GLASS)
    m.prism(hull_plan(L * 0.4, W * 0.7), 3.1, 4.2, WHITE)
    m.box(-W * 0.34, -L * 0.17, 3.35, W * 0.34, L * 0.15, 3.95, GLASS)
    m.box(-W * 0.36, -L * 0.1, 4.2, W * 0.36, L * 0.18, 4.32, CHROME)
    m.box(-0.06, L * 0.05, 4.32, 0.06, L * 0.08, 5.6, CHROME)
    m.box(-0.15, L * 0.05 - 0.05, 5.6, 0.15, L * 0.08 + 0.05, 5.75, LAMP)
    m.box(-W * 0.38, L * 0.3, 1.68, W * 0.38, L * 0.46, 1.9, TRIM)   # 尾部泳台
    for sx in (-1, 1):   # 12-14 前甲板两侧栏杆
        railing(m, (sx * 1.9, -2.6, 1.68), (sx * 1.9, -L * 0.62 / 2 + 0.2, 1.68), 0.8, CHROME, step=1.6, t=0.1)
    return m.finish('yacht')


def tug():
    m = Part()
    L, W = 10.0, 4.0
    hull(m, L, W, 1.8, BODY)
    m.box(-W / 2 - 0.12, -L * 0.3, 0.6, -W / 2 * 0.95, L * 0.45, 1.0, BLACK)   # 两侧防撞胎带（压进船壳）
    m.box(W / 2 * 0.95, -L * 0.3, 0.6, W / 2 + 0.12, L * 0.45, 1.0, BLACK)
    m.box(-1.4, -L * 0.15, 1.88, 1.4, L * 0.2, 3.6, CHROME)
    m.box(-1.6, -L * 0.17, 3.6, 1.6, L * 0.05, 5.0, TRIM)
    m.box(-1.5, -L * 0.18, 4.0, 1.5, L * 0.04, 4.7, GLASS)
    m.box(-1.7, -L * 0.19, 5.0, 1.7, L * 0.07, 5.15, CHROME)
    m.cyl(0, L * 0.14, 3.6, 6.2, 0.45, 8, BLACK)
    m.cyl(0, L * 0.14, 5.4, 5.8, 0.5, 8, TAIL)
    m.box(-0.08, -L * 0.08, 5.15, 0.08, -L * 0.04, 6.4, CHROME)
    m.box(-0.18, -L * 0.07, 6.4, 0.18, -L * 0.05, 6.55, LAMP)
    # 12-14 船头大护舷（横着一根粗橡胶）+ 两侧挂的轮胎护舷 + 船尾拖缆桩 + 驾驶室侧窗
    acyl(m, (-0.9, -L / 2 + 0.25, 1.25), (0.9, -L / 2 + 0.25, 1.25), 0.42, 10, BLACK)
    for sx in (-1, 1):
        for yy in (-L * 0.18, 0.0, L * 0.18, L * 0.34):
            acyl(m, (sx * (W / 2 - 0.05), yy, 0.95), (sx * (W / 2 + 0.28), yy, 0.95), 0.32, 10, BLACK)
        m.box(sx * 1.6, -L * 0.15, 4.05, sx * 1.65, L * 0.02, 4.65, GLASS)
    m.cyl(0, L * 0.36, 1.88, 2.6, 0.32, 8, TRIM)
    m.box(-0.6, L * 0.36 - 0.12, 2.35, 0.6, L * 0.36 + 0.12, 2.5, TRIM)
    return m.finish('tug')


def speedboat():
    m = Part()
    L, W = 7.0, 2.4
    hull(m, L, W, 0.95, BODY, 1.05)
    m.slab((-L * 0.12, 0.99), (L * 0.02, 1.7), W * 0.8, 0.05, GLASS, shrink=0.0)   # 风挡底边压进甲板
    m.box(-W * 0.36, L * 0.05, 1.03, W * 0.36, L * 0.25, 1.4, CHROME)
    m.box(-0.5, L * 0.42, 0.4, 0.5, L * 0.5 + 0.35, 1.3, TRIM)   # 舷外机
    return m.finish('speedboat')


CW, CH = 2.44, 2.59   # 集装箱宽、高（米）


def container_box(m, cx, cy, z0, L, pal):
    """一只集装箱（长边沿 y）：箱体 + 两侧竖向波纹板（凸 3.5cm）+ 门端（+y）门框和四根锁杆 + 另一端三道竖肋 + 四角角件。
    所有构件都不超出 [z0, z0 + CH]，上下堆叠时刚好贴合"""
    x0, x1, y0, y1 = cx - CW / 2, cx + CW / 2, cy - L / 2, cy + L / 2
    m.box(x0, y0, z0, x1, y1, z0 + CH, pal)
    n = max(4, int((L - 0.6) / 0.62))
    for i in range(n):
        y = y0 + 0.35 + (L - 0.7) * (i + 0.5) / n
        for sx in (-1, 1):
            xa, xb = (x1, x1 + 0.035) if sx > 0 else (x0 - 0.035, x0)
            m.box(xa, y - 0.12, z0 + 0.12, xb, y + 0.12, z0 + CH - 0.12, pal)
    # 门端：外框（上下横梁 + 两侧立柱，凸 6cm）+ 四根锁杆（镀铬）
    m.box(x0, y1, z0, x1, y1 + 0.06, z0 + 0.14, TRIM)
    m.box(x0, y1, z0 + CH - 0.16, x1, y1 + 0.06, z0 + CH, TRIM)
    m.box(x0, y1, z0 + 0.14, x0 + 0.12, y1 + 0.06, z0 + CH - 0.16, TRIM)
    m.box(x1 - 0.12, y1, z0 + 0.14, x1, y1 + 0.06, z0 + CH - 0.16, TRIM)
    for x in (-0.82, -0.42, 0.42, 0.82):
        m.box(cx + x - 0.025, y1, z0 + 0.3, cx + x + 0.025, y1 + 0.085, z0 + CH - 0.3, CHROME)
    # 另一端：三道竖肋
    for x in (-0.6, 0.0, 0.6):
        m.box(cx + x - 0.1, y0 - 0.035, z0 + 0.12, cx + x + 0.1, y0, z0 + CH - 0.12, pal)
    # 四角角件（门端那头已有门框，只在另一头加）
    for sx in (-1, 1):
        for z in (z0, z0 + CH - 0.16):
            xa, xb = (x1 - 0.16, x1 + 0.02) if sx > 0 else (x0 - 0.02, x0 + 0.16)
            m.box(xa, y0 - 0.02, z, xb, y0 + 0.16, z + 0.16, TRIM)


def reefer_box(m, cx, cy, z0, L, pal):
    """12-14 冷藏箱：两侧是平板（只有上下两道横筋），门端同普通箱，另一端是凹进去的制冷机组面板（深色框 + 金属格栅 + 小状态灯）"""
    x0, x1, y0, y1 = cx - CW / 2, cx + CW / 2, cy - L / 2, cy + L / 2
    m.box(x0, y0 + 0.25, z0, x1, y1, z0 + CH, pal)
    m.box(x0, y0, z0, x1, y0 + 0.25, z0 + CH, TRIM)                     # 机组那头（深色）
    for sx in (-1, 1):
        for zz in (0.35, 0.7, 1.05, 1.4, 1.75, 2.1):   # 平板侧墙上的细横筋
            xa, xb = (x1, x1 + 0.03) if sx > 0 else (x0 - 0.03, x0)
            m.box(xa, y0 + 0.4, z0 + zz - 0.06, xb, y1 - 0.2, z0 + zz + 0.06, pal)
    m.box(x0, y1, z0, x1, y1 + 0.06, z0 + 0.14, TRIM)
    m.box(x0, y1, z0 + CH - 0.16, x1, y1 + 0.06, z0 + CH, TRIM)
    m.box(x0, y1, z0 + 0.14, x0 + 0.12, y1 + 0.06, z0 + CH - 0.16, TRIM)
    m.box(x1 - 0.12, y1, z0 + 0.14, x1, y1 + 0.06, z0 + CH - 0.16, TRIM)
    for x in (-0.82, -0.42, 0.42, 0.82):
        m.box(cx + x - 0.025, y1, z0 + 0.3, cx + x + 0.025, y1 + 0.085, z0 + CH - 0.3, CHROME)
    # 机组面板：上半格栅（两块）、下半压缩机舱门、角上状态灯
    for xa in (-1.0, 0.05):
        m.box(cx + xa, y0 - 0.04, z0 + 1.35, cx + xa + 0.95, y0, z0 + 2.35, CHROME)
    m.box(cx - 1.0, y0 - 0.03, z0 + 0.3, cx + 1.0, y0, z0 + 1.15, WHITEW)
    m.box(cx + 0.75, y0 - 0.06, z0 + 2.4, cx + 0.95, y0, z0 + 2.5, HEAD)


def container_reefer():
    m = Part()
    reefer_box(m, 0, 0, 0, 12.0, BODY)
    return m.finish('container_reefer')


def container():
    """岸边堆场用的单只 40 尺集装箱"""
    m = Part()
    container_box(m, 0, 0, 0, 12.0, BODY)
    return m.finish('container')


def container_ship():
    """集装箱船（52 × 10 米）：船体 + 船头锚机 / 桅杆 + 四个货舱（舱盖 + 三列集装箱，中间堆得高两边低）+ 舱与舱之间的绑扎桥
    + 船尾船楼（三层、两翼驾驶台带窗、烟囱带色环、救生艇吊在两侧）"""
    m = Part()
    L, W, h = 52.0, 10.0, 3.2
    hull(m, L, W, h, BODY, 1.03)
    deck = h + 0.08
    # 船头：锚机两台 + 桅杆 + 航行灯
    for sx in (-1, 1):
        m.box(sx * 1.3 - 0.5, -L / 2 + 6.0, deck, sx * 1.3 + 0.5, -L / 2 + 7.0, deck + 0.7, TRIM)
        m.cyl(sx * 1.3, -L / 2 + 6.5, deck + 0.7, deck + 0.9, 0.35, 8, CHROME)
    m.cyl(0, -L / 2 + 9.0, deck, deck + 6.0, 0.18, 8, CHROME)
    m.box(-0.2, -L / 2 + 8.8, deck + 6.0, 0.2, -L / 2 + 9.2, deck + 6.3, LAMP)
    # 货舱：四个，每个 = 舱盖 + 3 列 20 尺集装箱
    rng = __import__('random').Random(5)
    cols = [2, 7, 4, 3, 5, 8, 6, 1]
    bay0, pitch, bays = -11.5, 6.6, 4
    for b in range(bays):
        yc = bay0 + pitch * (b + 0.5)
        m.box(-4.1, yc - 3.2, deck, 4.1, yc + 3.2, deck + 0.42, TRIM)                       # 舱盖
        top = deck + 0.42
        for j, xc in enumerate((-2.6, 0.0, 2.6)):
            tiers = rng.choice([2, 3, 3]) if j == 1 else rng.choice([1, 2, 2])
            for t in range(tiers):
                container_box(m, xc, yc, top + t * CH, 6.06, rng.choice(cols))
        # 绑扎桥（舱与舱之间的钢架：两根立柱 + 一道横梁），立在甲板上
        if b < bays - 1:
            yb = yc + pitch / 2
            for x in (-4.3, 4.3):
                m.box(x - 0.1, yb - 0.08, deck, x + 0.1, yb + 0.08, deck + 2.4, STEELC)
            m.box(-4.4, yb - 0.08, deck + 2.4, 4.4, yb + 0.08, deck + 2.6, STEELC)
    # 船楼（y 17 ~ 23.5）
    ys0, ys1 = 17.0, 23.5
    m.box(-4.2, ys0, deck, 4.2, ys1, deck + 2.8, WHITEW)
    m.box(-3.6, ys0 + 0.4, deck + 2.8, 3.6, ys1 - 0.4, deck + 5.4, WHITEW)
    m.box(-5.2, ys0 + 0.2, deck + 5.4, 5.2, ys0 + 3.2, deck + 7.8, WHITEW)                 # 驾驶台（两翼伸出船宽）
    m.box(-5.15, ys0 + 0.17, deck + 6.4, 5.15, ys0 + 0.2, deck + 7.4, GLASS)                # 驾驶台前窗带
    for z in (deck + 1.2, deck + 3.9):                                                     # 舱室窗带
        m.box(-3.0, ys0 - 0.03 + (0.4 if z > deck + 2.8 else 0), z, 3.0, ys0 + (0.4 if z > deck + 2.8 else 0), z + 0.7, GLASS)
    m.box(-5.3, ys0 + 0.1, deck + 7.8, 5.3, ys0 + 3.3, deck + 8.0, TRIM)                    # 驾驶台顶
    m.box(-0.12, ys0 + 1.6, deck + 8.0, 0.12, ys0 + 1.84, deck + 10.5, CHROME)              # 雷达桅
    m.box(-1.0, ys0 + 1.62, deck + 9.6, 1.0, ys0 + 1.82, deck + 9.75, TRIM)                 # 雷达天线
    m.box(-0.2, ys0 + 1.52, deck + 10.5, 0.2, ys0 + 1.92, deck + 10.75, LAMP)
    m.cyl(0, ys1 - 1.8, deck + 5.4, deck + 9.5, 1.1, 10, TRIM)                               # 烟囱
    m.cyl(0, ys1 - 1.8, deck + 8.0, deck + 8.8, 1.12, 10, TAIL)                              # 烟囱色环
    # 救生艇：船楼两侧各一只，挂在两根吊臂上（吊臂贴着船楼侧墙）
    for sx in (-1, 1):
        xw = sx * 4.2
        for yy in (ys0 + 2.0, ys0 + 4.6):   # 吊臂从二层船楼侧墙（±3.6）伸出
            xa_, xb_ = sorted((sx * 3.6, xw + sx * 1.3))
            m.box(xa_, yy - 0.1, deck + 3.6, xb_, yy + 0.1, deck + 3.8, STEELC)
        xa, xb = sorted((xw + sx * 0.1, xw + sx * 1.3))
        m.box(xa, ys0 + 1.7, deck + 2.6, xb, ys0 + 4.9, deck + 3.6, LAMP2)
    # 12-14 细节：船头挡浪墙 + 锚，甲板系缆桩，船尾绞缆机 + 旗杆 + 尾灯，船楼两侧窗带，烟囱黑顶，驾驶台两翼舷灯
    plan = [(x * 0.985, y) for (x, y) in hull_plan(L, W)]
    for i in (7, 8, 0, 1, 2):   # 船头那几条边（从左舷经船尖到右舷）
        a_, b_ = plan[i], plan[(i + 1) % len(plan)]
        if i == 2: b_ = (b_[0], b_[1] + 2.0)
        if i == 7: a_ = (a_[0], a_[1] + 2.0)
        beam(m, (a_[0], a_[1], deck + 0.6), (b_[0], b_[1], deck + 0.6), 0.3, 1.2, BODY)
    for sx in (-1, 1):
        m.box(sx * 3.32, -L / 2 + 5.2, 1.9, sx * 3.62, -L / 2 + 6.4, 2.9, BLACK)       # 锚（半嵌在船壳斜面里）
        for yy in (-13.2, 15.8):
            for dy in (-0.45, 0.45):
                m.cyl(sx * 4.45, yy + dy, deck, deck + 0.6, 0.22, 8, TRIM)              # 系缆桩（一对）
        acyl(m, (sx * 1.6, 24.7, deck + 0.75), (sx * 3.2, 24.7, deck + 0.75), 0.5, 10, TRIM)   # 船尾绞缆机卷筒
        m.box(sx * 1.5, 24.1, deck, sx * 3.3, 25.3, deck + 0.3, TRIM)
        for z in (deck + 1.2, deck + 3.9):                                              # 船楼两侧窗带
            xw = 4.2 if z < deck + 2.8 else 3.6
            m.box(sx * xw, ys0 + 1.0, z, sx * (xw + 0.05), ys1 - 1.0, z + 0.7, GLASS)
    m.cyl(0, ys1 - 1.8, deck + 9.3, deck + 9.7, 1.12, 10, BLACK)                         # 烟囱黑顶
    beam(m, (0, 25.4, deck), (0, 25.4, deck + 4.5), 0.14, 0.14, CHROME)                   # 船尾旗杆
    m.box(-0.2, 25.47, deck + 1.0, 0.2, 25.67, deck + 1.3, HEAD)                          # 尾灯（贴在旗杆后面）
    m.box(5.2, ys0 + 1.2, deck + 6.0, 5.4, ys0 + 1.6, deck + 6.4, TAIL)                   # 左舷红灯（船头朝 -y，左舷是 +x）
    m.box(-5.4, ys0 + 1.2, deck + 6.0, -5.2, ys0 + 1.6, deck + 6.4, 3)                    # 右舷绿灯
    return m.finish('container_ship')


def sts_crane():
    """岸桥（-y 是海侧）。12-14 按真实岸桥的构造补细节：
    门架 = 四条下粗上细的箱形腿 + 行走台车（均衡梁 + 每角 4 个车轮）+ 两侧连系梁和斜撑 + 上横梁；
    吊臂 = 两根箱形主梁 + 横撑 + 平面交叉斜撑 + 小车轨道 + 两侧检修走道和栏杆；
    塔头 = 两侧各一副 A 字架（前后两条斜腿汇到顶上）+ 顶横梁 + 腰横梁，前拉杆拉吊臂、后拉杆拉后伸臂；
    后伸臂上的机房（百叶窗 + 门 + 顶边）；小车 + 驾驶室 + 钢缆 + 吊具，吊具底下吊着一只正在装卸的箱子；
    陆侧右腿外的之字形楼梯（梯段 + 平台 + 扶手 + 立柱落地）；门架上横梁和吊臂底下的泛光灯"""
    m = Part()
    SP, H, D = 9.0, 36.0, 8.0     # 门架半跨（沿岸）、上横梁底高、前后腿间距（垂直岸线）
    for sx in (-1, 1):
        for sy in (-1, 1):
            x, y = sx * SP, sy * D / 2
            # 箱形腿：底 1.4 见方、顶 1.0 见方
            m.prism([(x - 0.7, y - 0.7), (x + 0.7, y - 0.7), (x + 0.7, y + 0.7), (x - 0.7, y + 0.7)], 1.8, H, BODY,
                    [(x - 0.5, y - 0.5), (x + 0.5, y - 0.5), (x + 0.5, y + 0.5), (x - 0.5, y + 0.5)])
            # 行走台车：腿底座 + 均衡梁 + 4 个车轮（轮轴垂直岸线，沿岸滚）
            m.box(x - 0.95, y - 0.95, 1.35, x + 0.95, y + 0.95, 1.8, TRIM)
            m.box(x - 2.5, y - 0.55, 0.9, x + 2.5, y + 0.55, 1.35, TRIM)
            for wx in (-1.85, -0.62, 0.62, 1.85):
                acyl(m, (x + wx, y - 0.5, 0.46), (x + wx, y + 0.5, 0.46), 0.46, 10, BLACK)
        # 两侧连系梁（沿 y，高 12～13）+ 斜撑（从连系梁斜上到对面腿的顶部）
        m.box(sx * SP - 0.5, -D / 2, 12.0, sx * SP + 0.5, D / 2, 13.0, BODY)
        beam(m, (sx * SP, -D / 2 + 0.9, 12.9), (sx * SP, D / 2 - 0.9, H - 0.6), 0.6, 0.7, BODY, up=(1, 0, 0))
    for sy in (-1, 1):
        m.box(-SP - 0.6, sy * D / 2 - 0.6, H, SP + 0.6, sy * D / 2 + 0.6, H + 1.6, BODY)   # 上横梁
        for x in (-5.0, 0.0, 5.0):   # 上横梁底下的泛光灯（灯罩深色、灯面夜里亮）
            m.box(x - 0.55, sy * D / 2 - 0.35, H - 0.45, x + 0.55, sy * D / 2 + 0.35, H, TRIM)
            m.box(x - 0.45, sy * D / 2 - 0.28, H - 0.55, x + 0.45, sy * D / 2 + 0.28, H - 0.45, LAMP)
    # ── 吊臂：两根箱形主梁（海侧伸到 -40，陆侧后伸臂到 +14）
    for sx in (-1, 1):
        m.box(sx * 2.0 - 0.5, -40.0, H + 1.6, sx * 2.0 + 0.5, 14.0, H + 3.2, BODY)
        m.box(sx * 2.0 - 0.32, -40.0, H + 3.2, sx * 2.0 - 0.1, 14.0, H + 3.38, CHROME) if sx > 0 else m.box(sx * 2.0 + 0.1, -40.0, H + 3.2, sx * 2.0 + 0.32, 14.0, H + 3.38, CHROME)   # 小车轨道（主梁内侧顶上）
        # 外侧检修走道 + 栏杆（走道板挂在主梁外侧）
        xo = sx * 2.5; xw = sx * 3.5
        m.box(min(xo, xw), -39.0, H + 1.6, max(xo, xw), 13.0, H + 1.78, TRIM)
        railing(m, (sx * 3.4, -39.0, H + 1.78), (sx * 3.4, 13.0, H + 1.78), 1.1, TRIM, step=4.0)
    for i, y in enumerate(range(-38, 14, 6)):
        m.box(-1.5, y - 0.25, H + 2.0, 1.5, y + 0.25, H + 2.6, BODY)                      # 横撑（两头嵌进主梁）
        if y + 6 < 14:                                                                    # 平面交叉斜撑（主梁底下）
            ya, yb = (y, y + 6) if i % 2 == 0 else (y + 6, y)
            beam(m, (-1.55, ya, H + 1.85), (1.55, yb, H + 1.85), 0.3, 0.3, BODY)
    # 吊臂尖：端板 + 警示灯
    m.box(-2.5, -40.3, H + 1.6, 2.5, -40.0, H + 3.2, BODY)
    m.box(-0.3, -40.25, H + 3.2, 0.3, -39.65, H + 3.7, TAIL)
    # 吊臂底下的泛光灯（照船舱）
    for y in (-34.0, -26.0, -18.0):
        for sx in (-1, 1):
            m.box(sx * 2.0 - 0.45, y - 0.35, H + 1.2, sx * 2.0 + 0.45, y + 0.35, H + 1.6, TRIM)
            m.box(sx * 2.0 - 0.36, y - 0.28, H + 1.1, sx * 2.0 + 0.36, y + 0.28, H + 1.2, LAMP)
    # ── 塔头：两侧各一副 A 字架（前后斜腿落在主梁上，汇到顶）
    TOP = H + 15.0
    for sx in (-1, 1):
        ap = (sx * 1.6, 0.0, TOP)
        beam(m, (sx * 2.0, -4.2, H + 3.0), ap, 1.0, 1.0, BODY, up=(1, 0, 0))
        beam(m, (sx * 2.0, 4.2, H + 3.0), ap, 1.0, 1.0, BODY, up=(1, 0, 0))
        beam(m, (sx * 1.85, -2.2, H + 9.0), (sx * 1.85, 2.2, H + 9.0), 0.6, 0.6, BODY)   # A 字架腰杆
        # 前拉杆（两根）+ 后拉杆
        for (yy, zz) in ((-36.0, H + 3.2), (-24.0, H + 3.2), (12.5, H + 3.2)):
            beam(m, (sx * 1.6, 0.0, TOP - 0.6), (sx * 2.0, yy, zz), 0.32, 0.32, CHROME)
    m.box(-2.2, -0.6, TOP - 0.6, 2.2, 0.6, TOP + 0.5, BODY)    # 顶横梁
    m.box(-1.7, -0.4, H + 8.6, 1.7, 0.4, H + 9.4, BODY)        # 腰横梁
    # ── 机房：后伸臂上、两根主梁之间（坐在横撑上），百叶窗 + 门 + 顶边
    m.box(-1.5, 5.0, H + 2.3, 1.5, 11.8, H + 2.6, TRIM)          # 机房底板（两边贴着主梁内侧）
    m.box(-1.45, 5.0, H + 2.6, 1.45, 11.8, H + 6.4, WHITEW)
    m.box(-1.6, 4.85, H + 6.4, 1.6, 11.95, H + 6.65, TRIM)
    for yy in (6.2, 7.6, 9.0, 10.4):
        for sx in (-1, 1):
            m.box(sx * 1.39, yy, H + 4.0, sx * 1.51, yy + 0.9, H + 5.4, TRIM)   # 百叶窗（凸出墙面 6cm）
    m.box(-0.5, 11.8, H + 2.7, 0.5, 11.88, H + 4.8, TRIM)       # 机房后门
    # ── 小车 + 驾驶室 + 钢缆 + 吊具 + 吊着的箱子
    m.box(-2.8, -16.0, H + 3.38, 2.8, -7.0, H + 4.6, TRIM)       # 小车
    m.box(-0.5, -9.6, H + 1.5, 0.5, -8.4, H + 3.38, TRIM)        # 驾驶室吊杆（从两根主梁中间穿下来）
    m.box(-1.6, -10.9, H - 1.8, 1.6, -7.3, H + 1.5, TRIM)        # 驾驶室（挂在小车底下，司机往下看吊具）
    m.box(-1.5, -10.96, H - 1.2, 1.5, -10.9, H + 1.0, GLASS)
    for sx in (-1, 1):
        m.box(sx * 1.6, -10.5, H - 1.0, sx * 1.66, -7.7, H + 0.9, GLASS)   # 驾驶室两侧窗
    for sx in (-1, 1):
        for yy in (-14.6, -12.4):
            m.box(sx * 1.0 - 0.06, yy - 0.06, H - 13.4, sx * 1.0 + 0.06, yy + 0.06, H + 3.38, BLACK)   # 四根钢缆
    SY = 4   # 吊具：亮黄（色板 4，不发光）
    m.box(-1.3, -19.5, H - 14.8, 1.3, -7.5, H - 14.0, SY)
    m.box(-1.3, -14.8, H - 14.0, 1.3, -12.2, H - 13.4, SY)      # 吊具上架
    container_box(m, 0, -13.5, H - 14.8 - CH, 12.0, 7)          # 正在装卸的箱子
    # ── 之字形楼梯：陆侧右腿外侧（+y 面外），4 段从地面上到连系梁，平台两头各一根立柱落地
    yi, yo = D / 2 + 0.75, D / 2 + 1.85            # 梯宽 1.1
    xn, xf = SP - 0.75, SP - 6.2                    # 靠腿那头 / 远头（梯段约 41°）
    zs = [0.0, 3.0, 6.0, 9.0, 12.0]
    for k in range(4):
        z0, z1 = zs[k], zs[k + 1]
        a_, b_ = (xn - 1.0, xf + 1.0) if k % 2 == 0 else (xf + 1.0, xn - 1.0)
        beam(m, (a_, (yi + yo) / 2, z0 + 0.05), (b_, (yi + yo) / 2, z1 - 0.05), 1.1, 0.25, TRIM)          # 梯段
        beam(m, (a_, yo - 0.05, z0 + 1.0), (b_, yo - 0.05, z1 + 1.0), 0.12, 0.12, TRIM)                    # 扶手
    for z in zs[1:]:
        if z < 11.9: m.box(xn - 1.05, yi, z - 0.2, xn + 0.05, yo, z, TRIM)   # 靠腿平台（最上面一层由顶平台代替）
        m.box(xf - 0.05, yi, z - 0.2, xf + 1.05, yo, z, TRIM)   # 远头平台
    for x in (xn - 0.95, xf + 0.05):
        m.box(x - 0.1, yo - 0.2, 0.0, x + 0.1, yo, 12.0, TRIM)  # 平台外侧立柱落地
    m.box(xn - 1.05, D / 2 - 0.5, 11.8, SP, yo, 12.0, TRIM)   # 顶平台：接梯段、伸到连系梁底下
    return m.finish('sts_crane')

bpy.ops.wm.read_factory_settings(use_empty=True)
report = {}
for fn in (yacht, tug, speedboat, container_ship, container, container_reefer, sts_crane):
    ob, rep = fn()
    report[ob.name] = rep
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=str(OUT / f'{ob.name}.fbx'), use_selection=True, path_mode='STRIP', axis_forward='-Z', axis_up='Y',
                                                                                                    apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='FACE', bake_space_transform=True)
print('报告', json.dumps(report, ensure_ascii=False), flush=True)
