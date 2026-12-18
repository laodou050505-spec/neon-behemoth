// 车流：每条车道是一条直线（分区坐标里沿 a 或沿 b），车只直行。
// 红绿灯每个路口一套相位（11-08 用户：车动得太规律、每条街都一样 → 不同步）：u 向绿 6s → 黄 1s → 全红 2s → v 向绿 6s → 黄 1s → 全红 2s，
// 但全城分 6 个相位组，每个路口按位置随机落在一组，组与组之间错开，所以一条街上前后几个路口不同时变灯。
// 每辆车有自己的“性格”：巡航速度（六成到一成半快）、起步快慢、跟车距离、看见黄灯冲不冲；偶尔临时靠边停一会儿再走。
// 每条车道疏密不同；车开到车道尽头淡出后，隔一段随机时间才从起点重新进场。
// 全红 2s 足够最长的公交清空路口，横竖车流不会穿插（每个路口自己的相位里也是一样的保证）。
using System.Collections.Generic;
using UnityEngine;

namespace Monster
{
    public partial class Traffic : MonoBehaviour
    {
        /// <summary>民用车保留比例（0～1）：GameView 按通缉星级设（0 星 1.0，每升一星少两成，五星只剩零星几辆）</summary>
        public static float Keep = 1;
        /// <summary>
        /// 11-16 用户：战斗开始以后不应该再有车开来开去（楼都没了车还在跑，很违和），车停在路上不动就行。
        /// Halt = true：车陆续刹停（11-17 用户：应该是广播说巨兽出现以后才逐渐停下来 —— 上一版开局两秒全城的车一秒内一起定住）：
        /// 每辆车有自己的反应时间（0～5.5 秒，随机），到点才开始刹、一两秒停稳；还没轮到的照常开，开到前车后面自然排队停下。
        /// 之后就停在原地；开出去的不再进场；船也靠岸不动。
        /// 停着的车照样能捏起来扔、能被拍扁。由 GameView 在开局广播响起时打开，场景重新加载时复位
        /// </summary>
        public static bool Halt;
        public class Car
        {
            public Transform t; public float s, v, len;
            public float cruise = 1, accel = 0.05f, gap = 1, wait;   // 巡航速度（× Vmax）、加速度、跟车距离（× Gap）、在起点外排队等进场的剩余秒数
            public bool bold;                                         // 黄灯会冲过去
            public float stopAt = -1, stopT;                          // 临时靠边：停在哪（车道位置）、停多久
            public float rank = -1; public bool hidden;                                       // 开出去了，等着重新进场
            public Vector3 kick; public float kickT = -1, kickDur;                            // 12-14 被打到撞开（船）：往 kick 偏出去再慢慢回到航线，期间原地停着、左右摇晃
            public Turn tr;                                                                   // 12-13 VR：从城外拐进来 —— 沿真实弯道开进来（见 Turn）
            public float handAt = -1;                                                         // 12-13 VR：开出城时在哪交给远景（车道坐标；转弯的车在进弯处就交接，-1 = 路口中心）
            public byte panic; public float panicT, panicDur, skew, skewTo, hazard; public Car mate; public Vector3 turnP0, turnD0;   // 12-14 灾难失控（见 TrafficPanic.cs）：状态、计时、车身歪的角度、双闪剩余秒数、追尾的另一辆
            public bool abandoned, smoking, policeBar;                                         // 12-18 战时弃车：歪停在原地、常驻双闪、部分车头冒烟、少量封控警车红蓝爆闪
            public float alarmT, tiltZ;                                                        // 12-18 震动防盗警报剩余秒数、事故车轻微侧倾角
        }
        public class Lane
        {
            public Vector3 p0, dir; public float s0, s1; public bool alongU;
            public List<float> stops = new();                         // 停止线（车头位置，升序）
            public List<(float s, int g)> stopList = new();           // 停止线 + 该路口的相位组
            public List<int> stopKeys = new();                         // 12-13 每道停止线对应的路口编号（同一路口横竖车道一致，见 CityStreets.MakeLane）
            public float density = 1;
            public List<Car> cars = new();
            /// <summary>12-11 VR：车道这头连着城边路口（路口中心的车道坐标）。≥ 0 = 这头和远景车流（Game.VrTraffic）交接：不缩放淡入淡出、不自己进场</summary>
            public float enterS = -1, exitS = -1;
            /// <summary>12-17 起点那头的遮挡物（隧道口 / 车库……）被拆了：不再有车从这里开出来</summary>
            public bool closedIn;
        }
        /// <summary>12-13 交接方：开出城要拐弯时的弯里限速（× 巡航），进弯前用来提前减速</summary>
        public interface ITurnAhead { float TurnV(Car c); }
        /// <summary>12-11 用户：VR 里可攻击范围内外的车流要流通 —— 城边路口两头交接（远景车流实现）</summary>
        public interface IExchange
        {
            /// <summary>车开到城边路口停止线前：能不能过（远景那边这个路口的灯 + 有没有空位）</summary>
            bool Pass(Lane L, Car c);
            /// <summary>车开过城边路口中心：交给远景车流（这边随后藏起来，等远景的车开进来再用）；false = 那边弯道上已经有车、这回交不出去（车原地等一帧再试，不许强插压车身）</summary>
            bool Exit(Lane L, Car c);
            /// <summary>12-13 刚开出城的那辆车（已经交给远景）在这条车道上的车尾坐标：还没开远时后车把它当前车；没有 = float.MaxValue</summary>
            float Ahead(Lane L);
        }
        public IExchange exchange;

