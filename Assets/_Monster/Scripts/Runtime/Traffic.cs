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
    public class Traffic : MonoBehaviour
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
            public float tk = 1; public Vector3 fp; public Quaternion fr;                    // 12-11 VR：从城外拐进来，tk 0→1 从路口原来的位置 / 朝向平滑转过来
        }
        public class Lane
        {
            public Vector3 p0, dir; public float s0, s1; public bool alongU;
            public List<float> stops = new();                         // 停止线（车头位置，升序）
            public List<(float s, int g)> stopList = new();           // 停止线 + 该路口的相位组
            public float density = 1;
            public List<Car> cars = new();
            /// <summary>12-11 VR：车道这头连着城边路口（路口中心的车道坐标）。≥ 0 = 这头和远景车流（Game.VrTraffic）交接：不缩放淡入淡出、不自己进场</summary>
            public float enterS = -1, exitS = -1;
        }
        /// <summary>12-11 用户：VR 里可攻击范围内外的车流要流通 —— 城边路口两头交接（远景车流实现）</summary>
        public interface IExchange
        {
            /// <summary>车开到城边路口停止线前：能不能过（远景那边这个路口的灯 + 有没有空位）</summary>
            bool Pass(Lane L, Car c);
            /// <summary>车开过城边路口中心：交给远景车流（这边随后藏起来，等远景的车开进来再用）</summary>
            void Exit(Lane L, Car c);
        }
        public IExchange exchange;
        /// <summary>VR：开打广播后不原地刹停（Halt 不生效）—— 城里城外一直流通，城里车多车少只按星级（Keep：开进城的车要序号 ≤ Keep，城里的车照常开出城）</summary>
        public bool flowing;
        /// <summary>12-12 用户：开局车就要在路上，不能像后长出来的 —— 进场 / 建城期间只冻住（不走、照常画），不再关掉整个组件（关掉后实例化绘制也停了，车全看不见）</summary>
        public bool hold;
        /// <summary>远景的车开进城：在车道 L 上找一辆藏着的车，换成同一种车型 / 颜色放到 s（设计坐标）。没有空车 / 位置被占 / 已经在疏散 → null</summary>
        public Car Enter(Lane L, Mesh mesh, float len, float s, float v)
        {
            if (Halt && !flowing) return null;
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
            pick.len = len; pick.hidden = false; pick.s = s; pick.v = v; pick.stopAt = -1;
            Place(L, pick);
            return pick;
        }

        public List<Lane> lanes = new();
        public Material sigU, sigV;          // 船道没有灯（保留兼容旧字段）
        public Material[] sigUs, sigVs;      // 每个相位组一对灯色材质
        public float time = 2f;
        public float vmax = Vmax;            // 船用更慢的速度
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

        float haltT; const float HaltSpread = 5.5f;
        public void Step(float dt)
        {
            time += dt;
            if (Halt && !flowing) { haltT += dt; if (haltT > HaltSpread + 3.5f) { if (sigUs != null && Time.frameCount % 6 == 0) for (int g = 0; g < sigUs.Length; g++) { float tg = time + GroupOffset(g); sigUs[g].SetColor("_Color", Light(true, tg)); sigVs[g].SetColor("_Color", Light(false, tg)); } return; } } else haltT = 0;   // 都停稳了：只让红绿灯接着变
            if (sigUs != null) for (int g = 0; g < sigUs.Length; g++) { float tg = time + GroupOffset(g); sigUs[g].SetColor("_Color", Light(true, tg)); sigVs[g].SetColor("_Color", Light(false, tg)); }
            foreach (var L in lanes)
            {
                L.cars.Sort((x, y) => y.s.CompareTo(x.s));
                Car front = null;
                for (int i = 0; i < L.cars.Count; i++)
                {
                    var c = L.cars[i];
                    if (c.hidden)
                    {
                        // 在起点外排队：时间到、起点空出来才进场
                        c.wait -= dt;
                        float tail = float.MaxValue; foreach (var o in L.cars) if (o != c && !o.hidden) tail = Mathf.Min(tail, o.s - o.len * 0.5f);
                        // 11-13 用户：星级越高，普通车越少（城里戒严了）—— 每辆车有个固定的序号，序号超过 Keep 的开出去以后就不再回来；星级降了再陆续回来
                        if (c.rank < 0) c.rank = R(0f, 1f);
                        // VR 城边进来的车道（enterS）：不自己进场，只等远景的车开进来（Enter）
                        if ((!Halt || flowing) && c.wait <= 0 && c.rank <= Keep && tail - L.s0 > c.len + Gap * 3 && !(exchange != null && L.enterS >= 0)) { c.hidden = false; c.s = L.s0; c.v = c.cruise * vmax * 0.6f; c.stopAt = -1; }
                        else { c.t.localScale = Vector3.zero; continue; }
                    }
                    float limit = float.MaxValue;
                    if (front != null) limit = front.s - (front.len + c.len) * 0.5f - Gap * c.gap;
                    // 红灯（和不敢冲的黄灯）：停在下一个停止线前
                    foreach (var (st, g) in L.stopList)
                    {
                        float stop = st - c.len * 0.5f;
                        if (c.s > stop + 0.002f) continue;
                        float tg = time + GroupOffset(g);
                        bool go = Go(L.alongU, tg);
                        if (!go && c.bold && Yellowish(L.alongU, tg) && stop - c.s < 0.03f) go = true;   // 冲黄灯：离线很近才冲
                        if (!go) limit = Mathf.Min(limit, stop);
                        break;
                    }
                    // VR 城边路口：远景那边的灯 / 空位决定能不能开出城（过了停止线的照常开过去）
                    bool gate = exchange != null && L.exitS >= 0;
                    if (gate)
                    {
                        float stop = L.exitS - 0.11f / scale - c.len * 0.5f;
                        if (c.s <= stop + 0.002f && stop - c.s < 0.15f && !exchange.Pass(L, c)) limit = Mathf.Min(limit, stop);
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
                    float target = Mathf.Clamp((limit - c.s) * 3f, 0, want);
                    if (c.rank < 0) c.rank = R(0f, 1f);
                    if (Halt && !flowing && haltT > c.rank * HaltSpread) { c.v = Mathf.MoveTowards(c.v, 0, vmax * (0.42f + 0.25f * c.gap) * dt); c.stopAt = -1; }   // 轮到它了：1.4～2.2 秒刹停
                    else
                    c.v = target < c.v ? target : Mathf.MoveTowards(c.v, target, c.accel * dt);
                    c.s = Mathf.Min(c.s + c.v * dt, Mathf.Max(c.s, limit));
                    if (c.tk < 1) c.tk = Mathf.Min(1, c.tk + c.v * scale * dt / 0.14f);
                    if (gate && c.s >= L.exitS)
                    {
                        // 开过城边路口中心：交给远景车流（同一辆车接着开），这边藏起来等远景的车开进来再用
                        exchange.Exit(L, c);
                        c.hidden = true; c.wait = 0; c.t.localScale = Vector3.zero;
                        continue;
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

        void Place(Lane L, Car c)
        {
            bool ex = exchange != null;   // 和远景交接的那头不缩放（车是从远景接过来 / 交出去的，不是凭空出现）
            float k = (ex && L.enterS >= 0 ? 1 : Mathf.Clamp01((c.s - L.s0) / 0.04f)) * (ex && L.exitS >= 0 ? 1 : Mathf.Clamp01((L.s1 - c.s) / 0.04f));
            var pos = pivot + (L.p0 + L.dir * c.s - pivot) * scale; var rot = Quaternion.LookRotation(L.dir, Vector3.up);
            if (c.tk < 1) { float e = c.tk * c.tk * (3 - 2 * c.tk); pos = Vector3.Lerp(c.fp, pos, e); rot = Quaternion.Slerp(c.fr, rot, e); }
            c.t.SetPositionAndRotation(pos, rot);
            c.t.localScale = Vector3.one * k;
        }
    }
}
