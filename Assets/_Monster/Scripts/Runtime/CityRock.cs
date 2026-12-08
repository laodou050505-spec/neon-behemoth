// 12-08「现实入侵」：城市脚下（照用户认可的概念图 15：没有底板、没有厚度，边缘化成光点和薄雾；石头在城里，不做浮岛）。
//   · 地面：每块城区下面一层草地 / 铺地（没有厚度、看不到侧面），盖住马路之间透明的地方，不再露出真实地板；
//   · 边缘：草地外面一圈往外渐隐（半透明，带噪声，不是直边），外沿飘着一圈小光点，下面一圈淡淡的薄雾；
//   · 峡谷：主城和每个翼之间是一道窄峡谷：两岸是石头，谷底一条小河，靠玩家那头从石缝里落下去成瀑布，瀑布下面是雾；河上架大桥。
// 按真实尺寸在城市缩放之后生成，挂在城市根节点下（不跟着出场动画长）。
using System.Collections.Generic;
using UnityEngine;

namespace Monster
{
    public partial class CityBuilder
    {
        const float PadM = 0.036f;    // 草地比城区每边多出来的（盖住路沿 + 步行道）
        const float FadeW = 0.05f;    // 草地外面往外渐隐的那一圈宽
        const float PadY = -0.0028f;  // 草地高度（比城区地面低，马路透明处露出草地）
        static Texture2D rockTex, fadeTex, streakTex, puffTex;

        void BuildRocks()
        {
            foreach (var z in city.zones) if (z.rock) BuildPad(z);
            var main = city.zones.Find(z => z.rock && z.id == "table");
            if (main != null) foreach (var z in city.zones) if (z.rock && z != main) BuildCanyon(main, z);
        }

