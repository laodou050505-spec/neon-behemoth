// 12-11 用户：VR 里路上的车，肉眼看得见的范围内都要是真车，不要贴图 —— 玩家看得到，太糟了。
// 原来远景地面（Monster/VrStreet）在路面上画两排流动的光点当车流，近看就是贴图。现在换成真车模型：
//   · 路网和远景楼用同一张街区图（VrBackdrop 的 owner 格子）：相邻两格属于不同街区 = 中间有一条路；连着的一段路是一条“线路”，每条线路两条车道（靠右行驶）；
//   · 12-11 用户补充：可攻击范围内外的车流要流通，不能让人觉得那里有条边界 —— 所以这里是一张真正的路网：
//     车开到一段路的尽头（T 字路口 / 城边路口），按红绿灯进路口，直行 / 右转 / 左转接到下一段路（转弯走一小段弧线），不再在路中间缩没；
//     只有开到雾外的断头路、或城边进不了城时才掉头。城区边上是城里的草坪带（没有环城路），城里每条街出了城直接接远景的路，在城边和城里的车流（Traffic）交接：
//     远景的车开到城边，城里那条车道有空车就“开进城”（城里那辆车换成同一种车型 / 颜色，接着同一位置、同一速度开），城里的车开到城边同样交给这里，
//     车速和城里同一个分布（约每秒一个车身）。
//   · 车型 / 配色和城里的车一样（同一批模型、同一张色板，CityBuilder.BakeCarMesh / CarPalette）：7 米内用城里停车用的简化模型（约 740 顶点），
//     7 米外换成按同一辆车的尺寸搭的低模（底盘 + 车身 + 梯形车舱 + 车头灯 / 尾灯小片，约 90 顶点；那么远一辆车只有十来个像素，外形和颜色对得上就行）；
//   · 路口红绿灯：每个格点一个相位偏移（按格点整数坐标算，同一个路口横竖两个方向一定对得上），两个方向轮流放行，中间留全红清空路口；
//   · 一直铺到雾满（42m），越远车越稀（近处 0.85m 一辆、40m 外 2.4m 一辆）；
//   · 画法：每帧只算每辆车的位置，按网格分组合批画（Graphics.RenderMeshInstanced）；视野背后、雾外的车不交给显卡。
//     车流的走停按车道离城中心最近多远分档推进：9m 内每帧、9～18m 隔一帧、18～30m 每 4 帧、更远每 8 帧（攒着的时间一次走完，那么远一步不到 0.05°）；
//     9m 外的车道只在推进那一帧重算每辆车的矩阵（一定是低模），其余帧照搬
//   · 进场黑屏时（Frozen）和城里车流一起停住，开打时一起走；VR 开打后城里不再原地刹停（Traffic.flowing），一直流通，
//     城里车多车少按星级：星级越高，开到城边的车越多被“拦”下来拐走（城里那条车道没有序号够格的空车），城里的车照常开出城 —— 攻击范围慢慢变冷清。
// 车灯随进场亮灯波点亮（VrBackdrop.SetLights 同时设这里的材质）。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrTraffic : MonoBehaviour, Traffic.IExchange, Traffic.ITurnAhead
    {
        public Material mat;
        /// <summary>进场黑屏时 true（VrEntry 设）：车停在原地照样画</summary>
        public static bool Frozen;
        /// <summary>12-18 战时远景堵死车龙：开场乱完后城外车流全停住、车灯常亮，不再耗 CPU 模拟移动</summary>
        public static bool Jammed;
        float jamT;
        /// <summary>自检用：开进城 / 开出城的车数</summary>
        public static int CarsIn, CarsOut;
        /// <summary>自检用：每帧更新耗时（毫秒，滑动平均）</summary>
        public static float AvgMs;
        class Node { public float off, busyF, busyR; public Vector3 p; public List<(Lane l, float s)> thru, all; public float leftF, leftR; }   // all：经过这里的所有车道（左转看对向来车）；left*：有左转的车压在路口里到什么时候（对向别进）   // thru：丁字路口主路上经过这里的车道（支路汇入前看有没有来车）
        // 12-13 丁字路口不设灯：主路直接过（kind 1），支路让行（kind 2）—— 原来城外一圈环路每 0.6m 一个带灯的丁字口，出城的车全倒进去，走几步停一次灯，整圈慢慢锁死   // busy：沿 F / 沿 R 的车压在路口里到什么时候（12-13 横向的车绿灯也要等它开走）
        class Cross { public float s; public Node n; public int kind; public List<Succ> turns; }   // turns：车道中段的路口能拐去的车道（12-13 原来只能在车道尽头选去向，环路上的车拐不进进城支路）   // kind：0 红绿灯，1 丁字口主路（不停），2 丁字口支路（让行）
        class Car
        {
            public float s, v, len, cruise; public int mesh, ci; public Matrix4x4 m; public bool show, dirty = true; public float acc; public int ph;
            public Traffic.Turn tr; public Node tn; public bool tax;          // 12-13 正在拐的弯、拐弯的路口、拐之前沿 F 还是沿 R
            public Succ nx; public float eOff, nxv = 1;                       // 开到车道尽头前先选好去向：在哪交接（相对车道尽头）、弯里限速
            public int nxX = -1, dec = -1; public bool left, tl;               // 12-13 中段路口拐弯：在第几个路口拐（-1 = 车道尽头）、上次在哪个路口做过决定；这次 / 正在拐的弯是不是左转
        }
        class Succ { public Lane l; public float s, w; public Traffic.Lane city; public bool uturn; }
        class Lane
        {
            public Vector3 a, dir; public float len, acc; public int tier, phase; public float sc, h2; public Matrix4x4 rot; public bool alongF, drawn;
            public Cross[] cross; public List<Car> cars = new(); public long endKey;
            public Car outFar; public Lane outFarL; public Traffic.Car outCity; public float outX; public bool outU; public Traffic.Lane toCity;   // toCity：尽头进城的支路（对应的城里车道）   // 12-13 刚从这条车道尽头交出去的车：还在路口附近时，后车把它当前车（不然会追上正在弯里减速的它）
            public readonly List<Succ> next = new();
        }
        readonly List<Lane> lanes = new();
        readonly List<Mesh> meshes = new(), lows = new(); readonly List<float> meshLen = new();
        readonly List<List<Matrix4x4>> batch = new(), batchLow = new();
        readonly List<(string kind, int color)> meshKind = new(); readonly Dictionary<(string, int), int> meshIdx = new();
        readonly Dictionary<long, List<(Lane l, int m)>> from = new();   // 格点 → 从这里开出去的车道（车道上第 m 个格点）
        readonly Dictionary<long, int> touch = new(), pass = new();       // pass：格点 → 哪个方向的路从这里穿过去（不是在这里起止）                      // 格点 → 经过它的路的方向（1 = 沿 F，2 = 沿 R，3 = 都有 = 路口）
        readonly Dictionary<long, Node> nodes = new();
        // 和城里车流交接
        Traffic city; CityBuilder builder;
        readonly Dictionary<Traffic.Lane, (long key, List<Succ> next)> exits = new();
        readonly List<(Traffic.Lane L, long key, bool alongF)> entries = new();
        readonly Dictionary<Lane, List<Traffic.Lane>> feeders = new();   // 远景车道 → 开出城会接到它的城里车道（汇入同一条车道时互相要看见）
        readonly Dictionary<Traffic.Car, (Succ s, float v)> plan = new();   // 城里要开出城的车：已经选好的去向
        readonly Dictionary<Traffic.Lane, (Car c, Lane l)> lastOut = new();   // 城里车道：刚开出城的那辆（现在是远景的车）
        const float LowFrom = 7, LaneOff = 0.05f, Gap = 0.03f, Accel = 0.12f, Period = 9f, StopBack = 0.11f;
        float fogFar = 42, P; int NN; Vector3 center, R, F;
        System.Random rnd;
        float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        static long Key(int x, int y) => (x + 16) * 100000L + (y + 16);
        Vector3 Corner(int x, int y) => center + R * ((x + 0.5f - NN) * P) + F * ((y + 0.5f - NN) * P);
        Node NodeAt(long k)
        {
            if (nodes.TryGetValue(k, out var n)) return n;
            uint h = (uint)(k * 2654435761L) ^ 0x9e3779b9u; h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12;
            TryCorner(k, out var np);
            return nodes[k] = new Node { off = (h & 0xffff) / 65535f * Period, p = np };
        }

        /// <summary>owner：街区编号格子（size = 2·NN+1，格子 (i, j) 的中心 = c + R·(i−NN)·P + F·(j−NN)·P）；城区自己是编号 1（里面没有路，路归城里的车流）</summary>
        public void Build(Vector3 c, Vector3 R, Vector3 F, float P, float road, int NN, int[,] owner, Color fog, float far, int seed)
        {
            center = c; this.R = R; this.F = F; this.P = P; this.NN = NN; fogFar = far; Frozen = false; Jammed = false; jamT = 0; CarsIn = CarsOut = 0;
            rnd = new System.Random(seed * 7 + 3);
            // ── 车型：每种挑几种颜色 ──
            var kinds = new List<(int idx, float w)>();
            foreach (var (k, w) in new[] { ("sedan", 0.34f), ("taxi", 0.13f), ("sports", 0.08f), ("suv", 0.2f), ("pickup", 0.1f), ("van", 0.1f), ("bus", 0.05f) })
            {
                int n = k == "taxi" ? 1 : k == "bus" ? 2 : 4;
                for (int q = 0; q < n; q++) { int idx = MeshIndex(k, k == "taxi" ? 4 : k == "bus" ? (q == 0 ? 4 : 3) : rnd.Next(0, 9)); if (idx >= 0) kinds.Add((idx, w / n)); }
            }
            float wsum = 0; foreach (var k in kinds) wsum += k.w;
            int PickMesh() { float r = Rf(0, wsum); foreach (var k in kinds) { r -= k.w; if (r <= 0) return k.idx; } return kinds.Count > 0 ? kinds[0].idx : 0; }

            var (pal, emi) = CityBuilder.CarPalette();
            mat = new Material(Shader.Find("Monster/VrCar")) { name = "VrCar", enableInstancing = true };
            mat.SetTexture("_BaseMap", pal); mat.SetTexture("_EmissionMap", emi);
            mat.SetColor("_Fog", fog); mat.SetFloat("_FogFar", far);

            int size = owner.GetLength(0);
            bool Road(int i0, int j0, int i1, int j1)   // 格子 (i0,j0) 和 (i1,j1) 之间有没有路（城区编号 1：城区边上是城里的草坪带，没有环城路，城里的街直接接出去）
            {
                if (i1 < 0 || j1 < 0 || i1 >= size || j1 >= size || i0 < 0 || j0 < 0 || i0 >= size || j0 >= size) return false;
                int a = owner[i0, j0], b = owner[i1, j1];
                return a != b && a != 0 && b != 0 && a != 1 && b != 1;
            }
            float cruise = Traffic.Vmax * VrLevels.K;   // 城里车速（世界单位）
            int nCars = 0;
            // ── 第一遍：车道 ── 两个方向：k = 0 竖线（沿 F，夹在格子 L 和 L+1 之间 = 格点 x = L）；k = 1 横线（沿 R，格点 y = L）
            for (int k = 0; k < 2; k++)
                for (int L = 0; L < size - 1; L++)
                {
                    int run0 = -1;
                    for (int t = 0; t <= size; t++)
                    {
                        bool on = t < size && (k == 0 ? Road(L, t, L + 1, t) : Road(t, L, t, L + 1));
                        if (on && run0 < 0) run0 = t;
                        if (on || run0 < 0) continue;
                        int t0 = run0, t1 = t - 1; run0 = -1;
                        int n = t1 - t0 + 1;   // 段数：格点 t0−1 … t1
                        for (int side = 0; side < 2; side++)
                        {
                            (int x, int y) G(int m) { int u = side == 0 ? t0 - 1 + m : t1 - m; return k == 0 ? (L, u) : (u, L); }
                            var g0 = G(0); var g1 = G(n);
                            Vector3 A = Corner(g0.x, g0.y), B = Corner(g1.x, g1.y);
                            var d = (B - A).normalized; var right = Vector3.Cross(Vector3.up, d);
                            var lane = new Lane { a = A + right * LaneOff, dir = d, len = n * P, alongF = k == 0, endKey = Key(g1.x, g1.y) };
                            lane.rot = Matrix4x4.Rotate(Quaternion.LookRotation(d, Vector3.up));
                            for (int m = 0; m <= n; m++)
                            {
                                var g = G(m); long key = Key(g.x, g.y);
                                touch[key] = (touch.TryGetValue(key, out var f) ? f : 0) | (k == 0 ? 1 : 2);
                                if (m > 0 && m < n) pass[key] = (pass.TryGetValue(key, out var pf) ? pf : 0) | (k == 0 ? 1 : 2);
                                if (m < n) { if (!from.TryGetValue(key, out var lst)) from[key] = lst = new(); lst.Add((lane, m)); }
                            }
                            // 放车：越远越稀
                            float r = Vector3.Distance(A + d * (lane.len * 0.5f), c);
                            float sp = Mathf.Lerp(0.85f, 2.4f, Mathf.InverseLerp(4, 40, r));
                            // 推进分档按车道离城中心最近的距离（不是中点：长车道一头可能就在脚边）：9m 内每帧、9～18m 隔一帧、18～30m 每 4 帧、更远每 8 帧
                            float rmin = Vector3.Distance(c, A + d * Mathf.Clamp(Vector3.Dot(c - A, d), 0, lane.len));
                            lane.tier = rmin < 9 ? 0 : rmin < 18 ? 1 : rmin < 30 ? 2 : 3; lane.phase = rnd.Next(0, 8);
                            lane.sc = Vector3.Dot(c - lane.a, d); lane.h2 = (c - (lane.a + d * lane.sc)).sqrMagnitude;   // 城中心在车道上的投影 / 离车道的距离²：每辆车离城中心多远 = √((s−sc)² + h2)
                            for (float s = Rf(0, sp); s < lane.len - 0.2f; s += sp * Rf(0.6f, 1.4f))
                            {
                                int mi = PickMesh(); float cr = cruise * Rf(0.6f, 1.5f);
                                lane.cars.Add(new Car { s = s, v = cr, cruise = cr, len = meshLen[mi], mesh = mi, ph = rnd.Next(0, 8) });
                            }
                            lane.cars.Sort((p, q) => q.s.CompareTo(p.s));   // 车头在前（s 大的在前）
                            nCars += lane.cars.Count;
                            lanes.Add(lane);
                        }
                    }
                }
            // ── 第二遍：路口停止线 + 每条车道开到头能接到哪些车道 ──
            var xs = new List<Cross>();
            foreach (var lane in lanes)
            {
                xs.Clear();
                int n = Mathf.RoundToInt(lane.len / P);
                for (int m = 1; m <= n; m++)
                {
                    var p = lane.a + lane.dir * (m * P);
                    long key = KeyNear(p - Vector3.Cross(Vector3.up, lane.dir) * LaneOff);
                    if (touch.TryGetValue(key, out var f) && f == 3)
                    {
                        pass.TryGetValue(key, out int pf); int kind = 0, mine = lane.alongF ? 1 : 2;
                        if (pf == 1 || pf == 2) kind = pf == mine ? 1 : 2;   // 只有一个方向穿过去 = 丁字口
                        var nd = NodeAt(key); xs.Add(new Cross { s = m * P, n = nd, kind = kind });
                        if (kind == 1) (nd.thru ??= new()).Add((lane, m * P));
                        (nd.all ??= new()).Add((lane, m * P));
                        if (m < n && from.TryGetValue(key, out var mo))
                            foreach (var (l2, m2) in mo)
                            {
                                if (l2 == lane || Mathf.Abs(Vector3.Dot(l2.dir, lane.dir)) > 0.9f) continue;   // 只要左右转（直行就是留在本车道）
                                (xs[xs.Count - 1].turns ??= new()).Add(new Succ { l = l2, s = m2 * P, w = 0.5f });
                            }
                    }
                }
                lane.cross = xs.ToArray();
                if (from.TryGetValue(lane.endKey, out var outs))
                    foreach (var (l2, m2) in outs)
                    {
                        if (l2 == lane) continue;
                        float dd = Vector3.Dot(l2.dir, lane.dir);
                        lane.next.Add(new Succ { l = l2, s = m2 * P, w = dd > 0.9f ? 1f : dd < -0.9f ? 0 : 0.5f, uturn = dd < -0.9f });
                    }
                foreach (var car in lane.cars) car.ci = NextCross(lane, car.s);
            }
            Debug.Log($"[怪兽][VR] 远景车流：{lanes.Count} 条车道、{nCars} 辆车、{meshes.Count} 种车型配色、{nodes.Count} 个路口");
        }

        long KeyNear(Vector3 p)
        {
            var q = p - center;
            return Key(Mathf.RoundToInt(Vector3.Dot(q, R) / P + NN - 0.5f), Mathf.RoundToInt(Vector3.Dot(q, F) / P + NN - 0.5f));
        }

        int MeshIndex(string kind, int color)
        {
            if (meshIdx.TryGetValue((kind, color), out var i)) return i;
            var m = CityBuilder.BakeCarMesh(kind, color, true, VrLevels.K);
            if (!m) return meshIdx[(kind, color)] = meshes.Count > 0 ? 0 : -1;
            i = meshes.Count;
            meshes.Add(m); meshLen.Add(m.bounds.size.z); lows.Add(LowCar(m.bounds, kind, color)); meshKind.Add((kind, color));
            batch.Add(new List<Matrix4x4>(256)); batchLow.Add(new List<Matrix4x4>(512));
            return meshIdx[(kind, color)] = i;
        }

        // ───────── 和城里车流（Traffic）接上：城里每条车道两头，离城边路口中心很近的就交接 ─────────
        public void Link(Traffic t, CityBuilder b)
        {
            if (t == null || lanes.Count == 0) return;
            city = t; builder = b;
            float sc = t.scale; int nIn = 0, nOut = 0;
            foreach (var L in t.lanes)
            {
                Vector3 W(float s) => t.pivot + (L.p0 + L.dir * s - t.pivot) * sc;
                var dir = L.dir.normalized; var right = Vector3.Cross(Vector3.up, dir);
                // 终点：前面紧挨着的格点 = 城边路口
                var pe = W(L.s1) - right * LaneOff; long ke = KeyNear(pe);
                if (touch.ContainsKey(ke) && TryCorner(ke, out var ce))
                {
                    float d = Vector3.Dot(ce - pe, dir), lat = Vector3.Dot(ce - pe, right);
                    if (d > -0.02f && d < 0.15f && Mathf.Abs(lat) < 0.03f)
                    {
                        L.exitS = L.s1 + d / sc;
                        var next = new List<Succ>();
                        if (from.TryGetValue(ke, out var outs))
                            foreach (var (l2, m2) in outs) { float dd = Vector3.Dot(l2.dir, dir); next.Add(new Succ { l = l2, s = m2 * P, w = dd > 0.9f ? 1f : dd < -0.9f ? 0 : 0.5f, uturn = dd < -0.9f }); }
                        exits[L] = (ke, next); nOut++;
                        // 12-13 烘焙时摆在出城停止线以外的车（离路口太近，没走过放行判断）：先藏起来，排队从起点重新进场 —— 原来直接开到交接点硬插进远景车道，压在掉头过来的车身上
                        foreach (var c in L.cars) if (!c.hidden && c.s > L.exitS - 0.11f / sc - c.len * 0.5f - 0.15f) { c.hidden = true; c.wait = Random.Range(1f, 4f); c.t.localScale = Vector3.zero; }
                        foreach (var sx in next) if (sx.l != null) { if (!feeders.TryGetValue(sx.l, out var fl)) feeders[sx.l] = fl = new(); fl.Add(L); }
                    }
                }
                // 起点：后面紧挨着的格点 —— 开到这个格点的远景车道都可以接进来
                var ps = W(L.s0) - right * LaneOff; long ks = KeyNear(ps);
                if (touch.ContainsKey(ks) && TryCorner(ks, out var cs))
                {
                    float d = Vector3.Dot(ps - cs, dir), lat = Vector3.Dot(cs - ps, right);
                    if (d > -0.02f && d < 0.15f && Mathf.Abs(lat) < 0.03f)
                    {
                        L.enterS = L.s0 - d / sc; nIn++; entries.Add((L, ks, Mathf.Abs(Vector3.Dot(dir, F)) > 0.7f));
                        foreach (var l in lanes)
                            if (l.endKey == ks) { float dd = Vector3.Dot(dir, l.dir); l.next.Add(new Succ { city = L, s = L.enterS, w = dd > 0.9f ? 2f : dd < -0.9f ? 0 : 1f, uturn = dd < -0.9f }); }   // 进城的权重加倍：城里一直有车（开出城的多，不然会慢慢变空）
                    }
                }
            }
            // 12-13 进城支路不掉头：入口暂时没空位就在线前排队（原来当场掉头，弯半径只有车长一半，车尾扫到后车 / 出城车）
            foreach (var l in lanes)
            {
                foreach (var q in l.next) if (q.city != null) { l.toCity = q.city; break; }
                if (l.toCity != null) l.next.RemoveAll(q => q.uturn);
            }
            t.exchange = this; t.flowing = true;
            Debug.Log($"[怪兽][VR] 城里车流和远景接上：{nIn} 条进城、{nOut} 条出城");
        }
        bool TryCorner(long k, out Vector3 p) { int x = (int)(k / 100000L) - 16, y = (int)(k % 100000L) - 16; p = Corner(x, y); return true; }

        // 城里的车开到城边路口停止线前：这个路口的灯（远景这边管）+ 下一段有没有空位
        public bool Pass(Traffic.Lane L, Traffic.Car c)
        {
            if (Frozen || !exits.TryGetValue(L, out var e)) return !Frozen;
            bool alongF = Mathf.Abs(Vector3.Dot(L.dir.normalized, F)) > 0.7f;
            if (touch.TryGetValue(e.key, out var f) && f == 3)   // 城边是路口才看灯（一般是直通）；丁字口：主路不停、支路让行（同远景）
            {
                pass.TryGetValue(e.key, out int pf); var nd = NodeAt(e.key);
                if (pf == 1 || pf == 2) { if (pf != (alongF ? 1 : 2) && !YieldOk(nd, alongF, Time.time)) return false; }
                else if (!Green(alongF, Time.time, nd.off)) return false;
            }
            var n = NodeAt(e.key); float now = Time.time;
            if ((alongF ? n.busyR : n.busyF) >= now) return false;                                          // 路口里还有横向的车
            float len = c.len * city.scale;
            var s = plan.TryGetValue(c, out var pl) && Free(pl.s, len, pl.s.s - 0.16f, c) ? pl.s : Choose(e.next, len, false, c);
            if (s == null || !Free(s, len, s.s - 0.16f, c)) return false;   // 出弯点之前那段（拐进来的车坐标是负的）也要空
            if (IsLeft(L.dir.normalized, s) && Oncoming(n, L.dir.normalized)) return false;                // 左转让对向直行
            // 选好去向：在进弯点交接（右转要提前一些，左转晚一些）
            float sc = city.scale; var d1 = L.dir.normalized; var end = CityW(L, L.exitS);
            TryCorner(e.key, out var node);
            float off = PlanOff(end, d1, node, s, out var tv);
            plan[c] = (s, tv); c.handAt = L.exitS + off / sc;
            Mark(n, alongF, now + 0.3f);
            return true;
        }
        public float TurnV(Traffic.Car c) => plan.TryGetValue(c, out var p) ? p.v : 1;
        Vector3 CityW(Traffic.Lane L, float s) => city.pivot + (L.p0 + L.dir * s - city.pivot) * city.scale;
        bool IsLeft(Vector3 d1, Succ s) { SuccLine(s, out _, out var d2); return Vector3.Cross(d1, d2).y < -0.5f; }
        // 左转让对向直行：对向车道路口前 0.35m 内有开过来的车，或已经压过停止线进了路口的车（停在线外等的不算）
        static bool Oncoming(Node n, Vector3 d1)
        {
            if (n.all == null) return false;
            foreach (var (l, xs) in n.all)
            {
                if (Vector3.Dot(l.dir, d1) > -0.9f) continue;
                foreach (var o in l.cars)
                {
                    float d = xs - o.s; if (d < -o.len * 0.5f - 0.02f) continue; if (d > 0.4f) break;
                    if ((o.v > 0.02f && d < 0.35f) || d < StopBack + o.len * 0.5f - 0.005f) return true;
                }
            }
            return false;
        }
        static void MarkLeft(Node n, bool alongF, float until) { if (alongF) n.leftF = Mathf.Max(n.leftF, until); else n.leftR = Mathf.Max(n.leftR, until); }
        float TurnS(Lane L, Car c) => c.nxX >= 0 ? L.cross[c.nxX].s : L.len;
        // 支路汇入：路口里没有主路的车，主路两个方向路口前 0.5m 内也没有来车（停着等前车的不算来车，但压在停止线到路口之间的算）
        static bool YieldOk(Node n, bool alongF, float now)
        {
            if ((alongF ? n.busyR : n.busyF) >= now || (alongF ? n.busyF : n.busyR) >= now + 0.2f) return false;
            if (n.thru == null) return true;
            foreach (var (l, xs) in n.thru)
                foreach (var o in l.cars)
                {
                    float d = xs - o.s; if (d < -o.len * 0.5f - 0.02f) continue; if (d > 0.5f) break;   // 车头在前：再往后的都更远
                    if (o.v > 0.02f || d < StopBack + o.len * 0.5f + 0.02f) return false;
                }
            return true;
        }
        static void Mark(Node n, bool alongF, float until) { if (alongF) n.busyF = Mathf.Max(n.busyF, until); else n.busyR = Mathf.Max(n.busyR, until); }
        static bool Open(Node n, bool alongF, float now) => Green(alongF, now, n.off) && (alongF ? n.busyR : n.busyF) < now;
        void SuccLine(Succ s, out Vector3 q0, out Vector3 d2)
        {
            if (s.city != null) { q0 = CityW(s.city, s.city.enterS); d2 = s.city.dir.normalized; }
            else { q0 = s.l.a; d2 = s.l.dir; }
        }
        /// <summary>从 end（车道尽头）沿 d1 开过来拐进 s：进弯点相对 end 的位置（≤ 0，世界长度）和弯里限速</summary>
        float PlanOff(Vector3 end, Vector3 d1, Vector3 node, Succ s, out float v)
        {
            SuccLine(s, out var q0, out var d2);
            float path = Traffic.MakeTurn(end - d1, d1, node, q0, d2, out var t);
            v = t.on ? t.v : 1;
            return path <= 0 ? 0 : Mathf.Min(0, Vector3.Dot(t.e - end, d1));
        }
        /// <summary>从 pos 沿 d1 开过来拐进 s：转弯路径、出弯点在新车道上的坐标（新车道单位）、车现在在新车道上的坐标</summary>
        void TurnInto(Vector3 pos, Vector3 d1, Vector3 node, Succ s, out Traffic.Turn t, out float sNow)
        {
            SuccLine(s, out var q0, out var d2);
            float path = Traffic.MakeTurn(pos, d1, node, q0, d2, out t);
            float k = s.city != null ? 1 / city.scale : 1;
            if (path <= 0) { t.on = false; sNow = (s.city != null ? s.city.enterS : 0) + Vector3.Dot(pos - q0, d2) * k; return; }
            t.end = (s.city != null ? s.city.enterS : 0) + Vector3.Dot(t.q - q0, d2) * k;
            sNow = t.end - path * k;
        }
        // 城里的车开过城边路口中心：变成这里的一辆车接着开（同一种车型 / 颜色、同一个位置和速度，转弯从它原来的位置和朝向平滑转过来）
        public static int ExitWait;   // 12-13 诊断：交接时弯道被占、原地等的次数
        public bool Exit(Traffic.Lane L, Traffic.Car c)
        {
            if (!exits.TryGetValue(L, out var e)) return true;
            int mi = 0; var mf = c.t.GetComponent<MeshFilter>();
            var nm = mf && mf.sharedMesh ? mf.sharedMesh.name.Split('_') : null;   // car_<车型>_<颜色>
            if (nm != null && nm.Length >= 3 && int.TryParse(nm[nm.Length - 1], out var col)) { int q = MeshIndex(nm[1], col); if (q >= 0) mi = q; }
            float sc = city.scale;
            var car = new Car { ph = Random.Range(0, 8), v = c.v * sc, cruise = Mathf.Max(0.05f, c.cruise * Traffic.Vmax * sc), len = meshLen[mi], mesh = mi };
            var s = plan.TryGetValue(c, out var pl) && pl.s.l != null && Free(pl.s, car.len, float.NaN, c) ? pl.s : Choose(e.next, car.len, false, c);
            if (s == null || s.l == null) { ExitWait++; return false; }
            // 沿弯道从城里车现在的位置 / 朝向拐出去（同一辆车接着开）
            TryCorner(e.key, out var node);
            TurnInto(c.t.position, L.dir.normalized, node, s, out car.tr, out var sNow);
            if (!Free(s, car.len, sNow, c)) { ExitWait++; return false; }   // 整段弯道 [插入点, 格点] 都要空（原来只查格点一处，没空位还强插）
            plan.Remove(c);
            car.tn = NodeAt(e.key); car.tax = Mathf.Abs(Vector3.Dot(L.dir.normalized, F)) > 0.7f; car.tl = car.tr.on && IsLeft(L.dir.normalized, s);
            Insert(s.l, car, sNow, s.s); CarsOut++; lastOut[L] = (car, s.l);
            return true;
        }

        // 下一段挑一条（有空位的里面按权重随机：直行 1、转弯 0.5；掉头只在别的路都走不了时 —— 雾外的断头路，或城边进不了城：星级高了城里“戒严”，开到城边的车掉头开走）
        readonly List<Succ> pick = new();
        Succ Choose(List<Succ> list, float len, bool force, Traffic.Car self = null)
        {
            pick.Clear(); float ws = 0;
            foreach (var s in list) if (!s.uturn && W(s) > 0 && (force || Free(s, len, float.NaN, self))) { pick.Add(s); ws += W(s); }
            if (pick.Count == 0) foreach (var s in list) if (s.uturn && (force || Free(s, len, float.NaN, self))) { pick.Add(s); ws += 1; }
            if (pick.Count == 0) return null;
            float r = Rf(0, ws);
            foreach (var s in pick) { r -= s.uturn ? 1 : W(s); if (r <= 0) return s; }
            return pick[pick.Count - 1];
        }
        // 12-13 城里缺车时往回引：城外的车随机游走会慢慢散到外圈，开回城边入口的越来越少（实测出城是进城的两倍，城里越开越空）——
        // 离城 15m 以内、朝城中心去的路口去向（和直接进城）按城里缺车的比例加权；城里满了就不加权
        float cityNeed; List<Car> handMid;
        float W(Succ s)
        {
            if (s.l != null && s.l.toCity != null && !Spare(s.l.toCity)) return 0;   // 城里戒严 / 这条车道满了：别往进城支路里拐
            if (cityNeed <= 0) return s.w;
            if (s.city != null) return s.w * (1 + 4 * cityNeed);
            var q = center - s.l.a; q.y = 0;
            if (q.sqrMagnitude > 15 * 15 || Vector3.Dot(q, s.l.dir) <= 0) return s.w;
            return s.w * (1 + 3 * cityNeed);
        }
        static bool Spare(Traffic.Lane cl) { foreach (var o in cl.cars) if (o.hidden && o.rank <= Traffic.Keep) return true; return false; }
        void UpdateCityNeed()
        {
            if (city == null || Frozen) { cityNeed = 0; return; }
            int keep = 0, hid = 0;
            foreach (var L in city.lanes) { if (L.enterS < 0) continue; foreach (var c in L.cars) { if (c.rank < 0 || c.rank > Traffic.Keep) continue; keep++; if (c.hidden) hid++; } }
            cityNeed = keep > 0 ? Mathf.Clamp01((hid / (float)keep - 0.2f) / 0.5f) : 0;   // 藏着的超过两成开始引，七成以上全力引
        }
        // at：车实际插进去的坐标（转弯的车插在出弯点之前，见 TurnInto）；[at, 格点] 这一段前后都要空着（12-13）
        bool Free(Succ s, float len, float at = float.NaN, Traffic.Car self = null, bool committed = false)
        {
            float lo = float.IsNaN(at) ? s.s : Mathf.Min(at, s.s), hi = float.IsNaN(at) ? s.s : Mathf.Max(at, s.s);
            if (s.city != null)
            {
                if (city == null || Frozen) return false;
                if (!committed && EnemyNear != null && EnemyNear(CityW(s.city, s.city.enterS + 0.04f), 0.07f)) return false;   // 12-13 入口里有敌方地面车（警车刚从这里开进城）：先别进
                bool spare = false; float sc = city.scale;
                foreach (var o in s.city.cars)
                {
                    if (o.hidden) { if (o.rank < 0) o.rank = Random.value; if (o.rank <= Traffic.Keep) spare = true; continue; }
                    float m = (o.len * sc + len) * 0.5f / sc + Gap * 2 / sc;
                    if (o.s > lo - m && o.s < hi + m) return false;
                }
                return spare;
            }
            foreach (var o in s.l.cars)
            {
                float m = (o.len + len) * 0.5f + Gap; if (o.s <= lo - m || o.s >= hi + m) continue;
                // 12-13 横向车道上停在停止线外等灯的车：物理上不在弯道上（拐过来的车从它车头前开过去，它照常跟在后面）—— 原来算“没空位”，拐弯的车停在路口里等，又把横向标成占用，两边互相等死
                if (o.s < lo && o.s <= s.s - StopBack - o.len * 0.5f + 0.004f && o.v < 0.3f * o.cruise) continue;
                return false;
            }
            // 城里正要开出城、会汇进同一条车道的车（过了停止线、还没交接）
            if (city != null && feeders.TryGetValue(s.l, out var fl))
            {
                float sc = city.scale;
                foreach (var cl in fl) foreach (var o in cl.cars)
                {
                    if (o == self || o.hidden) continue;
                    if (o.s > cl.exitS - 0.16f / sc && (plan.TryGetValue(o, out var po) && po.s.l == s.l || o.s > cl.exitS - 0.03f / sc)) return false;   // 12-13 已经开进路口（等交接）的车不管去哪，人就在路口里：别从它身上拐过去
                    if (s.uturn && o.s > cl.exitS - 0.35f / sc) return false;   // 12-13 掉头 = 横穿对向：城里快开出来的车先走（它们会接进同一条车道）
                }
            }
            return true;
        }
        // past：拐过来的车正在穿过的路口（新车道上的坐标）—— 下一个路口从它之后算（12-13：原来按插入点算，拐弯的车把正在拐过的路口当成前方路口，
        // 横向红灯就停在弯道中间，又压着路口让横向也进不来，互相等死）
        void Insert(Lane l, Car car, float s, float past = float.NaN)
        {
            car.s = s; car.ci = NextCross(l, s); car.dirty = true; car.dec = -1;
            if (!float.IsNaN(past)) while (car.ci < l.cross.Length && l.cross[car.ci].s <= past + 0.001f) car.ci++;
            if (l.tier > 0) { car.show = true; car.m = CarMatrix(l, car, l.a + l.dir * s); }   // 远处车道要等推进那帧才重算矩阵：先算好，免得刚拐进来的车闪没几帧
            int i = 0; while (i < l.cars.Count && l.cars[i].s > s) i++;
            l.cars.Insert(i, car);
        }
        // 开到头的车交给下一段（城里 / 远景）；交不出去就停在路口前等
        bool Hand(Lane L, Car c)
        {
            bool mid = c.nxX >= 0;   // 车道中段的路口拐弯：去向定死了，没空位就不拐（交给调用方改成直行）
            var s = c.nx != null && Free(c.nx, c.len, float.NaN, null, true) ? c.nx : mid ? null : Choose(L.next, c.len, false);   // 12-13 已经开进路口的车：不再因“入口附近有敌车”被拦在路口正中（警车左转正要从它这里过，两边等死），进城后照常跟在敌车后面
            if (s == null) return false;
            // 12-13 沿弯道拐过去：从车现在的位置开始（进弯点之前那一小段照直开），出弯点之前的路都算在新车道上
            var pos = L.a + L.dir * c.s; Vector3 node; Node tn; float ox;
            if (mid) { var x = L.cross[c.nxX]; node = x.n.p; tn = x.n; ox = x.s; } else { TryCorner(L.endKey, out node); tn = NodeAt(L.endKey); ox = L.len; }
            bool left = IsLeft(L.dir, s);
            TurnInto(pos, L.dir, node, s, out var t, out var sNow);
            if (!Free(s, c.len, sNow, null, true)) return false;   // 按真正插进去的位置再查一次空位：不空就在进弯点等
            if (s.city != null)
            {
                var (kind, color) = meshKind[c.mesh];
                var m = builder != null ? builder.TrafficCarMesh(kind, color) : null;
                float sc = city.scale;
                var tc = city.Enter(s.city, m, m ? m.bounds.size.z : c.len / sc, sNow, c.v / sc, t);
                if (tc == null) return false;
                CarsIn++; L.outCity = tc; L.outFar = null; L.outX = ox;
                return true;
            }
            c.tr = t; c.tn = tn; c.tax = L.alongF; c.tl = left && t.on; c.nx = null; c.nxX = -1; c.eOff = 0; c.nxv = 1; c.left = false;
            Insert(s.l, c, sNow, s.s); L.outFar = c; L.outFarL = s.l; L.outCity = null; L.outX = ox; L.outU = s.uturn;
            return true;
        }

        /// <summary>自检：通向城里的远景车道 —— 头车停在哪、去向、空位（12-13 查“开出城的车回不来”）</summary>
        public string EntryDebug()
        {
            var sb = new System.Text.StringBuilder(); int nl = 0, wait = 0, empty = 0;
            foreach (var L in lanes)
            {
                bool toCity = false; foreach (var s in L.next) if (s.city != null) toCity = true;
                if (!toCity) continue; nl++;
                if (L.cars.Count == 0) { empty++; continue; }
                var c = L.cars[0]; bool atEnd = L.len - c.s < 0.25f; if (atEnd && c.v < 0.01f) wait++;
                if (sb.Length < 6000)
                {
                    sb.Append($"  len={L.len:F2} n={L.cars.Count} head s={c.s:F2} v={c.v:F3} tier={L.tier} nx={(c.nx == null ? "无" : c.nx.city != null ? "城" : c.nx.uturn ? "掉头" : "远")} ci={c.ci}/{L.cross.Length}");
                    if (L.cross.Length > 0) { var x = L.cross[L.cross.Length - 1]; float now = Time.time; sb.Append($" lastX={x.s:F2} green={Green(L.alongF, now, x.n.off)} busyOther={(L.alongF ? x.n.busyR : x.n.busyF) - now:F1} busySelf={(L.alongF ? x.n.busyF : x.n.busyR) - now:F1}"); }
                    if (L.outFar != null || L.outCity != null) { float oa = OutAhead(L, out bool gone); sb.Append($" out={(L.outFar != null ? "远" : "城")} oa={oa:F2} gone={gone}"); }
                    foreach (var s in L.next) { TryCorner(L.endKey, out var node); TurnInto(L.a + L.dir * c.s, L.dir, node, s, out _, out var sNow); sb.Append($" [{(s.city != null ? "城" : s.uturn ? "掉" : "远")} free={Free(s, c.len)} freeNow={Free(s, c.len, sNow)} sNow={sNow:F2} ss={s.s:F2}]"); }
                    sb.Append('\n');
                }
            }
            var feedSb = new System.Text.StringBuilder();
            foreach (var L in lanes)
            {
                bool toCity = false; foreach (var s in L.next) if (s.city != null) toCity = true;
                if (!toCity) continue;
                int straight = 0, turn = 0, ut = 0;
                foreach (var L2 in lanes) foreach (var s in L2.next) if (s.l == L) { if (s.uturn) ut++; else if (s.w >= 1) straight++; else turn++; }
                feedSb.Append($"{straight}/{turn}/{ut} ");
            }
            return $"进城车道 {nl}，空 {empty}，头车在尽头停着 {wait}\n  每条进城车道的来路（直行/拐弯/掉头）：{feedSb}\n" + sb;
        }

        /// <summary>自检：远景车流整体 —— 车数、在动、停着的头车各卡在哪</summary>
        public string FarDebug()
        {
            int tot = 0, mov = 0, heads = 0, atEnd = 0, red = 0, busy = 0, outBlk = 0, noNx = 0, emptyL = 0; float now = Time.time;
            var hist = new int[4]; var sb = new System.Text.StringBuilder();
            foreach (var L in lanes)
            {
                if (L.cars.Count == 0) { emptyL++; continue; }
                foreach (var c in L.cars) { tot++; if (c.v > 0.01f) mov++; hist[Mathf.Min(L.tier, 3)]++; }
                var h = L.cars[0]; if (h.v > 0.01f) continue; heads++;
                if (L.outFar != null || L.outCity != null) { float oa = OutAhead(L, out bool g); if (!g) { outBlk++; if (sb.Length < 2500) { var e = L.a + L.dir * L.len; string od = L.outFar != null ? $"远 s={L.outFar.s:F2}/{L.outFarL.len:F1} v={L.outFar.v:F2} tr={L.outFar.tr.on} 同道={L.outFarL == L}" : $"城 v={L.outCity.v:F3}"; sb.Append($"  跟交出去 @({e.x:F1},{e.z:F1}) head={h.s:F2}/{L.len:F1} oa={oa:F2} {od}\n"); } continue; } }
                if (h.ci < L.cross.Length) { var x = L.cross[h.ci]; if (!Green(L.alongF, now, x.n.off)) red++; else if ((L.alongF ? x.n.busyR : x.n.busyF) >= now) { busy++; if (sb.Length < 600) sb.Append($"  busy @({x.n.p.x:F1},{x.n.p.z:F1}) n={L.cars.Count}\n"); } else if (L.len - h.s < 0.3f) { atEnd++; if (h.nx == null) noNx++; if (sb.Length < 3000) sb.Append($"  尽头等(路口) @({(L.a + L.dir * L.len).x:F1},{(L.a + L.dir * L.len).z:F1}) nx={(h.nx == null ? "无" : h.nx.city != null ? "城" : h.nx.uturn ? "掉" : "远")} free={(h.nx != null && Free(h.nx, h.len))} tier={L.tier} n={L.cars.Count}\n"); } }
                else if (L.len - h.s < 0.3f) { atEnd++; if (h.nx == null) noNx++; if (sb.Length < 4000) { string ks = ""; foreach (var q in L.next) ks += (q.city != null ? "城" : q.uturn ? "掉" : "远") + (Free(q, h.len) ? "空" : "满") + ","; sb.Append($"  尽头等(拐角) @({(L.a + L.dir * L.len).x:F1},{(L.a + L.dir * L.len).z:F1}) s={L.len - h.s:F2} nx={(h.nx == null ? "无" : h.nx.city != null ? "城" : h.nx.uturn ? "掉" : "远")} next={ks} tier={L.tier} n={L.cars.Count}\n"); } }
            }
            var band = new int[5]; foreach (var L in lanes) foreach (var c in L.cars) { var q = L.a + L.dir * c.s - center; q.y = 0; float d = q.magnitude; band[d < 5 ? 0 : d < 10 ? 1 : d < 20 ? 2 : d < 30 ? 3 : 4]++; }
            sb.Insert(0, $"  分圈 <5m {band[0]} / 5-10 {band[1]} / 10-20 {band[2]} / 20-30 {band[3]} / 30+ {band[4]}  need={cityNeed:F2}\n");
            return $"远景车 {tot}（tier0-3: {hist[0]}/{hist[1]}/{hist[2]}/{hist[3]}），在动 {mov}；空车道 {emptyL}/{lanes.Count}；停着的头车 {heads}：红灯 {red} 路口被横向占 {busy} 跟交出去的车 {outBlk} 尽头等 {atEnd}（没去向 {noNx}）\n" + sb;
        }

        public string LaneDebug(int i)
        {
            if (i < 0 || i >= lanes.Count) return "无";
            var L = lanes[i]; var sb = new System.Text.StringBuilder($"#{i} len={L.len:F2} next={L.next.Count} toCity={(L.toCity != null)} :");
            foreach (var c in L.cars) sb.Append($" [s={c.s:F3} v={c.v:F3} tr={c.tr.on} end={c.tr.end:F3} trv={c.tr.v:F2}]");
            return sb.ToString();
        }
        /// <summary>12-13 诊断：停在交接点出不去的城里车 —— 位置、计划去向、挡路的车</summary>
        public string WaitDebug()
        {
            var sb = new System.Text.StringBuilder(); float sc = city.scale;
            foreach (var kv in exits)
            {
                var L = kv.Key; var e = kv.Value;
                foreach (var c in L.cars)
                {
                    if (c.hidden || c.s < (c.handAt >= 0 ? c.handAt : L.exitS) - 0.001f) continue;
                    sb.Append($"\n城里车 @({c.t.position.x:F2},{c.t.position.z:F2}) s={c.s:F3} exitS={L.exitS:F3} handAt={c.handAt:F3} 去向数={e.next.Count}");
                    bool hp = plan.TryGetValue(c, out var pl);
                    sb.Append(hp ? $" plan=#{lanes.IndexOf(pl.s.l)} uturn={pl.s.uturn}" : " 无plan");
                    foreach (var sx in e.next)
                    {
                        if (sx.l == null) continue;
                        TryCorner(e.key, out var node);
                        TurnInto(c.t.position, L.dir.normalized, node, sx, out var tt, out var sNow);
                        sb.Append($"\n   →#{lanes.IndexOf(sx.l)} s={sx.s:F3} sNow={sNow:F3} free点={Free(sx, c.len * sc, float.NaN, c)} free段={Free(sx, c.len * sc, sNow, c)} W={W(sx):F2} 车:");
                        foreach (var o in sx.l.cars) if (o.s < sx.s + 0.3f) sb.Append($" [s={o.s:F3} v={o.v:F3} tr={o.tr.on}]");
                    }
                }
            }
            return sb.Length == 0 ? "无" : sb.ToString();
        }
        public static VrTraffic Inst;
        /// <summary>12-13 p 附近 r 以内有没有敌方地面车（GameView 设）：路口里有就等，别从它身上开过去</summary>
        public static System.Func<Vector3, float, bool> EnemyNear;
        public bool CarNear(Vector3 p, float r)
        {
            foreach (var L in lanes)
            {
                float t = Mathf.Clamp(Vector3.Dot(p - L.a, L.dir), 0, L.len); var o = L.a + L.dir * t - p; o.y = 0;
                if (o.sqrMagnitude > (r + 0.1f) * (r + 0.1f)) continue;
                foreach (var c in L.cars) { var d = FarPos(c, L) - p; d.y = 0; float rr = r + c.len * 0.5f; if (d.sqrMagnitude < rr * rr) return true; }
            }
            return false;
        }
        void OnEnable() => Inst = this;
        /// <summary>12-13 从 p 朝 f 看：前方 reach 以内、左右 halfW 以内有没有远景车（敌方地面车在城边让车用）</summary>
        public bool CarAhead(Vector3 p, Vector3 f, float reach, float halfW)
        {
            float R = reach + 0.12f;
            foreach (var L in lanes)
            {
                // 车道线段离 p 太远：整条跳过
                float t = Mathf.Clamp(Vector3.Dot(p - L.a, L.dir), 0, L.len); var o = L.a + L.dir * t - p; o.y = 0;
                if (o.sqrMagnitude > R * R) continue;
                foreach (var c in L.cars)
                {
                    var d = FarPos(c, L) - p; float hl = c.len * 0.5f, along = Vector3.Dot(d, f);
                    if (along <= 0 || along > reach + hl) continue;
                    d -= f * along; d.y = 0;
                    if (d.sqrMagnitude < (halfW + hl * 0.45f) * (halfW + hl * 0.45f)) return true;
                }
            }
            return false;
        }
        public string FarNear(Vector3 p, float r)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < lanes.Count; i++) { var L = lanes[i]; foreach (var c in L.cars) { var q = FarPos(c, L); var d = q - p; d.y = 0; if (d.magnitude < r) sb.Append($"\n   远景#{i} ({q.x:F3},{q.z:F3}) dir=({L.dir.x:F2},{L.dir.z:F2}) s={c.s:F3}/{L.len:F1} v={c.v:F3} len={c.len:F3} tr={c.tr.on} toCity={(L.toCity != null)} d={d.magnitude:F3}"); } }
            return sb.ToString();
        }
        /// <summary>12-13 敌车车身从 p0 挪到 p（朝 f，半长半宽 A）会不会压到远景车（新压上，或本来贴着还往里压）</summary>
        public bool CarHit(Vector3 p0, Vector3 p, Vector3 f, Vector2 A)
        {
            foreach (var L in lanes)
            {
                float t = Mathf.Clamp(Vector3.Dot(p - L.a, L.dir), 0, L.len); var o = L.a + L.dir * t - p; o.y = 0;
                if (o.sqrMagnitude > (A.x + 0.2f) * (A.x + 0.2f)) continue;
                foreach (var c in L.cars)
                {
                    var q = FarPos(c, L); var d = q - p; d.y = 0; float hl = c.len * 0.5f, rr = A.x + hl; if (d.sqrMagnitude > rr * rr) continue;
                    var B = new Vector2(hl, hl * 0.45f);
                    if (!Enemies.Overlap(p, f, A, q, L.dir, B)) continue;
                    if (!Enemies.Overlap(p0, f, A, q, L.dir, B) || (p - q).sqrMagnitude < (p0 - q).sqrMagnitude) return true;
                }
            }
            return false;
        }
        static Vector3 FarPos(Car c, Lane l)
        {
            if (c.tr.on && c.s < c.tr.end) { Traffic.EvalTurn(c.tr, c.tr.end - c.s, out var p, out _); return p; }
            return l.a + l.dir * c.s;
        }
        // 刚交出去的那辆车在这条车道上的投影位置（车尾）；离开车道线 6cm 以上 / 开远了 = gone
        float OutAhead(Lane L, out bool gone)
        {
            Vector3 p; float len;
            if (L.outFar != null && L.outFarL.cars.Contains(L.outFar)) { p = FarPos(L.outFar, L.outFarL); len = L.outFar.len; }   // 已经又交给别的车道 / 进城了：位置不再更新，不能再当前车
            else if (L.outCity != null && !L.outCity.hidden && L.outCity.t) { p = L.outCity.t.position; len = L.outCity.len * city.scale; }
            else { gone = true; return 0; }
            var q = p - L.a; float s = Vector3.Dot(q, L.dir), lat = (q - L.dir * s).magnitude;
            gone = lat > 0.06f + len * 0.5f || s > L.outX + 0.4f || s < L.outX - 0.25f;
            if (L.outU && L.outFar != null && L.outFar.tr.on && L.outFarL.cars.Contains(L.outFar)) gone = false;   // 还在掉头弯里：横向已经偏到对向车道了，车尾还扫着原车道   // 12-13 掉头的车会沿对向车道往回开（横向一直很近、永远开不到前面），落到尽头后面就不算前车 —— 原来后车一直跟着它，整条进城车道堵死
            return s - len * 0.5f;
        }
        /// <summary>城里车道：刚开出城的那辆车（现在是远景的车）投影在这条城里车道上的车尾坐标（城里单位）；走远了 = float.MaxValue</summary>
        public float Ahead(Traffic.Lane L)
        {
            if (!lastOut.TryGetValue(L, out var o)) return float.MaxValue;
            if (!o.l.cars.Contains(o.c)) { lastOut.Remove(L); return float.MaxValue; }
            var p = FarPos(o.c, o.l); var d = L.dir.normalized; var b = CityW(L, 0);
            float s = Vector3.Dot(p - b, d), lat = ((p - b) - d * s).magnitude, sx = Vector3.Dot(CityW(L, L.exitS) - b, d);
            if (lat > 0.06f + o.c.len * 0.5f || s > sx + 0.4f || s < sx - 0.25f) { lastOut.Remove(L); return float.MaxValue; }   // 同 OutAhead：掉头往回开的不算前车
            return (s - o.c.len * 0.5f) / city.scale;
        }
        void PlanNext(Lane L, Car c)
        {
            c.nx = Choose(L.next, c.len, false); c.nxX = -1; c.left = false;
            if (c.nx == null) { c.eOff = 0; c.nxv = 1; return; }
            c.left = IsLeft(L.dir, c.nx);
            TryCorner(L.endKey, out var node);
            c.eOff = PlanOff(L.a + L.dir * L.len, L.dir, node, c.nx, out c.nxv);
        }
        static int NextCross(Lane l, float s) { int i = 0; while (i < l.cross.Length && l.cross[i].s - StopBack < s) i++; return i; }
        // 红绿灯：周期 9 秒，竖向（沿 F）放行 0～3.9 秒，横向 4.5～8.4 秒，其余全红（清空路口）
        static bool Green(bool alongF, float t, float off)
        {
            float x = Mathf.Repeat(t + off, Period);
            return alongF ? x < 3.9f : x >= 4.5f && x < 8.4f;
        }

        void Update()
        {
            if (lanes.Count == 0) return;
            double tStart = Time.realtimeSinceStartupAsDouble;
            if (Traffic.Halt && !Frozen) { jamT += Mathf.Min(Time.deltaTime, 0.1f); if (jamT > 5.8f) Jammed = true; } else if (!Traffic.Halt) { jamT = 0; Jammed = false; }
            bool stopNow = Frozen || Jammed;
            float dt = stopNow ? 0 : Mathf.Min(Time.deltaTime, 0.1f), now = Time.time;
            if ((Time.frameCount & 31) == 0) UpdateCityNeed();
            var cam = Camera.main; Vector3 cp = cam ? cam.transform.position : center, cf = cam ? cam.transform.forward : Vector3.forward;
            float far2 = (fogFar + 2) * (fogFar + 2);
            foreach (var b in batch) b.Clear(); foreach (var b in batchLow) b.Clear();
            float low2 = LowFrom * LowFrom;
            int fr = Time.frameCount;
            var fh = new Vector3(cf.x, 0, cf.z); bool cullH = fh.sqrMagnitude > 0.04f;   // 几乎正低头 / 正抬头时不按水平方向剔
            if (cullH) fh.Normalize();
            var rh = new Vector3(fh.z, 0, -fh.x);
            foreach (var L in lanes)
            {
                var cars = L.cars; int n = cars.Count;
                L.acc += dt;
                bool step = !stopNow && (L.tier == 0 || ((fr + L.phase) & ((1 << L.tier) - 1)) == 0);
                float sdt = L.acc; if (step) L.acc = 0;
                for (int k = 0; step && k < n; k++)
                {
                    var c = cars[k];
                    float sdt1 = sdt;
                    if (L.tier == 0)
                    {
                        // 近处车道上的车也按自己离城中心多远分档：一条通到雾里的长路，只有脚边那段每帧推进
                        c.acc += dt;
                        float ds = c.s - L.sc, d2 = ds * ds + L.h2;
                        int ct = d2 < 81 ? 0 : d2 < 324 ? 1 : d2 < 900 ? 2 : 3;
                        if (ct > 0 && ((fr + c.ph) & ((1 << ct) - 1)) != 0) continue;
                        sdt1 = c.acc; c.acc = 0;
                    }
                    c.dirty = true;
                    // 前车；最前面那辆一直开到车道尽头（再交给下一段）
                    float limit = k == 0 ? L.len + 1 : cars[k - 1].s - (cars[k - 1].len + c.len) * 0.5f - Gap;
                    if ((L.outFar != null || L.outCity != null) && c.s < L.outX && (k == 0 || cars[k - 1].s >= L.outX))   // 路口前第一辆车：把刚从这个路口拐走的车当前车
                    {
                        float a = OutAhead(L, out bool gone);
                        if (gone) { L.outFar = null; L.outCity = null; } else limit = Mathf.Min(limit, a - c.len * 0.5f - Gap);
                        if (!gone && L.outU && L.outFar != null && L.outFar.tr.on) limit = Mathf.Min(limit, L.outX - StopBack - c.len * 0.5f);   // 12-13 前车在掉头：弯很急、车尾会扫回原车道，后车在停止线前等它拐完
                    }
                    // 车道尽头不是路口（城边 / 拐角，没有停止线）：尽头有敌方地面车也在线前等
                    if (k == 0 && L.tier == 0 && EnemyNear != null && (L.cross.Length == 0 || L.cross[L.cross.Length - 1].s < L.len - 0.001f))
                    {
                        float st = L.len - StopBack - c.len * 0.5f;
                        if (c.s <= st + 0.002f && st - c.s < 0.2f && TryCorner(L.endKey, out var ep) && EnemyNear(ep, 0.07f)) limit = Mathf.Min(limit, st);
                    }
                    // 开到车道尽头前先选好去向（尽头是路口的在停止线前选，见下面；不是路口的 —— 拐角 / 雾外断头路 —— 离尽头 0.3 内选）
                    if (k == 0 && c.nx == null && L.len - c.s < 0.3f && (L.cross.Length == 0 || L.cross[L.cross.Length - 1].s < L.len - 0.001f)) PlanNext(L, c);
                    // 12-13 尽头没有停止线的（城边直通 / 拐角 / 断头路）：到线前去向还没着落（进城车道满了、戒严）就停在线前等 —— 原来一路开到路口正中再交接，交不出去就停在路口里，敌车掉头扫过来压在它身上
                    if (k == 0 && (L.cross.Length == 0 || L.cross[L.cross.Length - 1].s < L.len - 0.001f))
                    {
                        float st = L.len - StopBack - c.len * 0.5f;
                        if (c.s <= st + 0.002f && st - c.s < 0.2f) { if (c.nx == null || !Free(c.nx, c.len)) PlanNext(L, c); if (c.nx == null) limit = Mathf.Min(limit, st); }
                    }
                    // 红灯：停在路口停止线前（已经过了停止线的照常开出路口）；车道尽头的路口还要下一段有空位才进
                    if (c.ci < L.cross.Length)
                    {
                        var x = L.cross[c.ci]; float stop = x.s - StopBack - c.len * 0.5f;
                        // 12-13 车道中段的路口：快到时决定一次 直行（权重 1）还是拐弯（每个 0.5，城里缺车时往城的方向加权）
                        if (x.turns != null && c.dec != c.ci && c.nx == null && stop - c.s < 0.25f)
                        {
                            c.dec = c.ci; float ws = 1; foreach (var q in x.turns) ws += W(q);
                            float r = Rf(0, ws) - 1;
                            if (r > 0) foreach (var q in x.turns) { r -= W(q); if (r <= 0) { if (Free(q, c.len)) { c.nx = q; c.nxX = c.ci; c.eOff = PlanOff(L.a + L.dir * x.s, L.dir, x.n.p, q, out c.nxv); c.left = IsLeft(L.dir, q); } break; } }
                        }
                        if (stop >= c.s - 0.002f)
                        {
                            bool go = (x.kind == 0 ? Open(x.n, L.alongF, now) : x.kind == 1 ? (L.alongF ? x.n.busyR : x.n.busyF) < now : YieldOk(x.n, L.alongF, now)) && !(L.tier == 0 && EnemyNear != null && stop - c.s < 0.2f && EnemyNear(x.n.p, 0.07f));
                            // 12-13 别堵路口（远景也一样）：前车停在路口刚出去的地方、自己开进去车尾出不了路口（路口远边 x.s + 0.08）就在线前等 —— 原来几个街区一圈互相把车尾留在对方路口里，整片远景慢慢锁死
                            if (go && k > 0 && x.s < L.len - 0.001f) { var f = cars[k - 1]; if (f.v < 0.7f * f.cruise && f.s - (f.len + c.len) * 0.5f - Gap < x.s + 0.08f + c.len * 0.5f) go = false; }
                            if (go && k == 0 && x.s >= L.len - 0.001f && stop - c.s < 0.2f) { if (c.nx == null || !Free(c.nx, c.len)) PlanNext(L, c); go = c.nx != null; }
                            // 中段要拐的：到线时目标车道没空位 / 左转有对向来车 —— 改成直行
                            if (c.nxX == c.ci && stop - c.s < 0.2f && (!Free(c.nx, c.len) || (c.left && Oncoming(x.n, L.dir)))) { c.nx = null; c.nxX = -1; c.eOff = 0; c.nxv = 1; c.left = false; }
                            // 尽头左转：对向有来车就在线前等；对向有车正在左转 / 有左转的车压在路口里，直行的也别进
                            if (go && c.left && c.nxX < 0 && x.s >= L.len - 0.001f && Oncoming(x.n, L.dir)) go = false;
                            if (go && (L.alongF ? x.n.leftF : x.n.leftR) >= now && !c.left) go = false;
                            if (!go) limit = Mathf.Min(limit, stop);
                        }
                    }
                    float room = limit - c.s;
                    float cap = c.cruise;
                    if (c.tr.on) cap *= c.tr.v;                                                                           // 在弯里：减速拐
                    else if (c.nx != null && (k == 0 || c.nxX >= 0)) cap *= Mathf.Lerp(c.nxv, 1, Mathf.Clamp01((TurnS(L, c) + c.eOff - c.s) / 0.15f));   // 快到进弯点：提前减速
                    float want = cap * Mathf.Clamp01((room - 0.01f) / 0.14f);
                    if (Traffic.Halt && jamT > 1.8f + (c.ph & 7) * 0.38f) want = 0;   // 12-18 战时远景陆续刹停成堵死车龙
                    c.v = Mathf.MoveTowards(c.v, want, (want < c.v && Traffic.Halt ? Accel * 2.2f : Accel) * sdt1);
                    c.s += Mathf.Min(c.v * sdt1, Mathf.Max(0, room));
                    if (c.tr.on && c.s >= c.tr.end) c.tr.on = false;
                    if (c.ci < L.cross.Length && c.s > L.cross[c.ci].s - StopBack) c.ci++;
                    // 路口占用：过了停止线、车尾还没出路口的，和正在拐弯的
                    if (c.ci > 0) { var x = L.cross[c.ci - 1]; if (c.s - c.len * 0.5f < x.s + 0.08f) Mark(x.n, L.alongF, now + 0.25f); }
                    if (c.tr.on && c.tn != null) { Mark(c.tn, c.tax, now + 0.25f); if (c.tl) MarkLeft(c.tn, c.tax, now + 0.25f); }
                    if (c.left && c.nx != null && c.s > TurnS(L, c) - StopBack - c.len * 0.5f + 0.002f) MarkLeft(c.nxX >= 0 ? L.cross[c.nxX].n : NodeAt(L.endKey), L.alongF, now + 0.25f);   // 过了停止线、还没拐的左转车
                    if (c.nxX >= 0 && c.s >= L.cross[c.nxX].s + c.eOff) (handMid ??= new()).Add(c);
                }
                // 中段路口到进弯点的：交给横向车道；交不出去（目标车道刚被占）就直行
                if (handMid != null && handMid.Count > 0)
                {
                    foreach (var c in handMid) { if (Hand(L, c)) cars.Remove(c); else { c.nx = null; c.nxX = -1; c.eOff = 0; c.nxv = 1; c.left = false; } }
                    handMid.Clear();
                }
                // 开到头：交给下一段（城里 / 远景）
                while (cars.Count > 0 && cars[0].nxX < 0 && cars[0].s >= L.len + (cars[0].nx != null ? cars[0].eOff : 0))
                {
                    var c = cars[0];
                    if (Hand(L, c)) { cars.Remove(c); continue; }
                    c.s = L.len + (c.nx != null ? c.eOff : 0); c.v = 0; break;
                }
                n = cars.Count; if (n == 0) continue;
                // 9m 外的车道：只在推进的那一帧重算每辆车的矩阵（一定是低模），其余帧直接用上次的（省掉逐车计算）
                if (L.tier > 0 && (step || !L.drawn))
                {
                    L.drawn = true;
                    foreach (var c in cars) { var p = L.a + L.dir * c.s; c.show = (p - cp).sqrMagnitude <= far2; if (c.show) c.m = CarMatrix(L, c, p); }
                }
                // 画：整条车道两头都在身后 / 都在视野同一侧外面，整条跳过（不用一辆辆判断）
                if (cullH)
                {
                    Vector3 e0 = L.a - cp, e1 = L.a + L.dir * L.len - cp; e0.y = 0; e1.y = 0;
                    float f0 = Vector3.Dot(e0, fh), f1 = Vector3.Dot(e1, fh), r0 = Vector3.Dot(e0, rh), r1 = Vector3.Dot(e1, rh);
                    if (f0 < -1.5f && f1 < -1.5f) continue;
                    if ((r0 > 1.6f * Mathf.Max(f0, 0) + 1.5f && r1 > 1.6f * Mathf.Max(f1, 0) + 1.5f) || (-r0 > 1.6f * Mathf.Max(f0, 0) + 1.5f && -r1 > 1.6f * Mathf.Max(f1, 0) + 1.5f)) continue;   // 两头都在水平约 58° 以外的同一侧
                }
                if (L.tier > 0) { foreach (var c in cars) if (c.show && InView(c, cp, cf)) batchLow[c.mesh].Add(c.m); continue; }
                foreach (var c in cars)
                {
                    float sq = c.s - L.sc;
                    if (sq * sq + L.h2 >= 81)   // 9m 外：一定是低模，矩阵只在这辆车推进过以后重算
                    {
                        if (c.dirty) { c.dirty = false; var q = L.a + L.dir * c.s; c.show = (q - cp).sqrMagnitude <= far2; if (c.show) c.m = CarMatrix(L, c, q); }
                        if (c.show && InView(c, cp, cf)) batchLow[c.mesh].Add(c.m);
                        continue;
                    }
                    var p = L.a + L.dir * c.s;
                    var d = p - cp; float dd = d.sqrMagnitude;
                    if (dd > far2) continue;
                    float fw = Vector3.Dot(d, cf); if (fw < 0 && dd > 2.25f) continue;                       // 背后的车
                    if (fw * fw < 0.06f * dd && dd > 2.25f) continue;                                         // 视野外侧（约 76° 以外）
                    (dd > low2 ? batchLow : batch)[c.mesh].Add(CarMatrix(L, c, p));
                }
            }
            if (city != null && !stopNow)
            {
                float sc = city.scale;
                foreach (var kv in exits)
                {
                    var L = kv.Key; bool af = Mathf.Abs(Vector3.Dot(L.dir.normalized, F)) > 0.7f; Node n = null;
                    foreach (var c in L.cars) if (!c.hidden && c.s > L.exitS - 0.13f / sc) { n ??= NodeAt(kv.Value.key); Mark(n, af, now + 0.25f); }
                }
                foreach (var (L, key, af) in entries)
                    foreach (var c in L.cars) if (!c.hidden && c.tr.on) { Mark(NodeAt(key), af, now + 0.25f); break; }
            }
            var rp = new RenderParams(mat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, layer = gameObject.layer, worldBounds = new Bounds(center, Vector3.one * 200) };
            for (int q = 0; q < meshes.Count; q++)
            {
                if (batch[q].Count > 0 && meshes[q]) Graphics.RenderMeshInstanced(rp, meshes[q], 0, batch[q]);
                if (batchLow[q].Count > 0 && lows[q]) Graphics.RenderMeshInstanced(rp, lows[q], 0, batchLow[q]);
            }
            AvgMs = Mathf.Lerp(AvgMs, (float)((Time.realtimeSinceStartupAsDouble - tStart) * 1000), 0.05f);
        }
        /// <summary>闭眼期间悄悄拿掉线段 a→b 附近 r 内的车（1-2 开场警车从城外开进来，起点那段路先清空，免得和民用车叠在一起）</summary>
        public void Clear(Vector3 a, Vector3 b, float r)
        {
            var ab = b - a; float l2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
            foreach (var L in lanes)
                L.cars.RemoveAll(c => { var p = L.a + L.dir * c.s; var q = a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2); return (p - q).sqrMagnitude < r * r; });
        }
        // 缓存矩阵的车：用矩阵里的位置做视野剔除（背后 / 视野约 76° 以外的不交给显卡）
        static bool InView(Car c, Vector3 cp, Vector3 cf)
        {
            float dx = c.m.m03 - cp.x, dy = c.m.m13 - cp.y, dz = c.m.m23 - cp.z, fw = dx * cf.x + dy * cf.y + dz * cf.z;
            return fw > 0 && fw * fw >= 0.06f * (dx * dx + dy * dy + dz * dz);
        }
        static Matrix4x4 CarMatrix(Lane L, Car c, Vector3 p)
        {
            if (c.tr.on && c.s < c.tr.end)
            {
                // 12-13 在弯里：沿弯道摆（掉头的弯道本身就是往左兜的 U 形，不会翻车）
                Traffic.EvalTurn(c.tr, c.tr.end - c.s, out var q, out var f);
                return Matrix4x4.TRS(q, Quaternion.LookRotation(f, Vector3.up), Vector3.one);
            }
            var m = L.rot; m.m03 = p.x; m.m13 = p.y; m.m23 = p.z; return m;
        }
        /// <summary>自检（TrafficAudit）：center 半径 r 以内每辆车的位置 / 朝向 / 长 / 宽、是不是正在转弯</summary>
        public void DebugCars(List<(Vector3 p, Vector3 f, float len, float wid, bool turning, string info)> o, Vector3 center, float r)
        {
            foreach (var L in lanes) foreach (var c in L.cars)
            {
                var m = CarMatrix(L, c, L.a + L.dir * c.s); var p = new Vector3(m.m03, m.m13, m.m23);
                if ((p - center).sqrMagnitude > r * r) continue;
                var mh = meshes[c.mesh]; float wid = mh ? mh.bounds.size.x : c.len * 0.42f;
                string nxs = c.nx == null ? "-" : c.nx.city != null ? "城里" : "远景";
                o.Add((p, new Vector3(m.m02, m.m12, m.m22), c.len, wid, c.tr.on && c.s < c.tr.end, $"远景 车道#{lanes.IndexOf(L)} dir=({L.dir.x:F1},{L.dir.z:F1}) s={c.s:F3}/{L.len:F2} v={c.v:F3} 弯={c.tr.on} 弯末={c.tr.end:F3} 弯限={c.tr.v:F2} 去向={nxs} eOff={c.eOff:F3}"));
            }
        }
        public int Visible { get { int n = 0; foreach (var b in batch) n += b.Count; return n; } }
        public int VisibleLow { get { int n = 0; foreach (var b in batchLow) n += b.Count; return n; } }
        public int Stopped { get { int n = 0; foreach (var l in lanes) foreach (var c in l.cars) if (c.v < 0.01f) n++; return n; } }
        public int Total { get { int n = 0; foreach (var l in lanes) n += l.cars.Count; return n; } }

        // ───────── 远处的低模车：按这辆车（简化模型）的长宽高搭 ─────────
        // 色板格：车身 = color，9 车窗，10 轮胎（底盘），11 车头灯，12 尾灯（自发光）。车头朝 +Z、车底在 y = 0
        static Mesh LowCar(Bounds b, string kind, int color)
        {
            var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var T = new List<int>();
            Vector2 Cell(int i) => new Vector2((i + 0.5f) / 16f, 0.5f);
            void Quad(Vector3 a, Vector3 bb, Vector3 c, Vector3 d, int cell)   // 从外面看逆时针 a b c d（Unity 正面 = 顺时针 → 这里按 a d c b 出三角）
            {
                var n = Vector3.Cross(bb - a, d - a).normalized; int o = V.Count;
                V.Add(a); V.Add(bb); V.Add(c); V.Add(d); for (int i = 0; i < 4; i++) { N.Add(-n); U.Add(Cell(cell)); }
                T.Add(o); T.Add(o + 3); T.Add(o + 2); T.Add(o); T.Add(o + 2); T.Add(o + 1);
            }
            // 一个盒子（顶面可以比底面窄：车舱做成梯形）；faces 按 前 后 左 右 顶 的色板格，-1 = 不出这个面
            void Box(float z0, float z1, float y0, float y1, float w0, float w1, float zt0, float zt1, int front, int back, int side, int top)
            {
                Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
                Vector3 b0 = P(-w0, y0, z0), b1 = P(w0, y0, z0), b2 = P(w0, y0, z1), b3 = P(-w0, y0, z1);
                Vector3 t0 = P(-w1, y1, zt0), t1 = P(w1, y1, zt0), t2 = P(w1, y1, zt1), t3 = P(-w1, y1, zt1);
                if (front >= 0) Quad(b2, b3, t3, t2, front);   // +Z
                if (back >= 0) Quad(b0, b1, t1, t0, back);     // -Z
                if (side >= 0) { Quad(b1, b2, t2, t1, side); Quad(b3, b0, t0, t3, side); }
                if (top >= 0) Quad(t3, t0, t1, t2, top);
            }
            float L = b.size.z, W = b.size.x * 0.5f, H = b.size.y, zc = b.center.z, za = zc - L * 0.5f, zb = zc + L * 0.5f;
            bool tall = kind == "bus" || kind == "van";
            float bodyTop = tall ? 0.42f : 0.55f;
            Box(za + L * 0.05f, zb - L * 0.05f, H * 0.04f, H * 0.24f, W * 0.86f, W * 0.86f, za + L * 0.05f, zb - L * 0.05f, -1, -1, 10, -1);   // 底盘 / 轮子（黑）
            Box(za, zb, H * 0.2f, H * bodyTop, W, W, za, zb, color, color, color, color);                                                  // 车身
            // 车舱：轿车 / 跑车在中间偏后，皮卡只有前半截，大车几乎整车长；侧面是车窗，顶是车身色
            float c0 = kind == "pickup" ? za + L * 0.38f : tall ? za + L * 0.04f : za + L * 0.22f;
            float c1 = kind == "pickup" ? zb - L * 0.2f : tall ? zb - L * 0.04f : zb - L * 0.25f;
            float inset = tall ? 0.02f : 0.12f;
            Box(c0, c1, H * bodyTop, H, W * 0.92f, W * 0.82f, c0 + L * inset, c1 - L * inset * 0.6f, 9, 9, 9, color);
            // 车灯：车头两块白、车尾两块红（略凸出车身表面，不和车身打架）
            float ly0 = H * 0.3f, ly1 = H * 0.42f, lx0 = W * 0.55f, lx1 = W * 0.92f, e = 0.0004f;
            foreach (float sx in new[] { -1f, 1f })
            {
                float lo = Mathf.Min(sx * lx0, sx * lx1), hi = Mathf.Max(sx * lx0, sx * lx1);   // 顶点顺序和车身的前 / 后面一致（前面 x 从大到小，后面从小到大），两侧的灯都朝外
                Quad(new Vector3(hi, ly0, zb + e), new Vector3(lo, ly0, zb + e), new Vector3(lo, ly1, zb + e), new Vector3(hi, ly1, zb + e), 11);
                Quad(new Vector3(lo, ly0, za - e), new Vector3(hi, ly0, za - e), new Vector3(hi, ly1, za - e), new Vector3(lo, ly1, za - e), 12);
            }
            var m = new Mesh { name = $"vrcar_low_{kind}_{color}" };
            m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, U); m.SetTriangles(T, 0); m.RecalculateBounds(); m.UploadMeshData(true);
            return m;
        }
        void OnDestroy()
        {
            if (mat) Destroy(mat);
            foreach (var m in meshes) if (m) Destroy(m); foreach (var m in lows) if (m) Destroy(m);
            if (city) { city.exchange = null; city.flowing = false; }
        }
    }
}
