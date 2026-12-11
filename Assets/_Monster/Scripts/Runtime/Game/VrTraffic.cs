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
    public class VrTraffic : MonoBehaviour, Traffic.IExchange
    {
        public Material mat;
        /// <summary>进场黑屏时 true（VrEntry 设）：车停在原地照样画</summary>
        public static bool Frozen;
        /// <summary>自检用：开进城 / 开出城的车数</summary>
        public static int CarsIn, CarsOut;
        /// <summary>自检用：每帧更新耗时（毫秒，滑动平均）</summary>
        public static float AvgMs;
        class Node { public float off; }
        class Cross { public float s; public Node n; }
        class Car { public float s, v, len, cruise; public int mesh, ci; public float tk = 1; public Vector3 fp, fd; public Matrix4x4 m; public bool show, dirty = true; public float acc; public int ph; }
        class Succ { public Lane l; public float s, w; public Traffic.Lane city; public bool uturn; }
        class Lane
        {
            public Vector3 a, dir; public float len, acc; public int tier, phase; public float sc, h2; public Matrix4x4 rot; public bool alongF, drawn;
            public Cross[] cross; public List<Car> cars = new(); public long endKey;
            public readonly List<Succ> next = new();
        }
        readonly List<Lane> lanes = new();
        readonly List<Mesh> meshes = new(), lows = new(); readonly List<float> meshLen = new();
        readonly List<List<Matrix4x4>> batch = new(), batchLow = new();
        readonly List<(string kind, int color)> meshKind = new(); readonly Dictionary<(string, int), int> meshIdx = new();
        readonly Dictionary<long, List<(Lane l, int m)>> from = new();   // 格点 → 从这里开出去的车道（车道上第 m 个格点）
        readonly Dictionary<long, int> touch = new();                      // 格点 → 经过它的路的方向（1 = 沿 F，2 = 沿 R，3 = 都有 = 路口）
        readonly Dictionary<long, Node> nodes = new();
        // 和城里车流交接
        Traffic city; CityBuilder builder;
        readonly Dictionary<Traffic.Lane, (long key, List<Succ> next)> exits = new();
        const float LowFrom = 7, LaneOff = 0.05f, Gap = 0.03f, Accel = 0.12f, Period = 9f, StopBack = 0.11f, TurnLen = 0.14f;
        float fogFar = 42, P; int NN; Vector3 center, R, F;
        System.Random rnd;
        float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        static long Key(int x, int y) => (x + 16) * 100000L + (y + 16);
        Vector3 Corner(int x, int y) => center + R * ((x + 0.5f - NN) * P) + F * ((y + 0.5f - NN) * P);
        Node NodeAt(long k)
        {
            if (nodes.TryGetValue(k, out var n)) return n;
            uint h = (uint)(k * 2654435761L) ^ 0x9e3779b9u; h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12;
            return nodes[k] = new Node { off = (h & 0xffff) / 65535f * Period };
        }

        /// <summary>owner：街区编号格子（size = 2·NN+1，格子 (i, j) 的中心 = c + R·(i−NN)·P + F·(j−NN)·P）；城区自己是编号 1（里面没有路，路归城里的车流）</summary>
        public void Build(Vector3 c, Vector3 R, Vector3 F, float P, float road, int NN, int[,] owner, Color fog, float far, int seed)
        {
            center = c; this.R = R; this.F = F; this.P = P; this.NN = NN; fogFar = far; Frozen = false; CarsIn = CarsOut = 0;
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
                    if (touch.TryGetValue(key, out var f) && f == 3) xs.Add(new Cross { s = m * P, n = NodeAt(key) });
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
                    }
                }
                // 起点：后面紧挨着的格点 —— 开到这个格点的远景车道都可以接进来
                var ps = W(L.s0) - right * LaneOff; long ks = KeyNear(ps);
                if (touch.ContainsKey(ks) && TryCorner(ks, out var cs))
                {
                    float d = Vector3.Dot(ps - cs, dir), lat = Vector3.Dot(cs - ps, right);
                    if (d > -0.02f && d < 0.15f && Mathf.Abs(lat) < 0.03f)
                    {
                        L.enterS = L.s0 - d / sc; nIn++;
                        foreach (var l in lanes)
                            if (l.endKey == ks) { float dd = Vector3.Dot(dir, l.dir); l.next.Add(new Succ { city = L, s = L.enterS, w = dd > 0.9f ? 2f : dd < -0.9f ? 0 : 1f, uturn = dd < -0.9f }); }   // 进城的权重加倍：城里一直有车（开出城的多，不然会慢慢变空）
                    }
                }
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
            if (touch.TryGetValue(e.key, out var f) && f == 3 && !Green(alongF, Time.time, NodeAt(e.key).off)) return false;   // 城边是路口才看灯（一般是直通）
            return Choose(e.next, c.len * city.scale, false) != null;
        }
        // 城里的车开过城边路口中心：变成这里的一辆车接着开（同一种车型 / 颜色、同一个位置和速度，转弯从它原来的位置和朝向平滑转过来）
        public void Exit(Traffic.Lane L, Traffic.Car c)
        {
            if (!exits.TryGetValue(L, out var e)) return;
            int mi = 0; var mf = c.t.GetComponent<MeshFilter>();
            var nm = mf && mf.sharedMesh ? mf.sharedMesh.name.Split('_') : null;   // car_<车型>_<颜色>
            if (nm != null && nm.Length >= 3 && int.TryParse(nm[nm.Length - 1], out var col)) { int q = MeshIndex(nm[1], col); if (q >= 0) mi = q; }
            float sc = city.scale;
            var car = new Car { ph = Random.Range(0, 8), v = c.v * sc, cruise = Mathf.Max(0.05f, c.cruise * Traffic.Vmax * sc), len = meshLen[mi], mesh = mi, tk = 0, fp = c.t.position, fd = L.dir.normalized };
            var s = Choose(e.next, car.len, false) ?? Choose(e.next, car.len, true);
            if (s == null || s.l == null) return;
            Insert(s.l, car, s.s + Mathf.Max(0, c.s - L.exitS) * sc); CarsOut++;
        }

        // 下一段挑一条（有空位的里面按权重随机：直行 1、转弯 0.5；掉头只在别的路都走不了时 —— 雾外的断头路，或城边进不了城：星级高了城里“戒严”，开到城边的车掉头开走）
        readonly List<Succ> pick = new();
        Succ Choose(List<Succ> list, float len, bool force)
        {
            pick.Clear(); float ws = 0;
            foreach (var s in list) if (!s.uturn && (force || Free(s, len))) { pick.Add(s); ws += s.w; }
            if (pick.Count == 0) foreach (var s in list) if (s.uturn && (force || Free(s, len))) { pick.Add(s); ws += 1; }
            if (pick.Count == 0) return null;
            float r = Rf(0, ws);
            foreach (var s in pick) { r -= s.uturn ? 1 : s.w; if (r <= 0) return s; }
            return pick[pick.Count - 1];
        }
        bool Free(Succ s, float len)
        {
            if (s.city != null)
            {
                if (city == null || Frozen) return false;
                bool spare = false; float sc = city.scale;
                foreach (var o in s.city.cars)
                {
                    if (o.hidden) { if (o.rank < 0) o.rank = Random.value; if (o.rank <= Traffic.Keep) spare = true; continue; }
                    if (Mathf.Abs(o.s - s.s) * sc < (o.len * sc + len) * 0.5f + Gap * 2) return false;
                }
                return spare;
            }
            foreach (var o in s.l.cars) if (Mathf.Abs(o.s - s.s) < (o.len + len) * 0.5f + Gap) return false;
            return true;
        }
        void Insert(Lane l, Car car, float s)
        {
            car.s = s; car.ci = NextCross(l, s); car.dirty = true;
            if (l.tier > 0) { car.show = true; car.m = CarMatrix(l, car, l.a + l.dir * s); }   // 远处车道要等推进那帧才重算矩阵：先算好，免得刚拐进来的车闪没几帧
            int i = 0; while (i < l.cars.Count && l.cars[i].s > s) i++;
            l.cars.Insert(i, car);
        }
        // 开到头的车交给下一段（城里 / 远景）；交不出去就停在路口前等
        bool Hand(Lane L, Car c)
        {
            var s = Choose(L.next, c.len, false);
            if (s == null) return false;
            float over = c.s - L.len;
            if (s.city != null)
            {
                var (kind, color) = meshKind[c.mesh];
                var m = builder != null ? builder.TrafficCarMesh(kind, color) : null;
                float sc = city.scale;
                var tc = city.Enter(s.city, m, m ? m.bounds.size.z : c.len / sc, s.s + over / sc, c.v / sc);
                if (tc == null) return false;
                tc.tk = 0; tc.fp = L.a + L.dir * L.len; tc.fr = Quaternion.LookRotation(L.dir, Vector3.up); CarsIn++;
                return true;
            }
            c.tk = 0; c.fp = L.a + L.dir * L.len; c.fd = L.dir;
            Insert(s.l, c, s.s + over);
            return true;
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
            float dt = Frozen ? 0 : Mathf.Min(Time.deltaTime, 0.1f), now = Time.time;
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
                bool step = !Frozen && (L.tier == 0 || ((fr + L.phase) & ((1 << L.tier) - 1)) == 0);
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
                    // 红灯：停在路口停止线前（已经过了停止线的照常开出路口）；车道尽头的路口还要下一段有空位才进
                    if (c.ci < L.cross.Length)
                    {
                        var x = L.cross[c.ci]; float stop = x.s - StopBack - c.len * 0.5f;
                        if (stop >= c.s - 0.002f)
                        {
                            bool go = Green(L.alongF, now, x.n.off);
                            if (go && k == 0 && x.s >= L.len - 0.001f && stop - c.s < 0.2f) go = Choose(L.next, c.len, false) != null;
                            if (!go) limit = Mathf.Min(limit, stop);
                        }
                    }
                    float room = limit - c.s;
                    float want = c.cruise * Mathf.Clamp01((room - 0.01f) / 0.14f);
                    c.v = Mathf.MoveTowards(c.v, want, Accel * sdt1);
                    c.s += Mathf.Min(c.v * sdt1, Mathf.Max(0, room));
                    if (c.tk < 1) c.tk = Mathf.Min(1, c.tk + c.v * sdt1 / TurnLen);
                    if (c.ci < L.cross.Length && c.s > L.cross[c.ci].s - StopBack) c.ci++;
                }
                // 开到头：交给下一段（城里 / 远景）
                while (cars.Count > 0 && cars[0].s >= L.len)
                {
                    var c = cars[0];
                    if (Hand(L, c)) { cars.Remove(c); continue; }
                    c.s = L.len; c.v = 0; break;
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
            if (c.tk < 1)
            {
                // 刚转过路口：从上一段的位置 / 朝向平滑过来
                // 在水平面里按带符号的角度转（掉头是 180°，Slerp 两个正相反的方向会随便挑一根轴、把车翻过来）；掉头一律往左打（靠右行驶）
                float e = c.tk * c.tk * (3 - 2 * c.tk);
                float ang = Vector3.SignedAngle(c.fd, L.dir, Vector3.up); if (Mathf.Abs(ang) > 179f) ang = -180f;
                var dir = Quaternion.AngleAxis(ang * e, Vector3.up) * c.fd;
                return Matrix4x4.TRS(Vector3.Lerp(c.fp, p, e), Quaternion.LookRotation(dir, Vector3.up), Vector3.one);
            }
            var m = L.rot; m.m03 = p.x; m.m13 = p.y; m.m23 = p.z; return m;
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
