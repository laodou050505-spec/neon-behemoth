// 12-15 VR 场景三「霓虹枢纽」（多层城市）：高架快速路 / 轻轨高架。
//   · 一条高架 = 一条中心线（控制点按玩家视角：x 往右、y 往前、h 离城区地面，米），拐角自动倒圆角；两头可以顺着方向一直伸进地平线的雾里（far 米）
//   · 桥身：沿中心线扫掠箱梁截面（护栏 / 翼缘 / 斜腹板 / 底板 + 路面 + 车道线 + 护栏外侧霓虹灯带），城外每 6 米合成一块；
//     城里按桥墩切成一跨一跨（每跨一个网格，能单独塌）。全部用一张 16 格色板贴图 + 一份材质（亮 / 暗两份），一块只要一次绘制
//   · 桥墩：单柱 + 盖梁，只立在马路中央分隔带上（离路口 ≥ 0.17m，地面车道在路中线两边 0.05m，柱子半宽 0.015 碰不到车）或空出来的街区里
//   · 桥上的车：每个方向两条车道，跟车行驶（前车 / 断口前停），开到雾里从另一头接回来；用实例化绘制（城里卡通描边材质、城外带雾的远景车材质）
// 玩法：城里的每一跨都能打（手快速拍到 1 格、扔东西砸到 2 格，3 格塌）——
//   凡事有过程：预警（裂缝火花、吱呀、桥面抖、桥上的车急刹）→ 被打那头先断、往下栽 → 另一头也断、整跨掉到下面的马路上
//   → 落地扬尘、震屏、压扁底下的车，残骸横在路上当路障（地面车和敌车都过不去）；两头的车停在断口前排队
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrElevated : MonoBehaviour, GameView.IHittable, GameView.IPropSource, GameView.IBreakable
    {
        public class Spec
        {
            public string name = "Viaduct", kind = "road";   // road = 快速路（双向四车道）/ rail = 轻轨（双线）
            public Vector3[] ctl;                            // (x 右, y 前, h 离地)
            public float fillet = 0.3f;
            public bool extendStart = true, extendEnd = true; public float far = 40;
            public bool loop;                                // 闭合环线（轻轨环线）
            public bool cars = true;
            public int hp = 3;
            // 12-17 用户（图 1）：立交匝道接错 —— 匝道两头只是贴着主线停住，主线护栏一整条不断，看着是断头路。
            //   真实的立交：匝道先和主线并排等高跑一段，两边护栏在这段断开、桥面连成一片，匝道再收成楔形汇进主线（外侧护栏斜着并到主线护栏上）。
            //   open：这一段（玩家视角线段 a→b 附近）朝 toward 那一侧的护栏去掉、桥面铺到边；taper0 / taper1：起点 / 终点这么长的一段收成楔形（朝去掉护栏的那一侧收）
            public Open[] open; public float taper0, taper1;
            public float filletMax = 0.48f;                 // 圆角切线长最多占相邻边的比例（相邻点不是拐角时可以放到 1）
        }
        public class Open { public Vector2 a, b, toward; }
        // ───── 色板（16 格）─────
        public const int CAsphalt = 0, CConc = 1, CConcD = 2, CBarrier = 3, CYellow = 4, CWhite = 5, CLedPink = 6, CLamp = 7,
            CSteel = 8, CSleeper = 9, CDark = 10, CRed = 11, CLedCyan = 12, CTile = 13, CGlass = 14, CPaint = 15;
        static readonly (string hex, float emi)[] Pal =
        {
            ("#2c2b33", 0), ("#8f97a3", 0), ("#5d6470", 0), ("#b5bcc6", 0), ("#ffcf4a", 0.9f), ("#e9edf2", 0.7f), ("#ff4fd8", 2.2f), ("#fff1c8", 2.0f),
            ("#9aa3ad", 0), ("#3a3a40", 0), ("#1d1e24", 0), ("#ff3040", 2.0f), ("#3ef0ff", 2.2f), ("#c9c2b5", 0), ("#7fd8ff", 1.1f), ("#eef0f2", 0),
        };
        static Texture2D palTex, emiTex;
        public static Material LitMat, DarkMat;   // 共享：轻轨 / 总站也用
        public static Vector2 UV(int cell) => new((cell + 0.5f) / 16f, 0.5f);
        public static void EnsureMats()
        {
            if (LitMat) return;
            palTex = new Texture2D(16, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "elev_pal" };
            emiTex = new Texture2D(16, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "elev_emi" };
            for (int i = 0; i < 16; i++)
            {
                var c = CityMaterials.Hex(Pal[i].hex); palTex.SetPixel(i, 0, c);
                emiTex.SetPixel(i, 0, Pal[i].emi > 0 ? c * Mathf.Min(1, Pal[i].emi / 2.4f) : Color.black);
            }
            palTex.Apply(); emiTex.Apply();
            Material Make(string n, float e)
            {
                var m = new Material(CityMaterials.Toon) { name = n, enableInstancing = true };
                m.SetTexture("_BaseMap", palTex); m.SetTexture("_EmissionMap", emiTex);
                m.SetColor("_EmissionColor", new Color(e, e, e)); m.SetFloat("_NightGlow", 1); m.SetFloat("_OutlineWidth", 0.0014f);
                return m;
            }
            LitMat = Make("elev_lit", 2.4f); DarkMat = Make("elev_dark", 0.15f);
        }

        // ───── 网格拼装（色板 UV，硬边法线，按给定法线自动定绕序）─────
        public class MB
        {
            public readonly List<Vector3> v = new(), n = new(); public readonly List<Vector2> uv = new(); public readonly List<int> t = new();
            public void Tri(int a, int b, int c, Vector3 want)
            {
                var f = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                if (Vector3.Dot(f, want) < 0) t.AddRange(new[] { a, c, b }); else t.AddRange(new[] { a, b, c });
            }
            // 12-15 图集模式（用户：所有楼都要和城里的楼同一种风格 → 总站这类场景件借城里模块楼的贴图图集和材质）：
            //   atlas 给每个色板格对应的图集区域；一块四边形按真实尺寸（Tpm = 每米多少图集单位）在区域里取一小块，不拉伸；
            //   玻璃格横向铺满一排窗、竖向一扇，uv2.x = 这块玻璃的随机号（着色器按它决定夜里亮不亮），其余 uv2.x = 2（不亮）
            public System.Func<int, Rect> atlas; public System.Func<int, bool> glass; public float Tpm = 5f;
            public readonly List<Vector2> uv2 = new(); int qn;
            static float Hash(int i) { uint h = (uint)i * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xffffff) / 16777216f; }
            public int Vert(Vector3 p, Vector3 nn, int cell)
            {
                v.Add(p); n.Add(nn);
                if (atlas == null) { uv.Add(UV(cell)); uv2.Add(new Vector2(2, 0)); return v.Count - 1; }
                var r = atlas(cell); bool gl = glass != null && glass(cell);
                uv.Add(gl ? new Vector2(r.x + r.width * 0.2f, r.y + r.height * 0.2f) : r.center); uv2.Add(new Vector2(2, 0));   // 单个顶点拼的面（扇形窗）：同一点取色、整块常亮，不逐顶点随机（会插值成雪花）
                return v.Count - 1;
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nn, int cell)   // a b c d 绕一圈
            {
                if (atlas != null)
                {
                    var r = atlas(cell); bool gl = glass != null && glass(cell); qn++;
                    Vector2 u0, u1;
                    if (gl) { int row = qn % 2; u0 = new Vector2(r.x, r.y + row * r.height * 0.5f); u1 = new Vector2(r.xMax, u0.y + r.height * 0.5f); }
                    else
                    {
                        float w = Mathf.Min(r.width, (b - a).magnitude * Tpm), h = Mathf.Min(r.height, (d - a).magnitude * Tpm);
                        u0 = new Vector2(r.x + Hash(qn) * (r.width - w), r.y + Hash(qn * 7 + 3) * (r.height - h)); u1 = u0 + new Vector2(w, h);
                    }
                    float id = gl ? Hash(qn * 13 + 5) : 2;
                    int k0 = v.Count;
                    v.Add(a); v.Add(b); v.Add(c); v.Add(d); for (int i = 0; i < 4; i++) { n.Add(nn); uv2.Add(new Vector2(id, 0)); }
                    uv.Add(u0); uv.Add(new Vector2(u1.x, u0.y)); uv.Add(u1); uv.Add(new Vector2(u0.x, u1.y));
                    Tri(k0, k0 + 1, k0 + 2, nn); Tri(k0, k0 + 2, k0 + 3, nn);
                    return;
                }
                int i0 = Vert(a, nn, cell), i1 = Vert(b, nn, cell), i2 = Vert(c, nn, cell), i3 = Vert(d, nn, cell);
                Tri(i0, i1, i2, nn); Tri(i0, i2, i3, nn);
            }
            /// <summary>方块：底面中心 p，本地轴 (x 右, y 上, z 前) 由 q 给，size 全尺寸</summary>
            public void Box(Vector3 p, Quaternion q, Vector3 size, int cell)
            {
                Vector3 X = q * Vector3.right * (size.x * 0.5f), Y = q * Vector3.up * size.y, Z = q * Vector3.forward * (size.z * 0.5f);
                Vector3 c0 = p - X - Z, c1 = p + X - Z, c2 = p + X + Z, c3 = p - X + Z;
                Quad(c0, c1, c2, c3, -Y.normalized, cell); Quad(c0 + Y, c1 + Y, c2 + Y, c3 + Y, Y.normalized, cell);
                Quad(c0, c1, c1 + Y, c0 + Y, -Z.normalized, cell); Quad(c3, c2, c2 + Y, c3 + Y, Z.normalized, cell);
                Quad(c0, c3, c3 + Y, c0 + Y, -X.normalized, cell); Quad(c1, c2, c2 + Y, c1 + Y, X.normalized, cell);
            }
            /// <summary>两点之间一根方梁（截面 w × h）</summary>
            public void Beam(Vector3 a, Vector3 b, float w, float h, int cell)
            {
                var d = b - a; if (d.sqrMagnitude < 1e-10f) return;
                var f = d.normalized; var up = Mathf.Abs(f.y) > 0.95f ? Vector3.forward : Vector3.up;
                var sx = Vector3.Cross(up, f).normalized * (w * 0.5f); var u = Vector3.Cross(f, sx).normalized * (h * 0.5f);
                Vector3 A0 = a - sx - u, A1 = a + sx - u, A2 = a + sx + u, A3 = a - sx + u, B0 = b - sx - u, B1 = b + sx - u, B2 = b + sx + u, B3 = b - sx + u;
                Quad(A0, A1, A2, A3, -f, cell); Quad(B0, B1, B2, B3, f, cell);
                Quad(A0, A1, B1, B0, -u.normalized, cell); Quad(A3, A2, B2, B3, u.normalized, cell);
                Quad(A0, A3, B3, B0, -sx.normalized, cell); Quad(A1, A2, B2, B1, sx.normalized, cell);
            }
            public Mesh Make(string name)
            {
                var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); if (atlas != null) m.SetUVs(1, uv2); m.SetTriangles(t, 0); m.RecalculateBounds();
                return m;
            }
            public bool Empty => t.Count == 0;
        }

        // ───── 中心线 ─────
        public readonly List<Vector3> pts = new();   // 世界坐标（桥面顶中线）
        public readonly List<float> ss = new();       // 累计弧长
        readonly List<Vector2> flat = new();          // 玩家视角平面坐标（x 右, y 前）
        Vector3 C, R, F; float groundY;
        public Spec spec;
        public float Length => ss.Count > 0 ? ss[^1] : 0;
        bool Loop => spec.loop;

        public Vector3 W(float x, float y, float h) => C + R * x + F * y + Vector3.up * h;
        int Idx(float s)
        {
            if (Loop) s = Mathf.Repeat(s, Length);
            int lo = 0, hi = ss.Count - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (ss[m] <= s) lo = m; else hi = m; }
            return lo;
        }
        public Vector3 At(float s)
        {
            if (Loop) s = Mathf.Repeat(s, Length); else s = Mathf.Clamp(s, 0, Length);
            int i = Idx(s); int j = Mathf.Min(i + 1, pts.Count - 1); float d = ss[j] - ss[i];
            return d > 1e-6f ? Vector3.Lerp(pts[i], pts[j], (s - ss[i]) / d) : pts[i];
        }
        public Vector3 Tan(float s) { var t = At(s + 0.01f) - At(s - 0.01f); return t.sqrMagnitude > 1e-10f ? t.normalized : F; }
        public Vector3 Lat(float s) { var t = Tan(s); var r = Vector3.Cross(Vector3.up, t); r.y = 0; return r.sqrMagnitude > 1e-8f ? r.normalized : R; }
        Vector2 FlatAt(float s)
        {
            if (Loop) s = Mathf.Repeat(s, Length); else s = Mathf.Clamp(s, 0, Length);
            int i = Idx(s); int j = Mathf.Min(i + 1, flat.Count - 1); float d = ss[j] - ss[i];
            return d > 1e-6f ? Vector2.Lerp(flat[i], flat[j], (s - ss[i]) / d) : flat[i];
        }

        void BuildPath()
        {
            var c = new List<Vector3>(spec.ctl);
            if (!Loop)
            {
                if (spec.extendStart) { var d = new Vector2(c[0].x - c[1].x, c[0].y - c[1].y).normalized; c.Insert(0, new Vector3(c[0].x + d.x * spec.far, c[0].y + d.y * spec.far, c[0].z)); }
                if (spec.extendEnd) { int n = c.Count; var d = new Vector2(c[n - 1].x - c[n - 2].x, c[n - 1].y - c[n - 2].y).normalized; c.Add(new Vector3(c[n - 1].x + d.x * spec.far, c[n - 1].y + d.y * spec.far, c[n - 1].z)); }
            }
            int N = c.Count;
            // 圆角：每个拐点切掉 t = r·tan(θ/2)，中间放圆弧；记下每个控制点对应的弧长（圆弧中点）用来插高度
            var outP = new List<Vector2>(); var ctlS = new List<float>(); var ctlH = new List<float>();
            float sAcc = 0; Vector2? last = null;
            void Push(Vector2 p) { if (last.HasValue) sAcc += Vector2.Distance(last.Value, p); outP.Add(p); last = p; }
            for (int i = 0; i < N; i++)
            {
                var p = new Vector2(c[i].x, c[i].y);
                bool corner = Loop || (i > 0 && i < N - 1);
                if (!corner) { Push(p); ctlS.Add(sAcc); ctlH.Add(c[i].z); continue; }
                var a = new Vector2(c[(i - 1 + N) % N].x, c[(i - 1 + N) % N].y); var b = new Vector2(c[(i + 1) % N].x, c[(i + 1) % N].y);
                Vector2 da = (p - a).normalized, db = (b - p).normalized;
                float th = Vector2.Angle(da, db) * Mathf.Deg2Rad;
                if (th < 0.02f) { Push(p); ctlS.Add(sAcc); ctlH.Add(c[i].z); continue; }
                float tl = Mathf.Min(spec.fillet * Mathf.Tan(th / 2), Vector2.Distance(a, p) * spec.filletMax, Vector2.Distance(p, b) * spec.filletMax);
                float r = tl / Mathf.Tan(th / 2);
                Vector2 p0 = p - da * tl, p1 = p + db * tl;
                float sgn = Mathf.Sign(da.x * db.y - da.y * db.x);
                var ctr = p0 + new Vector2(-da.y, da.x) * sgn * r;
                int steps = Mathf.Max(2, Mathf.CeilToInt(th * r / 0.02f));
                float a0 = Mathf.Atan2(p0.y - ctr.y, p0.x - ctr.x);
                float sMid = 0;
                for (int k = 0; k <= steps; k++)
                {
                    float ang = a0 + sgn * th * k / steps;
                    Push(ctr + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r);
                    if (k == steps / 2) sMid = sAcc;
                }
                ctlS.Add(sMid); ctlH.Add(c[i].z);
            }
            if (Loop && outP.Count > 0) Push(outP[0]);
            // 细分：直线段每 0.04m 一个截面（城外 0.25m）
            flat.Clear(); pts.Clear(); ss.Clear();
            float acc = 0;
            for (int i = 0; i < outP.Count; i++)
            {
                if (i > 0)
                {
                    var a = outP[i - 1]; var b = outP[i]; float L = Vector2.Distance(a, b);
                    float step = Mathf.Max(Mathf.Abs(a.x), Mathf.Abs(a.y)) > 4 ? 0.25f : 0.04f;
                    int n = Mathf.Max(1, Mathf.CeilToInt(L / step));
                    for (int k = 1; k <= n; k++) { var p = Vector2.Lerp(a, b, (float)k / n); acc += L / n; flat.Add(p); ss.Add(acc); }
                }
                else { flat.Add(outP[0]); ss.Add(0); }
            }
            // 高度：按控制点弧长分段平滑插值
            float Hs(float s)
            {
                if (Loop && ctlS.Count > 0) { /* 环线：控制点之间插、首尾接上 */ }
                if (s <= ctlS[0]) return ctlH[0];
                for (int i = 1; i < ctlS.Count; i++)
                    if (s <= ctlS[i]) { float u = Mathf.InverseLerp(ctlS[i - 1], ctlS[i], s); u = u * u * (3 - 2 * u); return Mathf.Lerp(ctlH[i - 1], ctlH[i], u); }
                return ctlH[^1];
            }
            for (int i = 0; i < flat.Count; i++) pts.Add(W(flat[i].x, flat[i].y, Hs(ss[i])));
            // 弧长按 3D 重算（坡道）
            for (int i = 1; i < pts.Count; i++) ss[i] = ss[i - 1] + Vector3.Distance(pts[i - 1], pts[i]);
        }

        // ───── 截面 ─────
        // 截面点 (x 横向往右, y 离桥面顶)，逆时针（从桥后面往前看）走一圈；每条边的外法线 = 边方向右转 90°（dy, -dx）
        public float HalfW => 0.105f;   // 12-15 和城里马路一样宽（0.2 + 两边各挑出 5mm）：城里的车放大过，桥面窄了车比路宽
        public const float Depth = 0.024f;
        public static readonly float[] Tracks = { -0.048f, 0.048f };   // 轻轨两条线的中线（列车按城里车的比例放大，车宽约 0.07）
        (float x, float y, int c)[] DeckLoop()
        {
            float hw = HalfW, ip = hw - 0.007f, ph = spec.kind == "rail" ? 0.016f : 0.011f;
            int top = spec.kind == "rail" ? CConcD : CAsphalt;
            return new[]
            {
                (0.05f, -Depth, CConcD), (hw - 0.012f, -0.006f, CConcD), (hw, -0.006f, CBarrier), (hw, ph, CBarrier), (ip, ph, CBarrier), (ip, 0f, top),
                (-ip, 0f, CBarrier), (-ip, ph, CBarrier), (-hw, ph, CBarrier), (-hw, -0.006f, CConcD), (-hw + 0.012f, -0.006f, CConcD), (-0.05f, -Depth, CConcD),
            };
        }
        // 每个截面点的变形（MakeSpan 里按 spec.open / taper 算好，Sweep / Cap 用）：wd = 去掉护栏的一侧（0 / ±1，截面 x 方向），wk = 楔形宽度比例（1 = 全宽）
        float[] wd, wk;
        Vector2 Warp(int i, float x, float y)
        {
            if (wd == null || i < 0 || i >= wd.Length || wd[i] == 0) return new Vector2(x, y);
            float d = wd[i], hw = HalfW, ip = hw - 0.007f;
            if (x * d >= ip - 1e-4f && y >= -1e-5f) { x = d * hw; y = 0; }   // 护栏 / 灯带压平，桥面铺到边
            x = d * hw + (x - d * hw) * wk[i];                                 // 楔形：整个截面往开口那一侧收
            return new Vector2(x, y);
        }
        /// <summary>算这一段点列每个截面点的开口方向和楔形比例</summary>
        void WarpFor(List<Vector3> P, List<float> S)
        {
            wd = null; wk = null;
            if ((spec.open == null || spec.open.Length == 0) && spec.taper0 <= 0 && spec.taper1 <= 0) return;
            wd = new float[P.Count]; wk = new float[P.Count];
            for (int i = 0; i < P.Count; i++)
            {
                wk[i] = 1;
                var p = P[i]; var fp = new Vector2(Vector3.Dot(p - C, R), Vector3.Dot(p - C, F));
                var lat = LatOf(TanOf(P, i));
                if (spec.open != null)
                    foreach (var o in spec.open)
                    {
                        var ab = o.b - o.a; float t = Vector2.Dot(fp - o.a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude);
                        if (t < -0.001f || t > 1.001f || Vector2.Distance(fp, o.a + ab * Mathf.Clamp01(t)) > 0.15f) continue;
                        var tw = C + R * o.toward.x + F * o.toward.y;
                        wd[i] = Mathf.Sign(Vector3.Dot(lat, tw - p));
                    }
                float s = S[i];
                if (spec.taper0 > 0 && s < spec.taper0) { float u = Mathf.Clamp01(s / spec.taper0); wk[i] = u * u * (3f - 2f * u); }
                if (spec.taper1 > 0 && s > Length - spec.taper1) { float u = Mathf.Clamp01((Length - s) / spec.taper1); wk[i] = u * u * (3f - 2f * u); }
            }
        }
        /// <summary>沿一段点列 P 扫掠截面（每条边硬法线）</summary>
        void Sweep(MB mb, List<Vector3> P, (float x, float y, int c)[] prof, bool closed)
        {
            int n = prof.Length, edges = closed ? n : n - 1;
            for (int e = 0; e < edges; e++)
            {
                var a = prof[e]; var b = prof[(e + 1) % n];
                float dx = b.x - a.x, dy = b.y - a.y; var n2 = new Vector2(dy, -dx).normalized;
                int prev = -1;
                for (int i = 0; i < P.Count; i++)
                {
                    var o = P[i]; var T = TanOf(P, i); var lat = LatOf(T); var up = Vector3.Cross(T, lat).normalized; if (up.y < 0) up = -up;
                    var nn = (lat * n2.x + up * n2.y).normalized;
                    var wa = Warp(i, a.x, a.y); var wb = Warp(i, b.x, b.y);
                    int va = mb.Vert(o + lat * wa.x + up * wa.y, nn, a.c), vb = mb.Vert(o + lat * wb.x + up * wb.y, nn, a.c);
                    if (prev >= 0) { mb.Tri(prev, prev + 1, vb, nn); mb.Tri(prev, vb, va, nn); }
                    prev = va;
                }
            }
        }
        static Vector3 TanOf(List<Vector3> P, int i) { int a = Mathf.Max(0, i - 1), b = Mathf.Min(P.Count - 1, i + 1); var t = P[b] - P[a]; return t.sqrMagnitude > 1e-12f ? t.normalized : Vector3.forward; }
        static Vector3 LatOf(Vector3 T) { var r = Vector3.Cross(Vector3.up, T); r.y = 0; return r.sqrMagnitude > 1e-8f ? r.normalized : Vector3.right; }

        // ───── 跨 / 块 ─────
        public class Span
        {
            public float s0, s1; public int i0, i1; public bool city, taken; public Transform pivot, holder; public MeshRenderer r;
            public int hp, depth; public int state; public float t, cd, shake; public Vector3 hinge, drop, axis; public float tiltMax; public Quaternion q2; public Vector3 p2;
            public Quaternion qEnd; public Vector3 pEnd; public bool lit; public readonly List<Transform> riders = new(); public Traffic.Obstacle obs;
        }
        /// <summary>12-20 城区独立可毁高架桥墩：受击出火花，桥塌/被拎起/直击时同步压成钢筋地基，绝不残留柱子</summary>
        class PierObj { public float s; public Vector3 pos; public Transform t; public MeshRenderer r; public int hp = 3; public bool gone; public float cd; }
        public readonly List<Span> spans = new();
        readonly List<float> piers = new();
        readonly List<PierObj> cityPiers = new();
        public static bool OnRoadAxis(float c) => Mathf.Abs(Mathf.Repeat(c, 0.6f) - 0.3f) < 0.1f;
        static float RoadOff(float c) => Mathf.Abs(Mathf.Repeat(c, 0.6f) - 0.3f);
        System.Func<Vector2, bool> openBlock;   // 城里允许立墩的空街区（匝道穿过的街区）
        bool PierOk(Vector2 p)
        {
            bool rx = RoadOff(p.x) < 0.1f, ry = RoadOff(p.y) < 0.1f;
            if (rx && ry) return false;                       // 路口
            if (rx) return RoadOff(p.x) < 0.012f && RoadOff(p.y) > 0.17f;   // 竖向马路的中央分隔带、离路口远
            if (ry) return RoadOff(p.y) < 0.012f && RoadOff(p.x) > 0.17f;
            return openBlock != null && openBlock(p);         // 街区里：只有空出来的街区
        }
        static bool InCity(Vector2 p) => Mathf.Abs(p.x) < 2.75f && Mathf.Abs(p.y) < 2.75f;

        // ───── 车 ─────
        class Car { public float s, v, off; public int dir, mesh, lane; public bool gone; }
        readonly List<Car> cars = new();
        readonly List<Mesh> carMeshes = new();
        Material carNear, carFar;
        readonly List<List<Matrix4x4>> batchNear = new(), batchFar = new();
        public float cruise = 0.16f;
        GameView view; MonsterGame game; CityBuilder builder;
        public bool lit; float litAt = -1;
        readonly List<(MeshRenderer r, float d)> ledChunks = new();

        public static VrElevated Build(CityBuilder builder, GameView view, Spec spec, bool lit, System.Func<Vector2, bool> openBlock = null)
        {
            EnsureMats();
            var go = new GameObject("VrElevated_" + spec.name); go.transform.SetParent(builder.root, true);
            var e = go.AddComponent<VrElevated>(); e.spec = spec; e.view = view; e.game = view ? view.game : null; e.builder = builder; e.openBlock = openBlock;
            var z = view.game.city.zones[0];
            e.C = z.Center; e.groundY = e.C.y; e.R = VrLevels.Right; e.F = VrLevels.Front;
            e.BuildPath(); e.BuildMeshes(); if (spec.cars && spec.kind == "road") e.BuildCars();
            if (spec.cars && spec.kind == "rail") e.BuildTrains();
            // 12-20 公路高架桥与轻轨高架桥统一接入 propSources：既可抓起轻轨车厢，也可直接用手把整段高架桥拎起扯断扔出去
            if (view) view.propSources.Add(e);
            // 桥面投影范围里的行道树拿掉（树冠会戳进桥面；高架底下本来也不种树）
            int cut = builder.ClearTreesWhere((p, r) => e.Covers(p, r + 0.035f));   // 棕榈斜着长、树冠偏向马路，多留 3.5cm
            if (cut > 0) Debug.Log($"[怪兽][VR] 高架 {spec.name} 底下拿掉 {cut} 棵树");
            e.lit = lit; e.SetLitAll(lit);
            if (view) view.hittables.Add(e);
            return e;
        }

        void BuildMeshes()
        {
            // 墩位：城里每 0.3m 一座（城外 0.6m），挪到合法位置
            piers.Clear();
            float sEnd = Length; float s = Loop ? 0 : 0.02f;
            float firstCity = -1;
            while (s < sEnd - 0.02f)
            {
                var p = FlatAt(s); float want = InCity(p) ? 0.3f : 0.6f;
                float best = -1;
                for (float d = 0; d <= 0.22f && best < 0; d += 0.01f)
                {
                    if (PierOk(FlatAt(s + d))) best = s + d;
                }
                if (best < 0) best = s + 0.22f;   // 找不到合法点（不该发生）：照立，后面巡检会报
                if (best < sEnd) piers.Add(best);
                s = best + want;
            }
            if (piers.Count == 0) piers.Add(Length * 0.5f);
            // 跨：两墩之间；城里的跨单独成块，城外合到 6 米一块
            var bounds = new List<float>(); if (!Loop) bounds.Add(0); bounds.AddRange(piers); if (!Loop) bounds.Add(Length); else bounds.Add(piers[0] + Length);
            float chunkStart = bounds[0]; bool chunkCity = false;
            for (int k = 0; k + 1 < bounds.Count; k++)
            {
                float a = bounds[k], b = bounds[k + 1]; bool city = InCity(FlatAt((a + b) * 0.5f)) && !(Loop && b > Length);
                if (city) { if (k > 0 && chunkStart < a - 1e-4f && !chunkCity) MakeSpan(chunkStart, a, false); MakeSpan(a, b, true); chunkStart = b; chunkCity = true; continue; }
                chunkCity = false;
                if (b - chunkStart >= 6f || k + 2 == bounds.Count) { MakeSpan(chunkStart, b, false); chunkStart = b; }
            }
            // 12-20 城区桥墩按墩独立建块（共享材质、可单独破坏并随桥跨坍塌/拎起同步压成钢筋地基）；城外桥墩保持静态合批
            var emb = new MB(); var farM = new MB();
            cityPiers.Clear();
            int pierIdx = 0;
            foreach (var ps in piers)
            {
                if (InCity(FlatAt(ps)))
                {
                    var pm = new MB();
                    BuildPier(pm, ps);
                    if (!pm.Empty)
                    {
                        var go = new GameObject("CityPier_" + (pierIdx++)); go.transform.SetParent(transform, false);
                        go.AddComponent<MeshFilter>().sharedMesh = pm.Make("city_pier_" + pierIdx);
                        var pr = go.AddComponent<MeshRenderer>(); pr.sharedMaterial = DarkMat;
                        ledChunks.Add((pr, 0));
                        var pp = At(ps); pp.y = groundY;
                        cityPiers.Add(new PierObj { s = ps, pos = pp, t = go.transform, r = pr, hp = 3 });
                    }
                }
                else BuildPier(farM, ps);
            }
            BuildEmbankment(emb);
            if (!emb.Empty) Static(emb.Make("piers_emb"), "PiersEmb");
            if (!farM.Empty) Static(farM.Make("piers_far"), "PiersFar");
        }
        void Static(Mesh m, string n)
        {
            var g = new GameObject(n); g.transform.SetParent(transform, false); g.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = DarkMat;
            ledChunks.Add((r, 0));
        }
        int SampleAt(float s) { if (Loop) s = Mathf.Repeat(s, Length); return Idx(s); }

        void MakeSpan(float a, float b, bool city)
        {
            var mb = new MB();
            float gap = city ? 0.0015f : 0;
            // 这一跨的点列：两端精确插值 + 中间所有中心线点（环线跨过起点时按弧长折回）
            var P = new List<Vector3> { At(a + gap) }; var PS = new List<float> { a + gap };
            for (int i = 0; i < ss.Count; i++) { float si = ss[i]; if (si > a + gap + 0.002f && si < b - gap - 0.002f) { P.Add(pts[i]); PS.Add(si); } }
            if (Loop && b > Length) { for (int i = 0; i < ss.Count; i++) { float si = ss[i] + Length; if (si > Mathf.Max(a + gap, Length) + 0.002f && si < b - gap - 0.002f) { P.Add(pts[i]); PS.Add(si); } } }
            P.Add(At(b - gap)); PS.Add(b - gap);
            int n = P.Count - 1;
            WarpFor(P, PS);
            Sweep(mb, P, DeckLoop(), true);
            float hw = HalfW, ph = spec.kind == "rail" ? 0.016f : 0.011f;
            // 端面（伸缩缝两边看得到箱梁截面）
            Cap(mb, P, 0, true); Cap(mb, P, n, false);
            if (spec.kind == "road")
            {
                if (spec.taper0 > 0 || spec.taper1 > 0)
                {
                    // 匝道是单向的：中间不画黄色双线，画一道白色虚线（每 4cm 一截、空 4cm）
                    var seg = new List<Vector3>(); var keep = new List<int>();
                    for (int i = 0; i <= n; i++) if ((Mathf.FloorToInt(PS[i] / 0.04f) & 1) == 0) { seg.Add(P[i]); keep.Add(i); } else if (seg.Count > 1) { DashSweep(mb, seg, keep); seg.Clear(); keep.Clear(); } else { seg.Clear(); keep.Clear(); }
                    if (seg.Count > 1) DashSweep(mb, seg, keep);
                }
                else
                {
                    Sweep(mb, P, new[] { (0.0028f, 0.0004f, CYellow), (0.0008f, 0.0004f, CYellow) }, false);
                    Sweep(mb, P, new[] { (-0.0008f, 0.0004f, CYellow), (-0.0028f, 0.0004f, CYellow) }, false);
                }
                Sweep(mb, P, new[] { (0.0905f, 0.0004f, CWhite), (0.0885f, 0.0004f, CWhite) }, false);
                Sweep(mb, P, new[] { (-0.0885f, 0.0004f, CWhite), (-0.0905f, 0.0004f, CWhite) }, false);
            }
            else
            {
                // 轻轨：两条线，每条线道床（深色碎石带）+ 两根钢轨
                foreach (float tc in Tracks)
                {
                    Sweep(mb, P, new[] { (tc + 0.03f, 0.0006f, CSleeper), (tc - 0.03f, 0.0006f, CSleeper) }, false);
                    foreach (float rr in new[] { -0.02f, 0.02f })
                        Sweep(mb, P, new[] { (tc + rr + 0.0007f, 0.0006f, CSteel), (tc + rr + 0.0007f, 0.0024f, CSteel), (tc + rr - 0.0007f, 0.0024f, CSteel), (tc + rr - 0.0007f, 0.0006f, CSteel) }, false);
                }
            }
            // 霓虹灯带：护栏外侧（快速路粉、轻轨青）；12-18 跳过被并道开口压平的那一侧，外侧顺着平滑斜切无缝连上主线不断开
            int led = spec.kind == "rail" ? CLedCyan : CLedPink;
            LedSweep(mb, P, 1f, new[] { (hw + 0.0008f, 0.002f, led), (hw + 0.0008f, 0.0075f, led) });
            LedSweep(mb, P, -1f, new[] { (-hw - 0.0008f, 0.0075f, led), (-hw - 0.0008f, 0.002f, led) });
            // 12-18 并道楔形分流三角区：画白色斜向导流标线（Gore chevron），接缝自然真实
            if (wd != null && (spec.taper0 > 0 || spec.taper1 > 0))
            {
                for (int i = 1; i < n; i += 2)
                {
                    if (wd[i] == 0 || wk[i] <= 0.12f || wk[i] >= 0.96f) continue;
                    var o = P[i]; var T = TanOf(P, i); var L = LatOf(T); var up = Vector3.Cross(T, L).normalized; if (up.y < 0) up = -up;
                    var pIn = o + L * Warp(i, wd[i] * (hw - 0.012f), 0.0008f).x + up * 0.0008f;
                    var pOut = o + L * Warp(i, -wd[i] * (hw - 0.025f), 0.0008f).x + up * 0.0008f;
                    var mid = Vector3.Lerp(pIn, pOut, 0.42f);
                    mb.Beam(pIn + T * 0.008f, mid - T * 0.008f, 0.004f, 0.0006f, CWhite);
                }
            }
            // 路灯 / 接触网：离玩家 12m 以内
            float dist = Vector3.Distance(Flat(P[n / 2]), Flat(C));
            if (dist < 12f)
            {
                float segLen = 0; var cum = new List<float> { 0 }; for (int i = 1; i <= n; i++) { segLen += Vector3.Distance(P[i - 1], P[i]); cum.Add(segLen); }
                float pitch = spec.kind == "rail" ? 0.25f : 0.3f;
                for (float u = pitch * 0.5f; u < segLen; u += pitch)
                {
                    int i = 0; while (i < n - 1 && cum[i + 1] < u) i++;
                    float f = (u - cum[i]) / Mathf.Max(1e-5f, cum[i + 1] - cum[i]);
                    var o = Vector3.Lerp(P[i], P[i + 1], f); var T = (P[i + 1] - P[i]).normalized; var L = Vector3.Cross(Vector3.up, T).normalized;
                    var q = Quaternion.LookRotation(T, Vector3.up);
                    if (wd != null && (wd[i] != 0 || wk[i] < 0.999f || wd[Mathf.Min(n, i + 1)] != 0)) continue;   // 并道段（护栏去掉 / 收楔形）不立路灯
                    if (spec.kind == "road")
                    {
                        float side = (Mathf.RoundToInt((a + u) / pitch) & 1) == 0 ? 1 : -1;
                        var basep = o + L * side * (hw - 0.0035f) + Vector3.up * ph;
                        mb.Box(basep, q, new Vector3(0.0025f, 0.05f, 0.0025f), CSteel);                                          // 灯杆
                        var top = basep + Vector3.up * 0.05f;
                        mb.Beam(top, top - L * side * 0.03f, 0.002f, 0.002f, CSteel);                                           // 灯臂
                        mb.Box(top - L * side * 0.03f - Vector3.up * 0.0022f, q, new Vector3(0.007f, 0.0022f, 0.004f), CLamp);  // 灯头
                    }
                    else
                    {
                        // 接触网支柱：一侧立柱 + 横臂伸到两条线上方 + 吊弦
                        var basep = o + L * (hw - 0.004f) + Vector3.up * ph;
                        mb.Box(basep, q, new Vector3(0.003f, 0.07f, 0.003f), CSteel);
                        var top = basep + Vector3.up * 0.066f;
                        mb.Beam(top, top - L * (2 * hw - 0.012f), 0.0022f, 0.0022f, CSteel);
                    }
                }
                if (spec.kind == "rail")   // 接触线：两条线正上方各一根细线
                    foreach (float tc in Tracks)
                        Sweep(mb, P, new[] { (tc + 0.0006f, 0.0625f, CDark), (tc + 0.0006f, 0.0637f, CDark), (tc - 0.0006f, 0.0637f, CDark), (tc - 0.0006f, 0.0625f, CDark) }, true);
            }

            var sp = new Span { s0 = a, s1 = b, city = city, hp = spec.hp };
            var hingeW = At(a);
            sp.pivot = new GameObject(city ? "Span" : "Chunk").transform; sp.pivot.SetParent(transform, false); sp.pivot.SetPositionAndRotation(hingeW, Quaternion.identity);
            sp.holder = new GameObject("Holder").transform; sp.holder.SetParent(sp.pivot, false); sp.holder.position = Vector3.zero; sp.holder.rotation = Quaternion.identity;
            var go = new GameObject("Deck"); go.transform.SetParent(sp.holder, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.Make(city ? "span" : "chunk");
            sp.r = go.AddComponent<MeshRenderer>(); sp.r.sharedMaterial = DarkMat;
            wd = null; wk = null;
            if (!city) sp.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            spans.Add(sp);
            ledChunks.Add((sp.r, dist));
        }
        static Vector3 Flat(Vector3 p) { p.y = 0; return p; }
        /// <summary>12-18 护栏外侧灯带分段扫掠：自动跳过开口压平的一侧，避免灯带坠落地面或出现硬断口</summary>
        void LedSweep(MB mb, List<Vector3> P, float side, (float x, float y, int c)[] prof)
        {
            if (wd == null) { Sweep(mb, P, prof, false); return; }
            float[] d0 = wd, k0 = wk;
            var seg = new List<Vector3>(); var keep = new List<int>();
            void Flush()
            {
                if (seg.Count < 2) { seg.Clear(); keep.Clear(); return; }
                wd = new float[keep.Count]; wk = new float[keep.Count];
                for (int j = 0; j < keep.Count; j++) { wd[j] = d0[keep[j]]; wk[j] = k0[keep[j]]; }
                Sweep(mb, seg, prof, false);
                seg.Clear(); keep.Clear();
            }
            for (int i = 0; i < P.Count; i++)
            {
                bool cut = d0[i] * side > 0.5f;   // 这一侧正好被开成并道口
                if (!cut) { seg.Add(P[i]); keep.Add(i); }
                else Flush();
            }
            Flush();
            wd = d0; wk = k0;
        }

        /// <summary>匝道中线白虚线的一截：借用这一截对应截面点的变形（楔形段跟着收）</summary>
        void DashSweep(MB mb, List<Vector3> seg, List<int> idx)
        {
            float[] d0 = wd, k0 = wk;
            if (d0 != null) { wd = new float[idx.Count]; wk = new float[idx.Count]; for (int j = 0; j < idx.Count; j++) { wd[j] = d0[idx[j]]; wk[j] = k0[idx[j]]; } }
            Sweep(mb, seg, new[] { (0.001f, 0.0004f, CWhite), (-0.001f, 0.0004f, CWhite) }, false);
            wd = d0; wk = k0;
        }
        void Cap(MB mb, List<Vector3> Pl, int i, bool start)
        {
            var o = Pl[i]; var T = TanOf(Pl, i); var lat = LatOf(T); var up = Vector3.Cross(T, lat).normalized; if (up.y < 0) up = -up;
            var nn = start ? -T : T;
            // 扇形三角化（截面不是凸的：护栏凹进去，按两块分：桥身梯形 + 两侧护栏）
            Vector3 Q(float x, float y) { var w = Warp(i, x, y); return o + lat * w.x + up * w.y; }
            float hw = HalfW, ip = hw - 0.007f, ph = spec.kind == "rail" ? 0.016f : 0.011f;
            mb.Quad(Q(-0.05f, -Depth), Q(0.05f, -Depth), Q(hw - 0.012f, -0.006f), Q(-hw + 0.012f, -0.006f), nn, CConcD);
            mb.Quad(Q(-hw, -0.006f), Q(hw, -0.006f), Q(hw, 0), Q(-hw, 0), nn, CConcD);
            mb.Quad(Q(ip, 0), Q(hw, 0), Q(hw, ph), Q(ip, ph), nn, CBarrier);
            mb.Quad(Q(-hw, 0), Q(-ip, 0), Q(-ip, ph), Q(-hw, ph), nn, CBarrier);
        }
        /// <summary>引道路堤：桥面底离地不到 7cm 的那段（匝道落地处）从地面实心垫到桥面底 —— 两侧是混凝土挡土墙、顶上一道压顶，末端封头</summary>
        void BuildEmbankment(MB mb)
        {
            if (Loop) return;
            for (float s = 0; s < Length; s += 0.04f)
            {
                float s1 = Mathf.Min(Length, s + 0.04f), sm = (s + s1) * 0.5f;
                var top = At(sm); float hb = top.y - Depth - groundY; if (hb > 0.07f) continue;
                hb = Mathf.Min(hb, top.y - groundY - 0.0025f);   // 12-17 贴地那段：路堤顶永远在桥面顶以下（原来兜底 1mm + 2mm 盖过了桥面，落地处露一块灰板）
                if (hb <= 0.0002f) continue;
                var T = Tan(sm); T.y = 0; T = T.sqrMagnitude > 1e-6f ? T.normalized : F; var q = Quaternion.LookRotation(T, Vector3.up);
                var foot = new Vector3(top.x, groundY, top.z);
                mb.Box(foot, q, new Vector3(HalfW * 2 - 0.004f, hb + 0.002f, s1 - s + 0.002f), CConcD);                       // 实心路堤
                foreach (float sd in new[] { -1f, 1f })
                    mb.Box(foot + q * Vector3.right * (sd * (HalfW - 0.002f)), q, new Vector3(0.006f, hb + 0.003f, s1 - s + 0.002f), CConc);   // 挡土墙面
            }
        }
        void BuildPier(MB mb, float s)
        {
            var top = At(s); var T = Tan(s); T.y = 0; T = T.sqrMagnitude > 1e-6f ? T.normalized : F; var q = Quaternion.LookRotation(T, Vector3.up);
            float hTop = top.y - Depth - groundY; if (hTop < 0.05f) return;   // 太矮的地方是引道路堤（BuildEmbankment），不立墩
            var foot = new Vector3(top.x, groundY, top.z);
            bool rail = spec.kind == "rail";
            float cw = 0.026f;                                                                                // 柱宽：路中线两边的车道离中线 0.05，车半宽约 0.025
            mb.Box(foot, q, new Vector3(cw + 0.008f, 0.004f, cw + 0.012f), CConcD);                            // 承台露头
            mb.Box(foot, q, new Vector3(cw, hTop - 0.014f, cw), CConc);                                         // 柱
            mb.Box(foot + Vector3.up * (hTop - 0.014f), q, new Vector3(HalfW * 1.6f, 0.014f, 0.032f), CConcD);  // 盖梁
            mb.Box(foot + Vector3.up * (hTop * 0.55f), q, new Vector3(cw + 0.002f, 0.003f, cw + 0.002f), CConcD);   // 腰线
        }

        // ───── 车 ─────
        void BuildCars()
        {
            var rng = new System.Random(spec.name.GetHashCode());
            string[] kinds = { "sedan", "taxi", "suv", "van", "sedan", "sports", "pickup", "sedan", "bus" };
            for (int k = 0; k < 8; k++)
            {
                string kind = kinds[rng.Next(kinds.Length)];
                var m = CityBuilder.BakeCarMesh(kind, kind == "taxi" ? 4 : rng.Next(0, 9), false, VrLevels.K);
                if (m) { carMeshes.Add(m); batchNear.Add(new List<Matrix4x4>()); batchFar.Add(new List<Matrix4x4>()); }
            }
            if (carMeshes.Count == 0) return;
            var (pal, emi) = CityBuilder.CarPalette();
            carNear = new Material(CityMaterials.Toon) { name = "elev_cars", enableInstancing = true };
            carNear.SetTexture("_BaseMap", pal); carNear.SetTexture("_EmissionMap", emi);
            carNear.SetColor("_EmissionColor", new Color(2.4f, 2.4f, 2.4f)); carNear.SetFloat("_NightGlow", 1); carNear.SetFloat("_OutlineWidth", 0.0012f);
            var vt = FindAnyObjectByType<VrTraffic>(); carFar = vt && vt.mat ? vt.mat : carNear;
            float L = Length;
            foreach (int dir in new[] { 1, -1 })
                {
                    float off = 0.05f, sp = 0, prevHalf = 0; int lane = dir > 0 ? 0 : 2;
                    while (sp < L)
                    {
                        int mi = rng.Next(carMeshes.Count); float half = CarLen(mi) * 0.5f;
                        sp += prevHalf + half + 0.05f + (float)rng.NextDouble() * (FlatAt(sp).magnitude < 4 ? 0.4f : 0.8f);
                        if (sp >= L - 0.1f) break;
                        cars.Add(new Car { s = sp, v = cruise, off = off * dir, dir = dir, mesh = mi, lane = lane });
                        prevHalf = half;
                    }
                }
        }
        float CarLen(int mi) => carMeshes[mi].bounds.size.z;
        bool SpanBroken(float s) { foreach (var sp in spans) if (sp.city && sp.state > 0 && s >= sp.s0 - 0.002f && s <= sp.s1 + 0.002f) return true; return false; }
        float NextGap(float s, int dir)
        {
            float best = float.MaxValue;
            foreach (var sp in spans)
            {
                if (!sp.city || sp.state == 0) continue;
                float edge = dir > 0 ? sp.s0 : sp.s1, d = (edge - s) * dir;
                if (d > -0.01f && d < best) best = d;
            }
            return best;
        }
        readonly List<Car>[] laneCars = { new(), new(), new(), new() };
        float carHaltT;
        /// <summary>12-20 失稳坠落的高架汽车与轻轨车厢：真实受重力坠地、落地平放微压扁，并做多轮防穿模水平分离，绝不悬浮半空也不穿插残骸</summary>
        class FallingVehicle { public Transform t; public Vector3 vel, spin; public float halfH, rad; public bool landed, isTrain; }
        readonly List<FallingVehicle> fallVehicles = new();
        int landedSpans;

        bool ArcNear(float a, float b, float tol)
        {
            if (Mathf.Abs(a - b) <= tol) return true;
            if (!Loop || Length <= 1e-4f) return false;
            float d = Mathf.Abs(Mathf.Repeat(a, Length) - Mathf.Repeat(b, Length));
            return Mathf.Min(d, Length - d) <= tol;
        }
        bool ArcInSpan(float s, Span sp, float pad)
        {
            if (s >= sp.s0 - pad && s <= sp.s1 + pad) return true;
            if (!Loop || Length <= 1e-4f) return false;
            float s2 = s + Length;
            return s2 >= sp.s0 - pad && s2 <= sp.s1 + pad;
        }
        bool LostPierAt(float s)
        {
            foreach (var pier in cityPiers)
                if (pier.gone && ArcNear(pier.s, s, 0.06f)) return true;
            return false;
        }
        bool HasDeckAt(float s)
        {
            if (At(s).y - groundY < 0.08f) return true;
            foreach (var sp in spans)
            {
                if (!ArcInSpan(s, sp, 0.015f)) continue;
                return !sp.taken && sp.state <= 1;
            }
            return true;
        }
        bool PierStillNeeded(PierObj pier)
        {
            foreach (var sp in spans)
            {
                if (!sp.city || sp.state > 0 || sp.taken) continue;
                if (ArcNear(sp.s0, pier.s, 0.06f) || ArcNear(sp.s1, pier.s, 0.06f)) return true;
            }
            return false;
        }
        void DropTrainCar(Train tr, TrainCar tc, Vector3 extraVel)
        {
            if (tc == null || tc.taken || tc.fallen || !tc.t) return;
            tc.fallen = true;
            if (tc.r) tc.r.enabled = true;
            tc.t.SetParent(transform, true);
            var dirV = tc.t.forward * Mathf.Clamp(tr != null ? tr.v : 0.1f, 0.05f, 0.45f);
            fallVehicles.Add(new FallingVehicle
            {
                t = tc.t,
                vel = dirV + extraVel + new Vector3(Random.Range(-0.08f, 0.08f), 0.02f, Random.Range(-0.08f, 0.08f)),
                spin = new Vector3(Random.Range(-3.2f, 3.2f), Random.Range(-1.8f, 1.8f), Random.Range(-4.0f, 4.0f)),
                halfH = 0.026f,
                rad = 0.138f,
                isTrain = true,
            });
        }
        void DropRoadCar(Car c, Vector3 extraVel)
        {
            if (c == null || c.gone || carMeshes.Count == 0) return;
            c.gone = true;
            var g = new GameObject("DroppedViaductCar"); g.transform.SetParent(transform, true);
            var T2 = Tan(c.s); var lat = Vector3.Cross(Vector3.up, T2).normalized;
            g.transform.SetPositionAndRotation(At(c.s) + lat * c.off, Quaternion.LookRotation(T2 * c.dir, Vector3.up));
            g.AddComponent<MeshFilter>().sharedMesh = carMeshes[c.mesh];
            g.AddComponent<MeshRenderer>().sharedMaterial = carNear;
            fallVehicles.Add(new FallingVehicle
            {
                t = g.transform,
                vel = T2 * (c.dir * Mathf.Clamp(c.v, 0.04f, 0.25f)) + extraVel + new Vector3(Random.Range(-0.08f, 0.08f), 0.02f, Random.Range(-0.08f, 0.08f)),
                spin = new Vector3(Random.Range(-4.5f, 4.5f), Random.Range(-2.5f, 2.5f), Random.Range(-5.0f, 5.0f)),
                halfH = 0.014f,
                rad = 0.048f,
                isTrain = false,
            });
        }
        void TickFallVehicles(float dt)
        {
            if (fallVehicles.Count == 0 || dt <= 0f) return;
            for (int i = fallVehicles.Count - 1; i >= 0; i--)
            {
                var fv = fallVehicles[i];
                if (!fv.t) { fallVehicles.RemoveAt(i); continue; }
                if (fv.landed) continue;
                fv.vel.y -= 2.2f * dt;
                fv.t.position += fv.vel * dt;
                fv.t.Rotate(fv.spin * (dt * Mathf.Rad2Deg), Space.World);
                if (fv.t.position.y <= groundY + fv.halfH)
                {
                    fv.landed = true;
                    float yaw = fv.t.eulerAngles.y;
                    float roll = fv.isTrain ? Random.Range(-10f, 10f) : Random.Range(-6f, 6f);
                    var pos = new Vector3(fv.t.position.x, groundY + (fv.isTrain ? 0.004f : 0.003f), fv.t.position.z);
                    fv.t.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, roll));
                    var sc = fv.t.localScale;
                    fv.t.localScale = new Vector3(sc.x * 1.04f, sc.y * 0.86f, sc.z * 1.02f);
                    // 4 轮水平防穿模分离：优先沿道路切线疏散，严禁推入路边街区建筑、残楼核心筒、已塌高架板与现存桥墩
                    for (int pass = 0; pass < 4; pass++)
                    {
                        for (int j = 0; j < fallVehicles.Count; j++)
                        {
                            if (j == i || !fallVehicles[j].landed || !fallVehicles[j].t) continue;
                            var d = pos - fallVehicles[j].t.position; d.y = 0f;
                            float minD = fv.rad + fallVehicles[j].rad;
                            float dist = d.magnitude;
                            if (dist < minD)
                            {
                                var dir = dist > 1e-4f ? d / dist : new Vector3(Mathf.Cos(i * 1.7f), 0f, Mathf.Sin(i * 1.7f));
                                pos += dir * (minD - dist + 0.010f);
                            }
                        }
                        foreach (var sp in spans)
                        {
                            if (!sp.city || sp.state != 4 || sp.taken) continue;
                            var a = new Vector3(sp.hinge.x, groundY, sp.hinge.z);
                            var b = new Vector3(sp.drop.x, groundY, sp.drop.z);
                            var ab = b - a;
                            float t = Mathf.Clamp01(Vector3.Dot(pos - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                            var q = a + ab * t;
                            var d = pos - q; d.y = 0f;
                            float minD = HalfW + fv.rad * 0.72f;
                            float dist = d.magnitude;
                            if (dist < minD)
                            {
                                var dir = dist > 1e-4f ? d / dist : Vector3.Cross(Vector3.up, ab.normalized);
                                if (dir.sqrMagnitude < 1e-4f) dir = R;
                                pos += dir.normalized * (minD - dist + 0.010f);
                            }
                        }
                        foreach (var pier in cityPiers)
                        {
                            if (pier.gone) continue;
                            var d = pos - pier.pos; d.y = 0f;
                            float minD = 0.032f + fv.rad;
                            float dist = d.magnitude;
                            if (dist < minD)
                            {
                                var dir = dist > 1e-4f ? d / dist : R;
                                pos += dir * (minD - dist + 0.008f);
                            }
                        }
                        if (game != null && game.city != null)
                        {
                            foreach (var b in game.city.buildings)
                            {
                                // 无论楼是否已塌（含底座废墟与电梯核心筒），一律避开建筑地基投影，让坠落车厢稳稳停在马路上绝不穿插建筑
                                var d = pos - b.Base; d.y = 0f;
                                float minD = Mathf.Max(b.fw, b.fd) * 0.62f + fv.rad * 0.78f;
                                float dist = d.magnitude;
                                if (dist < minD)
                                {
                                    var dir = dist > 1e-4f ? d / dist : R;
                                    pos += dir * (minD - dist + 0.012f);
                                }
                            }
                        }
                    }
                    fv.t.position = pos;
                    var mr = fv.t.GetComponentInChildren<MeshRenderer>();
                    if (mr) { pos.y += (groundY + 0.003f) - mr.bounds.min.y; fv.t.position = pos; }
                    if (view)
                    {
                        view.Sparks(pos + Vector3.up * 0.02f, fv.isTrain ? 10 : 6, new Color(1f, 0.78f, 0.40f), 0.25f);
                        view.AddDust(pos + Vector3.up * 0.01f, fv.isTrain ? 0.065f : 0.04f);
                    }
                    MonsterAudio.Play("sfx_smash", pos, fv.isTrain ? 0.65f : 0.45f, fv.isTrain ? 0.78f : 0.95f);
                }
            }
        }

        void TickCars(float dt)
        {
            if (cars.Count == 0) return;
            // 12-20 无论车流是否处于战时停运态，只要脚下高架桥被拆/被拎走，桥面汽车必须立刻受重力坠落，绝不悬浮半空
            foreach (var c in cars)
                if (!c.gone && !HasDeckAt(c.s)) DropRoadCar(c, Vector3.zero);
            if (Traffic.Halt) { carHaltT += dt; if (carHaltT > 6.0f) return; } else carHaltT = 0;   // 12-18 战时高架车流乱完刹停成堵死车龙
            float L = Length;
            foreach (var l in laneCars) l.Clear();
            foreach (var c in cars) if (!c.gone) laneCars[c.lane].Add(c);
            for (int li = 0; li < 4; li++)
            {
                var l = laneCars[li]; if (l.Count == 0) continue;
                int dir = l[0].dir;
                l.Sort((a, b) => (b.s * dir).CompareTo(a.s * dir));   // 车头在前
                for (int k = 0; k < l.Count; k++)
                {
                    var c = l[k]; float limit = float.MaxValue;
                    if (k > 0) limit = (l[k - 1].s - c.s) * dir - (CarLen(l[k - 1].mesh) + CarLen(c.mesh)) * 0.5f - 0.03f;
                    float g = NextGap(c.s, dir); if (g < float.MaxValue) limit = Mathf.Min(limit, g - 0.05f);
                    float want = limit < 0.01f ? 0 : limit < 0.12f ? cruise * limit / 0.12f : cruise;
                    if (Traffic.Halt && carHaltT > 1.5f + ((k * 3 + li) % 7) * 0.45f) want = 0;
                    c.v = Mathf.MoveTowards(c.v, want, (want < c.v ? 0.9f : 0.25f) * dt);
                    if (limit < 0.003f) c.v = 0;
                    c.s += c.v * dir * dt;
                    if (c.s > L - 0.05f) c.s -= L - 0.1f; else if (c.s < 0.05f) c.s += L - 0.1f;   // 雾里接回另一头
                }
            }
        }
        void DrawCars()
        {
            if (cars.Count == 0) return;
            foreach (var b in batchNear) b.Clear(); foreach (var b in batchFar) b.Clear();
            var cam = Camera.main; Vector3 cp = cam ? cam.transform.position : C; Vector3 cf = cam ? cam.transform.forward : F;
            foreach (var c in cars)
            {
                if (c.gone) continue;
                var p = At(c.s); var dd = p - cp; float d2 = dd.sqrMagnitude;
                if (d2 > 42f * 42f) continue;
                if (d2 > 9f && Vector3.Dot(dd, cf) < 0) continue;   // 身后远处的不画
                var T = Tan(c.s); var lat = Vector3.Cross(Vector3.up, T).normalized;
                var m = Matrix4x4.TRS(p + lat * c.off, Quaternion.LookRotation(T * c.dir, Vector3.up), Vector3.one);
                var flatP = new Vector2(Vector3.Dot(p - C, R), Vector3.Dot(p - C, F));
                (InCity(flatP) || d2 < 9f ? batchNear : batchFar)[c.mesh].Add(m);
            }
            var rpN = new RenderParams(carNear) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = new Bounds(C, Vector3.one * 100) };
            var rpF = new RenderParams(carFar) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = new Bounds(C, Vector3.one * 100) };
            for (int i = 0; i < carMeshes.Count; i++)
            {
                if (batchNear[i].Count > 0) Graphics.RenderMeshInstanced(rpN, carMeshes[i], 0, batchNear[i]);
                if (batchFar[i].Count > 0) Graphics.RenderMeshInstanced(rpF, carMeshes[i], 0, batchFar[i]);
            }
        }

        // ───── 开场亮灯 ─────
        /// <summary>亮灯波：离玩家 radius 以内的块点亮（灯带、路灯、车灯都在这一份材质里）</summary>
        public void LightTo(float radius) { foreach (var (r, d) in ledChunks) if (r && d <= radius && r.sharedMaterial != LitMat) r.sharedMaterial = LitMat; if (radius > 40) lit = true; }
        public void SetLitAll(bool on) { foreach (var (r, _) in ledChunks) if (r) r.sharedMaterial = on ? LitMat : DarkMat; lit = on; }

        // ───── 打击 ─────
        public int HitHand(HandIn h, float speed)
        {
            int n = 0;
            int np = 1 + (h.pts != null ? Mathf.Min(h.nPts, 7) : 0);
            // 12-20 仅在高速挥击(>=0.90)时才把列车拍脱轨，玩家慢速伸手抓列车时不再误拍飞
            if (speed >= 0.90f)
                for (int i = 0; i < np && n == 0; i++) { var p = i == 0 ? h.palm : h.pts[i - 1]; var tc = CarAt(p, 0.008f, out var tr); if (tc != null && !tr.derailed) { Derail(tr, p, true); n++; } }
            foreach (var sp in spans)
            {
                if (!sp.city || sp.state > 0 || sp.taken || sp.cd > Time.time) continue;
                for (int i = 0; i < np; i++)
                {
                    var p = i == 0 ? h.palm : h.pts[i - 1];
                    if (Inside(sp, p, 0.010f)) { Damage(sp, p, h.vel, 1); n++; break; }
                }
            }
            // 12-20 高架桥墩也可直接击碎（打碎柱子直接变钢筋地基并震塌上面支撑的桥跨）
            for (int i = 0; i < np; i++)
            {
                var p = i == 0 ? h.palm : h.pts[i - 1];
                if (HitPierPoint(p, 0.032f, 1)) n++;
            }
            return n;
        }
        public bool HitFly(Vector3 p, Vector3 v, float r)
        {
            { var tc = CarAt(p, r, out var tr); if (tc != null && !tr.derailed) { Derail(tr, p, true); return true; } }
            if (HitPierPoint(p, r + 0.025f, 2)) return true;
            foreach (var sp in spans)
            {
                if (!sp.city || sp.state > 0 || sp.taken) continue;
                if (Inside(sp, p, r)) { Damage(sp, p, v, 2); return true; }
            }
            return false;
        }
        /// <summary>12-17 范围伤害（楼倒下来砸到 / 别的东西塌下来压到 / 震地 / 爆炸）：c 周围 r 内的城里跨与桥墩挨 dmg</summary>
        public void HitArea(Vector3 c, float r, int dmg, int depth)
        {
            HitPierPoint(c, r, dmg);
            foreach (var sp in spans)
            {
                if (!sp.city || sp.state > 0 || sp.taken) continue;
                var a = At(sp.s0); var b = At(sp.s1);
                var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(c - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                var q = a + ab * t; if (At((sp.s0 + sp.s1) * 0.5f).y - groundY < 0.1f) continue;
                var dq = q - c; dq.y *= 0.5f;   // 竖直方向宽一点（楼从高处砸下来）
                if (dq.magnitude > r + HalfW) continue;
                sp.cd = 0; Damage(sp, q, q - c, dmg, depth);
            }
        }
        /// <summary>12-17 大招光束扫到：光束穿过的城里跨与桥墩直接塌</summary>
        public bool HitBeam(Vector3 a, Vector3 b, float r)
        {
            bool any = false;
            foreach (var sp in spans)
            {
                if (!sp.city || sp.state > 0 || sp.taken) continue;
                for (int i = 0; i <= 24; i++) { var p = Vector3.Lerp(a, b, i / 24f); if (Inside(sp, p, r)) { sp.cd = 0; Damage(sp, p, b - a, sp.hp); any = true; break; } }
            }
            for (int i = 0; i <= 20; i++) if (HitPierPoint(Vector3.Lerp(a, b, i / 20f), r + 0.02f, 5)) any = true;
            return any;
        }

        bool HitPierPoint(Vector3 p, float r, int dmg)
        {
            bool any = false;
            foreach (var pier in cityPiers)
            {
                if (pier.gone || pier.cd > Time.time || !pier.t) continue;
                var d = p - pier.pos; float h = At(pier.s).y - groundY;
                if (d.y < -0.02f || d.y > h + 0.02f) continue;
                d.y = 0f;
                if (d.magnitude > r + 0.026f) continue;
                pier.cd = Time.time + 0.25f;
                pier.hp -= dmg;
                any = true;
                if (view) { view.Sparks(p, 6, new Color(1f, 0.82f, 0.45f), 0.22f); view.AddDust(pier.pos + Vector3.up * 0.02f, 0.03f); }
                MonsterAudio.Play("sfx_smash", p, 0.5f, 0.78f);
                if (pier.hp <= 0) CrushPier(pier, true);
            }
            return any;
        }

        /// <summary>12-20 压碎/摧毁城区桥墩：销毁柱体、原地留下钢筋地基废墟，若由直击触发则震塌上方关联桥跨</summary>
        void CrushPier(PierObj pier, bool collapseAbove)
        {
            if (pier == null || pier.gone) return;
            pier.gone = true;
            if (pier.t) pier.t.gameObject.SetActive(false);
            if (view)
            {
                view.Sparks(pier.pos + Vector3.up * 0.04f, 12, new Color(1f, 0.82f, 0.45f), 0.32f);
                view.AddDust(pier.pos + Vector3.up * 0.015f, 0.055f);
                view.AddGenericRubbleBase(pier.pos, 0.056f, 0.056f, new Color(0.50f, 0.50f, 0.54f), false, true);
            }
            MonsterAudio.Play("sfx_collapse", pier.pos, 0.6f, 1.15f);
            if (collapseAbove)
            {
                foreach (var sp in spans)
                {
                    if (!sp.city || sp.state > 0 || sp.taken) continue;
                    if (ArcNear(sp.s0, pier.s, 0.08f) || ArcNear(sp.s1, pier.s, 0.08f))
                        Damage(sp, At(pier.s), Vector3.down, sp.hp);
                }
            }
        }

        void CrushPiersUnderSpan(Span sp)
        {
            // 12-20 精准工程力学：只压碎跨中柱子或两端都已没桥（不再支撑任何完好邻跨）的孤立桥墩；若柱子还在撑着邻跨则保留，而一旦柱子没了邻跨必自动垮塌
            foreach (var pier in cityPiers)
            {
                if (pier.gone) continue;
                bool touches = ArcInSpan(pier.s, sp, 0.08f);
                if (!touches) continue;
                if (!PierStillNeeded(pier)) CrushPier(pier, false);
            }
        }

        /// <summary>点在这一跨的桥身里（含护栏，往外 pad）</summary>
        public bool Inside(Span sp, Vector3 p, float pad)
        {
            if (At((sp.s0 + sp.s1) * 0.5f).y - groundY < 0.1f) return false;   // 落地的引道段（下面是路堤）打不塌
            // 在跨的弧长范围里找最近的中心线点（粗找 + 细找）
            float best = float.MaxValue, bs = sp.s0;
            for (float s = sp.s0; s <= sp.s1; s += 0.02f) { float d = (At(s) - p).sqrMagnitude; if (d < best) { best = d; bs = s; } }
            for (float s = bs - 0.02f; s <= bs + 0.02f; s += 0.004f) { if (s < sp.s0 || s > sp.s1) continue; float d = (At(s) - p).sqrMagnitude; if (d < best) { best = d; bs = s; } }
            var o = At(bs); var lat = Lat(bs); var q = p - o;
            float x = Vector3.Dot(q, lat), y = q.y;
            float along = Vector3.Dot(q, Tan(bs));
            return Mathf.Abs(along) < 0.03f && Mathf.Abs(x) < HalfW + pad && y > -Depth - pad && y < (spec.kind == "rail" ? 0.05f : 0.035f) + pad;
        }
        void Damage(Span sp, Vector3 p, Vector3 v, int dmg, int depth = 0)
        {
            sp.depth = depth; sp.cd = Time.time + 0.35f; sp.hp -= dmg; sp.shake = 1;
            // 12-20 用户：高架桥受击必须出现肉眼清晰的 3D 裂纹与碎碴反馈，让玩家一眼知道桥能破坏
            AddSpanCrack(sp, p);
            if (view)
            {
                view.Sparks(p, 8, new Color(1f, 0.8f, 0.45f), 0.28f);
                view.FxSmoke(p, Vector3.up * 0.02f, 0.028f, 0.95f, new Color(0.78f, 0.74f, 0.82f));
            }
            MonsterAudio.Play("sfx_smash", p, 0.52f, 0.78f);
            if (game != null) game.AddRage(Cfg.RageMax * 0.01f);
            if (sp.hp <= 0) StartCollapse(sp, p);
        }

        /// <summary>12-20 重做高架桥面立体破损：严格裁剪在护栏内绝不悬空，含三层下陷沥青破洞、双向裸露钢筋网、多段折线龟裂纹与棱角翻翘碎块</summary>
        void AddSpanCrack(Span sp, Vector3 hitPos)
        {
            if (sp == null || !sp.holder) return;
            float bestS = (sp.s0 + sp.s1) * 0.5f, bestD = float.MaxValue;
            for (float s = sp.s0 + 0.025f; s <= sp.s1 - 0.025f; s += 0.022f)
            {
                float d = (At(s) - hitPos).sqrMagnitude;
                if (d < bestD) { bestD = d; bestS = s; }
            }
            var o = At(bestS);
            var tDir = Tan(bestS);
            var lat = Lat(bestS);
            // 严格限制横向偏移在车道内，杜绝任何裂纹/碎块戳出护栏悬空
            float maxX = HalfW * 0.80f;
            float cx = Mathf.Clamp(Vector3.Dot(hitPos - o, lat), -HalfW * 0.36f, HalfW * 0.36f);
            var crRoot = new GameObject("BridgeCrack").transform;
            crRoot.SetParent(sp.holder, true);
            crRoot.SetPositionAndRotation(o + Vector3.up * 0.0015f, Quaternion.LookRotation(tDir, Vector3.up));

            var holeM = CityMaterials.Solid("#0e0f14");
            var concM = CityMaterials.Solid("#7c7d82");
            var asphaltM = CityMaterials.Solid("#33333b");
            var rebarM = CityMaterials.Solid("#5a3b2c");
            var box = CityMeshes.Box();

            void Part(string n, Vector3 lp, Quaternion lq, Vector3 ls, Material mat)
            {
                lp.x = Mathf.Clamp(lp.x, -maxX, maxX);
                var g = new GameObject(n).transform; g.SetParent(crRoot, false);
                g.localPosition = lp; g.localRotation = lq; g.localScale = ls;
                g.gameObject.AddComponent<MeshFilter>().sharedMesh = box;
                var mr = g.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            float coreR = Mathf.Min(HalfW * 0.36f, 0.036f);
            // 1) 中央不规则三层破碎坑（浅灰混凝土裸露层 + 深黑砸穿核心凹口）
            for (int k = 0; k < 4; k++)
            {
                float a = k * 44f + Random.Range(-16f, 16f);
                Part("ConcBed", new Vector3(cx + Random.Range(-0.006f, 0.006f), 0.0014f, Random.Range(-0.006f, 0.006f)),
                    Quaternion.Euler(0, a, 0), new Vector3(coreR * Random.Range(1.1f, 1.5f), 0.0016f, coreR * Random.Range(0.75f, 1.15f)), concM);
                Part("HoleCore", new Vector3(cx + Random.Range(-0.004f, 0.004f), 0.0026f, Random.Range(-0.004f, 0.004f)),
                    Quaternion.Euler(0, a + 22f, 0), new Vector3(coreR * Random.Range(0.62f, 0.92f), 0.0016f, coreR * Random.Range(0.48f, 0.72f)), holeM);
            }
            // 2) 破洞内双向交叉钢筋骨架网（3 纵 + 2 横纤细暗锈钢筋）
            for (int i = -1; i <= 1; i++)
                Part("RebarL", new Vector3(cx + i * coreR * 0.28f, 0.0036f, Random.Range(-0.003f, 0.003f)),
                    Quaternion.Euler(Random.Range(-6f, 6f), Random.Range(-5f, 5f), 0), new Vector3(0.0018f, 0.0018f, coreR * 1.15f), rebarM);
            for (int j = -1; j <= 1; j += 2)
                Part("RebarT", new Vector3(cx, 0.0042f, j * coreR * 0.24f),
                    Quaternion.Euler(0, Random.Range(-8f, 8f), Random.Range(-6f, 6f)), new Vector3(coreR * 1.15f, 0.0016f, 0.0016f), rebarM);
            // 3) 6 条多段锯齿折线龟裂纹（每条分 3 段随机拐弯并逐段变细，绝不伸出桥面边界）
            for (int r = 0; r < 6; r++)
            {
                float ang = r * 60f + Random.Range(-18f, 18f);
                Vector2 cur = new Vector2(cx, 0f) + new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad)) * (coreR * 0.55f);
                for (int seg = 0; seg < 3; seg++)
                {
                    float segLen = Random.Range(0.014f, 0.024f) * (1f - seg * 0.18f);
                    float w = Mathf.Lerp(0.0042f, 0.0016f, seg / 2f);
                    float rad = ang * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                    var nxt = cur + dir * segLen;
                    if (Mathf.Abs(nxt.x) > maxX) break;
                    var mid = (cur + nxt) * 0.5f;
                    var q = Quaternion.Euler(0, -ang + 90f, 0);
                    Part("CrackEdge", new Vector3(mid.x, 0.0015f, mid.y), q, new Vector3(w * 2.1f, 0.0012f, segLen * 1.05f), concM);
                    Part("CrackSplit", new Vector3(mid.x, 0.0024f, mid.y), q, new Vector3(w, 0.0014f, segLen * 1.06f), holeM);
                    cur = nxt;
                    ang += Random.Range(-38f, 38f);
                }
            }
            // 4) 洞口外圈 9 块翻翘碎沥青与混凝土碎碴（带倾斜角和大小层次）
            for (int i = 0; i < 9; i++)
            {
                float a = i * (Mathf.PI * 2f / 9f) + Random.Range(-0.24f, 0.24f);
                float dist = coreR * Random.Range(0.68f, 1.35f);
                float px = cx + Mathf.Cos(a) * dist, pz = Mathf.Sin(a) * dist;
                if (Mathf.Abs(px) > maxX) continue;
                Part("CrackChip", new Vector3(px, 0.0038f, pz),
                    Quaternion.Euler(Random.Range(-28f, 28f), Random.Range(0f, 360f), Random.Range(-28f, 28f)),
                    new Vector3(Random.Range(0.005f, 0.013f), Random.Range(0.0025f, 0.006f), Random.Range(0.005f, 0.011f)),
                    i % 3 == 0 ? asphaltM : concM);
            }
        }
        void StartCollapse(Span sp, Vector3 hit)
        {
            sp.state = 1; sp.t = 0;
            // 被打那头先断（drop），另一头当铰点
            var a = At(sp.s0); var b = At(sp.s1); bool dropB = (hit - b).sqrMagnitude < (hit - a).sqrMagnitude;
            sp.hinge = (dropB ? a : b) + Vector3.down * Depth; sp.drop = (dropB ? b : a) + Vector3.down * Depth;
            var dir = sp.drop - sp.hinge; dir.y = 0; float len = dir.magnitude; dir /= Mathf.Max(1e-5f, len);
            sp.axis = Vector3.Cross(dir, Vector3.down).normalized;
            if (Vector3.Dot(Quaternion.AngleAxis(5, sp.axis) * dir, Vector3.down) < 0) sp.axis = -sp.axis;
            float h = sp.drop.y - groundY; sp.tiltMax = Mathf.Asin(Mathf.Clamp01(h / Mathf.Max(0.01f, len))) * Mathf.Rad2Deg * 0.92f;
            // 支点换到铰点
            var hold = sp.holder.position; sp.pivot.position = sp.hinge; sp.holder.position = hold;
            sp.p2 = sp.pivot.position; sp.q2 = sp.pivot.rotation;
            // 最终实实在在躺在马路表面（含箱梁底厚 Depth 与防重叠微错层，绝不半身插进地底或互闪穿模）
            float yRest = groundY + Depth + 0.004f + (landedSpans % 5) * 0.002f;
            landedSpans++;
            sp.pEnd = sp.hinge + Vector3.down * Mathf.Max(0f, sp.hinge.y - yRest);
            float roll = Random.Range(-4f, 4f); var T = (sp.drop - sp.hinge).normalized;
            sp.qEnd = Quaternion.AngleAxis(roll, T) * Quaternion.AngleAxis(Mathf.Atan2(0.003f, len) * Mathf.Rad2Deg, sp.axis);
            MonsterAudio.Play("sfx_creak", (a + b) * 0.5f, 0.75f, 0.85f);
            // 12-20 桥跨塌陷时，其上轻轨车厢与汽车脱离轨道进入独立自由落体，落地后自动防穿模分离
            foreach (var tr in trains) foreach (var tc in tr.cars)
            {
                if (tc.taken || tc.fallen || !tc.t) continue;
                float cs = Wrap(tr.s - tr.dir * tc.idx * CarPitch);
                if (!ArcInSpan(cs, sp, 0.05f)) continue;
                Derail(tr, tc.t.position, false);
                DropTrainCar(tr, tc, Vector3.up * 0.04f);
            }
            if (game != null) game.AddRage(Cfg.RageMax * 0.08f);
            foreach (var c in cars)
            {
                if (c.gone || !ArcInSpan(c.s, sp, 0.03f)) continue;
                DropRoadCar(c, Vector3.up * 0.03f);
            }
        }
        const float TWarn = 0.8f, TTilt = 0.55f, TFall = 0.45f;
        void TickSpans(float dt)
        {
            foreach (var sp in spans)
            {
                if (!sp.city) continue;
                if (sp.state == 0 && !sp.taken)
                {
                    // 12-20 物理支撑实时守卫：只要高架桥跨任意一端失去桥墩柱子，立刻失稳重力垮塌，杜绝无柱桥跨飘在天上
                    bool lost0 = LostPierAt(sp.s0), lost1 = LostPierAt(sp.s1);
                    if (lost0 || lost1)
                    {
                        sp.hp = 0;
                        StartCollapse(sp, lost0 ? At(sp.s0) : At(sp.s1));
                        continue;
                    }
                    if (sp.shake > 0) { sp.shake = Mathf.Max(0, sp.shake - dt * 4); float a = Mathf.Sin(Time.time * 70) * 0.0012f * sp.shake; sp.holder.localPosition = -sp.pivot.position + Vector3.up * a; }
                    continue;
                }
                if (sp.state >= 4) continue;
                sp.t += dt; var mid = (sp.hinge + sp.drop) * 0.5f;
                if (sp.state == 1)
                {   // 12-20 取消高频原地上下抖动：改为受击端受重力渐渐下垂开裂（0° → 4.5°）并持续迸裂火花碎渣，衔接下一步断落更丝滑自然
                    float u = Mathf.Clamp01(sp.t / TWarn);
                    float sag = u * u * 4.5f;
                    sp.pivot.SetPositionAndRotation(sp.p2, Quaternion.AngleAxis(sag, sp.axis) * sp.q2);
                    if (Random.value < dt * 10f && view) view.Sparks(Random.value < 0.65f ? sp.drop : sp.hinge, 3, new Color(1f, 0.75f, 0.4f), 0.22f);
                    if (sp.t >= TWarn)
                    {
                        sp.state = 2; sp.t = 0; sp.q2 = sp.pivot.rotation;
                        // 12-20 桥跨断裂脱开瞬间，立刻同步压碎不再撑桥的孤立桥墩显现钢筋地基，绝不等 1.8 秒落地后才突然冒出
                        CrushPiersUnderSpan(sp);
                        MonsterAudio.Play("sfx_clang", sp.drop, 0.6f, 0.6f);
                        if (view) { view.Sparks(sp.drop, 14, new Color(1f, 0.85f, 0.5f), 0.35f); view.AddDust(sp.drop, 0.05f); }
                    }
                }
                else if (sp.state == 2)
                {   // 断开那头往下栽（绕铰点，越来越快）
                    float u = Mathf.Clamp01(sp.t / TTilt); u *= u;
                    sp.pivot.SetPositionAndRotation(sp.p2, Quaternion.AngleAxis(sp.tiltMax * u, sp.axis) * sp.q2);
                    if (sp.t >= TTilt) { sp.state = 3; sp.t = 0; sp.p2 = sp.pivot.position; sp.q2 = sp.pivot.rotation; MonsterAudio.Play("sfx_clang", sp.hinge, 0.5f, 0.55f); if (view) view.Sparks(sp.hinge, 10, new Color(1f, 0.85f, 0.5f), 0.3f); }
                }
                else if (sp.state == 3)
                {   // 铰点也断：整跨掉到马路上
                    float u = Mathf.Clamp01(sp.t / TFall); float e = u * u;
                    sp.pivot.SetPositionAndRotation(Vector3.Lerp(sp.p2, sp.pEnd, e), Quaternion.Slerp(sp.q2, sp.qEnd, e));
                    if (sp.t >= TFall)
                    {
                        sp.state = 4; Land(sp);
                    }
                }
            }
        }
        void Land(Span sp)
        {
            var a = new Vector3(sp.hinge.x, groundY, sp.hinge.z); var b = new Vector3(sp.drop.x, groundY, sp.drop.z); var mid = (a + b) * 0.5f;
            MonsterAudio.Play("sfx_collapse", mid, 0.8f, 1.1f);
            if (view)
            {
                view.Shake(0.35f); view.HitStop(0.05f);
                for (int i = 0; i <= 4; i++) view.AddDust(Vector3.Lerp(a, b, i / 4f), 0.07f);
                view.Pow("crash", mid + Vector3.up * 0.08f);
                var z = game != null && game.city.zones.Count > 0 ? game.city.zones[0] : null;
                if (z != null) view.FlattenCarsAlong(a, b, HalfW, z);
            }
            // 12-20 桥跨砸地时同步压毁下方的城区桥墩柱子并化为钢筋地基废墟（绝不留下竖在马路上的孤立 T 型柱）
            CrushPiersUnderSpan(sp);
            // 12-17 连锁：整跨砸下来压到两边的楼（砸掉上面一截）和相邻的跨 / 别的场景件（排队、限层数，见 MonsterGame.ChainArea）
            if (game != null) game.ChainArea(mid, (b - a).magnitude * 0.5f + HalfW * 0.5f, null, sp.depth + 1, this);
            // 残骸横在马路上：车过不去
            var o = new GameObject("ViaductRubble").transform; o.SetParent(transform, false);
            var d = b - a; o.SetPositionAndRotation(mid, Quaternion.LookRotation(d.sqrMagnitude > 1e-8f ? d.normalized : F, Vector3.up));
            sp.obs = new Traffic.Obstacle { t = o, r = d.magnitude * 0.5f, foot = new Vector2(d.magnitude * 0.5f + 0.01f, HalfW), fixedObs = true };
            Traffic.Obstacles.Add(sp.obs);
            foreach (var r in sp.riders) if (r && view) view.Sparks(r.position, 2, new Color(1f, 0.6f, 0.3f), 0.15f);
        }

        // ═══════════ 轻轨列车（kind = rail）═══════════
        // 每列 3 节，两条线各几列，往两头开、在雾里接回；跟车 / 断口前停。伸手能把一节整个抓下来扔（IPropSource），
        // 打到 / 砸到 → 整列急刹脱轨：车厢歪斜、迸火花、刹车尖叫、冒烟，停在原地当路障（后面的列车停在它后面）
        class TrainCar { public Transform t; public MeshRenderer r; public int idx; public bool taken, fallen; public float roll, yaw; }
        class Train { public float s, v; public int dir; public float off; public readonly List<TrainCar> cars = new(); public bool derailed; public float derailT = -1; }
        readonly List<Train> trains = new();
        public const float CarLenT = 0.22f, CarPitch = 0.232f;
        public float trainCruise = 0.45f;
        static Mesh trainMesh;
        public int TrainCount => trains.Count;
        float Wrap(float x) { float L = Length; return 0.05f + Mathf.Repeat(x - 0.05f, L - 0.1f); }
        /// <summary>一节轻轨车厢（本地 z 向前、y 向上、底面在轨面）：白车身 + 青色腰线 + 亮灯车窗 + 黑色裙边和转向架 + 两头车灯（车头前灯、车尾红灯，两头对称，按开的方向看就是对的）</summary>
        static Mesh TrainMesh()
        {
            if (trainMesh) return trainMesh;
            var mb = new MB(); float L = CarLenT * 0.5f, W = 0.034f, y0 = 0.012f, y1 = 0.058f;
            var q = Quaternion.identity;
            foreach (float z in new[] { -L + 0.035f, L - 0.035f }) mb.Box(new Vector3(0, 0.0024f, z), q, new Vector3(0.05f, 0.011f, 0.04f), CDark);   // 转向架
            mb.Box(new Vector3(0, y0, 0), q, new Vector3(W * 2, 0.008f, L * 2 - 0.004f), CDark);                       // 裙边
            mb.Box(new Vector3(0, y0 + 0.008f, 0), q, new Vector3(W * 2, 0.008f, L * 2), CPaint);                     // 下车身
            mb.Box(new Vector3(0, y0 + 0.016f, 0), q, new Vector3(W * 2 + 0.001f, 0.004f, L * 2 + 0.001f), CLedCyan); // 青色腰线
            mb.Box(new Vector3(0, y0 + 0.02f, 0), q, new Vector3(W * 2, 0.018f, L * 2), CGlass);                      // 车窗带（车里亮着灯）
            // 窗间柱：每 0.03 一根白柱，把窗带分成一扇一扇
            for (float z = -L + 0.02f; z <= L - 0.02f; z += 0.03f) mb.Box(new Vector3(0, y0 + 0.02f, z), q, new Vector3(W * 2 + 0.0012f, 0.018f, 0.004f), CPaint);
            mb.Box(new Vector3(0, y0 + 0.038f, 0), q, new Vector3(W * 2, 0.008f, L * 2), CPaint);                     // 车顶
            mb.Box(new Vector3(0, y1 - 0.002f, 0), q, new Vector3(0.03f, 0.004f, 0.08f), CSteel);                    // 车顶空调
            mb.Box(new Vector3(0, y1 + 0.002f, -L * 0.3f), q, new Vector3(0.004f, 0.006f, 0.004f), CDark);          // 受电弓底座
            foreach (float sz in new[] { -1f, 1f })
            {
                foreach (float sx in new[] { -1f, 1f }) mb.Box(new Vector3(sx * 0.022f, y0 + 0.01f, sz * (L + 0.0006f)), q, new Vector3(0.008f, 0.004f, 0.002f), sz > 0 ? CLamp : CRed);
                mb.Box(new Vector3(0, y0 + 0.022f, sz * (L + 0.0004f)), q, new Vector3(W * 1.6f, 0.014f, 0.0012f), CGlass);   // 端窗
            }
            trainMesh = mb.Make("lightrail_car");
            return trainMesh;
        }
        void BuildTrains()
        {
            var rng = new System.Random(spec.name.GetHashCode() ^ 77); float L = Length;
            foreach (int dir in new[] { 1, -1 })
            {
                int n = Mathf.Max(4, Mathf.RoundToInt((L - 0.1f) / 3.5f)); float pitch = (L - 0.1f) / n;   // 约 3.5m 一列：城区里随时看得到一两列
                for (int k = 0; k < n; k++)
                {
                    var tr = new Train { s = Wrap(k * pitch + (float)rng.NextDouble() * pitch * 0.4f + (dir < 0 ? pitch * 0.5f : 0)), v = trainCruise, dir = dir, off = Tracks[dir > 0 ? 1 : 0] };
                    for (int i = 0; i < 3; i++)
                    {
                        var g = new GameObject("TrainCar"); g.transform.SetParent(transform, false);
                        g.AddComponent<MeshFilter>().sharedMesh = TrainMesh(); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = LitMat;
                        tr.cars.Add(new TrainCar { t = g.transform, r = r, idx = i });
                    }
                    trains.Add(tr); PoseTrain(tr);
                }
            }
        }
        void PoseTrain(Train tr)
        {
            foreach (var c in tr.cars)
            {
                if (c.taken || c.fallen || !c.t) continue;
                float cs = Wrap(tr.s - tr.dir * c.idx * CarPitch);
                Vector3 f = At(cs + tr.dir * 0.075f), b = At(cs - tr.dir * 0.075f);
                var T = (f - b).normalized; var lat = Vector3.Cross(Vector3.up, T); lat.y = 0; lat.Normalize();
                // 走的那条线：off 是相对“桥的正方向”右手边，车往反方向开时右手边是另一侧
                var pos = (f + b) * 0.5f + LatAt0(cs) * tr.off;
                var rot = Quaternion.LookRotation(T, Vector3.up) * Quaternion.Euler(0, c.yaw, c.roll);
                c.t.SetPositionAndRotation(pos + Vector3.up * 0.0006f, rot);
                bool vis = (Flat(pos) - Flat(C)).sqrMagnitude < 14f * 14f;   // 14m 外关掉渲染（雾里本来看不清），省 draw call
                if (c.r && c.r.enabled != vis) c.r.enabled = vis;
            }
        }
        Vector3 LatAt0(float s) => Lat(s);
        void TickTrains(float dt)
        {
            if (trains.Count == 0) return;
            float L = Length;
            foreach (var tr in trains)
            {
                // 12-20 轻轨车厢悬空守卫：无论正常行驶、战时停运还是脱轨冲刺，只要脚下高架桥已塌/被拎走，该节车厢立刻自由落体砸向马路，绝不悬浮半空
                foreach (var c in tr.cars)
                {
                    if (c.taken || c.fallen || !c.t) continue;
                    float cs = Wrap(tr.s - tr.dir * c.idx * CarPitch);
                    if (!HasDeckAt(cs))
                    {
                        Derail(tr, c.t.position, false);
                        DropTrainCar(tr, c, Vector3.zero);
                    }
                }
                if (tr.derailed)
                {
                    if (tr.derailT >= 0 && tr.derailT < 0.85f)
                    {
                        tr.derailT += dt; float u = Mathf.Clamp01(tr.derailT / 0.85f);
                        tr.s = Wrap(tr.s + tr.dir * tr.v * dt); tr.v = Mathf.MoveTowards(tr.v, 0, 0.92f * dt);   // 脱轨保龄球惯性前冲
                        foreach (var c in tr.cars) { c.roll = Mathf.Lerp(0, (c.idx % 2 == 0 ? 1 : -1) * (12 + c.idx * 5), u * u); c.yaw = Mathf.Lerp(0, (c.idx - 1) * 11f, u); }
                        if (Random.value < dt * 20 && view) foreach (var c in tr.cars) if (c.t && !c.taken && !c.fallen) view.Sparks(c.t.position, 2, new Color(1f, 0.8f, 0.4f), 0.15f);
                        // 12-19 列车脱轨保龄球连锁：冲出瞬间波及沿途建筑与敌车，撞出巨型火花
                        if (tr.v > 0.22f && game != null && tr.cars.Count > 0 && tr.cars[0].t && !tr.cars[0].taken)
                        {
                            var headP = tr.cars[0].t.position;
                            if (Random.value < dt * 8f) game.ChainArea(headP, 0.22f, tr.cars[0].t.forward, 1);
                            for (int ei = 0; ei < game.enemies.Count; ei++)
                            {
                                var e = game.enemies[ei];
                                if (!e.dead && e.state == EState.Move && Vector3.Distance(e.pos, headP) < 0.24f)
                                    game.HitEnemy(e, tr.cars[0].t.forward * 1.4f, "thrown");
                            }
                        }
                        PoseTrain(tr);
                    }
                    else if (Random.value < dt * 1.5f && view) foreach (var c in tr.cars) if (c.t && !c.taken && !c.fallen) { view.FxSmoke(c.t.position + Vector3.up * 0.05f, Vector3.up * 0.03f, 0.02f, 1.4f, new Color(0.5f, 0.48f, 0.55f)); break; }
                    continue;
                }
                // 前方最近的列车（同一条线）车尾 / 断口
                float limit = float.MaxValue, tail = 3 * CarPitch;
                foreach (var o in trains)
                {
                    if (o == tr || o.dir != tr.dir) continue;
                    float d = Mathf.Repeat((o.s - tr.s) * tr.dir, L - 0.1f) - tail - 0.05f;
                    if (d < limit) limit = d;
                }
                float g = NextGap(tr.s, tr.dir); if (g < float.MaxValue) limit = Mathf.Min(limit, g - 0.06f);
                // 12-18 战时全城停运：轻轨列车同步平稳刹停在轨道上，方便玩家伸手抓起整节车厢扔飞
                float want = Traffic.Halt ? 0f : (limit < 0.01f ? 0 : limit < 0.4f ? trainCruise * limit / 0.4f : trainCruise);
                tr.v = Mathf.MoveTowards(tr.v, want, (want < tr.v ? 0.65f : 0.25f) * dt);
                if (limit < 0.003f) tr.v = 0;
                tr.s = Wrap(tr.s + tr.dir * tr.v * dt);
                PoseTrain(tr);
            }
        }
        void Derail(Train tr, Vector3 at, bool loud)
        {
            if (tr.derailed) return;
            tr.derailed = true; tr.derailT = 0;
            // 玩家一巴掌拍脱轨时赋予惯性前冲初速，让整列轻轨像巨型保龄球一样滑行撞塌沿途建筑与敌车
            if (loud) tr.v = Mathf.Max(tr.v, 0.72f);
            MonsterAudio.Play("sfx_skid", at, 0.7f, 0.75f);
            if (loud) { MonsterAudio.Play("sfx_clang", at, 0.6f, 0.9f); if (view) { view.Sparks(at, 12, new Color(1f, 0.8f, 0.4f), 0.34f); view.Pow("crash", at + Vector3.up * 0.05f); view.Shake(0.32f); } }
            if (game != null) game.AddRage(Cfg.RageMax * 0.05f);
        }
        TrainCar CarAt(Vector3 p, float r, out Train owner)
        {
            owner = null; TrainCar best = null; float bd = float.MaxValue;
            foreach (var tr in trains) foreach (var c in tr.cars)
            {
                if (c.taken || c.fallen || !c.t) continue;
                var q = c.t.InverseTransformPoint(p);
                // 12-20 放宽轻轨车厢抓取容差（横向 ±0.058m、纵向 ±0.055m），玩家伸手一捏轻松拎起
                var o = new Vector3(Mathf.Max(0, Mathf.Abs(q.x) - 0.058f), Mathf.Max(0, Mathf.Abs(q.y - 0.032f) - 0.055f), Mathf.Max(0, Mathf.Abs(q.z) - CarLenT * 0.55f));
                float d = o.magnitude; if (d < r + 0.025f && d < bd) { bd = d; best = c; owner = tr; }
            }
            return best;
        }
        /// <summary>12-20 查找手附近可直接抓起/拎起的城区高架桥面段（优先完整跨或刚塌落地面跨）</summary>
        Span SpanAt(Vector3 p, float r, out Vector3 mid)
        {
            mid = default; Span best = null; float bd = float.MaxValue;
            foreach (var sp in spans)
            {
                if (!sp.city || sp.taken || (sp.state > 0 && sp.state < 4) || !sp.pivot) continue;
                var m = sp.state == 0 ? At((sp.s0 + sp.s1) * 0.5f) : sp.pivot.position;
                if (sp.state == 0 && m.y - groundY < 0.08f) continue;   // 跳过落地路堤引道
                float d = sp.state == 0 ? (Inside(sp, p, r + 0.035f) ? Vector3.Distance(p, m) : float.MaxValue) : Vector3.Distance(p, m);
                if (d < Mathf.Max(r + 0.14f, 0.22f) && d < bd) { bd = d; best = sp; mid = m; }
            }
            return best;
        }
        public bool Peek(Vector3 p, float r, out Vector3 at)
        {
            var c = CarAt(p, r, out _);
            if (c != null) { at = c.t.position + c.t.up * 0.035f; return true; }
            var sp = SpanAt(p, r, out var sm);
            if (sp != null) { at = sm; return true; }
            at = default; return false;
        }
        public Transform Take(Vector3 p, float r)
        {
            var c = CarAt(p, r, out var tr);
            if (c != null)
            {
                c.taken = true; c.t.SetParent(null, true); if (c.r) c.r.enabled = true;
                MonsterAudio.Play("sfx_clang", c.t.position, 0.55f, 0.7f);
                if (view) view.Sparks(c.t.position, 8, new Color(1f, 0.82f, 0.45f), 0.2f);
                Derail(tr, c.t.position, false);
                return c.t;
            }
            // 12-20 用户：直接把整段高架桥面从桥墩上硬生生扯断拎在手里（桥墩同步变钢筋地基、断口迸火星、桥面汽车随跨滑落）
            var sp = SpanAt(p, r, out var sm);
            if (sp == null) return null;
            sp.taken = true; sp.state = 4;
            if (sp.obs != null) { Traffic.Obstacles.Remove(sp.obs); sp.obs = null; }
            // 12-20 拎起高架桥跨时：桥面上的汽车与轻轨车厢全部真实转为自由落体砸向马路并防穿模分离，绝不原地冻结悬空
            foreach (var rc in cars) if (!rc.gone && ArcInSpan(rc.s, sp, 0.03f)) DropRoadCar(rc, Vector3.up * 0.05f);
            foreach (var tr2 in trains) foreach (var tc in tr2.cars)
                if (!tc.taken && !tc.fallen && tc.t)
                {
                    float cs = Wrap(tr2.s - tr2.dir * tc.idx * CarPitch);
                    if (ArcInSpan(cs, sp, 0.05f)) { Derail(tr2, tc.t.position, false); DropTrainCar(tr2, tc, Vector3.up * 0.06f); }
                }
            CrushPiersUnderSpan(sp);
            var grabRoot = new GameObject("GrabbedViaductSpan").transform;
            grabRoot.position = sm;
            sp.pivot.SetParent(grabRoot, true);
            if (view)
            {
                view.Sparks(At(sp.s0), 14, new Color(1f, 0.82f, 0.42f), 0.35f);
                view.Sparks(At(sp.s1), 14, new Color(1f, 0.82f, 0.42f), 0.35f);
                view.AddDust(new Vector3(sm.x, groundY + 0.02f, sm.z), 0.07f);
                view.Shake(0.28f);
            }
            MonsterAudio.Play("sfx_creak", sm, 0.8f, 0.72f);
            MonsterAudio.Play("sfx_clang", sm, 0.75f, 0.58f);
            if (game != null) game.AddRage(Cfg.RageMax * 0.08f);
            return grabRoot;
        }
        /// <summary>开场：第 i 列车（离玩家最近、正朝玩家开过来的那列）现在的车头位置</summary>
        public Vector3 TrainHead(int i) => i < trains.Count ? At(trains[i].s) : C;
        public void PlaceTrainNear(int dir, float distAhead)
        {
            // 把 dir 方向的第一列车挪到玩家前方 distAhead 米（沿线离玩家最近点往来车方向退），开场让它正好从眼前呼啸而过
            float s0 = 0, bd = float.MaxValue; for (float s = 0; s < Length; s += 0.05f) { float d = (Flat(At(s)) - Flat(C)).sqrMagnitude; if (d < bd) { bd = d; s0 = s; } }
            foreach (var tr in trains) if (tr.dir == dir) { tr.s = Wrap(s0 - dir * distAhead); tr.v = trainCruise; PoseTrain(tr); break; }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (view && view.paused) dt = 0;
            TickSpans(dt);
            TickCars(dt);
            DrawCars();
            TickTrains(dt);
            TickFallVehicles(dt);
        }
        void OnDestroy() { foreach (var sp in spans) if (sp.obs != null) Traffic.Obstacles.Remove(sp.obs); }

        public int Broken { get { int n = 0; foreach (var sp in spans) if (sp.city && sp.state > 0) n++; return n; } }
        public int CitySpans { get { int n = 0; foreach (var sp in spans) if (sp.city) n++; return n; } }
        public IEnumerable<float> Piers => piers;
        public Vector2 FlatOf(float s) => FlatAt(s);
        public Vector3 PointAt(float s) => At(s);
        /// <summary>平面点 p（半径 r）是否落在桥面投影里（只看城区一带；按最近采样点的横向距离）</summary>
        public bool Covers(Vector3 p, float r)
        {
            var q = new Vector2(Vector3.Dot(p - C, R), Vector3.Dot(p - C, F));
            if (q.magnitude > 4.5f) return false;
            for (float s = 0; s < Length; s += 0.02f)
            {
                var f = FlatAt(s); if ((f - q).sqrMagnitude > 0.25f) continue;
                var w = At(s); var d = p - w; d.y = 0; var l = Lat(s);
                float along = Mathf.Abs(d.x * l.z - d.z * l.x), lat = Mathf.Abs(Vector3.Dot(d, l));
                if (along < 0.012f && lat < HalfW + r) return true;
            }
            return false;
        }
        public Vector3 LatAtS(float s) => Lat(s);
        public float HalfWidth => HalfW;
    }
}
