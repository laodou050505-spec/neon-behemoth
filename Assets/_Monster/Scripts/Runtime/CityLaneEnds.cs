// 12-13 用户：车开到路尽头不许缩小消失 —— 每个断头口放一个带顶的实物，车在它里面出现 / 消失（玩家从上往下看，必须有顶）。
// 六种轮换（相邻的不重样，下穿隧道口不超过四分之一，“别让路看起来全是隧道”）：
//   0 下穿隧道口  1 立体车库  2 洗车隧道  3 带顶施工围挡  4 货运闸口  5 商场车库入口
// 放法：断头那一格不是路口 → 盖在最后这段路上（向内）；断头那一格就是路口（横向还有路）→ 放到断头外侧的空地上（向外），车道往外接进去。
// 车道的出现 / 消失区（缩放 0.04）整个落在遮挡物里面：见 BuildTraffic 里的 CapLane。
using System.Collections.Generic;
using UnityEngine;

namespace Monster
{
    public partial class CityBuilder
    {
        class LaneCap
        {
            public bool alongA;   // 路沿 a 方向走（b = c 常数）
            public float c, r;    // 路中线、断头所在的格子边
            public int side;      // +1：断头在 +方向那头（车往 +方向开出去）；-1：在 -方向那头
            public bool outward;  // 放在断头外侧的空地上
            public int kind;
            public Vector2 at;    // 遮挡物中心（分区坐标 a, b）
        }
        const float CapD = 0.11f, CapW = 0.106f;   // 遮挡物进深（顺着路）/ 宽（盖住整条路，两条车道 ±2.5cm + 车半宽）
        readonly Dictionary<Zone, List<LaneCap>> laneCaps = new();
        /// <summary>12-17 全可破坏：每个断头遮挡物的世界中心、顺路方向、半宽 / 半进深、造型号（SceneryBreak 按它切网格、登记成可拆件）</summary>
        public List<(Zone z, int i, Vector3 c, Vector3 along, float hw, float hd, int kind)> CapsWorld()
        {
            var l = new List<(Zone, int, Vector3, Vector3, float, float, int)>();
            foreach (var kv in laneCaps) for (int i = 0; i < kv.Value.Count; i++)
            {
                var cap = kv.Value[i];
                l.Add((kv.Key, i, kv.Key.Point(cap.at.x, cap.at.y), cap.alongA ? kv.Key.u : kv.Key.v, CapW * 0.5f, CapD * 0.5f, cap.kind));
            }
            return l;
        }

        static List<float> RoadCross(Zone z, bool alongA, System.Func<Zone, float, bool, bool> ok)
        {
            var l = new List<float>(); float C = CityConst.Cell;
            int n = alongA ? z.Cols : z.Rows;
            for (int g = 0; g < n; g += CityConst.RoadEvery) { float x = (g + 0.5f) * C; if (ok(z, x, alongA)) l.Add(x); }
            return l;
        }
        // 一条路上连续有地的几段（断开的地方车道到头）
        static List<(float s0, float s1)> RoadRuns(Zone z, bool alongA, float c, float len)
        {
            float C = CityConst.Cell;
            var r = new List<(float, float)>(); int n = Mathf.FloorToInt(len / C + 1e-4f), g = Mathf.FloorToInt(c / C); int st = -1;
            for (int i = 0; i <= n; i++)
            {
                bool ok = i < n && (alongA ? z.CellLand(i, g) : z.CellLand(g, i));
                if (ok && st < 0) st = i;
                if (!ok && st >= 0) { if ((i - st) * C > 0.25f) r.Add((st * C, i * C)); st = -1; }
            }
            return r;
        }

        /// <summary>规划所有断头口的遮挡物（在摆路边道具之前：占地加进 solids，路灯 / 树会自己避开），并把它们盖出来</summary>
        void PlanLaneEnds()
        {
            foreach (var z in city.zones)
            {
                var list = laneCaps[z] = new List<LaneCap>();
                if (z.kind == ZoneKind.Cabinet) continue;
                float C = CityConst.Cell, bMax = z.harbor ? z.WaterB - 0.09f : z.h;
                if (bMax <= 0.1f) continue;
                var crossA = RoadCross(z, true, LaneOK); var crossB = RoadCross(z, false, LaneOK);
                bool vr = Monster.VrLevels.On;
                void Ends(bool alongA, float c, float len, float full)
                {
                    foreach (var (r0, r1) in RoadRuns(z, alongA, c, alongA ? z.w : bMax))
                        foreach (var (r, side) in new[] { (r0, -1), (Mathf.Min(r1, len), 1) })
                        {
                            // VR：城区外沿的断头接着城外的远景车流（VrTraffic 交接），不用盖
                            if (vr && (r <= 1e-4f || r >= full - 1e-4f)) continue;
                            // 断头那一格是不是路口（横向还有路）
                            int iEnd = side > 0 ? Mathf.RoundToInt(r / C) - 1 : Mathf.RoundToInt(r / C);
                            // 横向那条路有车流才算（城区最外一圈是不跑车、边上淡出的环路，盖住没关系；向外放会悬到桌边 / 岩石外）
                            float xc = (iEnd + 0.5f) * C; bool outward = iEnd % CityConst.RoadEvery == 0 && (alongA ? crossA : crossB).Exists(x => Mathf.Abs(x - xc) < 1e-3f);
                            float mid = outward ? r + side * CapD * 0.5f : r - side * CapD * 0.5f;
                            var cap = new LaneCap { alongA = alongA, c = c, r = r, side = side, outward = outward, at = alongA ? new Vector2(mid, c) : new Vector2(c, mid) };
                            list.Add(cap);
                        }
                }
                foreach (var b in crossB) Ends(true, b, z.w, z.w);
                foreach (var a in crossA) Ends(false, a, bMax, z.h);
                // 选造型：相邻（40cm 内）的不重样，下穿隧道口不超过四分之一，其余按用得少的优先
                var used = new int[6]; int total = list.Count;
                var rng = new Rng((uint)(z.w * 733 + z.h * 191) + 41);
                for (int ci = 0; ci < list.Count; ci++)
                {
                    var cap = list[ci]; var ban = new HashSet<int>();
                    for (int oi = 0; oi < ci; oi++) if ((list[oi].at - cap.at).sqrMagnitude < 0.4f * 0.4f) ban.Add(list[oi].kind);   // 前面已经定了的邻居
                    if (used[0] + 1 > Mathf.Max(1, total / 4)) ban.Add(0);
                    int best = -1; float bs = float.MaxValue;
                    for (int k = 0; k < 6; k++) { if (ban.Contains(k)) continue; float s = used[k] + rng.Range(0f, 0.9f); if (s < bs) { bs = s; best = k; } }
                    if (best < 0) best = 1 + rng.Int(0, 4);
                    cap.kind = best; used[best]++;
                    // 占地（分区坐标），路边道具避开
                    float w = cap.alongA ? CapD : CapW + 0.02f, h = cap.alongA ? CapW + 0.02f : CapD;
                    solids[z].Add(new Rect(cap.at.x - w / 2, cap.at.y - h / 2, w, h));
                }
                if (list.Count == 0) continue;
                var root = ZoneRoot(z, "LaneEnds");
                // 12-17 全可破坏：每个遮挡物单独一个 Cap{i} 节点、单独合并（原来全城的遮挡物按材质合成几个大网格，拆不开）
                for (int ci = 0; ci < list.Count; ci++)
                {
                    var cap = list[ci];
                    var holder = new GameObject("Cap" + ci).transform; holder.SetParent(root, false);
                    BuildCap(holder, z, cap, new Rng((uint)(cap.at.x * 9173 + cap.at.y * 3917) + 7));
                    if (!AuditMode) CombineStatic(holder);
                }
                Debug.Log($"[怪兽][生成] {z.id} 断头遮挡 {list.Count} 个：下穿 {used[0]} 车库 {used[1]} 洗车 {used[2]} 施工 {used[3]} 货运 {used[4]} 商场 {used[5]}");
            }
        }