        /// <summary>
        /// 12-13 用户：车转弯不能一下子折过去，要有转弯过程 —— 一段转弯路径：先沿原车道直行到进弯点 e，
        /// 再走三次贝塞尔曲线（近似圆弧：右转小弯、左转大弯、掉头 U 形）到新车道上的出弯点 q。
        /// 车身位置用“离出弯点还剩多少路”来算（rem，世界长度），所以车照常按车道坐标跟车、刹车，画的时候才落到弯道上
        /// </summary>
        public struct Turn
        {
            public Vector3 e, h1, h2, q, d1;   // 进弯点、两个控制点、出弯点、原车道方向
            public float arc, end, v;          // 弯道长（世界）、出弯点在新车道上的坐标（新车道单位）、弯里限速（× 巡航）
            public bool on;
        }
        /// <summary>从 pos 沿 d1 开过来，拐进过 q0、方向 d2 的车道；node = 路口中心（掉头时用）。返回整段路长（直行段 + 弯道，世界长度）</summary>
        public static float MakeTurn(Vector3 pos, Vector3 d1, Vector3 node, Vector3 q0, Vector3 d2, out Turn t)
        {
            t = default; d1.y = 0; d2.y = 0; d1.Normalize(); d2.Normalize();
            Vector3 OnLine2(Vector3 p) => q0 + d2 * Vector3.Dot(p - q0, d2);
            float dot = Vector3.Dot(d1, d2), h;
            if (dot > 0.95f)
            {
                // 直行：两条车道对不齐时走一段很缓的 S 弯，对得齐就不拐
                var qq = OnLine2(pos + d1 * 0.12f);
                if ((OnLine2(pos) - pos).sqrMagnitude < 0.004f * 0.004f) return 0;
                t.e = pos; t.q = qq; h = 0.045f; t.v = 0.9f;
            }
            else if (dot < -0.95f)
            {
                // 掉头：先开到路口中心，再兜一个往前鼓出去的 U 形（靠右行驶 → 往左掉头）
                // 弯顶正好落在路口中心（往前鼓 0.75h）：不伸进路口那头（城边路口那头就是城里的车道）
                float w = (OnLine2(pos) - pos).magnitude; h = Mathf.Max(0.06f, w * 1.1f);
                var e = pos + d1 * Mathf.Max(0, Vector3.Dot(node - pos, d1) - 0.75f * h);
                t.e = e; t.q = OnLine2(e); t.v = 0.35f;
            }
            else
            {
                // 转弯：两条车道中线的交点 X，前后各让出 a（转弯半径）—— 右转贴着路口内角，小弯；左转要绕过路口中心，大弯
                Vector2 P1 = new(pos.x, pos.z), D1 = new(d1.x, d1.z), P2 = new(q0.x, q0.z), D2 = new(d2.x, d2.z);
                float den = D1.x * D2.y - D1.y * D2.x;
                float u = ((P2.x - P1.x) * D2.y - (P2.y - P1.y) * D2.x) / den;
                var X = pos + d1 * u;
                bool right = Vector3.Cross(d1, d2).y > 0;
                float a = Mathf.Min(right ? 0.045f : 0.085f, Mathf.Max(u, 0.015f));
                t.e = X - d1 * a; t.q = X + d2 * a; t.q.y = q0.y; h = 0.5523f * a; t.v = right ? 0.45f : 0.6f;
            }
            t.d1 = d1; t.h1 = t.e + d1 * h; t.h2 = t.q - d2 * h; t.on = true;
            float L = 0; var prev = t.e;
            for (int i = 1; i <= 8; i++) { var p = Bez(t, i / 8f); L += Vector3.Distance(prev, p); prev = p; }
            t.arc = Mathf.Max(1e-4f, L);
            return Mathf.Max(0, Vector3.Dot(t.e - pos, d1)) + t.arc;
        }
        static Vector3 Bez(in Turn t, float u) { float w = 1 - u; return w * w * w * t.e + 3 * w * w * u * t.h1 + 3 * w * u * u * t.h2 + u * u * u * t.q; }
        /// <summary>离出弯点还剩 rem（世界长度）：车身位置 / 朝向</summary>
        public static void EvalTurn(in Turn t, float rem, out Vector3 p, out Vector3 f)
        {
            if (rem > t.arc) { p = t.e - t.d1 * (rem - t.arc); f = t.d1; return; }
            float u = Mathf.Clamp01(1 - rem / t.arc), w = 1 - u;
            p = Bez(t, u);
            f = 3 * w * w * (t.h1 - t.e) + 6 * w * u * (t.h2 - t.h1) + 3 * u * u * (t.q - t.h2); f.y = 0;
            if (f.sqrMagnitude < 1e-10f) f = t.d1;
        }
        /// <summary>VR：开打广播后不原地刹停（Halt 不生效）—— 城里城外一直流通，城里车多车少只按星级（Keep：开进城的车要序号 ≤ Keep，城里的车照常开出城）</summary>
        public bool flowing;
        /// <summary>12-12 用户：开局车就要在路上，不能像后长出来的 —— 进场 / 建城期间只冻住（不走、照常画），不再关掉整个组件（关掉后实例化绘制也停了，车全看不见）</summary>
        public bool hold;
        /// <summary>远景的车开进城：在车道 L 上找一辆藏着的车，换成同一种车型 / 颜色放到 s（设计坐标）。没有空车 / 位置被占 / 已经在疏散 → null</summary>
        public Car Enter(Lane L, Mesh mesh, float len, float s, float v, Turn tr = default)
        {
            if (Halt && haltT > 1.2f) return null;   // 12-18 战时混乱后不再进新车
            Car pick = null;
            foreach (var c in L.cars)
            {
                if (!c.hidden) { if (Mathf.Abs(c.s - s) < (c.len + len) * 0.5f + Gap * 2) return null; continue; }
                if (c.rank < 0) c.rank = R(0f, 1f);
                if (pick == null && c.rank <= Keep) pick = c;
            }
            if (pick == null) return null;
            var mf = pick.t.GetComponent<MeshFilter>(); var mr = pick.t.GetComponent<MeshRenderer>();
            if (mesh && mf && mf.sharedMesh != mesh) { mf.sharedMesh = mesh; if (instanced && mr && !batchMat.ContainsKey(mesh)) batchMat[mesh] = mr.sharedMaterial; }
            pick.len = len; pick.hidden = false; pick.s = s; pick.v = v; pick.stopAt = -1; pick.tr = tr; pick.handAt = -1;
            Place(L, pick);
            return pick;
        }