        // ───────── 地面 + 渐隐边 + 光点 + 薄雾 ─────────
        void BuildPad(Zone z)
        {
            var root = FurnitureRoot(z);
            root.SetPositionAndRotation(z.origin, Quaternion.identity); root.localScale = Vector3.one;
            var rng = new Rng((uint)(Mathf.Abs(z.id.GetHashCode()) % 100000) + 17u);
            float W = z.w, H = z.h;
            var outline = RoundRect(-PadM, -PadM, W + PadM, H + PadM, 0.03f);
            int N = outline.Count;
            var C = new Vector2(W / 2, H / 2);
            Vector3 P(Vector2 ab, float y) => z.u * ab.x + z.v * ab.y + Vector3.up * y;
            // 朝着另一块城区的那段边是峡谷岸（BuildCanyon 摆石头）：那里不往外渐隐、不散光点、不铺雾，不然会把峡谷整个糊住
            bool Facing(Vector2 ab)
            {
                var w = z.origin + P(ab, 0);
                foreach (var o in city.zones)
                {
                    if (o == z || !o.rock) continue;
                    var d = w - o.origin; float a = Vector3.Dot(d, o.u), b = Vector3.Dot(d, o.v);
                    float dx = Mathf.Max(0, Mathf.Max(-a, a - o.w)), dy = Mathf.Max(0, Mathf.Max(-b, b - o.h));
                    if (dx * dx + dy * dy < 0.24f * 0.24f) return true;
                }
                return false;
            }
            var facing = new bool[N]; for (int i = 0; i < N; i++) facing[i] = Facing(outline[i].p);
            // 草地（不透明，扇形三角化）
            var tv = new List<Vector3> { P(C, PadY) }; var tu = new List<Vector2>(); var tt = new List<int>();
            Vector2 TU(Vector2 ab) => new((ab.x + PlinthM) / (W + PlinthM * 2), (ab.y + PlinthM) / (H + PlinthM * 2));
            tu.Add(TU(C));
            for (int i = 0; i < N; i++) { tv.Add(P(outline[i].p, PadY)); tu.Add(TU(outline[i].p)); }
            for (int i = 0; i < N; i++) tt.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % N });
            MeshPart(root, "Pad", tv, tu, tt, Mat(TerrainTex(z), "terrain", 0), true).receiveShadows = true;
            // 渐隐圈：草地外沿往外 FadeW，外沿起伏（不是直边），贴图 a 从 1 渐到 0
            float ox = rng.Range(0, 100);
            var fv = new List<Vector3>(); var fu = new List<Vector2>(); var ft = new List<int>();
            float s = 0;
            for (int i = 0; i <= N; i++)
            {
                var (p, n) = outline[i % N];
                if (i > 0) s += (outline[i % N].p - outline[i - 1].p).magnitude;
                float wob = facing[i % N] ? 0.002f : FadeW * (0.7f + 0.6f * Mathf.PerlinNoise(ox + s * 6f, 0.5f));
                fv.Add(P(p, PadY - 0.0004f)); fu.Add(new Vector2(s / 0.3f, 0));
                fv.Add(P(p + n * wob, PadY - 0.004f)); fu.Add(new Vector2(s / 0.3f, 1));
                if (i < N) { int k = i * 2; ft.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 }); }
            }
            var fadeMat = new Material(CityMaterials.FadeShader) { name = "padfade" }; fadeMat.SetTexture("_BaseMap", FadeTex());
            MeshPart(root, "PadFade", fv, fu, ft, fadeMat, true);
            // 薄雾：渐隐圈下面再往外一圈，很淡的紫灰
            var mv = new List<Vector3>(); var mu = new List<Vector2>(); var mt = new List<int>(); s = 0;
            for (int i = 0; i <= N; i++)
            {
                var (p, n) = outline[i % N];
                if (i > 0) s += (outline[i % N].p - outline[i - 1].p).magnitude;
                float mw = facing[i % N] ? 0.004f : 0.13f + 0.05f * Mathf.PerlinNoise(ox + 40 + s * 3, 1);
                mv.Add(P(p + n * 0.01f, PadY - 0.012f)); mu.Add(new Vector2(s / 0.4f, 0));
                mv.Add(P(p + n * (0.01f + mw), PadY - 0.03f)); mu.Add(new Vector2(s / 0.4f, 1));
                if (i < N) { int k = i * 2; mt.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 }); }
            }
            var mistMat = new Material(CityMaterials.FadeShader) { name = "padmist" }; mistMat.SetTexture("_BaseMap", FadeTex()); mistMat.SetColor("_BaseColor", new Color(0.72f, 0.7f, 0.92f, 0.3f));
            MeshPart(root, "PadMist", mv, mu, mt, mistMat, true);
            // 光点：沿外沿散一圈（越往外越稀、越高），青 / 白 / 粉三种
            var dots = new List<CombineInstance>(); var cube = CityMeshes.Box();
            float per = 0; for (int i = 0; i < N; i++) per += (outline[(i + 1) % N].p - outline[i].p).magnitude;
            int nd = Mathf.RoundToInt(per / 0.04f);
            var glowMats = new[] { CityMaterials.Glow("#7ff3ff", 1.6f), CityMaterials.Glow("#e8f4ff", 1.4f), CityMaterials.Glow("#ff7fd0", 1.6f) };
            var byCol = new List<CombineInstance>[3] { new(), new(), new() };
            for (int i = 0; i < nd; i++)
            {
                int oi = rng.Int(0, N - 1); if (facing[oi]) continue;
                var (p, n) = outline[oi];
                float out_ = Mathf.Pow(rng.Next(), 1.8f) * 0.09f, sz = rng.Range(0.0012f, 0.0026f) * (1 - out_ * 4);
                if (sz < 0.0008f) continue;
                var wp = P(p + n * (0.01f + out_) + new Vector2(rng.Range(-0.01f, 0.01f), rng.Range(-0.01f, 0.01f)), PadY + rng.Range(-0.012f, 0.004f) + out_ * 0.25f);
                byCol[rng.Chance(0.15f) ? 2 : rng.Int(0, 1)].Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(wp, Quaternion.Euler(rng.Range(0, 90), rng.Range(0, 90), 0), Vector3.one * sz) });
            }
            for (int c = 0; c < 3; c++)
                if (byCol[c].Count > 0)
                {
                    var m = new Mesh { name = "dots_" + z.id + c }; m.CombineMeshes(byCol[c].ToArray(), true, true); m.RecalculateBounds();
                    var go = new GameObject("EdgeDots" + c); go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = m;
                    var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = glowMats[c]; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
        }

        // 圆角矩形轮廓（城区坐标 a, b），沿周长每 1cm 一个点，带向外的法线
        static List<(Vector2 p, Vector2 n)> RoundRect(float a0, float b0, float a1, float b1, float rc)
        {
            var l = new List<(Vector2, Vector2)>();
            void Edge(Vector2 p, Vector2 q, Vector2 n) { int k = Mathf.Max(1, Mathf.CeilToInt((q - p).magnitude / 0.01f)); for (int i = 0; i < k; i++) l.Add((Vector2.Lerp(p, q, i / (float)k), n)); }
            void Arc(Vector2 c, float s0) { for (int i = 0; i < 6; i++) { float t = (s0 + i * 15f) * Mathf.Deg2Rad; var d = new Vector2(Mathf.Cos(t), Mathf.Sin(t)); l.Add((c + d * rc, d)); } }
            Edge(new(a0 + rc, b0), new(a1 - rc, b0), Vector2.down); Arc(new(a1 - rc, b0 + rc), 270);
            Edge(new(a1, b0 + rc), new(a1, b1 - rc), Vector2.right); Arc(new(a1 - rc, b1 - rc), 0);
            Edge(new(a1 - rc, b1), new(a0 + rc, b1), Vector2.up); Arc(new(a0 + rc, b1 - rc), 90);
            Edge(new(a0, b1 - rc), new(a0, b0 + rc), Vector2.left); Arc(new(a0 + rc, b0 + rc), 180);
            return l;
        }

        static MeshRenderer MeshPart(Transform parent, string name, List<Vector3> v, List<Vector2> uv, List<int> t, Material mat, bool faceUp)
        {
            var m = new Mesh { name = name }; if (v.Count > 60000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals();
            if (faceUp && m.normals.Length > 0 && m.normals[0].y < 0) { for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]); m.SetTriangles(t, 0); m.RecalculateNormals(); }
            m.RecalculateBounds();
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        // ───────── 峡谷：主城和翼之间（两岸石头、谷底小河、靠玩家那头落成瀑布、河上架桥）─────────
        void BuildCanyon(Zone main, Zone wing)
        {
            var root = new GameObject("Canyon_" + wing.id).transform; root.SetParent(this.root, false);
            // 两块城区相对的两条边：主城那条取离翼最近的竖边（a = 0 或 a = w），翼那条取四条边里中点离主城那条边最近的
            Vector3 M(float a, float b) => main.Point(a, b);
            bool leftSide = Vector3.Dot(wing.Center - main.Center, main.u) < 0;
            float ma = leftSide ? 0 : main.w;
            Vector3 m0 = M(ma, 0), m1 = M(ma, main.h);                   // 主城那条边：远端 → 近端（近端靠玩家）
            var we = new[] { (wing.Point(0, 0), wing.Point(0, wing.h)), (wing.Point(wing.w, 0), wing.Point(wing.w, wing.h)), (wing.Point(0, 0), wing.Point(wing.w, 0)), (wing.Point(0, wing.h), wing.Point(wing.w, wing.h)) };
            var mm = (m0 + m1) * 0.5f; int bi = 0; float bd = 1e9f;
            for (int i = 0; i < 4; i++) { float d = Vector3.Distance((we[i].Item1 + we[i].Item2) * 0.5f, mm); if (d < bd) { bd = d; bi = i; } }
            var (w0, w1) = we[bi];
            // 翼那条边的两头：离玩家远的当远端
            var player = new Vector3(PlayerXZ.x, 0, PlayerXZ.y);
            if (Flat(w0 - player).magnitude < Flat(w1 - player).magnitude) (w0, w1) = (w1, w0);
            // 两岸各往外让出路沿和步行道（3.6cm），中间就是峡谷
            Vector3 Out(Vector3 a, Vector3 b, Vector3 toward) { var e = Flat(b - a).normalized; var n = new Vector3(-e.z, 0, e.x); if (Vector3.Dot(n, Flat(toward - a)) < 0) n = -n; return n; }
            var nm = Out(m0, m1, w0); var nw = Out(w0, w1, m0);
            var A0 = m0 + nm * PadM; var A1 = m1 + nm * PadM; var B0 = w0 + nw * PadM; var B1 = w1 + nw * PadM;
            float gap0 = Flat(B0 - A0).magnitude, gap1 = Flat(B1 - A1).magnitude;
            if (Mathf.Min(gap0, gap1) < 0.01f) return;   // 贴得太近，不做峡谷
            float y0 = Mathf.Min(main.origin.y, wing.origin.y) + PadY - 0.016f;   // 谷底小河比两边地面低 1.6cm
            // 两岸：一排石块（大小不一、半截埋在岸边），顺着边从远端排到近端
            var rng = new Rng((uint)(Mathf.Abs(wing.id.GetHashCode()) % 9999) + 3u);
            var rockMat = new Material(CityMaterials.Toon) { name = "rock", enableInstancing = true };
            rockMat.SetTexture("_BaseMap", RockTex()); rockMat.SetFloat("_OutlineWidth", 0.0012f);
            var parts = new List<CombineInstance>();
            void Bank(Vector3 a, Vector3 b, Vector3 n, float yTop)
            {
                float L = Flat(b - a).magnitude;
                for (int row = 0; row < 2; row++)
                for (float t = 0; t < L; t += rng.Range(0.01f, 0.018f))
                {
                    var p = Vector3.Lerp(a, b, t / L);
                    float sz = row == 0 ? rng.Range(0.018f, 0.032f) : rng.Range(0.014f, 0.026f);
                    p += n * (row == 0 ? rng.Range(-0.006f, 0.006f) : rng.Range(0.008f, 0.02f)); p.y = (row == 0 ? yTop + sz * 0.12f : y0 + sz * 0.05f) + rng.Range(-0.002f, 0.002f);   // 石块半径约 0.4 倍尺寸：上排露出岸边一截，下排半截泡在水里
                    parts.Add(new CombineInstance { mesh = RockChunk(rng.Int(0, 3)), transform = Matrix4x4.TRS(p, Quaternion.Euler(rng.Range(-20, 20), rng.Range(0, 360), rng.Range(-20, 20)), new Vector3(sz * rng.Range(0.8f, 1.3f), sz * rng.Range(0.6f, 1f), sz * rng.Range(0.8f, 1.3f))) });
                }
            }
            Bank(A0, A1, nm, main.origin.y + PadY); Bank(B0, B1, nw, wing.origin.y + PadY);
            // 小河：两岸之间的水面（uv.x 沿河、uv.y 横跨；只用中间一段 uv，避开着色器的两端 / 对岸渐隐）
            var water = new Material(Shader.Find("Monster/CityWater")) { name = "canyonRiver" };
            float len = (Flat(A1 - A0).magnitude + Flat(B1 - B0).magnitude) * 0.5f, wid = (gap0 + gap1) * 0.5f;
            water.SetFloat("_Night", night ? 1 : 0); water.SetFloat("_Len", len + 0.4f); water.SetFloat("_Wid", wid * 2);
            var rv = new List<Vector3>(); var ru = new List<Vector2>(); var rt = new List<int>();
            const int seg = 16;
            for (int i = 0; i <= seg; i++)
            {
                float f = i / (float)seg;
                var a = Vector3.Lerp(A0, A1, f); var b = Vector3.Lerp(B0, B1, f); a.y = b.y = y0;
                rv.Add(a); ru.Add(new Vector2((0.2f + f * len) / (len + 0.4f), 0.02f)); rv.Add(b); ru.Add(new Vector2((0.2f + f * len) / (len + 0.4f), 0.45f));
                if (i < seg) { int k = i * 2; rt.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            MeshPart(root, "River", rv, ru, rt, water, true);
            // 瀑布：两翼朝着玩家，峡谷是楔形的（一头宽一头窄）。小河从窄的那头流向宽的那头，在宽的那头从两岸石头之间落下去
            // （一片往外弯的水帘，向下渐隐），下面一团雾。第一版固定放在靠玩家那头，那头的缝只有几厘米，瀑布几乎看不见
            bool nearWide = gap1 >= gap0;
            var c0 = nearWide ? A1 : A0; var c1 = nearWide ? B1 : B0; c0.y = c1.y = y0;
            var down = Flat((c0 + c1) * 0.5f - (nearWide ? (A0 + B0) : (A1 + B1)) * 0.5f).normalized;   // 河流方向（流向宽的那头）
            var wv = new List<Vector3>(); var wu = new List<Vector2>(); var wt = new List<int>();
            const int ws = 8, wr = 6; float fall = 0.2f;
            for (int r = 0; r <= wr; r++)
            {
                float t = r / (float)wr;
                for (int i = 0; i <= ws; i++)
                {
                    float f = i / (float)ws;
                    var p = Vector3.Lerp(c0, c1, 0.12f + f * 0.76f) + down * (0.012f * Mathf.Sqrt(t) + 0.004f) + Vector3.down * (fall * t);
                    wv.Add(p); wu.Add(new Vector2(f * 2, t));
                    if (r < wr && i < ws) { int k = r * (ws + 1) + i; wt.AddRange(new[] { k, k + 1, k + ws + 1, k + 1, k + ws + 2, k + ws + 1 }); }
                }
            }
            var fallMat = new Material(CityMaterials.FadeShader) { name = "waterfall" }; fallMat.SetTexture("_BaseMap", StreakTex()); fallMat.SetColor("_BaseColor", new Color(0.8f, 0.95f, 1f, 0.9f));
            var wf = MeshPart(root, "Waterfall", wv, wu, wt, fallMat, false);
            var mat2 = wf.sharedMaterial; wf.gameObject.AddComponent<UvScroll>().speed = new Vector2(0, 0.6f);
            // 瀑布口两侧各两块大石头（水是从石缝里落下去的），和岸齐平，不往下堆（上一版往下摞了一串，像悬空的石柱）
            foreach (var e in new[] { c0, c1 })
                for (int k = 0; k < 2; k++)
                {
                    float sz = rng.Range(0.024f, 0.036f);
                    var p = e + down * rng.Range(-0.012f, 0.004f) + Flat(c1 - c0).normalized * (e == c0 ? -1 : 1) * rng.Range(-0.004f, 0.008f); p.y = y0 + sz * 0.15f;
                    parts.Add(new CombineInstance { mesh = RockChunk(rng.Int(0, 3)), transform = Matrix4x4.TRS(p, Quaternion.Euler(rng.Range(-20, 20), rng.Range(0, 360), rng.Range(-20, 20)), Vector3.one * sz) });
                }
            // 瀑布底下的雾：几片交叉的软雾片
            var puffMat = new Material(CityMaterials.FadeShader) { name = "fallmist" }; puffMat.SetTexture("_BaseMap", PuffTex()); puffMat.SetColor("_BaseColor", new Color(0.86f, 0.9f, 1f, 0.55f));
            var bottom = (c0 + c1) * 0.5f + down * 0.02f + Vector3.down * fall;
            for (int k = 0; k < 4; k++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(q.GetComponent<Collider>()); q.name = "Mist"; q.transform.SetParent(root, false);
                q.transform.position = bottom + new Vector3(rng.Range(-0.02f, 0.02f), k * 0.012f, rng.Range(-0.02f, 0.02f));
                q.transform.rotation = Quaternion.Euler(0, k * 45f, 0); q.transform.localScale = Vector3.one * rng.Range(0.07f, 0.11f);
                var qr = q.GetComponent<MeshRenderer>(); qr.sharedMaterial = puffMat; qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (parts.Count > 0)
            {
                var m = new Mesh { name = "banks_" + wing.id, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.CombineMeshes(parts.ToArray(), true, true); m.RecalculateBounds();
                var go = new GameObject("Banks"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = rockMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            BuildBridge(root, A0, A1, B0, B1, main.origin.y, wing.origin.y);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        /// <summary>玩家站的位置（水平面），MonsterMR 生成前写；峡谷用它分“靠玩家那头”</summary>
        public static Vector2 PlayerXZ;

        // 大桥：跨峡谷的斜拉桥（桥面 + 护栏 + 中间一座 H 形桥塔 + 斜拉索 + 塔顶航空灯），从峡谷中段跨过去
        void BuildBridge(Transform root, Vector3 A0, Vector3 A1, Vector3 B0, Vector3 B1, float ya, float yb)
        {
            var a = Vector3.Lerp(A0, A1, 0.45f); var b = Vector3.Lerp(B0, B1, 0.45f);
            var e = Flat(b - a); float L = e.magnitude + 0.05f; if (L < 0.03f) return; e.Normalize();
            var mid = (a + b) * 0.5f; mid.y = (ya + yb) * 0.5f + 0.0015f;
            var rot = Quaternion.LookRotation(e, Vector3.up);
            var deck = PM("#3a3844", 0.0012f); var rail = PM("#cfccd6", 0.0008f); var tower = PM("#d9d5e0", 0.0012f); var cable = PM("#e8e4ee", 0);
            const float BW = 0.044f;
            Transform T(Material m, Vector3 local, Vector3 size, string n) { var t = Part(root, CityMeshes.Box(), m, mid + rot * local, size, n, rot); return t; }
            T(deck, new Vector3(0, -0.004f, 0), new Vector3(BW, 0.005f, L), "BridgeDeck");
            T(CityMaterials.Glow("#ffd24a", 1.2f), new Vector3(0, 0.0012f, 0), new Vector3(0.0015f, 0.0004f, L * 0.92f), "BridgeLine");
            foreach (var sx in new[] { -1, 1 }) T(rail, new Vector3(sx * (BW / 2 - 0.001f), 0.0012f, 0), new Vector3(0.0016f, 0.004f, L), "BridgeRail");
            if (L > 0.09f)
            {
                float th = 0.075f;
                foreach (var sx in new[] { -1, 1 }) T(tower, new Vector3(sx * (BW / 2 + 0.003f), -0.006f, 0), new Vector3(0.0045f, th + 0.006f, 0.0045f), "BridgeTower");
                T(tower, new Vector3(0, th * 0.82f, 0), new Vector3(BW + 0.01f, 0.004f, 0.004f), "BridgeTowerBeam");
                foreach (var sx in new[] { -1, 1 }) T(CityMaterials.Glow("#ff3344", 2), new Vector3(sx * (BW / 2 + 0.003f), th, 0), Vector3.one * 0.0035f, "BridgeBeacon");
                // 斜拉索：每侧四根，从塔顶拉到桥面
                foreach (var sx in new[] { -1, 1 })
                    foreach (var sz in new[] { -1, 1 })
                        for (int k = 1; k <= 4; k++)
                        {
                            var top = new Vector3(sx * (BW / 2 + 0.003f), th * (0.95f - k * 0.04f), 0);
                            var bot = new Vector3(sx * (BW / 2 - 0.001f), 0.004f, sz * L * 0.12f * k);
                            var d = bot - top; var c = Part(root, CityMeshes.Box(), cable, mid + rot * top, new Vector3(0.0008f, d.magnitude, 0.0008f), "BridgeCable", rot * Quaternion.FromToRotation(Vector3.up, d));
                        }
            }
        }

        // 小石块：几种不规则的低面数石头（球面加噪声），原点在中心
        static Mesh[] rockChunks;
        static Mesh RockChunk(int i)
        {
            rockChunks ??= new Mesh[4];
            if (rockChunks[i]) return rockChunks[i];
            var src = CityMeshes.Sphere(7, 5); var v = src.vertices; var rng = new Rng((uint)(i * 97 + 5));
            var map = new Dictionary<Vector3Int, Vector3>();
            for (int k = 0; k < v.Length; k++)
            {
                var key = Vector3Int.RoundToInt(v[k] * 1000);
                if (!map.TryGetValue(key, out var p)) { var c = v[k] - new Vector3(0, 0.5f, 0); p = c * rng.Range(0.75f, 1.2f); p.y *= 0.8f; map[key] = p; }
                v[k] = p;
            }
            var m = new Mesh { name = "rockchunk" + i }; m.vertices = v; m.uv = src.uv; m.triangles = src.triangles; m.RecalculateNormals(); m.RecalculateBounds();
            return rockChunks[i] = m;
        }

        // 岩石贴图：暖灰 → 紫灰 → 深紫，斜向裂纹，零星浅色碎石
        static Texture2D RockTex()
        {
            if (rockTex) return rockTex;
            int N = 128; var px = new Color32[N * N]; var rng = new Rng(77);
            var s0 = C("#a39497"); var s1 = C("#7d6f80"); var s2 = C("#584c66"); var crack = C("#2a2236"); var chip = C("#c2b5b4");
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.05f, y * 0.05f), n2 = Mathf.PerlinNoise(x * 0.13f + 7, y * 0.13f);
                    px[y * N + x] = n + n2 * 0.3f < 0.5f ? s2 : n + n2 * 0.3f < 0.78f ? s1 : s0;
                }
            for (int i = 0; i < 14; i++) { float x = rng.Range(0, N), y = rng.Range(0, N); for (int s = 0; s < 30; s++) { x += rng.Range(-1.2f, 1.2f); y += 1; if (y >= N) break; px[(int)y * N + ((int)x + N * 4) % N] = crack; } }
            for (int i = 0; i < 40; i++) { int x = rng.Int(0, N - 1), y = rng.Int(0, N - 1); px[y * N + x] = chip; }
            rockTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "rock", wrapMode = TextureWrapMode.Repeat };
            rockTex.SetPixels32(px); rockTex.Apply(true);
            return rockTex;
        }

        // 渐隐圈贴图：v = 0 不透明 → 1 透明，边界带噪声（不是一条直线淡出去）
        static Texture2D FadeTex()
        {
            if (fadeTex) return fadeTex;
            int W = 128, H = 64; var px = new Color32[W * H];
            var g0 = C("#6c9e55"); var g1 = C("#5b8a49");
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = y / (float)(H - 1);
                    float nz = Mathf.Lerp(Mathf.PerlinNoise(x * 0.09f, y * 0.12f), Mathf.PerlinNoise((x - W) * 0.09f, y * 0.12f), x / (float)W);
                    float a = Mathf.Clamp01(1 - v * 1.25f + (nz - 0.5f) * 0.5f); a = a * a;
                    var c = nz > 0.55f ? g1 : g0; c.a = (byte)(a * 255);
                    px[y * W + x] = c;
                }
            fadeTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "padfade", wrapMode = TextureWrapMode.Repeat }; fadeTex.wrapModeV = TextureWrapMode.Clamp;
            fadeTex.SetPixels32(px); fadeTex.Apply(true);
            return fadeTex;
        }

        // 瀑布贴图：竖向白色水纹，往下渐隐
        static Texture2D StreakTex()
        {
            if (streakTex) return streakTex;
            int W = 64, H = 128; var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = 1 - y / (float)(H - 1);   // 0 顶 → 1 底
                    float st = Mathf.PerlinNoise(x * 0.35f, y * 0.035f);
                    float a = Mathf.Clamp01(1.1f - v * 1.05f) * (0.55f + 0.45f * st);
                    px[y * W + x] = new Color32((byte)(200 + st * 55), 245, 255, (byte)(a * 255));
                }
            streakTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "waterfall", wrapMode = TextureWrapMode.Repeat };
            streakTex.SetPixels32(px); streakTex.Apply(true);
            return streakTex;
        }

        // 软雾片：中间不透明、四周淡出的圆
        static Texture2D PuffTex()
        {
            if (puffTex) return puffTex;
            int N = 64; var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = new Vector2(x - N / 2f, y - N / 2f).magnitude / (N / 2f);
                    float a = Mathf.Clamp01(1 - d); a = a * a * (0.7f + 0.3f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f));
                    px[y * N + x] = new Color32(235, 238, 255, (byte)(a * 255));
                }
            puffTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "puff", wrapMode = TextureWrapMode.Clamp };
            puffTex.SetPixels32(px); puffTex.Apply(true);
            return puffTex;
        }
    }

    /// <summary>贴图滚动（瀑布水纹往下流）</summary>
    public class UvScroll : MonoBehaviour
    {
        public Vector2 speed;
        Material m; Vector2 off;
        void Start() { var r = GetComponent<Renderer>(); if (r) m = r.material; }
        void Update() { if (!m) return; off += speed * Time.deltaTime; off.x %= 1; off.y %= 1; m.SetTextureOffset("_BaseMap", off); }
    }
}