        /// <summary>路边道具（路灯、树、长椅……有的没走 solids 检查）落在遮挡物占地里的删掉：不能从屋顶长出来</summary>
        void ClearCapProps(Zone z, Transform props)
        {
            if (!laneCaps.TryGetValue(z, out var list) || list.Count == 0) return;
            var kill = new List<GameObject>();
            foreach (Transform ch in props)
            {
                var rs = ch.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
                var bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds);
                var a = AB(z, bb.min); var b = AB(z, bb.max);
                var pr = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                foreach (var cap in list)
                {
                    float w = cap.alongA ? CapD : CapW + 0.01f, h = cap.alongA ? CapW + 0.01f : CapD;
                    if (pr.Overlaps(new Rect(cap.at.x - w / 2, cap.at.y - h / 2, w, h))) { kill.Add(ch.gameObject); break; }
                }
            }
            foreach (var g in kill) { g.SetActive(false); if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g); }   // 先关掉：同一帧后面合并道具时跳过它
        }
        /// <summary>车道起止落在遮挡物里：lane 坐标 s 量自车道起点；dir = ±1（沿轴正 / 反向开）</summary>
        void CapLane(Zone z, Traffic.Lane L, bool alongA, float roadC, int dir, float len)
        {
            if (!laneCaps.TryGetValue(z, out var list)) return;
            foreach (var cap in list)
            {
                if (cap.alongA != alongA || Mathf.Abs(cap.c - roadC) > 1e-3f) continue;
                float bs = dir > 0 ? cap.r : len - cap.r;   // 断头在这条车道上的坐标
                bool start = cap.side == -dir;             // 断头在车道起点那头（车从这里出来）
                if (start && Mathf.Abs(bs - (L.s0 - 0.06f)) > 0.002f) continue;
                if (!start && Mathf.Abs(bs - (L.s1 + 0.06f)) > 0.002f) continue;
                // 向内：出现区在断头往里 1.5～5.5cm；向外：在断头外 9.5～5.5cm —— 车长到满尺寸时整个还在遮挡物里（公交长 10cm）
                if (start) L.s0 = cap.outward ? bs - CapD + 0.015f : bs + 0.015f;
                else L.s1 = cap.outward ? bs + CapD - 0.015f : bs - 0.015f;
            }
        }

        // ───────── 六种遮挡物 ─────────
        // 局部坐标：原点在洞口（车进出的那一面）中间的路面上，+z 朝路（车从这里开出来），整个东西在 z ∈ [-CapD, 0]，x 左右
        // 12-15 用户：所有楼都要和城里的楼同一种风格 → 车库 / 洗车房 / 货运仓库 / 商场入口这些“楼”的墙、楼板、屋面、玻璃改用城里模块楼的图集和材质
        //   （AtlasCube：和 CityMeshes.Box 同形的单位方块，每个面按实际尺寸在图集对应区域里取一块，不拉伸；玻璃面 uv2 带随机号，夜里随机亮）
        static readonly Dictionary<string, (Rect r, Vector2 span)> AtlasRegion = new()
        {
            ["wall"] = (new Rect(0f, 0.5f, 0.5f, 0.5f), new Vector2(6f, 4f)), ["glass"] = (new Rect(0.5f, 0.5f, 0.5f, 0.5f), new Vector2(3.4f, 3.6f)),
            ["frame"] = (new Rect(0f, 0.4f, 0.25f, 0.1f), new Vector2(1f, 1f)), ["slab"] = (new Rect(0.25f, 0.4f, 0.25f, 0.1f), new Vector2(4f, 0.5f)),
            ["roof"] = (new Rect(0.5f, 0.25f, 0.25f, 0.25f), new Vector2(8f, 8f)), ["rail"] = (new Rect(0.75f, 0.25f, 0.25f, 0.25f), new Vector2(3f, 3f)),
            ["base"] = (new Rect(0f, 0f, 0.5f, 0.4f), new Vector2(8f, 5f)), ["metal"] = (new Rect(0.5f, 0f, 0.25f, 0.25f), new Vector2(2f, 2f)),
        };
        const float RealM = 0.0045f;   // 城区单位里 1 真实米（城里模块楼的实际缩放）
        readonly Dictionary<string, Mesh> atlasCubes = new();
        Mesh AtlasCube(string region, Vector3 size)
        {
            string key = $"{region}_{size.x:F4}_{size.y:F4}_{size.z:F4}";
            if (atlasCubes.TryGetValue(key, out var m) && m) return m;
            var (R, span) = AtlasRegion[region]; bool gl = region == "glass";
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var tris = new List<int>();
            int fi = 0;
            void Face(Vector3 n, Vector3 right, Vector3 up, float du, float dv)
            {
                int i = vs.Count; var c = n * 0.5f + Vector3.up * 0.5f;
                vs.Add(c - right * 0.5f - up * 0.5f); vs.Add(c + right * 0.5f - up * 0.5f); vs.Add(c + right * 0.5f + up * 0.5f); vs.Add(c - right * 0.5f + up * 0.5f);
                for (int k = 0; k < 4; k++) ns.Add(n);
                // 小面按真实尺寸取区域里的一块（偏移随面变），大面整块铺满
                float fu = Mathf.Min(1, du / RealM / span.x), fv = Mathf.Min(1, dv / RealM / span.y);
                float h1 = Mathf.Abs(Mathf.Sin(fi * 12.9898f + size.x * 78.233f + size.z * 37.719f) * 43758.5453f) % 1f, h2 = Mathf.Abs(Mathf.Sin(fi * 39.346f + size.y * 11.135f) * 24634.6345f) % 1f;
                var u0 = new Vector2(R.x + h1 * (1 - fu) * R.width, R.y + h2 * (1 - fv) * R.height); var u1 = u0 + new Vector2(fu * R.width, fv * R.height);
                uv.Add(u0); uv.Add(new Vector2(u1.x, u0.y)); uv.Add(u1); uv.Add(new Vector2(u0.x, u1.y));
                float id = gl && Mathf.Abs(n.y) < 0.5f ? h1 : 2;
                for (int k = 0; k < 4; k++) uv2.Add(new Vector2(id, 0));
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 }); fi++;
            }
            Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
            Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
            Face(Vector3.down, Vector3.right, Vector3.back, size.x, size.z);
            m = new Mesh { name = "acube_" + key };
            m.SetVertices(vs); m.SetNormals(ns); m.SetUVs(0, uv); m.SetUVs(1, uv2); m.SetTriangles(tris, 0);
            CityMeshes.BakeSmoothNormals(m); m.RecalculateBounds();
            atlasCubes[key] = m;
            return m;
        }

        /// <summary>任意单位网格（楔形屋顶等）按面朝向重映射到图集区域：按 size 缩放后的真实尺寸取块，同朝向的面共用一套投影（不出缝）</summary>
        Mesh AtlasRemap(Mesh src, string region, Vector3 size)
        {
            string key = $"{src.name}_{region}_{size.x:F4}_{size.y:F4}_{size.z:F4}";
            if (atlasCubes.TryGetValue(key, out var m) && m) return m;
            var (R, span) = AtlasRegion[region];
            var sv = src.vertices; var st = src.triangles;
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var pr = new List<Vector2>(); var tris = new List<int>(); var grp = new List<int>();
            var keys = new List<Vector3Int>();
            for (int i = 0; i < st.Length; i += 3)
            {
                Vector3 a = sv[st[i]], b = sv[st[i + 1]], c = sv[st[i + 2]];
                Vector3 A = Vector3.Scale(a, size), B = Vector3.Scale(b, size), C = Vector3.Scale(c, size);
                var n = Vector3.Cross(B - A, C - A); if (n.sqrMagnitude < 1e-14f) continue; n.Normalize();
                Vector3 ax, ay;
                if (Mathf.Abs(n.y) > 0.7f) { ax = Vector3.right; ay = Vector3.forward; } else { ax = new Vector3(-n.z, 0, n.x).normalized; ay = Vector3.up; }
                var k = Vector3Int.RoundToInt(n * 20); int g = keys.IndexOf(k); if (g < 0) { keys.Add(k); g = keys.Count - 1; }
                foreach (var (p0, q) in new[] { (a, A), (b, B), (c, C) }) { vs.Add(p0); ns.Add(n); pr.Add(new Vector2(Vector3.Dot(q, ax), Vector3.Dot(q, ay))); grp.Add(g); tris.Add(vs.Count - 1); }
            }
            var mn = new Vector2[keys.Count]; var mx = new Vector2[keys.Count];
            for (int g = 0; g < keys.Count; g++) { mn[g] = Vector2.one * 1e9f; mx[g] = -Vector2.one * 1e9f; }
            for (int i = 0; i < pr.Count; i++) { mn[grp[i]] = Vector2.Min(mn[grp[i]], pr[i]); mx[grp[i]] = Vector2.Max(mx[grp[i]], pr[i]); }
            var uv = new List<Vector2>(); var uv2 = new List<Vector2>();
            for (int i = 0; i < pr.Count; i++)
            {
                var d = Vector2.Max(mx[grp[i]] - mn[grp[i]], Vector2.one * 1e-6f);
                float fu = Mathf.Min(1, d.x / RealM / span.x), fv = Mathf.Min(1, d.y / RealM / span.y);
                var t = (pr[i] - mn[grp[i]]) / d;
                uv.Add(new Vector2(R.x + t.x * fu * R.width, R.y + t.y * fv * R.height)); uv2.Add(new Vector2(2, 0));
            }
            m = new Mesh { name = "aremap_" + key };
            m.SetVertices(vs); m.SetNormals(ns); m.SetUVs(0, uv); m.SetUVs(1, uv2); m.SetTriangles(tris, 0);
            CityMeshes.BakeSmoothNormals(m); m.RecalculateBounds();
            atlasCubes[key] = m;
            return m;
        }

        void BuildCap(Transform root, Zone z, LaneCap cap, Rng rng)
        {
            var axis = cap.alongA ? z.u : z.v; var inDir = -cap.side * axis;   // 朝路里面
            var E = cap.alongA ? z.Point(cap.r, cap.c) : z.Point(cap.c, cap.r);
            var mouth = cap.outward ? E : E + inDir * CapD;
            var t = new GameObject("LaneEnd_" + new[] { "Underpass", "Garage", "CarWash", "Hoarding", "Freight", "MallRamp" }[cap.kind]).transform;
            t.SetParent(root, false); t.SetPositionAndRotation(mouth + Vector3.up * 0.0004f, Quaternion.LookRotation(inDir, Vector3.up));
            float W = cap.outward ? CapW + 0.014f : CapW;
            var dark = PM("#15111c", 0.0008f);
            void B(Material m, float x, float y, float zz, float sx, float sy, float sz, string n = "p", Quaternion? rot = null) => Part(t, CityMeshes.Box(), m, new Vector3(x, y, zz), new Vector3(sx, sy, sz), n, rot);
            // 图集方块：st = 借哪一型城里楼的图集（墙色跟那型楼一样），region = 图集区域
            void BA(Style st, string region, float x, float y, float zz, float sx, float sy, float sz, string n = "p")
            { var mm = ModuleMat(st); if (mm) Part(t, AtlasCube(region, new Vector3(sx, sy, sz)), mm, new Vector3(x, y, zz), new Vector3(sx, sy, sz), n); else B(PM("#8b8794"), x, y, zz, sx, sy, sz, n); }
            void Cyl(Material m, float x, float y, float zz, float d, float h, string n = "c", Quaternion? rot = null) => Part(t, CityMeshes.Cylinder(12), m, new Vector3(x, y, zz), new Vector3(d, h, d), n, rot);
            void Ball(Material m, float x, float y, float zz, float d, string n = "s") => Part(t, CityMeshes.Sphere(8, 5), m, new Vector3(x, y, zz), new Vector3(d, d, d), n);
            // 洞里黑着：里墙 + 顶棚底面 + 地面压暗（往里看是深的，看不到车缩小）
            void Inside(float h, float wIn)
            {
                B(dark, 0, 0, -CapD + 0.006f, wIn, h, 0.004f, "InBack");
                B(dark, 0, h - 0.002f, -CapD * 0.5f, wIn, 0.002f, CapD - 0.004f, "InCeil");
                B(PM("#221d2b", 0.0006f), 0, 0.0006f, -CapD * 0.55f, wIn, 0.0008f, CapD * 0.85f, "InFloor");
            }
            switch (cap.kind)
            {
                case 0:   // ── 下穿隧道口：混凝土洞门 + 顶上覆土种绿化，洞里两排隧道灯，路面往下暗下去
                {
                    var con = PM("#8f8a96", 0.0012f); var conD = PM("#6f6a78", 0.001f);
                    float H = 0.036f, top = H + 0.012f;
                    Inside(H, W - 0.02f);
                    B(PM("#0c0a12", 0.0004f), 0, 0.0009f, -CapD * 0.62f, W - 0.022f, 0.0008f, CapD * 0.7f, "Ramp");   // 坡道往下：里面更黑
                    B(con, -W / 2 + 0.006f, 0, -CapD / 2, 0.012f, H, CapD, "WallL"); B(con, W / 2 - 0.006f, 0, -CapD / 2, 0.012f, H, CapD, "WallR");
                    B(con, 0, H, -CapD / 2, W, 0.010f, CapD, "Roof");
                    B(conD, 0, H - 0.004f, 0.002f, W + 0.004f, 0.016f, 0.008f, "Lintel");                       // 洞门横梁（略凸出）
                    B(CityMaterials.Glow("#ffb43a", 1.8f), 0, H + 0.003f, 0.0065f, W * 0.7f, 0.0025f, 0.001f, "PortalStrip");
                    B(conD, -W / 2 + 0.004f, 0, 0.002f, 0.010f, H + 0.012f, 0.008f, "PierL"); B(conD, W / 2 - 0.004f, 0, 0.002f, 0.010f, H + 0.012f, 0.008f, "PierR");
                    B(PM("#4f9d55", 0.001f), 0, top - 0.002f, -CapD / 2 - 0.002f, W - 0.006f, 0.005f, CapD - 0.01f, "Turf");
                    for (int i = 0; i < 4; i++) { float x = rng.Range(-W * 0.35f, W * 0.35f), zz = -CapD * rng.Range(0.25f, 0.8f); Ball(PM(i % 2 == 0 ? "#3f8a4a" : "#5aa85e", 0.001f), x, top + 0.002f, zz, rng.Range(0.012f, 0.02f), "Shrub"); }
                    for (int i = 0; i < 3; i++) foreach (float x in new[] { -0.024f, 0.024f }) B(CityMaterials.Glow("#ffd27a", 1.6f), x, H - 0.0035f, -0.008f - i * 0.022f, 0.006f, 0.0012f, 0.0025f, "TunnelLamp");
                    if (cap.outward) foreach (int s in new[] { -1, 1 }) B(con, s * (W / 2 + 0.012f), 0, 0.006f, 0.006f, H * 0.7f, 0.03f, "Wing", Quaternion.Euler(0, s * 28f, 0));   // 翼墙
                    break;
                }
                case 1:   // ── 立体车库：三层开敞楼板 + 柱子 + 白色栏板，层里亮灯，屋顶蓝底白 P 牌，入口起落杆
                {
                    var col = PM("#a7a3ad", 0.001f); var slab = PM("#8b8794", 0.001f); var band = PM("#e9e6df", 0.001f); var blue = PM("#2a62c9", 0.001f);
                    float lv = 0.031f, H = lv * 3;
                    Inside(lv, W - 0.012f);
                    B(dark, 0, lv + 0.002f, -CapD / 2, W - 0.014f, H - lv - 0.004f, CapD - 0.014f, "Core");   // 上两层里面是暗的
                    for (int k = 1; k <= 3; k++)
                    {
                        float y = lv * k;
                        BA(Style.Garage, "slab", 0, y - 0.003f, -CapD / 2, W, 0.004f, CapD, "Deck");
                        BA(Style.Garage, "frame", 0, y + 0.001f, 0.0005f, W, 0.007f, 0.003f, "BandF"); BA(Style.Garage, "frame", 0, y + 0.001f, -CapD + 0.0015f, W, 0.007f, 0.003f, "BandB");
                        foreach (int s in new[] { -1, 1 }) BA(Style.Garage, "frame", s * (W / 2 - 0.0015f), y + 0.001f, -CapD / 2, 0.003f, 0.007f, CapD, "BandS");
                        if (k < 3) B(CityMaterials.Glow("#fff1d0", 1.3f), 0, y - 0.0042f, -0.006f, W * 0.75f, 0.0012f, 0.0024f, "DeckLight");
                    }
                    foreach (int s in new[] { -1, 1 }) foreach (float zz in new[] { -0.003f, -CapD / 2, -CapD + 0.003f }) BA(Style.Garage, "wall", s * (W / 2 - 0.003f), 0, zz, 0.005f, H, 0.005f, "Column");
                    // P 牌：蓝底 + 发光白字（竖 + 上 / 中横 + 右竖）
                    float px = -W / 2 + 0.016f, py = H + 0.004f, pz = -0.006f;
                    B(col, px, H, pz - 0.002f, 0.003f, 0.006f, 0.003f, "SignPost");
                    B(blue, px, py, pz, 0.026f, 0.030f, 0.003f, "PBoard");
                    var pw = CityMaterials.Glow("#ffffff", 1.5f);
                    B(pw, px - 0.006f, py + 0.005f, pz + 0.0018f, 0.0036f, 0.020f, 0.0008f, "P1");
                    B(pw, px, py + 0.0225f, pz + 0.0018f, 0.012f, 0.0034f, 0.0008f, "P2"); B(pw, px, py + 0.0145f, pz + 0.0018f, 0.012f, 0.0034f, 0.0008f, "P3");
                    B(pw, px + 0.0055f, py + 0.0145f, pz + 0.0018f, 0.0034f, 0.0114f, 0.0008f, "P4");
                    // 入口起落杆（抬着）+ 取票机
                    B(PM("#3b3744", 0.001f), W / 2 - 0.012f, 0, 0.004f, 0.005f, 0.012f, 0.005f, "TicketPost");
                    for (int i = 0; i < 4; i++) B(PM(i % 2 == 0 ? "#e8e2d8" : "#d63a2f", 0.0008f), W / 2 - 0.016f - Mathf.Cos(70 * Mathf.Deg2Rad) * (0.005f + i * 0.009f), 0.011f + Mathf.Sin(70 * Mathf.Deg2Rad) * (0.005f + i * 0.009f) - 0.0045f, 0.004f, 0.0022f, 0.009f, 0.0022f, "Boom", Quaternion.Euler(0, 0, 20f));
                    break;
                }
                case 2:   // ── 洗车隧道：白色板房 + 青色屋顶，门头三色霓虹条，洞口两侧立刷 + 顶刷，屋顶泡沫和水滴灯牌
                {
                    var wall = PM("#e6ebf0", 0.001f); var roof = PM("#2fb3d6", 0.0012f); var fas = PM("#1d5f8f", 0.001f);
                    float H = 0.036f;
                    Inside(H, W - 0.014f);
                    BA(Style.Shop, "wall", -W / 2 + 0.004f, 0, -CapD / 2, 0.008f, H, CapD, "WallL"); BA(Style.Shop, "wall", W / 2 - 0.004f, 0, -CapD / 2, 0.008f, H, CapD, "WallR");
                    BA(Style.Shop, "roof", 0, H, -CapD / 2, W + 0.004f, 0.007f, CapD + 0.004f, "Roof");
                    BA(Style.Shop, "metal", 0, H - 0.006f, 0.002f, W + 0.006f, 0.016f, 0.004f, "Fascia");
                    string[] nc = { "#ff4fa3", "#38e8ff", "#f4f7ff" };
                    for (int i = 0; i < 3; i++) B(CityMaterials.Glow(nc[i], 1.7f), 0, H - 0.003f + i * 0.004f, 0.0043f, W * 0.86f, 0.0018f, 0.0008f, "Neon");
                    foreach (int s in new[] { -1, 1 }) for (int k = 0; k < 4; k++) BA(Style.Shop, "glass", s * (W / 2 + 0.0002f), 0.014f, -0.016f - k * 0.024f, 0.0008f, 0.008f, 0.014f, "Window");
                    Cyl(PM("#ff4fa3", 0.0008f), -0.035f, 0.002f, -0.02f, 0.016f, 0.028f, "BrushL"); Cyl(PM("#3c7dff", 0.0008f), 0.035f, 0.002f, -0.02f, 0.016f, 0.028f, "BrushR");
                    Cyl(PM("#ffd23f", 0.0008f), 0.03f, 0.03f, -0.03f, 0.012f, 0.06f, "BrushTop", Quaternion.Euler(0, 0, 90));
                    for (int i = 0; i < 6; i++) Ball(PM("#ffffff", 0.0006f), rng.Range(-W * 0.45f, W * 0.45f), H + 0.005f, rng.Range(-0.012f, -0.002f), rng.Range(0.006f, 0.011f), "Foam");
                    B(PM("#3b3744", 0.001f), 0.02f, H + 0.006f, -CapD * 0.55f, 0.003f, 0.016f, 0.003f, "DropPole");
                    Ball(CityMaterials.Glow("#38e8ff", 1.6f), 0.02f, H + 0.020f, -CapD * 0.55f, 0.016f, "Drop");
                    Part(t, CityMeshes.Pyramid(), CityMaterials.Glow("#38e8ff", 1.6f), new Vector3(0.02f, H + 0.031f, -CapD * 0.55f), new Vector3(0.010f, 0.010f, 0.010f), "DropTip");
                    break;
                }
                case 3:   // ── 带顶施工围挡：蓝色围挡板 + 黄黑警示带，脚手架高出围挡，橙色篷布顶，四角黄灯，洞口条纹门架
                {
                    var panel = PM("#2d5fa8", 0.001f); var pole = PM("#9aa0a8", 0.0006f); var tarp = PM("#e8772e", 0.0012f); var net = PM("#3f8f5a", 0.0008f);
                    float H = 0.034f, top = 0.056f;
                    Inside(top, W - 0.01f);
                    foreach (int s in new[] { -1, 1 }) B(panel, s * (W / 2 - 0.002f), 0, -CapD / 2, 0.004f, H, CapD, "Hoarding");
                    B(panel, 0, 0, -CapD + 0.002f, W, H, 0.004f, "HoardingB");
                    // 黄黑带
                    int nz = Mathf.FloorToInt(CapD / 0.008f);
                    foreach (int s in new[] { -1, 1 }) for (int i = 0; i < nz; i++) B(PM(i % 2 == 0 ? "#f2c230" : "#1c1a22", 0.0005f), s * (W / 2 + 0.0004f), 0.002f, -0.004f - i * 0.008f, 0.001f, 0.005f, 0.008f, "Stripe");
                    foreach (int s in new[] { -1, 1 }) B(net, s * (W / 2 - 0.002f), H, -CapD / 2, 0.003f, top - H, CapD, "Net");
                    for (int i = 0; i < 4; i++) foreach (int s in new[] { -1, 1 }) B(pole, s * (W / 2 + 0.002f), 0, -0.002f - i * (CapD - 0.004f) / 3f, 0.0018f, top + 0.004f, 0.0018f, "Pole");
                    foreach (int s in new[] { -1, 1 }) foreach (float y in new[] { H, top - 0.002f }) B(pole, s * (W / 2 + 0.002f), y, -CapD / 2, 0.0016f, 0.0016f, CapD, "Ledger");
                    B(tarp, 0, top, -CapD / 2, W + 0.01f, 0.003f, CapD + 0.008f, "Tarp", Quaternion.Euler(4f, 0, 0));
                    B(tarp, 0, top - 0.008f, 0.002f, W + 0.01f, 0.010f, 0.002f, "TarpFlap");
                    foreach (int s in new[] { -1, 1 }) Ball(CityMaterials.Glow("#ffb000", 2f), s * (W / 2 - 0.002f), H + 0.001f, -0.002f, 0.006f, "Lamp");
                    // 洞口门架：两根条纹立柱 + 横梁
                    foreach (int s in new[] { -1, 1 }) for (int i = 0; i < 4; i++) B(PM(i % 2 == 0 ? "#e8e2d8" : "#d63a2f", 0.0006f), s * 0.043f, i * 0.008f, 0.003f, 0.004f, 0.008f, 0.004f, "GatePost");
                    B(PM("#f2c230", 0.0008f), 0, 0.032f, 0.003f, 0.09f, 0.004f, 0.003f, "GateBeam");
                    break;
                }
                case 4:   // ── 货运闸口：瓦楞铁皮仓库，卷帘门卷在上头，门框黄黑防撞柱，门头暖灯，屋顶排风帽和采光带
                {
                    var wall = PM("#7e858e", 0.001f); var rib = PM("#959ca5", 0.0005f); var roofM = PM("#545862", 0.0012f);
                    float H = 0.05f, door = 0.036f;
                    Inside(door, W - 0.016f);
                    foreach (int s in new[] { -1, 1 }) BA(Style.Warehouse, "wall", s * (W / 2 - 0.005f), 0, -CapD / 2, 0.010f, H, CapD, "Wall");
                    BA(Style.Warehouse, "wall", 0, door, 0f, W, H - door, 0.006f, "Header");
                    BA(Style.Warehouse, "roof", 0, H, -CapD / 2, W + 0.006f, 0.006f, CapD + 0.006f, "Roof");
                    foreach (int s in new[] { -1, 1 }) for (int i = 0; i < 13; i++) BA(Style.Warehouse, "wall", s * (W / 2 + 0.0004f), 0, -0.004f - i * 0.0082f, 0.0012f, H, 0.0016f, "Rib");
                    for (int i = 0; i < 12; i++) BA(Style.Warehouse, "wall", -W / 2 + 0.006f + i * (W - 0.012f) / 11f, door, 0.0034f, 0.0016f, H - door, 0.0012f, "RibF");
                    Cyl(PM("#c9ccd1", 0.0008f), W / 2 - 0.012f, door - 0.006f, -0.006f, 0.009f, W - 0.024f, "DoorCoil", Quaternion.Euler(0, 0, 90));
                    foreach (int s in new[] { -1, 1 }) for (int i = 0; i < 4; i++) B(PM(i % 2 == 0 ? "#f2c230" : "#1c1a22", 0.0006f), s * (W / 2 - 0.014f), i * 0.006f, 0.005f, 0.005f, 0.006f, 0.005f, "Bumper");
                    B(PM("#f28c28", 0.0008f), 0, H - 0.008f, 0.0036f, W, 0.005f, 0.001f, "Band");
                    foreach (int s in new[] { -1, 1 }) B(CityMaterials.Glow("#ffcf7a", 1.8f), s * 0.025f, door + 0.003f, 0.005f, 0.008f, 0.003f, 0.003f, "DockLight");
                    foreach (float x in new[] { -0.025f, 0.02f }) Cyl(PM("#b8bcc3", 0.0008f), x, H + 0.006f, -CapD * 0.55f, 0.008f, 0.008f, "Vent");
                    B(CityMaterials.Glow("#cfe8ff", 1.1f), 0, H + 0.006f, -CapD * 0.3f, W * 0.6f, 0.0008f, 0.006f, "Skylight");
                    break;
                }
                default:  // ── 商场车库入口：玻璃侧墙带竖向霓虹鳍，挑出的雨棚底面一圈品红灯带 + 筒灯，屋顶花池，侧边箭头灯柱
                {
                    var glass = PM("#3b5b78", 0.001f); var frame = PM("#2a2433", 0.001f); var roofM = PM("#d9d3c8", 0.0012f);
                    float H = 0.04f;
                    Inside(H, W - 0.012f);
                    foreach (int s in new[] { -1, 1 }) for (int i = 0; i < 5; i++) BA(Style.Mixed, "glass", s * (W / 2 - 0.004f), 0, -(i + 0.5f) * CapD / 5f, 0.008f, H, CapD / 5f, "Glass");   // 一扇一扇（整面一组窗会显得窗巨大）
                    foreach (int s in new[] { -1, 1 }) for (int i = 0; i < 5; i++) B(CityMaterials.Glow("#ff3d9a", 1.6f), s * (W / 2 + 0.0004f), 0.004f, -0.008f - i * 0.022f, 0.0008f, H - 0.008f, 0.002f, "Fin");
                    BA(Style.Mixed, "roof", 0, H, -CapD / 2 + 0.008f, W + 0.008f, 0.006f, CapD + 0.016f, "Canopy");   // 雨棚往洞口外挑 1.2cm（车从底下过，高 4cm > 公交 2.6cm）
                    BA(Style.Mixed, "metal", 0, H - 0.003f, 0.012f, W + 0.008f, 0.004f, 0.004f, "CanopyEdge");
                    B(CityMaterials.Glow("#ff3d9a", 1.9f), 0, H - 0.0045f, 0.0142f, W + 0.006f, 0.0016f, 0.0008f, "CanopyNeon");
                    for (int i = 0; i < 4; i++) B(CityMaterials.Glow("#fff1d0", 1.4f), -0.036f + i * 0.024f, H - 0.0008f, 0.006f, 0.005f, 0.0008f, 0.005f, "Downlight");
                    foreach (float x in new[] { -0.03f, 0.03f })
                    {
                        B(PM("#5b4a3c", 0.001f), x, H + 0.006f, -CapD * 0.5f, 0.026f, 0.008f, 0.026f, "Planter");
                        Cyl(PM("#6b4a2f", 0.0006f), x, H + 0.014f, -CapD * 0.5f, 0.003f, 0.01f, "Trunk");
                        Ball(PM("#3f8a4a", 0.001f), x, H + 0.02f, -CapD * 0.5f, 0.02f, "Crown");
                    }
                    float sx = -W / 2 + 0.006f;
                    BA(Style.Mixed, "metal", sx, 0, 0.008f, 0.006f, 0.075f, 0.006f, "Pylon");
                    for (int i = 0; i < 3; i++) foreach (int s in new[] { -1, 1 }) B(CityMaterials.Glow("#38e8ff", 1.8f), sx + s * 0.0022f, 0.05f - i * 0.012f, 0.0112f, 0.0016f, 0.0072f, 0.0008f, "Chevron", Quaternion.Euler(0, 0, s * 40f));
                    break;
                }
            }
        }

        // ───────── 12-13 船道两头（VR 港湾）─────────
        // 船道不再伸进地平线雾里，两头各收进一座从岸边伸到海里的带顶建筑，船从开口进出，缩放只发生在里面：
        //   城区 a 负方向那头：造船厂船台大棚 + 门前红白门式起重机；a 正方向那头：防潮船闸（两座控制塔、抬起的闸门、红绿通行灯、闸顶平台）
        // 尺寸按最大的集装箱船（长 0.39、宽 0.083、高 0.105）：开口 b = 岸线外 0.13～0.49、净高 0.135；进深 GateD，船道终点在开口里 GateIn，
        // 满尺寸的船整条先进到里面（GateIn - 0.04 ≥ 半船长 0.195），再在最后 0.04 里缩没；另一头满尺寸时船尾也在后墙以内
        public const float GateD = 0.42f, GateIn = 0.24f;
        void BuildBoatGates(Zone z, Transform harbor, float wb, float gate0, float gate1)
        {
            var root = new GameObject("BoatGates").transform; root.SetParent(harbor, false);
            var rng = new Rng((uint)(z.w * 997) + 31u);
            for (int end = 0; end < 2; end++)
            {
                float ga = end == 0 ? gate0 : gate1;
                var f = end == 0 ? z.u : -z.u;   // 开口朝城区
                var t = new GameObject(end == 0 ? "Shipyard" : "SeaLock").transform; t.SetParent(root, false);
                t.SetPositionAndRotation(z.Point(ga, wb, 0), Quaternion.LookRotation(f, Vector3.up));
                float xs = Vector3.Dot(Vector3.Cross(Vector3.up, f), z.v) > 0 ? 1 : -1;   // 本地 x 正方向 = 朝海
                float X(float bOff) => bOff * xs;
                void B(Material m, float b, float y, float zz, float sx, float sy, float sz, string n = "p") => Part(t, CityMeshes.Box(), m, new Vector3(X(b), y, zz), new Vector3(sx, sy, sz), n);
                void Cyl(Material m, float b, float y, float zz, float d, float h, string n = "c") => Part(t, CityMeshes.Cylinder(12), m, new Vector3(X(b), y, zz), new Vector3(d, h, d), n);
                void Ball(Material m, float b, float y, float zz, float d, string n = "s") => Part(t, CityMeshes.Sphere(8, 5), m, new Vector3(X(b), y - d / 2, zz), new Vector3(d, d, d), n);
                void Wedge(Material m, float b, float y, float zz, float sx, float sy, float sz, string n = "w") => Part(t, CityMeshes.Wedge(), m, new Vector3(X(b), y, zz), new Vector3(sx, sy, sz), n);
                // 12-15 图集版（城里模块楼同一张图集和材质）：BA 方块、WA 楔形
                void BA(Style st, string region, float b, float y, float zz, float sx, float sy, float sz, string n = "p")
                { var mm = ModuleMat(st); if (mm) Part(t, AtlasCube(region, new Vector3(sx, sy, sz)), mm, new Vector3(X(b), y, zz), new Vector3(sx, sy, sz), n); else B(PM("#8b8794"), b, y, zz, sx, sy, sz, n); }
                void WA(Style st, string region, float b, float y, float zz, float sx, float sy, float sz, string n = "w")
                { var mm = ModuleMat(st); if (mm) Part(t, AtlasRemap(CityMeshes.Wedge(), region, new Vector3(sx, sy, sz)), mm, new Vector3(X(b), y, zz), new Vector3(sx, sy, sz), n); else Wedge(PM("#8b8794"), b, y, zz, sx, sy, sz, n); }
                var yel = PM("#f2c230", 0.0008f); var blk = PM("#1d1d22", 0.0008f);
                void Hazard(float b, float y0, float zz, float w, float h, bool vertical)   // 黄黑警示条
                {
                    int n = Mathf.Max(2, Mathf.RoundToInt((vertical ? h : w) / 0.018f));
                    for (int i = 0; i < n; i++)
                        if (vertical) B(i % 2 == 0 ? yel : blk, b, y0 + i * h / n, zz, w, h / n, 0.003f, "Hazard");
                        else B(i % 2 == 0 ? yel : blk, b - w / 2 + (i + 0.5f) * w / n, y0, zz, w / n, h, 0.003f, "Hazard");
                }
                const float Hc = 0.135f, D = GateD;
                // 里面一律压暗（地、顶、两侧、后墙），开口看进去是黑洞洞的船舱
                var dark = PM("#120f18", 0.0006f);
                B(dark, 0.31f, Waterline + 0.0003f, -D / 2 - 0.004f, 0.36f, 0.0006f, D - 0.012f, "InFloor");
                B(dark, 0.31f, Hc - 0.004f, -D / 2, 0.37f, 0.004f, D - 0.004f, "InCeil");
                B(dark, 0.31f, 0, -D + 0.008f, 0.37f, Hc, 0.004f, "InBack");
                B(dark, 0.128f, 0, -D / 2 - 0.002f, 0.004f, Hc, D - 0.004f, "InSideL"); B(dark, 0.492f, 0, -D / 2 - 0.002f, 0.004f, Hc, D - 0.004f, "InSideR");
                if (end == 0)
                {
                    // ── 造船厂船台大棚 ──
                    var annex = PM("#4b5b6e", 0.001f); var wall = PM("#c4cad3", 0.001f); var rib = PM("#8e97a3", 0.0008f);
                    var roof = PM("#2f6e78", 0.0012f); var ridge = PM("#d9dde2", 0.0008f); var warm = CityMaterials.Glow("#ffd9a0", 1.6f);
                    BA(Style.Office, "wall", 0.06f, 0, -D / 2, 0.13f, 0.17f, D, "Annex");                                  // 岸侧办公楼（同时是大棚的岸侧墙）
                    for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++)
                        BA(Style.Office, "glass", 0.022f + c * 0.038f, 0.03f + r * 0.045f, 0.0006f, 0.024f, 0.018f, 0.002f, "Window");
                    B(CityMaterials.Glow("#ff5fb4", 1.8f), 0.06f, 0.172f, -0.008f, 0.11f, 0.009f, 0.003f, "RoofNeon");
                    B(PM("#8a909a", 0.0008f), 0.035f, 0.17f, -0.12f, 0.04f, 0.018f, 0.05f, "AC"); B(PM("#8a909a", 0.0008f), 0.085f, 0.17f, -0.25f, 0.035f, 0.015f, 0.04f, "AC");
                    BA(Style.Warehouse, "wall", 0.515f, 0, -D / 2, 0.04f, 0.15f, D, "SeaWall");                              // 海侧墙
                    for (int k = 0; k < 12; k++) BA(Style.Warehouse, "wall", 0.536f, 0, -0.015f - k * 0.035f, 0.004f, 0.15f, 0.004f, "Rib");
                    BA(Style.Warehouse, "wall", 0.31f, 0, -D + 0.002f, 0.38f, 0.15f, 0.006f, "BackWall");
                    BA(Style.Warehouse, "slab", 0.31f, Hc, -0.01f, 0.37f, 0.015f, 0.022f, "Lintel");                       // 门楣
                    Hazard(0.31f, Hc + 0.002f, 0.0025f, 0.36f, 0.009f, false);
                    Hazard(0.122f, 0, 0.0025f, 0.006f, Hc, true); Hazard(0.498f, 0, 0.0025f, 0.006f, Hc, true);
                    Cyl(PM("#3a3f48", 0.0008f), 0.31f, Hc - 0.016f, 0.004f, 0.016f, 0.001f, "DoorDrum");   // 卷帘门卷筒（下面再加一条长条）
                    B(PM("#3a3f48", 0.0008f), 0.31f, Hc - 0.016f, 0.004f, 0.36f, 0.014f, 0.012f, "DoorRoll");
                    WA(Style.Warehouse, "rail", 0.33f, 0.15f, -D / 2, 0.43f, 0.07f, D + 0.02f, "Roof");                 // 坡屋顶（两坡）
                    WA(Style.Warehouse, "wall", 0.33f, 0.15f, 0.012f, 0.38f, 0.058f, 0.004f, "Gable");                  // 山墙（比屋顶小一圈，露出檐口）
                    B(warm, 0.33f, 0.162f, 0.0145f, 0.13f, 0.013f, 0.002f, "GableWindow");
                    BA(Style.Warehouse, "frame", 0.33f, 0.218f, -D / 2, 0.012f, 0.004f, D + 0.03f, "Ridge");
                    for (int k = 0; k < 3; k++) Cyl(PM("#9aa2ac", 0.0008f), 0.33f, 0.214f, -0.09f - k * 0.12f, 0.016f, 0.02f, "Vent");
                    Ball(CityMaterials.Glow("#ff3030", 2f), 0.33f, 0.23f, 0.006f, 0.008f, "AirLight");
                    for (int k = 0; k < 4; k++) B(warm, 0.31f, Hc - 0.007f, -0.03f - k * 0.09f, 0.2f, 0.002f, 0.006f, "HallLamp");
                    // 门前的门式起重机（红白）：腿站在开口两边的水里（墩子），横梁跨过船道
                    var red = PM("#d23b2f", 0.001f); var white = PM("#eeeeee", 0.001f); var con = PM("#8f8a96", 0.001f);
                    foreach (float b in new[] { 0.065f, 0.56f })
                    {
                        Cyl(con, b, 0, 0.05f, 0.04f, 0.008f, "PileCap");
                        foreach (float zz in new[] { 0.032f, 0.068f }) B(red, b, 0.006f, zz, 0.011f, 0.256f, 0.011f, "Leg");
                        B(red, b, 0.12f, 0.05f, 0.009f, 0.008f, 0.04f, "Brace"); B(white, b, 0.2f, 0.05f, 0.009f, 0.008f, 0.04f, "Brace");
                        Ball(CityMaterials.Glow("#ff3030", 2f), b, 0.3f, 0.05f, 0.007f, "AirLight");
                    }
                    foreach (float zz in new[] { 0.032f, 0.068f })
                    {
                        B(red, 0.3125f, 0.262f, zz, 0.57f, 0.024f, 0.012f, "Girder");
                        for (int k = 0; k < 5; k++) B(white, 0.1f + k * 0.1f, 0.268f, zz + (zz < 0.05f ? -0.0062f : 0.0062f), 0.04f, 0.012f, 0.001f, "GirderStripe");
                    }
                    B(PM("#f2c230", 0.001f), 0.33f, 0.286f, 0.05f, 0.05f, 0.022f, 0.056f, "Trolley");
                    B(warm, 0.33f, 0.294f, 0.0785f, 0.03f, 0.008f, 0.001f, "CabWindow");
                    B(PM("#2a2a30", 0.0004f), 0.33f, 0.18f, 0.05f, 0.0015f, 0.082f, 0.0015f, "Cable");
                    B(yel, 0.33f, 0.17f, 0.05f, 0.012f, 0.012f, 0.008f, "Hook");
                    foreach (float b in new[] { 0.2f, 0.42f }) B(CityMaterials.Glow("#fff1d0", 1.5f), b, 0.258f, 0.05f, 0.03f, 0.003f, 0.02f, "Flood");
                }
                else
                {
                    // ── 防潮船闸 ──
                    var con = PM("#9a96a0", 0.0012f); var conD = PM("#77737e", 0.001f); var band = PM("#c9c4bb", 0.0008f);
                    var steel = PM("#3d4a5c", 0.001f); var cyan = CityMaterials.Glow("#5ff2ff", 1.8f); var glass = PM("#1b2a3a", 0.0008f);
                    BA(Style.Modern, "base", 0.0625f, 0, -D / 2, 0.135f, 0.165f, D, "LandWall");
                    BA(Style.Modern, "base", 0.535f, 0, -D / 2, 0.09f, 0.165f, D, "SeaWall");
                    BA(Style.Modern, "roof", 0.31f, Hc, -D / 2, 0.37f, 0.03f, D, "Deck");                                 // 闸顶平台（盖住闸室）
                    BA(Style.Modern, "base", 0.31f, 0, -D + 0.002f, 0.38f, Hc, 0.006f, "BackGate");
                    foreach (var (b, w) in new[] { (0.0625f, 0.135f), (0.535f, 0.09f) })
                    {
                        BA(Style.Modern, "slab", b, 0.08f, 0.0005f, w, 0.008f, 0.002f, "Band");
                        Hazard(b, 0.004f, 0.0012f, w, 0.012f, false);
                        BA(Style.Modern, "wall", b, 0.165f, -0.08f, w - 0.015f, 0.1f, 0.15f, "Tower");                     // 控制塔
                        for (int k = 0; k < 4; k++) BA(Style.Modern, "glass", b, 0.265f, -0.08f + (k - 1.5f) * 0.04f, w - 0.005f, 0.034f, 0.04f, "Cabin");   // 一扇一扇
                        B(cyan, b, 0.272f, 0.0005f, w - 0.02f, 0.016f, 0.002f, "CabinGlow");
                        BA(Style.Modern, "roof", b, 0.299f, -0.08f, w + 0.005f, 0.006f, 0.17f, "CabinRoof");
                        Cyl(PM("#c9c4bb", 0.0004f), b, 0.305f, -0.1f, 0.003f, 0.05f, "Antenna");
                        Ball(CityMaterials.Glow("#ff3030", 2f), b, 0.36f, -0.1f, 0.007f, "AirLight");
                        for (int k = 0; k < 3; k++) B(PM("#5c5866", 0.0006f), b, 0.175f + k * 0.03f, 0.0005f, w - 0.025f, 0.004f, 0.002f, "TowerGroove");
                    }
                    for (int k = 0; k < 10; k++) BA(Style.Modern, "base", 0.581f, 0, -0.02f - k * 0.04f, 0.004f, 0.165f, 0.008f, "Buttress");
                    // 抬起的闸门：挂在开口上方、两根导轨之间，底边黄黑条、上沿青色灯带、正面竖肋
                    foreach (float b in new[] { 0.118f, 0.502f }) { B(steel, b, 0, 0.012f, 0.014f, 0.27f, 0.02f, "GuideRail"); Cyl(PM("#2a313c", 0.0008f), b, 0.27f, 0.012f, 0.03f, 0.012f, "Sheave"); }
                    B(steel, 0.31f, 0.17f, 0.012f, 0.37f, 0.085f, 0.016f, "LiftGate");
                    Hazard(0.31f, 0.17f, 0.0215f, 0.36f, 0.01f, false);
                    B(cyan, 0.31f, 0.25f, 0.0205f, 0.36f, 0.003f, 0.002f, "GateNeon");
                    for (int k = 0; k < 6; k++) B(PM("#2a313c", 0.0008f), 0.16f + k * 0.06f, 0.18f, 0.021f, 0.006f, 0.068f, 0.002f, "GateRib");
                    // 船用红绿通行灯（两侧各一组）
                    foreach (float b in new[] { 0.095f, 0.525f })
                    {
                        B(blk, b, 0.055f, 0.002f, 0.018f, 0.046f, 0.004f, "SignalBox");
                        Ball(CityMaterials.Glow("#ff3a3a", b < 0.3f ? 0.6f : 2f), b, 0.094f, 0.005f, 0.011f, "SignalRed");
                        Ball(CityMaterials.Glow("#3aff7a", b < 0.3f ? 2f : 0.6f), b, 0.072f, 0.005f, 0.011f, "SignalGreen");
                    }
                    foreach (float b in new[] { 0.2f, 0.42f }) B(CityMaterials.Glow("#fff1d0", 1.5f), b, Hc - 0.004f, -0.004f, 0.03f, 0.004f, 0.006f, "Flood");
                    for (int k = 0; k < 4; k++) B(cyan, 0.31f, Hc - 0.007f, -0.04f - k * 0.09f, 0.18f, 0.002f, 0.005f, "ChamberLamp");
                    // 闸顶平台：栏杆 + 路灯
                    for (int k = 0; k < 8; k++) foreach (float b in new[] { 0.13f, 0.49f }) B(PM("#c9c4bb", 0.0004f), b, 0.165f, -0.2f - k * 0.03f, 0.002f, 0.012f, 0.002f, "RailPost");
                    foreach (float b in new[] { 0.13f, 0.49f }) B(PM("#c9c4bb", 0.0004f), b, 0.177f, -0.305f, 0.002f, 0.002f, 0.22f, "Rail");
                    foreach (float zz in new[] { -0.22f, -0.36f }) { Cyl(PM("#3a3f48", 0.0006f), 0.31f, 0.165f, zz, 0.003f, 0.04f, "LampPost"); B(CityMaterials.Glow("#ffe2a8", 1.6f), 0.31f, 0.205f, zz, 0.012f, 0.004f, 0.006f, "Lamp"); }
                }
            }
            // 船道外侧再锚泊几艘大船（不动）：海面远处不至于空
            var kinds = new[] { ("container_ship", 7), ("container_ship", 2), ("tug", 2), ("yacht", 0) };
            var anchored = new List<Vector2>();
            for (int i = 0; i < 40 && anchored.Count < 6; i++)
            {
                var ab = new Vector2(rng.Range(gate0 - 3f, gate1 + 3f), wb + rng.Range(0.75f, 2.6f));
                if (anchored.Exists(q => (q - ab).magnitude < 0.9f)) continue;
                anchored.Add(ab);
                var (kn, col) = kinds[rng.Int(0, kinds.Length - 1)];
                var bm = HarborMesh(kn, col); if (!bm) continue;
                var dir = Quaternion.AngleAxis(rng.Range(0, 360f), Vector3.up) * z.u;
                Placed(root, bm, z.Point(ab.x, ab.y, 0.0006f), Quaternion.LookRotation(dir, Vector3.up), "Anchored").GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (!AuditMode) CombineStatic(root);
        }
    }
}