        public List<Lane> lanes = new();
        readonly Dictionary<int, int> occ = new();
        public Material sigU, sigV;          // 船道没有灯（保留兼容旧字段）
        public Material[] sigUs, sigVs;      // 每个相位组一对灯色材质
        public float time = 2f;
        public float vmax = Vmax;            // 船用更慢的速度
        public static readonly List<Traffic> Live = new();
        /// <summary>
        /// 12-13 用户：车不能穿过别的车 —— 路面障碍（压扁留在车道上的车，GameView 登记）：车把它当前车停在后面；
        /// 堵着等了一会儿（push 累计秒数）GameView 就让后车把它慢慢顶到路边（pushDir = 车道右手边），顶出车道后不再挡
        /// </summary>
        /// <summary>12-14 把这辆车（船）往 push（世界坐标）撞开，dur 秒后回到原线接着走</summary>
        public static void Kick(Car c, Vector3 push, float dur) { if (c == null) return; c.kick = push; c.kickT = 0; c.kickDur = dur; }
        public class Obstacle { public Transform t; public float r, push, pushScale = 1, ramFail; public Vector3 pushDir; public bool pushing, fixedObs, rammed; public Vector2 foot; public float holdUntil; }   // holdUntil：这之前不许被顶开（Time.time；失控打横的车要堵一阵）   // foot：占地半长 / 半宽（世界单位，0 = 按圆 r 算）   // fixedObs：推不动（倒在水里的岸桥），后面的车 / 船只能等它沉下去   // rammed：12-14 敌方装甲车在它后面等急了、要强行顶开（失控横着的车不再等司机回神）；ramFail：硬顶时找不到落点累计了多久（够 1.5 秒就碾过去）
        public static readonly List<Obstacle> Obstacles = new();
        /// <summary>12-13 世界坐标 p（半宽 hw，世界单位）压不压任何一条车道（顶开残骸前找落点用）</summary>
        public static bool OnAnyLane(Vector3 p, float hw)
        {
            foreach (var t in Live)
            {
                if (!t) continue;
                var q = t.pivot + (p - t.pivot) / t.scale;
                foreach (var L in t.lanes)
                {
                    var dp = q - L.p0; float so = Vector3.Dot(dp, L.dir); if (so < L.s0 - 0.03f || so > L.s1 + 0.03f) continue;
                    var lat = dp - L.dir * so; lat.y = 0; float lim = 0.014f + hw / t.scale;   // 车半宽 + 残骸半宽
                    if (lat.sqrMagnitude < lim * lim) return true;
                }
            }
            return false;
        }
        /// <summary>12-13 从 a 推到 b（世界坐标，残骸半宽 hw）的一路上有没有车挡着：顶开残骸不能从别的车身上蹭过去</summary>
        public static bool CarInPath(Vector3 a, Vector3 b, float hw)
        {
            foreach (var t in Live)
            {
                if (!t) continue;
                foreach (var L in t.lanes) foreach (var c in L.cars)
                {
                    if (c.hidden || !c.t || c.t.localScale.x < 0.5f) continue;
                    float hl = c.len * t.scale * 0.5f; var P = c.t.position; var F = c.t.forward; F.y = 0; F.Normalize();
                    for (int k = 0; k <= 6; k++)
                    {
                        var x = Vector3.Lerp(a, b, k / 6f) - P; x.y = 0;
                        float al = Mathf.Clamp(Vector3.Dot(x, F), -hl, hl); var o = x - F * al;
                        if (o.sqrMagnitude < (hw + hl * 0.45f) * (hw + hl * 0.45f)) return true;
                    }
                }
            }
            return false;
        }
        /// <summary>12-13 路上的敌方地面车（位置 + 半径，GameView 每帧刷新）：民用车不从它身上开过去，车道上有就停在后面</summary>
        public static readonly List<(Vector3 p, Vector3 f, Vector2 foot)> Movers = new();   // foot = 半长 / 半宽（世界单位），f = 车头朝向
        void OnEnable() { if (!Live.Contains(this)) Live.Add(this); }
        void OnDisable() => Live.Remove(this);
        /// <summary>12-13 p 附近 r 以内有没有路上的车</summary>
        public bool CarNear(Vector3 p, float r)
        {
            foreach (var L in lanes) foreach (var c in L.cars)
            {
                if (c.hidden || !c.t) continue;
                var d = c.t.position - p; d.y = 0; float rr = r + c.len * scale * 0.5f;
                if (d.sqrMagnitude < rr * rr) return true;
            }
            return false;
        }
        /// <summary>12-13 从 p 朝 f 看：前方 reach 以内、左右 halfW 以内有没有路上的车（敌方地面车让车用）</summary>
        public bool CarAhead(Vector3 p, Vector3 f, float reach, float halfW)
        {
            foreach (var L in lanes)
                foreach (var c in L.cars)
                {
                    if (c.hidden || !c.t) continue;
                    var d = c.t.position - p; float hl = c.len * scale * 0.5f, along = Vector3.Dot(d, f);
                    if (along <= 0 || along > reach + hl) continue;
                    d -= f * along; d.y = 0;
                    if (d.sqrMagnitude < (halfW + hl * 0.45f) * (halfW + hl * 0.45f)) return true;
                }
            return false;
        }
        public Vector3 pivot; public float scale = 1;   // 城市整体缩小后：车道数据仍是设计尺寸，摆车时以城区原点为支点缩放
        public const float Period = 18f, Vmax = 0.06f, Gap = 0.012f;
        public const int Groups = 6;
        static readonly Color Green = new(0.3f, 1.7f, 0.6f), Yellow = new(1.8f, 1.3f, 0.2f), Red = new(1.9f, 0.22f, 0.2f);
        readonly System.Random rnd = new(7);

