// 12-10 VR「全境沉浸」：可玩城区以外的城市，一直铺到地平线（定稿图 16 的“远景到地平线、不四面环海”）。
// 用户：远处的楼也要好看，只是面数降下来，不能一看就是背景板。所以远景楼不是灰盒子，而是城里那批真实楼的“替身”：
//   Editor/VrImpostorBake.cs 把每种楼的两层标准层、底座、楼顶（连水箱、天线、楼顶招牌）正交拍成贴图，楼顶算成高度场外壳；
//   这里按地块搭低模：底座盒 + 标准层盒（贴图按两层一节往上重复）+ 楼顶外壳（侧面镂空出真实轮廓）+ 竖招牌，
//   打光、窗灯随机亮的规则照城里的 CityToon（Monster/VrSkyline）。
// 街区：接着可玩城区的街区网格往外（同样的街区 + 马路间距），越往外几个小街区并成一个大街区（只能 1 / 3 / 7 这样的奇数倍，马路才对得上）：
//   9 米内 = 城里同样的小街区、楼比城区略高、7 米内楼顶用完整外壳；9～28 米 = 三合一；28 米外 = 七合一的摩天楼，正前方是最高的“市中心”。
// 省面：玩家只在广场中间小范围走动 → 背对玩家的墙、高过眼睛的楼顶都不出面；远圈楼不要底座、楼顶退成一个镂空盒子。
// 地面（Monster/VrStreet）：按同一张街区编号图画路网、黄线、路灯光斑，城区外不是一张黑地皮。
// 路上的车（12-11）：真车模型（VrTraffic），不再是地面上画的流动光点。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrBackdrop : MonoBehaviour
    {
        public Material mat, cutMat, streetMat;
        /// <summary>12-12 地平线雾色（港湾的海面也融进同一种雾）</summary>
        public static Color FogColor = new(0.16f, 0.08f, 0.2f);
        const float WalkR = 3.35f;   // 玩家最远能走到离出生点多远（VR 屏障最大半径 3.23 + 头探出去一点）
        VrTraffic traffic;
        Transform root;
        Texture2D ids;

        [System.Serializable] class Hull { public List<float> tops = new(); public List<float> sides = new(); }
        [System.Serializable] class StyleOut
        {
            public string style; public List<int> alb = new(); public int emi;
            public float W, D, cx, cz, sH, bW, bD, bcx, bcz, bH, cH; public int midOffset, minMids;
            public Hull hull = new();
            public bool blade; public float bladeX, bladeZ, bladeY0, bladeY1, bladeW, bladeAsp;
        }
        [System.Serializable] class Layout { public List<StyleOut> styles = new(); }

        // 楼型按高度分档挑（和城里一样：矮的是商铺 / 仓库 / 砖楼，高的是玻璃楼 / 现代楼 / 尖塔）
        static readonly string[] Low0 = { "Shop", "Warehouse", "Brick", "Mixed", "Apt", "Shop", "Mixed" };
        static readonly string[] Mid0 = { "Office", "Condo", "Deco", "Apt", "Mixed", "Brick", "Office", "Condo" };
        static readonly string[] Tall0 = { "Glass", "Modern", "Spire", "Office", "Condo", "Glass", "Modern" };
        string[] Low = Low0, Mid = Mid0, Tall = Tall0;
        // 12-17 区域楼形：远景天际线跟着关卡的楼形档案（VrLevels.Def.skyline）换楼型池和高矮分布 ——
        //   tall0 / tall1：高楼比例在低频噪声下的起伏范围；mid：中层（0.5～0.85m）占比；land：地标概率；hk：整体高度倍数
        struct Prof { public string[] low, mid, tall; public float tall0, tall1, midP, land, hk; }
        static Prof ProfFor(string sk) => sk switch
        {
            "oldtown" => new Prof { low = new[] { "Brick", "Mixed", "Shop", "Brick", "Apt", "Mixed" }, mid = new[] { "Brick", "Mixed", "Deco", "Apt", "Office" }, tall = new[] { "Office", "Condo", "Deco" }, tall0 = 0.0f, tall1 = 0.06f, midP = 0.22f, land = 0.01f, hk = 0.9f },
            "harbor" => new Prof { low = new[] { "Mixed", "Apt", "Shop", "Warehouse", "Apt" }, mid = new[] { "Condo", "Deco", "Apt", "Condo", "Mixed" }, tall = new[] { "Condo", "Condo", "Glass", "Condo" }, tall0 = 0.1f, tall1 = 0.3f, midP = 0.35f, land = 0.02f, hk = 1f },
            "hub" => new Prof { low = new[] { "Warehouse", "Mixed", "Office", "Shop" }, mid = new[] { "Office", "Modern", "Office", "Mixed" }, tall = new[] { "Office", "Modern", "Glass" }, tall0 = 0.03f, tall1 = 0.12f, midP = 0.5f, land = 0.01f, hk = 1f },
            "uptown" => new Prof { low = new[] { "Apt", "Brick", "Mixed", "Apt", "Shop" }, mid = new[] { "Apt", "Condo", "Mixed", "Apt" }, tall = new[] { "Condo", "Office" }, tall0 = 0.02f, tall1 = 0.1f, midP = 0.3f, land = 0.01f, hk = 0.95f },
            "industrial" => new Prof { low = new[] { "Warehouse", "Brick", "Warehouse", "Shop", "Brick" }, mid = new[] { "Brick", "Warehouse", "Office", "Mixed" }, tall = new[] { "Office", "Brick" }, tall0 = 0.0f, tall1 = 0.04f, midP = 0.18f, land = 0.005f, hk = 0.85f },
            "corporate" => new Prof { low = new[] { "Office", "Mixed", "Shop" }, mid = new[] { "Office", "Modern", "Glass", "Condo" }, tall = new[] { "Glass", "Spire", "Modern", "Glass", "Spire" }, tall0 = 0.25f, tall1 = 0.5f, midP = 0.35f, land = 0.06f, hk = 1.08f },
            _ => new Prof { low = Low0, mid = Mid0, tall = Tall0, tall0 = 0.05f, tall1 = 0.3f, midP = 0.3f, land = 0.03f, hk = 1f },
        };

        // 网格数据
        readonly List<Vector3> V = new(), N = new(); readonly List<Color> C = new();
        readonly List<Vector4> U0 = new(), U1 = new(); readonly List<Vector2> U2 = new();
        readonly List<int> T0 = new(), T1 = new();

        /// <summary>zone = 可玩城区（VrLevels.Zones 摆的那一整块）；fog = 地平线雾色（跟天幕的地平线一致）</summary>
        public void Build(Zone zone, Color fog, int seed)
        {
            FogColor = fog;
            var prof = ProfFor(VrLevels.On ? VrLevels.Cur.skyline : null); Low = prof.low; Mid = prof.mid; Tall = prof.tall;
            var lay = JsonUtility.FromJson<Layout>(Resources.Load<TextAsset>("VrImpostor/layout").text);
            var byName = new Dictionary<string, StyleOut>(); foreach (var s in lay.styles) byName[s.style] = s;
            var albT = Resources.Load<Texture2DArray>("VrImpostor/albedo"); var emiT = Resources.Load<Texture2DArray>("VrImpostor/emission");
            var sh = Shader.Find("Monster/VrSkyline");
            mat = new Material(sh) { name = "VrSkyline" };
            mat.SetTexture("_Alb", albT); mat.SetTexture("_Emi", emiT); mat.SetColor("_Fog", fog); mat.SetFloat("_GroundY", zone.Center.y); mat.SetFloat("_FogFar", 42);
            cutMat = new Material(mat) { name = "VrSkylineCut" }; cutMat.SetFloat("_Cut", 1); cutMat.EnableKeyword("_CUT");
            root = new GameObject("VrBackdrop").transform;

            var c = zone.Center; var R = VrLevels.On ? VrLevels.Right : zone.u; var F = VrLevels.On ? VrLevels.Front : zone.v;   // 12-12 港湾关城区转了 90°：远景按玩家的正前 / 正右摆
            float P = 3 * CityConst.Cell * VrLevels.K, road = CityConst.Cell * VrLevels.K;
            int nh = Mathf.RoundToInt((zone.w - road) / P / 2 - 0.5f);   // 城区占的小街区：|i|、|j| ≤ nh
            const float Rmax = 45;   // 12-10 用户：远处不该比我们这里高 → 远景都是和城里差不多高的楼，看得更远，雾在 42 米收满
            int NN = Mathf.CeilToInt(Rmax / P) + 8, size = 2 * NN + 1;
            var owner = new int[size, size]; var kind = new byte[size, size];
            var rnd = new System.Random(seed);
            float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            for (int i = -nh; i <= nh; i++) for (int j = -nh; j <= nh; j++) owner[i + NN, j + NN] = 1;
            // 12-12 港湾关：岸线以左是海（BuildHarbor 的海面一直铺到地平线），这些格子先占住不盖楼，分完街区再清零（没有街区 = 不画路、不跑车）
            float shore = VrLevels.On ? VrLevels.ShoreLeft : 0;
            // 12-15 有桥的关：海只到对岸（FarShore），对岸那边照常盖楼铺路
            float far = VrLevels.On ? VrLevels.FarShore : 0;
            bool Wet(int i) => shore > 0 && i * P + (P - road) / 2 <= -shore + 0.01f && (far <= 0 || i * P - (P - road) / 2 >= -far - 0.01f);
            if (shore > 0) for (int i = -NN; i <= NN; i++) if (Wet(i)) for (int j = -NN; j <= NN; j++) if (owner[i + NN, j + NN] == 0) owner[i + NN, j + NN] = -1;
            int nextId = 2;
            var blocks = new List<(int ci, int cj, int m, byte k)>();
            // 12-15 对岸桥头堡那块街区（桥轴在玩家前方 1 个街区、对岸第一排）：铺成广场、不盖楼，VrBridge 在上面盖桥头堡
            if (far > 0)
            {
                var bh = VrBridge.FarHeadBlock();
                if (Mathf.Abs(bh.x) <= NN && Mathf.Abs(bh.y) <= NN && owner[bh.x + NN, bh.y + NN] == 0)
                { int id = nextId++; owner[bh.x + NN, bh.y + NN] = id; kind[bh.x + NN, bh.y + NN] = 3; blocks.Add((bh.x, bh.y, 1, 3)); }
            }
            // 大街区先占（外圈七合一 → 中圈三合一），剩下的格子再按小街区填
            foreach (var (m, r0) in new[] { (7, 22f), (3, 9f), (1, 0f) })
            {
                int hm = m / 2, lim = NN / m + 1;
                for (int I = -lim; I <= lim; I++)
                    for (int J = -lim; J <= lim; J++)
                    {
                        int ci = I * m, cj = J * m;
                        float r = new Vector2(ci, cj).magnitude * P;
                        if (r < r0 || r > Rmax) continue;
                        bool ok = true;
                        for (int a = ci - hm; a <= ci + hm && ok; a++) for (int b = cj - hm; b <= cj + hm && ok; b++)
                                if (Mathf.Abs(a) > NN || Mathf.Abs(b) > NN || owner[a + NN, b + NN] != 0) ok = false;
                        if (!ok) continue;
                        // 偶尔一块公园 / 广场（离城区近的不做，免得城边空一块）
                        double q = rnd.NextDouble();
                        byte k = r > 6 && q < 0.08 ? (byte)2 : r > 6 && q < 0.12 ? (byte)3 : (byte)1;
                        int id = nextId++;
                        for (int a = ci - hm; a <= ci + hm; a++) for (int b = cj - hm; b <= cj + hm; b++) { owner[a + NN, b + NN] = id; kind[a + NN, b + NN] = k; }
                        blocks.Add((ci, cj, m, k));
                    }
            }
            for (int i = 0; i < size; i++) for (int j = 0; j < size; j++) if (owner[i, j] < 0) owner[i, j] = 0;
            // 地面编号图（点采样）：RG = 大街区编号，B = 地块类型
            ids = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "vr_block_ids" };
            var px = new Color32[size * size];
            for (int i = 0; i < size; i++) for (int j = 0; j < size; j++)
                {
                    int id = owner[i, j];
                    px[j * size + i] = new Color32((byte)(id & 255), (byte)((id >> 8) & 255), (byte)(kind[i, j] == 1 ? 85 : kind[i, j] == 2 ? 170 : kind[i, j] == 3 ? 255 : 0), 255);
                }
            ids.SetPixels32(px); ids.Apply(false, true);

            // 楼
            float eyeTop = c.y + VrLevels.EyeAbove + 0.05f;   // 高过眼睛的楼顶面看不见，不画
            int nB = 0;
            foreach (var (ci, cj, m, k) in blocks)
            {
                if (k != 1) continue;
                float ext = m * P - road - 0.04f;   // 大街区里能盖楼的边长（留人行道）
                var bc = new Vector2(ci, cj) * P;
                // 大街区切成和城里尺度接近的小地块（同一个模块放大好几倍会层高巨大，远处的楼就像巨人）
                int g = m == 1 ? (rnd.NextDouble() < 0.5 ? 1 : 2) : m == 3 ? (rnd.NextDouble() < 0.5 ? 2 : 3) : (rnd.NextDouble() < 0.5 ? 3 : 4);   // 最远一圈看不清单栋，地块少一点省面数
                int gx = g, gz = m == 1 && g == 2 ? 1 : g;
                if (m == 1 && g == 2 && rnd.NextDouble() < 0.5) { gx = 1; gz = 2; }
                float gap = m == 1 ? 0.035f : 0.05f;
                float lw = (ext - gap * (gx - 1)) / gx, ld = (ext - gap * (gz - 1)) / gz;
                for (int a = 0; a < gx; a++)
                    for (int b = 0; b < gz; b++)
                    {
                        var lc = bc + new Vector2(-ext / 2 + lw / 2 + a * (lw + gap), -ext / 2 + ld / 2 + b * (ld + gap));
                        float rr = lc.magnitude;
                        // 目标高度（米）
                        float h;
                        // 12-10 用户：①我们就在市中心，远处不该整体比我们这儿高 ②但整座城都是市中心，要有高楼、不能一样高。
                        // → 高度不随距离变（远近同一个分布），楼和楼之间拉开：约 55% 矮 / 中层（0.2～0.5m）、30% 0.5～0.85m、
                        //   高楼 0.9～1.6m（比例随一张低频噪声在 5%～30% 之间起伏：有的片区高楼扎堆，有的稀，远近都有 → 天际线起伏，不是一堵墙）、
                        //   3% 地标 1.6～1.9m（只有它们楼冠打泛光）
                        float cl = Mathf.PerlinNoise(lc.x * 0.09f + seed * 0.37f, lc.y * 0.09f + 11.3f);
                        float pTall = Mathf.Lerp(prof.tall0, prof.tall1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.25f, 0.75f, cl)));   // 12-11 修：Mathf.SmoothStep 是插值不是阈值，原来只在 11%～24% 间起伏
                        double roll = rnd.NextDouble();
                        bool landmark = rr > 6 && roll < prof.land;
                        if (landmark) h = Rf(1.6f, 1.9f);
                        else if (roll < prof.land + pTall) h = Rf(0.9f, 1.6f);
                        else if (roll < prof.land + pTall + prof.midP) h = Rf(0.5f, 0.85f);
                        else h = Rf(0.2f, 0.5f);
                        h *= prof.hk;
                        var list = h < 0.45f ? Low : h < 0.85f ? Mid : Tall;
                        if (!byName.TryGetValue(list[rnd.Next(list.Length)], out var so)) continue;
                        // 正面朝玩家（四个正交方向里最朝向广场中心的那个）
                        var toC = -lc; Vector2 f2 = Mathf.Abs(toC.x) > Mathf.Abs(toC.y) ? new Vector2(Mathf.Sign(toC.x), 0) : new Vector2(0, Mathf.Sign(toC.y));
                        bool frontAlongF = f2.x == 0;
                        float fw = frontAlongF ? lw : ld, fd = frontAlongF ? ld : lw;   // 临街面宽、进深
                        float s = Mathf.Min(fw / Mathf.Max(so.W, so.bW), fd / Mathf.Max(so.D, so.bD)) * Rf(0.86f, 1f);
                        var fW = (R * f2.x + F * f2.y).normalized;
                        var pos = c + R * lc.x + F * lc.y;
                        House(so, pos, fW, s, h, m, rnd, eyeTop, c, landmark);
                        nB++;
                    }
            }

            var mesh = new Mesh { name = "vr_backdrop", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
            mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetColors(C); mesh.SetUVs(0, U0); mesh.SetUVs(1, U1); mesh.SetUVs(2, U2);
            mesh.SetTriangles(T0, 0); mesh.SetTriangles(T1, 1); mesh.RecalculateBounds();
            var go = new GameObject("Skyline"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { mat, cutMat };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;

            // 地面
            streetMat = new Material(Shader.Find("Monster/VrStreet")) { name = "VrStreet" };
            streetMat.SetTexture("_Ids", ids); streetMat.SetFloat("_IdsN", size); streetMat.SetFloat("_P", P); streetMat.SetFloat("_Road", road);
            streetMat.SetColor("_Fog", fog); streetMat.SetFloat("_FogFar", 42); streetMat.SetVector("_Org", c); streetMat.SetVector("_AxR", R); streetMat.SetVector("_AxF", F);
            {
                float G = 95; var gp = c + Vector3.down * 0.003f;
                var gm = new Mesh { name = "vr_ground" };
                gm.vertices = new[] { gp - R * G - F * G, gp + R * G - F * G, gp + R * G + F * G, gp - R * G + F * G };
                gm.triangles = new[] { 0, 2, 1, 0, 3, 2 }; gm.RecalculateBounds();
                var gg = new GameObject("Streets"); gg.transform.SetParent(root, false);
                gg.AddComponent<MeshFilter>().sharedMesh = gm;
                var gr = gg.AddComponent<MeshRenderer>(); gr.sharedMaterial = streetMat;
                gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; gr.receiveShadows = false;
            }
            // 12-11 用户：路上的车肉眼看得到的都要是真车 —— 同一张街区图铺车道，真车模型跑车流（VrTraffic）
            traffic = root.gameObject.AddComponent<VrTraffic>();
            traffic.Build(c, R, F, P, road, NN, owner, fog, 42, seed);
            // 12-11 串关：拆过的关留在身后地平线上（冒烟的废墟）
            if (VrLevels.On && VrLevels.Current > 0) VrRemnants.Build(root, c, R, F, VrLevels.Current, shore > 0);
            Debug.Log($"[怪兽][VR] 远景楼群 {nB} 栋（{blocks.Count} 个街区），{V.Count} 顶点 / {(T0.Count + T1.Count) / 3} 三角面（镂空 {T1.Count / 3}）");
        }

        // ───────── 一栋楼 ─────────
        // 模块坐标 (mx, my, mz)：正面朝模块 -Z。楼本地 = 模块转 180°（正面朝 +Z = 朝玩家 f）→ 世界 = pos + s·(-mx·r + my·up - mz·f)
        void House(StyleOut so, Vector3 pos, Vector3 f, float s, float h, int m, System.Random rnd, float eyeTop, Vector3 center, bool landmark)
        {
            var r = Vector3.Cross(Vector3.up, f);
            { float hMin = s * ((m >= 7 ? 0 : so.bH) + so.minMids * so.sH + so.cH); if (hMin > h * 1.2f) s *= Mathf.Max(0.6f, h * 1.2f / hMin); }   // 最矮也超高（大地块、大楼冠）：整栋缩小，地块里留空地
            Vector3 W(float mx, float my, float mz) => pos + s * (-mx * r + my * Vector3.up - mz * f);
            float seed = (float)rnd.NextDouble() * 97;
            int alb = so.alb[rnd.Next(so.alb.Count)];
            float tint = 0.88f + (float)rnd.NextDouble() * 0.2f;
            var col = new Color(tint, tint, tint * (0.96f + (float)rnd.NextDouble() * 0.08f), 1);
            bool far = m >= 7;
            float bH = far ? 0 : so.bH;
            // 12-10：原来只扣半个楼冠、奇数层再往上凑 → 实际平均比目标高 45%，城外一圈比城里高一截。现在扣整个楼冠、往下取，实际不超过目标
            int mids = Mathf.Max(so.minMids, Mathf.FloorToInt((h / s - bH - so.cH) / so.sH));
            mids = Mathf.Min(mids, 90);
            if (mids % 2 == 1 && mids > 2) mids--;   // 两层一节：取偶数，顶上那层不被截半
            float yc = bH + mids * so.sH;
            float cf = landmark ? 501 : 500;

            // 一个面：四个角（模块坐标，从外面看 左下 右下 右上 左上）
            // kind：0 正 / 背面（u 取 x，正视图）、1 侧面（u 取 -z，侧视图）、2 顶面（顶视图）
            void Face(Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, int kind, float v0, float vs, float t0, float t1, bool wrap, float fpt, float foff, bool cut)
            {
                var a = W(bl.x, bl.y, bl.z); var b = W(br.x, br.y, br.z); var cc = W(tr.x, tr.y, tr.z); var d = W(tl.x, tl.y, tl.z);
                var n = Vector3.Cross(cc - a, b - a).normalized;   // 从外面看顺时针 → 朝外
                if (kind < 2)
                {
                    var mid = (a + b + cc + d) * 0.25f; var to = center - mid; to.y = 0;
                    // 12-17 用户：走到边界旁边，边界外的楼也要完整，不能露出一块（原来按出生点剔背面墙，走到边上侧着看就看穿成空壳）。
                    //   现在按“屏障里任何一个能站的位置看得到就留”：墙面所在平面离出生点（朝外为负）不到 WalkR 的都留
                    var nf = n; nf.y = 0; if (Vector3.Dot(nf, to) < -WalkR * nf.magnitude - 0.05f) return;   // 整个可走范围都在墙背后
                }
                else if (a.y > eyeTop) return;   // 高过眼睛的顶面看不见
                float U(Vector3 p) => kind == 0 ? (p.x + 16) / 32 * 0.5f : kind == 1 ? 0.5f + (-p.z + 16) / 32 * 0.5f : (p.x + 16) / 32 * 0.25f;
                float Tv(Vector3 p, float t) => kind == 2 ? 0.75f + (p.z + 16) / 32 * 0.25f : t;
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(cc); V.Add(d);
                for (int k = 0; k < 4; k++) { N.Add(n); C.Add(col); U1.Add(new Vector4(wrap ? 1 : 0, alb, so.emi, seed)); U2.Add(new Vector2(fpt, foff)); }
                float kv0 = kind == 2 ? 0 : v0, kvs = kind == 2 ? 1 : vs;
                U0.Add(new Vector4(U(bl), Tv(bl, t0), kv0, kvs)); U0.Add(new Vector4(U(br), Tv(br, t0), kv0, kvs));
                U0.Add(new Vector4(U(tr), Tv(tr, t1), kv0, kvs)); U0.Add(new Vector4(U(tl), Tv(tl, t1), kv0, kvs));
                var T = cut ? T1 : T0;
                T.Add(i); T.Add(i + 2); T.Add(i + 1); T.Add(i); T.Add(i + 3); T.Add(i + 2);
            }
            // 竖直盒子的四面 + 可选顶面（y0 处 t0、y1 处 t1）
            void Box(float x0, float x1, float z0, float z1, float y0, float y1, float v0, float vs, float t0, float t1, bool wrap, float fpt, float foff, bool cut, bool top)
            {
                Face(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), 0, v0, vs, t0, t1, wrap, fpt, foff, cut);   // 正面 -Z
                Face(new(x1, y0, z1), new(x0, y0, z1), new(x0, y1, z1), new(x1, y1, z1), 0, v0, vs, t0, t1, wrap, fpt, foff, cut);   // 背面 +Z
                Face(new(x0, y0, z1), new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), 1, v0, vs, t0, t1, wrap, fpt, foff, cut);   // -X
                Face(new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), 1, v0, vs, t0, t1, wrap, fpt, foff, cut);   // +X
                if (top) Face(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), 2, 0, 1, 0, 0, false, 0, 500, false);
            }
            // 底座（远圈不要）
            if (!far)
                Box(so.bcx - so.bW / 2, so.bcx + so.bW / 2, so.bcz - so.bD / 2, so.bcz + so.bD / 2, 0, bH, 0.125f, 0.125f, 0, bH / 8, false, 0, -1, false, false);
            // 标准层：两层一节往上重复（t = 节数）
            float abVs = 2 * so.sH / 8 * 0.125f;
            Box(so.cx - so.W / 2, so.cx + so.W / 2, so.cz - so.D / 2, so.cz + so.D / 2, bH, yc, 0, abVs, 0, mids / 2f, true, 2, 0, false, true);
            // 楼顶：近处用完整外壳，远处一个镂空盒子
            var hl = so.hull;
            if (m == 1 && (pos - center).magnitude < 7)
            {
                for (int q = 0; q + 4 < hl.tops.Count; q += 5)
                {
                    float x0 = hl.tops[q], z0 = hl.tops[q + 1], x1 = hl.tops[q + 2], z1 = hl.tops[q + 3], y = yc + hl.tops[q + 4];
                    Face(new(x0, y, z0), new(x1, y, z0), new(x1, y, z1), new(x0, y, z1), 2, 0, 1, 0, 0, false, 0, 500, false);
                }
                for (int q = 0; q + 6 < hl.sides.Count; q += 7)
                {
                    int axis = (int)hl.sides[q], sg = (int)hl.sides[q + 1];
                    float co = hl.sides[q + 2], a0 = hl.sides[q + 3], a1 = hl.sides[q + 4], lo = hl.sides[q + 5], hi = hl.sides[q + 6];
                    float y0 = yc + lo, y1 = yc + hi, t0 = lo / 32, t1 = hi / 32;
                    if (axis == 0)
                    {
                        if (sg > 0) Face(new(co, y0, a0), new(co, y0, a1), new(co, y1, a1), new(co, y1, a0), 1, 0.25f, 0.5f, t0, t1, false, 0, cf, true);
                        else Face(new(co, y0, a1), new(co, y0, a0), new(co, y1, a0), new(co, y1, a1), 1, 0.25f, 0.5f, t0, t1, false, 0, cf, true);
                    }
                    else
                    {
                        if (sg > 0) Face(new(a1, y0, co), new(a0, y0, co), new(a0, y1, co), new(a1, y1, co), 0, 0.25f, 0.5f, t0, t1, false, 0, cf, true);
                        else Face(new(a0, y0, co), new(a1, y0, co), new(a1, y1, co), new(a0, y1, co), 0, 0.25f, 0.5f, t0, t1, false, 0, cf, true);
                    }
                }
            }
            else
            {
                float x0 = 99, x1 = -99, z0 = 99, z1 = -99, hm = 0;
                for (int q = 0; q + 4 < hl.tops.Count; q += 5)
                { x0 = Mathf.Min(x0, hl.tops[q]); z0 = Mathf.Min(z0, hl.tops[q + 1]); x1 = Mathf.Max(x1, hl.tops[q + 2]); z1 = Mathf.Max(z1, hl.tops[q + 3]); hm = Mathf.Max(hm, hl.tops[q + 4]); }
                if (hm > 0) Box(x0, x1, z0, z1, yc, yc + hm, 0.25f, 0.5f, 0, hm / 32, false, 0, cf, true, true);
            }
            // 航空障碍灯：高过 2.5 米的楼约三成，楼顶外壳最高处放一盏（朝玩家的小方片，进镂空那组以便丢掉方角）
            float topY = yc + so.cH;
            if (topY * s > 2.5f && rnd.NextDouble() < 0.35)
            {
                float hx = 0, hz = 0, best = -1; var hl2 = so.hull;
                for (int q = 0; q + 4 < hl2.tops.Count; q += 5) if (hl2.tops[q + 4] > best) { best = hl2.tops[q + 4]; hx = (hl2.tops[q] + hl2.tops[q + 2]) / 2; hz = (hl2.tops[q + 1] + hl2.tops[q + 3]) / 2; }
                var p0 = W(hx, yc + Mathf.Max(best, 0) + 0.6f, hz);
                var toP = center + Vector3.up * 0.95f - p0; toP.y = 0; toP.Normalize();
                var rr = Vector3.Cross(toP, Vector3.up); float bs = Mathf.Clamp(0.0022f * (p0 - center).magnitude, 0.012f, 0.12f);   // 一两个像素大的红点 + 一圈小光晕
                int i = V.Count;
                V.Add(p0 - rr * bs - Vector3.up * bs); V.Add(p0 + rr * bs - Vector3.up * bs); V.Add(p0 + rr * bs + Vector3.up * bs); V.Add(p0 - rr * bs + Vector3.up * bs);
                for (int k = 0; k < 4; k++) { N.Add(toP); C.Add(Color.white); U1.Add(new Vector4(2, alb, so.emi, seed)); U2.Add(Vector2.zero); }
                U0.Add(new Vector4(0, 0, 0, 0)); U0.Add(new Vector4(1, 0, 0, 0)); U0.Add(new Vector4(1, 1, 0, 0)); U0.Add(new Vector4(0, 1, 0, 0));
                T1.Add(i); T1.Add(i + 2); T1.Add(i + 1); T1.Add(i); T1.Add(i + 3); T1.Add(i + 2);
            }
            // 竖招牌：贴在正面，从 bladeY0 往上，顶到楼顶层下面；按贴图比例，不拉伸
            if (so.blade)
            {
                float y1 = Mathf.Min(so.bladeY1, yc - 0.15f), bw = so.bladeW, nhh = bw / so.bladeAsp;
                float y0 = Mathf.Max(so.bladeY0, y1 - nhh);
                if (y1 - y0 < nhh) bw = (y1 - y0) * so.bladeAsp;
                if (y1 - y0 > 1)
                {
                    float xa = so.bladeX - bw / 2, xb = so.bladeX + bw / 2, z = so.bladeZ;
                    var a = W(xa, y0, z); var b = W(xb, y0, z); var cc = W(xb, y1, z); var d = W(xa, y1, z);
                    var n = Vector3.Cross(cc - a, b - a).normalized;
                    var to = center - (a + cc) * 0.5f; to.y = 0;
                    if (Vector3.Dot(n, to.normalized) > -0.2f)
                    {
                        int i = V.Count; V.Add(a); V.Add(b); V.Add(cc); V.Add(d);
                        for (int k = 0; k < 4; k++) { N.Add(n); C.Add(Color.white); U1.Add(new Vector4(0, alb, so.emi, seed)); U2.Add(new Vector2(0, 700)); }
                        // 招牌横向 su、竖向 sv → 图集 (0.25 + sv·0.75, 0.75 + (1 - su)·0.25)
                        U0.Add(new Vector4(0.25f, 1.0f, 0, 1)); U0.Add(new Vector4(0.25f, 0.75f, 0, 1));
                        U0.Add(new Vector4(1.0f, 0.75f, 0, 1)); U0.Add(new Vector4(1.0f, 1.0f, 0, 1));
                        T0.Add(i); T0.Add(i + 2); T0.Add(i + 1); T0.Add(i); T0.Add(i + 3); T0.Add(i + 2);
                    }
                }
            }
        }

        /// <summary>亮灯波（进场用）：lit = 整体亮灯程度，radius = 灯已经亮到离玩家多近（米）</summary>
        public void SetLights(float lit, float radius)
        {
            foreach (var m in new[] { mat, cutMat, streetMat, traffic ? traffic.mat : null }) if (m) { m.SetFloat("_Lit", lit); m.SetFloat("_LitR", radius); }
        }

        void OnDestroy() { if (root) Destroy(root.gameObject); if (mat) Destroy(mat); if (cutMat) Destroy(cutMat); if (streetMat) Destroy(streetMat); if (ids) Destroy(ids); }
    }
}
