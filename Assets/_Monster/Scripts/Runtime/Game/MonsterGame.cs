// 玩法主循环（纯逻辑，不碰渲染）：每帧 game.Tick(dt, 输入)。和原型 src/logic/game.js 一致：
// 倒塌连锁、着火蔓延、护盾供电、通缉星、追兵、弹药、抓 / 扔 / 拔楼、原子吐息、眼睛读城。
// 表现层读状态（city / enemies / projectiles / flying / held）和 DrainEvents() 取出的一次性事件。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Monster.Game
{
    public class Projectile { public string kind; public Vector3 pos, vel, target; public float dmg, age; public int from; public bool passed, warned, init, superCharged; public string heldBy; public Building skip; }   // heldBy：被哪只手捏住（导弹 / 炮弹可以捏住蓄能再扔回去）
    public class Flying { public string kind, etype; public Vector3 pos, vel, spin; public float age; public int refId = -1; public bool thrown, superCharged; public Slab chunk; public object prop; }
    public class Slab { public int mods, from; public float modH, foot, fw, fd; public Style style; public int seed; }
    public class Held { public bool wrap; public float span0, tearSpan0, grabY = -1, sweepCd; public string kind; public Enemy enemy; public Slab chunk; public string etype; public Vector3 pos; public bool hasPos; public Projectile proj; public object prop; }

    public class HandIn
    {
        public string side; public bool present, pinch, grip, open = true;
        public Vector3 pos, vel, palm, palmN, wrist, fwd;
        public Vector3[] pts; public int nPts;
        public float pinchD = 9, scale = 1;
        public bool coasting, opened = true;
        // 12-21 精细指尖特征（响指瞬移 / 摆臂蓄力跳判定专用，与捏合/握拳隔离）
        public bool hasFingerTips, ringCurled, littleCurled;
        public Vector3 thumbTip, indexTip, middleTip, ringTip, littleTip;
        public float middleDist = 9, middlePalmDist = 9, indexExt, middleExt;
    }   // 12-09：scale 手的大小（手掌长 ÷ 8.8cm），opened 这一帧手是张开的（至少没蜷起来），coasting 追踪丢了、正按速度往前推   // pinchD：拇指尖到食指尖的距离（快捏上了 = 正在去抓，不当成拍）   // palmN：手心朝外的法线   // pts：接触用的点（掌心 + 五个指尖 + 食指中节）
    public class GameInput { public bool hasHead; public Vector3 headPos, headFwd; public bool hasGaze, eyeGaze = true; public Ray gaze; public List<HandIn> hands; }   // eyeGaze=false：眼动拿不到，gaze 是头部朝向

    public class MonsterGame
    {
        public readonly Level level; public readonly CityLayout city; public readonly Rng rng;
        public float hp = Cfg.HpMax, rage, breathing; readonly Dictionary<string, float> breathCd = new();
        public int stars; public float heat, idle, seal, sealMax;
        public readonly List<Enemy> enemies = new(); public readonly List<Projectile> projectiles = new(); public readonly List<Flying> flying = new();
        public readonly Dictionary<string, Held> held = new();
        public float spawnCd = 5; int mechN;   // 12-09：开局 5 秒后才来第一辆追兵（原来 3 秒）
        /// <summary>12-09 节奏：拆掉一座封印塔后的喘息（秒）。期间不出新兵、场上追兵停火，结束前 1.6 秒预警，结束时才升星、增援</summary>
        public float lullT; bool lullWarned, lullCounter; public const float Lull = 6f; float mechAt = -99, noRageUntil;
        public int chain, maxChain, destroyed, kills, parryCount, ripCount, sweepCount; public bool tookDamage; public float chainT, time;
        /// <summary>12-19 花式连拆热力（0~1）：4 秒内连续衔接不同动作（拍/扔/接弹/横扫/生撕/合掌/砸地）持续升温，推动双爪灼亮与配乐燃度</summary>
        public float styleHeat; string lastStyle; float styleT;
        public string result;   // null / win / seal / hp
        // 11-13 用户：胜利不能一下子就结束、要有过程；封印塔必须全没了才算赢（不能手里还拿着最后一座 / 还剩半座）。
        // 所有塔都倒了 → 最后一座的残骸不在手里、也不在空中飞 → 再等 WinSettle 秒（倒塌动画放完）→ winT 从 0 开始计：
        // 冲击波、广播“全员撤离”、弹药熄火、追兵一辆辆撤走（见 BeginVictory 和表现层的 seal_break）→ WinShow 秒后才真正结束、出结算
        public float winT = -1; float winSettle, pieceT; bool pieceTold, nukeOff; int lastTowerId = -1;
        public bool Winning => winT >= 0;
        readonly Dictionary<int, float> scanAcc = new();
        readonly List<(float t, Action fn)> pending = new();
        // 12-17 连锁队列（控性能）：倒下的楼砸到邻楼 / 场景件塌下来压到楼，都排进这里；到点的每帧最多处理 Cfg.ChainPerFrame 个，
        //   连锁层数 depth 超过 Cfg.ChainMaxDepth 就不再往外传
        class ChainJob { public float t; public Building b; public int k, depth, cut; public Vector3? d; public string cause; }
        readonly List<ChainJob> chainQ = new();
        public int ChainQueued => chainQ.Count;   // 自查用：连锁队列当前长度
        /// <summary>表现层提供：c 附近 r 内的场景件（高架 / 码头 / 大桥 / 可拆件）挨 dmg 点，depth = 连锁层数；skip = 发起者自己（不重复打）</summary>
        public Action<Vector3, float, int, int, object> AreaHit;
        /// <summary>表现层提供：光束从 a 扫到 b，打到的场景件直接打满。返回打到没有</summary>
        public Func<Vector3, Vector3, bool> BeamHit;
        readonly List<Ev> events = new();
        readonly Dictionary<string, bool> prevPinch = new();
        public Vector3 headPos = new(0, 1.6f, 0.3f), headFwd = Vector3.forward;
        public Ray? gaze; public Vector3? breathEnd;
        /// <summary>12-14 VR 攻击区边缘的隐形屏障（表现层建好 VR 城后赋值；MR 为 null）。breathWall：这一帧光束的终点落在屏障上，breathWallN 是那里往外的法线</summary>
        public VrBarrier barrier; public bool breathWall; public Vector3 breathWallN;
        // 能量波（11-10 用户：原来的吐息从眼前喷出去会晕 → 双手张开、掌根并拢往前推，光束从两手之间发出、跟着手走）
        public float charge; public bool waveWant; public Ray? beam; public float nukeT = -1; bool rageTold; public Vector3 waveMid, waveDir; float beamLost; bool waveAssist; Vector3 waveHd = Vector3.forward; Quaternion waveRot = Quaternion.identity;
        public readonly bool rain;
        public Tutorial tut;
        public List<HandIn> lastHands;   // 这一帧的手（玩法模式的软提示要看手靠近了什么）
        public readonly int totalMods;
        static readonly Vector3 G = new(0, Cfg.Gravity, 0);

        public MonsterGame(Level level, CityLayout city, int seed = 7)
        {
            this.level = level; this.city = city;
            rng = new Rng((uint)(seed * 31 + 5));
            stars = level.stars; heat = Cfg.HeatStars[stars];
            sealMax = level.seal; rain = level.time == "rain";
            foreach (var t in city.towers) { t.shielded = true; t.scanUntil = -1; }
            foreach (var s in city.stations) { s.online = !s.backup; s.armor = Mathf.Max(1, level.armor); s.restart = -1; }   // 备用电站开局不供电
            totalMods = city.buildings.Sum(b => b.maxH);
            if (level.tutorial) { tut = new Tutorial(this); tut.Begin(); }
            else if (!string.IsNullOrEmpty(level.goals)) goals = new SideGoals(this, level.goals);
        }

        public SideGoals goals;   // 12-09：每关 2～3 个小目标（教学关没有）
        public void Emit(Ev e)
        {
            // 12-19 高光行为统计（用于结算纸朱红巨兽称号印章精准评定）
            if (e.type == "parry") parryCount++;
            else if (e.type == "tear_split") ripCount++;
            else if (e.type == "weapon_sweep") sweepCount += Mathf.Max(1, (int)e.n);
            else if (e.type == "hurt") tookDamage = true;
            // 花式连拆热度计分（区分动作种类，鼓励玩家花式连招）
            if (e.type is "collapse" or "impact" or "parry" or "weapon_sweep" or "tear_split" or "clap" or "quake")
            {
                string tag = e.type == "collapse" ? (e.cause ?? "smash") : e.type;
                if (tag != "shot" && tag != "uproot")
                {
                    styleT = 4.2f;
                    float add = tag != lastStyle ? 0.34f : 0.08f;
                    lastStyle = tag;
                    styleHeat = Mathf.Clamp01(styleHeat + add);
                    if (add > 0.2f && styleHeat > 0.55f) AddRage(Cfg.RagePerMod * 1.4f);
                }
            }
            events.Add(e); tut?.OnEvent(e); if (e.type != "goal_step" && e.type != "goal_done") goals?.OnEvent(e);
        }
        public void Later(float t, Action fn) => pending.Add((t, fn));
        public List<Ev> DrainEvents() { var e = new List<Ev>(events); events.Clear(); return e; }

        public void Tick(float dt, GameInput input)
        {
            if (result != null) return;
            dt = Mathf.Min(dt, 0.05f);
            time += dt;
            if (input != null && input.hasHead) { headPos = input.headPos; headFwd = input.headFwd; }
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var p = pending[i]; p.t -= dt; pending[i] = p;
                if (p.t <= 0) { pending.RemoveAt(i); p.fn(); }
            }
            TickChain(dt);
            // 11-12 用户：城市上空那圈封印光环看不懂 —— 倒计时改成“核打击”：到点后集团发射一枚核弹，落地一击致命。
            // 倒计时走完 → nukeT 从 0 开始计（表现层画核弹从天上落下来 + 警报）→ Cfg.NukeFall 秒后落地，游戏结束
            bool towersDown = city.towers.Count > 0; foreach (var tw0 in city.towers) if (tw0.h > 0) { towersDown = false; break; }
            if (tut == null && !towersDown)
            {
                seal += dt;
                if (seal >= sealMax && nukeT < 0) { nukeT = 0; Emit(new Ev { type = "nuke_launch" }); }
                if (nukeT >= 0) { nukeT += dt; if (nukeT >= Cfg.NukeFall) { hp = 0; Emit(new Ev { type = "nuke_hit" }); End("seal"); return; } }
            }
            // 塔全倒了：倒计时停住；核弹已经在路上的话当场失去引导（表现层：熄火、在空中解体）
            if (towersDown && nukeT >= 0 && !nukeOff) { nukeOff = true; nukeT = -1; Emit(new Ev { type = "nuke_abort" }); }
            if (chainT > 0) { chainT -= dt; if (chainT <= 0) chain = 0; }
            if (styleT > 0) { styleT -= dt; if (styleT <= 0) lastStyle = null; }
            else if (styleHeat > 0) styleHeat = Mathf.Max(0f, styleHeat - dt * 0.35f);
            // 通缉：躲风头（8 秒不拆降一星，更高星级的追兵撤退）
            idle += dt;
            if (tut == null && idle >= Cfg.WantedDecayT && stars > level.stars)
            {
                stars--; heat = Cfg.HeatStars[stars]; idle = 0;
                Emit(new Ev { type = "star_down", stars = stars });
                foreach (var e in enemies)
                    if (!e.dead && Enemies.Types[e.type].stars > stars && Enemies.Types[e.type].stars < 6 && e.type != "mech" && e.state == EState.Move)
                    { e.dead = true; e.state = EState.Dead; Emit(new Ev { type = "leave", id = e.id }); }
            }
            Perf.Sample("电"); TickPower(dt); Perf.SampleEnd();
            Perf.Sample("火"); TickFire(dt); Perf.SampleEnd();
            TickSpawn(dt);
            Perf.Sample("追兵"); for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) { var e = enemies[ei]; if (!e.dead) Enemies.Tick(this, e, dt); } Perf.SampleEnd();
            Perf.Sample("弹"); TickProjectiles(dt); Perf.SampleEnd();
            Perf.Sample("飞"); TickFlying(dt); Perf.SampleEnd();
            lastHands = input?.hands;
            Perf.Sample("手"); if (input?.hands != null) TickHands(dt, input.hands, input.hasGaze ? input.gaze : (Ray?)null); Perf.SampleEnd();
            Perf.Sample("眼"); if (input != null && input.hasGaze) { TickScan(dt, input.gaze, input.eyeGaze); gaze = input.gaze; } Perf.SampleEnd();
            if (breathing > 0) TickBreath(dt, beam ?? gaze);
            foreach (var b in city.buildings) if (b.hitCd > 0) b.hitCd -= dt;
            enemies.RemoveAll(e => e.dead && e.state != EState.Held);
            tut?.Update(dt);
            if (winT >= 0) { winT += dt; if (winT >= Cfg.WinShow) End("win"); }
            else if (towersDown && (tut == null || tut.allowWin))
            {
                bool Piece(Slab c) => c != null && city.byId.TryGetValue(c.from, out var fb) && fb.kind == BuildingKind.Tower;
                bool piece = held.Values.Any(h => h.kind == "chunk" && Piece(h.chunk)) || flying.Any(f => f.kind == "chunk" && Piece(f.chunk));
                if (piece)
                {
                    // 最后一座塔还攥在手里 / 还在空中：不算。拿着超过 1.2 秒提醒一次“扔掉它”
                    winSettle = 0; pieceT += dt;
                    if (pieceT > 1.2f && !pieceTold && held.Values.Any(h => h.kind == "chunk" && Piece(h.chunk))) { pieceTold = true; Emit(new Ev { type = "tower_piece" }); }
                }
                else { winSettle += dt; if (winSettle >= Cfg.WinSettle) BeginVictory(); }
            }
            else winSettle = 0;
        }

        /// <summary>胜利过程开始（封印解除）：之后玩家不再受伤、不再出兵；弹药熄火，追兵依次撤走；Cfg.WinShow 秒后 End("win")</summary>
        void BeginVictory()
        {
            winT = 0; maxChain = Mathf.Max(maxChain, chain);
            var last = city.byId.TryGetValue(lastTowerId, out var lt) ? lt : city.towers[0];
            Emit(new Ev { type = "seal_break", id = last.id, pos = last.Base });
            foreach (var p in projectiles) Emit(new Ev { type = "fizzle", pos = p.pos });
            projectiles.Clear();
            int i = 0;
            foreach (var e in enemies)
            {
                if (e.dead || e.state != EState.Move) continue;
                var ee = e;
                Later(0.9f + 0.28f * i++, () => { if (!ee.dead && ee.state == EState.Move) { ee.dead = true; ee.state = EState.Dead; Emit(new Ev { type = "leave", id = ee.id, cause = "win" }); } });
            }
        }

        // ═══════════ 飞行单位的净空（11-13 用户：旁边有柜子时飞机不要穿进柜子）═══════════
        List<(Zone z, float top, float m)> obstacles;
        List<(Zone z, float top, float m)> Obstacles()
        {
            if (obstacles == null)
            {
                obstacles = new();
                foreach (var z in city.zones)
                {
                    float h = 0; foreach (var b in city.buildings) if (b.zone == z) h = Mathf.Max(h, b.TopH(b.maxH));
                    obstacles.Add((z, z.origin.y + h, z.furniture ? 0.09f : z.rock ? 0.07f : 0.045f));   // 虚拟家具比城区每边多出 8cm 的底座和木框
                }
            }
            return obstacles;
        }
        /// <summary>
        /// 飞行单位在 p 处不能低于的高度（世界 y）；附近没有城区 / 家具时是一个很低的数。r = 机身半径；skip = 不算的城区（无人机从这片城区的街上起飞）。
        /// 每片城区（连同下面的桌子 / 柜子）当成一个从地面到“最高楼顶”的方块：正上方要高过 楼顶 + 机身 + 3cm；离开边缘后要求的高度按每 1cm 降 2.5cm 往下放
        /// </summary>
        public float Clearance(Vector3 p, float r, Zone skip = null)
        {
            float need = -99;
            foreach (var (z, top, m) in Obstacles())
            {
                if (z == skip) continue;
                var d = p - z.origin; float a = Vector3.Dot(d, z.u), b = Vector3.Dot(d, z.v);
                float da = Mathf.Max(0, Mathf.Max(-a - m, a - z.w - m)), db = Mathf.Max(0, Mathf.Max(-b - m, b - z.h - m));
                need = Mathf.Max(need, top + r + 0.03f - Mathf.Sqrt(da * da + db * db) * 2.5f);
            }
            return need;
        }

        public void End(string r)
        {
            if (result != null) return;
            result = r; maxChain = Mathf.Max(maxChain, chain);
            Emit(new Ev { type = r == "win" ? "win" : "lose", cause = r });
        }

        // ═══════════ 建筑 ═══════════
        public static float HeightOf(Building b) => b.Height;   // 真实楼高（按模块累加，见 Building.tops）
        public static Vector3 TopOf(Building b) => b.Base + Vector3.up * HeightOf(b);
        public float S = 1;   // 城市比例（CityBuilder.scale）
        readonly List<Building> nbBuf = new();
        /// <summary>b 周围 range 内还立着的楼。返回的是一个复用的缓冲区：用完再调下一次（不能嵌套着用、不能存起来）</summary>
        public List<Building> Neighbors(Building b, float range = -1)
        {
            if (range < 0) range = Cfg.FireRange * S;
            nbBuf.Clear();
            // 12-17 连锁控性能：邻居表（每栋楼 nbR 以内的楼）开局算一次，之后只在表里筛；楼的数量变了（总部这类后加的楼）重算
            if (nbTable == null || nbCount != city.buildings.Count) BuildNbTable();
            if (range <= nbR) { foreach (var o in nbTable[b]) if (o.h > 0 && Vector3.Distance(o.Base, b.Base) < range) nbBuf.Add(o); }
            else foreach (var o in city.buildings) if (o != b && o.zone == b.zone && o.h > 0 && Vector3.Distance(o.Base, b.Base) < range) nbBuf.Add(o);
            return nbBuf;
        }
        Dictionary<Building, List<Building>> nbTable; int nbCount; float nbR;
        void BuildNbTable()
        {
            // 半径 = 最高的楼 + 最大占地 + 余量（倒下的楼最远能砸到这么远）
            float hMax = 0, fMax = 0; foreach (var b in city.buildings) { hMax = Mathf.Max(hMax, b.TopH(b.maxH)); fMax = Mathf.Max(fMax, b.Foot); }
            nbR = hMax + fMax + 0.08f; nbCount = city.buildings.Count;
            nbTable = new Dictionary<Building, List<Building>>(nbCount);
            foreach (var b in city.buildings)
            {
                var l = new List<Building>();
                foreach (var o in city.buildings) if (o != b && o.zone == b.zone && Vector3.Distance(o.Base, b.Base) < nbR) l.Add(o);
                nbTable[b] = l;
            }
        }

        void QueueChain(Building b, int k, Vector3? d, int depth, float delay, int cut = 0, string cause = "chain")
        {
            if (depth > Cfg.ChainMaxDepth || b == null || b.h <= 0) return;
            foreach (var j in chainQ) if (j.b == b) { j.k = Mathf.Min(j.k, k); j.t = Mathf.Min(j.t, delay); return; }   // 同一栋已经在排：取更狠、更早的那次
            chainQ.Add(new ChainJob { t = delay, b = b, k = k, d = d, depth = depth, cut = cut, cause = cause });
        }
        void TickChain(float dt)
        {
            int done = 0;
            for (int i = 0; i < chainQ.Count; i++) chainQ[i].t -= dt;
            for (int i = 0; i < chainQ.Count && done < Cfg.ChainPerFrame; )
            {
                var j = chainQ[i];
                if (j.t > 0) { i++; continue; }
                chainQ.RemoveAt(i);
                if (j.b.h <= 0) continue;
                int k = j.cut > 0 ? Mathf.Max(0, j.b.h - j.cut) : Mathf.Min(j.k, j.b.h - 1);
                if (ToppleAt(j.b, k, j.d, j.cause, j.depth)) done++;
            }
        }
        /// <summary>12-17 场景件（总站 / 隧道口 / 桥头堡……）塌下来压到 c 附近 r 内的楼和别的场景件：楼从上面砸掉一截（按连锁排队），场景件挨 2 点</summary>
        public void ChainArea(Vector3 c, float r, Vector3? dir, int depth, object from = null)
        {
            if (depth > Cfg.ChainMaxDepth) return;
            foreach (var b in city.buildings)
            {
                if (b.h <= 0) continue;
                var d = b.Base - c; d.y = 0; if (d.magnitude > r + b.Foot * 0.5f) continue;
                QueueChain(b, 0, dir, depth, Cfg.ChainDelay, Mathf.Max(1, b.h / 3));
            }
            AreaHit?.Invoke(c, r, 2, depth, from);
        }

        public bool IsShielded(Building t)
        {
            if (t == null || t.h <= 0) return false;
            if (t.hqShield) return IsHqShielded(t);
            if (t.kind != BuildingKind.Tower || t.shieldBroken) return false;
            if (t.chainPrev >= 0 && city.byId.TryGetValue(t.chainPrev, out var pv) && pv.h > 0) return true;   // 12-15 电网：前一座塔还立着
            foreach (var id in t.powerIds) if (city.byId.TryGetValue(id, out var ps) && ps.online) return true;
            return t.backupId >= 0 && city.byId.TryGetValue(t.backupId, out var bk) && bk.online;
        }

        /// <summary>12-18 总部大楼护盾：场上还有任意防御塔立着时，总部受能量罩保护，须先拆全部防御塔</summary>
        public bool IsHqShielded(Building b)
        {
            if (b == null || !b.hqShield || b.h <= 0) return false;
            foreach (var t in city.towers) if (t.h > 0) return true;
            return false;
        }

        public bool HasShield(Building b) => b != null && ((b.kind == BuildingKind.Tower && IsShielded(b)) || IsHqShielded(b));

        /// <summary>从第 k 层往上整段倒下（dir 为平面内方向；null = 原地砸碎）</summary>
        public bool ToppleAt(Building b, int k, Vector3? dir, string cause = "smash", int depth = 0)
        {
            if (b == null || b.h <= 0) return false;
            if (HasShield(b)) { Emit(new Ev { type = "shield_hit", id = b.id, pos = TopOf(b), cause = b.hqShield ? "hq_shield" : cause }); return false; }
            // 电站护甲（见 Level.armor）：还有不止 1 格时，这一下只打掉护甲，电站不倒
            if (b.kind == BuildingKind.Station && b.armor > 1)
            {
                int hit = cause is "smash" or "fire" or "uproot" or "blast" or "breath" or "quake" ? 1 : cause == "thrown" ? 2 : 99;   // 楼倒下来压到（chain）、机甲撞：直接毁；能量波每 0.35 秒打掉一格（11-14：原来一照就毁）
                if (hit < b.armor)
                {
                    b.armor -= hit; b.hitCd = 0.45f; idle = 0; AddHeat(Cfg.HeatMod);
                    Emit(new Ev { type = "armor_hit", id = b.id, n = b.armor, pos = TopOf(b), cause = cause });
                    return false;
                }
            }
            if (b.kind == BuildingKind.Station) b.armor = 0;
            k = Mathf.Clamp(k, 0, b.h - 1);
            int from = b.h, removed = from - k;
            b.h = k;
            if (b.h == 0) b.fire = 0;
            destroyed += removed;
            if (cause != "shot") { chain += 1; chainT = 1.2f; maxChain = Mathf.Max(maxChain, chain); Gain("mod", removed); }   // 军队自己的炮火打塌的楼（shot）：不算玩家的连击，不涨怒气和通缉
            Emit(new Ev { type = "collapse", id = b.id, from = from, to = k, dir = dir, cause = cause, chain = chain });
            if (b.kind == BuildingKind.Station && b.h == 0) StationDown(b);
            if (b.h == 0) MaybeOrb(b, cause);
            if (b.kind == BuildingKind.Tower && b.h == 0)
            {
                seal = Mathf.Max(0, seal - sealMax * Cfg.SealRebate); lastTowerId = b.id;
                Emit(new Ev { type = "tower_down", id = b.id });
                Heal(Cfg.HealTower);
                int left = city.towers.Count(t => t.h > 0);
                // 12-09 节奏：以前塔一倒就立刻升星、马上增援（刚拆完最爽的那一刻立刻被打）。现在先喘 6 秒（不出兵、场上追兵停火），
                // 倒数 1.6 秒时拉警报预告，喘息结束才升星、反扑 —— 张（拆塔）→ 弛（喘息）→ 预警 → 更紧（反扑），有来有回
                if (tut == null && left > 0)
                {
                    lullT = Lull; lullWarned = false; lullCounter = stars < level.maxStars;
                    foreach (var e in enemies) if (!e.dead && e.type != "mech") e.cd = Mathf.Max(e.cd, 3f);
                }
                Blast(b.Base, 0.12f, 0, "tower");
            }
            // 倒下的那一截砸到顺着方向的邻楼 → 连锁
            if (dir.HasValue && removed > 0)
            {
                var d = dir.Value;
                float L = b.TopH(from) - b.TopH(k);
                foreach (var n in Neighbors(b, L + b.Foot + 0.06f).ToList())
                {
                    var rel = n.Base - b.Base;
                    float along = Vector3.Dot(rel, d);
                    float perp = (rel - d * along).magnitude;
                    if (along <= 0.01f || along > L + n.Foot / 2 + b.Foot / 2 || perp > (n.Foot + b.Foot) / 2) continue;
                    float hitC = b.TopH(k) + Mathf.Sqrt(Mathf.Max(0, L * L - along * along)) * 0.6f;
                    int k2 = Mathf.Max(0, Mathf.Min(n.h - 1, Mathf.Min(n.StoreyAt(hitC), n.h - Mathf.CeilToInt(removed / 3f))));
                    QueueChain(n, k2, d, depth + 1, Cfg.ChainDelay * (1 + along / 0.1f));   // 12-17：排队（每帧限量）+ 层数上限
                }
                // 12-17 倒下去的那一截砸到路上的场景件（高架 / 码头 / 隧道口 / 总站……）：落点在倒向那头、约 0.6 倍倒下长度处
                if (depth < Cfg.ChainMaxDepth && AreaHit != null)
                {
                    var land = b.Base + d * (L * 0.6f + b.Foot * 0.5f); var hitR = Mathf.Max(b.Foot * 0.6f, L * 0.35f);
                    var dd = depth;
                    Later(Cfg.ChainDelay * (1 + L * 0.6f / 0.1f), () => AreaHit?.Invoke(land, hitR, removed >= 4 ? 3 : 2, dd + 1, null));
                }
                // 11-17 用户：一切交互都要符合常理 —— 楼倒下来以前只会砸到别的楼，倒在路上的军车从瓦砾里照常开出来。
                // 现在倒下去的那一条（宽 = 楼宽、长 = 倒下那截的高度）上的地面载具被砸毁（机甲挨一下、出破绽）；等楼真倒到那儿才算（那时车已经开走的不算）
                if (removed >= 2)
                    for (int ei = 0; ei < enemies.Count; ei++)
                    {
                        var e = enemies[ei];
                        if (e.dead || e.state != EState.Move || Enemies.Types[e.type].fly || e.zone != b.zone) continue;
                        bool Under(Enemy x) { var rel = x.pos - b.Base; rel.y = 0; float al = Vector3.Dot(rel, d); return al > b.Foot * 0.4f && al < L + Enemies.R(x) && (rel - d * al).magnitude < b.Foot * 0.5f + Enemies.R(x); }
                        if (!Under(e)) continue;
                        var ee = e; float al0 = Vector3.Dot(e.pos - b.Base, d);
                        Later(Cfg.ChainDelay * (1 + al0 / 0.1f) + 0.25f, () =>
                        {
                            if (ee.dead || ee.state != EState.Move || !Under(ee)) return;
                            if (ee.type != "mech") Enemies.Kill(this, ee, "crush");
                            else if (ee.dropT <= 0 && !ee.air && ee.hop <= 0) { ee.guard = 0; ee.stagger = Mathf.Max(ee.stagger, 2.5f); HitEnemy(ee, d * 0.3f, "thrown"); }
                        });
                    }
            }
            return true;
        }

        /// <summary>手（或别的东西）以速度 vel 撞到建筑的 p 点</summary>
        public bool SmashBuilding(Building b, Vector3 p, Vector3 vel)
        {
            if (b == null || b.h <= 0 || b.hitCd > 0) return false;
            if (HasShield(b)) { b.hitCd = 0.25f; Emit(new Ev { type = "shield_hit", id = b.id, pos = p, cause = b.hqShield ? "hq_shield" : "smash" }); return false; }
            b.hitCd = 0.14f;
            float c = p.y - b.Base.y;
            int k = b.StoreyAt(Mathf.Max(0, c));
            float speed = vel.magnitude, down = -vel.y;
            var flat = new Vector3(vel.x, 0, vel.z);
            var dir = flat.magnitude > 1e-4f ? flat.normalized : (Vector3?)null;
            // 12-20 VR 分阶段真实破坏节奏：保留“先裂后塌”的敦厚结构感，同时绝不让高层楼因反复重置门槛而显得打不动
            //   · 第 1 击（≥4 层）：立刻打出明显 3D 凹陷破口与碎玻璃崩落（累积 dmg），第 2 击起每击实质打塌 4–5 层且不再每次重新清零受阻
            float crackNeed = VrLevels.On ? (b.h >= 8 ? 2.4f : b.h >= 4 ? 1.5f : 0f) : (down > speed * 0.7f ? 0f : (b.h >= 3 ? 1.4f : 0f));
            if ((b.kind == BuildingKind.House || b.hqShield) && crackNeed > 0f && b.dmg < crackNeed)
            {
                b.dmg += 1.65f; b.hitCd = 0.20f; idle = 0; AddHeat(Cfg.HeatMod * 0.55f); Gain("mod", 1);
                Emit(new Ev { type = "chip", id = b.id, pos = p, dir = dir, n = b.dmg >= crackNeed * 0.6f ? 6 : 4 });
                return true;
            }
            // 保留已震松结构状态（不再每次扣层都清零成完好楼），连续猛攻流畅逐段折断
            b.dmg = VrLevels.On ? Mathf.Max(b.dmg, crackNeed) : 0;
            // 竖直往下拍：砸碎手所在那层及以上（VR 大楼每次稳步砸掉 4–5 层）；横着打：上半截朝手的方向倒下
            if (down > speed * 0.7f)
            {
                int cut = Mathf.Max(0, Mathf.Min(k, b.h - 1 - Mathf.FloorToInt(Mathf.Max(0, speed - 0.5f) * 2.2f)));
                if (VrLevels.On && b.h >= 6) cut = Mathf.Max(cut, b.h - (b.h >= 10 ? 5 : 4));
                return ToppleAt(b, cut, null, "smash");
            }
            if (VrLevels.On && b.h >= 6) k = Mathf.Max(k, b.h - (b.h >= 10 ? 5 : 4));
            return ToppleAt(b, k, dir, "smash");
        }

        /// <summary>扔出去的东西撞楼（11-11 用户：扔一辆警车，那么大的楼直接塌了，很假）：按撞击能量算伤害层数（车 ≈ 1~3 层，整栋楼块按层数算重量）。
        /// 撞在楼顶附近（伤害够得到楼顶）：从撞击处往上塌；撞在高楼中间：只崩出碎块（不改楼高），楼累计伤害，
        /// 累计到楼高的 45% 才从撞击处往上整截倒（像结构被打断）；矮楼（≤3 层）照常被砸塌</summary>
        void ImpactBuilding(Building b, Flying f)
        {
            if (HasShield(b)) { Emit(new Ev { type = "shield_hit", id = b.id, pos = f.pos, cause = b.hqShield ? "hq_shield" : "thrown" }); return; }
            float mass = f.kind == "chunk" && f.chunk != null ? Mathf.Max(1, f.chunk.mods) * 0.8f : f.kind == "shell" ? 0.6f : 1f;
            float v = f.vel.magnitude, energy = mass * v * v;
            int dmg = Mathf.Clamp(Mathf.RoundToInt(energy * 0.45f), 1, 14);
            int k = b.StoreyAt(Mathf.Max(0, f.pos.y - b.Base.y));
            var flat = new Vector3(f.vel.x, 0, f.vel.z); Vector3? dir = flat.sqrMagnitude > 1e-6f ? flat.normalized : null;
            b.dmg += dmg;
            if (b.h <= 3 || k >= b.h - dmg || b.dmg >= Mathf.Max(3, b.maxH * 0.45f))
            {
                b.dmg = 0;
                ToppleAt(b, Mathf.Clamp(k, 0, b.h - 1), b.h - k >= 2 ? dir : null, "thrown");
            }
            else
            {
                Gain("mod", 1);
                Emit(new Ev { type = "chip", id = b.id, pos = f.pos, dir = dir, n = dmg });
            }
        }

        public void Ignite(Building b)
        {
            if (b == null || b.h <= 0 || b.fire > 0 || HasShield(b)) return;
            if (b.kind == BuildingKind.Station) return;   // 电站不着火（不然电站一炸点着邻楼，重启后又被邻楼的火烧掉，玩家看不懂它是怎么没的）
            b.fire = 0.001f; b.burn = 0;
            Emit(new Ev { type = "ignite", id = b.id });
        }

        /// <summary>爆炸：点燃、震塌顶层、波及载具和玩家</summary>
        public void Blast(Vector3 p, float r, float dmg, string cause, int spare = -1)
        {
            float rp = r; r *= S;   // 波及楼和地面单位的半径跟城市比例走；伤到玩家的半径不变
            Emit(new Ev { type = "blast", pos = p, r = r, cause = cause });
            foreach (var b in city.buildings)
            {
                if (b.h <= 0) continue;
                float d = Vector3.Distance(p, b.Base) - b.Foot / 2, dTop = Vector3.Distance(p, TopOf(b));
                if (Mathf.Min(d, dTop) > r) continue;
                if (rng.Chance(0.75f)) Ignite(b);
                if (dTop < r * 0.7f && b.kind != BuildingKind.Tower) ToppleAt(b, b.h - 1, null, "blast");
            }
            for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) if (enemies[ei] is Enemy e)
            {
                if (e.dead || e.state != EState.Move || e.type == "mech" || e.id == spare) continue;
                if (Vector3.Distance(e.pos, p) < r + Enemies.R(e)) Enemies.Kill(this, e, "blast");
            }
            if (dmg > 0 && Vector3.Distance(p, headPos) < rp + Cfg.HeadR) Hurt(dmg, p, cause);
            if (cause != "shot") AreaHit?.Invoke(p, r * 0.7f, 1, 1, null);   // 12-17 爆炸（塔倒的冲击、电站爆）也伤场景件；追兵的炮弹不算
        }

        void StationDown(Building s)
        {
            // 自动重启：它的塔还立着的话，restart 秒后原地重建
            s.restart = level.restart > 0 && city.byId.TryGetValue(s.towerId, out var tw0) && tw0.h > 0 ? level.restart : -1;
            if (!s.online && s.backup) { Emit(new Ev { type = "station_off", id = s.id }); return; }
            s.online = false; s.repair = 0;
            Emit(new Ev { type = "station_off", id = s.id, tower = s.towerId });
            Blast(s.Base, 0.08f, 0, "station");
            if (level.repair && !s.backup) Later(2.5f, () => { if (!s.online && result == null) Enemies.Spawn(this, "repair", s.zone, s.id); });
        }

        /// <summary>教学兜底：把一栋拆掉的楼重新长出来（玩家提前把这一步要用的楼拆光了，不能卡关）</summary>
        public void Regrow(Building b)
        {
            b.h = b.maxH; b.fire = 0; b.burn = 0; b.hitCd = 0.6f;
            Emit(new Ev { type = "regrow", id = b.id, pos = b.Base });
        }

        public void RepairStation(Building s, Enemy e)
        {
            s.h = 1; s.online = true; s.repair = 0; s.fire = 0; s.armor = Mathf.Max(1, level.armor); s.restart = -1;
            e.dead = true; e.state = EState.Dead;
            Emit(new Ev { type = "station_on", id = s.id, tower = s.towerId, cause = "repair", car = e.id });
        }

        void TickPower(float dt)
        {
            // 电站自动重启
            foreach (var s in city.stations)
            {
                if (s.h > 0 || s.restart < 0) continue;
                if (!city.byId.TryGetValue(s.towerId, out var tw) || tw.h <= 0) { s.restart = -1; continue; }   // 塔没了：不用再供电
                if (s.restart > 2.5f && s.restart - dt <= 2.5f) Emit(new Ev { type = "station_prep", id = s.id, pos = s.Base });   // 还剩 2.5 秒：先把废墟清掉、搭脚手架
                s.restart -= dt;
                if (s.restart > 0) continue;
                s.restart = -1; s.h = 1; s.online = !s.backup; s.repair = 0; s.fire = 0; s.burn = 0; s.armor = Mathf.Max(1, level.armor); s.hitCd = 0.8f;
                Emit(new Ev { type = "station_on", id = s.id, tower = s.towerId, cause = "restart", pos = s.Base });
            }
            foreach (var t in city.towers)
            {
                bool was = t.shielded;
                t.shielded = IsShielded(t);
                if (was && !t.shielded && t.h > 0) Emit(new Ev { type = "shield_down", id = t.id });
                if (!was && t.shielded) Emit(new Ev { type = "shield_up", id = t.id });
                if (t.backupId < 0 || !city.byId.TryGetValue(t.backupId, out var bk) || bk.h <= 0 || bk.online || t.h <= 0) continue;
                bool mainsDown = true; foreach (var id in t.powerIds) if (city.byId[id].online) { mainsDown = false; break; }
                bk.countdown = mainsDown ? bk.countdown + dt : 0;
                if (bk.countdown >= Cfg.BackupDelay) { bk.online = true; Emit(new Ev { type = "station_on", id = bk.id, tower = t.id, cause = "backup" }); }
            }
        }

        void TickFire(float dt)
        {
            float slow = rain ? 0.6f : 1;
            foreach (var b in city.buildings)
            {
                if (b.h <= 0 || b.fire <= 0) continue;
                b.fire += dt; b.burn += dt * slow;
                if (b.burn >= Cfg.FireWeakenT) { b.burn = 0; ToppleAt(b, b.h - 1, null, "fire"); }
                if (b.fire > Cfg.FireSpreadT)
                    { var nb = Neighbors(b); for (int ni = 0; ni < nb.Count; ni++) if (nb[ni].fire <= 0 && rng.Chance(Cfg.FireSpreadRate * slow * dt)) Ignite(nb[ni]); }
            }
        }

        // ═══════════ 收益 / 通缉 / 受伤 ═══════════
        public void Gain(string kind, int n = 1)
        {
            // 11-14 用户：大招释放期间不涨怒气（原来光束扫倒的楼照样涨怒气，一发放完马上又满，可以连着放）
            // （放完以后再留 1.5 秒：被光束轰倒的楼还在倒、还在砸后面的楼，这些连锁也不算）
            float mult = breathing > 0 || time < noRageUntil ? 0 : chain >= 3 ? Cfg.RageChainMult : 1;
            if (kind == "mod")
            {
                float fn = VrLevels.On ? n * 0.55f : n;   // 12-17 VR 楼平均加高约 1.8 倍：拆一层折算 0.55，怒气和通缉的涨速保持原来的节奏
                rage += Cfg.RagePerMod * fn * mult; AddHeat(Cfg.HeatMod * fn);
            }
            else { rage += Cfg.RagePerVehicle * mult; AddHeat(Cfg.HeatVehicle); kills++; Heal(Cfg.HealVehicle); }
            rage = Mathf.Min(Cfg.RageMax, rage);
            if (rage >= Cfg.RageMax && !rageTold) { rageTold = true; Emit(new Ev { type = "rage_full" }); } else if (rage < Cfg.RageMax) rageTold = false;
            idle = 0;
        }

        /// <summary>直接加怒气（小目标奖励用）：不涨通缉；满了照常发 rage_full</summary>
        /// <summary>12-09 认出即反馈：同一只手同一种手势 0.4 秒内只报一次</summary>
        readonly Dictionary<string, float> recogAt = new();
        void Recog(string side, string kind, Vector3 at)
        {
            var key = side + kind;
            if (time - recogAt.GetValueOrDefault(key, -9) < 0.4f) return;
            recogAt[key] = time;
            Emit(new Ev { type = "recog", cause = side, kind = kind, pos = at });
        }
        public void AddRage(float n)
        {
            if (result != null) return;
            // 12-18 5-1 霓虹穹顶玩法作用：穹顶存在时压制怒气聚集（每拆 1 座封印塔解除 1/4 压制，全破立即解放）
            if (VrLevels.On && VrDome.ActiveSlices > 0 && n > 0 && n < Cfg.RageMax * 0.12f)
                n *= Mathf.Lerp(1f, 0.52f, VrDome.ActiveSlices * 0.25f);
            rage = Mathf.Min(Cfg.RageMax, rage + n);
            if (rage >= Cfg.RageMax && !rageTold) { rageTold = true; Emit(new Ev { type = "rage_full" }); }
        }

        public void Heal(float n)
        {
            if (result != null || hp >= Cfg.HpMax) return;
            hp = Mathf.Min(Cfg.HpMax, hp + n);
            Emit(new Ev { type = "heal", n = n });
        }

        public void AddHeat(float h)
        {
            if (winT >= 0) return;   // 胜利过程中不再涨通缉
            heat += h;
            int s = stars, cap = level.maxStars;
            while (s < cap && heat >= Cfg.HeatStars[s + 1]) s++;
            if (s > stars) { stars = s; Emit(new Ev { type = "star_up", stars = s }); spawnCd = Mathf.Min(spawnCd, 0.8f); }
        }

        public void Hurt(float dmg, Vector3? from, string cause)
        {
            if (result != null || winT >= 0) return;
            // 教学关：伤害打四折，体力不会低于 30（能感觉到疼，但不会输）
            if (tut != null) { dmg *= 0.4f; hp = Mathf.Max(30, hp - dmg); Emit(new Ev { type = "hurt", dmg = dmg, pos = from, cause = cause }); return; }
            dmg *= level.dmg;
            hp = Mathf.Max(0, hp - dmg);
            Emit(new Ev { type = "hurt", dmg = dmg, pos = from, cause = cause });
            if (hp <= 0) End("hp");
        }

        public bool HitsPlayer(Vector3 p, float extra = 0)
        {
            if (Vector3.Distance(p, headPos) < Cfg.HeadR + extra) return true;
            var top = headPos - new Vector3(0, 0.2f, 0); var bot = headPos - new Vector3(0, 0.2f + Cfg.TorsoLen, 0);
            return DistToSeg(p, top, bot) < Cfg.TorsoR + extra;
        }

        // ═══════════ 追兵 ═══════════
        void TickSpawn(float dt)
        {
            if (lullT > 0)
            {
                lullT -= dt;
                if (!lullWarned && lullT <= 1.6f) { lullWarned = true; if (lullCounter) Emit(new Ev { type = "counter_warn", stars = stars }); }
                if (lullT <= 0 && lullCounter && result == null && winT < 0)
                {
                    lullCounter = false;
                    if (stars < level.maxStars && stars + 1 < Cfg.HeatStars.Length) AddHeat(Mathf.Max(0, Cfg.HeatStars[stars + 1] - heat));   // 喘息期间星级可能已经涨满
                    spawnCd = 0;
                    Emit(new Ev { type = "counter", stars = stars });
                }
                return;
            }
            if (mechN < level.mechs && stars >= Mathf.Min(5, level.mechStars + mechN) && time - mechAt > 12 && winT < 0) { mechN++; mechAt = time; Enemies.Spawn(this, "mech"); }
            if (tut != null || winT >= 0) return;
            spawnCd -= dt;
            if (spawnCd > 0 || stars <= 0) return;
            spawnCd = Enemies.SpawnInterval(stars);
            int alive = enemies.Count(e => !e.dead && e.type != "repair" && e.type != "drone" && e.type != "mech");
            if (alive >= Enemies.MaxAlive(stars)) return;
            var type = Weighted(Enemies.PoolFor(stars));
            if (type == "sam" && enemies.Count(e => !e.dead && e.type == "sam") >= 2) type = "tank";
            if (type == "boat" && !city.zones.Any(z => z.harbor)) type = "police";
            Enemies.Spawn(this, type);
        }

        string Weighted((string, float)[] opts)
        {
            float sum = opts.Sum(o => o.Item2), r = rng.Next() * sum;
            foreach (var (k, w) in opts) { r -= w; if (r <= 0) return k; }
            return opts[^1].Item1;
        }

        /// <summary>机甲被击毁：先失控、跪下（表现层演 MechDie 秒），大爆炸放在最后</summary>
        public void KillMech(Enemy e, string cause)
        {
            var at = e.pos; Enemies.Kill(this, e, cause);
            Later(Enemies.MechDie, () => Blast(at + Vector3.up * 0.04f, 0.14f, 0, "mech"));
        }
        /// <summary>拍 / 撞追兵；返回是否打中</summary>
        public bool HitEnemy(Enemy e, Vector3 vel, string cause)
        {
            if (e == null || e.dead || e.state != EState.Move) return false;
            var T = Enemies.Types[e.type];
            if (e.type == "mech")
            {
                if (e.dropT > 0 || e.air || e.hop > 0) return false;
                idle = 0;
                var flat = new Vector3(vel.x, 0, vel.z);
                // 12-19 机甲拆招博弈：正面架盾硬顶单手轻拍，需用扔物 / 双手砸地 / 拎楼重扫 / 蓄能导弹破防出大破绽
                bool breaksGuard = cause == "thrown" || cause == "quake" || cause == "weapon_sweep" || cause == "super_missile" || cause == "breath";
                if (e.guard > 0 && !breaksGuard) { e.knock = flat * 0.6f; Emit(new Ev { type = "mech_block", id = e.id, pos = e.pos }); return false; }
                if (e.guard > 0 && breaksGuard) { e.guard = 0; e.stagger = Mathf.Max(e.stagger, 2.8f); Emit(new Ev { type = "mech_stagger", id = e.id, pos = e.pos }); }
                e.hp -= (cause == "thrown" || cause == "quake") ? 1 : 2;
                if (cause == "thrown") { e.stagger = Mathf.Max(e.stagger, 2.5f); Emit(new Ev { type = "mech_stagger", id = e.id, pos = e.pos }); }
                Emit(new Ev { type = "mech_hurt", id = e.id, pos = e.pos, hp = e.hp });
                if (e.hp <= 0) KillMech(e, cause);
                return true;
            }
            e.hp -= 1;
            if (e.hp > 0) { Emit(new Ev { type = "enemy_hurt", id = e.id }); return true; }
            if (T.fly && cause == "swat")
            {
                // 被拍飞的飞机会砸进城里
                Enemies.Kill(this, e, cause);
                flying.Add(new Flying { kind = "wreck", etype = e.type, pos = e.pos, vel = vel * 0.8f, spin = new Vector3(rng.Range(-9, 9), rng.Range(-9, 9), rng.Range(-9, 9)), refId = e.id });
                return true;
            }
            Enemies.Kill(this, e, cause);
            return true;
        }

        // ═══════════ 抓 / 扔 / 拔楼 ═══════════
        public bool GrabEnemy(string holder, Enemy e)
        {
            if (held.ContainsKey(holder) || e.dead || e.state != EState.Move) return false;
            if (e.type == "mech") { if (e.dropT > 0 || e.landT < Enemies.MechRise || e.air || e.hop > 0) return false; e.heldT = 0; e.charging = false; e.hopPending = false; }   // 机甲：落地站稳以后才抓得住（见 Enemies.TickMechHeld）
            e.state = EState.Held;
            held[holder] = new Held { kind = "enemy", enemy = e, etype = e.type };
            Emit(new Ev { type = "grab", id = e.id });
            return true;
        }

        public bool Uproot(string holder, Building b)
        {
            if (held.ContainsKey(holder)) return false;
            if (b.h <= 0 || HasShield(b)) { if (HasShield(b)) Emit(new Ev { type = "shield_hit", id = b.id, cause = b.hqShield ? "hq_shield" : "uproot" }); return false; }
            var chunk = new Slab { mods = b.h, modH = b.h > 0 ? b.TopH(b.h) / b.h : b.modH, foot = b.Foot, fw = b.fw, fd = b.fd, style = b.style, seed = b.seed, from = b.id };
            ToppleAt(b, 0, null, "uproot");
            held[holder] = new Held { kind = "chunk", chunk = chunk };
            Emit(new Ev { type = "uproot", id = b.id, mods = chunk.mods });
            return true;
        }

        // ═══════════ 回血球（11-12 用户：要有回血的办法 —— 拆楼会掉出生命球，抓一下回血）═══════════
        // 普通楼被彻底拆平时有机会掉一个（血越少越容易掉；血低于四成、场上没有球时必掉一个），在废墟上方浮 10 秒；
        // 手捏 / 握住它，或者手掌直接碰到，就回 15 点血。场上最多 2 个，两次掉落至少隔 5 秒
        public class Orb { public int id; public Vector3 pos; public float age, life = 10, heal = 15; }
        public readonly List<Orb> orbs = new(); float orbCd; int orbSeq; bool tutOrb;
        void MaybeOrb(Building b, string cause)
        {
            // 封印塔倒下本身就回血，不掉球；电站被毁也会掉（11-12 模拟：只靠拆普通楼回血的话，越拆通缉越高、追兵越多，反而更糟）
            if (b.kind == BuildingKind.Tower || cause == "uproot") return;
            MaybeOrbAt(b.Base + Vector3.up * 0.075f, 0.1f);
        }
        /// <summary>在 pos 掉一个回血球：平时按概率（baseP + 0.4 × 缺血比例）；血低于四成、场上没有球时必掉</summary>
        public void MaybeOrbAt(Vector3 pos, float baseP)
        {
            if (result != null || orbs.Count >= 2 || orbCd > time) return;
            float k = 1 - hp / Cfg.HpMax;
            bool must = hp < Cfg.HpMax * 0.4f && orbs.Count == 0;
            if (tut != null && !tutOrb && hp < Cfg.HpMax - 4) { must = true; tutOrb = true; }   // 玩法关：第一次掉血以后，下一栋拆平的楼必掉一个（教回血）
            if (!must && rng.Next() > baseP + 0.4f * k) return;
            orbCd = time + 5;
            var o = new Orb { id = ++orbSeq, pos = pos };
            orbs.Add(o); Emit(new Ev { type = "orb", id = o.id, pos = o.pos });
        }
        void TickOrbs(float dt, List<HandIn> live)
        {
            for (int i = orbs.Count - 1; i >= 0; i--)
            {
                var o = orbs[i]; o.age += dt;
                if (o.age > o.life) { orbs.RemoveAt(i); Emit(new Ev { type = "orb_gone", id = o.id, pos = o.pos }); continue; }
                if (o.age < 0.35f) continue;   // 刚冒出来：先让玩家看见
                foreach (var h in live)
                {
                    bool closed = h.pinch || h.grip;
                    if (!(closed && Vector3.Distance(h.pos, o.pos) < 0.075f) && Vector3.Distance(h.palm, o.pos) > 0.045f && !NearHand(h, o.pos, 0.03f)) continue;
                    float before = hp; Heal(o.heal);
                    orbs.RemoveAt(i); Emit(new Ev { type = "orb_take", id = o.id, pos = o.pos, n = hp - before });
                    break;
                }
            }
        }

        /// <summary>12-19 双手生撕高楼时的旧/左/右楼块映射，供表现层无损拆分子层网格</summary>
        public (Slab oldSlab, Slab leftSlab, Slab rightSlab) LastSplit;
        readonly Dictionary<string, float> pinchStart = new();
        /// <summary>捏住飞来的导弹 / 炮弹（算挡下了一发），赋予蓄能标记，松手反砸爆伤翻倍</summary>
        public bool GrabProjectile(string holder, Vector3 at)
        {
            if (held.ContainsKey(holder)) return false;
            var p = projectiles.FirstOrDefault(q => q.heldBy == null && q.kind != "bullet" && Vector3.Distance(q.pos, at) < Cfg.GrabR * 1.35f);
            if (p == null) return false;
            p.heldBy = holder; p.pos = at; p.superCharged = true;
            held[holder] = new Held { kind = "missile", proj = p, pos = at, hasPos = true };
            Emit(new Ev { type = "parry", pos = at, kind = p.kind, cause = "catch" });
            Emit(new Ev { type = "grab", id = -1, pos = at, kind = "missile" });
            return true;
        }

        /// <summary>12-19 手持重物（大楼/集装箱/敌车）快速横扫：直接当巨型武器抽翻沿途建筑、敌军载具与街景</summary>
        void SwingHeldWeapon(string holder, Held hd, Vector3 pos, Vector3 vel)
        {
            if (hd.sweepCd > time) return;
            float r = hd.kind == "chunk" ? 0.13f * S : (hd.kind == "enemy" && hd.etype == "mech" ? 0.11f * S : 0.082f * S);
            int hits = 0;
            Vector3 hitPos = pos;
            // 1) 横扫沿途大楼（跳过自身来源与带盾目标）
            foreach (var b in city.buildings)
            {
                if (b.h <= 0 || b.hitCd > 0 || (hd.chunk != null && b.id == hd.chunk.from)) continue;
                if (!InsideBuilding(b, pos, r)) continue;
                if (HasShield(b))
                {
                    if (b.bounceCd < time)
                    {
                        b.bounceCd = time + 0.55f;
                        Emit(new Ev { type = "shield_hit", id = b.id, pos = pos, cause = b.hqShield ? "hq_shield" : "shield" });
                    }
                    continue;
                }
                if (SmashBuilding(b, pos, vel * 1.25f)) { hits++; hitPos = b.Base + Vector3.up * Mathf.Clamp(pos.y - b.Base.y, 0.02f, b.TopH(b.h)); }
            }
            // 2) 横扫沿途敌军（含机甲破防重创）
            for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) if (enemies[ei] is Enemy e)
            {
                if (e.dead || e.state != EState.Move || (hd.enemy != null && e.id == hd.enemy.id) || e.hitCd > time) continue;
                if (Vector3.Distance(e.pos, pos) < Enemies.R(e) + r)
                {
                    e.hitCd = time + 0.28f;
                    if (e.type == "mech") { e.guard = 0; e.stagger = Mathf.Max(e.stagger, 1.4f); }
                    HitEnemy(e, vel * 1.35f, "weapon_sweep");
                    hits++; hitPos = e.pos;
                }
            }
            // 3) 顺手扫飞街道车辆/集装箱
            if (AreaHit != null && hd.kind == "chunk") AreaHit(pos, r * 1.1f, 2, 0, null);
            if (hits > 0)
            {
                hd.sweepCd = time + 0.18f;
                idle = 0;
                Emit(new Ev { type = "weapon_sweep", pos = hitPos, dir = vel.normalized, n = hits, kind = hd.kind });
            }
        }

        /// <summary>12-19 双手生撕高楼变双持：把双手合抱的 >=2 层大楼沿中腰扯断，左手右手各拎半截继续抡砸</summary>
        bool TryTearHeldBuilding(Held hb, HandIn L, HandIn R)
        {
            var old = hb.chunk;
            if (old == null || old.mods < 2) return false;
            int nL = old.mods / 2, nR = old.mods - nL;
            var cL = new Slab { mods = nL, from = old.from, modH = old.modH, foot = old.foot, fw = old.fw, fd = old.fd, style = old.style, seed = old.seed };
            var cR = new Slab { mods = nR, from = old.from, modH = old.modH, foot = old.foot, fw = old.fw, fd = old.fd, style = old.style, seed = old.seed + 7 };
            held.Remove("both");
            held["left"] = new Held { kind = "chunk", chunk = cL, pos = L.pos, hasPos = true, grabY = cL.modH * nL * 0.5f };
            held["right"] = new Held { kind = "chunk", chunk = cR, pos = R.pos, hasPos = true, grabY = cR.modH * nR * 0.5f };
            LastSplit = (old, cL, cR);
            idle = 0; AddRage(Cfg.RagePerVehicle * 1.5f);
            Emit(new Ev { type = "tear_split", id = old.from, pos = (L.palm + R.palm) * 0.5f, n = nL });
            return true;
        }

        public void HoldAt(string holder, Vector3 pos)
        {
            if (!held.TryGetValue(holder, out var h)) return;
            h.pos = pos; h.hasPos = true;
            if (h.kind == "enemy") h.enemy.pos = pos;
            if (h.kind == "missile") h.proj.pos = pos;
        }

        /// <summary>松手：快 = 扔（眼睛看哪就往哪扔），慢 = 放下</summary>
        public void Release(string holder, Vector3 vel, Vector3? aimPoint)
        {
            if (!held.TryGetValue(holder, out var h)) return;
            held.Remove(holder);
            if (holder == "both") { wrapBlock["left"] = wrapBlock["right"] = time + 0.8f; hugBlock = time + 0.8f; } else wrapBlock[holder] = time + 0.8f;
            var pos = h.hasPos ? h.pos : h.kind == "enemy" ? h.enemy.pos : headPos;
            var v = vel;
            bool thrown = vel.magnitude > Cfg.ThrowMin;
            if (thrown)
            {
                if (aimPoint.HasValue) v = Ballistic(pos, aimPoint.Value, vel.magnitude);
                else if (FindThrowAssist(pos, vel, out var autoTgt))
                {
                    // 12-18 温和隐形暗助瞄：12° 锥角内朝电站/封印塔/机甲/敌群做 55% 弹道微调，不抢控不画准星
                    var bv = Ballistic(pos, autoTgt, vel.magnitude);
                    v = Vector3.Lerp(vel, bv, 0.55f);
                }
            }
            if (h.kind == "missile") { bool sc = h.proj != null && h.proj.superCharged; projectiles.Remove(h.proj); flying.Add(new Flying { kind = "shell", pos = pos, vel = v * (sc ? 1.38f : 1.2f), thrown = true, superCharged = sc }); Emit(new Ev { type = "throw", id = -1, cause = sc ? "super_missile" : null }); return; }
            if (h.kind == "enemy" && h.enemy.type == "mech")
            {
                // 机甲不会被一下扔死：它自己飞出去 / 掉下去，落地掉血（见 Enemies.TickMech 的 air 段）
                var m = h.enemy; m.state = EState.Move; m.air = true; m.airThrown = thrown; m.airHit = false; m.heldT = 0; m.pos = pos;
                m.vel = thrown ? v : new Vector3(vel.x, Mathf.Min(0, vel.y), vel.z) * 0.5f;
                Emit(new Ev { type = thrown ? "throw" : "drop", id = m.id });
                return;
            }
            if (h.kind == "enemy") { h.enemy.state = EState.Dead; h.enemy.dead = true; Emit(new Ev { type = thrown ? "throw" : "drop", id = h.enemy.id }); }
            if (h.kind == "prop") Emit(new Ev { type = thrown ? "throw" : "drop", id = -1 });
            flying.Add(new Flying { kind = h.kind == "chunk" ? "chunk" : "vehicle", etype = h.etype, chunk = h.chunk, prop = h.prop, pos = pos, vel = v, spin = new Vector3(rng.Range(-6, 6), rng.Range(-6, 6), rng.Range(-6, 6)), refId = h.kind == "enemy" ? h.enemy.id : -1, thrown = thrown });
        }

        /// <summary>12-18 投掷温和暗助瞄：在抛出方向 12° 锥角内优先捕捉电站 / 封印塔 / 机甲 / 敌军</summary>
        bool FindThrowAssist(Vector3 pos, Vector3 vel, out Vector3 target)
        {
            Vector3 bestP = default;
            var dir = vel.normalized;
            float bestScore = -1f;
            void Try(Vector3 p, float weight)
            {
                var d = p - pos; float dist = d.magnitude;
                if (dist < 0.32f || dist > 4.8f) return;
                float cos = Vector3.Dot(d / dist, dir);
                if (cos < 0.978f) return; // 约 12° 锥角
                float sc = cos * weight - dist * 0.015f;
                if (sc > bestScore) { bestScore = sc; bestP = p; }
            }
            foreach (var b in city.buildings)
            {
                if (b.h <= 0) continue;
                if (b.kind == BuildingKind.Station) Try(b.Base + Vector3.up * (b.TopH(b.h) * 0.55f), 1.35f);
                else if (b.kind == BuildingKind.Tower && !HasShield(b)) Try(b.Base + Vector3.up * (b.TopH(b.h) * 0.5f), 1.25f);
            }
            foreach (var e in enemies)
            {
                if (e.dead || e.state != EState.Move) continue;
                Try(e.pos + Vector3.up * 0.03f, e.type == "mech" ? 1.40f : 1.05f);
            }
            target = bestP;
            return bestScore > 0f;
        }

        void TickFlying(float dt)
        {
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var f = flying[i];
                f.age += dt; f.vel += G * dt;
                var prev = f.pos; f.pos += f.vel * dt;
                // 12-14 撞上 VR 屏障：往外的速度吃掉、只留一点回弹，贴着屏障的速度大减 → 顺着屏障滑到地面（“落在边界上”），砸地照常爆炸
                if (barrier != null && barrier.Cross(prev, f.pos, out var wp))
                {
                    var wn = barrier.Normal(wp); float vn = Vector3.Dot(f.vel, wn);
                    if (vn > 0) f.vel = (f.vel - wn * vn) * 0.3f - wn * vn * 0.12f;
                    f.pos = wp - wn * 0.015f; f.spin *= 0.5f;
                    Emit(new Ev { type = "barrier", pos = wp, dir = wn, n = Mathf.Max(vn, 0), kind = f.kind });
                }
                float r = f.kind == "chunk" ? 0.04f : 0.025f;
                Building hb = null; Enemy he = null; bool ground = false;
                foreach (var b in city.buildings) { if (b.h <= 0 || (f.chunk != null && b.id == f.chunk.from)) continue; if (InsideBuilding(b, f.pos, 0.01f)) { hb = b; break; } }
                if (hb == null) foreach (var e in enemies) { if (e.dead || e.state != EState.Move || e.id == f.refId) continue; if (Vector3.Distance(e.pos, f.pos) < Enemies.R(e) + r) { he = e; break; } }
                if (hb == null && he == null)
                    foreach (var z in city.zones)
                    {
                        float d0 = prev.y - z.origin.y, d1 = f.pos.y - z.origin.y;
                        if (d0 >= 0 && d1 < 0) { var dd = f.pos - z.origin; float a = Vector3.Dot(dd, z.u), bb = Vector3.Dot(dd, z.v); if (a >= 0 && a <= z.w && bb >= 0 && bb <= z.h) { ground = true; break; } }
                    }
                if (hb == null && he == null && !ground && f.pos.y < 0) ground = true;
                if (hb == null && he == null && !ground) { if (f.age > 5) flying.RemoveAt(i); continue; }
                flying.RemoveAt(i);
                bool heliCrash = f.kind == "wreck" && hb != null;
                float power = f.kind == "chunk" ? 1.6f : (f.superCharged ? 1.85f : (heliCrash ? 1.75f : 1f));
                if (hb != null)
                {
                    ImpactBuilding(hb, f);
                    // 徒手蓄能导弹或拍飞直升机撞楼：触发二次剧烈爆燃拆楼并奖大量怒气
                    if ((f.superCharged || heliCrash) && hb.h > 0 && !HasShield(hb)) ImpactBuilding(hb, f);
                    if (heliCrash) AddRage(Cfg.RagePerVehicle * 2.0f);
                }
                if (he != null)
                {
                    HitEnemy(he, f.vel, f.superCharged ? "super_missile" : "thrown");
                    if (f.superCharged && !he.dead && he.type == "mech") { he.guard = 0; HitEnemy(he, f.vel, "super_missile"); }
                }
                if (f.thrown || heliCrash || f.kind != "vehicle" || f.vel.magnitude > 1) Blast(f.pos, (f.kind == "shell" ? (f.superCharged ? 0.095f : 0.06f) : (heliCrash ? 0.11f : Cfg.BlastVehicle)) * power, 0, f.superCharged ? "super_impact" : (heliCrash ? "heli_crash" : "impact"));
                Emit(new Ev { type = "impact", pos = f.pos, kind = f.kind, n = power, cause = f.superCharged ? "super_missile" : (heliCrash ? "heli_crash" : null) });
            }
        }

        // ═══════════ 吐息 ═══════════
        public bool CanBreath => rage >= Cfg.RageMax && breathing <= 0;

        /// <summary>能量波手势（11-11 用户：光波要从两只手中间发出去，位置要对）：
        /// 两只手都张开、没在捏，掌心离得近，伸在身前（离头 22cm 以上）。蓄力 0.45 秒发射；怒气不满只聚到三成就散。
        /// 起点 = 两掌心的中点，沿发射方向往前 4cm（刚好在手前面，不被手挡住）。
        /// 方向只看手，不再从头连过来 —— 原来掌心相对时方向 = “头 → 两手中间”，光束正好和视线重合，看上去像从脸上喷出去的。
        /// 眼睛辅助瞄准：视线落点在手的朝向 40° 以内（已经瞄上的放宽到 55°）时，光束从手里射向眼睛看的地方，手抖不影响准头。
        /// 发射以后只要两只手还在一起（掌心 27cm 以内）就一直跟手，不再要求手指张开 —— 原来发射中手指一蜷 / 追踪一抖就断，光束留在原地和手脱节</summary>
        void TickWave(float dt, List<HandIn> live, Vector3? aim)
        {
            HandIn L = Side(live, "left"), R = Side(live, "right");
            bool firing = breathing > 0, pose = false;
            if (L != null && R != null)
            {
                float gap = Vector3.Distance(L.palm, R.palm);
                // 起手收紧（真机：抱拳、两手靠近楼时误触发）：两手都张开、没捏没握、不在楼群里、手基本不动
                bool shape = firing ? gap < Cfg.WaveGap * 1.8f
                    : (!L.pinch && !R.pinch && !L.grip && !R.grip && L.open && R.open && gap < Cfg.WaveGap && held.Count == 0
                       && L.vel.magnitude < 0.6f && R.vel.magnitude < 0.6f && !AnyBuildingAt((L.palm + R.palm) * 0.5f, 0.05f));
                var mid = (L.palm + R.palm) * 0.5f;
                var hd = WaveHandDir(L, R, mid);
                // 朝前（不朝自己）、手伸在身前
                if (shape && Vector3.Distance(mid, headPos) > Cfg.WaveReach && Vector3.Dot(hd, mid - headPos) > 0)
                {
                    pose = true;
                    var dir = hd; bool assist = false;
                    // 11-12 用户：大招要能跟着手的移动扫 —— 发射以后方向只看手（原来视线一直在辅助瞄准：眼睛不动，手怎么转光束都不动）。
                    // 做法：发射那一刻记下“手的朝向 → 实际光束方向”的偏差（蓄力时眼睛帮忙对准的那一点），之后手转多少、光束就跟着转多少
                    // 11-12 用户真机：光束位置跟手，但方向总是朝下 —— 因为蓄力时“眼睛辅助瞄准”把方向拉到视线落点（玩家低头看着城市），
                    // 发射后又把这个朝下的偏差一直带着。现在不要任何视线辅助：光束只沿两只手指的方向出去，手往哪转就往哪扫
                    if (Cfg.WaveAssist > 0 && !firing && aim.HasValue)
                    {
                        var to = aim.Value - mid;
                        if (to.sqrMagnitude > 0.01f && Vector3.Angle(to, hd) < (waveAssist ? Cfg.WaveAssist + 15 : Cfg.WaveAssist)) { dir = to.normalized; assist = true; }
                    }
                    waveAssist = assist; waveHd = hd;
                    waveMid = waveDir.sqrMagnitude > 0.5f ? Vector3.Lerp(waveMid, mid, 1 - Mathf.Exp(-dt * 30)) : mid;   // 位置紧跟手，只滤掉追踪抖动
                    waveDir = Vector3.Slerp(waveDir.sqrMagnitude > 0.5f ? waveDir : dir, dir, 1 - Mathf.Exp(-dt * 12)).normalized;   // 方向平滑一点，手抖不晃光束
                }
            }
            if (firing)
            {
                if (pose) { beam = new Ray(waveMid + waveDir * Cfg.WaveMuzzle, waveDir); beamLost = 0; }
                else if ((beamLost += dt) > 0.35f) breathing = Mathf.Min(breathing, 0.001f);   // 手分开了：光束停
                charge = 0; waveWant = false;
                return;
            }
            if (!pose)
            {
                charge = Mathf.Max(0, charge - dt * 3); waveWant = false;
                if (charge <= 0) { waveDir = Vector3.zero; waveAssist = false; }   // 下次摆姿势从新的方向开始，不从上次的方向慢慢转过来
                return;
            }
            if (charge <= 0) Recog("both", "wave", waveMid);   // 认出能量波的姿势
            if (!CanBreath)
            {
                // 怒气不满：能量球只聚到三成就散（给反馈，告诉玩家这个手势是对的）
                charge = Mathf.Min(charge + dt / Cfg.WaveCharge, 0.35f); waveWant = true;
                return;
            }
            waveWant = false;
            charge += dt / Cfg.WaveCharge;
            if (charge >= 1) { beam = new Ray(waveMid + waveDir * Cfg.WaveMuzzle, waveDir); beamLost = 0; StartBreath(); charge = 0; }
        }

        /// <summary>两只手合起来“指”的方向：掌心同向（推掌、上下开合）→ 两个掌心法线的合方向；
        /// 掌心相对（捧着球，法线互相抵消）→ 两只手手指的合方向；中间连续过渡，不会在某个角度突然跳</summary>
        Vector3 WaveHandDir(HandIn L, HandIn R, Vector3 mid)
        {
            var nSum = L.palmN + R.palmN; float a = nSum.magnitude * 0.5f;   // 0 = 掌心正相对，1 = 掌心同向
            var fSum = L.fwd + R.fwd;
            var f = fSum.sqrMagnitude > 0.04f ? fSum.normalized : (mid - headPos).normalized;   // 两手手指正好反着 / 模拟输入没给手指方向：退回“头 → 手”
            float w = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.35f, 0.8f, a));
            var d = (a > 1e-3f ? nSum / (2 * a) : Vector3.zero) * w + f * (1 - w);
            return d.sqrMagnitude > 1e-4f ? d.normalized : f;
        }
        public bool StartBreath()
        {
            if (!CanBreath) return false;
            rage = 0; breathing = Cfg.BreathT; breathCd.Clear();
            AddHeat(Cfg.HeatBreath); idle = 0;
            Emit(new Ev { type = "breath_start" });
            return true;
        }

        void TickBreath(float dt, Ray? g)
        {
            breathing -= dt;
            if (breathing <= 0) { noRageUntil = time + 1.5f; Emit(new Ev { type = "breath_end" }); breathEnd = null; beam = null; return; }
            if (!g.HasValue) return;
            var gz = g.Value;
            keyBuf.Clear(); keyBuf.AddRange(breathCd.Keys); foreach (var k in keyBuf) breathCd[k] -= dt;
            var hit = Raycast(gz, Cfg.BreathRange, false);
            var end = hit.HasValue ? hit.Value.point : gz.GetPoint(Cfg.BreathRange);
            // 12-14 VR：光束穿不出屏障 —— 先碰到屏障就停在屏障上（表现层在那里溅水花、顺着屏障流到地面），后面的楼 / 追兵打不到
            breathWall = false;
            if (barrier != null)
            {
                float lim = hit.HasValue ? hit.Value.t : Cfg.BreathRange;
                float wt = barrier.Ray(gz.origin, gz.direction, lim);
                if (wt >= 0 && gz.GetPoint(wt).y > barrier.ground) { end = gz.GetPoint(wt); hit = null; breathWall = true; breathWallN = barrier.Normal(end); }
                else if (!hit.HasValue && gz.direction.y < -1e-3f) { float tg = (barrier.ground - gz.origin.y) / gz.direction.y; if (tg > 0 && tg < lim) end = gz.GetPoint(tg); }   // 打进水里（2-1 港湾）：停在水面，不钻到水下
            }
            breathEnd = end;
            for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) if (enemies[ei] is Enemy e)
            {
                if (e.dead || e.state != EState.Move) continue;
                if (DistToSeg(e.pos, gz.origin, end) < Enemies.R(e) + 0.045f)
                {
                    if (e.type == "mech") { if (e.dropT <= 0 && breathCd.GetValueOrDefault("e" + e.id) <= 0) { breathCd["e" + e.id] = 0.5f; e.guard = 0; e.stagger = Mathf.Max(e.stagger, 1); HitEnemy(e, Vector3.zero, "breath"); } }
                    else Enemies.Kill(this, e, "breath");
                }
            }
            // 12-17 光束扫到场景件（高架 / 总站 / 隧道口 / 大桥 / 码头）：每 BreathTick 问一次，扫到的直接打满
            if (BeamHit != null && breathCd.GetValueOrDefault("scenery") <= 0 && BeamHit(gz.origin, end)) breathCd["scenery"] = Cfg.BreathTick;
            if (!hit.HasValue || hit.Value.b == null) return;
            var b = hit.Value.b;
            // 11-13 用户：大招应该直接把楼射倒，而不是一层一层往下掉 —— 普通楼：光束打中哪栋，哪栋就从地基起整栋被轰倒（命中点炸开、顺着光束方向倒、
            // 倒下的那一截会砸到后面的楼 = 连锁、旁边的楼被点着），光束接着往后打。
            // 11-14 用户：整体太简单，一发大招扫一圈就赢了 —— 真机日志：第 7～9 区实际只打了 35～50 秒。原因是光束能直接打碎封印塔的护盾（绕过“先断电”），
            // 电站也是一照就毁。现在：
            //   · 带护盾的塔：光束被护盾挡住（护盾亮一下、溅火花），打不动 —— 必须先断电；
            //   · 断了电的塔：每 0.35 秒削掉三分之一，照满约 1 秒才整座倒；
            //   · 电站：每 0.35 秒打掉一格护甲（见 ToppleAt），不再一照就毁。
            var key = "b" + b.id;
            if (breathCd.GetValueOrDefault(key) > 0) return;
            breathCd[key] = Cfg.BreathTick;
            var flat = Vector3.ProjectOnPlane(gz.direction, Vector3.up);
            Vector3? dir = flat.sqrMagnitude > 1e-4f ? flat.normalized : (Vector3?)null;
            if (IsHqShielded(b)) { Emit(new Ev { type = "shield_hit", id = b.id, pos = hit.Value.point, cause = "hq_shield" }); return; }
            if (b.kind == BuildingKind.Tower)
            {
                if (IsShielded(b)) { Emit(new Ev { type = "shield_hit", id = b.id, pos = hit.Value.point, cause = "breath" }); return; }
                Emit(new Ev { type = "beam_hit", id = b.id, pos = hit.Value.point, dir = dir });
                int cut = Mathf.Max(1, Mathf.CeilToInt(b.maxH / 3f));
                ToppleAt(b, Mathf.Max(0, b.h - cut), b.h - cut <= 0 ? dir : null, "breath");
                return;
            }
            if (b.kind == BuildingKind.Station) { Emit(new Ev { type = "beam_hit", id = b.id, pos = hit.Value.point, dir = dir }); ToppleAt(b, 0, null, "breath"); return; }
            Emit(new Ev { type = "beam_hit", id = b.id, pos = hit.Value.point, dir = dir });
            { var nb = Neighbors(b, 0.1f * S); for (int ni = 0; ni < nb.Count; ni++) Ignite(nb[ni]); }
            ToppleAt(b, 0, dir, "breath");
        }

        // ═══════════ 眼睛：读城（盯住塔 = 显示它连的电站）═══════════
        // 容差按角度算（眼动 4°，退回头部朝向时 7°，最少 4.5cm）；视线短暂滑开不清零，按两倍速度回退
        void TickScan(float dt, Ray g, bool eye = true)
        {
            foreach (var t in city.towers)
            {
                if (t.h <= 0) continue;
                // 11-10：连线平时不显示，盯住塔 —— 或者盯住它的任意一座电站 —— 才显示
                bool Looking(Building x)
                {
                    var top = TopOf(x) + Vector3.up * 0.02f;
                    float along = Vector3.Dot(x.Base - g.origin, g.direction);
                    float d = along > 0 ? SegRayDist(x.Base, top, g) : 9;
                    return d < Mathf.Max(0.045f, along * Mathf.Tan((eye ? 4f : 7f) * Mathf.Deg2Rad));
                }
                bool looking = Looking(t);
                if (!looking) foreach (var sid in t.powerIds) if (city.byId.TryGetValue(sid, out var st) && st.h > 0 && Looking(st)) { looking = true; break; }
                scanAcc[t.id] = Mathf.Max(0, scanAcc.GetValueOrDefault(t.id) + (looking ? dt : -dt * 2));
                if (looking && scanAcc[t.id] >= Cfg.ScanTime && t.scanUntil < time + 0.5f)
                {
                    bool first = t.scanUntil < time;
                    t.scanUntil = time + Cfg.ScanShow;
                    if (first) Emit(new Ev { type = "scan", id = t.id });
                }
            }
        }

        // ═══════════ 头显：手 ═══════════
        readonly HashSet<int> liftIntent = new();
        readonly List<HandIn> liveBuf = new(); readonly List<string> keyBuf = new();
        public bool AnyBuildingAt(Vector3 p, float pad) { foreach (var b in city.buildings) if (b.h > 0 && InsideBuilding(b, p, pad)) return true; return false; }
        readonly List<string> goneBuf = new(); readonly Dictionary<string, float> goneT = new();
        static HandIn Side(List<HandIn> l, string side) { foreach (var h in l) if (h.side == side) return h; return null; }
        void TickHands(float dt, List<HandIn> hands, Ray? g)
        {
            var aim = g.HasValue ? AimPoint(g.Value) : null;
            liveBuf.Clear(); foreach (var h0 in hands) if (h0 != null && h0.present) liveBuf.Add(h0);
            var live = liveBuf;
            // 两只手都在同一栋楼 4cm 范围内 = 想拔起这栋楼（这期间它不会被拍 / 压）
            liftIntent.Clear();
            if (live.Count == 2 && !held.ContainsKey("both"))
                foreach (var b in city.buildings)
                    if (b.h > 0 && InsideBuilding(b, live[0].pos, 0.04f) && InsideBuilding(b, live[1].pos, 0.04f)) liftIntent.Add(b.id);
            // 12-09：手彻底跟丢（输入层的 0.5 秒滑行宽限也过了）再过 0.3 秒，手里的东西顺势掉下去 —— 以前会一直悬在半空等手回来
            goneBuf.Clear(); foreach (var k in held.Keys) goneBuf.Add(k);
            foreach (var k in goneBuf)
            {
                bool there = k == "both" ? Side(live, "left") != null && Side(live, "right") != null : Side(live, k) != null;
                goneT[k] = there ? 0 : goneT.GetValueOrDefault(k) + dt;
                if (goneT[k] > 0.3f) { goneT[k] = 0; Release(k, Vector3.zero, null); }
            }
            TickOrbs(dt, live);
            TickWrap(dt, live);
            TickCombo(dt, live);
            foreach (var h in live)
            {
                var id = h.side;
                bool wasPinch = prevPinch.GetValueOrDefault(id);
                prevPinch[id] = h.pinch || h.grip;
                bool holding = held.ContainsKey(id) || held.ContainsKey("both");
                if (holding)
                {
                    if (held.ContainsKey("both"))
                    {
                        var other = live.FirstOrDefault(o => o.side != id);
                        var hb = held["both"];
                        var mid = other != null ? ((hb.wrap ? h.palm : h.pos) + (hb.wrap ? other.palm : other.pos)) * 0.5f : h.pos;
                        HoldAt("both", mid);
                        if (other != null)
                        {
                            float curSpan = Vector3.Distance(h.palm, other.palm);
                            if (hb.tearSpan0 <= 0.001f) hb.tearSpan0 = curSpan;
                            // 12-19 双手生撕高楼变双持：双手抱住 >=2 层高楼向两侧猛拉，直接扯成左右各半截武器
                            if (hb.kind == "chunk" && hb.chunk != null && hb.chunk.mods >= 2 && curSpan > hb.tearSpan0 + 0.14f)
                            {
                                var across = other.palm - h.palm;
                                float pullSpd = across.sqrMagnitude > 1e-6f ? Vector3.Dot(other.vel - h.vel, across.normalized) : 0f;
                                if (pullSpd > 0.92f)
                                {
                                    HandIn Lh = h.side == "left" ? h : other, Rh = h.side == "right" ? h : other;
                                    if (TryTearHeldBuilding(hb, Lh, Rh)) continue;
                                }
                            }
                            // 12-19 双手抡楼当巨棒横扫沿途大楼与敌车
                            var avgVel = (h.vel + other.vel) * 0.5f;
                            if (avgVel.magnitude >= 0.85f) SwingHeldWeapon("both", hb, mid, avgVel);
                        }
                        // 双手夹着（环握）：两只手掌分开超过抓的时候 6cm 才算松手；捏 / 握着的：任一只手松开就算
                        if (hb.wrap && other != null) hb.span0 = Mathf.Min(hb.span0, Vector3.Distance(h.palm, other.palm));
                        bool let = hb.wrap ? other == null || Vector3.Distance(h.palm, other.palm) > hb.span0 + 0.06f
                                           : !(h.pinch || h.grip) || (other != null && !(other.pinch || other.grip));
                        if (let) Release("both", other != null ? (h.vel + other.vel) * 0.5f : h.vel, aim);
                    }
                    else
                    {
                        var hd = held[id];
                        var curP = hd.wrap ? WrapMid(h) : h.pos;
                        HoldAt(id, curP);
                        // 12-19 单手拎着大楼/集装箱/敌车挥舞当武器横扫千军
                        if (hd.kind != "missile" && h.vel.magnitude >= 0.88f) SwingHeldWeapon(id, hd, curP, h.vel);
                        // 环握着的楼：手张开（拇指离四指比抓的时候多 3.5cm）才松手 —— 楼比拳头宽，不能要求握成拳
                        // （松手看“比握得最紧的时候张开了多少”：抓的时候手张得大、手小的人，按绝对张开量会松不开）
                        if (hd.wrap) hd.span0 = Mathf.Min(hd.span0, WrapSpan(h));
                        bool keep = h.pinch || h.grip || (hd.wrap && WrapSpan(h) < hd.span0 + 0.028f);
                        if (!keep) Release(id, h.vel, aim);
                    }
                    continue;
                }
                // 11-11：捏或握都算“合手”；合手那一刻起 0.3 秒内按优先级尝试抓（真机：常常先合手、再靠过去）：
                // 飞来的导弹 → 追兵载具 → 路上的民用车 / 树（表现层摘下来）→ 双手拔楼 → 单手从侧面握楼（整栋拿起来）
                // 12-09 改版：握拳抓东西要“刚张开过（0.6 秒内）、再合上、手不是在快速挥动”才算 —— 半蜷着的放松手路过车、楼不会被吸到手上；捏合不受这条限制
                bool closed = h.pinch || h.grip;
                if (h.opened) openAt[id] = time;
                if (closed && !wasPinch)
                {
                    pinchStart[id] = time; grabOk[id] = h.pinch || (time - openAt.GetValueOrDefault(id, -9) < 0.6f && h.vel.magnitude < 0.9f);
                    // 12-09 认出即反馈：捏上 / 有意握拳的那一下，手上闪一下 + 轻轻“咔”（放松手半蜷着的抖动不算，不会乱闪）
                    if (h.pinch || grabOk[id]) Recog(id, h.pinch ? "pinch" : "grip", h.pos);
                }
                if (!closed) UpdateGrabHint(h); else if (time - pinchStart.GetValueOrDefault(id, -9) > 0.3f) ClearHint(id);
                if (closed && time - pinchStart.GetValueOrDefault(id, -9) < 0.3f && grabOk.GetValueOrDefault(id) && TryGrab(h, live)) { ClearHint(id); continue; }
                if (h.grip && !h.pinch && h.vel.magnitude < Cfg.SmashV) continue;   // 握着拳慢慢移动不压楼；握拳快速砸下去照样算拍
                float speed = h.vel.magnitude;
                if (speed > Cfg.SwatV) Swat(h);
                Smash(h, speed, dt);
                CrushSmall(h, speed);
                if (HitProps != null && speed >= Cfg.SmashV && hitPropCd.GetValueOrDefault(h.side) <= time && HitProps(h, speed) > 0) { hitPropCd[h.side] = time + 0.22f; idle = 0; }
            }
            TickWave(dt, live, aim);
        }

        // ═══════════ 双手招式（11-13 用户：举一反三，怪兽该有的攻击手势）═══════════
        //  合掌拍：两只张开的手快速合到一起，夹在中间的飞行单位（直升机 / 无人机 / 战斗机 / 轰炸机）当场拍扁 —— 像拍蚊子，轰炸机也是一下；
        //  双手砸地：两只手（拳、掌都行）几乎同时往下砸到桌面 → 以两手中间为圆心一圈震波：圈内的地面载具挨一下、普通楼震掉最上面一层、
        //           树和车被震扁，机甲被震得后退（撞到楼就出破绽）。3 秒冷却。电站和封印塔不受影响（它们各有各的规则）。
        float clapCd, quakeCd; readonly Dictionary<string, (float t, Vector3 p, Zone z)> slams = new();
        void TickCombo(float dt, List<HandIn> live)
        {
            clapCd -= dt; quakeCd -= dt;
            if (live.Count < 2 || held.Count > 0 || winT >= 0) return;
            HandIn L = live[0], R = live[1];
            // 合掌拍
            var across = R.palm - L.palm; float gap = across.magnitude;
            if (clapCd <= 0 && gap < 0.2f && gap > 1e-3f && !L.grip && !R.grip && !L.pinch && !R.pinch && Vector3.Dot(L.vel - R.vel, across / gap) > 0.9f)
            {
                int n = 0;
                for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) if (enemies[ei] is Enemy e)
                {
                    if (e.dead || e.state != EState.Move || !Enemies.Types[e.type].fly) continue;
                    if (DistToSeg(e.pos, L.palm, R.palm) < Enemies.R(e) + 0.05f) { Enemies.Kill(this, e, "clap"); n++; }
                }
                if (n > 0) { clapCd = 0.4f; idle = 0; Emit(new Ev { type = "clap", pos = (L.palm + R.palm) * 0.5f, n = n }); }
            }
            // 双手砸地
            foreach (var h in live)
            {
                float sp = h.vel.magnitude;
                if (h.vel.y > -0.8f || -h.vel.y < sp * 0.7f || h.pinch && !h.grip) continue;
                foreach (var z in city.zones)
                {
                    var d = h.palm - z.origin; float a = Vector3.Dot(d, z.u), b = Vector3.Dot(d, z.v);
                    if (a < -0.08f || a > z.w + 0.08f || b < -0.08f || b > z.h + 0.08f || d.y < -0.03f || d.y > 0.07f || !z.LandNear(h.palm, 0.08f)) continue;
                    slams[h.side] = (time, new Vector3(h.palm.x, z.origin.y, h.palm.z), z);
                    break;
                }
            }
            if (quakeCd <= 0 && slams.TryGetValue(L.side, out var sl) && slams.TryGetValue(R.side, out var sr) && sl.z == sr.z
                && time - sl.t < 0.18f && time - sr.t < 0.18f && Vector3.Distance(sl.p, sr.p) < 0.55f)
            {
                slams.Clear(); quakeCd = 3f;
                Quake((sl.p + sr.p) * 0.5f, sl.z, 0.24f * S + 0.04f);
            }
        }
        void Quake(Vector3 c, Zone z, float r)
        {
            idle = 0;
            Emit(new Ev { type = "quake", pos = c, r = r });
            for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) if (enemies[ei] is Enemy e)
            {
                if (e.dead || e.state != EState.Move || Enemies.Types[e.type].fly || e.zone != z) continue;
                var d = e.pos - c; d.y = 0; if (d.magnitude > r + Enemies.R(e)) continue;
                HitEnemy(e, (d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward) * 0.7f, "quake");
            }
            foreach (var b in city.buildings)
            {
                if (b.zone != z || b.h <= 0 || b.kind != BuildingKind.House) continue;
                var d = b.Base - c; d.y = 0; float dist = d.magnitude; if (dist > r) continue;
                var bb = b; var dir = dist > 1e-4f ? d / dist : (Vector3?)null;
                QueueChain(bb, 0, dir, 1, dist / r * 0.25f, 1, "quake");   // 震波往外走：近的先掉、远的后掉
            }
            CrushProp?.Invoke(c, r);
            AreaHit?.Invoke(c, r * 0.8f, 1, 1, null);   // 12-17 震地也震到场景件（高架 / 隧道口 / 总站……）
        }

        /// <summary>表现层提供：在 pos 附近 r 内摘一辆民用车，返回它的句柄（没有就 null）</summary>
        public Func<Vector3, float, object> TakeProp;
        public void GrabProp(string id, object prop, Vector3 at) { if (prop == null) return; held[id] = new Held { kind = "prop", prop = prop, pos = at, hasPos = true, etype = "civ" }; Emit(new Ev { type = "grab", id = -1, pos = at, kind = "prop" }); }
        /// <summary>表现层提供：手拍 / 压到 pos，半径 r 内的树、车被拍扁，返回拍掉几样（11-11 用户：树这类小东西不能拿，但能压）</summary>
        public Func<Vector3, float, int> CrushProp;
        /// <summary>12-14 表现层提供：手（掌心 + 指尖）快速碰到场景物件 —— 码头的集装箱 / 岸桥 / 船，贴地横扫路上的车（撞开）。返回打到几样</summary>
        public Func<HandIn, float, int> HitProps;
        readonly Dictionary<string, float> hitPropCd = new();
        readonly Dictionary<string, float> crushCd = new();
        void CrushSmall(HandIn h, float speed)
        {
            if (CrushProp == null || ((h.pinch || h.pinchD < 0.06f) && !IsFist(h)) || h.vel.y > -0.25f || speed < Cfg.SmashV) return;   // 往下拍 / 往下压才算，伸手去捏不算
            if (crushCd.GetValueOrDefault(h.side) > time) return;
            // 手要贴近所在城区的地面（树、车都只有两三厘米高）
            foreach (var z in city.zones)
            {
                var d = h.palm - z.origin; float a = Vector3.Dot(d, z.u), b = Vector3.Dot(d, z.v);
                if (a < -0.02f || a > z.w + 0.02f || b < -0.02f || b > z.h + 0.02f || d.y < -0.02f || d.y > 0.06f || !z.LandNear(h.palm, 0.02f)) continue;
                if (CrushProp(h.palm, 0.045f) > 0) { crushCd[h.side] = time + 0.12f; idle = 0; }
                return;
            }
        }

        // ═══════════ 抓取吸附（12-09 改版）═══════════
        // 手正在合拢（拇指食指靠近，或刚张开过又开始蜷）时，在 AssistR（11cm）内找最近的可抓目标，记成这只手的“预选”：
        // 表现层给它套一圈亮描边（EnemyView / GameView 读 grabHint），手一合上就抓它 —— 不用精确对准 GrabR（7.5cm）里面。
        // 12-19 伸手预选外圈轮廓描边 + 轻微磁吸宽容（扩大到 14.5cm，支持敌车 / 民用车与集装箱 / 可拔高楼）
        public const float AssistR = 0.145f;
        public class GrabHint { public Enemy enemy; public Building building; public Vector3 prop; public bool hasProp; public float since; }
        public readonly Dictionary<string, GrabHint> grabHint = new();
        readonly Dictionary<string, float> openAt = new();
        readonly Dictionary<string, bool> grabOk = new();
        /// <summary>表现层提供：pos 附近 r 内最近一辆能拿的民用车的位置（只看不摘）</summary>
        public Func<Vector3, float, Vector3?> PeekProp;
        void ClearHint(string id) => grabHint.Remove(id);
        void UpdateGrabHint(HandIn h)
        {
            var id = h.side;
            // 手张开慢速伸近物件、或拇指食指开始合拢时即给出干净外圈轮廓描边预览（高速挥拍时不干扰视线）
            bool reaching = h.vel.magnitude < 0.95f && (h.opened || h.pinchD < 0.105f * h.scale || time - openAt.GetValueOrDefault(id, -9) < 0.6f);
            if (!reaching || held.ContainsKey(id) || held.ContainsKey("both")) { ClearHint(id); return; }
            var e = NearestEnemy(h.pos, AssistR);
            Vector3? pp = e == null ? PeekProp?.Invoke(h.pos, AssistR) : null;
            Building hb = null;
            if (e == null && pp == null)
            {
                float bd = 9f;
                foreach (var b in city.buildings)
                {
                    if (!CanLift(b) || b.kind == BuildingKind.Station || h.pos.y > TopOf(b).y + 0.02f || h.pos.y < b.Base.y - 0.02f || !InsideBuilding(b, h.pos, 0.055f)) continue;
                    var d = h.pos - b.Base; d.y = 0;
                    if (d.magnitude < bd) { bd = d.magnitude; hb = b; }
                }
            }
            if (e == null && pp == null && hb == null) { ClearHint(id); return; }
            if (!grabHint.TryGetValue(id, out var gh)) grabHint[id] = gh = new GrabHint { since = time };
            if (gh.enemy != e || gh.building != hb || (pp.HasValue && (!gh.hasProp || (gh.prop - pp.Value).sqrMagnitude > 1e-4f))) gh.since = time;
            gh.enemy = e; gh.building = hb; gh.hasProp = pp.HasValue; gh.prop = pp.GetValueOrDefault();
        }

        bool TryGrab(HandIn h, List<HandIn> live)
        {
            var id = h.side;
            if (held.ContainsKey(id)) return false;
            if (GrabProjectile(id, h.pos)) return true;
            var e = NearestEnemy(h.pos, Cfg.GrabR);
            // 预选的目标还在 AssistR 里、还能抓：优先抓它（手合上时略偏一点也能抓到）
            if (e == null && grabHint.TryGetValue(id, out var gh) && gh.enemy != null && !gh.enemy.dead && gh.enemy.state == EState.Move
                && Vector3.Distance(gh.enemy.pos, h.pos) - Enemies.R(gh.enemy) < AssistR) e = gh.enemy;
            if (e != null && GrabEnemy(id, e)) { HoldAt(id, h.pos); return true; }
            var prop = TakeProp?.Invoke(h.pos, Cfg.GrabR);
            if (prop == null && grabHint.TryGetValue(id, out var gp) && gp.hasProp && Vector3.Distance(gp.prop, h.pos) < AssistR) prop = TakeProp?.Invoke(gp.prop, 0.02f);
            if (prop != null) { held[id] = new Held { kind = "prop", prop = prop, pos = h.pos, hasPos = true, etype = "civ" }; Emit(new Ev { type = "grab", id = -1, pos = h.pos, kind = "prop" }); return true; }
            // 双手拔楼：两只手都合上、都在同一栋楼旁边
            var o = live.FirstOrDefault(x => x.side != id && (x.pinch || x.grip) && !held.ContainsKey(x.side));
            if (o != null)
            {
                var b2 = city.buildings.FirstOrDefault(x => CanLift(x) && InsideBuilding(x, h.pos, 0.04f) && InsideBuilding(x, o.pos, 0.04f));
                if (b2 != null)
                {
                    // 12-18 VR 模式高楼（≥2层）不再一捏瞬间拎起，改为进入连根拔起蓄力过程（MR 照旧轻快拔起）
                    if (VrLevels.On && b2.h >= 2) { BeginPull("both", b2, (h.pos + o.pos) * 0.5f, true); return true; }
                    if (Uproot("both", b2)) { var mp = (h.pos + o.pos) * 0.5f; held["both"].grabY = Mathf.Clamp(mp.y - b2.Base.y, 0, b2.TopH(b2.maxH)); HoldAt("both", mp); return true; }
                }
            }
            // 单手从侧面握住一栋楼：MR 直接拔起；VR 仅矮建筑（1层）可直接抓，≥2 层高楼进入发力拔起蓄力（震颤+崩碎块+嘎吱断裂声）
            Building best = null; float bd = 9;
            foreach (var b in city.buildings)
            {
                if (b.h <= 0 || b.kind == BuildingKind.Station || h.pos.y > TopOf(b).y - 0.004f || h.pos.y < b.Base.y - 0.01f || !InsideBuilding(b, h.pos, 0.035f)) continue;
                var d = h.pos - b.Base; d.y = 0;
                if (d.magnitude < bd) { bd = d.magnitude; best = b; }
            }
            if (best != null)
            {
                if (VrLevels.On && best.h >= 2) { BeginPull(id, best, h.pos, false); return true; }
                if (Uproot(id, best)) { held[id].grabY = Mathf.Clamp(h.pos.y - best.Base.y, 0, best.TopH(best.maxH)); HoldAt(id, h.pos); return true; }
            }
            return false;
        }

        // ═══════════ 12-18 VR 拔楼三段结构感（预警震颤崩碎块 → 持续发力扯断钢筋 → 沉重离地）═══════════
        class PullWork { public string side; public Building b; public float prog, y0, fxCd, span0; public bool both, wrap; }
        PullWork pullWork;
        void BeginPull(string side, Building b, Vector3 handPos, bool both, bool wrap = false, float span0 = 0f)
        {
            if (pullWork != null && pullWork.b == b)
            {
                pullWork.both |= both;
                if (wrap) { pullWork.wrap = true; if (span0 > 0) pullWork.span0 = span0; }
                return;
            }
            pullWork = new PullWork { side = side, b = b, prog = 0.05f, y0 = handPos.y, fxCd = 0f, both = both, wrap = wrap, span0 = span0 };
            Emit(new Ev { type = "pull_strain", id = b.id, pos = b.Base, r = 0.12f });
        }
        void TickPull(float dt, List<HandIn> live)
        {
            if (pullWork == null) return;
            var pw = pullWork;
            if (pw.b == null || !CanLift(pw.b) || held.ContainsKey("both") || (!pw.both && held.ContainsKey(pw.side))) { pullWork = null; return; }
            HandIn L = Side(live, "left"), R = Side(live, "right"), H = pw.both ? null : Side(live, pw.side);
            bool gripping; Vector3 curPos;
            if (pw.both)
            {
                gripping = L != null && R != null && (L.pinch || L.grip || DistToSegXZ(pw.b.Base, L.palm, R.palm) < Mathf.Min(pw.b.fw, pw.b.fd) * 0.65f);
                curPos = (L != null && R != null) ? (pw.wrap ? (L.palm + R.palm) * 0.5f : (L.pos + R.pos) * 0.5f) : pw.b.Base;
            }
            else
            {
                // 12-19 兼容单手环握蓄力：环握时手指半张包着楼身，只要手仍在楼边且虎口未大幅张开即可持续蓄力拔起
                bool wrapHold = pw.wrap && H != null && InsideBuilding(pw.b, WrapMid(H), 0.10f) && WrapSpan(H) < Mathf.Max(pw.span0 + 0.045f, pw.b.Foot + 0.06f);
                gripping = H != null && (((H.pinch || H.grip) && InsideBuilding(pw.b, H.pos, 0.09f)) || wrapHold);
                curPos = H != null ? (pw.wrap ? WrapMid(H) : H.pos) : pw.b.Base;
            }
            if (!gripping) { pullWork = null; return; }
            liftIntent.Add(pw.b.id);
            float liftDy = Mathf.Max(0f, curPos.y - pw.y0);
            // 12-18 VR 拔楼敦厚重量感：按楼高分级蓄力拔断（2-5层约0.72s、≥6层高楼约1.05s；双手拔快于单手），绝不轻飘飘一捏就起
            float heightFactor = pw.b.h >= 8 ? 0.62f : pw.b.h >= 5 ? 0.80f : 1.0f;
            float baseRate = (pw.both ? 1.55f : 1.12f) * heightFactor;
            float rate = baseRate + liftDy * (pw.b.h >= 6 ? 6.5f : 9.0f);
            pw.prog = Mathf.Min(1f, pw.prog + dt * rate);
            pw.fxCd -= dt;
            if (pw.fxCd <= 0)
            {
                pw.fxCd = 0.11f;
                Emit(new Ev { type = "pull_strain", id = pw.b.id, pos = pw.b.Base, r = pw.prog });
            }
            if (pw.prog >= 1f)
            {
                string key = pw.both ? "both" : pw.side;
                var b = pw.b; bool wasWrap = pw.wrap; float initSpan = pw.span0; pullWork = null;
                if (Uproot(key, b))
                {
                    var hd = held[key];
                    if (wasWrap)
                    {
                        hd.wrap = true;
                        float curSpan = key == "both"
                            ? (L != null && R != null ? Vector3.Distance(L.palm, R.palm) : initSpan)
                            : (H != null ? WrapSpan(H) : initSpan);
                        hd.span0 = Mathf.Max(curSpan > 0 && curSpan < 5f ? curSpan : initSpan, 0.03f);
                    }
                    hd.grabY = Mathf.Clamp(curPos.y - b.Base.y, 0, b.TopH(b.maxH));
                    HoldAt(key, curPos);
                }
            }
        }

        // ═══════════ 环握（11-11 用户：为什么拿不起整栋楼）═══════════
        // 原来拿楼要“捏”（拇指食指相距 4cm 内）或“握”（四指蜷成拳），可楼有 5～9cm 宽：手环着楼身时手指是半张开的，两个条件都满足不了。
        // 环握 = 拇指在楼的一侧、四指在另一侧（楼夹在虎口里），往里一收 → 整栋拿起来（12-09 起不再有“停住就拿”）；
        // 楼太宽一只手环不住：两只手掌一左一右夹住，往里一夹 → 双手抱起来。环握期间这栋楼不会被这只手拍 / 压坏。
        static Vector3 WrapMid(HandIn h) => h.nPts >= 4 ? (h.pts[1] + (h.pts[2] + h.pts[3]) * 0.5f) * 0.5f : h.pos;
        static float WrapSpan(HandIn h) => h.nPts >= 4 ? Vector3.Distance(h.pts[1], (h.pts[2] + h.pts[3]) * 0.5f) : 9;
        readonly Dictionary<string, (int id, float t, float span0)> wrapState = new();
        readonly Dictionary<string, float> wrapBlock = new();   // 刚松手的那只手 0.8 秒内不再环握（不然张开的手还在楼群里，马上又握起旁边一栋）
        (int id, float t, float gmax) hugState = (-1, 0, 0); float hugBlock;
        static float DistToSegXZ(Vector3 c, Vector3 a, Vector3 b)
        {
            var ab = new Vector2(b.x - a.x, b.z - a.z); var ac = new Vector2(c.x - a.x, c.z - a.z);
            float k = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(ac, ab) / ab.sqrMagnitude) : 0;
            return (ac - ab * k).magnitude;
        }
        // 11-17：电站的护盾罩碎了以后（护甲只剩最后一格）也能像别的楼一样拿起来；罩着护盾的拿不动
        bool CanLift(Building b) => b.h > 0 && !(b.kind == BuildingKind.Station && b.armor > 1) && !HasShield(b);
        void TickWrap(float dt, List<HandIn> live)
        {
            TickPull(dt, live);
            // 单手环握
            foreach (var h in live)
            {
                var id = h.side;
                if (held.ContainsKey(id) || held.ContainsKey("both") || h.nPts < 4 || h.pinch || time < wrapBlock.GetValueOrDefault(id)) { wrapState.Remove(id); continue; }
                Vector3 thumb = h.pts[1], fing = (h.pts[2] + h.pts[3]) * 0.5f; float span = Vector3.Distance(thumb, fing);
                var mid = (thumb + fing) * 0.5f;
                Building best = null; float bd = 9;
                foreach (var b in city.buildings)
                {
                    if (!CanLift(b)) continue;
                    float foot = Mathf.Min(b.fw, b.fd);
                    if (mid.y < b.Base.y - 0.01f || mid.y > TopOf(b).y + 0.015f) continue;
                    if (span > b.Foot + 0.075f || span < foot * 0.45f) continue;                      // 手张得和楼差不多宽（不是张着手路过，也不是已经捏拢）
                    float d = DistToSegXZ(b.Base, thumb, fing);
                    if (d > foot * 0.5f) continue;                                                     // 拇指 → 四指的连线穿过楼身
                    var c = b.Base; c.y = mid.y;
                    if (Vector3.Distance(thumb, c) < foot * 0.3f || Vector3.Distance(fing, c) < foot * 0.3f) continue;   // 指尖插在楼正中间：那是在戳楼，不是环握
                    if (d < bd) { bd = d; best = b; }
                }
                if (best == null) { wrapState.Remove(id); continue; }
                liftIntent.Add(best.id);
                if ((!wrapState.TryGetValue(id, out var ws0) || ws0.id != best.id) && h.vel.magnitude < 0.6f) Recog(id, "wrap", mid);   // 认出“环住了这栋楼”：闪一下，提示往里一收就能拿
                var st = wrapState.TryGetValue(id, out var s0) && s0.id == best.id ? s0 : (best.id, 0f, span);
                st = (st.Item1, st.Item2 + dt, Mathf.Max(st.Item3, span));
                wrapState[id] = st;
                bool squeeze = st.Item3 - span > 0.012f || span < best.Foot + 0.02f;                 // 往里收了 1.2cm，或手指已经贴到楼身
                // 12-09 改版：只认“收手”这一个动作 —— 去掉了“环着不动停满 0.5 秒自动拿起”（手停在楼边想事情会被误拿）
                float sp = h.vel.magnitude;
                if (squeeze && st.Item2 > 0.08f && sp < 0.6f)
                {
                    if (VrLevels.On && best.h >= 2) { BeginPull(id, best, mid, false, true, Mathf.Max(span, 0.03f)); wrapState.Remove(id); }
                    else if (Uproot(id, best))
                    {
                        var hd = held[id]; hd.wrap = true; hd.span0 = Mathf.Max(span, 0.03f); hd.grabY = Mathf.Clamp(mid.y - best.Base.y, 0, best.TopH(best.maxH));
                        HoldAt(id, mid); wrapState.Remove(id);
                    }
                }
            }
            // 双手抱：两只手掌一左一右夹住同一栋楼
            HandIn L = Side(live, "left"), R = Side(live, "right");
            if (L == null || R == null || held.Count > 0 || time < hugBlock) { hugState = (-1, 0, 0); return; }
            float gap = Vector3.Distance(L.palm, R.palm); var pm = (L.palm + R.palm) * 0.5f;
            Building hug = null;
            foreach (var b in city.buildings)
            {
                if (!CanLift(b) || pm.y < b.Base.y - 0.01f || pm.y > TopOf(b).y + 0.02f) continue;
                if (gap > b.Foot + 0.13f || gap < Mathf.Min(b.fw, b.fd) * 0.6f) continue;
                if (DistToSegXZ(b.Base, L.palm, R.palm) > Mathf.Min(b.fw, b.fd) * 0.5f) continue;
                var c = b.Base; c.y = pm.y;
                if (Vector3.Dot(L.palm - c, R.palm - c) > 0) continue;                                // 两只手要在楼的两侧
                hug = b; break;
            }
            if (hug == null) { hugState = (-1, 0, 0); return; }
            liftIntent.Add(hug.id);
            if (hugState.id != hug.id) Recog("both", "hug", pm);   // 认出“双手夹住了”
            hugState = hugState.id == hug.id ? (hug.id, hugState.t + dt, Mathf.Max(hugState.gmax, gap)) : (hug.id, 0f, gap);
            // 12-09 改版：双手抱也要“往里一夹”（两掌间距比刚夹住时缩了 1cm）才拿起，不再是夹着停 0.25 秒就自动拿
            if (hugState.t > 0.06f && hugState.gmax - gap > 0.01f && L.vel.magnitude < 0.6f && R.vel.magnitude < 0.6f)
            {
                if (VrLevels.On && hug.h >= 2) { BeginPull("both", hug, pm, true, true, Mathf.Max(gap, 0.05f)); hugState = (-1, 0, 0); }
                else if (Uproot("both", hug))
                {
                    var hd = held["both"]; hd.wrap = true; hd.span0 = gap; hd.grabY = Mathf.Clamp(pm.y - hug.Base.y, 0, hug.TopH(hug.maxH));
                    HoldAt("both", pm); hugState = (-1, 0, 0);
                }
            }
        }

        public void Swat(HandIn h)
        {
            for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) if (enemies[ei] is Enemy e)
            {
                if (e.dead || e.state != EState.Move || !Enemies.Types[e.type].fly) continue;
                if (NearHand(h, e.pos, Enemies.R(e) + 0.04f)) HitEnemy(e, h.vel, "swat");
            }
            // 炮弹 / 导弹：整只手（掌心 + 指尖）8cm 内就算拍到（站着原地玩，拍开比躲更舒服）
            for (int i = projectiles.Count - 1; i >= 0; i--) if (NearHand(h, projectiles[i].pos, projectiles[i].kind == "bullet" ? 0.05f : 0.08f)) Parry(i, h.vel);
        }
        static bool NearHand(HandIn h, Vector3 p, float r)
        {
            if (Vector3.Distance(p, h.pos) < r) return true;
            for (int i = 0; i < h.nPts; i++) if (Vector3.Distance(p, h.pts[i]) < r) return true;
            return false;
        }

        /// <summary>
        /// 手碰楼（11-08 真机：只看掌心 + 0.9m/s 时几乎拍不到，楼又小）：
        /// 用整只手的接触点（掌心 + 五个指尖 + 食指中节）；手速 ≥ SmashV 时碰到就拍；
        /// 慢慢按进楼顶 0.25 秒也会压塌最上面一层（不想用力拍也能玩）。
        /// </summary>
        readonly Dictionary<int, float> pressT = new();
        /// <summary>
        /// 握着拳挥过来（11-13 用户：握拳砸下去应该和往下拍一样）。原来握拳完全打不动东西：握拳时拇指和食指尖本来就挨着，
        /// 被“手呈捏的姿势 = 正要去拿，不算拍”这条规则挡掉了。拳头握好 0.3 秒以上（刚合手的那 0.3 秒留给“抓”）、手速够快 = 出拳，不看拇指食指的距离。
        /// 方向规则和拍一样：往下 = 砸扁，横着 = 整截朝出拳方向倒（直拳、摆拳、反手、手刀都算）
        /// </summary>
        bool IsFist(HandIn h) => h.grip && time - pinchStart.GetValueOrDefault(h.side, -9) > 0.3f && h.vel.magnitude > Cfg.SmashV;
        public void Smash(HandIn h, float speed = 9, float dt = 0)
        {
            bool fist = IsFist(h);
            int n = h.pts != null && h.nPts > 0 ? h.nPts : 0;
            Vector3 Pt(int i) => n > 0 ? h.pts[i] : h.pos;
            int count = Mathf.Max(1, n);
            foreach (var b in city.buildings)
            {
                if (b.h <= 0 || b.hitCd > 0) continue;
                int hit = -1;
                for (int i = 0; i < count && hit < 0; i++) if (InsideBuilding(b, Pt(i), 0.006f)) hit = i;
                if (HasShield(b))
                {
                    if (hit >= 0 && b.bounceCd < time && speed > 0.3f)
                    {
                        b.bounceCd = time + 0.6f;
                        Hurt(Cfg.ShieldBounceDmg, Pt(hit), "shield");
                        Emit(new Ev { type = "shield_hit", id = b.id, pos = Pt(hit), cause = b.hqShield ? "hq_shield" : "shield" });
                    }
                    continue;
                }
                if (hit < 0) { pressT.Remove(b.id); continue; }
                // 11-10 用户：想拿起楼时常被误拍碎 —— 手呈捏的姿势（拇指食指靠近 / 已捏上）不算拍也不算压；
                // 两只手都伸到这栋楼旁边（想拔起来）也不算
                if (((h.pinch || h.pinchD < 0.075f) && !fist) || liftIntent.Contains(b.id)) { pressT.Remove(b.id); continue; }
                if (speed > Cfg.SmashV) { pressT.Remove(b.id); if (SmashBuilding(b, Pt(hit), h.vel)) Debug.Log($"[怪兽][拍] 楼 {b.id} 速度 {speed:0.00}m/s 点 {hit}"); continue; }
                // 慢压
                float t = pressT.GetValueOrDefault(b.id) + dt;
                pressT[b.id] = t;
                if (t > 0.25f) { pressT.Remove(b.id); if (ToppleAt(b, b.h - 1, null, "smash")) Debug.Log($"[怪兽][压] 楼 {b.id}"); b.hitCd = 0.35f; }
            }
            for (int ei = 0, en = enemies.Count; ei < en && ei < enemies.Count; ei++) if (enemies[ei] is Enemy e)
            {
                if (e.dead || e.state != EState.Move || Enemies.Types[e.type].fly || speed < Cfg.SmashV) continue;
                // 车只算“往下拍”：手往下有速度、手也不是正要捏的样子（11-09 真机：伸手去捏车，车先被碰歪了）
                if (h.vel.y > -0.3f || ((h.pinchD < 0.075f || h.pinch) && !fist)) continue;
                for (int i = 0; i < count; i++)
                    if (Vector3.Distance(e.pos, Pt(i)) < Enemies.R(e) + 0.015f)
                    {
                        if (e.hitCd > time) break;
                        e.hitCd = time + 0.25f;
                        HitEnemy(e, h.vel, "smash");
                        break;
                    }
            }
        }

        /// <summary>拍开飞来的炮弹 / 导弹：它会顺着手的方向飞出去，砸到哪炸到哪</summary>
        public void Parry(int i, Vector3 vel)
        {
            var p = projectiles[i];
            projectiles.RemoveAt(i);
            Emit(new Ev { type = "parry", pos = p.pos, kind = p.kind });
            if (p.kind == "bullet") return;
            flying.Add(new Flying { kind = "shell", pos = p.pos, vel = vel * 1.2f, thrown = true });
        }

        void TickProjectiles(float dt)
        {
            for (int i = projectiles.Count - 1; i >= 0; i--)
            {
                var p = projectiles[i];
                if (p.heldBy != null) continue;   // 捏在手里：位置跟手（HoldAt），不飞、不计时
                p.age += dt;
                if (p.kind == "missile")
                {
                    // 冲向锁定时的位置（不追踪当前的头），所以预警时侧身就能躲开
                    var toT = p.target - p.pos;
                    if (!p.passed && toT.magnitude > 0.03f) p.vel = (p.vel.normalized * 0.9f + toT.normalized * 0.1f).normalized * Mathf.Min(1.4f, p.vel.magnitude + dt * 1.6f);
                    else p.passed = true;
                }
                if (p.kind == "bomb") p.vel += G * dt * 0.6f;
                var prev = p.pos;
                p.pos += p.vel * dt;
                if (HitsPlayer(p.pos))
                {
                    projectiles.RemoveAt(i);
                    if (p.kind == "missile" || p.kind == "bomb") Blast(p.pos, 0.06f, 0, p.kind);
                    Hurt(p.dmg, p.vel.sqrMagnitude > 1e-6f ? p.pos - p.vel.normalized * 0.6f : p.pos, p.kind);   // 来向：弹道反方向（受伤提示指向打你的地方）
                    continue;
                }
                if (p.kind == "bomb")
                {
                    var b = city.buildings.FirstOrDefault(x => x.h > 0 && InsideBuilding(x, p.pos, 0));
                    bool onZone = b == null && city.zones.Any(z => OnZone(z, p.pos));
                    if (b != null || onZone || p.pos.y < 0) { projectiles.RemoveAt(i); Blast(p.pos, 0.08f, 0, "bomb"); continue; }
                }
                else if (ShotStopped(p, prev)) { projectiles.RemoveAt(i); continue; }
                if (p.age > (p.kind == "missile" ? 3.5f : 2.5f))
                {
                    projectiles.RemoveAt(i);
                    if (p.kind == "missile") Blast(p.pos, 0.05f, 0, "missile");
                }
            }
        }

        // ═══════════ 弹药碰到楼 / 桌柜（11-17 用户：所有事物、所有交互都要合乎常理）═══════════
        // 以前子弹、炮弹、导弹只认玩家：楼后面的坦克隔着整栋楼照样打中人，地板河道里的船隔着桌子照样打中人。
        // 现在每一步走过的那一小段先和楼、桌柜求交，碰到就停在那儿：
        //   子弹：溅火花；
        //   炮弹 / 机甲的等离子弹：炸在墙上 —— 矮楼（≤3 层）或打在楼顶附近直接塌，高楼崩碎块并累计，累计到楼高四成五从弹着点折断（和扔东西砸楼同一套规矩，见 ImpactBuilding）；
        //   导弹：爆炸（点着楼、掀掉楼顶；不炸死发射它的那辆车）。
        // 电站和封印塔是军方自己的设施：只挡弹、不受损（不然军队会替玩家把电站打掉）。出膛时炮口所在的那栋楼不算（贴着墙开炮，炮口会伸进墙里）。
        // 追兵开火前用 LineBlocked 先看打不打得到（见 Enemies.Tick）：看不见玩家就不开火，所以平时打在楼上的主要是等急了的坦克、机甲和飞过头的导弹
        bool ShotStopped(Projectile p, Vector3 prev)
        {
            if (!p.init) { p.init = true; p.skip = BuildingAround(prev); }
            var step = p.pos - prev;
            if (!SegHit(prev, step, p.skip, true, out var hb, out float t)) return false;
            var at = prev + step * t;
            var flat = new Vector3(p.vel.x, 0, p.vel.z); Vector3? dir = flat.sqrMagnitude > 1e-6f ? flat.normalized : null;
            if (p.kind == "missile") { Blast(at, 0.05f, 0, "missile", p.from); return true; }
            if (p.kind == "bullet") { Emit(new Ev { type = "ricochet", pos = at, dir = dir }); return true; }
            Emit(new Ev { type = "blast", pos = at, r = 0.035f, cause = "shot" });
            if (hb == null) return true;
            if (HasShield(hb)) { Emit(new Ev { type = "shield_hit", id = hb.id, pos = at, cause = hb.hqShield ? "hq_shield" : "shot" }); return true; }
            if (hb.kind != BuildingKind.House) return true;
            int dmg = p.kind == "fist" ? 3 : 1;
            int k = hb.StoreyAt(Mathf.Max(0, at.y - hb.Base.y));
            hb.dmg += dmg;
            if (hb.h <= 3 || k >= hb.h - dmg || hb.dmg >= Mathf.Max(3, hb.maxH * 0.45f)) { hb.dmg = 0; ToppleAt(hb, Mathf.Clamp(k, 0, hb.h - 1), hb.h - k >= 2 ? dir : null, "shot"); }
            else Emit(new Ev { type = "chip", id = hb.id, pos = at, dir = dir, n = dmg });
            return true;
        }

        Building BuildingAround(Vector3 p)
        {
            foreach (var b in city.buildings)
            {
                if (b.h <= 0) continue;
                var d = p - b.Base; Body(b, out float hw, out float v0, out float v1); float bv = Vector3.Dot(d, b.zone.v);
                if (Mathf.Abs(Vector3.Dot(d, b.zone.u)) < hw + 0.002f && bv > v0 - 0.002f && bv < v1 + 0.002f && d.y > -0.002f && d.y < HeightOf(b) + 0.002f) return b;
            }
            return null;
        }
        /// <summary>楼体模型的真实占地（相对 Base：u 方向 ±hw，v 方向 v0～v1）。楼是等比缩放的，常比分给它的 fw × fd 窄或浅（多出来的是院子），弹药要打在看得见的墙上</summary>
        static void Body(Building b, out float hw, out float v0, out float v1)
        {
            if (b.bodyD > 0) { hw = b.bodyW / 2; v0 = b.bodyOff - b.bodyD / 2; v1 = b.bodyOff + b.bodyD / 2; }
            else { hw = b.fw / 2; v0 = -b.fd / 2; v1 = b.fd / 2; }
        }

        /// <summary>从 from 到 to 的直线上有没有楼 / 桌柜挡着（追兵开火前先看一眼：打不到就不开火）</summary>
        public bool LineBlocked(Vector3 from, Vector3 to) => SegHit(from, to - from, BuildingAround(from), false, out _, out _);

        /// <summary>线段 a → a + step 最先碰到的楼（hb）或桌柜（hb = null）；t = 碰到的位置（0～1）。near = 这一段很短（弹药的一步），先按距离粗筛</summary>
        bool SegHit(Vector3 a, Vector3 step, Building skip, bool near, out Building hb, out float t)
        {
            hb = null; t = 2; bool hit = false;
            float len = near ? step.magnitude : 0;
            foreach (var b in city.buildings)
            {
                if (b.h <= 0 || b == skip) continue;
                if (near) { float dx = b.Base.x - a.x, dz = b.Base.z - a.z, reach = len + b.fw + b.fd; if (dx * dx + dz * dz > reach * reach) continue; }
                Body(b, out float hw, out float v0, out float v1);
                float tb = SegBox(a, step, b.Base, b.zone.u, b.zone.v, -hw, hw, v0, v1, 0, HeightOf(b));
                if (tb >= 0 && tb < t) { t = tb; hb = b; hit = true; }
            }
            // 桌子 / 柜子（连同上面的沙盘底座）：从台面往下整块都算实心；地板上的城区没有
            foreach (var (z, top, m) in Obstacles())
            {
                if (z.kind == ZoneKind.Floor) continue;
                float tz = SegBox(a, step, z.origin, z.u, z.v, -m, z.w + m, -m, z.h + m, -3, -0.004f);
                if (tz >= 0 && z.mask != null && !z.LandNear(a + step * tz, m)) continue;   // 12-08：缺掉的街区那里是空的
                if (tz >= 0 && tz < t) { t = tz; hb = null; hit = true; }
            }
            return hit;
        }

        /// <summary>线段进一个盒子的位置（0～1，没碰到 = -1）。盒子：原点 o，水平两轴 u / v 上的范围 + 竖直范围（都相对 o）。不分配内存</summary>
        static float SegBox(Vector3 a, Vector3 d, Vector3 o, Vector3 u, Vector3 v, float u0, float u1, float v0, float v1, float y0, float y1)
        {
            var l = a - o; float t0 = 0, t1 = 1;
            return Slab(Vector3.Dot(l, u), Vector3.Dot(d, u), u0, u1, ref t0, ref t1) && Slab(Vector3.Dot(l, v), Vector3.Dot(d, v), v0, v1, ref t0, ref t1) && Slab(l.y, d.y, y0, y1, ref t0, ref t1) ? t0 : -1;
        }
        static bool Slab(float o, float d, float lo, float hi, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-9f) return o >= lo && o <= hi;
            float ta = (lo - o) / d, tb = (hi - o) / d;
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = Mathf.Max(t0, ta); t1 = Mathf.Min(t1, tb);
            return t0 <= t1;
        }

        // ═══════════ 查询 ═══════════
        public Enemy NearestEnemy(Vector3 p, float r)
        {
            Enemy best = null; float bd = r;
            foreach (var e in enemies)
            {
                if (e.dead || e.state != EState.Move) continue;
                if (e.type == "mech" && (e.dropT > 0 || e.landT < Enemies.MechRise || e.air || e.hop > 0)) continue;
                float d = Vector3.Distance(e.pos, p) - Enemies.R(e);
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        public struct Hit { public float t; public Vector3 point; public Building b; public Enemy e; public Zone zone; }

        /// <summary>射线拾取：最近的楼 / 追兵 / 城区地面</summary>
        public Hit? Raycast(Ray r, float maxT = 4, bool withEnemies = true)
        {
            Hit? best = null;
            void Consider(float t, Building b, Enemy e, Zone z) { if (t >= 0 && t < maxT && (!best.HasValue || t < best.Value.t)) best = new Hit { t = t, point = r.GetPoint(t), b = b, e = e, zone = z }; }
            foreach (var b in city.buildings) if (b.h > 0) Consider(RayBuilding(b, r), b, null, null);
            if (withEnemies) foreach (var e in enemies) if (!e.dead && e.state == EState.Move) Consider(RaySphere(r, e.pos, Enemies.R(e) + 0.012f), null, e, null);
            foreach (var z in city.zones)
            {
                if (Mathf.Abs(r.direction.y) < 1e-6f) continue;
                float t = (z.origin.y - r.origin.y) / r.direction.y;
                if (t < 0) continue;
                var d = r.GetPoint(t) - z.origin;
                float a = Vector3.Dot(d, z.u), bb = Vector3.Dot(d, z.v);
                if (a >= 0 && a <= z.w && bb >= 0 && bb <= z.h && z.LandNear(z.origin + d, 0.01f)) Consider(t, null, null, z);
            }
            return best;
        }

        public Vector3? AimPoint(Ray g) { var h = Raycast(g, 4); return h.HasValue ? h.Value.point : (Vector3?)null; }

        /// <summary>结算星级</summary>
        public int Rating()
        {
            if (result != "win") return 0;
            int s = 1;
            if (time < sealMax * 0.6f) s++;
            if (destroyed / (float)totalMods > 0.45f || maxChain >= 8) s++;
            return s;
        }

        // ───────── 几何工具 ─────────
        public static bool InsideBuilding(Building b, Vector3 p, float pad = 0)
        {
            // 12-20 精准覆盖真实楼体偏移（含带泳池/草坪后院贴街前移 b.bodyOff 的高楼，联合原地块包围盒确保手拍与射线绝不打偏）
            var d = p - b.Base;
            float c = d.y;
            if (c < -pad || c > HeightOf(b) + pad) return false;
            float u = Vector3.Dot(d, b.zone.u), v = Vector3.Dot(d, b.zone.v);
            float hw = Mathf.Max(b.fw, b.bodyW) * 0.5f;
            float vMin = Mathf.Min(-b.fd * 0.5f, b.bodyD > 0 ? b.bodyOff - b.bodyD * 0.5f : -b.fd * 0.5f);
            float vMax = Mathf.Max(b.fd * 0.5f, b.bodyD > 0 ? b.bodyOff + b.bodyD * 0.5f : b.fd * 0.5f);
            return Mathf.Abs(u) < hw + pad && v > vMin - pad && v < vMax + pad;
        }

        static bool OnZone(Zone z, Vector3 p)
        {
            var d = p - z.origin;
            if (d.y > 0.002f || d.y < -0.03f) return false;
            float a = Vector3.Dot(d, z.u), b = Vector3.Dot(d, z.v);
            return a >= 0 && a <= z.w && b >= 0 && b <= z.h && z.LandNear(p, 0.01f);
        }

        public static float RayBuilding(Building b, Ray r)
        {
            var lo = r.origin - b.Base;
            float hw = Mathf.Max(b.fw, b.bodyW) * 0.5f;
            float vMin = Mathf.Min(-b.fd * 0.5f, b.bodyD > 0 ? b.bodyOff - b.bodyD * 0.5f : -b.fd * 0.5f);
            float vMax = Mathf.Max(b.fd * 0.5f, b.bodyD > 0 ? b.bodyOff + b.bodyD * 0.5f : b.fd * 0.5f);
            float[] O = { Vector3.Dot(lo, b.zone.u), Vector3.Dot(lo, b.zone.v), lo.y };
            float[] D = { Vector3.Dot(r.direction, b.zone.u), Vector3.Dot(r.direction, b.zone.v), r.direction.y };
            float[] mn = { -hw, vMin, 0 }, mx = { hw, vMax, HeightOf(b) };
            float t0 = float.NegativeInfinity, t1 = float.PositiveInfinity;
            for (int k = 0; k < 3; k++)
            {
                if (Mathf.Abs(D[k]) < 1e-9f) { if (O[k] < mn[k] || O[k] > mx[k]) return -1; continue; }
                float a = (mn[k] - O[k]) / D[k], c = (mx[k] - O[k]) / D[k];
                if (a > c) (a, c) = (c, a);
                t0 = Mathf.Max(t0, a); t1 = Mathf.Min(t1, c);
                if (t0 > t1) return -1;
            }
            return t0 >= 0 ? t0 : (t1 >= 0 ? 0 : -1);
        }

        static float RaySphere(Ray r, Vector3 c, float rad)
        {
            var oc = r.origin - c;
            float b = Vector3.Dot(oc, r.direction), q = Vector3.Dot(oc, oc) - rad * rad, h = b * b - q;
            if (h < 0) return -1;
            float t = -b - Mathf.Sqrt(h);
            return t >= 0 ? t : -1;
        }

        public static float DistToSeg(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(Vector3.Dot(ab, ab), 1e-9f));
            return Vector3.Distance(p, a + ab * t);
        }

        static float SegRayDist(Vector3 a, Vector3 b, Ray r)
        {
            float best = float.MaxValue;
            for (int i = 0; i <= 8; i++)
            {
                var p = Vector3.Lerp(a, b, i / 8f);
                float t = Mathf.Max(0, Vector3.Dot(p - r.origin, r.direction));
                best = Mathf.Min(best, Vector3.Distance(p, r.GetPoint(t)));
            }
            return best;
        }

        /// <summary>从 p 扔到 target 的抛物线初速；手越快飞得越平</summary>
        public static Vector3 Ballistic(Vector3 p, Vector3 target, float handSpeed)
        {
            var d = target - p;
            float flat = new Vector2(d.x, d.z).magnitude;
            float speed = Mathf.Max(Cfg.ThrowSpeed, handSpeed * 1.4f);
            float T = Mathf.Clamp(new Vector2(flat, d.y).magnitude / speed, 0.12f, 0.9f);
            return new Vector3(d.x / T, d.y / T - 0.5f * Cfg.Gravity * T, d.z / T);
        }
    }
}