        public static float GroupOffset(int g) => g * Period / Groups + (g % 2) * 1.3f;
        /// <summary>路口 (a, b) 属于哪个相位组：按位置哈希（同一路口所有车道、所有灯一致）</summary>
        public static int GroupOf(Zone z, float a, float b)
        {
            // 对齐到马路中线（车道坐标偏了半个车道，不对齐的话同一路口的横竖车道会分到不同组 → 路口里撞车）
            float C = CityConst.Cell;
            a = (Mathf.Floor(a / C) + 0.5f) * C; b = (Mathf.Floor(b / C) + 0.5f) * C;
            int h = Mathf.RoundToInt(a * 1000) * 73856093 ^ Mathf.RoundToInt(b * 1000) * 19349663 ^ z.id.GetHashCode();
            return (int)((uint)h % Groups);
        }
        static float Phase(bool alongU, float t) => Mathf.Repeat(t, Period) - (alongU ? 0f : 9f);
        public static bool Go(bool alongU, float t) { float d = Phase(alongU, t); return d >= 0 && d < 6f; }
        static bool Yellowish(bool alongU, float t) { float d = Phase(alongU, t); return d >= 6f && d < 7f; }
        public static Color Light(bool alongU, float t)
        {
            float d = Phase(alongU, t);
            return d >= 0 && d < 6f ? Green : d >= 6f && d < 7f ? Yellow : Red;
        }

        /// <summary>给一辆车随机“性格”（大车更慢更稳）</summary>
        public static void Personalize(Car c, Rng rng, bool big)
        {
            c.cruise = big ? rng.Range(0.5f, 0.75f) : rng.Chance(0.15f) ? rng.Range(1.1f, 1.45f) : rng.Range(0.65f, 1.05f);
            c.accel = big ? rng.Range(0.025f, 0.04f) : rng.Range(0.04f, 0.09f);
            c.gap = rng.Range(0.8f, 1.8f);
            c.bold = !big && rng.Chance(0.3f);
        }

        // 运行时用 GPU 实例化画车（同一种车型 + 颜色一次画完），自己的渲染器关掉；编辑器里截图仍走普通渲染器
        readonly Dictionary<Mesh, List<Matrix4x4>> batches = new();
        readonly Dictionary<Mesh, Material> batchMat = new();
        bool instanced;

        void Start()
        {
            if (!Application.isPlaying) return;
            foreach (var L in lanes) foreach (var c in L.cars)
            {
                var mr = c.t.GetComponent<MeshRenderer>(); var mf = c.t.GetComponent<MeshFilter>();
                if (!mr || !mf || !mr.sharedMaterial || !mr.sharedMaterial.enableInstancing) continue;
                batchMat[mf.sharedMesh] = mr.sharedMaterial; mr.enabled = false;
            }
            instanced = batchMat.Count > 0;
        }

        void Update()
        {
            if (!hold) Step(Time.deltaTime);
            if (!instanced) return;
            foreach (var l in batches.Values) l.Clear();
            foreach (var L in lanes) foreach (var c in L.cars)
            {
                if (c.hidden || c.t.localScale.x < 0.01f) continue;
                var mesh = c.t.GetComponent<MeshFilter>().sharedMesh;
                if (!batchMat.ContainsKey(mesh)) continue;
                if (!batches.TryGetValue(mesh, out var list)) batches[mesh] = list = new List<Matrix4x4>();
                list.Add(c.t.localToWorldMatrix);
            }
            foreach (var kv in batches)
            {
                if (kv.Value.Count == 0) continue;
                var rp = new RenderParams(batchMat[kv.Key]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer };
                Graphics.RenderMeshInstanced(rp, kv.Key, 0, kv.Value);
            }
        }

