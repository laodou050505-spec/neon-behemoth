// 12-13 用户：车不能直接穿过别的车的车身 —— 自检：连续几秒每帧收集所有车的车身框（城里车流 / 远景车流 / 停着的车 / 敌方地面车辆），
// 水平面里两两做有向矩形重叠测试（略收 8%，擦边不算），按类别计数，记几处最严重的位置。只在编辑器里用（TrafficAudit.Run）
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Monster.Game
{
    public class TrafficAudit : MonoBehaviour
    {
        public static string Report = ""; public static bool Done;
        float t, dur; Vector3 center; float radius;
        readonly Dictionary<string, int> count = new(); readonly Dictionary<string, int> frames = new();
        readonly List<(float depth, string tag, Vector3 p)> worst = new();
        int nFrames; readonly List<string> details = new();
        // 12-13 转弯平滑度：每类车每帧的朝向变化（度/秒）和位置跳变（米/帧），城里车按物体、敌车按编号、远景车按上一帧最近的位置配对
        readonly Dictionary<object, (Vector3 p, Vector3 f)> prev = new(), cur = new();
        readonly List<(Vector3 p, Vector3 f)> farPrev = new(), farCur = new();
        readonly Dictionary<string, (float yaw, float jump, Vector3 at, int over)> smooth = new(); readonly List<string> sharp = new(); string trackInfo;
        // 12-13 流动性：城里车在动的比例、单车最长连续停车（堵死时巡检“没有重叠”毫无意义 —— 这项能直接看出来）
        long visN, movN; readonly Dictionary<Traffic.Car, float> stuck = new(); float maxStuck; Vector3 stuckAt;
        void Track(string kind, object id, Vector3 p, Vector3 f, float dt)
        {
            if (id != null) { cur[id] = (p, f); if (!prev.TryGetValue(id, out var q)) return; Step(kind, q.p, q.f, p, f, dt); return; }
            farCur.Add((p, f));
            float best = 0.004f * 0.004f; int bi = -1;
            for (int i = 0; i < farPrev.Count; i++) { float d = (farPrev[i].p - p).sqrMagnitude; if (d < best) { best = d; bi = i; } }
            if (bi >= 0) Step(kind, farPrev[bi].p, farPrev[bi].f, p, f, dt);
        }
        void Step(string kind, Vector3 p0, Vector3 f0, Vector3 p1, Vector3 f1, float dt)
        {
            f0.y = 0; f1.y = 0; if (f0.sqrMagnitude < 1e-6f || f1.sqrMagnitude < 1e-6f || dt <= 0) return;
            float yaw = Vector3.Angle(f0, f1) / dt, jump = (p1 - p0).magnitude;
            smooth.TryGetValue(kind, out var s0);
            if (yaw > s0.yaw) { s0.yaw = yaw; s0.at = p1; }
            s0.jump = Mathf.Max(s0.jump, jump * (1 / 72f) / Mathf.Max(dt, 1 / 72f));   // 折算到 72 帧的单帧位移（编辑器卡一帧时不误报）
            if (yaw > 240f || (jump > 0.008f && jump / Mathf.Max(dt, 1 / 72f) > 0.5f)) { s0.over++; if (sharp.Count < 8 && trackInfo != null) sharp.Add($"    急转/跳 {kind} {Vector3.Angle(f0, f1):F0}° {jump * 1000:F0}mm @({p1.x:F2},{p1.z:F2}) t={t:F1} {trackInfo}\n"); }   // 一帧转超过 240°/s（72 帧下 > 3.3°/帧）或跳 12mm 以上
            smooth[kind] = s0;
        }
        static bool Crush(Box flat, Box en) => flat.kind == "停车" && en.kind == "敌车" && flat.info != null && flat.info.StartsWith("FlatCar") && en.info != null && (en.info.StartsWith("tank") || en.info.StartsWith("apc") || en.info.StartsWith("rocket") || en.info.StartsWith("mech"));
        readonly Dictionary<string, int> perTag = new();
        bool PerTag(string tag) { perTag.TryGetValue(tag, out int n); if (n >= 2 || details.Count >= 12) return false; perTag[tag] = n + 1; return true; }   // 每类重叠各记前 2 条
        static string Detail(Box x)
        {
            var L = x.L; var c = x.car; float st = -99; int g = -1; foreach (var (s0, gg) in L.stopList) if (s0 + 0.15f > c.s + c.len * 0.5f) { st = s0; g = gg; break; }
            float tg = x.tr.time + Traffic.GroupOffset(g);
            return $"    alongU={L.alongU} 头-停止线={(c.s + c.len * 0.5f - st):F3} v={c.v:F3} 弯={c.tr.on} 灯={(g >= 0 ? (Traffic.Go(L.alongU, tg) ? "绿" : "非绿") : "无")} enter={L.enterS >= 0} exit={L.exitS >= 0} s={c.s:F2} s0={L.s0:F2} s1={L.s1:F2} 停靠={c.stopAt >= 0}\n";
        }
        struct Box { public Vector2 c, f; public float hl, hw; public string kind; public bool turning; public Vector3 p; public int lane; public Traffic tr; public Traffic.Lane L; public Traffic.Car car; public string info; }
        readonly List<Box> boxes = new();
        readonly List<(Vector3 p, Vector3 f, float len, float wid, bool turning, string info)> far = new();

        public static void Run(float seconds, float radius = 3f)
        {
            Done = false; Report = "";
            var go = new GameObject("__TrafficAudit"); var a = go.AddComponent<TrafficAudit>(); a.dur = seconds; a.radius = radius;
            var cam = Camera.main; a.center = cam ? cam.transform.position : Vector3.zero;
        }
        void Add(Vector3 p, Vector3 f, float len, float wid, string kind, bool turning = false, int lane = -1, Traffic tr = null, Traffic.Lane L = null, Traffic.Car car = null, string info = null)
        {
            var f2 = new Vector2(f.x, f.z); if (f2.sqrMagnitude < 1e-6f) return; f2.Normalize();
            if (new Vector2(p.x - center.x, p.z - center.z).sqrMagnitude > radius * radius) return;
            boxes.Add(new Box { c = new Vector2(p.x, p.z), f = f2, hl = len * 0.5f * 0.92f, hw = wid * 0.5f * 0.92f, kind = kind, turning = turning, p = p, lane = lane, tr = tr, L = L, car = car, info = info });
        }
        static float Overlap(Box a, Box b)
        {
            // 分离轴：四根轴上投影重叠量的最小值（> 0 = 重叠，值 = 穿进去多深）
            float best = float.MaxValue;
            foreach (var ax in new[] { a.f, new Vector2(-a.f.y, a.f.x), b.f, new Vector2(-b.f.y, b.f.x) })
            {
                float ra = a.hl * Mathf.Abs(Vector2.Dot(a.f, ax)) + a.hw * Mathf.Abs(Vector2.Dot(new Vector2(-a.f.y, a.f.x), ax));
                float rb = b.hl * Mathf.Abs(Vector2.Dot(b.f, ax)) + b.hw * Mathf.Abs(Vector2.Dot(new Vector2(-b.f.y, b.f.x), ax));
                float d = ra + rb - Mathf.Abs(Vector2.Dot(b.c - a.c, ax));
                if (d <= 0) return 0; best = Mathf.Min(best, d);
            }
            return best;
        }
        void LateUpdate()
        {
            boxes.Clear();
            int li = 0;
            foreach (var tr in FindObjectsByType<Traffic>(FindObjectsInactive.Exclude))
                foreach (var L in tr.lanes) { li++; foreach (var c in L.cars)
                {
                    if (c.hidden || !c.t || c.t.localScale.x < 0.5f) continue;
                    visN++; if (c.v > 0.1f * tr.vmax) { movN++; stuck[c] = 0; } else { stuck.TryGetValue(c, out float st0); st0 += Time.deltaTime; stuck[c] = st0; if (st0 > maxStuck) { maxStuck = st0; stuckAt = c.t.position; } }
                    var mf = c.t.GetComponent<MeshFilter>(); var b = mf && mf.sharedMesh ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, new Vector3(c.len * 0.42f, 0, c.len));
                    if ((c.t.position - center).sqrMagnitude < radius * radius) Track(tr.vmax < Traffic.Vmax ? "船" : "城里", c.t, c.t.position, c.t.forward, Time.deltaTime);
                    float s = c.t.lossyScale.x;
                    Add(c.t.position, c.t.forward, b.size.z * s, b.size.x * s, tr.vmax < Traffic.Vmax ? "船" : "城里", c.tr.on, li, tr, L, c);
                } }
            var vt = FindAnyObjectByType<VrTraffic>();
            if (vt) { far.Clear(); vt.DebugCars(far, center, radius + 0.5f); foreach (var c in far) { Add(c.p, c.f, c.len, c.wid, "远景", c.turning, info: c.info); Track("远景", null, c.p, c.f, Time.deltaTime); } }
            var gv = FindAnyObjectByType<GameView>();
            if (gv != null && gv.staticCars != null)
                foreach (var (t, len) in gv.staticCars.DebugCars())
                {
                    if (!t.gameObject.activeInHierarchy) continue;
                    var mf = t.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                    var bb = mf.sharedMesh.bounds; var ls = t.lossyScale; float ex = bb.size.x * ls.x, ez = bb.size.z * ls.z;
                    bool xLong = ex > ez;   // 有的车模长轴是本地 X
                    Add(t.TransformPoint(bb.center), xLong ? t.right : t.forward, Mathf.Max(ex, ez), Mathf.Min(ex, ez), "停车", info: $"{t.name} 父={(t.parent ? t.parent.name : string.Empty)} 世界=({t.position.x:F2},{t.position.z:F2})");
                }
            if (gv != null && gv.game != null)
                foreach (var e in gv.game.enemies)
                {
                    if (e.dead || e.type == null || e.type.Contains("drone") || e.type.Contains("heli") || e.type.Contains("jet") || e.type.Contains("mech")) continue;
                    trackInfo = $"{e.type}#{e.id} 路=({e.i},{e.j})→({e.ni},{e.nj}) prog={e.prog:F2} x=({e.xi},{e.xj}) p=({e.pi},{e.pj}) wait={e.waitT:F1} 停={e.parked} 越野={e.offroad} 状态={e.state}";
                    Track("敌车", e, e.pos, e.fwd, Time.deltaTime); trackInfo = null;
                    var ft = Enemies.FootOf(e); Add(e.pos, e.fwd, ft.x * 2, ft.y * 2, "敌车", info: $"{e.type}#{e.id} 状态={e.state} 停={e.parked} 站={e.station} 速={e.vel.magnitude:F3} 路=({e.i},{e.j})→({e.ni},{e.nj}) prog={e.prog:F2} 越野={e.offroad}");
                }
            nFrames++;
            prev.Clear(); foreach (var kv in cur) prev[kv.Key] = kv.Value; cur.Clear();
            farPrev.Clear(); farPrev.AddRange(farCur); farCur.Clear();
            var hit = new HashSet<string>();
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    var a = boxes[i]; var b = boxes[j];
                    if ((a.c - b.c).sqrMagnitude > 0.04f) continue;
                    if (a.kind == "停车" && b.kind == "停车") continue;
                    if (Crush(a, b) || Crush(b, a)) continue;   // 重型军车碾过压扁的残骸：设计如此（残骸只剩 1/4 高，贴在地上）
                    float d = Overlap(a, b); if (d <= 0) continue;
                    string k1 = a.kind + (a.turning ? "(转弯)" : ""), k2 = b.kind + (b.turning ? "(转弯)" : "");
                    string tag = string.CompareOrdinal(k1, k2) < 0 ? k1 + "↔" + k2 : k2 + "↔" + k1;
                    if (a.lane >= 0 && b.lane >= 0) tag += a.lane == b.lane ? "·同车道" : Mathf.Abs(Vector2.Dot(a.f, b.f)) < 0.5f ? "·横向交叉" : "·平行车道";
                    count.TryGetValue(tag, out int n); count[tag] = n + 1; hit.Add(tag);
                    worst.Add((d, tag, (a.p + b.p) * 0.5f));
                    if (a.car != null && b.car != null && d > 0.01f && PerTag(tag)) details.Add($"@({a.p.x:F2},{a.p.z:F2}) 深 {d * 1000:F0}mm\n" + Detail(a) + Detail(b));
                    if ((a.info != null || b.info != null) && d > 0.01f && (a.info == null || b.info == null) && PerTag(tag))
                    {
                        string ia = a.info ?? (a.car != null ? Detail(a) : string.Empty), ib = b.info ?? (b.car != null ? Detail(b) : string.Empty);
                        details.Add($"@({a.p.x:F2},{a.p.z:F2}) 深 {d * 1000:F0}mm {a.kind}/{b.kind}\n    {ia}\n    {ib}\n");
                    }
                    if (a.info != null && b.info != null && d > 0.01f && PerTag(tag)) details.Add($"@({a.p.x:F2},{a.p.z:F2}) 深 {d * 1000:F0}mm t={t:F1}\n    {a.info}\n    {b.info}\n");
                    if (worst.Count > 400) { worst.Sort((x, y) => y.depth.CompareTo(x.depth)); worst.RemoveRange(40, worst.Count - 40); }
                }
            foreach (var h in hit) { frames.TryGetValue(h, out int n); frames[h] = n + 1; }
            t += Time.deltaTime;
            if (t < dur) return;
            var sb = new StringBuilder($"车身重叠巡检 {dur:F0}s / {nFrames} 帧，半径 {radius}m，本帧车框 {boxes.Count}\n");
            if (count.Count == 0) sb.Append("  没有重叠\n");
            foreach (var kv in count) sb.Append($"  {kv.Key}：{kv.Value} 次重叠帧对，出现在 {frames[kv.Key]} 帧\n");
            worst.Sort((x, y) => y.depth.CompareTo(x.depth));
            var seenP = new List<Vector3>();
            foreach (var w in worst)
            {
                bool dup = false; foreach (var q in seenP) if ((q - w.p).sqrMagnitude < 0.01f) dup = true; if (dup) continue;
                seenP.Add(w.p); sb.Append($"  最深 {w.depth * 1000:F0}mm {w.tag} @ ({w.p.x:F2}, {w.p.z:F2})\n"); if (seenP.Count >= 8) break;
            }
            sb.Append($"  流动：城里车在动 {(visN > 0 ? 100f * movN / visN : 0):F0}%，单车最长连续停 {maxStuck:F1}s @ ({stuckAt.x:F2}, {stuckAt.z:F2})\n");
            foreach (var kv in smooth) sb.Append($"  转向·{kv.Key}：最快 {kv.Value.yaw:F0}°/s @ ({kv.Value.at.x:F2}, {kv.Value.at.z:F2})，超过 240°/s 的帧 {kv.Value.over}，单帧最大位移 {kv.Value.jump * 1000:F1}mm\n");
            foreach (var dd in sharp) sb.Append(dd);
            foreach (var dd in details) sb.Append(dd);
            Report = sb.ToString(); Done = true; Debug.Log("[怪兽][自检] " + Report);
            Destroy(gameObject);
        }
    }
}
#endif
