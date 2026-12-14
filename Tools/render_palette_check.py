"""12-14 色板模型审查图：导入一个 FBX，按车 / 港口共用的 16 色板上色（UV.x 指格子），背面一律染成纯红（看得到红 = 法线反 / 漏面），
Eevee 渲染 前 / 后 / 左 / 右 / 斜俯 五个角度 + 一张近景，拼成一张图。
  Blender -b -P Tools/render_palette_check.py -- <输出.png> <模型.fbx> [车身色格 0~8，默认 2 红] [近景：x y z 半径 ……（每 4 个数一处，模型米）]
  只要近景、不要五向：车身色格后面加 close 再跟近景参数"""
import bpy, math, sys
from mathutils import Vector
argv = sys.argv[sys.argv.index('--') + 1:]
out, fbx = argv[0], argv[1]
body = int(argv[2]) if len(argv) > 2 else 2
rest = argv[3:]; only_close = bool(rest) and rest[0] == 'close'
if only_close: rest = rest[1:]
closes = [(tuple(float(v) for v in rest[i:i + 3]), float(rest[i + 3])) for i in range(0, len(rest) - 3, 4)]

PAL = ["#f4f4f2", "#1e1f24", "#d2333a", "#2fb5a8", "#f2c53a", "#ff6fb0", "#a9b3bd", "#2f6fd6", "#7a3fbf",
       "#2b3a4c", "#18181c", "#e8e4d0", "#8a2a2a", "#fff6c0", "#2a2a30", "#c9ccd2"]
EMI = {11: "#fff4c8", 12: "#ff2a2a", 13: "#fff2a0"}
def hx(h): h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
def lin(c): return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
# 色板贴图（16×1，点采样）+ 自发光贴图；车身格换成 body 色
img = bpy.data.images.new('pal', 16, 1); emi = bpy.data.images.new('emi', 16, 1)
px, pe = [], []
for i in range(16):
    c = lin(hx(PAL[body] if i == 0 else PAL[i])); px += [*c, 1]
    e = lin(hx(EMI[i])) if i in EMI else (0, 0, 0); pe += [*e, 1]
img.pixels = px; emi.pixels = pe
mat = bpy.data.materials.new('palcheck'); mat.use_nodes = True; nt = mat.node_tree; N = nt.nodes; Lk = nt.links
bsdf = N['Principled BSDF']; bsdf.inputs['Roughness'].default_value = 0.85
tex = N.new('ShaderNodeTexImage'); tex.image = img; tex.interpolation = 'Closest'
tex2 = N.new('ShaderNodeTexImage'); tex2.image = emi; tex2.interpolation = 'Closest'
Lk.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
Lk.new(tex2.outputs['Color'], bsdf.inputs['Emission Color']); bsdf.inputs['Emission Strength'].default_value = 1.5
geo = N.new('ShaderNodeNewGeometry'); red = N.new('ShaderNodeEmission'); red.inputs['Color'].default_value = (1, 0, 0, 1); red.inputs['Strength'].default_value = 3
mix = N.new('ShaderNodeMixShader'); Lk.new(geo.outputs['Backfacing'], mix.inputs['Fac']); Lk.new(bsdf.outputs['BSDF'], mix.inputs[1]); Lk.new(red.outputs['Emission'], mix.inputs[2])
Lk.new(mix.outputs['Shader'], N['Material Output'].inputs['Surface'])
mn = Vector((1e9,) * 3); mx = Vector((-1e9,) * 3)
for o in obs:
    o.data.materials.clear(); o.data.materials.append(mat)
    for c in o.bound_box:
        w = o.matrix_world @ Vector(c); mn = Vector(map(min, mn, w)); mx = Vector(map(max, mx, w))
c = (mn + mx) / 2; size = (mx - mn).length
sc = bpy.context.scene
sc.render.engine = 'BLENDER_EEVEE_NEXT' if 'BLENDER_EEVEE_NEXT' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE'
sc.render.resolution_x = 900; sc.render.resolution_y = 640
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.2, 0.22, 0.28, 1); w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.9
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = 3.0
sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(35)); sc.collection.objects.link(sun)
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 40
views = [('front', (0, -1, 0.25)), ('back', (0, 1, 0.25)), ('left', (-1, 0, 0.25)), ('right', (1, 0, 0.25)), ('top34', (0.8, -0.9, 0.9))]
shots = []
import os
base = os.path.splitext(out)[0]
for name, d in ([] if only_close else views):
    d = Vector(d).normalized()
    cam.location = c + d * size * 1.25
    cam.rotation_euler = (c - cam.location).to_track_quat('-Z', 'Y').to_euler()
    f = f'{base}_{name}.png'; sc.render.filepath = f; bpy.ops.render.render(write_still=True); shots.append(f)
for k, (cc, r) in enumerate(closes):
    cc = Vector(cc); d = Vector((0.7, 0.8, 0.45)).normalized()
    cam.location = cc + d * r * 2.2; cam.rotation_euler = (cc - cam.location).to_track_quat('-Z', 'Y').to_euler()
    f = f'{base}_close{k}.png'; sc.render.filepath = f; bpy.ops.render.render(write_still=True); shots.append(f)
# 拼图（3 列）
W, Hh = 900, 640; cols = 3; rows = (len(shots) + cols - 1) // cols
grid = bpy.data.images.new('grid', W * cols, Hh * rows)
gp = [0.0] * (W * cols * Hh * rows * 4)
for k, f in enumerate(shots):
    im = bpy.data.images.load(f); p = list(im.pixels)
    ox, oy = (k % cols) * W, (rows - 1 - k // cols) * Hh
    for y in range(Hh):
        src = y * W * 4; dst = ((oy + y) * W * cols + ox) * 4
        gp[dst:dst + W * 4] = p[src:src + W * 4]
grid.pixels = gp; grid.filepath_raw = out; grid.file_format = 'PNG'; grid.save()
print('审查图', out, flush=True)