        /// <summary>11-11 用户：要能捏起路上的车 —— 在 p 附近 r 内摘下一辆（这辆车离开车流，过半分钟换一辆新的进场），返回它的网格 / 材质 / 世界矩阵</summary>
        public bool TryTake(Vector3 p, float r, out Mesh mesh, out Material mat, out Matrix4x4 m)
        {
            mesh = null; mat = null; m = default; Car best = null; float bd = float.MaxValue;
            foreach (var L in lanes) foreach (var c in L.cars)
            {
                if (c.hidden || c.t.localScale.x < 0.5f) continue;
                float d = Vector3.Distance(c.t.position, p) - c.len * scale * 0.35f;
                if (d < r && d < bd) { bd = d; best = c; }
            }
            return Take(best, out mesh, out mat, out m);
        }
        /// <summary>12-13 摘下第一辆满足 hit 的车（敌车撞车按车身长方形判定用）</summary>
        public bool TryTakeWhere(System.Func<Car, bool> hit, out Mesh mesh, out Material mat, out Matrix4x4 m)
        {
            mesh = null; mat = null; m = default;
            foreach (var L in lanes) foreach (var c in L.cars) if (!c.hidden && c.t && c.t.localScale.x >= 0.5f && hit(c)) return Take(c, out mesh, out mat, out m);
            return false;
        }
        bool Take(Car best, out Mesh mesh, out Material mat, out Matrix4x4 m)
        {
            mesh = null; mat = null; m = default;
            if (best == null) return false;
            var mf = best.t.GetComponent<MeshFilter>(); var mr = best.t.GetComponent<MeshRenderer>();
            if (!mf || !mr) return false;
            mesh = mf.sharedMesh; mat = mr.sharedMaterial; m = best.t.localToWorldMatrix;
            best.hidden = true; best.wait = R(25f, 40f); best.t.localScale = Vector3.zero;
            return true;
        }
        /// <summary>12-09：只看不摘 —— p 附近 r 内最近一辆能拿的车（评分和 TryTake 一样），给抓取吸附的预选描边用</summary>
        public bool Peek(Vector3 p, float r, out Mesh mesh, out Material mat, out Matrix4x4 m)
        {
            mesh = null; mat = null; m = default; Car best = null; float bd = float.MaxValue;
            foreach (var L in lanes) foreach (var c in L.cars)
            {
                if (c.hidden || c.t.localScale.x < 0.5f) continue;
                float d = Vector3.Distance(c.t.position, p) - c.len * scale * 0.35f;
                if (d < r && d < bd) { bd = d; best = c; }
            }
            if (best == null) return false;
            var mf = best.t.GetComponent<MeshFilter>(); var mr = best.t.GetComponent<MeshRenderer>();
            if (!mf || !mr) return false;
            mesh = mf.sharedMesh; mat = mr.sharedMaterial; m = best.t.localToWorldMatrix;
            return true;
        }
        /// <summary>普通轿车的世界长度（追兵里的警车 / 皮卡等按它统一大小）</summary>
        public float TypicalLen()
        {
            var l = new List<float>(); foreach (var L in lanes) foreach (var c in L.cars) if (c.len > 0) l.Add(c.len);
            if (l.Count == 0) return 0; l.Sort(); return l[l.Count / 2] * scale;
        }

        float R(float lo, float hi) => lo + (float)rnd.NextDouble() * (hi - lo);

        float haltT; const float HaltSpread = 4.6f;   // 12-18 开场 4～6 秒交通大乱后全停成弃车
        public float HaltElapsed => haltT;
        static float lastAlarmSoundAt = -99f;
        /// <summary>12-18 附近楼塌/重砸/重物落地：触发 r 范围内停稳弃车的防盗警报（急促双闪 + 短鸣报警声，带冷却不吵耳）</summary>
        public static int TriggerCarAlarms(Vector3 p, float r, out Vector3 samplePos)
        {
            samplePos = p;
            int n = 0; float r2 = r * r;
            foreach (var t in Live)
            {
                if (!t) continue;
                foreach (var L in t.lanes)
                    foreach (var c in L.cars)
                    {
                        if (c.hidden || !c.t || c.t.localScale.x < 0.5f) continue;
                        var d = c.t.position - p; d.y = 0;
                        if (d.sqrMagnitude > r2) continue;
                        if (Random.value > 0.40f) continue;
                        c.hazard = Mathf.Max(c.hazard, 3.2f);
                        c.alarmT = Mathf.Max(c.alarmT, 3.2f);
                        if (n == 0) samplePos = c.t.position;
                        n++;
                    }
            }
            if (n > 0 && Time.time - lastAlarmSoundAt > 1.8f) lastAlarmSoundAt = Time.time;
            return n;
        }

