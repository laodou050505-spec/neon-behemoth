// 12-14 用户：像灾难片里那样 —— 巨兽一闹，车就不听指挥了，然后堵车、出事故。这里是“导演”：
//   · 什么时候乱：开打广播之后。楼塌、塔倒会让城里“升温”（PanicAt），越热事故越频繁（九秒一起 → 不到三秒一起），事故优先出在刚塌楼的地方、其次是玩家眼前
//   · 三种事故（每种都有 预警 → 发生 → 收尾）：
//       急刹追尾：前车刹车灯一亮、轮胎尖啸 → 后车按着喇叭撞上去（火花、扬尘、钣金闷响）→ 两车撞歪停在车道上打双闪、车头冒白汽，后面排起长队、此起彼伏的喇叭 → 七到十一秒后慢慢开走
//       失控打横：轮胎尖啸、双闪 → 甩尾漂移横到马路中间（一路轮胎白烟，对向的车猛按喇叭停下）→ 两头都堵死，喇叭此起彼伏 →
//                 八到十二秒后回过神，摆正倒回自己车道接着开；实在回不去就扔在那儿（后面的车把它顶开）。一条路只有两条车道宽、没有路肩，开不到“路边”
//       慌了乱冲：几辆车猛踩油门、闪大灯、长按喇叭冲黄灯
//   · MR 里全城会刹停：只在刹停的那几秒里连着出两三起追尾（急刹时后车没刹住）
//   · 落点 / 歪斜都查过：整个车身在路面上、不碰任何车 / 护盾 / 状态牌、不进路口（复用撞开那套 KnockFits）
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Monster.Game
{
    public partial class GameView
    {
        float panicHeat, panicNext = -1, panicAtT = -99, jamCd, haltSeen = -1; Vector3 panicAt; int ditched;
        int pendKind = -1; float pendUntil, pendCd; Vector3 pendCtr; float pendR0, pendR1;   // 这一刻没有合适的车：接下来 2 秒里每 0.1 秒再找一次
        readonly List<Ditch> ditches = new();
        readonly List<(float t, string n, Vector3 p, float v, float pi)> later = new();
        readonly List<Traffic.Car> rushTmp = new();
        static readonly Color HazardC = new(1f, 0.42f, 0.04f), BrakeC = new(1f, 0.12f, 0.08f), HeadC = new(1f, 0.97f, 0.85f);

        /// <summary>楼塌 / 塔倒：p 附近升温（越热事故越多），下一起事故提前、出在这附近</summary>
        public void PanicAt(Vector3 p, float heat)
        {
            panicHeat = Mathf.Min(1.5f, panicHeat + heat); panicAt = p; panicAtT = game.time;
            if (panicNext > 0) panicNext = Mathf.Min(panicNext, game.time + Random.Range(0.5f, 1.4f));
        }

        void UpdatePanic(float dt)
        {
            Traffic.Crashed = OnCarCrash;
            for (int i = later.Count - 1; i >= 0; i--) if (game.time >= later[i].t) { var l = later[i]; MonsterAudio.Play(l.n, l.p, l.v, l.pi); later.RemoveAt(i); }
            UpdateDitches(dt);
            DrawPanicLights(dt);
            panicHeat = Mathf.Max(0, panicHeat - dt * 0.04f);
            if (!Traffic.Halt || game.tut != null) return;   // 开打广播之后才乱；教学关不乱
            bool settling = false;
            foreach (var tr in Traffics) { if (!tr || tr.name == "Boats" || !tr.isActiveAndEnabled) continue; if (!tr.Settled) settling = true; }
            if (settling) JamHorns(dt);
            if (!settling) return;   // 12-18 战时混乱结束、全城民用车已成弃车：不再制造新行驶事故
            if (haltSeen < 0)
            {
                haltSeen = game.time;
                // 开场乱完即停窗口（约 4～6 秒）：立刻集中爆发多起追尾、打横与慌乱冲刺，让停下后的街道呈现真实战时事故集群
                var c00 = cam0.position; c00.y = CityY();
                RearEnd(c00, 0.2f, 2.0f, InView);
                RearEnd(c00, 0.2f, 2.4f, null);
                RearEnd(c00, 0.25f, 2.6f, null);
                TryDitch(c00, 0.25f, 1.8f, InView);
                TryDitch(c00, 0.3f, 2.2f, null);
                Rush(c00, 1.8f, null);
                panicNext = game.time + Random.Range(0.8f, 1.4f);
            }
            if (pendKind >= 0)
            {
                pendCd -= dt;
                if (pendCd <= 0)
                {
                    pendCd = 0.1f;
                    bool done = pendKind == 0 ? RearEnd(pendCtr, pendR0, pendR1, InView) : TryDitch(pendCtr, pendR0, pendR1, InView);
                    if (done || game.time > pendUntil) pendKind = -1;
                }
            }
            if (game.time < panicNext) return;
            panicNext = game.time + Random.Range(0.9f, 1.6f);
            var cam = cam0; var c0 = cam.position; c0.y = CityY();
            bool fresh = game.time - panicAtT < 5f;
            Vector3 ctr = fresh ? panicAt : c0; float r0 = fresh ? 0 : 0.25f, r1 = fresh ? 0.8f : 1.8f;
            System.Func<Vector3, bool> ok = InView;
            float roll = Random.value;
            if (roll < 0.55f && Traffic.Wrecks < 10) { if (!RearEnd(ctr, r0, r1, ok)) Pend(0, fresh ? c0 : ctr, fresh); }
            else if (roll < 0.85f && ditched < 6 && ditches.Count < 4) { if (!TryDitch(ctr, r0, r1, ok)) Pend(1, fresh ? c0 : ctr, fresh); }
            else Rush(ctr, fresh ? 0.7f : 1.4f, ok);
        }

        /// <summary>自检用：每辆打横的车的阶段 / 计时 / 回不去车道的原因</summary>
        public string DebugDitches() { var sb = new System.Text.StringBuilder(); foreach (var d in ditches) sb.Append($"[阶段{d.phase} {d.age:F1}s {d.why}]"); return sb.ToString(); }
        /// <summary>自检用：在玩家周围 0.2～1.6m 直接来一起（0 追尾 / 1 冲到路边 / 2 乱冲），不看视野</summary>
        public bool DebugPanic(int kind)
        {
            var c0 = cam0.position; c0.y = CityY();
            if (kind == 0) return RearEnd(c0, 0.2f, 1.6f, null);
            if (kind == 1) return TryDitch(c0, 0.2f, 1.6f, null);
            int n = rushTmp.Count; Rush(c0, 1.6f, null); return rushTmp.Count > 0;
        }
        void Pend(int kind, Vector3 ctr, bool wide) { pendKind = kind; pendUntil = game.time + 2f; pendCd = 0.1f; pendCtr = ctr; pendR0 = 0.3f; pendR1 = wide ? 1.6f : 1.8f; }
        float CityY() { foreach (var z in game.city.zones) return z.origin.y; return 0; }
        bool InView(Vector3 p)
        {
            var c = cam0; var d = p - c.position; d.y = 0; var f = c.forward; f.y = 0;
            return d.sqrMagnitude > 1e-6f && f.sqrMagnitude > 1e-6f && Vector3.Dot(d.normalized, f.normalized) > 0.55f;
        }

        // ───────── 急刹追尾 ─────────
        bool RearEnd(Vector3 ctr, float r0, float r1, System.Func<Vector3, bool> ok)
        {
            foreach (var tr in Traffics)
            {
                if (!tr || tr.name == "Boats" || !tr.isActiveAndEnabled) continue;
                if (!tr.TryRearEnd(ctr, r0, r1, ok, out var at, out var front, out var tail)) continue;
                MonsterAudio.Play("sfx_skid", at, 0.5f, Random.Range(0.92f, 1.1f));                                   // 前车一脚刹死：轮胎尖啸
                later.Add((game.time + 0.22f, "sfx_carhorn_l", tail.t.position, 0.45f, Random.Range(0.92f, 1.08f)));   // 后车这才反应过来：长按喇叭
                return true;
            }
            return false;
        }
        void OnCarCrash(Traffic tr, Traffic.Car front, Traffic.Car tail, Vector3 at)
        {
            float L = tail.len * tr.scale;
            Sparks(at, 7, new Color(1f, 0.85f, 0.5f), 0.16f);
            AddDust(at - Vector3.up * L * 0.1f, L * 0.25f);
            MonsterAudio.Play("sfx_carcrash", at, 0.8f, Random.Range(0.92f, 1.08f));
            panicHeat = Mathf.Min(1.5f, panicHeat + 0.04f);
        }

        // ───────── 慌了乱冲 ─────────
        void Rush(Vector3 ctr, float r, System.Func<Vector3, bool> ok)
        {
            rushTmp.Clear();
            foreach (var tr in Traffics) if (tr && tr.name != "Boats" && tr.isActiveAndEnabled) tr.TryRush(ctr, r, 4 - rushTmp.Count, ok, rushTmp);
            for (int i = 0; i < rushTmp.Count && i < 3; i++)
                later.Add((game.time + i * Random.Range(0.18f, 0.45f), i % 2 == 0 ? "sfx_carhorn_l" : "sfx_carhorn", rushTmp[i].t.position, 0.4f, Random.Range(0.88f, 1.12f)));
        }

        // ───────── 堵车喇叭：排在事故车 / 打横的车后面的车此起彼伏地按 ─────────
        void JamHorns(float dt)
        {
            jamCd -= dt; if (jamCd > 0) return;
            jamCd = Random.Range(0.55f, 1.5f);
            Vector3 at = default; bool got = false;
            if (Random.value < 0.5f)
            {
                // 打横的车两头堵住的车
                foreach (var d in ditches)
                {
                    if (d.phase != 1 || !d.t) continue;
                    foreach (var tr in Traffics)
                    {
                        if (!tr || tr.name == "Boats" || !tr.isActiveAndEnabled) continue;
                        foreach (var L in tr.lanes) foreach (var c in L.cars)
                            if (!c.hidden && c.t && c.v < 0.12f * tr.vmax && (c.t.position - d.t.position).sqrMagnitude < d.len * d.len * 16 && Random.value < 0.5f) { at = c.t.position; got = true; }
                    }
                    if (got) break;
                }
            }
            if (!got) foreach (var tr in Traffics) if (tr && tr.name != "Boats" && tr.isActiveAndEnabled && tr.JamHonker(out at)) { got = true; break; }
            if (got) MonsterAudio.Play(Random.value < 0.35f ? "sfx_carhorn_l" : "sfx_carhorn", at, Random.Range(0.22f, 0.38f), Random.Range(0.85f, 1.15f));
        }

        // ───────── 失控打横：甩尾横在路中间，两头都堵死；过一阵回过神，摆正倒回车道接着开 ─────────
        class Ditch
        {
            public Transform t, spot; public Traffic tr; public Traffic.Lane lane; public Mesh mesh;
            public Vector3 a, h, b, ra2, rh2; public Quaternion ra, rb, rr; public float age, dur, len, wid, puffCd, stuck, recS; public int phase;   // 0 甩出去 / 1 横着堵 / 2 摆正回车道 / 3 回不去：扔在那儿（还能抓）
            public Traffic.Obstacle obs, spotObs; public string why = "";
        }

        /// <summary>车道 L 到对向车道的横向距离的一半（= 车道中线到马路中线，世界单位，朝左为正）；没有对向车道 → 0</summary>
        float ToCenter(Traffic tr, Traffic.Lane L)
        {
            float best = 0, bd = 0.08f;
            foreach (var O in tr.lanes)
            {
                if (O == L || Vector3.Dot(O.dir, L.dir) > -0.99f) continue;
                var d = O.p0 - L.p0; var lat = d - L.dir * Vector3.Dot(d, L.dir); lat.y = 0; float m = lat.magnitude;
                var left = new Vector3(-L.dir.z, 0, L.dir.x);
                if (m > 0.01f && m < bd && Vector3.Dot(lat, left) > 0) { bd = m; best = m * 0.5f; }
            }
            return best * tr.scale;
        }

        bool TryDitch(Vector3 ctr, float r0, float r1, System.Func<Vector3, bool> ok)
        {
            var cand = new List<(Traffic tr, Traffic.Lane L, Traffic.Car c)>();
            foreach (var tr in Traffics)
            {
                if (!tr || tr.name == "Boats" || !tr.isActiveAndEnabled || tr.Settled) continue;   // 12-18 停稳成弃车后不再新打横
                foreach (var L in tr.lanes)
                    foreach (var c in L.cars)
                    {
                        if (!tr.Free(c) || c.v < 0.3f * c.cruise * tr.vmax || c.len > 0.075f) continue;
                        if (c.s < L.s0 + 0.12f || c.s > L.s1 - 0.3f || (L.exitS >= 0 && c.s > L.exitS - 0.35f) || (L.enterS >= 0 && c.s < L.enterS + 0.1f)) continue;
                        if (Traffic.NearStop(L, c.s - c.len * 0.5f, c.s + c.len * 2.6f)) continue;   // 甩出去这一路不进路口
                        var d = c.t.position - ctr; d.y = 0; float dist = d.magnitude;
                        if (dist < r0 || dist > r1 || (ok != null && !ok(c.t.position))) continue;
                        cand.Add((tr, L, c));
                    }
            }
            for (int k = 0; k < 6 && cand.Count > 0; k++)
            {
                int pick = Random.Range(0, cand.Count); var (tr, L, c) = cand[pick]; cand.RemoveAt(pick);
                float off = ToCenter(tr, L); if (off <= 0) continue;
                var z = NearestZone(c.t.position);
                float Lw = c.len * tr.scale, W = Lw * 0.45f;
                var P = c.t.position; var F = c.t.forward; F.y = 0; F.Normalize(); var Lt = new Vector3(-F.z, 0, F.x);
                bool found = false; Vector3 b = default, h = default; Quaternion rb = default;
                foreach (float ang in new[] { 55f, 42f, 30f })
                {
                    foreach (float fw in new[] { 1.8f, 1.4f, 2.2f })
                    {
                        foreach (float kk in new[] { 1f, 0.75f })
                        {
                            var bb = P + F * (fw * Lw) + Lt * (off * kk); bb.y = P.y;   // 车身中心压到马路中线上
                            var rr = Quaternion.LookRotation(F, Vector3.up) * Quaternion.Euler(0, -ang, 0);   // 车头甩向对向车道
                            if (!KnockFits(z, bb, rr, Lw, W, c) || Crossing(bb, rr, Lw, W)) continue;
                            var hh = P + F * (fw * Lw * 0.6f);
                            bool clear = true;
                            foreach (float u in new[] { 0.35f, 0.65f })
                                if (!KnockFits(z, Bez2(P, hh, bb, u), Quaternion.Slerp(Quaternion.LookRotation(F, Vector3.up), rr, u), Lw, W, c)) { clear = false; break; }
                            if (!clear) continue;
                            b = bb; h = hh; rb = rr; found = true; break;
                        }
                        if (found) break;
                    }
                    if (found) break;
                }
                if (!found) continue;
                var cc = c;
                if (!tr.TryTakeWhere(x => x == cc, out var mesh, out var mat, out var m)) continue;
                var t = CarObject("DitchedCar", mesh, mat, m);
                float vW = Mathf.Max(0.02f, c.v * tr.scale), len = (b - h).magnitude + (h - P).magnitude;
                var spot = new GameObject("DitchSpot").transform; spot.SetParent(fxRoot, false); spot.SetPositionAndRotation(b, rb);
                var dch = new Ditch { t = t, spot = spot, tr = tr, lane = L, mesh = mesh, a = P, h = h, b = b, ra = t.rotation, rb = rb, dur = Mathf.Clamp(2f * len / vW, 1.0f, 2.0f), len = Lw, wid = W, stuck = Random.Range(8f, 12f) };
                // 两个路障：一个就在最终横着的位置（对向的车一开始就在它前面停下，不会迎头开进来），一个跟着车走（后面的车别追上来）
                dch.spotObs = new Traffic.Obstacle { t = spot, r = Lw * 0.5f, foot = new Vector2(Lw * 0.5f, W * 0.5f), holdUntil = float.MaxValue };
                dch.obs = new Traffic.Obstacle { t = t, r = Lw * 0.5f, foot = new Vector2(Lw * 0.5f, W * 0.5f), holdUntil = float.MaxValue };
                Traffic.Obstacles.Add(dch.spotObs); Traffic.Obstacles.Add(dch.obs);
                ditches.Add(dch); ditched++;
                MonsterAudio.Play("sfx_skid", P, 0.6f, Random.Range(0.85f, 1.0f));
                later.Add((game.time + dch.dur * 0.7f, "sfx_carhorn_l", b, 0.35f, Random.Range(0.85f, 1.1f)));   // 对向的车猛按喇叭
                return true;
            }
            return false;
        }
        static Vector3 Bez2(Vector3 a, Vector3 h, Vector3 b, float u) { float w = 1 - u; return w * w * a + 2 * w * u * h + u * u * b; }
        static Vector3 Bez2T(Vector3 a, Vector3 h, Vector3 b, float u) => 2 * (1 - u) * (h - a) + 2 * u * (b - h);

        /// <summary>车身（四角）有没有压进路口（横竖两条路交叉的那一格）</summary>
        bool Crossing(Vector3 c, Quaternion rot, float L, float W)
        {
            Vector3 f = rot * Vector3.forward * (L * 0.5f), r = rot * Vector3.right * (W * 0.5f);
            foreach (var p in new[] { c, c + f + r, c + f - r, c - f + r, c - f - r })
                foreach (var z in game.city.zones)
                {
                    var o = p - z.origin; float a = Vector3.Dot(o, z.u), b = Vector3.Dot(o, z.v), C = z.cell;
                    if (a < 0 || b < 0 || a > z.w || b > z.h) continue;
                    if (Mathf.Repeat(a, 3 * C) < C && Mathf.Repeat(b, 3 * C) < C) return true;
                    break;
                }
            return false;
        }

        void TirePuffs(Ditch d, float dt, float every)
        {
            d.puffCd -= dt; if (d.puffCd > 0) return; d.puffCd = every;
            var back = d.t.position - d.t.forward * d.len * 0.32f; var side = d.t.right * d.wid * 0.42f;
            for (int s = -1; s <= 1; s += 2)
                puffs.Add(new Puff { pos = back + side * s + Vector3.up * d.len * 0.04f, vel = (Random.insideUnitSphere * 0.3f + Vector3.up * 0.4f) * d.len, size = d.len * 0.12f, grow = 2.2f, life = 0.9f, col = new Color(0.82f, 0.82f, 0.84f) });
        }

        void UpdateDitches(float dt)
        {
            for (int i = ditches.Count - 1; i >= 0; i--)
            {
                var d = ditches[i];
                if (!d.t) { Traffic.Obstacles.Remove(d.spotObs); Traffic.Obstacles.Remove(d.obs); if (d.spot) Destroy(d.spot.gameObject); ditches.RemoveAt(i); continue; }   // 被抓走了
                d.age += dt;
                switch (d.phase)
                {
                    case 0:
                    {
                        // 甩尾：位置沿弧线越开越慢（一路刹），车身转得比走的方向快（漂着横过去），外倾一下
                        float u = Mathf.Clamp01(d.age / d.dur), e = 1 - (1 - u) * (1 - u), turn = Mathf.Pow(Mathf.SmoothStep(0, 1, u), 0.7f);
                        var rot = Quaternion.Slerp(d.ra, d.rb, turn) * Quaternion.Euler(0, 0, -Mathf.Sin(u * Mathf.PI) * 5f);
                        d.t.SetPositionAndRotation(Bez2(d.a, d.h, d.b, e), rot);
                        if (u < 0.9f) TirePuffs(d, dt, 0.045f);
                        if (u >= 1)
                        {
                            d.phase = 1; d.age = 0; d.t.SetPositionAndRotation(d.b, d.rb);
                            AddDust(d.b, d.len * 0.2f); MonsterAudio.Play("sfx_clang", d.b, 0.2f, 1.6f);
                            Traffic.Obstacles.Remove(d.spotObs); if (d.spot) Destroy(d.spot.gameObject);   // 车已经停在这儿了：跟着车的那个路障就够
                            staticCars?.Add(d.t, false);   // 横在那儿的时候也能抓
                        }
                        break;
                    }
                    case 1:
                        if (d.age < 0.5f) d.t.rotation = d.rb * Quaternion.Euler(Mathf.Sin(d.age * 26f) * 3f * (1 - d.age / 0.5f), 0, 0);   // 停下那一下车身点头
                        else if (d.age < 0.6f) d.t.rotation = d.rb;
                        if (Traffic.Halt) { d.phase = 3; d.obs.holdUntil = Time.time; break; }   // 12-18 战时打横直接弃车在路中，不再摆正开走
                        if (d.age > d.stuck && Mathf.Repeat(d.age, 0.5f) < dt) TryRecover(d);   // 回过神：每半秒试一次能不能回车道
                        if (d.age > d.stuck + 10f || d.obs.rammed) { d.phase = 3; d.obs.holdUntil = Time.time; }   // 12-14 后面的军车等急了硬顶：也当弃车（车身让它顶走）   // 一直回不去：司机弃车跑了，车留在那儿（后面的车把它顶开）
                        break;
                    case 2:
                    {
                        if (d.obs.rammed) { d.phase = 3; d.age = 0; d.obs.holdUntil = Time.time; break; }   // 12-14 倒车回车道时被军车硬顶：不倒了，让它顶走
                        // 摆正：慢慢倒一点、打方向回到自己车道，车头对准车道方向
                        float u = Mathf.Clamp01(d.age / 1.6f), e = u * u * (3 - 2 * u);
                        d.t.SetPositionAndRotation(Bez2(d.ra2, d.rh2, d.b, e), Quaternion.Slerp(d.rb, d.rr, e));
                        if (u >= 1)
                        {
                            var car = d.tr.Enter(d.lane, d.mesh, d.len / d.tr.scale, d.recS, 0.01f);
                            if (car != null)
                            {
                                car.hazard = 3f; car.panic = Traffic.PLeave; car.panicT = 0; car.panicDur = 3f;   // 回到车流里：先慢慢开、双闪再闪几秒
                                Traffic.Obstacles.Remove(d.obs); Destroy(d.t.gameObject); ditches.RemoveAt(i);
                            }
                            else if (d.age > 4f) { d.phase = 3; d.obs.holdUntil = Time.time; }
                        }
                        break;
                    }
                    case 3:
                        // 12-18 战时弃车保留在原地双闪，直到被抓走或顶开清理
                        if (!Traffic.Halt && d.age > 14f && !Traffic.Obstacles.Contains(d.obs)) ditches.RemoveAt(i);
                        break;
                }
            }
        }
        /// <summary>打横的车回车道：车道上前面一点（车身前方 0.6～1 个车长）空着、摆正过去这一路不碰任何东西才走</summary>
        void TryRecover(Ditch d)
        {
            var tr = d.tr; var L = d.lane; var q = tr.pivot + (d.t.position - tr.pivot) / tr.scale;
            float s0 = Vector3.Dot(q - L.p0, L.dir), cl = d.len / tr.scale;
            d.why = "";
            foreach (float ahead in new[] { 0.25f, 0f, -0.3f, 0.6f })   // 原地 / 倒一点摆正（对向车道的车就停在它前面，往前摆会蹭上）
            {
                float s = s0 + cl * ahead;
                if (Traffic.NearStop(L, s - cl * 0.5f, s + cl * 0.5f) || s > L.s1 - 0.1f) { d.why += ahead.ToString("F2") + "路口"; continue; }
                bool busy = false; foreach (var c in L.cars) if (!c.hidden && Mathf.Abs(c.s - s) < (c.len + cl) * 0.5f + Traffic.Gap * 2) { busy = true; break; }
                if (busy) { d.why += ahead.ToString("F2") + "车道有车"; continue; }
                var p = tr.World(L, s); p.y = d.t.position.y; var rr = Quaternion.LookRotation(L.dir, Vector3.up);
                var z = NearestZone(p);
                if (!KnockFits(z, p, rr, d.len, d.wid, null, d.t)) { d.why += ahead.ToString("F2") + "终点放不下"; continue; }
                var mid = Vector3.Lerp(d.t.position, p, 0.5f);
                if (!KnockFits(z, mid, Quaternion.Slerp(d.t.rotation, rr, 0.5f), d.len, d.wid, null, d.t)) { d.why += ahead.ToString("F2") + "半路碰到"; continue; }
                // 走：从横着的位置（ra2）过弧线（rh2）到车道上（b 复用成终点）
                d.ra2 = d.t.position; d.rh2 = mid; d.b = p; d.rb = d.t.rotation; d.rr = rr; d.recS = s; d.phase = 2; d.age = 0;
                staticCars?.Forget(d.t);   // 动起来了：先不能抓
                MonsterAudio.Play("sfx_carhorn", d.t.position, 0.25f, 1.1f);
                return;
            }
        }

        // ───────── 灯：双闪 / 刹车灯 / 闪大灯；事故车车头冒白汽 ─────────
        /// <summary>12-18 结局涨潮淹没路面后置 true，立即熄灭所有弃车双闪、警灯与车灯</summary>
        public static bool SuppressCarLights;
        float steamCd;
        void DrawPanicLights(float dt)
        {
            if (SuppressCarLights) return;
            float t = Time.time; bool flash = Mathf.Repeat(t * 4f, 1) < 0.5f;
            steamCd -= dt; bool steam = steamCd <= 0; if (steam) steamCd = 0.22f;
            int smokeN = 0;
            foreach (var tr in Traffics)
            {
                if (!tr || tr.name == "Boats" || !tr.isActiveAndEnabled) continue;
                foreach (var L in tr.lanes)
                    foreach (var c in L.cars)
                    {
                        if (c.hidden || !c.t || (c.panic == 0 && c.hazard <= 0 && !c.smoking && !c.policeBar)) continue;
                        float Lw = c.len * tr.scale;
                        bool brake = !c.abandoned && (c.panic == Traffic.PBrake || c.panic == Traffic.PWreck && c.panicT < 1.5f || c.panic == Traffic.PTail && c.panicT > 0 && c.v < 0.3f * tr.vmax);
                        if (c.alarmT > 0) c.alarmT = Mathf.Max(0, c.alarmT - dt);
                        // 12-18 每辆车独立错峰双闪（独立相位 + 微差频率，杜绝全城齐刷刷同步闪烁）
                        int cid = c.GetHashCode();
                        float ph = (cid & 255) * 0.037f;
                        float freq = 1.32f + ((cid >> 8) & 15) * 0.035f;
                        bool carBlink = Mathf.Repeat(t * freq + ph, 1f) < 0.45f;
                        bool fastBlink = Mathf.Repeat(t * 4.5f + ph, 1f) < 0.5f;
                        if (c.hazard > 0 && (c.alarmT > 0 ? fastBlink : carBlink)) CarLamps(c.t, Lw, HazardC, true, true);
                        if (brake) CarLamps(c.t, Lw, BrakeC, false, true);
                        if (c.panic == Traffic.PRush && !c.abandoned && flash) CarLamps(c.t, Lw, HeadC, true, false);
                        // 12-18 路口应急封控警车：车顶红蓝爆闪警灯 + 车前两侧橙色路障锥（全走共享 FxBatch，零新增材质/DrawCall）
                        if (c.policeBar)
                        {
                            bool redPhase = ((int)(t * 7.5f) & 1) == 0;
                            var roof = c.t.position + Vector3.up * (Lw * 0.36f);
                            var side = c.t.right * (Lw * 0.14f);
                            Color rc = new Color(1f, 0.12f, 0.14f), bc = new Color(0.14f, 0.55f, 1f);
                            var lp = roof + (redPhase ? -side : side);
                            var lc = redPhase ? rc : bc;
                            var halo = lc; halo.a = 0.34f;
                            blobs.Add(lp, Lw * 0.10f, lc, 1);
                            blobs.Add(lp, Lw * 0.28f, halo, 1);
                            // 车前两只橙色应急路障锥（贴路面立稳）
                            float gy = c.t.position.y;
                            var fwd = c.t.forward; fwd.y = 0; if (fwd.sqrMagnitude > 1e-4f) fwd.Normalize();
                            var rt = Vector3.Cross(Vector3.up, fwd);
                            float cs = Lw * 0.14f;
                            foreach (float sx in new[] { -0.32f, 0.32f })
                            {
                                var cp = c.t.position + fwd * (Lw * 0.66f) + rt * (Lw * sx); cp.y = gy;
                                cones.Add(cp, Quaternion.identity, new Vector3(cs * 0.72f, cs * 1.35f, cs * 0.72f), new Color(1f, 0.42f, 0.06f), 0.15f);
                            }
                        }
                        bool doSmoke = c.smoking || (c.panic == Traffic.PWreck && c.mate != null && c.panicT < c.panicDur - 1f);
                        if (steam && doSmoke && smokeN < 10 && puffs.Count < 150)   // 追尾 / 侧倾事故车冒深灰事故烟，普通白汽错落
                        {
                            smokeN++;
                            bool darkSmoke = c.tiltZ != 0 || c.panic == Traffic.PWreck;
                            puffs.Add(new Puff
                            {
                                pos = c.t.position + c.t.forward * Lw * 0.42f + Vector3.up * Lw * 0.28f,
                                vel = (Vector3.up * 0.48f + Random.insideUnitSphere * 0.16f) * Lw,
                                size = Lw * (darkSmoke ? 0.135f : 0.11f), grow = 1.85f, life = 1.35f,
                                col = darkSmoke ? new Color(0.24f, 0.23f, 0.27f) : new Color(0.84f, 0.85f, 0.88f)
                            });
                        }
                    }
            }
            foreach (var d in ditches)
            {
                if (!d.t || (d.phase == 0 && d.age <= 0.15f) || (!Traffic.Halt && d.phase == 3 && d.age > 14f)) continue;
                int did = d.GetHashCode();
                if (Mathf.Repeat(t * (1.35f + (did & 15) * 0.03f) + (did & 255) * 0.041f, 1f) < 0.45f)
                    CarLamps(d.t, d.len, HazardC, true, true);   // 打横弃车同样各自独立错峰双闪
            }
        }
        /// <summary>车的四个角灯（前两盏 / 后两盏）：亮芯 + 一圈光晕。位置按模型包围盒的四角（公交、轿车长宽比不一样），大小按车宽</summary>
        void CarLamps(Transform t, float L, Color c, bool front, bool back)
        {
            var mf = t.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return;
            var b = mf.sharedMesh.bounds; var m = t.localToWorldMatrix;
            float W = (m.MultiplyVector(Vector3.right * b.size.x)).magnitude, core = W * 0.16f;
            var halo = c; halo.a = 0.3f;
            for (int k = 0; k < 2; k++)
            {
                if (k == 0 && !front || k == 1 && !back) continue;
                float z = b.center.z + (k == 0 ? 1 : -1) * b.extents.z * 1.01f, y = b.min.y + b.size.y * 0.32f;
                for (int s = -1; s <= 1; s += 2)
                {
                    var p = m.MultiplyPoint3x4(new Vector3(b.center.x + s * b.extents.x * 0.72f, y, z));
                    blobs.Add(p, core, c, 1); blobs.Add(p, core * 2.6f, halo, 1);
                }
            }
        }
    }
}
