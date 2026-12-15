"""《我是怪兽》 · 2-2 霓虹大桥：倒 Y 形单塔斜拉桥的桥塔 + 两头的桥头堡。真实尺寸米、色板 UV（同车的 16 色板：0 由 Unity 换成浅钢灰）
    Blender -b -P Tools/blender_bridge.py -- <输出目录>
桥面（沿竖曲线弯的箱梁、护栏、路灯、拉索）在 Unity 里程序扫掠（Game/VrBridge.cs），这里的尺寸要和那边对上：
    · 桥轴 = y（+y 指向主跨 / 对岸），横向 = x，z 向上，z=0 是水面
    · 桥塔：承台顶 z=3；下横梁顶 z=PIER_TOP（桥面支座落在上面）；塔柱锚固区 z 78～98，拉索锚块外表面在塔柱两侧面外 ANCHOR_OUT
    · 桥头堡：车行门洞朝 +y，洞底 z=DECK_Z（= Unity 里桥面在岸边的高度 0.12 世界米 / 0.015），洞宽 ±PORTAL_HW
"""
import bpy, bmesh, sys, json, math, pathlib
from mathutils import Vector, Matrix

OUT = pathlib.Path(sys.argv[sys.argv.index('--') + 1])
OUT.mkdir(parents=True, exist_ok=True)
exec(open(pathlib.Path(__file__).with_name('blender_mesh_checks.py'), encoding='utf-8').read())
exec(open(pathlib.Path(__file__).with_name('blender_part.py'), encoding='utf-8').read())
BODY, GLASS, BLACK, HEAD, TAIL, LAMP, TRIM, CHROME = 0, 9, 10, 11, 12, 13, 14, 15
CONC = 0     # 混凝土 / 塔身（Unity 换浅钢灰）
WARM = 6     # 浅灰白（桥头堡石材饰面）

PIER_TOP = 17.4      # 下横梁顶（支座底）
ANCHOR_OUT = 0.45    # 锚块外表面 = 塔柱当高半宽 + 0.45（Unity 拉索上端从这里出：半宽 3.6→2.7 线性，z 66.8→100）
DECK_Z = 8.0         # 桥头堡门洞底（桥面顶）
PORTAL_HW = 7.6      # 门洞半宽（桥面车行道 + 人行道 13.3 米再留余量）


def beam(m, a, b, w, h, pal, up=(0, 0, 1)):
    a, b = Vector(a), Vector(b); d = (b - a).normalized(); u = Vector(up)
    if abs(d.dot(u)) > 0.95: u = Vector((1, 0, 0)) if abs(d.x) < 0.9 else Vector((0, 1, 0))
    s = d.cross(u).normalized() * (w / 2); t = s.cross(d).normalized() * (h / 2)
    c = [a - s - t, a + s - t, a + s + t, a - s + t, b - s - t, b + s - t, b + s + t, b - s + t]
    m.hexa([tuple(v) for v in c], pal)