        int policeBarCount;
        void Abandon(Car c)
        {
            if (c.abandoned) return;
            c.abandoned = true; c.stopAt = -1;
            // 12-18 战时弃车去“等红灯感”：约 65% 车辆带真实慌乱逃难斜角（8°–26°，按车长安全限幅绝不穿楼）
            if (Mathf.Abs(c.skewTo) < 0.5f && R(0, 1) < 0.65f)
            {
                float lim = Mathf.Asin(Mathf.Clamp01(0.017f / Mathf.Max(0.012f, c.len))) * Mathf.Rad2Deg;
                c.skewTo = (R(0, 1) < 0.5f ? -1 : 1) * Mathf.Min(26f, lim) * R(0.45f, 1f);
            }
            // 12-18 严格控制双闪密度：仅约 5% 急停弃车常驻双闪，其余熄火停稳（绝不满街闪烁）
            if (c.hazard <= 0 && R(0, 1) < 0.05f) c.hazard = 9999f;
            if (!c.smoking && (c.panic == PWreck || R(0, 1) < 0.10f))
            {
                c.smoking = true;
                // 冒烟事故车带 3.5°–7.5° 受损轻微侧倾，打破呆板水平停放感
                c.tiltZ = (R(0, 1) < 0.5f ? -1 : 1) * R(3.5f, 7.5f);
            }
            // 约 5% 轿车设为路口应急封控警车（每关最多 4 辆，只闪车顶红蓝警灯，不再额外叠加双闪）
            if (!c.policeBar && c.len < 0.056f && policeBarCount < 4 && R(0, 1) < 0.06f)
            {
                c.policeBar = true; policeBarCount++;
            }
        }
        public void Step(float dt)
        {
            time += dt;
            if (Halt)
            {
                haltT += dt;
                if (haltT > HaltSpread + 3.0f)
                {
                    // 全城民用车已停稳成弃车：不再模拟车流移动，只低频更新红绿灯（省 CPU 保 90 帧）
                    if (sigUs != null && Time.frameCount % 6 == 0)
                        for (int g = 0; g < sigUs.Length; g++) { float tg = time + GroupOffset(g); sigUs[g].SetColor("_Color", Light(true, tg)); sigVs[g].SetColor("_Color", Light(false, tg)); }
                    return;
                }
            }
            else { haltT = 0; policeBarCount = 0; }
            if (sigUs != null) for (int g = 0; g < sigUs.Length; g++) { float tg = time + GroupOffset(g); sigUs[g].SetColor("_Color", Light(true, tg)); sigVs[g].SetColor("_Color", Light(false, tg)); }
            // 12-13 路口占用：哪个方向的车身正压在哪个路口里（1 = 沿 u，2 = 沿 v）—— 横向的车绿灯也要等路口里的车开走
            occ.Clear();
            foreach (var L in lanes)
                for (int k = 0; k < L.stopKeys.Count; k++)
                {
                    float st = L.stopList[k].s;
                    foreach (var c in L.cars)
                    {
                        if (c.hidden) continue;
                        float head = c.s + c.len * 0.5f, tail = c.s - c.len * 0.5f;
                        if (head > st + 0.002f && tail < st + 0.11f) { occ.TryGetValue(L.stopKeys[k], out int f); occ[L.stopKeys[k]] = f | (L.alongU ? 1 : 2); }
                    }
                }
            foreach (var L in lanes)
            {
                L.cars.Sort((x, y) => y.s.CompareTo(x.s));
                Car front = null;
                for (int i = 0; i < L.cars.Count; i++)
                {
                    var c = L.cars[i];
                    if (c.hidden)
                    {
                        if (c.panic != 0) ClearPanic(c);
                        // 在起点外排队：时间到、起点空出来才进场
                        c.wait -= dt;
                        float tail = float.MaxValue; foreach (var o in L.cars) if (o != c && !o.hidden) tail = Mathf.Min(tail, o.s - o.len * 0.5f);
                        // 11-13 用户：星级越高，普通车越少（城里戒严了）—— 每辆车有个固定的序号，序号超过 Keep 的开出去以后就不再回来；星级降了再陆续回来
                        if (c.rank < 0) c.rank = R(0f, 1f);
                        // VR 城边进来的车道（enterS）：不自己进场，只等远景的车开进来（Enter）；战时 Halt 后不再补新车
                        if (!Halt && !L.closedIn && c.wait <= 0 && c.rank <= Keep && tail - L.s0 > c.len + Gap * 3 && !(exchange != null && L.enterS >= 0)) { c.hidden = false; c.s = L.s0; c.v = c.cruise * vmax * 0.6f; c.stopAt = -1; c.abandoned = false; c.smoking = false; }
                        else { c.t.localScale = Vector3.zero; continue; }
                    }
                    float limit = float.MaxValue;
                    if (front != null) limit = front.s - (front.len + c.len) * 0.5f - (c.panic == PTail && front == c.mate ? 0.0004f : Gap * c.gap) - (front.panic == PTurn ? 0.04f : 0);   // 12-17 前车在掉头：车尾甩出来那一段也让开   // 12-14 走神追尾：不留车距
                    // 红灯（和不敢冲的黄灯）：停在下一个停止线前
                    for (int si = 0; si < L.stopList.Count; si++)
                    {
                        var (st, g) = L.stopList[si];
                        float stop = st - c.len * 0.5f;
                        if (c.s > stop + 0.002f) continue;
                        float tg = time + GroupOffset(g);
                        bool go = Go(L.alongU, tg);
                        if (!go && c.bold && Yellowish(L.alongU, tg) && stop - c.s < 0.03f) go = true;   // 冲黄灯：离线很近才冲
                        // 12-13 用户：车不能穿过别的车 —— 别堵路口：前车已经慢下来、自己开进去车尾出不了路口（停止线往前 10.5cm 是路口远边），就停在停止线前等
                        // （原来排队排进路口中间，横向变绿后横穿的车直接从它身上开过去）
                        if (go && si < L.stopKeys.Count && occ.TryGetValue(L.stopKeys[si], out int of) && (of & (L.alongU ? 2 : 1)) != 0) go = false;   // 路口里还有横向的车
                        // 12-18 战时慌乱期（Halt）允许少数车直接僵在路口里，像真实交通瘫痪
                        if (go && !Halt)
                        {
                            float room = float.MaxValue;   // 进去以后最远能开到哪（车身中心）
                            if (front != null && front.v < 0.7f * front.cruise * vmax) room = front.s - (front.len + c.len) * 0.5f - Gap * c.gap;
                            // 城边出城路口此刻过不去（远景那边红灯 / 没空位）：出城停止线也是一道墙，排在它后面的车不能把车尾留在上一个路口里
                            if (exchange != null && L.exitS >= 0 && L.exitS - st < 0.5f && !exchange.Pass(L, c)) room = Mathf.Min(room, L.exitS - 0.11f / scale - c.len * 0.5f);
                            if (room - c.len * 0.5f < st + 0.105f) go = false;
                        }
                        // 慢车（公交、大车）绿灯快完了才到线：按现在的速度开不出路口（车头过远边 + 车身长）就不进 —— 剩余绿灯 + 黄灯 1s + 全红 2s 留 0.3s 余量
                        if (go && Go(L.alongU, tg) && Phase(L.alongU, tg) > 0.5f && 6f - Phase(L.alongU, tg) + 2.7f < CrossTime(c, 0.105f + c.len)) go = false;   // 绿灯刚亮一律放行（原来按半速估算，停着起步的车算出 9.9s，永远不敢走，整城堵死）
                        if (!go) limit = Mathf.Min(limit, stop);
                        break;
                    }
                    // VR 城边路口：远景那边的灯 / 空位决定能不能开出城（过了停止线的照常开过去）
                    bool gate = exchange != null && L.exitS >= 0;
                    if (gate && front == null) { float ah = exchange.Ahead(L); if (ah < float.MaxValue) limit = Mathf.Min(limit, ah - c.len * 0.5f - Gap * c.gap); }   // 12-13 前车刚开出城、正在弯里：别追上去
                    if (gate)
                    {
                        float stop = L.exitS - 0.11f / scale - c.len * 0.5f;
                        if (c.s <= stop + 0.002f && stop - c.s < 0.15f && !exchange.Pass(L, c)) limit = Mathf.Min(limit, stop);
                        else if (c.s > stop + 0.002f && c.handAt < 0 && !exchange.Pass(L, c)) limit = Mathf.Min(limit, c.s);   // 12-13 兜底：过了停止线却没拿到放行的车（停车场 / 路边开出来的）：问一次，不行就原地等
                    }
                    // 12-13 路面障碍：车道上压扁的车（车道中线左右 3cm 以内算挡 —— 两车半宽之和，擦边也不行）
                    for (int oi = 0; oi < Obstacles.Count; oi++)
                    {
                        var o = Obstacles[oi]; if (!o.t) continue;
                        var dp = pivot + (o.t.position - pivot) / scale - L.p0;
                        float so = Vector3.Dot(dp, L.dir), lim;
                        if (o.foot.x > 0)
                        {
                            // 12-14 撞开落地的车：按真实占地长方形（斜着横在路上、车尾伸进旁边车道也判得到）
                            var rt = new Vector3(L.dir.z, 0, -L.dir.x); var of = o.t.forward; of.y = 0; of = of.sqrMagnitude > 1e-6f ? of.normalized : L.dir;
                            float hx = o.foot.x / scale, hy = o.foot.y / scale, ca = Mathf.Abs(Vector3.Dot(of, L.dir)), cr = Mathf.Abs(Vector3.Dot(of, rt));
                            float extA = ca * hx + cr * hy, extL = cr * hx + ca * hy;
                            if (so + extA <= c.s - c.len * 0.3f || Mathf.Abs(Vector3.Dot(dp, rt)) > 0.012f + extL) continue;
                            lim = so - extA - c.len * 0.5f - Gap * 0.4f;
                        }
                        else
                        {
                            if (so <= c.s) continue;
                            var lat = dp - L.dir * so; lat.y = 0; if (lat.sqrMagnitude > 0.03f * 0.03f) continue;
                            lim = so - o.r / scale - c.len * 0.5f - Gap * 0.4f;
                        }
                        if (lim < limit) { limit = lim; if (lim - c.s < 0.015f && c.v < 0.15f * vmax) { o.push += dt; o.pushDir = Vector3.Cross(Vector3.up, L.dir).normalized; o.pushScale = scale; } }
                    }
                    for (int mi = 0; mi < Movers.Count; mi++)
                    {
                        // 12-13 敌车按真实占地的长方形算（原来当圆，横在路口里的警车长边横着，判不到，绿灯开过去压在它身上）
                        var mv = Movers[mi]; var dp = pivot + (mv.p - pivot) / scale - L.p0;
                        var rt = new Vector3(L.dir.z, 0, -L.dir.x); var mf = mv.f; mf.y = 0; mf = mf.sqrMagnitude > 1e-6f ? mf.normalized : L.dir;
                        float hx = mv.foot.x / scale, hy = mv.foot.y / scale, ca = Mathf.Abs(Vector3.Dot(mf, L.dir)), cr = Mathf.Abs(Vector3.Dot(mf, rt));
                        float extA = ca * hx + cr * hy, extL = cr * hx + ca * hy;   // 敌车在车道方向 / 横向上的半投影
                        float so = Vector3.Dot(dp, L.dir); if (so + extA <= c.s - c.len * 0.3f) continue;
                        float lat = Mathf.Abs(Vector3.Dot(dp, rt));
                        if (lat > 0.011f + extL) continue;   // 车半宽 + 敌车横向半投影（对向车道的不算）
                        limit = Mathf.Min(limit, so - extA - c.len * 0.5f - Gap * 0.4f);
                    }
                    // 偶尔临时靠边停一会儿（不在路口里）
                    if (c.stopAt < 0 && R(0, 1) < dt * 0.012f)
                    {
                        float at = c.s + R(0.06f, 0.2f);
                        bool nearX = false; foreach (var st in L.stops) if (Mathf.Abs(at - st) < 0.14f) nearX = true;
                        if (!nearX && at < L.s1 - 0.08f) { c.stopAt = at; c.stopT = R(1.5f, 5f); }
                    }
                    if (c.stopAt >= 0)
                    {
                        if (c.s >= c.stopAt - 0.002f && c.v < 0.002f) { c.stopT -= dt; if (c.stopT <= 0) c.stopAt = -1; }
                        if (c.stopAt >= 0) limit = Mathf.Min(limit, c.stopAt);
                    }
                    float want = c.cruise * vmax * (0.92f + 0.08f * Mathf.Sin(time * 0.7f + c.len * 97));   // 巡航时速度轻微起伏
                    if (c.tr.on) want *= c.tr.v;                                                       // 12-13 在弯里：减速拐过来
                    else if (gate && c.handAt >= 0 && exchange is ITurnAhead ta) want *= Mathf.Lerp(ta.TurnV(c), 1, Mathf.Clamp01((c.handAt - c.s) * scale / 0.15f));   // 开出城要拐弯：进弯前提前减速
                    if (c.panic != 0) want *= PanicWant(c, dt);                                        // 12-14 慌乱加速 / 事故后缓行
                    float target = Mathf.Clamp((limit - c.s) * 3f, 0, want);
                    if (c.rank < 0) c.rank = R(0f, 1f);
                    if (c.kickT >= 0) { c.kickT += dt; c.v = Mathf.MoveTowards(c.v, 0, vmax * 3 * dt); if (c.kickT >= c.kickDur) c.kickT = -1; }   // 12-14 被撞开：停下来晃，晃完接着开
                    else if (c.panic == PTurn) c.v = 0;   // 12-17 掉头：位置由 TurnPose 算，车道坐标不动
                    else if (c.panic == PBrake || c.panic == PWreck) c.v = Mathf.MoveTowards(c.v, 0, vmax * 3.2f * dt);   // 12-14 急刹 / 撞了停在原地
                    else if (c.panic == PTail) c.v = Mathf.Min(Mathf.MoveTowards(c.v, Mathf.Max(c.v, want), c.accel * 2f * dt), Mathf.Max(0, limit - c.s) / Mathf.Max(dt, 1e-4f));   // 12-14 走神：不减速，直到撞上
                    else if (Halt && haltT > 1.2f + c.rank * (HaltSpread - 1.2f))
                    {
                        Abandon(c);
                        c.v = Mathf.MoveTowards(c.v, 0, vmax * (0.65f + 0.35f * c.gap) * dt);
                        c.skew = Mathf.MoveTowards(c.skew, c.skewTo, 42f * dt);
                    }   // 12-18 战时混乱结束：1～1.5 秒刹停歪在原地成弃车
                    else
                    c.v = target < c.v ? target : Mathf.MoveTowards(c.v, target, c.accel * dt);
                    c.s = Mathf.Min(c.s + c.v * dt, Mathf.Max(c.s, limit));
                    if (c.panic == PTail && front != null && front == c.mate && c.s >= front.s - (front.len + c.len) * 0.5f - 0.0008f) RearEnd(L, i, c);   // 12-14 撞上了
                    if (c.tr.on && c.s >= c.tr.end) c.tr.on = false;
                    if (gate && c.s >= (c.handAt >= 0 ? c.handAt : L.exitS))
                    {
                        // 开过城边路口中心：交给远景车流（同一辆车接着开），这边藏起来等远景的车开进来再用
                        if (exchange.Exit(L, c))
                        {
                            c.hidden = true; c.wait = 0; c.t.localScale = Vector3.zero; c.handAt = -1; c.tr.on = false;
                            continue;
                        }
                        c.s = c.handAt >= 0 ? c.handAt : L.exitS; c.v = 0;   // 12-13 交不出去：停在交接点等（原来强插进远景车道，正好压在别的车身上）
                    }
                    if (!gate && c.s > L.s1)
                    {
                        // 开出去了：隔一段随机时间再进场（冷清的车道等得更久）
                        c.hidden = true; c.wait = R(0.5f, 6f) / Mathf.Max(0.2f, L.density); c.t.localScale = Vector3.zero;
                        continue;
                    }
                    Place(L, c);
                    front = c;
                }
            }
        }

