// 追兵：全部是无人军用载具，没有人类。每种都是多部件的（坦克 = 底盘 + 炮塔 + 炮管……），逻辑层给出 aim / launcher 等状态，表现层据此转动部件。
// 地面单位沿城区里的道路网行驶；飞行单位在玩家头部周围飞。和原型 src/logic/enemies.js 一致。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class EType
    {
        public int stars, hp; public float speed, r; public bool ground, fly, fixedPos, boss; public string onlyZone, label;
    }

    public enum EState { Move, Held, Dead }

    public class Enemy
    {
        public int id, hp, maxHp; public string type; public float t;
        public Vector3 pos, vel, fwd = Vector3.right, up = Vector3.up;
        public Vector3? aim; public float launcher, cd;
        public Vector3? muzzle; public Vector3 muzzleDir;   // 表现层每帧写：发射管口的世界位置 / 朝向（导弹从这里出）
        public EState state = EState.Move; public bool dead; public float stagger, guard = 1;
        public bool parked;   // 停在原地不开（教学：导弹车直接就位、很快发射）
        // 道路
        public Zone zone; public List<float> netA, netB; public int i, j, ni, nj, pi = -1, pj = -1; public float prog, segLen, a = -9, b = -9;
        public int xi = -1, xj = -1; public float waitT, yieldT;   // 12-13 开到路口前先选好的下一段（转弯走圆角）、被前车 / 路口堵着等了多久；yieldT 12-14 正在给顶住的车让路（原地往后倒、不往前开）还剩几秒
        // 飞行
        public float orbitA, orbitR, orbitH; public int passes; public string phase; public Vector3 diveTarget;
        public int burst; public float burstCd, recoil, lockT, hatch, dropT, hitCd, blockT;
        public Vector3 lockTarget, knock;
        public int station = -1; public bool offroad, working;
        public Zone home;   // 无人机：从哪片城区的街上起飞（算净空高度时不算这片）
        // 机甲：landT 落地后过了多久（−1 = 还没落地）；charging 正在蓄力（站定、抬炮、炮口聚能），charge 0～1
        public float landT = -1, charge; public bool charging, fallTold;
        // 机甲被抓起来 / 扔出去（11-17）：heldT 被攥了多久；air 正在空中（被扔 / 被松手 / 挣脱后掉下去）；airThrown 是被扔的；airHit 路上撞过楼；
        // hopPending 摔在地上、缓过来以后要喷气跳回自己的路上；hop 0～1 跳回去的进度
        public float heldT, hop; public bool air, airThrown, airHit, hopPending; public Vector3 hopFrom;
    }

    public static class Enemies
    {
        public const float VScale = 1.6f;
        public static readonly Dictionary<string, EType> Types = new()
        {
            ["police"] = new EType { stars = 1, hp = 1, speed = 0.12f, r = 0.035f, ground = true, label = "无人警车" },
            ["boat"] = new EType { stars = 1, hp = 1, speed = 0.08f, r = 0.038f, ground = true, onlyZone = "harbor", label = "巡逻艇" },
            ["heli"] = new EType { stars = 2, hp = 1, speed = 0.35f, r = 0.048f, fly = true, label = "武装直升机" },
            ["apc"] = new EType { stars = 2, hp = 2, speed = 0.09f, r = 0.042f, ground = true, label = "装甲运兵车" },
            ["drone"] = new EType { stars = 99, hp = 1, speed = 0.32f, r = 0.019f, fly = true, label = "自爆无人机" },
            ["tank"] = new EType { stars = 3, hp = 2, speed = 0.06f, r = 0.048f, ground = true, label = "坦克" },
            ["rocket"] = new EType { stars = 3, hp = 1, speed = 0.07f, r = 0.048f, ground = true, label = "导弹车" },
            ["jet"] = new EType { stars = 4, hp = 1, speed = 1.1f, r = 0.048f, fly = true, label = "战斗机" },
            ["bomber"] = new EType { stars = 4, hp = 2, speed = 0.32f, r = 0.072f, fly = true, label = "轰炸机" },
            ["sam"] = new EType { stars = 4, hp = 2, speed = 0, r = 0.048f, ground = true, fixedPos = true, onlyZone = "cabinet", label = "防空导弹" },
            ["mech"] = new EType { stars = 5, hp = 10, speed = 0.05f, r = 0.08f, ground = true, onlyZone = "table", boss = true, label = "机甲" },
            ["repair"] = new EType { stars = 99, hp = 1, speed = 0.1f, r = 0.024f, ground = true, label = "维修车" },
        };

        static readonly Dictionary<int, (string, float)[]> Pool = new()
        {
            // 11-12 用户：还是按星级出兵，但地面上别全是警车 —— 警车权重降下来，装甲车 1 星就出、坦克 2 星就出
            [1] = new[] { ("police", 3f), ("boat", 2f), ("apc", 2f) },
            [2] = new[] { ("police", 1.5f), ("boat", 1f), ("heli", 4f), ("apc", 3f), ("tank", 1.5f) },
            [3] = new[] { ("police", 0.5f), ("heli", 3f), ("apc", 2f), ("tank", 4f), ("rocket", 3f) },
            [4] = new[] { ("heli", 2f), ("apc", 1f), ("tank", 3f), ("rocket", 3f), ("jet", 4f), ("bomber", 2f), ("sam", 1f) },
            [5] = new[] { ("heli", 2f), ("tank", 3f), ("rocket", 3f), ("jet", 4f), ("bomber", 2f), ("sam", 1f) },
        };
        public static (string, float)[] PoolFor(int stars) => Pool[Mathf.Clamp(stars, 1, 5)];
        // 12-18 头显实战难度校准：1 星保持新手友好，3–5 星显著增强同屏压迫感与出兵节奏，避免头显游玩偏简单
        public static int MaxAlive(int stars) => stars <= 0 ? 0 : stars == 1 ? 4 : 3 + stars * 3;
        public static float SpawnInterval(int stars) => Mathf.Max(0.95f, 3.4f - stars * 0.52f);
        static int eid = 1;

        static bool ZoneIs(Zone z, string kind) => kind == "harbor" ? z.harbor : kind == "table" ? z.kind == ZoneKind.Table : kind == "cabinet" ? z.kind == ZoneKind.Cabinet : kind == "floor" ? z.kind == ZoneKind.Floor : false;

        // ───────── 道路网 ─────────
        static Vector3 NodePos(Enemy e, int i, int j, float hover = 0) => e.zone.Point(e.netA[i], e.netB[j], hover);

        // 船只在港口水面的航道上，车辆只在陆地道路上（水面那几行的路口不走）
        static bool Allowed(Enemy e, int j)
        {
            if (!e.zone.harbor) return e.type != "boat";
            bool wet = e.netB[j] >= e.zone.WaterB - 1e-6f;
            return e.type == "boat" ? wet : !wet;
        }

        // 路网节点 / 路段在不在地上（船在水面航道上，不看）：节点 (i, j) 在格子 (3i, 3j)，路段经过中间两格
        /// <summary>12-14 VR：只走隐形屏障里面的路口（城边那一圈路在屏障外，敌人停在那儿就扔不到、大招也打不到）。表现层建屏障时赋值，MR 为 null</summary>
        public static System.Func<Vector3, bool> InBounds;
        /// <summary>还在屏障外（地面单位刚从城边入口开进来的那一段）</summary>
        static bool Arriving(Enemy e) => InBounds != null && !Types[e.type].fly && !InBounds(e.pos);
        static bool NodeLandRaw(Enemy e, int i, int j) => e.type == "boat" || e.zone.mask == null || e.zone.CellLand(i * CityConst.RoadEvery, j * CityConst.RoadEvery);
        static bool NodeLand(Enemy e, int i, int j) => NodeLandRaw(e, i, j) && (InBounds == null || InBounds(NodePos(e, i, j)));
        static bool SegLand(Enemy e, int i0, int j0, int i1, int j1)
        {
            bool outside = i1 < 0 || j1 < 0 || i1 >= e.netA.Count || j1 >= e.netB.Count;
            if (InBounds != null && (outside || !InBounds(NodePos(e, i1, j1)))) return false;   // 12-14 VR：船、没有地块遮罩的城区也不往屏障外的路口开（MR 照旧，不改出生分布）
            if (e.type == "boat" || e.zone.mask == null) return true;
            if (outside) return false;
            int R = CityConst.RoadEvery, gx = Mathf.Min(i0, i1) * R, gy = Mathf.Min(j0, j1) * R;
            if (i0 != i1) return e.zone.CellLand(gx + 1, gy) && e.zone.CellLand(gx + 2, gy) && NodeLand(e, i1, j1);
            return e.zone.CellLand(gx, gy + 1) && e.zone.CellLand(gx, gy + 2) && NodeLand(e, i1, j1);
        }

        static void PlaceOnRoad(Enemy e, Zone z, Rng rng)
        {
            var (na, nb) = CityLayout.Intersections(z);
            if (e.type == "boat")
            {
                // 船：水面上的两条航道（沿岸）
                float wb = z.WaterB, wd = z.h - wb;
                nb = new List<float> { wb + wd * 0.35f, wb + wd * 0.65f };
            }
            e.zone = z; e.netA = na; e.netB = nb;
            // 12-08：城区缺了街区，路网也跟着缺 —— 从路网边上（少于四个方向能走）的路口进场
            var edgeN = new List<(int, int)>(); var anyN = new List<(int, int)>(); var entryN = new List<(int, int)>();
            // 12-14 VR 有屏障：从屏障外的城边路口开进来（那个路口要有一段路通进屏障里，第一段路就是开进场的过程），之后只在屏障里走；空降的机甲直接落在里面
            bool entry = InBounds != null && e.type != "mech";
            for (int i = 0; i < na.Count; i++)
                for (int j = 0; j < nb.Count; j++)
                {
                    if (!Allowed(e, j) || !NodeLandRaw(e, i, j)) continue;
                    bool inside = InBounds == null || InBounds(NodePos(e, i, j));
                    int k = 0;
                    foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (SegLand(e, i, j, i + di, j + dj)) k++;
                    if (inside) anyN.Add((i, j));
                    if (inside && k < 4) edgeN.Add((i, j));
                    else if (entry && !inside && k > 0) entryN.Add((i, j));
                }
            if (entryN.Count > 0) edgeN = entryN;   // 有屏障外的入口就从入口开进来；没有（路网整个在屏障里）照旧从路网边上的路口进场
            if (TrafficNear != null && e.type != "mech")
            {
                var clear = edgeN.FindAll(n => !TrafficNear(NodePos(e, n.Item1, n.Item2), R(e) + 0.02f * Scale));
                if (clear.Count > 0) edgeN = clear;
            }
            // 12-14 VR：不从别的敌车正占着的入口进（一下来好几辆时挤在同一个入口排成一串，前车让车、后车顶着前车，全卡在屏障外打不到）
            if (InBounds != null && tickGame != null && e.type != "mech")
            {
                float rr = 0.25f * Scale;
                var free = edgeN.FindAll(n =>
                {
                    var np = NodePos(e, n.Item1, n.Item2);
                    foreach (var o in tickGame.enemies) if (!o.dead && o.zone == z && Types.TryGetValue(o.type, out var To) && !To.fly && (o.pos - np).sqrMagnitude < rr * rr) return false;
                    return true;
                });
                if (free.Count > 0) edgeN = free;
            }
            var pick = edgeN.Count > 0 ? edgeN : anyN.Count > 0 ? anyN : new List<(int, int)> { (0, 0) };
            (e.i, e.j) = rng.Pick(pick);
            e.ni = e.i; e.nj = e.j; e.prog = 1;
            e.pos = NodePos(e, e.i, e.j, 0.004f);
            e.up = Vector3.up; e.fwd = z.u;
            // 12-13 生成时就选好第一段路、车头朝那边（不然第一帧原地一折）
            var (fi, fj) = NextNode(e, rng, null);
            if (fi != e.i || fj != e.j) { e.xi = fi; e.xj = fj; var d0 = NodePos(e, fi, fj) - NodePos(e, e.i, e.j); d0.y = 0; if (d0.sqrMagnitude > 1e-10f) e.fwd = d0.normalized; }
        }

        static (int, int) NextNode(Enemy e, Rng rng, Vector2? goal)
        {
            var opts = new List<(int, int)>();
            int ni = e.netA.Count, nj = e.netB.Count;
            foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int i = e.i + di, j = e.j + dj;
                if (i < 0 || j < 0 || i >= ni || j >= nj || !Allowed(e, j) || !SegLand(e, e.i, e.j, i, j)) continue;
                opts.Add((i, j));
            }
            if (opts.Count == 0) return (e.i, e.j);
            var noBack = opts.FindAll(o => !(o.Item1 == e.pi && o.Item2 == e.pj));
            var list = noBack.Count > 0 ? noBack : opts;
            if (goal.HasValue && rng.Chance(0.75f))
            {
                var best = list[0]; float bd = float.MaxValue;
                foreach (var o in list) { float d = Mathf.Abs(e.netA[o.Item1] - goal.Value.x) + Mathf.Abs(e.netB[o.Item2] - goal.Value.y); if (d < bd) { bd = d; best = o; } }
                return best;
            }
            return rng.Pick(list);
        }

        /// <summary>城市比例（CityBuilder.scale）：地面单位的车速、车道偏移、碰撞半径跟着城市缩小</summary>
        public static float Scale = 1;
        /// <summary>12-13 每种敌车的真实占地（半长, 半宽，世界单位；EnemyView 生成模型时量出来）—— 没量到时按碰撞半径估</summary>
        public static readonly Dictionary<string, Vector2> Foot = new();
        public static Vector2 FootOf(Enemy e) => Foot.TryGetValue(e.type, out var f) ? f : new Vector2(R(e) * 0.95f, R(e) * 0.55f);
        public static float R(Enemy e) { var T = Types[e.type]; return T.r * (T.fly ? 1 : Scale); }

        static MonsterGame tickGame;
        /// <summary>12-13 p 附近 r 以内有没有路上的民用车（GameView 设）：进场不挑正有车经过的路口</summary>
        public static System.Func<Vector3, float, bool> TrafficNear;   // 12-13 正在推进的这局（DriveRoad 要看别的车让不让）
        static Vector2 Dir(Enemy e, int i0, int j0, int i1, int j1) => new Vector2(e.netA[i1] - e.netA[i0], e.netB[j1] - e.netB[j0]).normalized;
        static float CornerR(Enemy e) => 0.026f * Scale;
        static bool Adjacent(Enemy e, int i0, int j0, int i1, int j1) => Mathf.Abs(i1 - i0) + Mathf.Abs(j1 - j0) == 1 && i1 >= 0 && j1 >= 0 && i1 < e.netA.Count && j1 < e.netB.Count && Allowed(e, j1) && SegLand(e, i0, j0, i1, j1);
        // 路口圆角：从 d1 方向开进路口 N、拐向 d2；u 0→1（0 = 进弯点，0.5 = 弯顶，1 = 出弯点）。靠右的偏移线按圆角连起来，掉头兜一个往前鼓的 U
        static Vector2 Corner(Vector2 N, Vector2 d1, Vector2 d2, float off, float rc, float u)
        {
            Vector2 o1 = new Vector2(d1.y, -d1.x) * off, o2 = new Vector2(d2.y, -d2.x) * off;
            Vector2 A = N + o1 - d1 * rc, B = N + o2 + d2 * rc;
            Vector2 C = Vector2.Dot(d1, d2) < -0.9f ? N + d1 * rc : N + o1 + o2;   // 垂直转弯：两条偏移线的交点
            float w = 1 - u; return w * w * A + 2 * w * u * C + u * u * B;
        }
        // 12-13 用户：车不能穿过别的车 —— 敌方地面车也让车：同方向跟车留车距；开到路口前，路口里有车就等，同时到的离得近的先走（一样近编号小的先走）
        // 12-13 敌车车身往前挪一小步后会不会真的压到民用车（按两边车身长方形算）：路口 / 弯道里用这个，不用前方扫描带
        static bool HitsCar(Enemy e, float step, bool city)
        {
            var A = FootOf(e) + new Vector2(0.0015f, 0.001f) * Scale; var f = e.fwd; f.y = 0; if (f.sqrMagnitude < 1e-8f) return false; f.Normalize();
            var p = e.pos + f * (step + 0.004f * Scale);
            if (city) foreach (var tr in Monster.Traffic.Live)
            {
                if (!tr || !tr.isActiveAndEnabled || Monster.Traffic.Halt) continue;
                foreach (var L in tr.lanes) foreach (var c in L.cars)
                {
                    if (c.hidden || !c.t) continue; float hl = c.len * tr.scale * 0.5f;
                    var d = c.t.position - p; d.y = 0; float rr = A.x + hl; if (d.sqrMagnitude > rr * rr) continue;
                    var B = new Vector2(hl, hl * 0.45f); if (!Overlap(p, f, A, c.t.position, c.t.forward, B)) continue;
                    if (!Overlap(e.pos, f, A, c.t.position, c.t.forward, B) || (p - c.t.position).sqrMagnitude < (e.pos - c.t.position).sqrMagnitude) return true;   // 新压上 / 已经贴着还往里压
                }
            }
            return VrTraffic.Inst && VrTraffic.Inst.isActiveAndEnabled && !VrTraffic.Frozen && !VrTraffic.Jammed && VrTraffic.Inst.CarHit(e.pos, p, f, A);
        }
        static bool Yield(Enemy e, float step, bool corner = false)
        {
            var g = tickGame; if (g == null || Types[e.type].fly) return false;
            float re = R(e), rem = (1 - e.prog) * e.segLen - step;
            var N = NodePos(e, e.ni, e.nj); float nodeR = 0.02f * Scale;
            bool selfIn = (e.pos - N).sqrMagnitude < (re + nodeR) * (re + nodeR);
            bool near = rem < re + 0.03f * Scale;
            var right = new Vector3(e.fwd.z, 0, -e.fwd.x);
            // 路上的民用车（城里车流 / VR 城外远景车流）：前方车身那么远以内有车就等
            if (e.type != "mech")   // 机甲直接踩车，不让
            {
                float reach = re + 0.012f * Scale + step, hw = re * 0.55f;
                // 只让还在开的车流：MR 里怪兽一来车流就全部刹停、不再走 —— 那时照原设计冲过去（轻型撞飞、重型碾扁，见 GameView.RamCars），不然敌车一直等在停着的车后面不动
                // 12-13 路口 / 弯道里：车头斜着，扫描带会扫到停在停止线前等它的车 —— 两边互相等死；这里只看车身真会不会碰上，尽快开出路口
                if (corner || selfIn || Arriving(e) && e.waitT > 3f) { if (HitsCar(e, step, e.waitT < 4f)) return true; }   // 12-14 屏障外正开进场的：等 3 秒以后也只看车身真会不会碰上（不在城边一直排着、打不到也进不来）   // 等了 4 秒还过不去（装甲车太长，转弯车头探进对向车道顶着停车线前的车）：城里车不再等，照常开，车头碰上就撞开（EnemyView → RamCars）；远景车一直让
                else
                {
                    foreach (var tr in Monster.Traffic.Live) if (tr && tr.isActiveAndEnabled && !Monster.Traffic.Halt && tr.CarAhead(e.pos, e.fwd, reach, hw)) return true;
                    if (VrTraffic.Inst && VrTraffic.Inst.isActiveAndEnabled && !VrTraffic.Frozen && !VrTraffic.Jammed && VrTraffic.Inst.CarAhead(e.pos, e.fwd, reach, hw)) return true;
                }
            }
            // 路面障碍（压扁的车）：警车直接把它撞开（马上顶到路边），等它让出车道
            if (e.type != "mech" && e.type != "tank")
                foreach (var ob in Monster.Traffic.Obstacles)
                {
                    if (!ob.t) continue; var d = ob.t.position - e.pos; float along = Vector3.Dot(d, e.fwd);
                    if (along <= 0 || along > re + ob.r + 0.008f * Scale + step || Mathf.Abs(Vector3.Dot(d, right)) > re * 0.7f + ob.r * 0.5f) continue;
                    if (e.waitT > 2.5f) ob.rammed = true;   // 12-14 军车不陪着堵：等 2.5 秒就硬顶（失控打横的车本来要堵 8～20 秒，敌车卡在入口进不来）
                    if (!ob.pushing) { ob.push = 99; ob.pushDir = Vector3.Dot(d, right) >= 0 ? right : -right; ob.pushScale = Scale; }   // 往它本来偏的那一侧顶（离开警车的行车线）
                    return true;
                }
            foreach (var o in g.enemies)
            {
                if (o == e || o.dead || o.zone != e.zone || o.air || !Types.TryGetValue(o.type, out var To) || To.fly) continue;
                float ro = R(o); var d = o.pos - e.pos;
                float along = Vector3.Dot(d, e.fwd);
                // 同方向的前车
                if (Vector3.Dot(o.fwd, e.fwd) > 0.3f && along > 0 && along < re + ro + 0.01f * Scale + step && Mathf.Abs(Vector3.Dot(d, right)) < (re + ro) * 0.6f) return true;
                if (!near || selfIn || o.netA == null) continue;
                // 路口里有车（还没开出去）
                float dn = (o.pos - N).sqrMagnitude;
                if (dn < (ro + nodeR) * (ro + nodeR)) return true;
                // 同时开向这个路口：离得近的先走
                if (o.ni == e.ni && o.nj == e.nj && o.prog < 1)
                {
                    float orem = (1 - o.prog) * o.segLen;
                    if (orem < ro + 0.04f * Scale && (orem < rem + step - 1e-5f || (Mathf.Abs(orem - rem - step) <= 1e-5f && o.id < e.id))) return true;
                }
            }
            return false;
        }

        static void DriveRoad(Enemy e, float dt, float speed, Rng rng, Vector2? goal)
        {
            speed *= Scale;
            if (e.prog >= 1)
            {
                e.pi = e.i; e.pj = e.j; e.i = e.ni; e.j = e.nj;
                var (ni, nj) = e.xi >= 0 && Adjacent(e, e.i, e.j, e.xi, e.xj) ? (e.xi, e.xj) : NextNode(e, rng, goal);
                e.xi = e.xj = -1;
                e.ni = ni; e.nj = nj; e.prog = 0;
                e.segLen = Mathf.Max(0.001f, Mathf.Abs(e.netA[ni] - e.netA[e.i]) + Mathf.Abs(e.netB[nj] - e.netB[e.j]));
            }
            if (e.ni == e.i && e.nj == e.j) { e.prog = 1; return; }
            float rc = Mathf.Min(CornerR(e), e.segLen * 0.45f), rem = (1 - e.prog) * e.segLen, done = e.prog * e.segLen;
            // 开到离路口一个弯道半径以内：先选好下一段（转弯从这里开始拐）
            if (rem < rc + 0.002f && e.xi < 0)
            {
                int si = e.i, sj = e.j, spi = e.pi, spj = e.pj;
                e.pi = e.i; e.pj = e.j; e.i = e.ni; e.j = e.nj;
                (e.xi, e.xj) = NextNode(e, rng, goal);
                e.i = si; e.j = sj; e.pi = spi; e.pj = spj;
                if (e.xi == e.ni && e.xj == e.nj) e.xi = e.xj = -1;
            }
            var d1 = Dir(e, e.i, e.j, e.ni, e.nj);
            bool turnIn = e.xi >= 0 && rem < rc && Vector2.Dot(d1, Dir(e, e.ni, e.nj, e.xi, e.xj)) < 0.9f;
            bool turnOut = e.pi >= 0 && done < rc && Adjacent(e, e.pi, e.pj, e.i, e.j) && Vector2.Dot(Dir(e, e.pi, e.pj, e.i, e.j), d1) < 0.9f;
            if (turnIn || turnOut) speed *= 0.6f;   // 弯里减速
            float step = speed * dt;
            if (e.yieldT > 0) { e.yieldT -= dt; return; }   // 12-14 正在让路：原地等（往后倒由顶住它的那辆每帧推着走，见 BackUp）
            if (Yield(e, step, turnIn || turnOut))
            {
                e.waitT += dt;
                // 被停着不动的车堵了 8 秒（等红灯排队不算 —— 一个红灯最多 5 秒多）：掉头换条路走（车头限速转过来，见下面）
                if (e.waitT > 8 && e.prog < 0.7f && !Arriving(e)) { (e.i, e.ni) = (e.ni, e.i); (e.j, e.nj) = (e.nj, e.j); e.prog = 1 - e.prog; e.xi = e.xj = -1; e.pi = -1; e.waitT = 0; }   // 屏障外正进场的不掉头（掉回去还是屏障外的入口）
                return;
            }
            float prog0 = e.prog, a0 = e.a, b0 = e.b;
            e.prog = Mathf.Min(1, e.prog + step / e.segLen);
            rem = (1 - e.prog) * e.segLen; done = e.prog * e.segLen;
            e.a = Mathf.Lerp(e.netA[e.i], e.netA[e.ni], e.prog);
            e.b = Mathf.Lerp(e.netB[e.j], e.netB[e.nj], e.prog);
            // 靠右行驶（和车流同一侧），不压中线
            float offL = e.type == "mech" ? 0 : 0.022f * Scale;   // 12-13 原 1.2cm：相向会车两车中心只隔 2.4cm、车身压在一起；改成和民用车道（2.5cm）基本对齐。机甲走在路正中（它几乎和路一样宽，靠边走会蹭到楼）
            var off = new Vector2(d1.y, -d1.x) * offL;
            var ab = new Vector2(e.a, e.b) + off;
            // 12-13 用户：车转弯不能一下子折过去 —— 路口前后各一个弯道半径走圆角
            if (e.xi >= 0 && rem < rc) { var d2 = Dir(e, e.ni, e.nj, e.xi, e.xj); if (Vector2.Dot(d1, d2) < 0.9f) ab = Corner(new Vector2(e.netA[e.ni], e.netB[e.nj]), d1, d2, offL, rc, 0.5f - rem / (2 * rc)); }
            else if (e.pi >= 0 && done < rc && Adjacent(e, e.pi, e.pj, e.i, e.j)) { var d0 = Dir(e, e.pi, e.pj, e.i, e.j); if (Vector2.Dot(d0, d1) < 0.9f) ab = Corner(new Vector2(e.netA[e.i], e.netB[e.j]), d0, d1, offL, rc, 0.5f + done / (2 * rc)); }
            var p = e.zone.Point(ab.x, ab.y, 0.0004f);
            var d = p - e.pos;
            if (e.type == "mech") { if (d.sqrMagnitude > 1e-10f) e.fwd = d.normalized; e.pos = p; return; }
            // 12-13 兜底：车头转向限速 200°/s、一帧最多走正常步长的 1.6 倍 —— 掉头 / 被撞偏后回到车道都是“开过去”，不会原地一折、一跳
            float mv = step * 1.6f + 1e-5f, dm = d.magnitude;
            if (dm > mv) { p = e.pos + d * (mv / dm); d = p - e.pos; }
            var nf = e.fwd; if (d.sqrMagnitude > 1e-10f) nf = Vector3.RotateTowards(e.fwd, d.normalized, 200f * Mathf.Deg2Rad * dt, 0);
            // 12-13 兜底：这一步会压进别的敌车（或压得更深）就不走 —— 进度退回、算作等待（等 8 秒照样掉头换路，顶牛不会卡死）
            bool bumped = BumpsEnemy(e, p, nf, out var blk);
            if (bumped)
            {
                // 12-14 两车在路口互相等死（装甲车长，停在路口前的车头探进了横穿车的路线：它在等路口里的车先走，路口里的车又蹭不过它的车头）：挡路那辆停着的往后倒一点让开
                // 它会一点点往前蹭（一动等待就清零），所以给它一个 1.2 秒的让路状态：不往前、只往后倒；自己正在让路的不能反过来叫别人让；只管同样开向这个路口的（已经开出路口的车让它自己开走，冻住它反而堵死）
                if (e.waitT > 1.5f && e.yieldT <= 0 && blk != null && blk.ni == e.ni && blk.nj == e.nj && !blk.parked && blk.state == EState.Move && blk.type != "mech" && !Types[blk.type].fly) { blk.yieldT = 1.2f; BackUp(blk, speed * 0.4f * dt); }
            }
            if (bumped) { e.prog = prog0; e.a = a0; e.b = b0; e.waitT += dt; if (e.waitT > 8 && e.prog < 0.7f && !Arriving(e)) { (e.i, e.ni) = (e.ni, e.i); (e.j, e.nj) = (e.nj, e.j); e.prog = 1 - e.prog; e.xi = e.xj = -1; e.pi = -1; e.waitT = 0; } return; }
            e.waitT = 0;
            e.fwd = nf; e.pos = p;
        }
        // 12-14 沿自己的车道倒 d（世界单位）：倒到弯道里、会压上后面的敌车 / 民用车就不倒
        static void BackUp(Enemy o, float d)
        {
            if (o.netA == null || o.segLen < 0.001f || o.type == "mech") return;
            float rc = Mathf.Min(CornerR(o), o.segLen * 0.45f), done = o.prog * o.segLen - d;
            if (done < rc + 0.002f) return;
            float np = done / o.segLen; var d1 = Dir(o, o.i, o.j, o.ni, o.nj);
            float a = Mathf.Lerp(o.netA[o.i], o.netA[o.ni], np), b = Mathf.Lerp(o.netB[o.j], o.netB[o.nj], np);
            var ab = new Vector2(a, b) + new Vector2(d1.y, -d1.x) * (0.022f * Scale);
            var p = o.zone.Point(ab.x, ab.y, 0.0004f);
            if (BumpsEnemy(o, p, o.fwd)) return;
            float re = R(o), reach = re + 0.012f * Scale, hw = re * 0.55f;
            foreach (var tr in Monster.Traffic.Live) if (tr && tr.isActiveAndEnabled && tr.CarAhead(o.pos, -o.fwd, reach, hw)) return;
            if (VrTraffic.Inst && VrTraffic.Inst.isActiveAndEnabled && VrTraffic.Inst.CarAhead(o.pos, -o.fwd, reach, hw)) return;
            o.prog = np; o.a = a; o.b = b; o.pos = p;
        }
        // 两辆敌车的车身（按长方形：半长 0.95R、半宽 0.55R，随朝向转）重不重叠
        // 两个车身（长方形：a 半长 / 半宽 = A，b = B，随朝向转）重不重叠（分离轴，两边各看一遍）
        public static bool Overlap(Vector3 pa, Vector3 fa, Vector2 A, Vector3 pb, Vector3 fb, Vector2 B)
        {
            var d = pb - pa; d.y = 0; fa.y = 0; fb.y = 0; if (fa.sqrMagnitude < 1e-8f || fb.sqrMagnitude < 1e-8f) return d.magnitude < (A.y + B.y);
            fa.Normalize(); fb.Normalize(); var sa = new Vector3(fa.z, 0, -fa.x); var sb = new Vector3(fb.z, 0, -fb.x);
            float c = Mathf.Abs(Vector3.Dot(fa, fb)), sn = Mathf.Sqrt(Mathf.Max(0, 1 - c * c));
            if (Mathf.Abs(Vector3.Dot(d, fa)) > A.x + B.x * c + B.y * sn || Mathf.Abs(Vector3.Dot(d, sa)) > A.y + B.x * sn + B.y * c) return false;
            return Mathf.Abs(Vector3.Dot(d, fb)) <= B.x + A.x * c + A.y * sn && Mathf.Abs(Vector3.Dot(d, sb)) <= B.y + A.x * sn + A.y * c;
        }
        static bool BumpsEnemy(Enemy e, Vector3 p, Vector3 f) => BumpsEnemy(e, p, f, out _);
        static bool BumpsEnemy(Enemy e, Vector3 p, Vector3 f, out Enemy blk)
        {
            blk = null;
            var g = tickGame; if (g == null || e.type == "mech") return false;   // 机甲直接踩过去
            var A = FootOf(e) + new Vector2(0.002f, 0.001f) * Scale;   // 留 2mm / 1mm 余量
            foreach (var o in g.enemies)
            {
                if (o == e || o.dead || o.air || o.zone != e.zone || !Types.TryGetValue(o.type, out var To) || To.fly) continue;
                var B = FootOf(o);
                if (!Overlap(p, f, A, o.pos, o.fwd, B)) continue;
                if (!Overlap(e.pos, e.fwd, A, o.pos, o.fwd, B)) { blk = o; return true; }                    // 本来没碰着：不许压进去
                if ((p - o.pos).sqrMagnitude < (e.pos - o.pos).sqrMagnitude - 1e-9f) { blk = o; return true; }   // 本来就碰着（比如刚生成）：只许往外走
            }
            return false;
        }

        static Vector2 HeadGoal(Zone z, Vector3 head)
        {
            var d = head - z.origin;
            return new Vector2(Mathf.Clamp(Vector3.Dot(d, z.u), 0, z.w), Mathf.Clamp(Vector3.Dot(d, z.v), 0, z.h));
        }

        // ───────── 生成 ─────────
        public static Enemy Spawn(MonsterGame game, string type, Zone zone = null, int station = -1)
        {
            var T = Types[type];
            var rng = game.rng; tickGame = game;   // 12-14 出生时就认当前这局（入口占用判断要看本局的敌车；重进关后 Tick 还没跑过时它指着上一局）
            var head = game.headPos;
            var e = new Enemy { id = eid++, type = type, hp = T.hp, maxHp = T.hp, station = station, cd = 1 + rng.Next() * 1.5f };
            if (T.ground)
            {
                var zones = new List<Zone>(game.city.zones);
                zones.RemoveAll(z => z.kind == ZoneKind.Cabinet && type != "sam" && type != "repair");   // 柜顶太小，只放防空导弹 / 维修车
                // 11-13 用户：水里怎么会有坦克 —— 地板上的河道城区几乎全是水，路网的节点落在水里：除了船，地面单位一律不进有水的城区；船只进有水的城区
                // 12-08：现实入侵的左翼是“陆地 + 一小片海湾”，陆地够大（≥ 3 行）就让地面单位进去，只有几乎全是水的城区才只放船
                bool Wet(Zone z) => z.harbor && z.LandRows < 3;
                if (type != "boat") { zones.RemoveAll(Wet); if (zone != null && Wet(zone)) zone = null; }
                var only = VrLevels.On && type == "mech" ? null : T.onlyZone;   // 12-15 VR 只有一个 Floor 城区：机甲（MR 限桌面城区）在 VR 里不挑城区，不然根本生不出来
                if (zone != null && (only == null || ZoneIs(zone, only))) zones = new List<Zone> { zone };   // 指定城区也要守“船只在港口”这类限制
                else if (only != null) zones = zones.FindAll(z => ZoneIs(z, only)) is var f && f.Count > 0 ? f : game.city.zones.FindAll(z => ZoneIs(z, only));
                else if (zones.Count > 1 && rng.Chance(0.55f)) zones = zones.FindAll(z => z.kind == ZoneKind.Table) is var t2 && t2.Count > 0 ? t2 : zones;
                if (zones.Count == 0) return null;
                var zz = type == "mech" ? zones[0] : rng.Pick(zones);
                PlaceOnRoad(e, zz, rng);
                if (T.fixedPos)
                {
                    // 12-14：原来随机挑任意路口（可能在水里 / 屏障外），现在只挑能站的路口（试 40 次，都不行才退回随机）
                    int fi = rng.Int(0, e.netA.Count - 1), fj = rng.Int(0, e.netB.Count - 1);
                    for (int k = 0; k < 40; k++) { int ti = rng.Int(0, e.netA.Count - 1), tj = rng.Int(0, e.netB.Count - 1); if (Allowed(e, tj) && NodeLand(e, ti, tj)) { fi = ti; fj = tj; break; } }
                    e.i = e.ni = fi; e.j = e.nj = fj; e.prog = 1; e.pos = NodePos(e, e.i, e.j, 0.004f);
                }
                if (type == "mech")
                {
                    // 12-19 5-2/4-2 机甲空降避开通缉广告牌附近（zz.board），避免落在广告牌正后方被半截遮挡
                    if (VrLevels.On && zz.board.x >= 0)
                    {
                        var bp = zz.Point((1 + 3 * zz.board.x + 1f) * zz.cell, (1 + 3 * zz.board.y + 1f) * zz.cell);
                        for (int k = 0; k < 24; k++)
                        {
                            var cand = NodePos(e, e.i, e.j, 0);
                            if (Vector3.Distance(new Vector3(cand.x, 0, cand.z), new Vector3(bp.x, 0, bp.z)) >= 0.42f) break;
                            int ti = rng.Int(0, e.netA.Count - 1), tj = rng.Int(0, e.netB.Count - 1);
                            if (Allowed(e, tj) && NodeLand(e, ti, tj)) { e.i = e.ni = ti; e.j = e.nj = tj; }
                        }
                    }
                    // 11-13：空降要有过程 —— 先预警（落点上一个靶标，MechWarn 秒），再从高处减速降下来（MechFall 秒），落地蹲一下站起来（MechRise 秒）才开打
                    e.lockTarget = NodePos(e, e.i, e.j, 0); e.dropT = MechWarn + MechFall; e.pos = e.lockTarget + Vector3.up * MechHigh;
                    game.Emit(new Ev { type = "mech_warn", id = e.id, pos = e.lockTarget });
                }
            }
            else
            {
                // 飞行单位从玩家身后远处飞来
                float ang = rng.Range(0, Mathf.PI * 2);
                e.pos = head + new Vector3(Mathf.Cos(ang) * 1.6f, rng.Range(0.1f, 0.5f), Mathf.Sin(ang) * 1.6f);
                e.orbitA = ang; e.orbitR = rng.Range(0.5f, 0.75f); e.orbitH = rng.Range(-0.15f, 0.12f);
                if (type == "bomber")
                {
                    var dir = new Vector3(-Mathf.Cos(ang), 0, -Mathf.Sin(ang)).normalized;
                    e.fwd = dir;
                    e.pos = head - dir * 1.8f + new Vector3(0, 0.42f, 0);
                }
                if (type == "drone") e.cd = 0;
            }
            game.enemies.Add(e);
            game.Emit(new Ev { type = "spawn", id = e.id, etype = type });
            return e;
        }

        // ───────── 每帧行为 ─────────
        public static void Tick(MonsterGame game, Enemy e, float dt)
        {
            var T = Types[e.type];
            var head = game.headPos;
            var rng = game.rng; tickGame = game;
            e.t += dt; e.cd -= dt;
            if (Arriving(e)) e.cd = Mathf.Max(e.cd, 0.6f);   // 12-14 还在 VR 屏障外（正开进场）：不开火 —— 玩家打不到它，它也不打玩家
            if (e.type == "mech" && e.state == EState.Held) { TickMechHeld(game, e, dt); return; }
            if (e.state != EState.Move) return;
            if (game.Winning) { e.cd = Mathf.Max(e.cd, 9); e.burst = 0; e.charging = false; if (e.lockT > 0) { e.lockT = 0; e.cd = 9; } if (e.phase == "dive") e.phase = "leave"; }   // 胜利过程：全体停火（不再开火、取消导弹锁定、俯冲的拉起），等着撤离
            var aim = (head - e.pos).normalized; var p0 = e.pos;
            switch (e.type)
            {
                case "police":
                case "boat":
                    DriveRoad(e, dt, T.speed, rng, HeadGoal(e.zone, head));
                    e.aim = aim;
                    // 11-17 合常理：子弹不穿楼（见 MonsterGame.ShotStopped）—— 被楼 / 桌子挡着看不见玩家就先不开火，过一会儿再看
                    if (e.cd <= 0) { if (game.LineBlocked(Muzzle(e), head)) { e.cd = HoldFire; e.blockT = 1; } else { e.blockT = 0; e.cd = rng.Range(2.2f, 3.2f); Fire(game, e, "bullet", 1, 1); } }
                    break;
                case "apc":
                    DriveRoad(e, dt, T.speed, rng, HeadGoal(e.zone, head));
                    if (e.cd <= 0)
                    {
                        e.cd = 6.5f; e.hatch = 1;
                        for (int k = 0; k < 2; k++) { var d = Spawn(game, "drone"); if (d != null) { d.pos = e.pos + e.up * (0.03f + k * 0.01f); d.home = e.zone; } }
                    }
                    e.hatch = Mathf.Max(0, e.hatch - dt);
                    break;
                case "tank":
                    DriveRoad(e, dt, T.speed, rng, HeadGoal(e.zone, head));
                    e.aim = aim;
                    // 坦克：看不见玩家也先等；连着被挡 TankPatience 秒就不等了，直接轰挡路的楼（炮弹炸在楼上，见 MonsterGame.ShotStopped）
                    if (e.cd <= 0 && game.LineBlocked(Muzzle(e), head)) { e.blockT += HoldFire; if (e.blockT < TankPatience) e.cd = HoldFire; }
                    if (e.cd <= 0) { e.blockT = 0; e.cd = rng.Range(3, 3.8f); Fire(game, e, "shell", 7, 1); e.recoil = 1; }
                    e.recoil = Mathf.Max(0, e.recoil - dt * 3);
                    break;
                case "rocket":
                case "sam":
                    if (!T.fixedPos && (!e.parked || e.blockT > 0) && !(e.lockT > 0)) DriveRoad(e, dt, T.speed, rng, HeadGoal(e.zone, head));
                    e.aim = aim;
                    // 导弹：升架 → 红色预警线 → 发射；预警时锁定的是当时头的位置，躲开就打不中
                    // 11-17 合常理：导弹不穿楼。被楼 / 桌子挡着看不见玩家就先不锁定、接着往前开 —— 教学里停好的那辆（parked）也一样，开到看得见玩家再停；
                    // 柜顶上固定的防空车挪不了，照常发射（导弹打在挡路的楼上会炸，不伤发射车）
                    if (e.cd <= 0 && !(e.lockT > 0) && !T.fixedPos) { bool blocked = game.LineBlocked(e.muzzle ?? Muzzle(e), head); e.blockT = blocked ? 1 : 0; if (blocked) e.cd = HoldFire; }
                    if (e.cd <= 0 && !(e.lockT > 0)) { e.lockT = e.parked ? 1.6f : 3; e.lockTarget = head; game.Emit(new Ev { type = "missile_lock", id = e.id }); }
                    if (e.lockT > 0)
                    {
                        e.lockT -= dt;
                        e.launcher = Mathf.Min(1, e.launcher + dt * 1.5f);
                        if (e.lockT <= 0) { FireMissile(game, e); e.cd = T.fixedPos ? 7 : rng.Range(5.5f, 7); }
                    }
                    else e.launcher = Mathf.Max(0, e.launcher - dt);
                    break;
                case "heli":
                    {
                        e.orbitA += dt * 0.35f;
                        var gf = game.headFwd;
                        float bas = Mathf.Atan2(gf.z, gf.x);
                        float ang = bas + Mathf.Sin(e.orbitA) * 1.0f;
                        var target = head + new Vector3(Mathf.Cos(ang) * e.orbitR, e.orbitH, Mathf.Sin(ang) * e.orbitR);
                        FlyToward(e, target, dt, T.speed, false);
                        e.aim = aim;
                        if (e.cd <= 0) { if (game.LineBlocked(Muzzle(e), head)) { e.cd = HoldFire; e.blockT = 1; } else { e.blockT = 0; e.cd = rng.Range(3, 4); e.burst = 4; } }
                        if (e.burst > 0) { e.burstCd -= dt; if (e.burstCd <= 0) { e.burstCd = 0.12f; e.burst--; Fire(game, e, "bullet", 1, 1); } }
                        break;
                    }
                case "drone":
                    FlyToward(e, head, dt, T.speed, true);
                    // 11-17 合常理：无人机从街上的装甲车里起飞，以前笔直朝玩家飞、直接穿过挡在前面的楼。现在前面有楼就先贴着楼往上爬，过了楼顶再朝玩家飞
                    if (game.AnyBuildingAt(e.pos, T.r * 0.6f)) { e.pos = p0 + Vector3.up * (T.speed * dt); e.vel = Vector3.up * T.speed; }
                    if (Vector3.Distance(e.pos, head) < Cfg.HeadR) { game.Hurt(3, e.pos, "drone"); Kill(game, e, "self"); }
                    break;
                case "jet":
                    if (e.phase == null) e.phase = "circle";
                    if (e.phase == "circle")
                    {
                        e.orbitA += dt * 0.9f;
                        var target = head + new Vector3(Mathf.Cos(e.orbitA) * 1.3f, 0.45f, Mathf.Sin(e.orbitA) * 1.3f);
                        FlyToward(e, target, dt, T.speed * 0.7f, false);
                        if (e.cd <= 0) { e.phase = "dive"; e.diveTarget = head; e.cd = 99; game.Emit(new Ev { type = "jet_dive", id = e.id }); }
                    }
                    else if (e.phase == "dive")
                    {
                        var d = e.diveTarget - e.pos;
                        e.fwd = (e.fwd * 0.85f + d.normalized * 0.15f).normalized;
                        e.pos += e.fwd * T.speed * dt;
                        if (Vector3.Distance(e.pos, head) < Cfg.HeadR + 0.02f) { game.Hurt(12, e.pos, "jet"); e.phase = "leave"; }
                        if (Vector3.Dot(e.pos - e.diveTarget, e.fwd) > 0.05f) e.phase = "leave";
                    }
                    else
                    {
                        e.pos += e.fwd * T.speed * dt;
                        e.fwd = (e.fwd + new Vector3(0, dt * 0.8f, 0)).normalized;
                        if (Vector3.Distance(e.pos, head) > 1.5f)
                        {
                            e.passes++;
                            if (e.passes >= 3) { e.dead = true; e.state = EState.Dead; game.Emit(new Ev { type = "leave", id = e.id }); }
                            else { e.phase = "circle"; e.cd = rng.Range(1.5f, 3); e.orbitA = Mathf.Atan2(e.pos.z - head.z, e.pos.x - head.x); }
                        }
                    }
                    break;
                case "bomber":
                    {
                        e.pos += e.fwd * T.speed * dt;
                        float flat = new Vector2(e.pos.x - head.x, e.pos.z - head.z).magnitude;
                        if (flat < 0.35f && e.cd <= 0) { e.cd = 0.18f; game.projectiles.Add(new Projectile { kind = "bomb", pos = e.pos + new Vector3(0, -0.02f, 0), vel = e.fwd * 0.15f, dmg = 8, from = e.id }); }
                        if (e.t > 14) { e.dead = true; e.state = EState.Dead; game.Emit(new Ev { type = "leave", id = e.id }); }
                        break;
                    }
                case "mech": TickMech(game, e, dt); break;
                case "repair": TickRepair(game, e, dt); break;
            }
            if (T.fly && e.state == EState.Move) KeepClear(game, e, p0, dt);
        }

        // 11-13 用户：旁边有柜子时飞机不要穿进柜子 —— 飞行单位以前只管朝玩家头部附近飞，完全不看桌子 / 柜子和上面的楼。
        // 现在每帧查“现在的位置”和“前方 0.5 秒处”的净空高度（MonsterGame.Clearance），比它低就平滑拉高（像贴着地形飞），已经在家具范围里的直接顶上去。
        // 离玩家头部水平 0.3m 以内不管（那里是玩家自己站 / 坐的地方，无人机和俯冲的战斗机要能够到头）
        /// <summary>
        /// 12-09 改版方案（PICO 反馈“危险不清”）：这台追兵此刻是不是正瞄着玩家、马上要打过来（0 = 没有，1 = 马上）—— 表现层据此给它亮红描边。
        /// 只算“真的要打到你”的那几秒：导弹车锁定中、机甲蓄力中、坦克开炮前 1 秒、警车 / 船开枪前 0.6 秒、直升机连射中和开火前 0.6 秒、
        /// 战斗机俯冲中、无人机离头 0.6m 内；上一次看玩家被楼挡着的（blockT > 0）不算 —— 被挡着就不会开火，描红只会让人分不清
        /// </summary>
        public static float Threat(Enemy e)
        {
            if (e.dead || e.state != EState.Move || e.air || e.stagger > 0) return 0;
            float Ramp(float lead) => e.cd <= lead ? Mathf.Clamp01(1 - e.cd / lead) * 0.6f + 0.4f : 0;
            switch (e.type)
            {
                case "rocket": case "sam": return e.lockT > 0 ? 1 : 0;
                case "mech": return e.charging ? 1 : 0;
                case "tank": return e.blockT > 0 ? 0 : Ramp(1f);
                case "police": case "boat": return e.blockT > 0 ? 0 : Ramp(0.6f);
                case "heli": return e.burst > 0 ? 1 : e.blockT > 0 ? 0 : Ramp(0.6f);
                case "jet": return e.phase == "dive" ? 1 : 0;
                // 无人机：表现层按离头的距离算（EnemyView）
            }
            return 0;
        }

        public const float HoldFire = 0.35f, TankPatience = 2.5f;   // 被挡住时隔多久再看一次；坦克连着被挡多久就直接开炮
        public static bool NoClear;   // 体检用：关掉避让，对比“不避让时会钻进去多少次”
        static void KeepClear(MonsterGame game, Enemy e, Vector3 p0, float dt)
        {
            if (NoClear) return;
            var hd = game.headPos;
            if (new Vector2(e.pos.x - hd.x, e.pos.z - hd.z).sqrMagnitude < 0.09f) return;
            float r = Types[e.type].r;
            var step = e.pos - p0; step.y = 0;
            var ahead = e.pos + step / Mathf.Max(dt, 1e-4f) * 0.5f;
            float here = game.Clearance(e.pos, r, e.home);
            float need = Mathf.Max(here, game.Clearance(ahead, r, e.home)) + 0.02f;
            if (e.pos.y < need) e.pos.y = Mathf.MoveTowards(Mathf.Lerp(e.pos.y, need, 1 - Mathf.Exp(-dt * 8)), need, dt * 0.2f);
            if (e.pos.y < here) e.pos.y = here;
        }

        static void FlyToward(Enemy e, Vector3 target, float dt, float speed, bool direct)
        {
            var d = target - e.pos;
            float l = d.magnitude;
            if (l < 1e-4f) return;
            var want = d.normalized * Mathf.Min(speed, l * 3);
            e.vel = direct ? want : e.vel * 0.92f + want * 0.08f;
            e.pos += e.vel * dt;
            if (e.vel.magnitude > 0.02f) e.fwd = new Vector3(e.vel.x, e.vel.y * 0.3f, e.vel.z).normalized;
        }

        static Vector3 Muzzle(Enemy e) => e.pos + e.up * ((e.type == "tank" ? 0.03f : 0.02f) * VScale);

        // 子弹 / 炮弹：直线飞向头（略散布），可以侧身躲、可以挥手拍掉
        static void Fire(MonsterGame game, Enemy e, string kind, float dmg, int n)
        {
            var from = Muzzle(e);
            var head = game.headPos;
            var rng = game.rng;
            for (int k = 0; k < n; k++)
            {
                float spread = kind == "bullet" ? 0.05f : 0.02f;
                var target = head + new Vector3((rng.Next() - 0.5f) * spread, (rng.Next() - 0.5f) * spread - 0.03f, (rng.Next() - 0.5f) * spread);
                float speed = kind == "bullet" ? 0.95f : 0.75f;   // 11-12 用户：看不到自己是怎么掉血的 —— 子弹 / 炮弹放慢（看得见、来得及拍开），表现层加粗加拖尾
                game.projectiles.Add(new Projectile { kind = kind, pos = from, vel = (target - from).normalized * speed, dmg = dmg, from = e.id });
            }
            game.Emit(new Ev { type = "fire", id = e.id, kind = kind });
        }

        static void FireMissile(MonsterGame game, Enemy e)
        {
            // 11-10：从管口沿发射箱方向射出（先往上冲，再拐向锁定点），不再从车身中间冒出来
            var from = e.muzzle ?? e.pos + e.up * 0.04f;
            var dir = e.muzzle.HasValue && e.muzzleDir.sqrMagnitude > 0.5f ? e.muzzleDir : (e.lockTarget - from).normalized;
            game.projectiles.Add(new Projectile { kind = "missile", pos = from, vel = dir * 0.6f, target = e.lockTarget, dmg = 14, from = e.id });
            game.Emit(new Ev { type = "fire", id = e.id, kind = "missile" });
        }

        // 机甲：空降到市中心，举盾格挡；要用扔过去的载具、或者把它推进楼里撞出破绽，才打得动。
        // 11-13 用户：最后的机器人效果太差 —— 每个动作都补上过程：
        //   空降：预警 → 减速下降 → 落地冲击（蹲）→ 站起来举盾；
        //   开炮：站定 → 抬炮蓄力 MechCharge 秒（炮口聚能，看得见、躲得开）→ 开火（后坐）→ 再迈步；被打出破绽时蓄力中断；
        //   击毁：先失控冒火花、跪下（MechDie 秒，表现层演），最后才是大爆炸（见 MonsterGame.HitEnemy）
        public const float MechWarn = 1.6f, MechFall = 1.8f, MechHigh = 1.15f, MechRise = 1.0f, MechCharge = 1.1f, MechDie = 2.3f, MechHold = 3.2f, MechHop = 1.7f;
        // 11-17 用户：按常理，机甲也应该能捏起来、扔下去掉几格血（一切交互都要符合常理）。原来机甲是唯一抓不动的东西。现在：
        //   · 落地站稳以后随时能抓（捏 / 握住它）。被攥着的时候它手脚乱蹬、不能开炮；攥到 MechHold 秒它挣脱（电一下你的手，掉 4 点血），掉回地上；
        //   · 扔出去：落地 −2 格，路上撞到楼再 −1（楼被撞塌）、摔到桌子外面的地板上再 −1；只是松手让它掉下去：−1 格；
        //   · 摔下去以后瘫 2.6 秒（这时候拍它是打在破绽上），然后喷气跳回自己的路上接着打；血掉光就地爆炸。
        static void TickMechHeld(MonsterGame game, Enemy e, float dt)
        {
            e.heldT += dt; e.charging = false; e.charge = 0; e.stagger = 0; e.guard = 0; e.knock = Vector3.zero; e.recoil = 0;
            e.aim = (game.headPos - e.pos).normalized;
            if (e.heldT < MechHold) return;
            string holder = null; foreach (var kv in game.held) if (kv.Value.enemy == e) holder = kv.Key;
            game.Emit(new Ev { type = "mech_break", id = e.id, pos = e.pos });
            game.Hurt(4, e.pos, "mech");
            if (holder != null) game.Release(holder, Vector3.zero, null);
            else { e.state = EState.Move; e.air = true; e.airThrown = false; e.airHit = false; e.vel = Vector3.zero; e.heldT = 0; }
        }
        static void TickMech(MonsterGame game, Enemy e, float dt)
        {
            var head = game.headPos;
            e.aim = (head - e.pos).normalized;
            if (e.dropT > 0)
            {
                e.dropT -= dt;
                if (!e.fallTold && e.dropT <= MechFall) { e.fallTold = true; game.Emit(new Ev { type = "mech_fall", id = e.id, pos = e.lockTarget }); }
                float k = Mathf.Clamp01(e.dropT / MechFall);                // 1 → 0，越接近地面越慢（推进器减速）
                e.pos = e.lockTarget + Vector3.up * (MechHigh * k * k);
                if (e.dropT <= 0)
                {
                    e.pos = e.lockTarget; e.landT = 0; e.cd = 2.6f;
                    game.Blast(e.pos, 0.12f, 2, "mech"); game.Emit(new Ev { type = "mech_land", id = e.id, pos = e.pos });
                }
                return;
            }
            if (e.air)
            {
                // 在空中：抛物线；撞到楼（只算一次）把楼撞塌、自己减速；落到所在位置的桌面 / 柜面，不在任何城区上方就一直掉到地板
                e.vel += new Vector3(0, Cfg.Gravity, 0) * dt; e.pos += e.vel * dt;
                var c = e.pos + Vector3.up * 0.04f;
                // 飞行 / 下落途中进到一栋楼的范围里：普通楼和没护盾的电站被它整栋撞塌（它落在瓦砾上，不会嵌在楼里）；
                // 封印塔撞不穿 —— 没护盾的从撞到的那层往上塌，机甲被弹到塔外
                foreach (var b in game.city.buildings)
                {
                    if (b.h <= 0 || !MonsterGame.InsideBuilding(b, c, 0.02f)) continue;
                    var flat = new Vector3(e.vel.x, 0, e.vel.z); Vector3? dir = flat.sqrMagnitude > 1e-4f ? flat.normalized : (Vector3?)null;
                    if (b.kind == BuildingKind.Tower)
                    {
                        if (!e.airHit) { if (game.IsShielded(b)) game.Emit(new Ev { type = "shield_hit", id = b.id, pos = c }); else game.ToppleAt(b, b.StoreyAt(Mathf.Max(0, c.y - b.Base.y)), dir, "mech"); }
                        var outv = e.pos - b.Base; outv.y = 0; outv = outv.sqrMagnitude > 1e-6f ? outv.normalized : Vector3.right;
                        var np = b.Base + outv * (b.Foot * 0.5f + 0.05f); e.pos = new Vector3(np.x, e.pos.y, np.z);
                        e.vel = new Vector3(outv.x * 0.15f, Mathf.Min(e.vel.y, 0), outv.z * 0.15f);
                    }
                    else
                    {
                        game.ToppleAt(b, 0, dir, "mech");
                        e.vel = new Vector3(e.vel.x * 0.3f, Mathf.Min(e.vel.y, 0), e.vel.z * 0.3f);
                    }
                    e.airHit = true;
                    break;
                }
                float gy = 0; bool onZone = false;
                foreach (var z in game.city.zones)
                {
                    var d = e.pos - z.origin; float a = Vector3.Dot(d, z.u), b2 = Vector3.Dot(d, z.v);
                    if (a >= -0.03f && a <= z.w + 0.03f && b2 >= -0.03f && b2 <= z.h + 0.03f && z.origin.y >= gy && e.pos.y > z.origin.y - 0.06f && z.LandNear(e.pos, 0.03f)) { gy = z.origin.y; onZone = true; }
                }
                if (e.pos.y > gy || e.vel.y > 0) return;
                e.air = false; e.pos = new Vector3(e.pos.x, gy, e.pos.z); e.vel = Vector3.zero;
                int dmg = (e.airThrown ? 2 : 1) + (e.airHit ? 1 : 0) + (onZone ? 0 : 1);
                e.hp -= dmg; e.stagger = 2.6f; e.guard = 0; e.charging = false; e.cd = Mathf.Max(e.cd, 3f); e.hopPending = true;
                game.Emit(new Ev { type = "mech_slam", id = e.id, pos = e.pos, n = dmg, hp = e.hp });
                game.Emit(new Ev { type = "mech_hurt", id = e.id, hp = e.hp });
                if (e.hp <= 0) game.KillMech(e, "thrown");
                return;
            }
            if (e.hop > 0)
            {
                // 喷气跳回自己的路上（一道弧线，1.3 秒），落地蹲一下
                // 先几乎垂直升到比这片城区最高的楼还高，平移过去，再垂直落下（不从楼里穿过去）
                e.hop += dt / MechHop; float k = Mathf.Clamp01(e.hop), sk = k * k * k * (k * (6 * k - 15) + 10);
                float top = 0.12f; foreach (var b in game.city.buildings) if (b.zone == e.zone && b.h > 0) top = Mathf.Max(top, b.TopH(b.h));
                float arc = top + 0.07f + Mathf.Max(0, e.hopFrom.y - e.lockTarget.y);
                float up = 1 - Mathf.Pow(Mathf.Abs(2 * k - 1), 4);
                e.pos = Vector3.Lerp(e.hopFrom, e.lockTarget, sk) + Vector3.up * (up * arc);
                if (k >= 1) { e.hop = 0; e.pos = e.lockTarget; e.landT = MechRise - 0.45f; e.cd = Mathf.Max(e.cd, 2f); game.Emit(new Ev { type = "mech_land", id = e.id, pos = e.pos, n = 0.5f }); }
                return;
            }
            if (e.landT < MechRise) { e.landT += dt; return; }               // 落地：蹲着缓冲 → 站起来
            e.stagger = Mathf.Max(0, e.stagger - dt);
            if (e.hopPending && e.stagger <= 0)
            {
                e.hopPending = false; e.hop = 0.0001f; e.hopFrom = e.pos;
                e.lockTarget = e.a > -8 ? e.zone.Point(e.a, e.b, 0) : NodePos(e, e.i, e.j, 0);
                game.Emit(new Ev { type = "mech_fall", id = e.id, pos = e.lockTarget });
                return;
            }
            e.guard = e.stagger > 0 ? 0 : 1;
            e.recoil = Mathf.Max(0, e.recoil - dt * 1.6f);
            if (e.knock.magnitude > 0.01f)
            {
                e.pos += e.knock * dt;
                e.knock *= Mathf.Pow(0.05f, dt);
                foreach (var b in game.city.buildings)
                {
                    if (b.zone != e.zone || b.h <= 0 || b.kind == BuildingKind.Tower) continue;
                    if (Vector3.Distance(b.Base, e.pos) < b.Foot * 0.5f + 0.03f)
                    {
                        game.ToppleAt(b, 0, e.knock.normalized, "mech");
                        e.stagger = 3; e.knock = Vector3.zero;
                        game.Emit(new Ev { type = "mech_stagger", id = e.id });
                        break;
                    }
                }
            }
            else if (e.stagger <= 0 && !e.charging && !e.hopPending) DriveRoad(e, dt, Types["mech"].speed, game.rng, HeadGoal(e.zone, head));
            if (e.stagger > 0)
            {
                if (e.charging) { e.charging = false; e.cd = Mathf.Max(e.cd, 2.5f); game.Emit(new Ev { type = "mech_fizzle", id = e.id }); }   // 被打出破绽：蓄力中断
            }
            else
            {
                if (!e.charging && e.cd <= MechCharge && !game.Winning) { e.charging = true; game.Emit(new Ev { type = "mech_charge", id = e.id }); }
                if (e.charging && e.cd <= 0)
                {
                    var from = e.muzzle ?? e.pos + e.up * 0.09f;             // 炮口（表现层每帧写）
                    var target = head + new Vector3(0, -0.03f, 0);
                    game.projectiles.Add(new Projectile { kind = "fist", pos = from, vel = (target - from).normalized * 0.55f, dmg = 15, from = e.id });
                    e.cd = 5; e.charging = false; e.recoil = 1;
                    game.Emit(new Ev { type = "fire", id = e.id, kind = "fist", pos = from });
                }
            }
            e.charge = e.charging ? Mathf.Clamp01(1 - e.cd / MechCharge) : 0;
        }

        // 维修车：开到停机的电站，待满 RepairTime 秒修好
        static void TickRepair(MonsterGame game, Enemy e, float dt)
        {
            var st = game.city.byId.TryGetValue(e.station, out var s0) ? s0 : null;
            if (st == null || st.online || st.h > 0 && st.online) { e.dead = true; e.state = EState.Dead; game.Emit(new Ev { type = "leave", id = e.id }); return; }
            var goal = new Vector2(st.a, st.b);
            float dGoal = Mathf.Abs(e.a - st.a) + Mathf.Abs(e.b - st.b);
            if (dGoal > e.zone.cell * 0.9f && !e.offroad) { DriveRoad(e, dt, Types["repair"].speed, game.rng, goal); return; }
            e.offroad = true;
            var target = e.zone.Point(st.a, st.b, 0.0004f);
            var d = target - e.pos;
            if (d.magnitude > 0.045f) { e.fwd = d.normalized; e.pos += e.fwd * Mathf.Min(d.magnitude, Types["repair"].speed * dt); return; }
            e.working = true;
            st.repair += dt;
            if (st.repair >= Cfg.RepairTime) game.RepairStation(st, e);
        }

        public static void Kill(MonsterGame game, Enemy e, string cause)
        {
            // 击毁地面载具也可能掉回血球（落在它原地上方）；飞行的不掉（够不着）
            if (!e.dead && Types.TryGetValue(e.type, out var kt) && !kt.fly && e.type != "repair" && e.type != "boat") game.MaybeOrbAt(new Vector3(e.pos.x, e.zone != null ? e.zone.origin.y + 0.075f * Scale / 0.7f : e.pos.y + 0.05f, e.pos.z), 0.06f);
            if (e.dead) return;
            e.dead = true; e.state = EState.Dead;
            if (e.type == "repair" && game.city.byId.TryGetValue(e.station, out var st)) st.repair = 0;
            game.Emit(new Ev { type = "enemy_dead", id = e.id, etype = e.type, cause = cause, pos = e.pos });
            if (cause != "self") game.Gain("vehicle");
        }
    }
}