def rect(x0, x1, y0, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def pylon():
    m = Part()
    # ── 承台：圆角长条（八边形倒角），水下一截深色，水线一圈黑色护舷
    def cap_ring(hx, hy, c):
        return [(-hx + c, -hy), (hx - c, -hy), (hx, -hy + c), (hx, hy - c), (hx - c, hy), (-hx + c, hy), (-hx, hy - c), (-hx, -hy + c)]
    m.prism(cap_ring(25.0, 9.0, 3.0), -3.0, 0.3, BLACK)
    m.prism(cap_ring(25.6, 9.6, 3.2), 0.3, 1.5, BLACK)            # 护舷带
    m.prism(cap_ring(25.0, 9.0, 3.0), 1.5, 3.0, CONC)
    # ── 两条斜腿：底在承台上（外 22 / 内 16），往上收拢到 z=60 并进塔柱过渡段
    for sx in (-1, 1):
        x0b, x1b, x0t, x1t = 16.0, 22.0, 0.5, 4.3
        yb, yt = 3.6, 3.0
        c = [(sx * x0b, -yb, 2.9), (sx * x1b, -yb, 2.9), (sx * x1b, yb, 2.9), (sx * x0b, yb, 2.9),
             (sx * x0t, -yt, 60.0), (sx * x1t, -yt, 60.0), (sx * x1t, yt, 60.0), (sx * x0t, yt, 60.0)]
        if sx < 0: c = [c[1], c[0], c[3], c[2], c[5], c[4], c[7], c[6]]   # 镜像后保持绕序
        m.hexa(c, CONC)
        # 腿根检修门：贴在外侧斜面上（沿腿轴方向的一块薄板，外凸 0.12 米）
        ax = Vector((sx * (x1t - x1b), 0, 60.0 - 2.9)).normalized()          # 外侧面沿腿往上的方向
        nrm = Vector((sx * (60.0 - 2.9), 0, -(x1t - x1b) * 1.0)).normalized()  # 外侧面法线（朝外）
        if nrm.x * sx < 0: nrm = -nrm
        base = Vector((sx * x1b, 0, 2.9)) + ax * 1.6
        beam(m, tuple(base - nrm * 0.05), tuple(base - nrm * 0.05 + ax * 3.4), 0.17, 2.0, BLACK, up=(0, 1, 0))
    # ── 下横梁（托桥面）：两腿之间，z 14～PIER_TOP，两头埋进腿里
    inner = lambda z: 16.0 + (0.5 - 16.0) * (z - 2.9) / (60 - 2.9)
    hx = inner(14.0) + 0.6
    m.box(-hx, -3.2, 14.0, hx, 3.2, PIER_TOP, CONC)
    for sx in (-1, 1):   # 支座（钢，四个）
        for sy in (-1, 1):
            m.box(sx * 6.2 - 0.9, sy * 1.6 - 0.9, PIER_TOP, sx * 6.2 + 0.9, sy * 1.6 + 0.9, PIER_TOP + 0.6, CHROME)
    # ── 塔柱过渡段 + 塔柱（下粗上细）
    m.box(-4.7, -3.35, 57.0, 4.7, 3.35, 67.0, CONC)
    m.prism(rect(-3.6, 3.6, -3.1, 3.1), 66.8, 100.0, CONC, rect(-2.7, 2.7, -2.6, 2.6))
    # 腰箍（过渡段上下两道装饰线，深色）
    for z in (57.0, 66.2):
        m.box(-4.85, -3.5, z, 4.85, 3.5, z + 0.8, TRIM)
    # ── 拉索锚块：塔柱两侧面，z 78～98 每 2 米一对（-y 给边跨、+y 给主跨），钢色小方块外凸。
    #    最低一对不能再低：最短那根索（桥面上离塔 14.7 米）进到塔柱宽度以内时必须已经高过过渡段（z 67），否则擦进塔身
    zs = [78.0 + 2.0 * k for k in range(11)]
    for z in zs:
        half = 3.6 + (2.7 - 3.6) * (z - 66.8) / (100 - 66.8)
        for sx in (-1, 1):
            for sy in (-1, 1):
                x0 = half - 0.2; x1 = half + ANCHOR_OUT
                m.box(sx * x0, sy * 0.6, z - 0.45, sx * x1, sy * 1.8, z + 0.45, CHROME)
    # ── 塔顶：帽梁 + 航空灯底座 + 两盏红灯 + 避雷针
    m.box(-3.1, -2.95, 100.0, 3.1, 2.95, 101.6, TRIM)
    m.box(-1.0, -1.0, 101.6, 1.0, 1.0, 102.4, TRIM)
    for sx in (-1, 1):
        m.box(sx * 2.0 - 0.55, -0.55, 101.6, sx * 2.0 + 0.55, 0.55, 102.9, TAIL)
    m.box(-0.15, -0.15, 102.4, 0.15, 0.15, 108.0, BLACK)
    # 塔柱中段一道检修平台（钢）+ 栏杆
    m.box(-4.2, -3.6, 70.0, 4.2, 3.6, 70.5, TRIM)
    # ── 承台上四盏往上打的泛光灯（暖白，夜里亮）
    for sx in (-1, 1):
        for sy in (-1, 1):
            m.box(sx * 12.0 - 0.8, sy * 6.0 - 0.6, 3.0, sx * 12.0 + 0.8, sy * 6.0 + 0.6, 3.5, TRIM)
            beam(m, (sx * 12.0, sy * 6.0, 3.45), (sx * 12.6, sy * 6.0, 4.6), 1.2, 1.0, LAMP)
    # 承台系船柱（四角）
    for sx in (-1, 1):
        for sy in (-1, 1):
            m.cyl(sx * 21.0, sy * 6.8, 3.0, 4.0, 0.45, 8, BLACK)
    return m.finish('bridge_pylon')


def panes(m, face, a0, a1, zz, h, seed):
    """一条窗带拆成一格一格的窗（格间露出墙面当窗间墙）：稀疏亮灯 —— 约 35% 暖黄、10% 冷白，其余暗玻璃（夜景不要每扇都亮）。
    face = (轴, 外表面坐标, 朝外符号)：轴 'y' = 前后面（窗沿 x 排），'x' = 两侧面（窗沿 y 排）"""
    ax, out, sg = face; pw, gap = 1.7, 0.35
    n = max(1, int((a1 - a0 + gap) // (pw + gap))); w = (a1 - a0 - gap * (n - 1)) / n
    for i in range(n):
        u0 = a0 + i * (w + gap); u1 = u0 + w
        r = (i * 7 + seed * 13 + int(zz) * 5) % 20
        pal = LAMP if r < 7 else HEAD if r < 9 else GLASS
        o0, o1 = out - sg * 0.2, out + sg * 0.05     # 嵌进墙 0.2、凸出 0.05
        if ax == 'y': m.box(u0, min(o0, o1), zz, u1, max(o0, o1), zz + h, pal)
        else: m.box(min(o0, o1), u0, zz, max(o0, o1), u1, zz + h, pal)


def bridgehead():
    """桥门楼（12-15 第三版：原来塔楼叠两段像写字楼 → 改成真正的桥头门楼）
    车行门洞朝 +y、洞底 z=DECK_Z、洞宽 ±PORTAL_HW、暗隧道尽头在 -D+1 —— 这些和 Unity 对位，不能动。
    造型：石材裙楼 → 门洞两侧一对方门塔（青铜四坡顶 + 灯笼 + 红色航空灯）→ 两塔之间厚门楣挂 NEON BAY 字牌 → 门楣后面是矮的平顶收费大厅"""
    # 12-15 用户：所有楼都要和城里的楼同一种风格 → 图集模式（城里 office 楼同一张图集），Unity 里用同一份模块楼材质
    m = Part(atlas={WARM: 'wall', CONC: 'frame', TRIM: 'base', BLACK: 'metal', GLASS: 'glass', LAMP: 'glass', HEAD: 'glass', 3: 'rail', TAIL: 'neon'})
    W, D = 11.5, 11.0            # 半宽 / 半深（23 × 22 米，落在 26.7 米的街区里）
    H = 6.2                      # 门洞净高
    ZP = DECK_Z + H              # 门洞顶 14.2
    # ── 裙楼（门洞以下）：勒脚 + 石材 + 底层暗色橱窗
    m.box(-W, -D, 0.0, W, D, 0.6, TRIM)
    m.box(-W + 0.2, -D + 0.2, 0.6, W - 0.2, D - 0.2, DECK_Z - 0.4, WARM)
    for k, sy in enumerate((-1, 1)):                                # 底层橱窗：一扇一扇（不是一整条玻璃）
        panes(m, ('y', sy * (D - 0.15), sy), -W + 1.5, W - 1.5, 1.2, 3.4, k + 7)
    for k, sx in enumerate((-1, 1)):
        panes(m, ('x', sx * (W - 0.15), sx), -D + 1.5, D - 1.5, 1.2, 3.4, k + 9)
    m.box(-W, -D, DECK_Z - 0.4, W, D, DECK_Z, TRIM)                 # 门洞层楼板外缘线
    # ── 隧道：尽头暗墙 + 洞内路面
    m.box(-PORTAL_HW, -D + 1.0, DECK_Z, PORTAL_HW, -D + 1.6, ZP, BLACK)
    m.box(-PORTAL_HW + 0.05, -D + 1.6, DECK_Z, PORTAL_HW - 0.05, D - 0.05, DECK_Z + 0.06, TRIM)
    # ── 两翼（门洞两侧，后段）：比门塔矮，侧面一条窗带，顶上浅灰女儿墙
    TW = 3.0                                                          # 门塔后边缘：门塔占 y ∈ [TW, D]
    ZW = ZP + 2.8                                                     # 两翼 / 大厅屋面 17.0
    for k, sx in enumerate((-1, 1)):
        x0, x1 = sorted((sx * PORTAL_HW, sx * W))
        m.box(x0, -D, DECK_Z, x1, TW, ZW, WARM)
        m.box(x0 - 0.1, -D - 0.1, ZW, x1 + 0.1, TW, ZW + 0.5, CONC)    # 女儿墙压顶（浅钢灰，俯看不黑）
        for j, zz in enumerate((DECK_Z + 2.0, DECK_Z + 5.4)):           # 两翼每层一条窗带（和城里楼一样层层有窗）
            panes(m, ('x', sx * W, sx), -D + 1.4, TW - 1.0, zz, 2.4, k + j * 5)
            panes(m, ('y', -D, -1), x0 + 0.8, x1 - 0.8, zz, 2.4, k + 2 + j * 5)
    # ── 收费大厅：门洞顶上、门楣后面的平顶（浅灰屋面 + 一圈压顶 + 两台屋顶设备）
    m.box(-PORTAL_HW, -D, ZP, PORTAL_HW, TW + 4.0, ZW, WARM)
    m.box(-PORTAL_HW, -D - 0.1, ZW, PORTAL_HW, -D + 0.5, ZW + 0.5, CONC)
    m.box(-2.6, -6.0, ZW, 2.6, -3.4, ZW + 1.4, CONC)                 # 屋顶机房
    m.box(-6.2, -8.6, ZW, -4.2, -6.6, ZW + 1.0, TRIM)                # 冷却塔
    # ── 门楣：横跨两塔之间、压在门洞正上方，前脸挂字牌
    YL0 = TW + 4.0                                                    # 门楣后面接大厅
    ZL = ZP + 5.6                                                     # 门楣顶 19.8
    m.box(-PORTAL_HW, YL0, ZP, PORTAL_HW, D, ZL, WARM)
    m.box(-PORTAL_HW, D - 0.05, ZL - 0.6, PORTAL_HW, D + 0.5, ZL, CONC)            # 门楣檐口（挑出 0.5）
    m.box(-PORTAL_HW, D - 0.05, ZP, PORTAL_HW, D + 0.3, ZP + 0.7, CONC)            # 门洞上沿压条
    m.box(-5.3, D - 0.05, ZP + 1.25, 5.3, D + 0.35, ZP + 4.25, BLACK)             # 字牌底板 10.6×3.0（Unity 贴 NEON BAY 9.67×2.2，图宽高比 4.4）
    # 门洞口两侧深色门框
    for sx in (-1, 1):
        x0, x1 = sorted((sx * (PORTAL_HW - 0.02), sx * (PORTAL_HW + 0.6)))
        m.box(x0, D - 0.05, DECK_Z, x1, D + 0.4, ZP, TRIM)
    # ── 一对门塔：方塔 3.9 × 8 米，门洞以上再高 12.4 米；正面一条竖窗、侧面两格；檐口 + 青铜四坡顶 + 灯笼 + 航空灯
    ZT = ZP + 12.4                                                    # 塔身顶 26.6
    for k, sx in enumerate((-1, 1)):
        x0, x1 = sorted((sx * PORTAL_HW, sx * W)); cx = (x0 + x1) / 2; cy = (TW + D) / 2
        m.box(x0, TW, DECK_Z, x1, D, ZT, WARM)
        for i, (xa, xb) in enumerate(((x0 - 0.15, x0 + 0.5), (x1 - 0.5, x1 + 0.15))):
            m.box(xa, D - 0.6, DECK_Z, xb, D + 0.15, ZT, CONC)                       # 正面两根壁柱
        for j, zz in enumerate((ZW + 1.2, ZW + 4.6)):                              # 正面竖窗：门洞以上每层一扇
            r = (k * 3 + j) % 3
            m.box(cx - 0.75, D - 0.2, zz, cx + 0.75, D + 0.05, zz + 2.6, LAMP if r == 0 else GLASS)
        for j, zz in enumerate((DECK_Z + 2.0, DECK_Z + 5.4, ZW + 1.2, ZW + 4.6)):   # 外侧面每层一排
            panes(m, ('x', sx * W, sx), TW + 1.2, D - 1.2, zz, 2.6, k * 2 + j + 4)
        m.box(x0 - 0.3, TW - 0.3, ZT, x1 + 0.3, D + 0.3, ZT + 0.6, CONC)          # 塔檐
        m.prism(rect(x0 - 0.1, x1 + 0.1, TW - 0.1, D + 0.1), ZT + 0.6, ZT + 3.2, 3,   # 青铜四坡顶（色板 3 青）
                rect(cx - 0.9, cx + 0.9, cy - 1.6, cy + 1.6))
        m.box(cx - 0.8, cy - 1.4, ZT + 3.2, cx + 0.8, cy + 1.4, ZT + 4.6, CONC)   # 灯笼框
        m.box(cx - 0.65, cy - 1.45, ZT + 3.45, cx + 0.65, cy + 1.45, ZT + 4.35, LAMP)
        m.box(cx - 0.85, cy - 0.65, ZT + 3.45, cx + 0.85, cy + 0.65, ZT + 4.35, LAMP)
        m.prism(rect(cx - 1.0, cx + 1.0, cy - 1.6, cy + 1.6), ZT + 4.6, ZT + 5.6, 3, rect(cx - 0.15, cx + 0.15, cy - 0.15, cy + 0.15))
        m.box(cx - 0.08, cy - 0.08, ZT + 5.6, cx + 0.08, cy + 0.08, ZT + 8.0, BLACK)
        m.box(cx - 0.3, cy - 0.3, ZT + 8.0, cx + 0.3, cy + 0.3, ZT + 8.6, TAIL)   # 红色航空灯
    return m.finish('bridge_head')


bpy.ops.wm.read_factory_settings(use_empty=True)
report = {}
for fn in (pylon, bridgehead):
    ob, rep = fn()
    report[ob.name] = rep
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=str(OUT / f'{ob.name}.fbx'), use_selection=True, path_mode='STRIP', axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='FACE', bake_space_transform=True)
print('报告', json.dumps(report, ensure_ascii=False), flush=True)
