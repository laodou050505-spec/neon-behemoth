// 12-14 用户：码头的集装箱、岸桥、船都能打；车和船被打到时被撞开（距离小一点、注意性能）。
//   · HitProps（MonsterGame 每只手快速挥动时调一次）：码头交给 VrDocks.HitHand；贴地横扫（不是往下拍）碰到路上的车 → 撞出车道一小段
//   · 扔出去的东西（车 / 箱子 / 招牌）飞行中碰到码头的东西：VrDocks.HitPoint（对岸桥 2 格伤害），每样飞行物只算一次
//   · 水花 Splash：水滴（球）往上溅再落回水面 + 中间一根水柱 + 两圈往外扩的水环；全部走现成的特效批次（blobs / rings），不新建物体
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public partial class GameView
    {
        class Drop { public Vector3 p, v; public float s, y0, age; }
        class WaterRing { public Vector3 p; public float r0, r1, age, life; }
        class Column { public Vector3 p; public float w, h, age, life; }
        class Knock
        {
            public Transform t; public Vector3 a, b; public Quaternion ra, rb; public float age, dur, hop; public bool onLane; public float r, hw;
            public Vector3 dir, s0, dent, axis; public float roll, trailCd; public int stage;   // 12-14 反馈：飞的方向、原缩放、永久凹陷、受击轴（车身局部）、空中侧翻角；0 飞 / 1 落地小弹 / 2 悬挂余震
        }
        class KnockAfter { public Transform t; public float age, len; }   // 落定以后：双闪 + 车头冒烟（防盗器在落定那一刻响）
        readonly List<KnockAfter> knockAfter = new();
        readonly List<Drop> drops = new(); readonly List<WaterRing> wrings = new(); readonly List<Column> columns = new(); readonly List<Knock> knocks = new();
        readonly HashSet<Flying> flyHit = new();
        static readonly Color WaterC = new(0.62f, 0.86f, 0.98f, 0.65f), FoamC = new(0.90f, 0.98f, 1f, 0.85f);
        VrDocks docks; bool docksLooked;
        VrBridge bridge; float bridgeLookT;   // 2-2 大桥（换关时城被清掉，bridge 变成 null，每秒重新找一次）
        /// <summary>12-15 场景件统一接口（高架 / 轻轨 / 总站 / 穹顶……）：登记进 hittables 后，手快速打到、扔出去的东西砸到都自动问它</summary>
        public interface IHittable { int HitHand(HandIn h, float speed); bool HitFly(Vector3 p, Vector3 v, float r); }
        public readonly List<IHittable> hittables = new();
        /// <summary>12-17 全可破坏：除了手打 / 扔的东西砸，还挨范围伤害（连锁、震地、爆炸）和大招光束。depth = 连锁层数</summary>
        public interface IBreakable { void HitArea(Vector3 c, float r, int dmg, int depth); bool HitBeam(Vector3 a, Vector3 b, float r); }
        VrDocks Docks { get { if (!docks && !docksLooked) { foreach (var s in propSources) if (s is VrDocks d) docks = d; docksLooked = docks; } return docks; } }

        /// <summary>水花：p 在水面上，size 是世界尺寸（水柱高约 1.2 倍）</summary>
        public void Splash(Vector3 p, float size)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(size * 300), 6, 28);
            float up = Mathf.Sqrt(2 * 1.4f * size * 1.1f);   // 溅起的高度约 1.1 倍 size（重力和碎片同一个 1.4）
            for (int i = 0; i < n; i++)
            {
                var d = Random.insideUnitCircle;
                drops.Add(new Drop { p = p + new Vector3(d.x, 0, d.y) * size * 0.25f, v = new Vector3(d.x, 0, d.y) * up * Random.Range(0.25f, 0.6f) + Vector3.up * up * Random.Range(0.55f, 1f), s = size * Random.Range(0.05f, 0.09f), y0 = p.y });
            }
            columns.Add(new Column { p = p, w = size * 0.18f, h = size * 1.1f, life = 0.5f });
            // 12-20 克制自然的水面涟漪：3 圈逐次荡开的轻透白波，封顶半径避免近岸水花越界画上人行道与马路
            float rCap = Mathf.Min(size * 1.15f, 0.22f);
            wrings.Add(new WaterRing { p = p + Vector3.up * 0.0030f, r0 = rCap * 0.22f, r1 = rCap, life = 1.25f });
            wrings.Add(new WaterRing { p = p + Vector3.up * 0.0027f, r0 = rCap * 0.14f, r1 = rCap * 0.76f, life = 1.45f, age = -0.22f });
            wrings.Add(new WaterRing { p = p + Vector3.up * 0.0024f, r0 = rCap * 0.08f, r1 = rCap * 0.54f, life = 1.65f, age = -0.46f });
        }

        void UpdateDockFx(float dt)
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i]; d.age += dt; d.v += Vector3.down * (1.4f * dt); d.p += d.v * dt;
                if (d.p.y < d.y0 && d.v.y < 0) { drops.RemoveAt(i); continue; }   // 落回水面
                blobs.Add(d.p, d.s, WaterC, 1);
            }
            for (int i = columns.Count - 1; i >= 0; i--)
            {
                var c = columns[i]; c.age += dt; if (c.age >= c.life) { columns.RemoveAt(i); continue; }
                float u = c.age / c.life, h = c.h * Mathf.Sin(u * Mathf.PI);
                blobs.Add(c.p + Vector3.up * h * 0.5f, Quaternion.identity, new Vector3(c.w * (1 - u * 0.5f), h, c.w * (1 - u * 0.5f)), WaterC, 1);
            }
            for (int i = wrings.Count - 1; i >= 0; i--)
            {
                var w = wrings[i]; w.age += dt; if (w.age >= w.life) { wrings.RemoveAt(i); continue; }
                if (w.age < 0) continue;
                float u = w.age / w.life, r = Mathf.Lerp(w.r0, w.r1, 1 - (1 - u) * (1 - u));
                var c = FoamC; c.a *= 1 - u;
                rings.Add(w.p, Quaternion.identity, new Vector3(r, r * 0.04f, r), c, 1);
            }
            UpdateKnocks(dt);
            // 扔出去的东西砸到码头（每样只算一次）
            if (!bridge && Time.time > bridgeLookT) { bridge = FindAnyObjectByType<VrBridge>(); bridgeLookT = Time.time + 1; }
            hittables.RemoveAll(x => x == null || x is Object o && !o);
            if (Docks || bridge || hittables.Count > 0)
            {
                foreach (var f in game.flying)
                {
                    if (f.prop == null && f.chunk == null || flyHit.Contains(f)) continue;
                    if (Docks && Docks.HitPoint(f.pos, f.vel, 0.012f, 2) > 0) flyHit.Add(f);
                    else if (bridge && bridge.HitPoint(f.pos, f.vel, 0.012f) > 0) flyHit.Add(f);   // 2-2 斜拉索：每样东西只断一次（最多两根），接着往前飞
                    else foreach (var hb in hittables) if (hb.HitFly(f.pos, f.vel, 0.012f)) { flyHit.Add(f); break; }
                }
                if (flyHit.Count > 0) flyHit.RemoveWhere(f => !game.flying.Contains(f));
            }
        }

        // ───────── 12-17 范围伤害 / 光束：分给所有能拆的场景件 ─────────
        void AreaHitProps(Vector3 c, float r, int dmg, int depth, object skip)
        {
            if (depth > Cfg.ChainMaxDepth) return;
            hittables.RemoveAll(x => x == null || x is Object o && !o);
            foreach (var hb in hittables) if (hb is IBreakable br && !ReferenceEquals(hb, skip)) br.HitArea(c, r, dmg, depth);
            if (Docks && !ReferenceEquals(Docks, skip)) Docks.HitArea(c, r, dmg);
            if (bridge && !ReferenceEquals(bridge, skip)) bridge.HitArea(c, r);
        }
        bool BeamHitProps(Vector3 a, Vector3 b)
        {
            bool any = false;
            foreach (var hb in hittables) if (hb is IBreakable br && br.HitBeam(a, b, 0.02f)) any = true;
            if (Docks && Docks.HitBeam(a, b)) any = true;
            if (bridge && bridge.HitBeam(a, b)) any = true;
            return any;
        }
        /// <summary>12-17 场景件碎成瓦砾（走楼的同一套瓦砾 / 土丘）</summary>
        public void ShatterChunk(Transform t, Color tint, Vector3 push, int n, float hk = 1)
        {
            if (!t) return;
            Bounds bb = default; bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (!r.enabled) continue; if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
            if (!any) { Destroy(t.gameObject); return; }
            var z = NearestZone(bb.center); float floor0 = FloorAt(z, bb.center, z.origin.y);
            var e = bb.extents;
            // 堆高按“实心程度” hk：空心的拱壳 / 桥面塌下来只是薄薄一层碎板（hk 小），实心的墩台高一些
            var pile = new Pile { c = new Vector3(bb.center.x, floor0, bb.center.z), a = e.x * 0.85f + 0.004f, b = e.z * 0.85f + 0.004f, H = Mathf.Clamp(e.y * 0.35f * hk, 0.004f, Mathf.Min(e.x, e.z) * 0.6f * hk) };
            AddMound(pile, tint);
            ShatterTinted(t, tint, push, n, pile);
        }

        // ───────── 12-18 编辑器桌面点击全打通（射线直击大桥/隧道/东站/轻轨站/牌坊/雕塑/码头集装箱/岸桥/货轮/街道件/车辆）─────────
        public bool HitSceneryRay(Ray ray, float maxDist, Vector3 hitVel)
        {
            hittables.RemoveAll(x => x == null || x is Object o && !o);
            foreach (var hb in hittables)
                if (hb is VrBreakable br && br.HitRay(ray, maxDist, hitVel)) return true;
            // 2-2 大桥拉索沿射线采样命中
            if (!bridge && Time.time > bridgeLookT) { bridge = FindAnyObjectByType<VrBridge>(); bridgeLookT = Time.time + 1; }
            if (bridge)
            {
                for (float d = 0.2f; d < maxDist; d += 0.14f)
                    if (bridge.HitPoint(ray.GetPoint(d), hitVel, 0.08f) > 0) return true;
            }
            // 2-1/2-2 码头岸桥、集装箱、靠港货轮、海面船沿射线命中
            if (Docks)
            {
                for (float d = 0.2f; d < maxDist; d += 0.12f)
                    if (Docks.HitPoint(ray.GetPoint(d), hitVel, 0.09f, 1, 4) > 0) return true;
            }
            // 3-1/3-2/3-3 高架桥/轻轨/大屏：用模拟高速手击沿射线点触发
            foreach (var hb in hittables)
            {
                if (hb is VrBreakable) continue;
                for (float d = 0.25f; d < maxDist; d += 0.18f)
                {
                    var simH = new HandIn { palm = ray.GetPoint(d), pos = ray.GetPoint(d), vel = hitVel };
                    if (hb.HitHand(simH, 2.4f) > 0) return true;
                }
            }
            return false;
        }
        public void DesktopClickGround(Ray ray, Vector3 gp, Vector3 hitVel, bool swipe)
        {
            if (Docks && Docks.HitPoint(gp + Vector3.up * 0.03f, hitVel, 0.18f, 1, 5) > 0) return;
            if (swipe)
            {
                var flat = hitVel; flat.y = 0; if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward; flat.Normalize();
                var simH = new HandIn { palm = gp + Vector3.up * 0.015f, pos = gp + Vector3.up * 0.015f, vel = flat * 2.4f };
                if (KnockCars(simH) > 0) return;
            }
            if (FlattenCars(gp, 0.12f, 2, true) > 0) return;
            if (BreakStreetProps(gp, 0.14f, hitVel) > 0) return;
            AddCrater(gp, 0.055f, true);
        }

        /// <summary>12-21 巨兽摆臂跳跃落地冲击：震开脚边民用车并砸出柔和落地裂痕，不误伤码头岸桥与高楼</summary>
        public void JumpLandShock(Vector3 gp)
        {
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * 0.5f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var simH = new HandIn { palm = gp + dir * 0.08f + Vector3.up * 0.015f, pos = gp + dir * 0.08f + Vector3.up * 0.015f, vel = dir * 2.2f };
                KnockCars(simH);
            }
            AddCrater(gp, 0.075f, true);
        }

        // ───────── 手打到场景物件 ─────────
        int HitPropsHand(HandIn h, float speed)
        {
            int n = 0;
            if (Docks) n += Docks.HitHand(h, speed);
            foreach (var hb in hittables) n += hb.HitHand(h, speed);
            n += KnockCars(h);
            return n;
        }

        // 贴地横扫（手往下压的速度不大，水平速度够快）碰到路上的车：撞出车道一小段（半个到一个车身），带一点跳和打转，落地停住（还能抓）。
        // 往下拍还是压扁（CrushProps），两种手法分开
        int KnockCars(HandIn h)
        {
            var f = h.vel; f.y = 0; float hs = f.magnitude;
            if (hs < Cfg.SmashV || h.vel.y < -0.25f || h.vel.y < -hs * 0.6f) return 0;
            var z = NearestZone(h.palm); float above = h.palm.y - z.origin.y;
            if (above < -0.02f || above > 0.05f) return 0;
            var dir = f / hs; int n = 0;
            int np = 0; var P = new Vector3[8]; P[np++] = h.palm; if (h.pts != null) for (int i = 0; i < h.nPts && np < P.Length; i++) P[np++] = h.pts[i];
            foreach (var tr in Traffics)
            {
                if (!tr || tr.name == "Boats" || n >= 2) continue;
                float sc = tr.scale;
                bool Hit(Traffic.Car c)
                {
                    float hl = c.len * sc * 0.5f + 0.006f, hw = c.len * sc * 0.225f + 0.006f;
                    var F = c.t.forward; F.y = 0; F.Normalize(); var R = new Vector3(F.z, 0, -F.x);
                    for (int i = 0; i < np; i++)
                    {
                        var d = P[i] - c.t.position; if (d.y > c.len * sc * 0.6f) continue; d.y = 0;
                        if (Mathf.Abs(Vector3.Dot(d, F)) < hl && Mathf.Abs(Vector3.Dot(d, R)) < hw) return true;
                    }
                    return false;
                }
                while (n < 2 && tr.TryTakeWhere(Hit, out var mesh, out var mat, out var m))
                {
                    var t = CarObject("KnockedCar", mesh, mat, m);
                    StartKnock(t, mesh, dir, z);
                    n++;
                }
            }
            if (n > 0) { MonsterAudio.Play("sfx_clang", h.palm, 0.5f, 1.25f); pow?.Show("crash", h.palm + Vector3.up * 0.04f); }
            return n;
        }

        /// <summary>世界坐标 p 是不是落在路面格子上（城区每三格一条路；楼、废墟、广场、水面都不算）。margin：离路面格子边至少多远（城区格子的比例）</summary>
        bool OnStreet(Vector3 p, float margin = 0.12f)
        {
            foreach (var z in game.city.zones)
            {
                var o = p - z.origin; float a = Vector3.Dot(o, z.u), b = Vector3.Dot(o, z.v), C = z.cell;
                if (a < 0 || b < 0 || a > z.w || b > z.h || Mathf.Abs(o.y) > 0.03f) continue;
                if (z.IsWater(Mathf.FloorToInt(b / C))) return false;
                float ra = Mathf.Repeat(a, 3 * C), rb = Mathf.Repeat(b, 3 * C), m = C * margin;
                return (ra > m && ra < C - m) || (rb > m && rb < C - m);
            }
            return false;
        }

        void StartKnock(Transform t, Mesh mesh, Vector3 dir, Zone z)
        {
            var e = mesh.bounds.extents; var ls = t.lossyScale; float L = e.z * ls.z * 2, W = e.x * ls.x * 2;
            var a = t.position; var b = a; bool found = false;
            float spin = Random.Range(75f, 165f) * (Random.value < 0.5f ? -1 : 1);
            var rb = Quaternion.AngleAxis(spin, Vector3.up) * t.rotation;
            // 12-18 升级民用车被撞飞的真实物理反馈：飞出更远（1.8 / 1.3 / 0.8 车长）、更高翻滚弹跳、火星划地、落地焦损冒烟
            foreach (float k in new[] { 1.85f, 1.35f, 0.9f, 0.5f })
            {
                foreach (float ang in new[] { 0f, 22f, -22f, 45f, -45f })
                {
                    var c2 = a + Quaternion.AngleAxis(ang, Vector3.up) * dir * (L * k);
                    if (!KnockFits(z, c2, rb, L, W)) continue;
                    if (Traffic.CarInPath(a, c2, W * 0.5f)) continue;
                    if (staticCars != null && staticCars.Peek(c2, L * 0.55f, out _)) continue;
                    bool busy = false; foreach (var o in knocks) if ((o.b - c2).sqrMagnitude < (o.r + L * 0.5f + 0.004f) * (o.r + L * 0.5f + 0.004f) || (o.a - c2).sqrMagnitude < (o.r + L * 0.5f) * (o.r + L * 0.5f)) { busy = true; break; }
                    if (busy) continue;
                    b = c2; found = true; break;
                }
                if (found) break;
            }
            if (!found) rb = t.rotation;
            var loc = Quaternion.Inverse(t.rotation) * dir; bool side = Mathf.Abs(loc.x) >= Mathf.Abs(loc.z);
            var axis = side ? Vector3.right : Vector3.forward;
            var dent = side ? new Vector3(0.80f, 0.90f, 1f) : new Vector3(1f, 0.90f, 0.84f);
            float rollSg = Vector3.Dot(dir, t.right) >= 0 ? -1 : 1;
            knocks.Add(new Knock { t = t, a = a, b = b, ra = t.rotation, rb = rb, dur = 0.62f, hop = L * 0.45f, onLane = Traffic.OnAnyLane(b, L * 0.5f), r = e.z * ls.z, hw = W * 0.5f,
                dir = dir, s0 = t.localScale, dent = dent, axis = axis, roll = rollSg * (side ? Random.Range(55f, 115f) : Random.Range(24f, 48f)) });
            // 被撞飞的民用车压暗损伤（不再簇新完好）并沿途迸火星、冒白烟、响警报
            var mr = t.GetComponent<MeshRenderer>();
            if (mr)
            {
                mpb.Clear();
                if (mr.sharedMaterial && mr.sharedMaterial.HasProperty("_BaseColor"))
                {
                    var oc = mr.sharedMaterial.GetColor("_BaseColor");
                    mpb.SetColor("_BaseColor", new Color(oc.r * 0.62f, oc.g * 0.60f, oc.b * 0.62f, oc.a));
                }
                mpb.SetFloat("_NightGlow", 0f);
                mr.SetPropertyBlock(mpb);
            }
            if (knocks[^1].onLane) Traffic.Obstacles.Add(new Traffic.Obstacle { t = t, r = e.z * ls.z, foot = new Vector2(e.z * ls.z, W * 0.5f) });
            var hp = a - dir * (side ? W : L) * 0.5f + Vector3.up * L * 0.18f;
            Sparks(hp, 14, new Color(1f, 0.85f, 0.45f), 0.28f);
            for (int i = 0; i < 12; i++)
                shards.Add(new Shard { p = hp + Random.insideUnitSphere * L * 0.12f, v = (dir * 0.75f + Vector3.up * 0.65f + Random.insideUnitSphere * 0.5f) * 0.34f, r = Random.rotation, spin = Random.insideUnitSphere * 22,
                    s = i % 3 == 2 ? new Vector3(L * 0.055f, L * 0.012f, L * 0.04f) : new Vector3(L * 0.038f, L * 0.005f, L * 0.032f), life = Random.Range(0.5f, 0.85f),
                    c = i % 3 == 2 ? new Color(0.32f, 0.32f, 0.38f) : new Color(0.75f, 0.92f, 1f, 0.9f) });
            AddDust(a, L * 0.18f);
            AddDust(b, L * 0.14f);
            HitStop(0.04f); Shake(0.12f);
            MonsterAudio.Play("sfx_carcrash", hp, 0.65f, Random.Range(0.95f, 1.15f));
            MonsterAudio.Play("sfx_carhorn", hp, 0.35f, Random.Range(1.05f, 1.25f));
        }

        List<Bounds> signBlocks; GameObject signGo;
        struct PropFoot { public Vector3 c; public Quaternion r; public float l, w; }
        List<PropFoot> propBlocks; Transform propRootSeen;
        /// <summary>
        /// 12-14 街边设施贴地的那一截（路灯杆、信号灯杆、候车亭、树池、棕榈干）在地面上的占地长方形。
        /// 合批时这些原件的网格已经删了，只剩空节点（位置、朝向、缩放还对），所以按 CityStreets 里各自的零件尺寸（节点本地坐标）换算到世界。
        /// 高处的灯臂、信号悬臂、树冠不挡车，不算
        /// </summary>
        List<PropFoot> PropBlocks()
        {
            if (propBlocks != null && propRootSeen == builder.root) return propBlocks;
            propBlocks = new List<PropFoot>(); propRootSeen = builder.root;
            if (!builder.root) return propBlocks;
            foreach (var t in builder.root.GetComponentsInChildren<Transform>(true))
            {
                // 本地占地：x 从 x0 到 x1，z 从 z0 到 z1
                float x0, x1, z0, z1;
                switch (t.name)
                {
                    case "Lamp": x0 = z0 = -0.0016f; x1 = z1 = 0.0016f; break;            // 灯杆底座直径 0.0022，多留一点
                    case "Signal": x0 = z0 = -0.0012f; x1 = z1 = 0.0012f; break;          // 信号灯杆直径 0.0016
                    case "BusShelter": x0 = -0.0158f; x1 = 0.0158f; z0 = -0.0055f; z1 = 0.0075f; break;   // 顶棚 0.03×0.012 的投影（立柱、后板、长椅都在里面）
                    case "Tree": x0 = z0 = -0.0035f; x1 = z1 = 0.0035f; break;            // 树池 0.007 见方
                    case "Palm": x0 = z0 = -0.0025f; x1 = z1 = 0.0025f; break;            // 棕榈干根部
                    default: continue;
                }
                if (t.parent && (t.parent.name == "Lamp" || t.parent.name == "Signal")) continue;   // 信号灯里的灯头零件也叫 Lamp
                float sc = Mathf.Abs(t.lossyScale.x);
                var f = t.forward; f.y = 0; if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
                propBlocks.Add(new PropFoot
                {
                    c = t.TransformPoint(new Vector3((x0 + x1) * 0.5f, 0, (z0 + z1) * 0.5f)),
                    r = Quaternion.LookRotation(f.normalized, Vector3.up),
                    l = (z1 - z0) * 0.5f * sc, w = (x1 - x0) * 0.5f * sc,
                });
            }
            return propBlocks;
        }
        /// <summary>两个水平长方形（中心、朝向、半长、半宽）有没有相交（分离轴），多留 4mm</summary>
        static bool BoxHit(Vector3 ca, Quaternion ra, float la, float wa, Vector3 cb, Quaternion rb, float lb, float wb)
        {
            Vector3 fa = ra * Vector3.forward, fb = rb * Vector3.forward; fa.y = fb.y = 0; fa.Normalize(); fb.Normalize();
            Vector3 sa = new(fa.z, 0, -fa.x), sb = new(fb.z, 0, -fb.x), d = cb - ca; d.y = 0;
            la += 0.002f; wa += 0.002f; lb += 0.002f; wb += 0.002f;
            foreach (var ax in new[] { fa, sa, fb, sb })
                if (Mathf.Abs(Vector3.Dot(d, ax)) > la * Mathf.Abs(Vector3.Dot(fa, ax)) + wa * Mathf.Abs(Vector3.Dot(sa, ax)) + lb * Mathf.Abs(Vector3.Dot(fb, ax)) + wb * Mathf.Abs(Vector3.Dot(sb, ax))) return false;
            return true;
        }
        /// <summary>车身（中心 c、朝向 rot、长 L 宽 W）落在这里行不行：四角 + 车头车尾 + 中心都在路面格子里（离格子边留一点），地面平，不进护盾罩，不碰状态牌的柱子 / 走道</summary>
        bool KnockFits(Zone z, Vector3 c, Quaternion rot, float L, float W, Traffic.Car skip = null, Transform skipT = null)
        {
            Vector3 f = rot * Vector3.forward * (L * 0.5f), r = rot * Vector3.right * (W * 0.5f);
            Vector3[] pts = { c, c + f + r, c + f - r, c - f + r, c - f - r, c + f, c - f };
            foreach (var p in pts)
                if (!OnStreet(p, 0.07f) || Support(z, p, z.origin.y) > z.origin.y + 0.004f) return false;   // 只落在路面上（不进楼、塌楼废墟、广场、水里）
            float rad = L * 0.5f;
            foreach (var sh in stShields.Values)
            {
                if (!sh.t || !sh.t.gameObject.activeInHierarchy) continue;
                var o = Quaternion.Inverse(sh.t.rotation) * (c - sh.t.position); var sc = sh.t.localScale;
                float x = o.x / (sc.x + rad), y = o.z / (sc.z + rad);
                if (x * x + y * y < 1) return false;   // 电站护盾罩
            }
            if (signBlocks == null || !signGo)   // 换关后牌子重建：重新取
            {
                signBlocks = new List<Bounds>();
                var sign = signGo = GameObject.Find("WantedSign");
                if (sign) foreach (var rr in sign.GetComponentsInChildren<Renderer>()) if (rr.bounds.min.y < z.origin.y + 0.1f) signBlocks.Add(rr.bounds);
            }
            // 和每辆车（路上的、停着 / 压扁 / 撞开落地的）做水平面有向框相交检测，留 4mm 缝
            foreach (var tr in Traffic.Live)
            {
                if (!tr) continue;
                foreach (var Ln in tr.lanes) foreach (var cc in Ln.cars)
                    if (cc != skip && !cc.hidden && cc.t && cc.t.localScale.x > 0.5f && BoxHit(c, rot, L * 0.5f, W * 0.5f, cc.t.position, cc.t.rotation, cc.len * tr.scale * 0.5f, cc.len * tr.scale * 0.22f)) return false;
            }
            if (staticCars != null) foreach (var (st, sl) in staticCars.DebugCars())
                if (st != skipT && st.gameObject.activeInHierarchy && BoxHit(c, rot, L * 0.5f, W * 0.5f, st.position, st.rotation, sl * 0.5f, sl * 0.22f)) return false;
            foreach (var pb in PropBlocks())
            {
                var dd = pb.c - c; if (Mathf.Abs(dd.y) > 0.2f) continue; dd.y = 0;
                float reach = rad + pb.l + pb.w; if (dd.sqrMagnitude > reach * reach) continue;
                if (BoxHit(c, rot, L * 0.5f, W * 0.5f, pb.c, pb.r, pb.l, pb.w)) return false;   // 路灯杆 / 信号灯杆 / 候车亭 / 树池 / 棕榈
            }
            var box = new Bounds(c + Vector3.up * 0.01f, new Vector3(rad * 2, 0.02f, rad * 2));
            foreach (var bb in signBlocks) if (bb.Intersects(box)) return false;   // 状态牌立柱 / 柱脚
            return true;
        }

        void UpdateKnocks(float dt)
        {
            for (int i = knocks.Count - 1; i >= 0; i--)
            {
                var k = knocks[i]; if (!k.t) { knocks.RemoveAt(i); continue; }
                k.age += dt;
                // 受击瘪下去再弹回来（0.3 秒内，弹簧），之后留着凹
                float sq = 0.2f * Mathf.Exp(-k.age * 11f) * Mathf.Cos(k.age * 30f);
                k.t.localScale = Vector3.Scale(k.s0, k.dent - k.axis * sq);
                if (k.stage == 0)
                {
                    float u = Mathf.Clamp01(k.age / k.dur), e = 1 - (1 - u) * (1 - u);
                    var p = Vector3.Lerp(k.a, k.b, e) + Vector3.up * (k.hop * 4 * u * (1 - u));
                    var rot = Quaternion.Slerp(k.ra, k.rb, e);
                    rot = rot * Quaternion.Euler(0, 0, Mathf.Sin(u * Mathf.PI) * k.roll);   // 往飞的方向侧翻，落地前翻回来
                    k.t.SetPositionAndRotation(p, rot);
                    k.trailCd -= dt;
                    if (k.trailCd <= 0 && u < 0.85f)
                    {
                        // 空中带一路扬尘 / 碎屑
                        k.trailCd = 0.05f;
                        puffs.Add(new Puff { pos = p + Random.insideUnitSphere * k.r * 0.3f, vel = Vector3.up * k.r * 0.3f, size = k.r * 0.22f, grow = 2.2f, life = 0.6f, col = new Color(0.55f, 0.52f, 0.5f) });
                    }
                    if (u >= 1)
                    {
                        // 着地：哐一声、扬尘、溅几块碎件，再小弹一下
                        k.stage = 1; k.age = 0;
                        k.t.SetPositionAndRotation(k.b, k.rb);
                        AddDust(k.b + Vector3.up * 0.002f, k.r * 0.35f);
                        MonsterAudio.Play("sfx_clang", k.b, 0.35f, 1.4f);
                        for (int j = 0; j < 4; j++)
                            shards.Add(new Shard { p = k.b + Vector3.up * k.r * 0.1f, v = (Random.insideUnitSphere * 0.5f + Vector3.up * 0.5f) * 0.2f, r = Random.rotation, spin = Random.insideUnitSphere * 14, s = new Vector3(k.r * 0.07f, k.r * 0.012f, k.r * 0.05f), life = 0.5f, c = new Color(0.3f, 0.3f, 0.34f) });
                    }
                }
                else if (k.stage == 1)
                {
                    float u = Mathf.Clamp01(k.age / 0.26f);
                    k.t.SetPositionAndRotation(k.b + Vector3.up * (k.hop * 0.3f * 4 * u * (1 - u)), k.rb * Quaternion.Euler(0, 0, -Mathf.Sign(k.roll) * 5f * Mathf.Sin(u * Mathf.PI)));
                    if (u >= 1) { k.stage = 2; k.age = 0; k.t.SetPositionAndRotation(k.b, k.rb); AddDust(k.b, k.r * 0.2f); MonsterAudio.Play("sfx_clang", k.b, 0.18f, 1.8f); }
                }
                else
                {
                    // 悬挂余震：左右、前后晃几下，越晃越小，0.7 秒停稳
                    float w = Mathf.Exp(-k.age * 6f);
                    k.t.rotation = k.rb * Quaternion.Euler(Mathf.Sin(k.age * 21f) * 3f * w, 0, Mathf.Cos(k.age * 17f) * 5f * w * Mathf.Sign(k.roll));
                    if (k.age >= 0.7f)
                    {
                        knocks.RemoveAt(i);
                        k.t.SetPositionAndRotation(k.b, k.rb);
                        staticCars?.Add(k.t, false);   // 停稳了，还能抓
                        knockAfter.Add(new KnockAfter { t = k.t, len = k.r * 2 });
                        MonsterAudio.Play("sfx_caralarm", k.b, 0.3f, Random.Range(0.94f, 1.06f));   // 防盗器响起来
                    }
                }
            }
            // 落定以后：双闪 8 秒、车头冒烟 6 秒（被抓走就停）
            bool blink = Mathf.Repeat(Time.time * 1.6f, 1) < 0.5f;
            for (int i = knockAfter.Count - 1; i >= 0; i--)
            {
                var a = knockAfter[i]; a.age += dt;
                if (!a.t || a.age > 8f) { knockAfter.RemoveAt(i); continue; }
                if (blink && a.age < 8f) CarLamps(a.t, a.len, HazardC, true, true);
                if (a.age < 6f && Mathf.Repeat(a.age, 0.16f) < dt)
                    puffs.Add(new Puff { pos = a.t.position + a.t.forward * a.len * 0.4f + Vector3.up * a.len * 0.26f, vel = (Vector3.up * 0.45f + Random.insideUnitSphere * 0.12f) * a.len, size = a.len * 0.09f * (1 - a.age / 8f), grow = 1.8f, life = 1.2f, col = new Color(0.62f, 0.62f, 0.66f) });
            }
        }
    }
}
