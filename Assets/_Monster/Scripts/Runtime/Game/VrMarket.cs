// 12-11 VR 1-3 霓虹夜市：近三圈的楼临街那面挂满招牌（竖招牌伸出墙外 / 横灯箱贴墙），伸手能拔下来当弹药扔。
//   · 拔的过程（凡事要有过程）：手伸近、快合上（MonsterGame.grabHint 预选了它）→ 招牌晃、灯管跳闪、套一圈青白描边、支架处冒一两点火星；
//     手一合 → “啪”地扯断，支架处迸一把火星，墙上留一截断线头继续冒火星、一秒半后熄掉；招牌断了电，闪两下暗下去（拿在手里还认得出是块招牌）
//   · 之后跟手 / 飞出去 / 落地变残骸都走路上民用车那一套（GameView.propSources）：扔中电站扣 2 格护甲（MonsterGame.ToppleAt 的 "thrown"）
//   · 楼被拆矮了，挂在被拆掉那几层上的招牌跟着掉下去
//   · 开场（VrOpenings "market"）：招牌全灭 → 从玩家脚边往外一条街一条街通电，每块先跳闪两下再亮稳
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Monster.Game
{
    public class VrMarket : MonoBehaviour, GameView.IPropSource
    {
        class Sign
        {
            public Transform t, hint; public Building b; public Vector3 mount, o, c0; public Quaternion r0; public float w, h, d, dist, y, gy, gt;
            public Material face, tube; public TextMeshPro[] txt; public Color col, txtOn; public bool box, blade, gone;
            public float litAt = -1, power, hintK, wob, sparkCd, dieAt = -1;
        }
        class Stub { public Transform t; public Vector3 tip; public float t0, cd; }
        class Str { public Transform t; public Material bulb; public Building a, b; public Vector3 mid; public float dist, litAt = -1, fallT = -1; }
        readonly List<Sign> signs = new(); readonly List<Stub> stubs = new(); readonly List<Str> strs = new();
        static readonly Color Bulb = new(1f, 0.6f, 0.24f), BulbOff = new(0.2f, 0.15f, 0.1f);
        GameView view; MonsterGame game; Vector3 C;
        static readonly Color Dark = new(0.07f, 0.05f, 0.08f), Bracket = new(0.16f, 0.14f, 0.17f), HintC = new(0.55f, 1f, 0.95f);
        static readonly Color[] Cols = { new(1f, 0.72f, 0.32f), new(0.42f, 0.95f, 1f), new(1f, 0.38f, 0.66f), new(0.62f, 1f, 0.5f), new(1f, 0.9f, 0.55f) };
        static readonly string[] BladeZH = { "面馆", "酒家", "茶楼", "烧腊", "粥铺", "药房", "当铺", "冰室", "糖水", "鱼丸", "烤串", "火锅", "米线", "饺子", "牛杂", "卤味", "旅社", "理发" };
        static readonly string[] BoxZH = { "夜市", "大排档", "老字号", "烧烤", "甜品", "奶茶", "海鲜", "肠粉", "云吞面", "五金", "电器行", "照相" };
        static readonly string[] BladeEN = { "BAR", "TEA", "BBQ", "PHO", "INN", "HOT", "OPEN", "BAO" };
        static readonly string[] BoxEN = { "NOODLES", "24H", "KARAOKE", "SEAFOOD", "DUMPLING", "HOTPOT", "NIGHT", "CAFE" };

        public int Count => signs.Count;

        /// <summary>在近三圈的楼上挂招牌（闭眼期间调用）；lit = false 时全灭，等 PowerWave 一圈圈点亮</summary>
        public static VrMarket Build(CityLayout city, CityBuilder builder, GameView view, Vector3 c, bool lit)
        {
            var go = new GameObject("VrMarket"); go.transform.SetParent(builder.root, true);
            var m = go.AddComponent<VrMarket>(); m.view = view; m.game = view ? view.game : null; m.C = c;
            var z = city.zones[0]; var u = z.u; var v = z.v; float step = z.cell * 3;
            // 所有楼在城区坐标（u, 上, v）里的盒子：判断哪面临街（外面 3.5cm 没有别的楼）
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
                // 四个面：朝玩家的优先（背对玩家的面看不见）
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
                    // 同一面挂了几块：按这面上的序号左右排开（slot / slots）；竖招牌 / 横灯箱交替
                    int fi = k % faces.Count, slot = k / faces.Count, slots = (want - fi + faces.Count - 1) / faces.Count;
                    bool blade = hgt > 0.13f && (k + b.id) % 2 == 0;
                    float sw = blade ? R(0.038f, 0.046f) : Mathf.Min(faceW * (slots > 1 ? 0.42f : 0.78f), R(0.07f, 0.1f)), sh = blade ? R(0.085f, 0.12f) : R(0.03f, 0.04f);
                    if (!blade && sw < 0.045f) continue;
                    float side = slots <= 1 ? R(-0.2f, 0.2f) : Mathf.Lerp(-0.3f, 0.3f, slot / (float)(slots - 1)) + R(-0.03f, 0.03f);
                    float along = blade ? Mathf.Clamp(side + (side < 0 ? -0.15f : 0.15f), -0.4f, 0.4f) * faceW : side * Mathf.Max(0, faceW - sw);
                    float lo = ground + 0.05f + sh * 0.5f, hi = top - 0.025f - sh * 0.5f; if (hi < lo) continue;
                    float y = blade ? R(lo, hi) : R(lo, Mathf.Lerp(lo, hi, 0.6f));
                    var wallQ = new Vector3(cen.x, y, cen.z) + o * e + tan * along;
                    var wall = c + u * wallQ.x + v * wallQ.z; wall.y = y;
                    var ow = (u * o.x + v * o.z).normalized;
                    var s = m.Make(wall, ow, blade, sw, sh, rng, b);
                    s.dist = Vector3.Distance(new Vector3(wall.x, 0, wall.z), new Vector3(c.x, 0, c.z));
                    s.y = y; s.gy = ground; s.gt = top;
                    m.signs.Add(s); n++;
                }
            }
            // 跨街灯泡串：近两圈相对的两栋楼之间（隔一条街），从一栋楼顶下沿拉一根垂下来的电线到对面，挂一串暖色小灯泡
            int ns = 0;
            foreach (var b in city.buildings)
            {
                if (ns >= 60 || b.kind != BuildingKind.House || b.h <= 0 || !boxes.TryGetValue(b.id, out var ba)) continue;
                var cen = (ba.mn + ba.mx) * 0.5f;
                int ring = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(cen.x), Mathf.Abs(cen.z)) / step); if (ring < 1 || ring > 2) continue;
                foreach (var o in new[] { Vector3.right, Vector3.forward })
                {
                    if (rng.NextDouble() > 0.7) continue;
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
                    m.strs.Add(m.MakeString(W(fA, tt), W(fB, tt), b, other, R(0.018f, 0.032f)));
                    ns++;
                }
            }
            foreach (var st in m.strs) { st.dist = Vector3.Distance(new Vector3(st.mid.x, 0, st.mid.z), new Vector3(c.x, 0, c.z)); st.bulb.SetColor("_Color", lit ? Bulb * 1.3f : BulbOff); if (lit) st.litAt = -99; }
            foreach (var s in m.signs) m.SetPower(s, lit ? 1 : 0);
            if (lit) foreach (var s in m.signs) s.litAt = -99;
            if (view) view.propSources.Add(m);
            Debug.Log($"[怪兽][VR] 夜市招牌：{n} 块");
            return m;
        }

        Sign Make(Vector3 wall, Vector3 o, bool blade, float w, float h, System.Random rng, Building b)
        {
            var s = new Sign { b = b, blade = blade, w = w, h = h, d = blade ? 0.007f : 0.009f, o = o, mount = wall };
            s.box = blade ? rng.NextDouble() < 0.4 : rng.NextDouble() < 0.65;   // 灯箱（亮底深字）/ 霓虹（深底亮字）
            s.col = Cols[rng.Next(Cols.Length)];
            var root = new GameObject(blade ? "MarketBlade" : "MarketBox").transform; root.SetParent(transform, true);
            float gap = blade ? 0.008f : 0.005f;
            // 竖招牌：板面和墙垂直、伸出墙外；横灯箱：板面贴墙、正面朝外
            if (blade) { root.position = wall + o * (gap + w * 0.5f); root.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, o), Vector3.up); }
            else { root.position = wall + o * (gap + s.d * 0.5f); root.rotation = Quaternion.LookRotation(-o, Vector3.up); }
            s.t = root; s.c0 = root.position; s.r0 = root.rotation;
            var frameM = Mat(Dark);
            Cube(root, "Frame", Vector3.zero, new Vector3(w, h, s.d), frameM);
            s.face = Mat(s.col);
            Quad(root, "Face", new Vector3(0, 0, -(s.d * 0.5f + 0.0004f)), new Vector2(w * 0.86f, h * 0.84f), Quaternion.identity, s.face);
            if (blade) Quad(root, "Face2", new Vector3(0, 0, s.d * 0.5f + 0.0004f), new Vector2(w * 0.86f, h * 0.84f), Quaternion.Euler(0, 180, 0), s.face);
            // 霓虹款：板面外圈一道灯管（和字同色，竖招牌两面都有）
            if (!s.box)
            {
                s.tube = Mat(s.col);
                float tw = w * 0.92f, th = h * 0.9f, tb = 0.0017f;
                foreach (float zs in blade ? new[] { -1f, 1f } : new[] { -1f })
                {
                    float tz = zs * (s.d * 0.5f + 0.0012f);
                    Cube(root, "Tube", new Vector3(0, th * 0.5f, tz), new Vector3(tw, tb, tb), s.tube); Cube(root, "Tube", new Vector3(0, -th * 0.5f, tz), new Vector3(tw, tb, tb), s.tube);
                    Cube(root, "Tube", new Vector3(-tw * 0.5f, 0, tz), new Vector3(tb, th, tb), s.tube); Cube(root, "Tube", new Vector3(tw * 0.5f, 0, tz), new Vector3(tb, th, tb), s.tube);
                }
            }
            // 支架：两根细杆从墙伸到招牌（灯箱是上下两根短的）
            var bm = Mat(Bracket);
            var inv = Quaternion.Inverse(root.rotation);
            var wallL = inv * (wall - root.position);   // 墙上那一点（招牌本地坐标）
            foreach (float dy in new[] { -h * 0.36f, h * 0.36f })
            {
                var a = new Vector3(blade ? wallL.x : 0, dy, blade ? 0 : wallL.z);
                var e = blade ? new Vector3(-w * 0.5f * Mathf.Sign(wallL.x) * -1, dy, 0) : new Vector3(0, dy, s.d * 0.5f);
                var mid = (a + e) * 0.5f; var len = (e - a).magnitude;
                if (len < 1e-4f) continue;
                Cube(root, "Bracket", mid, blade ? new Vector3(len, 0.0024f, 0.0024f) : new Vector3(0.0024f, 0.0024f, len), bm);
            }
            // 字
            bool en = Loc.En;
            string word = blade ? (en ? BladeEN : BladeZH)[rng.Next((en ? BladeEN : BladeZH).Length)] : (en ? BoxEN : BoxZH)[rng.Next((en ? BoxEN : BoxZH).Length)];
            if (blade) word = string.Join("\n", word.ToCharArray());
            int lines = blade ? word.Split('\n').Length : 1;
            float ch = blade ? Mathf.Min(w * 0.62f, h * 0.8f / lines) : Mathf.Min(h * 0.6f, w * 0.85f / Mathf.Max(1, word.Length) * (en ? 1.5f : 1f));
            s.txtOn = s.box ? new Color(0.13f, 0.06f, 0.09f) : s.col;
            var ts = new List<TextMeshPro>();
            for (int k = 0; k < (blade ? 2 : 1); k++)
            {
                var tx = NeonKit.Text(root, new Vector3(0, 0, (k == 0 ? -1 : 1) * (s.d * 0.5f + 0.0009f)), ch * 1250, s.txtOn, 3006);
                if (k == 1) tx.transform.localRotation = Quaternion.Euler(0, 180, 0);
                tx.text = word; tx.lineSpacing = -18; tx.fontStyle = FontStyles.Bold;
                NeonKit.Fit(tx, w * 0.86f - 0.006f, h * 0.84f - 0.005f);   // 12-13：字收在板面以内（四周留边，霓虹款还要躲开灯管）
                ts.Add(tx);
            }
            s.txt = ts.ToArray();
            // 描边（预选时出现）：四根细亮条框住板面
            var hint = new GameObject("Hint").transform; hint.SetParent(root, false); s.hint = hint;
            var hm = Mat(HintC);
            float hw = w + 0.006f, hh = h + 0.006f, tk = 0.0018f, hz = blade ? 0 : -(s.d * 0.5f + 0.001f), hd = blade ? s.d + 0.003f : 0.001f;
            Cube(hint, "T", new Vector3(0, hh * 0.5f, hz), new Vector3(hw, tk, hd), hm); Cube(hint, "B", new Vector3(0, -hh * 0.5f, hz), new Vector3(hw, tk, hd), hm);
            Cube(hint, "L", new Vector3(-hw * 0.5f, 0, hz), new Vector3(tk, hh, hd), hm); Cube(hint, "R", new Vector3(hw * 0.5f, 0, hz), new Vector3(tk, hh, hd), hm);
            hint.gameObject.SetActive(false);
            return s;
        }

        /// <summary>一根两头挂在墙上、中间往下垂 sag 的电线（10 段）+ 每隔约 2.6cm 一颗小灯泡</summary>
        Str MakeString(Vector3 a, Vector3 b, Building ba, Building bb, float sag)
        {
            var root = new GameObject("MarketString").transform; root.SetParent(transform, true); root.position = (a + b) * 0.5f;
            var wire = Mat(new Color(0.05f, 0.045f, 0.06f)); var bulb = Mat(BulbOff);
            Vector3 P(float x) => Vector3.Lerp(a, b, x) + Vector3.down * (sag * 4 * x * (1 - x));
            const int N = 10;
            for (int i = 0; i < N; i++)
            {
                Vector3 p0 = P(i / (float)N), p1 = P((i + 1) / (float)N);
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = "Wire";
                g.transform.SetParent(root, false); g.transform.position = (p0 + p1) * 0.5f; g.transform.rotation = Quaternion.LookRotation(p1 - p0); g.transform.localScale = new Vector3(0.0022f, 0.0022f, (p1 - p0).magnitude);
                var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = wire; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            int nb = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.03f));
            for (int i = 1; i < nb; i++)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(g.GetComponent<Collider>()); g.name = "Bulb";
                g.transform.SetParent(root, false); g.transform.position = P(i / (float)nb) + Vector3.down * 0.005f; g.transform.localScale = Vector3.one * 0.0085f;
                var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = bulb; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return new Str { t = root, bulb = bulb, a = ba, b = bb, mid = P(0.5f) };
        }

        static Material Mat(Color c) { var m = new Material(CityMaterials.GlowShader) { name = "market" }; m.SetColor("_Color", c); return m; }
        static void Cube(Transform p, string n, Vector3 pos, Vector3 sc, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = n;
            g.transform.SetParent(p, false); g.transform.localPosition = pos; g.transform.localScale = sc;
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }
        static void Quad(Transform p, string n, Vector3 pos, Vector2 sc, Quaternion q, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(g.GetComponent<Collider>()); g.name = n;
            g.transform.SetParent(p, false); g.transform.localPosition = pos; g.transform.localRotation = q; g.transform.localScale = new Vector3(sc.x, sc.y, 1);
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }

        void SetPower(Sign s, float k)
        {
            s.power = k;
            // 灯箱：底板亮、字深；霓虹：底板深、字亮。没电时都只剩一点点颜色（看得出是招牌）
            var faceOn = s.box ? s.col * 1.2f : Color.Lerp(Dark, s.col, 0.18f);
            var faceOff = s.box ? Color.Lerp(Dark, s.col, 0.16f) : Dark;
            s.face.SetColor("_Color", Color.Lerp(faceOff, faceOn, k));
            var tOff = s.box ? new Color(0.1f, 0.06f, 0.08f) : Color.Lerp(Dark, s.col, 0.22f);
            foreach (var tx in s.txt) if (tx) tx.color = Color.Lerp(tOff, s.txtOn, k);   // TMP 顶点色超过 1 会被截成白，霓虹字直接用原色
            if (s.tube) s.tube.SetColor("_Color", Color.Lerp(Color.Lerp(Dark, s.col, 0.2f), s.col * 2.2f, k));
        }

        /// <summary>开场：半径 r（离玩家水平距离，米）以内还没亮的招牌开始通电</summary>
        public void PowerWave(float r)
        {
            foreach (var s in signs) if (!s.gone && s.litAt < 0 && s.dist <= r) s.litAt = Time.time;
            foreach (var st in strs) if (st.litAt < 0 && st.dist <= r) st.litAt = Time.time;
        }
        public void PowerAll() => PowerWave(1e9f);

        // ───────── 能拔：给 GameView 的道具来源 ─────────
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
        // 返回挂着时的静止位置（预选时招牌在晃，不能拿晃动中的位置去对）
        public bool Peek(Vector3 p, float r, out Vector3 at) { var s = Nearest(p, r); at = s != null ? s.c0 : default; return s != null; }
        public Transform Take(Vector3 p, float r)
        {
            var s = Nearest(p, r); if (s == null) return null;
            s.gone = true; s.hint.gameObject.SetActive(false); s.dieAt = Time.time;
            // 扯断：支架处一把火星 + 一声电火花，墙上留一截断线头
            if (view) view.Sparks(s.mount + s.o * 0.004f, 16, new Color(1f, 0.8f, 0.35f), 0.35f);
            MonsterAudio.Play("sfx_neon", s.mount, 0.55f, 1.5f);
            MonsterAudio.Play("sfx_clang", s.mount, 0.3f, 1.9f);
            var stub = new GameObject("WireStub").transform; stub.SetParent(transform, true);
            var tip = s.mount + s.o * 0.012f + Vector3.down * 0.014f;
            var mid = (s.mount + tip) * 0.5f; stub.position = mid; stub.rotation = Quaternion.LookRotation(tip - s.mount);
            Cube(stub, "Wire", Vector3.zero, new Vector3(0.0016f, 0.0016f, (tip - s.mount).magnitude), Mat(new Color(0.05f, 0.05f, 0.06f)));
            stubs.Add(new Stub { t = stub, tip = tip, t0 = Time.time });
            s.t.rotation = s.r0;   // 摘下来那一刻摆正（晃动是挂在墙上时的）
            return s.t;
        }

        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            for (int i = 0; i < signs.Count; i++)
            {
                var s = signs[i]; if (!s.t) continue;
                // 通电：先跳闪两下（0.35 秒）再亮稳；第一下带一声嗡
                if (!s.gone && s.litAt > -50 && s.litAt >= 0)
                {
                    float x = now - s.litAt;
                    if (x < 0.35f) { bool on = x < 0.05f || (x > 0.12f && x < 0.17f) || x > 0.27f; SetPower(s, on ? (x > 0.27f ? 1 : 0.7f) : 0.08f); if (x < dt * 1.5f && (i % 5 == 0)) MonsterAudio.Play("sfx_neon", s.t.position, 0.12f, 0.9f + (i % 7) * 0.05f); }
                    else if (s.power < 1) SetPower(s, 1);
                }
                // 断电：摘下来以后闪两下暗下去
                if (s.gone && s.dieAt >= 0)
                {
                    float x = now - s.dieAt;
                    if (x < 0.6f) SetPower(s, (x < 0.1f || (x > 0.22f && x < 0.3f)) ? 0.8f : Mathf.Lerp(0.5f, 0.05f, x / 0.6f));
                    else { SetPower(s, 0.05f); s.dieAt = -1; }
                    continue;
                }
                if (s.gone) continue;
                // 楼被拆矮了：挂在没了的那几层上的招牌掉下去
                if (s.b != null && s.b.h < s.b.maxH && s.gy + (s.gt - s.gy) * s.b.h / Mathf.Max(1, s.b.maxH) < s.y + s.h * 0.2f)   // 真实楼高按剩下的层数比例算
                {
                    s.gone = true; s.hint.gameObject.SetActive(false);
                    if (view) { view.Sparks(s.mount, 8, new Color(1f, 0.8f, 0.35f), 0.25f); s.t.SetParent(null, true); view.AddWreck(s.t, s.o * 0.12f + Vector3.up * 0.05f); }
                    continue;
                }
                // 预选（手伸过来、快合上）：晃、灯跳、描边、支架冒火星
                bool hinted = false;
                if (game != null) foreach (var gh in game.grabHint.Values) if (gh.hasProp && (gh.prop - s.c0).sqrMagnitude < 1e-6f) { hinted = true; break; }
                s.hintK = Mathf.MoveTowards(s.hintK, hinted ? 1 : 0, dt / 0.12f);
                if (s.hintK > 0)
                {
                    s.wob += dt;
                    var ax = s.blade ? Vector3.up : Vector3.Cross(Vector3.up, s.o);
                    float ang = s.hintK * (Mathf.Sin(s.wob * 17) * 5 + Mathf.Sin(s.wob * 29) * 2);
                    s.t.SetPositionAndRotation(s.mount + Quaternion.AngleAxis(ang, ax) * (s.c0 - s.mount), Quaternion.AngleAxis(ang, ax) * s.r0);
                    if (!s.hint.gameObject.activeSelf) s.hint.gameObject.SetActive(true);
                    float pk = s.hintK * (0.75f + 0.25f * Mathf.Sin(now * 18));
                    s.hint.localScale = Vector3.one * (1 + 0.04f * Mathf.Sin(now * 9));
                    foreach (var r in s.hint.GetComponentsInChildren<MeshRenderer>()) { r.sharedMaterial.SetColor("_Color", HintC * pk); break; }
                    if (s.power > 0.5f) SetPower(s, Random.value < 0.12f ? 0.45f : 1);
                    s.sparkCd -= dt; if (s.sparkCd <= 0 && view) { s.sparkCd = Random.Range(0.25f, 0.5f); view.Sparks(s.mount, 2, new Color(1f, 0.8f, 0.35f), 0.15f); }
                }
                else if (s.hint.gameObject.activeSelf) { s.hint.gameObject.SetActive(false); s.t.SetPositionAndRotation(s.c0, s.r0); if (s.power > 0.5f) SetPower(s, 1); }
            }
            // 灯泡串：通电时整串跳一下再亮稳（一颗颗依次亮太碎，整串一起）；任一头的楼被拆，电线断开、整串往下掉着缩没
            for (int i = strs.Count - 1; i >= 0; i--)
            {
                var st = strs[i]; if (!st.t) { strs.RemoveAt(i); continue; }
                if (st.fallT < 0 && ((st.a != null && st.a.h < st.a.maxH) || (st.b != null && st.b.h < st.b.maxH)))
                { st.fallT = 0; if (view) view.Sparks(st.mid, 6, Bulb, 0.2f); }
                if (st.fallT >= 0)
                {
                    st.fallT += dt; st.t.position += Vector3.down * (st.fallT * 1.4f * dt);
                    st.bulb.SetColor("_Color", BulbOff); st.t.localScale = Vector3.one * Mathf.Max(0.001f, 1 - Mathf.Max(0, st.fallT - 0.4f) / 0.4f);
                    if (st.fallT > 0.8f) { Destroy(st.t.gameObject); strs.RemoveAt(i); }
                    continue;
                }
                if (st.litAt >= 0)
                {
                    float x = now - st.litAt;
                    st.bulb.SetColor("_Color", x < 0.3f ? ((x < 0.06f || x > 0.18f) ? Bulb * 1.3f : BulbOff) : Bulb * (1.25f + 0.1f * Mathf.Sin(now * 3 + i)));
                }
            }
            // 断线头：一秒半里断续冒火星，越来越少
            for (int i = stubs.Count - 1; i >= 0; i--)
            {
                var st = stubs[i]; float x = now - st.t0;
                if (x > 1.6f) { stubs.RemoveAt(i); continue; }
                st.cd -= dt;
                if (st.cd <= 0 && view) { st.cd = Mathf.Lerp(0.06f, 0.35f, x / 1.6f); view.Sparks(st.tip, x < 0.5f ? 3 : 1, new Color(1f, 0.82f, 0.4f), 0.18f); }
            }
        }
        void OnDestroy() { if (view) view.propSources.Remove(this); }
    }
}