        /// <summary>从现在的速度起步加速到巡航，开过 d 要几秒（匀加速 + 匀速）</summary>
        float CrossTime(Car c, float d)
        {
            float vc = Mathf.Max(c.cruise * vmax * 0.92f, 0.002f), v0 = Mathf.Min(c.v, vc), a = Mathf.Max(c.accel, 0.005f);
            float tAcc = (vc - v0) / a, dAcc = (v0 + vc) * 0.5f * tAcc;
            return d <= dAcc ? (Mathf.Sqrt(v0 * v0 + 2 * a * d) - v0) / a : tAcc + (d - dAcc) / vc;
        }

        void Place(Lane L, Car c)
        {
            bool ex = exchange != null;   // 和远景交接的那头不缩放（车是从远景接过来 / 交出去的，不是凭空出现）
            float k = (ex && L.enterS >= 0 ? 1 : Mathf.Clamp01((c.s - L.s0) / 0.04f)) * (ex && L.exitS >= 0 ? 1 : Mathf.Clamp01((L.s1 - c.s) / 0.04f));
            var pos = pivot + (L.p0 + L.dir * c.s - pivot) * scale; var rot = Quaternion.LookRotation(L.dir, Vector3.up);
            if (c.tr.on && c.s < c.tr.end) { EvalTurn(c.tr, (c.tr.end - c.s) * scale, out pos, out var f); rot = Quaternion.LookRotation(f, Vector3.up); }
            if (c.kickT >= 0)
            {
                // 12-14 撞开：0.3 秒冲出去 → 停一会儿 → 后 60% 的时间慢慢漂回航线；同时绕船身纵轴左右摇（越来越小）
                float u = c.kickT / Mathf.Max(0.01f, c.kickDur);
                float o = u < 0.1f ? Mathf.SmoothStep(0, 1, u / 0.1f) : u < 0.4f ? 1 : 1 - Mathf.SmoothStep(0, 1, (u - 0.4f) / 0.6f);
                pos += c.kick * o;
                rot *= Quaternion.Euler(0, 0, Mathf.Sin(c.kickT * 8f) * 13f * Mathf.Exp(-c.kickT * 1.3f));
            }
            if (c.panic == PTurn) TurnPose(L, c, out pos, out rot);   // 12-17 开场掉头
            if (c.skew != 0) rot *= Quaternion.Euler(0, c.skew, 0);   // 12-14 撞歪了
            if (c.tiltZ != 0) rot *= Quaternion.Euler(0, 0, c.tiltZ); // 12-18 事故受损车轻微侧倾
            if (c.panic == PWreck && c.panicT < 0.7f) rot *= Quaternion.Euler(Mathf.Sin(c.panicT * 30f) * 4f * (1 - c.panicT / 0.7f), 0, 0);   // 撞上那一下车身点头
            c.t.SetPositionAndRotation(pos, rot);
            c.t.localScale = Vector3.one * k;
        }
    }
}
