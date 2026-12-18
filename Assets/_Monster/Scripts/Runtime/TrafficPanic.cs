// 12-14 用户：像灾难片里那样 —— 巨兽一闹，车就不听指挥了，然后堵车、出事故。
// 这里只管车道上的部分：每辆车的失控状态、速度、撞上那一下（回弹、车身撞歪），以及给导演（GameViewPanic.cs）挑车用的查询。
// 挑哪辆车、双闪 / 刹车灯 / 白汽 / 声音、慌不择路冲到路边弃车都在 GameViewPanic.cs。
//
// 状态（Car.panic）：
//   PRush  慌了：猛踩油门（1.45 倍）、黄灯照冲，几秒后回神
//   PBrake 急刹：前车看见巨兽一脚刹死，停在车道上（后车没撞上就缓一缓接着开）
//   PTail  走神：后车不减速反而加速（回头看巨兽）、不留车距，一直贴到前车车尾 —— 撞上
//   PWreck 事故：两车停在原地，车身撞歪几度，打双闪；后面的车排队（就是堵车）。七到十一秒后
//   PLeave 收尾：慢慢开走（半速），车身慢慢摆正，双闪再闪几秒
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Monster
{
    public partial class Traffic
    {
        public const byte PRush = 1, PBrake = 2, PTail = 3, PWreck = 4, PLeave = 5;
        /// <summary>撞上那一下：(车流, 前车, 后车, 撞点世界坐标) —— GameView 放火花、扬尘、撞击声</summary>
        public static Action<Traffic, Car, Car, Vector3> Crashed;
        /// <summary>全城民用车刹停已停稳成弃车（VR / MR 统一：乱完就停）</summary>
        public bool Settled => Halt && haltT > HaltSpread + 3.0f;

        /// <summary>车道坐标 s → 世界坐标</summary>
        public Vector3 World(Lane L, float s) => pivot + (L.p0 + L.dir * s - pivot) * scale;

        public static void ClearPanic(Car c) { c.panic = 0; c.panicT = 0; c.mate = null; c.skew = c.skewTo = 0; c.hazard = 0; c.abandoned = false; c.smoking = false; c.tiltZ = 0; c.policeBar = false; }

        /// <summary>每帧：推进失控计时、到点换状态；返回巡航速度倍数</summary>
        float PanicWant(Car c, float dt)
        {
            c.panicT += dt;
            c.skew = Mathf.MoveTowards(c.skew, c.skewTo, (c.panic == PWreck ? 80f : 5f) * dt);   // 撞歪是一下子的，摆正是慢慢的
            switch (c.panic)
            {
                case PRush: if (c.panicT > c.panicDur) ClearPanic(c); return 1.45f;
                case PBrake: if (c.panicT > c.panicDur) { if (Halt) Abandon(c); else Leave(c, 1.2f, 0); } return Halt ? 0 : 1;
                case PTail: if (c.panicT > c.panicDur) { if (Halt) Abandon(c); else Leave(c, 1.2f, 0); } return 1.5f;   // 走神的司机还在踩油门（回头看巨兽）
                case PWreck:
                    if (Halt) { c.smoking = true; c.abandoned = true; return 0; }   // 12-18 战时追尾后停成冒烟弃车，不强行全亮双闪
                    if (c.panicT > c.panicDur) Leave(c, 3.5f, 4f); return 0;
                case PLeave: if (c.panicT > c.panicDur && Mathf.Abs(c.skew) < 0.01f) ClearPanic(c); else if (c.hazard > 0) c.hazard -= dt; return 0.5f;
                case PTurn:
                    if (c.panicT > c.panicDur)
                    {
                        if (Halt && haltT > HaltSpread * 0.7f) { c.panic = PWreck; c.panicT = 0; c.panicDur = 9999f; c.v = 0; Abandon(c); return 0; }
                        c.panic = PRush; c.panicT = 0; c.panicDur = R(2.2f, 3.6f); c.bold = true; c.v = c.cruise * vmax * 0.35f;
                    }
                    return 0;   // 12-17 掉完头：一脚油门跑，混乱期过就刹停弃车
            }
            return 1;
        }
        static void Leave(Car c, float dur, float hazard) { c.panic = PLeave; c.panicT = 0; c.panicDur = dur; c.skewTo = 0; c.mate = null; c.hazard = hazard; }

        /// <summary>后车 c（车道里排第 i）撞上前车：回弹一点、两车撞歪、都停下打双闪</summary>
        void RearEnd(Lane L, int i, Car c)
        {
            var m = c.mate; if (m == null) return;
            // 回弹：车长的一成，但不能退到后面那辆车身上（排在后面的车这一帧还没动）
            float room = 1;
            for (int j = i + 1; j < L.cars.Count; j++) { var b = L.cars[j]; if (b.hidden) continue; room = c.s - b.s - (c.len + b.len) * 0.5f - 0.004f; break; }
            float back = Mathf.Clamp(c.len * 0.1f, 0, Mathf.Max(0, room));
            c.s -= back;
            // 撞歪的角度：回弹留出的空当越小越少歪（车角不插进前车）；车越长越少歪（车头不伸进对向车道：横向多出来的不超过 4mm）
            float lim = Mathf.Asin(Mathf.Clamp01(0.008f / Mathf.Max(0.01f, c.len))) * Mathf.Rad2Deg;
            float sk = Mathf.Min(7f, lim) * Mathf.Clamp01(back / (c.len * 0.1f)) * R(0.6f, 1f), sg = R(0, 1) < 0.5f ? -1 : 1;
            float limM = Mathf.Asin(Mathf.Clamp01(0.008f / Mathf.Max(0.01f, m.len))) * Mathf.Rad2Deg;
            c.panic = PWreck; c.panicT = 0; c.panicDur = R(7f, 11f); c.v = 0; c.skewTo = sk * sg; c.hazard = Halt ? (R(0, 1) < 0.35f ? 9999f : 0f) : 1; c.smoking = true;
            m.panic = PWreck; m.panicT = 0; m.panicDur = c.panicDur + R(0.3f, 1.2f); m.v = 0; m.skewTo = -sg * Mathf.Min(3.5f, limM) * Mathf.Clamp01(back / (c.len * 0.1f)) * R(0.5f, 1f); m.hazard = Halt ? (R(0, 1) < 0.25f ? 9999f : 0f) : 1; m.mate = null;
            var at = World(L, m.s - m.len * 0.5f) + Vector3.up * (m.len * scale * 0.12f);
            Crashed?.Invoke(this, m, c, at);
        }

        /// <summary>车身占的这一段 [s0, s1]（车道坐标）碰没碰到路口（停止线 → 往前 10.5cm 是路口远边）：事故不出在路口里</summary>
        public static bool NearStop(Lane L, float s0, float s1)
        {
            foreach (var st in L.stops) if (st + 0.112f > s0 && st - 0.006f < s1) return true;
            return false;
        }
        bool FarFromEnds(Lane L, float s0, float s1)
        {
            if (s0 < L.s0 + 0.12f || s1 > L.s1 - 0.2f) return false;
            if (L.exitS >= 0 && s1 > L.exitS - 0.25f) return false;   // VR 城边交接口附近不出事（要交给远景车流）
            if (L.enterS >= 0 && s0 < L.enterS + 0.1f) return false;
            return true;
        }
        public bool Free(Car c) => !c.hidden && c.t && c.t.localScale.x > 0.99f && c.panic == 0 && c.kickT < 0 && !c.tr.on;

        /// <summary>
        /// 挑一对车演追尾：同一车道前后挨着、都在开、离 center 在 [rMin, rMax] 内、ok(前车位置) 通过；
        /// 两车之间和前方一小段没有停止线 / 路口，离车道两头远。成功：前车急刹，后车走神。返回前车世界坐标
        /// </summary>
        public bool TryRearEnd(Vector3 center, float rMin, float rMax, Func<Vector3, bool> ok, out Vector3 at, out Car front, out Car tail)
        {
            at = default; front = tail = null;
            var cand = new List<(Car m, Car c, Vector3 p)>();
            foreach (var L in lanes)
            {
                for (int i = 0; i + 1 < L.cars.Count; i++)
                {
                    var m = L.cars[i]; if (!Free(m)) continue;
                    Car c = null; for (int j = i + 1; j < L.cars.Count; j++) if (!L.cars[j].hidden) { c = L.cars[j]; break; }
                    if (c == null || !Free(c) || c.len > 0.075f) continue;   // 公交不当肇事车
                    if (c.v < 0.3f * c.cruise * vmax) continue;   // 后车在开就行；前车停着（等红灯）也会被追尾
                    bool mv = m.v > 0.2f * m.cruise * vmax;
                    float gap = m.s - c.s - (m.len + c.len) * 0.5f;
                    if (gap < c.len * 0.5f || gap > c.len * 9f) continue;
                    if (!FarFromEnds(L, c.s - c.len, m.s + m.len) || NearStop(L, m.s - m.len * 0.5f - c.len * 1.15f, m.s + m.len * 0.5f + (mv ? 0.015f : -0.0065f))) continue;   // 撞车的地方（前车刹停的位置 + 贴上来的后车）不在路口里；后车追过来要过红灯就会被拦下，追不上自动作废
                    bool between = false; foreach (var st in L.stops) if (st > c.s + c.len * 0.5f - 0.001f && st < m.s - m.len * 0.5f) between = true;
                    if (between) continue;   // 两车之间隔着路口：后车会被红灯拦下，演不成
                    var p = World(L, m.s); var d = p - center; d.y = 0; float dist = d.magnitude;
                    if (dist < rMin || dist > rMax || (ok != null && !ok(p))) continue;
                    cand.Add((m, c, p));
                }
            }
            if (cand.Count == 0) return false;
            var k = cand[rnd.Next(cand.Count)];
            k.m.panic = PBrake; k.m.panicT = 0; k.m.panicDur = 7f;   // 本来就停着（等红灯）的：照样算“刹着”，不让它绿灯起步溜走
            k.c.panic = PTail; k.c.panicT = 0; k.c.panicDur = 8f; k.c.mate = k.m;
            at = k.p; front = k.m; tail = k.c;
            return true;
        }

        /// <summary>center 附近 r 内最多 max 辆车慌了：猛踩油门、黄灯照冲；返回这些车（放喇叭用）</summary>
        public int TryRush(Vector3 center, float r, int max, Func<Vector3, bool> ok, List<Car> outCars)
        {
            int n = 0;
            foreach (var L in lanes)
                foreach (var c in L.cars)
                {
                    if (n >= max || !Free(c) || c.v < 0.2f * c.cruise * vmax) continue;
                    var d = c.t.position - center; d.y = 0; if (d.magnitude > r || (ok != null && !ok(c.t.position))) continue;
                    if (R(0, 1) < 0.45f) continue;
                    c.panic = PRush; c.panicT = 0; c.panicDur = R(4f, 7f); c.bold = true; n++;
                    outCars?.Add(c);
                }
            return n;
        }

        /// <summary>堵车里按喇叭的车：排在事故车后面、差不多停住的（随机挑一辆），返回它的世界坐标</summary>
        public bool JamHonker(out Vector3 at)
        {
            at = default; int seen = 0;
            foreach (var L in lanes)
            {
                bool behindWreck = false;
                foreach (var c in L.cars)   // 车道里的车按 s 从前到后排好了
                {
                    if (c.hidden) continue;
                    if (c.panic == PWreck) { behindWreck = true; continue; }
                    if (!behindWreck || c.panic != 0 || c.v > 0.12f * vmax) continue;
                    seen++; if (R(0, 1) * seen < 1) at = c.t.position;   // 蓄水池抽样：每辆等概率
                }
            }
            return seen > 0;
        }

        /// <summary>全城还在出事的（急刹 / 走神 / 事故）车有几辆</summary>
        public static int Wrecks
        {
            get
            {
                int n = 0;
                foreach (var t in Live) if (t) foreach (var L in t.lanes) foreach (var c in L.cars) if (!c.hidden && (c.panic == PWreck || c.panic == PTail || c.panic == PBrake)) n++;
                return n;
            }
        }
    
        // ───── 12-17 开场：脚边的车看见巨兽 —— 按喇叭、原地掉头（画半个圈拐进对向车道），掉过头猛踩油门跑 ─────
        public const byte PTurn = 6;
        /// <summary>center 周围 [rMin, rMax]（世界距离）内、车头正朝 center 开过来的车，最多 max 辆原地掉头。
        /// 只挑掉得开的：前方 4cm、对向车道前后各一段都没车，不在路口里、不在车道两头；它后面那辆车一脚刹住（看着它掉头）</summary>
        public int TryUTurn(Vector3 center, float rMin, float rMax, int max, List<Car> outCars)
        {
            var cand = new List<(Lane L, Car c, Lane L2, float s2, float dist)>();
            foreach (var L in lanes)
                for (int i = 0; i < L.cars.Count; i++)
                {
                    var c = L.cars[i];
                    if (!Free(c) || c.tr.on || c.stopAt >= 0) continue;
                    var p = World(L, c.s); var d = center - p; d.y = 0; float dist = d.magnitude;
                    if (dist < rMin || dist > rMax || Vector3.Dot(L.dir, d) < 0.5f * dist) continue;   // 车头朝着玩家
                    const float bulge = 0.036f;
                    if (!FarFromEnds(L, c.s - c.len, c.s + c.len + bulge) || NearStop(L, c.s - c.len * 0.5f, c.s + c.len * 0.5f)) continue;   // 车身本身不在路口里就行（车头往前拱进人行横道没关系，真实城市就常在路口前掉头）
                    if (i > 0) { var f = L.cars[i - 1]; if (!f.hidden && f.s - f.len * 0.5f < c.s + c.len * 0.5f + bulge + 0.01f) continue; }
                    // 对向车道：方向相反、横向隔 3～7cm、这一点在车道范围里、前后都空着
                    var lp = L.p0 + L.dir * c.s;
                    foreach (var L2 in lanes)
                    {
                        if (L2 == L || Vector3.Dot(L2.dir, L.dir) > -0.98f) continue;
                        var q = lp - L2.p0; float s2 = Vector3.Dot(q, L2.dir); var lat = q - L2.dir * s2; lat.y = 0;
                        if (lat.magnitude < 0.03f || lat.magnitude > 0.07f) continue;
                        if (!FarFromEnds(L2, s2 - bulge - c.len, s2 + c.len)) continue;   // 对向车道不查路口：路口两段只剩 8cm，车身 + 拱出去那截放不下；有没有车下面单独查
                        bool free = true;
                        foreach (var o in L2.cars) if (!o.hidden && o.s + o.len * 0.5f > s2 - bulge - c.len - Gap * 3 && o.s - o.len * 0.5f < s2 + c.len + Gap) { free = false; break; }
                        if (!free) continue;
                        cand.Add((L, c, L2, s2, dist)); break;
                    }
                }
            cand.Sort((x, y) => x.dist.CompareTo(y.dist));
            int n = 0; var used = new HashSet<Lane>();
            foreach (var k in cand)
            {
                if (n >= max) break;
                if (used.Contains(k.L) || used.Contains(k.L2)) continue;   // 一条街只掉一辆（两辆挤在一起掉头会互相压到）
                used.Add(k.L); used.Add(k.L2);
                var c = k.c; int i = k.L.cars.IndexOf(c);
                for (int j = i + 1; j < k.L.cars.Count; j++) { var b = k.L.cars[j]; if (b.hidden) continue; if (b.panic == 0) { b.panic = PBrake; b.panicT = 0; b.panicDur = 2.2f; } break; }   // 后车急刹，等它掉完头
                c.turnP0 = k.L.p0 + k.L.dir * c.s; c.turnD0 = k.L.dir;
                k.L.cars.RemoveAt(i); c.s = k.s2; c.v = 0; k.L2.cars.Add(c); k.L2.cars.Sort((x, y) => y.s.CompareTo(x.s));
                c.panic = PTurn; c.panicT = 0; c.panicDur = R(1.1f, 1.4f) + n * 0.25f; c.stopAt = -1;
                outCars?.Add(c); n++;
            }
            return n;
        }
        /// <summary>掉头中的位置 / 朝向：半个圈（往原来车头方向拱出去 1.45 倍半径），先慢后快再慢</summary>
        void TurnPose(Lane L, Car c, out Vector3 pos, out Quaternion rot)
        {
            float u = Mathf.SmoothStep(0, 1, Mathf.Clamp01((c.panicT - 0.25f) / Mathf.Max(0.1f, c.panicDur - 0.25f)));   // 先按喇叭 0.25 秒再打方向
            var p1 = c.turnP0; var p2 = L.p0 + L.dir * c.s; var mid = (p1 + p2) * 0.5f; var sd = p2 - p1; float r = sd.magnitude * 0.5f; sd = r > 1e-5f ? sd / (2 * r) : Vector3.right;
            float th = u * Mathf.PI, b = 1.45f;
            var lp = mid - sd * r * Mathf.Cos(th) + c.turnD0 * (r * b * Mathf.Sin(th));
            var hd = sd * r * Mathf.Sin(th) + c.turnD0 * (r * b * Mathf.Cos(th)); hd.y = 0;
            pos = pivot + (lp - pivot) * scale;
            rot = Quaternion.LookRotation(hd.sqrMagnitude > 1e-8f ? hd.normalized : c.turnD0, Vector3.up) * Quaternion.Euler(0, 0, Mathf.Sin(th) * 4f);   // 甩尾时车身往外侧歪一点
        }
    }
}
