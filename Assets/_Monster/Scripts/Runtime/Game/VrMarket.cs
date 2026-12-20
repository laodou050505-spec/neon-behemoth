// 12-18 第 7 步升级：1-3 南门夜市 60 家虚构小店 2K 店招图集体系 + 极简合批（大幅压降 1-3 渲染器与 SetPass，稳保 Pico Space Pro 90 帧）
//   · 60 家虚构真实感小店（30 横招 5×6 + 30 竖招 10×3，含店名 + 品类小字 + 霓虹图标 + 4 种设计样式，中英双语自动切换）
//   · 全局仅 3 个共享材质（横招图集 / 竖招图集 / 铁框支架）+ MaterialPropertyBlock 逐块控通电与断电闪烁，彻底消灭原版 900+ 独立材质与 360+ TextMeshPro
//   · 跨街灯泡串电线与灯泡全部网格合并（每串 2 个 Renderer + 2 个共享材质），从 1080 个渲染器压到 120 个
//   · 保留全部完整交互过程：手靠近预选晃动+共享描边+冒火星 → 扯断迸火星留断线头 → 闪屏熄灭 → 投掷砸楼/电站 → 楼塌随落
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrMarket : MonoBehaviour, GameView.IPropSource
    {
        class Sign
        {
            public Transform t; public MeshRenderer faceR; public Building b;
            public Vector3 mount, o, c0; public Quaternion r0;
            public float w, h, d, dist, y, gy, gt;
            public bool blade, gone;
            public float litAt = -1, power, hintK, wob, sparkCd, dieAt = -1;
        }
        class Stub { public Transform t; public Vector3 tip; public float t0, cd; }
        class Str { public Transform t; public MeshRenderer bulbR; public Building a, b; public Vector3 mid; public float dist, litAt = -1, fallT = -1; }

        readonly List<Sign> signs = new();
        readonly List<Stub> stubs = new();
        readonly List<Str> strs = new();

        static readonly Color Bulb = new(1f, 0.62f, 0.26f), BulbOff = new(0.2f, 0.15f, 0.1f);
        static readonly Color Dark = new(0.08f, 0.06f, 0.09f), HintC = new(0.55f, 1f, 0.95f);
        static readonly Color EmisOn = new(2.25f, 2.25f, 2.25f, 1f);

        GameView view; MonsterGame game; Vector3 C;
        Material matBox, matBlade, matFrame, matWire, matBulb, matHint, matStallTarp;
        readonly List<Vector3> steamPts = new();
        float steamCd;
        int steamCursor;
        Transform sharedHint; MeshRenderer[] sharedHintRs;
        MaterialPropertyBlock mpb; // 不能在 MonoBehaviour 字段初始化器里 new
        int boxCursor, bladeCursor;

        public int Count => signs.Count;

        // ───────── 图集静态工厂（供全城/MR 商铺底层复用，零额外材质）─────────
        public static Material CreateAtlasMaterial(bool blade, bool en)
        {
            string suf = en ? "en" : "zh";
            string key = blade ? $"Signs/market_blade_{suf}" : $"Signs/market_box_{suf}";
            var baseTex = Resources.Load<Texture2D>(key) ?? Resources.Load<Texture2D>(blade ? "Signs/market_blade_zh" : "Signs/market_box_zh");
            var emisTex = Resources.Load<Texture2D>(key + "_emis") ?? Resources.Load<Texture2D>(blade ? "Signs/market_blade_zh_emis" : "Signs/market_box_zh_emis");
            var m = new Material(Shader.Find("Monster/CityToon")) { name = blade ? "market_blade_atlas" : "market_box_atlas", enableInstancing = true };
            m.SetTexture("_BaseMap", baseTex);
            if (emisTex) m.SetTexture("_EmissionMap", emisTex);
            m.SetColor("_BaseColor", Color.white);
            m.SetColor("_EmissionColor", EmisOn);
            m.SetFloat("_NightGlow", 1f);
            m.SetFloat("_Glow", 0.28f);
            m.SetFloat("_RandomLit", 0f);
            m.SetFloat("_OutlineWidth", 0f);
            m.SetShaderPassEnabled("SRPDefaultUnlit", false);   // 12-19 真正关闭空描边 Pass，消除 1-3 双倍 SetPass
            m.SetFloat("_RimStrength", 0.08f);
            return m;
        }

        static readonly Dictionary<(bool blade, int idx, bool dbl), Mesh> atlasUnitCache = new();
        /// <summary>12-19 共享单位尺寸（1×1）图集面片缓存（全城/夜市共用最多 60 份 Mesh，大幅提升 GPU Instancing 合批率）</summary>
        public static Mesh GetAtlasUnitMesh(bool blade, int cellIdx, bool doubleSided)
        {
            int idx = ((cellIdx % 30) + 30) % 30;
            var key = (blade, idx, doubleSided);
            if (atlasUnitCache.TryGetValue(key, out var cached) && cached) return cached;
            var m = BuildAtlasFaceMesh(1f, 1f, doubleSided ? 0.5f : 0f, blade, idx, doubleSided);
            atlasUnitCache[key] = m;
            return m;
        }

        /// <summary>生成单个图集格的招牌面片网格（含精确像素 UV 防渗边；doubleSided 用于竖招双面）</summary>
        public static Mesh BuildAtlasFaceMesh(float w, float h, float halfD, bool blade, int cellIdx, bool doubleSided)
        {
            const float TexN = 2048f;
            int cols = blade ? 10 : 4, cw = blade ? 204 : 512, ch = blade ? 682 : 256;
            int idx = ((cellIdx % 30) + 30) % 30;
            int col = idx % cols, row = idx / cols;
            // 内缩 2px 杜绝 Mipmap 渗色
            float u0 = (col * cw + 2f) / TexN, u1 = ((col + 1) * cw - 2f) / TexN;
            float v1 = 1f - (row * ch + 2f) / TexN, v0 = 1f - ((row + 1) * ch - 2f) / TexN;

            float hw = w * 0.5f, hh = h * 0.5f, zf = -(halfD + 0.0005f);
            var verts = new List<Vector3>(doubleSided ? 8 : 4);
            var norms = new List<Vector3>(doubleSided ? 8 : 4);
            var uvs = new List<Vector2>(doubleSided ? 8 : 4);
            var tris = new List<int>(doubleSided ? 12 : 6);

            // 正面（朝 -Z 玩家方向，Unity 左手系从 -Z 往 +Z 看顺时针为正面：0 -> 3 -> 2, 0 -> 2 -> 1）
            verts.Add(new Vector3(-hw, -hh, zf)); verts.Add(new Vector3(hw, -hh, zf));
            verts.Add(new Vector3(hw, hh, zf));   verts.Add(new Vector3(-hw, hh, zf));
            for (int k = 0; k < 4; k++) norms.Add(Vector3.back);
            uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u1, v0));
            uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u0, v1));
            tris.Add(0); tris.Add(3); tris.Add(2); tris.Add(0); tris.Add(2); tris.Add(1);

            if (doubleSided)
            {
                float zb = halfD + 0.0005f;
                // 背面（朝 +Z 另一侧街道，从 +Z 往 -Z 看顺时针为正面：4 -> 7 -> 6, 4 -> 6 -> 5）
                verts.Add(new Vector3(hw, -hh, zb));  verts.Add(new Vector3(-hw, -hh, zb));
                verts.Add(new Vector3(-hw, hh, zb));  verts.Add(new Vector3(hw, hh, zb));
                for (int k = 0; k < 4; k++) norms.Add(Vector3.forward);
                uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u1, v0));
                uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u0, v1));
                tris.Add(4); tris.Add(7); tris.Add(6); tris.Add(4); tris.Add(6); tris.Add(5);
            }

            var mesh = new Mesh { name = blade ? "mkt_blade_face" : "mkt_box_face" };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>在近三圈的楼上挂 60 家虚构小店招牌；lit = false 时全灭，等 PowerWave 一圈圈点亮</summary>
        public static VrMarket Build(CityLayout city, CityBuilder builder, GameView view, Vector3 c, bool lit)
        {
            var go = new GameObject("VrMarket"); go.transform.SetParent(builder.root, true);
            var m = go.AddComponent<VrMarket>(); m.view = view; m.game = view ? view.game : null; m.C = c;
            m.InitSharedMaterials();

            var z = city.zones[0]; var u = z.u; var v = z.v; float step = z.cell * 3;
            var boxes = new Dictionary<int, (Vector3 mn, Vector3 mx)>();
            foreach (var b in city.buildings)
            {
                var bv = builder.View(b.id); if (!bv) continue;
                bool any = false; Vector3 mn = default, mx = default;
                foreach (var mf in bv.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh || !mf.name.StartsWith("Body")) continue;
                    var mb = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        var w = mf.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                        var q = new Vector3(Vector3.Dot(w - c, u), w.y, Vector3.Dot(w - c, v));
                        if (!any) { mn = mx = q; any = true; } else { mn = Vector3.Min(mn, q); mx = Vector3.Max(mx, q); }
                    }
                }
                if (any) boxes[b.id] = (mn, mx);
            }
            bool Free(Vector3 q, int self)
            {
                foreach (var kv in boxes) { if (kv.Key == self) continue; var (mn, mx) = kv.Value; if (q.x > mn.x - 0.004f && q.x < mx.x + 0.004f && q.z > mn.z - 0.004f && q.z < mx.z + 0.004f && q.y < mx.y) return false; }
                return true;
            }
            var rng = new System.Random(1213);
            float R(float a, float b2) => a + (float)rng.NextDouble() * (b2 - a);
            int n = 0;
            foreach (var b in city.buildings)
            {
                if (b.kind != BuildingKind.House || b.h <= 0 || !boxes.TryGetValue(b.id, out var bx)) continue;
                var (mn, mx) = bx; var cen = (mn + mx) * 0.5f;
                int ring = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(cen.x), Mathf.Abs(cen.z)) / step);
                if (ring < 1 || ring > 3) continue;
                float ground = mn.y, top = mx.y, hgt = top - ground;
                if (hgt < 0.07f) continue;
                var faces = new List<(Vector3 o, float score)>();
                foreach (var o in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                {
                    float e = Mathf.Abs(o.x) * (mx.x - mn.x) * 0.5f + Mathf.Abs(o.z) * (mx.z - mn.z) * 0.5f;
                    var probe = new Vector3(cen.x, ground + hgt * 0.5f, cen.z) + o * (e + 0.035f);
                    if (!Free(probe, b.id)) continue;
                    var toP = -new Vector3(cen.x, 0, cen.z).normalized;
                    float sc = Vector3.Dot(o, toP); if (sc < -0.3f) continue;
                    faces.Add((o, sc + R(0, 0.3f)));
                }
                if (faces.Count == 0) continue;
                faces.Sort((a2, b2) => b2.score.CompareTo(a2.score));
                int want = ring == 1 ? 3 : ring == 2 ? 2 : 1;
                for (int k = 0; k < want; k++)
                {
                    var (o, _) = faces[k % faces.Count];
                    var tan = Vector3.Cross(Vector3.up, o);
                    float e = Mathf.Abs(o.x) * (mx.x - mn.x) * 0.5f + Mathf.Abs(o.z) * (mx.z - mn.z) * 0.5f;
                    float faceW = Mathf.Abs(tan.x) * (mx.x - mn.x) + Mathf.Abs(tan.z) * (mx.z - mn.z);
                    int fi = k % faces.Count, slot = k / faces.Count, slots = (want - fi + faces.Count - 1) / faces.Count;
                    bool blade = hgt > 0.145f && (k + b.id) % 2 == 0;
                    // 严格匹配图集纵横比（横招 512:256 = 2.0 经典门头比例，竖招 204:682 ≈ 0.30），绝不拉伸变形
                    float sw, sh;
                    if (blade)
                    {
                        sw = R(0.034f, 0.042f);
                        sh = sw * (682f / 204f);
                        if (sh > hgt - 0.04f) { sh = Mathf.Max(0.07f, hgt - 0.045f); sw = sh * (204f / 682f); }
                    }
                    else
                    {
                        sw = Mathf.Min(faceW * (slots > 1 ? 0.48f : 0.78f), R(0.068f, 0.098f));
                        sh = sw * (256f / 512f);
                        if (sw < 0.044f) continue;
                    }
                    float side = slots <= 1 ? R(-0.2f, 0.2f) : Mathf.Lerp(-0.28f, 0.28f, slot / (float)(slots - 1)) + R(-0.02f, 0.02f);
                    float along = blade ? Mathf.Clamp(side + (side < 0 ? -0.15f : 0.15f), -0.4f, 0.4f) * faceW : side * Mathf.Max(0, faceW - sw);
                    float lo = ground + 0.042f + sh * 0.5f, hi = top - 0.018f - sh * 0.5f; if (hi < lo) continue;
                    float y = blade ? R(lo, hi) : R(lo, Mathf.Lerp(lo, hi, 0.55f));
                    var wallQ = new Vector3(cen.x, y, cen.z) + o * e + tan * along;
                    var wall = c + u * wallQ.x + v * wallQ.z; wall.y = y;
                    var ow = (u * o.x + v * o.z).normalized;
                    var s = m.Make(wall, ow, blade, sw, sh, rng, b);
                    s.dist = Vector3.Distance(new Vector3(wall.x, 0, wall.z), new Vector3(c.x, 0, c.z));
                    s.y = y; s.gy = ground; s.gt = top;
                    m.signs.Add(s); n++;
                }
            }

            // 跨街灯泡串（整串电线合并 1 Mesh + 整串灯泡合并 1 Mesh，大幅降渲染器开销）
            int ns = 0;
            foreach (var b in city.buildings)
            {
                if (ns >= 48 || b.kind != BuildingKind.House || b.h <= 0 || !boxes.TryGetValue(b.id, out var ba)) continue;
                var cen = (ba.mn + ba.mx) * 0.5f;
                int ring = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(cen.x), Mathf.Abs(cen.z)) / step); if (ring < 1 || ring > 2) continue;
                foreach (var o in new[] { Vector3.right, Vector3.forward })
                {
                    if (rng.NextDouble() > 0.65) continue;
                    var tan = Vector3.Cross(Vector3.up, o);
                    float tA0 = Vector3.Dot(ba.mn, tan), tA1 = Vector3.Dot(ba.mx, tan); if (tA0 > tA1) (tA0, tA1) = (tA1, tA0);
                    float fA = Mathf.Max(Vector3.Dot(ba.mn, o), Vector3.Dot(ba.mx, o));
                    Building other = null; float best = 9, fB = 0, t0 = 0, t1 = 0, topB = 0;
                    foreach (var kv in boxes)
                    {
                        if (kv.Key == b.id) continue; var (mn2, mx2) = kv.Value;
                        float near = Mathf.Min(Vector3.Dot(mn2, o), Vector3.Dot(mx2, o)), gap = near - fA;
                        if (gap < 0.07f || gap > 0.32f || gap > best) continue;
                        float u0 = Mathf.Max(tA0, Mathf.Min(Vector3.Dot(mn2, tan), Vector3.Dot(mx2, tan))), u1 = Mathf.Min(tA1, Mathf.Max(Vector3.Dot(mn2, tan), Vector3.Dot(mx2, tan)));
                        if (u1 - u0 < 0.04f) continue;
                        var ob = city.buildings.Find(x => x.id == kv.Key); if (ob == null || ob.kind == BuildingKind.Tower || ob.kind == BuildingKind.Station) continue;
                        best = gap; other = ob; fB = near; t0 = u0; t1 = u1; topB = mx2.y;
                    }
                    if (other == null) continue;
                    float tt = Mathf.Lerp(t0, t1, R(0.25f, 0.75f)), yy = Mathf.Min(ba.mx.y, topB) - R(0.012f, 0.03f);
                    if (yy < ba.mn.y + 0.05f) continue;
                    Vector3 W(float f, float t) { var q = o * f + tan * t; var w = c + u * q.x + v * q.z; w.y = yy; return w; }
                    m.strs.Add(m.MakeStringMerged(W(fA, tt), W(fB, tt), b, other, R(0.018f, 0.032f)));
                    ns++;
                }
            }
            foreach (var st in m.strs) { st.dist = Vector3.Distance(new Vector3(st.mid.x, 0, st.mid.z), new Vector3(c.x, 0, c.z)); m.SetBulbColor(st, lit ? Bulb * 1.3f : BulbOff, lit); if (lit) st.litAt = -99; }
            foreach (var s in m.signs) m.SetPower(s, lit ? 1 : 0);
            if (lit) foreach (var s in m.signs) s.litAt = -99;
            // 12-18 夜市地面大排档摊棚 + 折叠桌凳 + 暖光小吃推车 + 烤串热气（合并为 2 个静态 Mesh，仅 +2 DrawCall）
            m.BuildNightStalls(city, boxes, Free, c, u, v, step, rng);
            if (view) view.propSources.Add(m);
            Debug.Log($"[怪兽][VR] 夜市招牌（2K图集合批版）：{n} 块，灯泡串 {ns} 根，烤串热气点 {m.steamPts.Count} 处");
            return m;
        }

        void BuildNightStalls(CityLayout city, Dictionary<int, (Vector3 mn, Vector3 mx)> boxes, System.Func<Vector3, int, bool> free, Vector3 c, Vector3 u, Vector3 v, float step, System.Random rng)
        {
            VrElevated.EnsureMats();
            var pal = new Texture2D(4, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "stall_tarp_pal" };
            pal.SetPixel(0, 0, CityMaterials.Hex("#c43830")); // 夜市红棚
            pal.SetPixel(1, 0, CityMaterials.Hex("#2e68ad")); // 蓝棚
            pal.SetPixel(2, 0, CityMaterials.Hex("#df7828")); // 暖橙遮阳棚
            pal.SetPixel(3, 0, CityMaterials.Hex("#dcd0ae")); // 帆布米白棚
            pal.Apply();
            matStallTarp = new Material(CityMaterials.Toon) { name = "market_stall_tarp" };
            matStallTarp.SetTexture("_BaseMap", pal);
            matStallTarp.SetFloat("_OutlineWidth", 0.0012f);

            var mbFrame = new VrElevated.MB();
            var tv = new List<Vector3>(); var tn = new List<Vector3>(); var tuv = new List<Vector2>(); var tt = new List<int>();
            void AddTarpBox(Vector3 p, Quaternion q, Vector3 sz, int colIdx)
            {
                var cu = new Vector2((colIdx + 0.5f) / 4f, 0.5f);
                Vector3 X = q * Vector3.right * (sz.x * 0.5f), Y = q * Vector3.up * sz.y, Z = q * Vector3.forward * (sz.z * 0.5f);
                Vector3 c0 = p - X - Z, c1 = p + X - Z, c2 = p + X + Z, c3 = p - X + Z;
                void Q4(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nn)
                {
                    int k = tv.Count;
                    tv.Add(a); tv.Add(b); tv.Add(c); tv.Add(d);
                    for (int i = 0; i < 4; i++) { tn.Add(nn); tuv.Add(cu); }
                    var f = Vector3.Cross(b - a, c - a);
                    if (Vector3.Dot(f, nn) < 0) { tt.Add(k); tt.Add(k + 2); tt.Add(k + 1); tt.Add(k); tt.Add(k + 3); tt.Add(k + 2); }
                    else { tt.Add(k); tt.Add(k + 1); tt.Add(k + 2); tt.Add(k); tt.Add(k + 2); tt.Add(k + 3); }
                }
                Q4(c0, c1, c2, c3, -Y.normalized); Q4(c0 + Y, c1 + Y, c2 + Y, c3 + Y, Y.normalized);
                Q4(c0, c1, c1 + Y, c0 + Y, -Z.normalized); Q4(c3, c2, c2 + Y, c3 + Y, Z.normalized);
                Q4(c0, c3, c3 + Y, c0 + Y, -X.normalized); Q4(c1, c2, c2 + Y, c1 + Y, X.normalized);
            }
            void PlaceStall(Vector3 pos, Vector3 ow, float sw, float sd, float sh, int styleIdx, bool withTables, bool addSteam)
            {
                var tw = Vector3.Cross(Vector3.up, ow).normalized;
                var q = Quaternion.LookRotation(ow, Vector3.up);
                foreach (float sx in new[] { -sw * 0.46f, sw * 0.46f })
                    foreach (float sz in new[] { -sd * 0.44f, sd * 0.44f })
                        mbFrame.Box(pos + tw * sx + ow * sz, q, new Vector3(0.0032f, sh, 0.0032f), VrElevated.CDark);
                // 料理推车台 + 炭火烤炉槽 + 顶上暖白串灯条
                mbFrame.Box(pos - ow * (sd * 0.14f), q, new Vector3(sw * 0.82f, 0.018f, sd * 0.48f), VrElevated.CSteel);
                mbFrame.Box(pos - ow * (sd * 0.14f) + Vector3.up * 0.018f, q, new Vector3(sw * 0.74f, 0.003f, sd * 0.40f), VrElevated.CConcD);
                mbFrame.Box(pos + Vector3.up * (sh - 0.0055f), q, new Vector3(sw * 0.86f, 0.0036f, 0.0045f), VrElevated.CLamp);
                mbFrame.Box(pos + ow * (sd * 0.44f) + Vector3.up * (sh - 0.004f), q, new Vector3(sw * 0.90f, 0.0032f, 0.0032f), VrElevated.CYellow);
                // 前倾彩色大排档布蓬（红/蓝/橙/米白）
                var qRoof = q * Quaternion.Euler(9f, 0, 0);
                AddTarpBox(pos + Vector3.up * (sh - 0.001f), qRoof, new Vector3(sw + 0.008f, 0.0045f, sd + 0.010f), styleIdx % 4);
                if (withTables)
                {
                    foreach (float tx in new[] { -sw * 0.26f, sw * 0.26f })
                    {
                        var tp = pos + tw * tx + ow * (sd * 0.42f);
                        mbFrame.Box(tp + Vector3.up * 0.012f, q, new Vector3(0.020f, 0.0024f, 0.018f), VrElevated.CTile);
                        mbFrame.Box(tp, q, new Vector3(0.0038f, 0.012f, 0.0038f), VrElevated.CDark);
                        foreach (float ds in new[] { -0.013f, 0.013f })
                            AddTarpBox(tp + tw * ds, q, new Vector3(0.0075f, 0.008f, 0.0075f), (styleIdx + 1) % 2);
                    }
                }
                if (addSteam && steamPts.Count < 12)
                    steamPts.Add(pos - ow * (sd * 0.14f) + Vector3.up * 0.026f);
            }

            // A) 1-3 正中状态牌下方的 (4,6) 空广场直接建成「南门夜市中心排档区」（6 座对排彩色帐篷，靠东西边沿 ±0.145 彻底避开立牌双柱 ±0.085）
            var centerPos = c + v * 1.20f;
            float gy = c.y;
            mbFrame.Box(new Vector3(centerPos.x, gy, centerPos.z), Quaternion.LookRotation(v, Vector3.up), new Vector3(0.36f, 0.004f, 0.36f), VrElevated.CConcD);
            int ci = 0;
            foreach (float sx in new[] { -0.148f, 0.148f })
            {
                var ow = sx < 0 ? u : -u; // 两侧摊位面对中央步道
                foreach (float dz in new[] { -0.118f, 0f, 0.118f })
                {
                    var sp = new Vector3(centerPos.x, gy + 0.004f, centerPos.z) + u * sx + v * dz;
                    PlaceStall(sp, ow, 0.086f, 0.044f, 0.052f, ci++, false, ci % 2 == 0);
                }
            }
            // 中央步道南北两端放暖光小吃餐桌与红蓝塑料凳（避开中间两根状态牌柱子）
            foreach (float dz in new[] { -0.11f, 0.11f })
            {
                var tp = new Vector3(centerPos.x, gy + 0.004f, centerPos.z) + v * dz;
                var q0 = Quaternion.LookRotation(v, Vector3.up);
                mbFrame.Box(tp + Vector3.up * 0.013f, q0, new Vector3(0.036f, 0.003f, 0.026f), VrElevated.CTile);
                mbFrame.Box(tp, q0, new Vector3(0.005f, 0.013f, 0.005f), VrElevated.CDark);
                foreach (float dx in new[] { -0.024f, 0.024f })
                    AddTarpBox(tp + u * dx, q0, new Vector3(0.009f, 0.009f, 0.009f), dz < 0 ? 0 : 1);
            }

            // B) 沿近两圈临街住宅楼人行道布置大排档摊位
            int built = 0;
            foreach (var b in city.buildings)
            {
                if (built >= 28 || b.kind != BuildingKind.House || b.h <= 0 || !boxes.TryGetValue(b.id, out var bx)) continue;
                var (mn, mx) = bx; var cen = (mn + mx) * 0.5f;
                int ring = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(cen.x), Mathf.Abs(cen.z)) / step);
                if (ring < 1 || ring > 2) continue;
                float ground = mn.y;
                foreach (var o in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                {
                    if (built >= 28) break;
                    var tan = Vector3.Cross(Vector3.up, o);
                    float e = Mathf.Abs(o.x) * (mx.x - mn.x) * 0.5f + Mathf.Abs(o.z) * (mx.z - mn.z) * 0.5f;
                    float faceW = Mathf.Abs(tan.x) * (mx.x - mn.x) + Mathf.Abs(tan.z) * (mx.z - mn.z);
                    if (faceW < 0.068f) continue;
                    var toP = -new Vector3(cen.x, 0, cen.z).normalized;
                    if (Vector3.Dot(o, toP) < -0.25f) continue;
                    if (rng.NextDouble() > 0.85) continue;

                    float along = ((float)rng.NextDouble() - 0.5f) * Mathf.Max(0f, faceW - 0.080f);
                    var probe = new Vector3(cen.x, ground + 0.025f, cen.z) + o * (e + 0.028f) + tan * along;
                    if (!free(probe, b.id)) continue;

                    var ow = (u * o.x + v * o.z).normalized;
                    var pos = c + u * probe.x + v * probe.z; pos.y = ground;
                    float sw = Mathf.Min(faceW * 0.72f, 0.088f + (float)rng.NextDouble() * 0.020f);
                    PlaceStall(pos, ow, sw, 0.044f, 0.050f, built + 1, false, built % 3 == 0);
                    built++;
                    break;
                }
            }

            if (!mbFrame.Empty)
            {
                // 顶点已在世界坐标系中构建，必须用 worldPositionStays = true 抵消 builder.root 的 2x 缩放与位移
                var g1 = new GameObject("NightStallsFrame"); g1.transform.SetParent(transform, true);
                g1.AddComponent<MeshFilter>().sharedMesh = mbFrame.Make("mkt_stalls_frame");
                var r1 = g1.AddComponent<MeshRenderer>(); r1.sharedMaterial = VrElevated.LitMat;
                r1.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r1.receiveShadows = false;
            }
            if (tt.Count > 0)
            {
                var tm = new Mesh { name = "mkt_stalls_tarp", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                tm.SetVertices(tv); tm.SetNormals(tn); tm.SetUVs(0, tuv); tm.SetTriangles(tt, 0); tm.RecalculateBounds();
                var g2 = new GameObject("NightStallsTarp"); g2.transform.SetParent(transform, true);
                g2.AddComponent<MeshFilter>().sharedMesh = tm;
                var r2 = g2.AddComponent<MeshRenderer>(); r2.sharedMaterial = matStallTarp;
                r2.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r2.receiveShadows = false;
            }
        }

        void InitSharedMaterials()
        {
            mpb ??= new MaterialPropertyBlock();
            bool en = Loc.En;
            matBox = CreateAtlasMaterial(false, en);
            matBlade = CreateAtlasMaterial(true, en);
            matFrame = new Material(Shader.Find("Monster/CityToon")) { name = "market_frame", enableInstancing = true };
            matFrame.SetColor("_BaseColor", Dark);
            matFrame.SetFloat("_OutlineWidth", 0f);
            matFrame.SetShaderPassEnabled("SRPDefaultUnlit", false);
            matWire = new Material(CityMaterials.GlowShader) { name = "market_wire", enableInstancing = true };
            matWire.SetColor("_Color", new Color(0.05f, 0.045f, 0.06f));
            matBulb = new Material(CityMaterials.GlowShader) { name = "market_bulb", enableInstancing = true };
            matBulb.SetColor("_Color", Bulb * 1.25f);
            matHint = new Material(CityMaterials.GlowShader) { name = "market_hint" };
            matHint.SetColor("_Color", HintC);

            // 全局仅 1 个共享预选描边框，需要时贴到当前预选招牌上，省去 720 个隐藏 Cube
            sharedHint = new GameObject("MarketSharedHint").transform;
            sharedHint.SetParent(transform, false);
            var rs = new List<MeshRenderer>();
            foreach (var n in new[] { "T", "B", "L", "R" })
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = n;
                g.transform.SetParent(sharedHint, false);
                var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = matHint;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                rs.Add(r);
            }
            sharedHintRs = rs.ToArray();
            sharedHint.gameObject.SetActive(false);
        }

        Sign Make(Vector3 wall, Vector3 o, bool blade, float w, float h, System.Random rng, Building b)
        {
            var s = new Sign { b = b, blade = blade, w = w, h = h, d = blade ? 0.008f : 0.009f, o = o, mount = wall };
            var root = new GameObject(blade ? "MarketBlade" : "MarketBox").transform; root.SetParent(transform, true);
            float gap = blade ? 0.008f : 0.005f;
            if (blade) { root.position = wall + o * (gap + w * 0.5f); root.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, o), Vector3.up); }
            else { root.position = wall + o * (gap + s.d * 0.5f); root.rotation = Quaternion.LookRotation(-o, Vector3.up); }
            s.t = root; s.c0 = root.position; s.r0 = root.rotation;

            // 1) 12-19 铁框改用全局共享单位立方体 + Instancing 合批；12-20 修正 CityMeshes.Box() 底面原点(y=0..1)偏移半高，杜绝招牌背后露半截黑板
            var bodyGo = new GameObject("Frame"); bodyGo.transform.SetParent(root, false);
            bodyGo.transform.localPosition = new Vector3(0f, -h * 0.5f, 0f);
            bodyGo.transform.localScale = new Vector3(w, h, s.d);
            bodyGo.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Box();
            var bodyR = bodyGo.AddComponent<MeshRenderer>(); bodyR.sharedMaterial = matFrame;
            bodyR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; bodyR.receiveShadows = false;

            // 2) 2K 店招图集面片：复用 30 格缓存单位网格 + localScale 缩放，同格招牌自动 GPU Instancing 合批
            int cellIdx = blade ? (bladeCursor++ % 30) : (boxCursor++ % 30);
            var faceGo = new GameObject("SignFace"); faceGo.transform.SetParent(root, false);
            faceGo.transform.localPosition = new Vector3(0f, 0f, blade ? 0f : -(s.d * 0.5f + 0.0005f));
            faceGo.transform.localScale = new Vector3(w * 0.96f, h * 0.96f, blade ? (s.d + 0.0012f) : 1f);
            faceGo.AddComponent<MeshFilter>().sharedMesh = GetAtlasUnitMesh(blade, cellIdx, blade);
            var faceR = faceGo.AddComponent<MeshRenderer>(); faceR.sharedMaterial = blade ? matBlade : matBox;
            faceR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; faceR.receiveShadows = false;
            s.faceR = faceR;
            return s;
        }

        static void AppendBox(List<Vector3> vs, List<Vector3> ns, List<int> ts, Vector3 center, Quaternion rot, Vector3 size)
        {
            var hx = size.x * 0.5f; var hy = size.y * 0.5f; var hz = size.z * 0.5f;
            Vector3[] fn = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            Vector3[,] fv =
            {
                { new(-hx,-hy, hz), new( hx,-hy, hz), new( hx, hy, hz), new(-hx, hy, hz) },
                { new( hx,-hy,-hz), new(-hx,-hy,-hz), new(-hx, hy,-hz), new( hx, hy,-hz) },
                { new( hx,-hy, hz), new( hx,-hy,-hz), new( hx, hy,-hz), new( hx, hy, hz) },
                { new(-hx,-hy,-hz), new(-hx,-hy, hz), new(-hx, hy, hz), new(-hx, hy,-hz) },
                { new(-hx, hy, hz), new( hx, hy, hz), new( hx, hy,-hz), new(-hx, hy,-hz) },
                { new(-hx,-hy,-hz), new( hx,-hy,-hz), new( hx,-hy, hz), new(-hx,-hy, hz) },
            };
            for (int f = 0; f < 6; f++)
            {
                int b = vs.Count; var n = rot * fn[f];
                for (int k = 0; k < 4; k++) { vs.Add(center + rot * fv[f, k]); ns.Add(n); }
                ts.Add(b); ts.Add(b + 2); ts.Add(b + 1); ts.Add(b); ts.Add(b + 3); ts.Add(b + 2);
            }
        }

        /// <summary>整串电线合并 1 Mesh + 整串灯泡合并 1 Mesh（零冗余 GameObject，大幅降低 DrawCall）</summary>
        Str MakeStringMerged(Vector3 a, Vector3 b, Building ba, Building bb, float sag)
        {
            var root = new GameObject("MarketString").transform; root.SetParent(transform, true);
            Vector3 mid = (a + b) * 0.5f; root.position = mid;
            Vector3 P(float x) => Vector3.Lerp(a, b, x) + Vector3.down * (sag * 4f * x * (1f - x)) - mid;

            var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wt = new List<int>();
            const int N = 8;
            for (int i = 0; i < N; i++)
            {
                Vector3 p0 = P(i / (float)N), p1 = P((i + 1) / (float)N);
                var dir = p1 - p0; float len = dir.magnitude;
                if (len < 1e-4f) continue;
                AppendBox(wv, wn, wt, (p0 + p1) * 0.5f, Quaternion.LookRotation(dir), new Vector3(0.002f, 0.002f, len));
            }
            var wMesh = new Mesh { name = "mkt_wire" }; wMesh.SetVertices(wv); wMesh.SetNormals(wn); wMesh.SetTriangles(wt, 0); wMesh.RecalculateBounds();
            var wGo = new GameObject("Wire"); wGo.transform.SetParent(root, false);
            wGo.AddComponent<MeshFilter>().sharedMesh = wMesh;
            var wR = wGo.AddComponent<MeshRenderer>(); wR.sharedMaterial = matWire;
            wR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; wR.receiveShadows = false;

            var bv = new List<Vector3>(); var bn = new List<Vector3>(); var bt = new List<int>();
            int nb = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.036f));
            for (int i = 1; i < nb; i++)
                AppendBox(bv, bn, bt, P(i / (float)nb) + Vector3.down * 0.005f, Quaternion.identity, new Vector3(0.0075f, 0.0085f, 0.0075f));
            var bMesh = new Mesh { name = "mkt_bulbs" }; bMesh.SetVertices(bv); bMesh.SetNormals(bn); bMesh.SetTriangles(bt, 0); bMesh.RecalculateBounds();
            var bGo = new GameObject("Bulbs"); bGo.transform.SetParent(root, false);
            bGo.AddComponent<MeshFilter>().sharedMesh = bMesh;
            var bR = bGo.AddComponent<MeshRenderer>(); bR.sharedMaterial = matBulb;
            bR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; bR.receiveShadows = false;

            return new Str { t = root, bulbR = bR, a = ba, b = bb, mid = mid + P(0.5f) };
        }

        void SetPower(Sign s, float k)
        {
            s.power = k;
            if (!s.faceR) return;
            // 12-19 SRP Batcher 稳 90 帧优化：满电常态直接清空 PropertyBlock 回归共享材质合批，压降 1-3 夜市 SetPass
            if (k >= 0.99f) { s.faceR.SetPropertyBlock(null); return; }
            mpb ??= new MaterialPropertyBlock();
            s.faceR.GetPropertyBlock(mpb);
            mpb.SetFloat("_NightGlow", Mathf.Clamp01(k));
            mpb.SetColor("_BaseColor", Color.Lerp(new Color(0.45f, 0.42f, 0.48f, 1f), Color.white, Mathf.Clamp01(k)));
            s.faceR.SetPropertyBlock(mpb);
        }

        void SetBulbColor(Str st, Color c, bool useSharedLit = false)
        {
            if (!st.bulbR) return;
            if (useSharedLit) { st.bulbR.SetPropertyBlock(null); return; }
            mpb ??= new MaterialPropertyBlock();
            st.bulbR.GetPropertyBlock(mpb);
            mpb.SetColor("_Color", c);
            st.bulbR.SetPropertyBlock(mpb);
        }

        public void PowerWave(float r)
        {
            foreach (var s in signs) if (!s.gone && s.litAt < 0 && s.dist <= r) s.litAt = Time.time;
            foreach (var st in strs) if (st.litAt < 0 && st.dist <= r) st.litAt = Time.time;
        }
        public void PowerAll() => PowerWave(1e9f);

        // ───────── 抓拔交互（IPropSource）─────────
        Sign Nearest(Vector3 p, float r)
        {
            Sign best = null; float bd = float.MaxValue;
            foreach (var s in signs)
            {
                if (s.gone || !s.t) continue;
                float d = Vector3.Distance(s.c0, p) - Mathf.Max(s.w, s.h) * 0.35f;
                if (d < r && d < bd) { bd = d; best = s; }
            }
            return best;
        }
        public bool Peek(Vector3 p, float r, out Vector3 at) { var s = Nearest(p, r); at = s != null ? s.c0 : default; return s != null; }
        public Transform Take(Vector3 p, float r)
        {
            var s = Nearest(p, r); if (s == null) return null;
            s.gone = true; s.dieAt = Time.time;
            if (sharedHint) sharedHint.gameObject.SetActive(false);
            if (view) view.Sparks(s.mount + s.o * 0.004f, 16, new Color(1f, 0.8f, 0.35f), 0.35f);
            MonsterAudio.Play("sfx_neon", s.mount, 0.55f, 1.5f);
            MonsterAudio.Play("sfx_clang", s.mount, 0.3f, 1.9f);
            var stub = new GameObject("WireStub").transform; stub.SetParent(transform, true);
            var tip = s.mount + s.o * 0.012f + Vector3.down * 0.014f;
            stub.position = (s.mount + tip) * 0.5f; stub.rotation = Quaternion.LookRotation(tip - s.mount);
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = "Wire";
            g.transform.SetParent(stub, false); g.transform.localScale = new Vector3(0.0016f, 0.0016f, (tip - s.mount).magnitude);
            var rr = g.GetComponent<MeshRenderer>(); rr.sharedMaterial = matWire; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            stubs.Add(new Stub { t = stub, tip = tip, t0 = Time.time });
            s.t.rotation = s.r0;
            return s.t;
        }

        void PositionHint(Sign s, float pk)
        {
            if (!sharedHint) return;
            sharedHint.gameObject.SetActive(true);
            sharedHint.SetPositionAndRotation(s.t.position, s.t.rotation);
            sharedHint.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(Time.time * 9f));
            float hw = s.w + 0.006f, hh = s.h + 0.006f, tk = 0.002f, hz = s.blade ? 0 : -(s.d * 0.5f + 0.0015f), hd = s.blade ? s.d + 0.004f : 0.0015f;
            sharedHintRs[0].transform.localPosition = new Vector3(0, hh * 0.5f, hz);  sharedHintRs[0].transform.localScale = new Vector3(hw, tk, hd);
            sharedHintRs[1].transform.localPosition = new Vector3(0, -hh * 0.5f, hz); sharedHintRs[1].transform.localScale = new Vector3(hw, tk, hd);
            sharedHintRs[2].transform.localPosition = new Vector3(-hw * 0.5f, 0, hz); sharedHintRs[2].transform.localScale = new Vector3(tk, hh, hd);
            sharedHintRs[3].transform.localPosition = new Vector3(hw * 0.5f, 0, hz);  sharedHintRs[3].transform.localScale = new Vector3(tk, hh, hd);
            matHint.SetColor("_Color", HintC * pk);
        }

        float introHintT; bool introHintDone;
        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            // 12-19 开局环境可供性微提示：开场 2.4~4.2 秒让离玩家最近的一块已通电招牌轻晃并滋滋冒火星，自然引导玩家伸手扯下来扔
            Sign introSign = null;
            if (!introHintDone && MonsterMR.CityShown)
            {
                introHintT += dt;
                if (introHintT > 2.4f && introHintT < 4.2f)
                {
                    float bestD = 99f;
                    foreach (var s0 in signs)
                        if (!s0.gone && s0.t && s0.dist < bestD) { bestD = s0.dist; introSign = s0; }
                }
                else if (introHintT >= 4.2f) introHintDone = true;
            }
            Sign activeHint = null;
            for (int i = 0; i < signs.Count; i++)
            {
                var s = signs[i]; if (!s.t) continue;
                if (!s.gone && s.litAt > -50 && s.litAt >= 0)
                {
                    float x = now - s.litAt;
                    if (x < 0.35f)
                    {
                        bool on = x < 0.05f || (x > 0.12f && x < 0.17f) || x > 0.27f;
                        SetPower(s, on ? (x > 0.27f ? 1f : 0.68f) : 0.08f);
                        if (x < dt * 1.5f && (i % 6 == 0)) MonsterAudio.Play("sfx_neon", s.t.position, 0.12f, 0.9f + (i % 7) * 0.05f);
                    }
                    else if (s.power < 1f) SetPower(s, 1f);
                }
                if (s.gone && s.dieAt >= 0)
                {
                    float x = now - s.dieAt;
                    if (x < 0.6f) SetPower(s, (x < 0.1f || (x > 0.22f && x < 0.3f)) ? 0.85f : Mathf.Lerp(0.5f, 0.06f, x / 0.6f));
                    else { SetPower(s, 0.06f); s.dieAt = -1; }
                    continue;
                }
                if (s.gone) continue;
                if (s.b != null && s.b.h < s.b.maxH && s.gy + (s.gt - s.gy) * s.b.h / Mathf.Max(1, s.b.maxH) < s.y + s.h * 0.2f)
                {
                    s.gone = true; s.dieAt = now;
                    if (view) { view.Sparks(s.mount, 8, new Color(1f, 0.8f, 0.35f), 0.25f); s.t.SetParent(null, true); view.AddWreck(s.t, s.o * 0.12f + Vector3.up * 0.05f); }
                    continue;
                }
                bool hinted = (s == introSign);
                if (!hinted && game != null) foreach (var gh in game.grabHint.Values) if (gh.hasProp && (gh.prop - s.c0).sqrMagnitude < 1e-6f) { hinted = true; break; }
                s.hintK = Mathf.MoveTowards(s.hintK, hinted ? 1f : 0f, dt / 0.12f);
                if (s.hintK > 0)
                {
                    s.wob += dt;
                    var ax = s.blade ? Vector3.up : Vector3.Cross(Vector3.up, s.o);
                    float ang = s.hintK * (Mathf.Sin(s.wob * 17f) * 5f + Mathf.Sin(s.wob * 29f) * 2f);
                    s.t.SetPositionAndRotation(s.mount + Quaternion.AngleAxis(ang, ax) * (s.c0 - s.mount), Quaternion.AngleAxis(ang, ax) * s.r0);
                    activeHint = s;
                    if (s.power > 0.5f) SetPower(s, Random.value < 0.12f ? 0.45f : 1f);
                    s.sparkCd -= dt; if (s.sparkCd <= 0 && view) { s.sparkCd = Random.Range(0.25f, 0.5f); view.Sparks(s.mount, 2, new Color(1f, 0.8f, 0.35f), 0.15f); }
                }
                else if (s.wob > 0)
                {
                    s.wob = 0; s.t.SetPositionAndRotation(s.c0, s.r0);
                    if (s.power > 0.5f) SetPower(s, 1f);
                }
            }
            if (activeHint != null) PositionHint(activeHint, activeHint.hintK * (0.75f + 0.25f * Mathf.Sin(now * 18f)));
            else if (sharedHint && sharedHint.gameObject.activeSelf) sharedHint.gameObject.SetActive(false);

            for (int i = strs.Count - 1; i >= 0; i--)
            {
                var st = strs[i]; if (!st.t) { strs.RemoveAt(i); continue; }
                if (st.fallT < 0 && ((st.a != null && st.a.h < st.a.maxH) || (st.b != null && st.b.h < st.b.maxH)))
                { st.fallT = 0; if (view) view.Sparks(st.mid, 6, Bulb, 0.2f); }
                if (st.fallT >= 0)
                {
                    st.fallT += dt; st.t.position += Vector3.down * (st.fallT * 1.4f * dt);
                    SetBulbColor(st, BulbOff); st.t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Mathf.Max(0, st.fallT - 0.4f) / 0.4f);
                    if (st.fallT > 0.8f) { Destroy(st.t.gameObject); strs.RemoveAt(i); }
                    continue;
                }
                if (st.litAt >= 0)
                {
                    float x = now - st.litAt;
                    if (x < 0.32f) SetBulbColor(st, (x < 0.06f || x > 0.18f) ? Bulb * 1.3f : BulbOff);
                    else if (x < 0.45f) SetBulbColor(st, Bulb * 1.25f, true);
                }
                else if (st.litAt == -1) { st.litAt = -2; SetBulbColor(st, BulbOff); }
            }
            for (int i = stubs.Count - 1; i >= 0; i--)
            {
                var st = stubs[i]; float x = now - st.t0;
                if (x > 1.6f) { stubs.RemoveAt(i); continue; }
                st.cd -= dt;
                if (st.cd <= 0 && view) { st.cd = Mathf.Lerp(0.06f, 0.35f, x / 1.6f); view.Sparks(st.tip, x < 0.5f ? 3 : 1, new Color(1f, 0.82f, 0.4f), 0.18f); }
            }
            // 夜市烤串摊轮流升起淡白热气蒸汽（走共享粒子批次，0 新增 DrawCall）
            if (steamPts.Count > 0 && view && !view.paused)
            {
                steamCd -= dt;
                if (steamCd <= 0)
                {
                    steamCd = 0.36f;
                    var sp = steamPts[steamCursor++ % steamPts.Count];
                    view.AddDust(sp + new Vector3(Random.Range(-0.008f, 0.008f), 0.006f, Random.Range(-0.008f, 0.008f)), 0.015f);
                }
            }
        }

        void OnDestroy()
        {
            if (view) view.propSources.Remove(this);
            if (matBox) Destroy(matBox);
            if (matBlade) Destroy(matBlade);
            if (matFrame) Destroy(matFrame);
            if (matWire) Destroy(matWire);
            if (matBulb) Destroy(matBulb);
            if (matHint) Destroy(matHint);
            if (matStallTarp) Destroy(matStallTarp);
        }
    }
}
