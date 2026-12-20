// 玩法表现层：每帧把输入交给 MonsterGame，取出事件做表现，再按逻辑状态更新画面。逻辑层不知道 Unity 物体的存在。
// 倒塌：先把这栋楼从合批网格里拿出来（CityBuilder.Detach），被拆掉的那几层复制一份做“倒下来的那一截”，原物体隐藏；
//   横推且断两层以上 → 以断口为轴整段倒下（越倒越快），落地后每层带着自己的招牌、楼顶设备翻滚着散开；其余 → 原地往下塌碎。
// 碎块 / 烟 / 火 / 爆炸 / 电线光点 / 炮弹全部走 FxBatch 实例化绘制。
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Monster.Game
{
    public partial class GameView : MonoBehaviour
    {
        public MonsterGame game; public CityBuilder builder; public MonsterInput input;
        public System.Func<GameInput> simInput;   // 编辑器里用鼠标模拟（DeskSim）
        public float shake;
        public bool paused;   // 开场漫画期间：不推进玩法

        FxBatch blobs, cones, boxes, rings; Material fxMat; PowFx pow;
        static readonly Color Ink = new(0.13f, 0.08f, 0.18f);
        static readonly Color Dust = new(0.80f, 0.75f, 0.68f), Smoke = new(0.23f, 0.20f, 0.25f);
        static readonly Color[] FireCol = { new(0.95f, 0.18f, 0.05f), new(1f, 0.5f, 0.05f), new(1f, 0.86f, 0.25f) };   // 楼着火：外橙红 / 中橙 / 芯黄
        static readonly Color[] Flame = { new(1f, 0.35f, 0.12f), new(1f, 0.69f, 0.16f), new(1f, 0.94f, 0.48f) };
        MaterialPropertyBlock mpb;   // 不能在字段初始化里 new（MonoBehaviour 构造阶段不允许），Init 里建

        class Piece
        {
            public Transform t; public Vector3 vel, spin; public float age, floor, life; public Zone zone; public bool rest; public Building b;
            public Renderer[] rs;                                  // 落地按真实包围盒算（只看原点会插进地面）
            public Pile pile;
        }
        class Falling { public Transform pivot; public Quaternion baseRot; public Vector3 axis, dir, p0; public float ang, w, len, warn, sink, vy, layerStep, brokenH; public Building b; public int n; public List<Transform> storeys; }
        class Puff { public Vector3 pos, vel; public float age, life, size, grow; public Color col; public float glow; public bool cartoon; }
        class Burst { public Vector3 pos; public float r, age, life; public string kind; public Vector3[] dirs; }
        readonly List<Piece> pieces = new();
        readonly List<Falling> falling = new();
        readonly List<Puff> puffs = new();
        readonly List<Burst> bursts = new();
        readonly Dictionary<int, float> smokeCd = new();
        readonly Dictionary<int, float> burnt = new();
        readonly Dictionary<object, Transform> carried = new();   // 被拔起 / 扔出去的楼
        Transform fxRoot;

        public void Init(MonsterGame g, CityBuilder b)
        {
            game = g; builder = b;
            mpb = new MaterialPropertyBlock();
            var mat = new Material(Shader.Find("Monster/FxPuff")) { enableInstancing = true, name = "fx" }; fxMat = mat;
            blobs = new FxBatch(FxBatch.Blob(), mat); cones = new FxBatch(FxBatch.Cone(), mat); boxes = new FxBatch(FxBatch.Box(), mat); rings = new FxBatch(FxBatch.Ring(), mat);
            fxRoot = new GameObject("GameFx").transform; fxRoot.SetParent(b.root, false);
            if (g.city != null && g.city.zones.Count > 0) Shader.SetGlobalFloat("_StreetGroundY", g.city.zones[0].origin.y);
            SuppressCarLights = false;
            pow = gameObject.GetComponent<PowFx>() ?? gameObject.AddComponent<PowFx>();   // 漫画拟声大字
            g.PeekProp = PeekProp;   // 12-09：抓取吸附预选（只看不摘）
            g.TakeProp = TakeProp;   // 捏起路上的车
            g.CrushProp = CrushProps;   // 拍扁树 / 车
            g.HitProps = HitPropsHand;  // 12-14 打码头（集装箱 / 岸桥 / 船）、贴地横扫撞开路上的车（GameViewDocks）
            g.AreaHit = AreaHitProps; g.BeamHit = BeamHitProps;   // 12-17 连锁 / 震地 / 爆炸 / 大招也打到场景件（GameViewDocks）
            // 12-11 用户：所有车都能抓 —— 停车场 / 院子里停着的车、压扁的车也是道具来源（StaticCars）
            staticCars = new StaticCars(b) { onTake = t => { flats.RemoveAll(f => f.t == t); Traffic.Obstacles.RemoveAll(o => o.t == t); ditches.RemoveAll(d => d.t == t); knockAfter.RemoveAll(k => k.t == t); } }; propSources.Add(staticCars);
            Traffic.Obstacles.Clear();
            // 12-11 用户：VR 里可攻击范围内外的车流要流通 —— 城里的车流和远景车流在城边路口交接
            // 12-13 用户：车不能穿过别的车 —— 民用车看得见敌方地面车（路口里有就等），敌方地面车进场不挑正有车经过的路口
            VrTraffic.EnemyNear = EnemyNear;
            Enemies.TrafficNear = (p, r) => { foreach (var t in Traffic.Live) if (t && t.isActiveAndEnabled && t.CarNear(p, r)) return true; return VrTraffic.Inst && VrTraffic.Inst.CarNear(p, r); };
            if (VrLevels.On) { var vt = FindAnyObjectByType<VrTraffic>(); if (vt) foreach (var t in b.root.GetComponentsInChildren<Traffic>(true)) if (t.vmax == Traffic.Vmax && t.lanes.Count > 0) { vt.Link(t, b); break; } }
            SetupBarrier();   // 12-14 VR 攻击区边缘的隐形屏障（GameViewBarrier）
            overlay = gameObject.GetComponent<HurtOverlay>() ?? gameObject.AddComponent<HurtOverlay>(); overlay.game = g; overlay.cam = Camera.main;
            overlay.onNearDeath = () =>
            {
                // 进入濒死的那一下：眼前一句提示 + 一声低沉的警示；场上没有回血球的话当场在面前掉一个（给一条活路）
                pow?.ShowText(Loc.T("濒死！找回血球"), game.headPos + cam0.forward * 0.55f + Vector3.down * 0.06f, new Color(1f, 0.25f, 0.3f), 1.8f, 15, 2.4f, true);
                MonsterAudio.Play("sfx_down", null, 0.5f, 1.4f);
            };
        }

        MonsterInput lateHooked; HandView handView;
        void OnDestroy() { if (lateHooked) lateHooked.LateHands -= OnLateHands; ClearGlobalOutages(); }
        void Update()
        {
            if (input != lateHooked) { if (lateHooked) lateHooked.LateHands -= OnLateHands; lateHooked = input; if (input) input.LateHands += OnLateHands; }
            if (game == null || paused) return;
            float realDt = Mathf.Min(Time.deltaTime, 0.05f), dt = realDt;
            // 12-09 顿帧 + 12-18 终结慢镜头（最后一座封印塔/机甲倒地时 0.55s 轻慢镜，手部仍按 realDt 90帧零延迟跟手不晕头显）
            if (hitStop > 0) { hitStop -= realDt; dt = realDt * 0.06f; if (hitStop <= 0) hitStopCd = 0.25f; }
            else if (slowMoT > 0) { slowMoT -= realDt; dt = realDt * 0.36f; }
            else hitStopCd -= realDt;
            Perf.Begin("输入"); var gi = input && input.Active ? input.Read() : simInput?.Invoke();
            // 12-19 动态音乐强度（按星级、花式连拆热力与核弹倒计时平滑推高）+ 巨兽大幅度挥臂破空呼啸风声
            float nukeBoost = game.nukeT > 0.01f ? 0.35f : 0f;
            MonsterAudio.Intensity = Mathf.Clamp01((game.stars - 1) * 0.20f + game.styleHeat * 0.26f + nukeBoost);
            if (VrLevels.On && gi?.hands != null && Time.time > whooshCd)
            {
                foreach (var h in gi.hands)
                    if (h != null && h.present && h.vel.magnitude > 1.55f)
                    {
                        whooshCd = Time.time + 0.42f;
                        MonsterAudio.Play("sfx_throw", h.palm, 0.36f, Random.Range(0.54f, 0.68f));
                        break;
                    }
            }
            barrierIn = gi;   // 屏障的靠近提示要用头和手的位置
            Perf.Begin("逻辑"); game.Tick(dt, gi);
            Perf.Begin("事件"); foreach (var ev in game.DrainEvents()) Handle(ev);
            Perf.Begin("楼"); UpdateBuildings(dt);
            UpdateFalling(dt);
            Perf.Begin("碎块"); UpdatePieces(dt); UpdateCratersAndStumps(dt); builder?.FlushDirtyPropCells(); UpdateFlats(dt); UpdateDockFx(dt); UpdatePanic(dt); UpdateBarrier(dt);
            UpdateRegrow(dt);
            UpdateCarried(realDt); DrawGrabHints();
            Perf.Begin("线和弹"); DrawLines();
            DrawProjectiles();
            UpdateSearchlights(dt);
            Perf.Begin("大招"); DrawBreath();
            TickVoice(dt);
            Traffic.Keep = game.tut != null ? 1 : Mathf.Clamp01(1 - 0.2f * game.stars);   // 星级越高普通车越少（开出去的不再回来）
            // 12-18 战时车流：开打后先让民用车慌乱行驶 5.5 秒，再陆续刹停成弃车（避免刚进关就全停死）
            if (!Traffic.Halt && game.time > (VrLevels.On ? 5.5f : game.tut != null ? 5f : 4.5f)) Traffic.Halt = true;
            Perf.Begin("电站等"); UpdateVictory(dt); UpdateQuakes(dt); DrawStations(); UpdateJolts(dt); UpdateStationFx(dt); DrawOrbs(); DrawNuke(); DrawHandGauge(gi); UpdateThreats(dt); hurtFlash = Mathf.Max(0, hurtFlash - Time.deltaTime * 2);
            Perf.Begin("烟"); UpdatePuffs(dt);
            UpdateBursts(dt);
            shake = Mathf.Max(0, shake - dt * 2.5f);
            Perf.Begin("提交特效"); blobs.Draw(); cones.Draw(); boxes.Draw(); rings.Draw();
            Perf.End();
            Perf.Count("追兵", game.enemies.Count); Perf.Count("弹", game.projectiles.Count); Perf.Count("瓦砾", rubs.Count); Perf.Count("烟", puffs.Count); Perf.Count("碎块", pieces.Count); Perf.Count("火花", shards.Count);
            int burning = 0; foreach (var b in game.city.buildings) if (b.h > 0 && b.fire > 0) burning++; Perf.Count("着火", burning);
        }

        // ═══════════ 顿帧（12-09 手感）═══════════
        // 拍塌楼、拆掉电站 / 塔、机甲挨打、扔出去的东西砸中、合掌拍中、拍回导弹 —— 命中那一下停顿一小会儿，打击才有分量。
        // 一次顿帧结束后 0.25 秒内不再顿（连锁倒楼、连续拍打不会越打越卡）；正在顿的时候来更重的，只会延长到更重的那个。
        float hitStop, hitStopCd;
        public float HitStopLeft => hitStop;
        float slowMoT, whooshCd;
        public void HitStop(float s)
        {
            if (hitStop > 0) { hitStop = Mathf.Max(hitStop, s); return; }
            if (hitStopCd > 0) return;
            hitStop = s;
        }
        void HitStopFor(Ev ev)
        {
            switch (ev.type)
            {
                case "tower_down": HitStop(0.12f); { var tb0 = B(game, ev.id); if (tb0 != null) PanicAt(tb0.Base, 0.5f); } break;   // 12-14 塔倒：全城大乱
                case "station_off": HitStop(0.08f); break;
                case "mech_hurt": HitStop(0.07f); break;
                case "collapse": if (ev.cause != "shot" && ev.cause != "uproot" && ev.from - ev.to >= 2) HitStop(ev.from - ev.to >= 4 ? 0.08f : 0.06f); break;
                case "impact": if (ev.kind != "shell") HitStop(0.06f); break;
                case "clap": if (ev.n > 0) HitStop(0.06f); break;
                case "parry": HitStop(0.045f); break;
                case "tear_split": HitStop(0.065f); break;
                case "weapon_sweep": HitStop(0.04f); break;
            }
        }

        // ═══════════ 事件 ═══════════
        public void Handle(Ev ev)
        {
            MonsterAudio.OnEvent(ev, game); VoiceEvent(ev); HitStopFor(ev);
            switch (ev.type)
            {
                case "recog": FindHand()?.Flash(ev.cause); break;
                case "collapse": OnCollapse(ev); break;
                case "ignite": { var v = builder.View(ev.id); if (v) { builder.Detach(v); builder.QueueRemerge(v); } break; }
                case "regrow": Regrow(ev.id); break;
                case "station_on":
                    if (ev.cause == "repair") { var v = builder.View(ev.id); if (v) { builder.Unmerge(v); foreach (var s in v.storeys) s.gameObject.SetActive(true); } }
                    else if (ev.cause == "restart") { Regrow(ev.id); buildFx[ev.id] = 0; MonsterAudio.Play("sfx_build", ev.pos, 0.8f); var sb = B(game, ev.id); if (sb != null) pow?.Show("zap", sb.Base + Vector3.up * 0.07f); }
                    break;
                case "armor_hit": OnArmorHit(ev); break;
                case "station_prep": if (ev.pos.HasValue) { MonsterAudio.Play("sfx_build", ev.pos, 0.6f, 0.8f); var pb = B(game, ev.id); clearings.Add((ev.pos.Value, (pb != null ? pb.Foot : 0.07f) * 0.8f, 0)); } break;
                case "lose": overlay?.Die(); if (ev.cause == "hp") MonsterAudio.Play("sfx_down", null, 0.7f); break;
                case "nuke_launch": nukeBeep = 0; nukeDive = false; nukeOut = false; pow?.ShowText(Loc.T("危险！危险！危险！"), game.headPos + cam0.forward * 0.6f + cam0.up * 0.06f, new Color(1f, 0.92f, 0.25f), 2.6f, 26, 3.2f); break;
                case "nuke_hit": if (nukeModel) nukeModel.gameObject.SetActive(false); overlay?.Flash(); MonsterAudio.Play("sfx_blast", null, 1f, 0.55f); break;
                case "rage_full":
                    // 11-12 用户：不知道大招能用了 —— 怒气满的那一刻：眼前弹一句“大招就绪！双掌并拢往前推”（停 2.5 秒）+ 提示音；手背的怒气条和牌子上的怒气条变粉
                    MonsterAudio.Play("sfx_star_up", null, 0.8f, 1.5f);
                    pow?.ShowText(Loc.T("大招就绪！双掌并拢往前推"), game.headPos + cam0.forward * 0.55f + Vector3.down * 0.1f, new Color(1f, 0.45f, 0.8f), 2.5f, 11, 2.6f); break;
                case "orb": if (ev.pos.HasValue) { AddDust(ev.pos.Value - Vector3.up * 0.06f, 0.02f); MonsterAudio.Play("ui_press", ev.pos, 0.7f, 1.6f); } break;
                case "orb_take": OnOrbTake(ev); break;
                case "fire" when ev.kind == "fist": onEnemyEvent?.Invoke(ev); { var me = game.enemies.FirstOrDefault(x => x.id == ev.id); if (me != null) fired.Add((me.pos, 0.9f)); } break;
                case "fire": { var fe = game.enemies.FirstOrDefault(x => x.id == ev.id); if (fe != null) { fired.Add((fe.pos, 0.9f)); flashes.Add((fe.muzzle ?? fe.pos + Vector3.up * 0.03f, 0)); MonsterAudio.Play("sfx_shot", fe.pos, ev.kind == "bullet" ? 0.45f : 0.7f, ev.kind == "bullet" ? 1.3f : ev.kind == "missile" ? 0.6f : 0.85f); } break; }
                case "hurt": OnHurt(ev); break;
                case "blast": AddBlast(ev.pos ?? Vector3.zero, ev.r); break;
                case "chip": OnChip(ev); break;
                case "pull_strain": OnPullStrain(ev); break;
                case "ricochet": if (ev.pos.HasValue) OnRicochet(ev); break;
                case "parry":
                    if (ev.pos.HasValue)
                    {
                        var pp = ev.pos.Value;
                        bool caught = ev.cause == "catch";
                        pow?.Show("smack", pp + Vector3.up * 0.03f);
                        // 12-19 徒手接弹/拍弹高光：接弹爆青白蓄能抓握环+金属清脆音，拍飞爆橙白灼烧冲击环+青烟
                        var colRing = caught ? new Color(0.35f, 0.96f, 1f, 0.95f) : new Color(1f, 0.75f, 0.3f, 0.9f);
                        var colSpk = caught ? new Color(0.45f, 0.95f, 1f) : new Color(1f, 0.72f, 0.25f);
                        Sparks(pp, caught ? 18 : 14, colSpk, 0.38f);
                        rings.Add(pp, Quaternion.identity, Vector3.one * (caught ? 0.068f : 0.055f), colRing, 1);
                        if (caught) { rings.Add(pp, Quaternion.identity, Vector3.one * 0.082f, new Color(1f, 1f, 1f, 0.85f), 1); MonsterAudio.Play("sfx_clang", pp, 0.9f, 1.35f); }
                        FxSmoke(pp, Vector3.up * 0.045f, 0.022f, 0.85f, new Color(0.72f, 0.76f, 0.82f));
                        handView?.Surge("both", 1f);
                    }
                    break;
                case "weapon_sweep":
                    if (ev.pos.HasValue)
                    {
                        var wp = ev.pos.Value;
                        pow?.Show("smash", wp + Vector3.up * 0.05f);
                        Sparks(wp, 16, new Color(1f, 0.78f, 0.32f), 0.42f);
                        rings.Add(wp, Quaternion.identity, new Vector3(0.095f, 0.015f, 0.095f), new Color(1f, 0.82f, 0.45f, 0.85f), 1);
                        MonsterAudio.Play("sfx_smash", wp, 0.95f, Random.Range(0.72f, 0.88f));
                        handView?.Surge("both", 0.9f);
                        Shake(0.28f);
                    }
                    break;
                case "tear_split":
                    OnTearSplit(ev);
                    break;
                case "tower_down":
                    {
                        var tb = B(game, ev.id);
                        if (tb != null)
                        {
                            pow?.Show("tower", tb.Base + Vector3.up * 0.14f);
                            // 12-18 最后一座封印塔摧毁：0.55s 终结慢镜头 + 清场冲击波仪式感
                            int rem = 0; foreach (var tw in game.city.towers) if (tw.h > 0) rem++;
                            if (rem == 0)
                            {
                                slowMoT = 0.55f;
                                rings.Add(tb.Base + Vector3.up * 0.02f, Quaternion.identity, new Vector3(0.45f, 0.05f, 0.45f), new Color(0.3f, 0.95f, 1f, 0.9f), 1);
                                Sparks(tb.Base + Vector3.up * 0.12f, 24, new Color(1f, 0.45f, 0.85f), 0.55f);
                                Shake(0.5f);
                            }
                        }
                        break;
                    }
                case "mech_down":
                    if (ev.pos.HasValue)
                    {
                        slowMoT = 0.55f;
                        rings.Add(ev.pos.Value + Vector3.up * 0.02f, Quaternion.identity, new Vector3(0.36f, 0.04f, 0.36f), new Color(1f, 0.4f, 0.75f, 0.9f), 1);
                        Sparks(ev.pos.Value + Vector3.up * 0.06f, 22, new Color(1f, 0.72f, 0.25f), 0.5f);
                        Shake(0.45f);
                    }
                    break;
                case "impact":
                    if (ev.pos.HasValue)
                    {
                        var ip = ev.pos.Value;
                        AddDust(ip, 0.03f * Mathf.Max(1, ev.n));
                        if (ev.kind != "shell") AddCrater(ip, 0.045f * game.S * Mathf.Clamp(ev.n, 1, 3), true);
                        // 12-18 拔起整栋大楼砸地次生冲击：巨型环形冲击气浪 + 掀翻压扁大范围周边街车 + 附近玻璃碎屑闪光
                        if (ev.kind == "chunk" || ev.cause == "heli_crash")
                        {
                            float blastR = Mathf.Clamp(0.14f + ev.n * 0.035f, 0.18f, 0.38f) * game.S;
                            rings.Add(ip + Vector3.up * 0.012f, Quaternion.identity, new Vector3(blastR, blastR * 0.14f, blastR), ev.cause == "heli_crash" ? new Color(1f, 0.52f, 0.18f, 0.9f) : new Color(0.95f, 0.86f, 0.72f, 0.85f), 1);
                            FlattenCars(ip, blastR * 0.95f, 6, false);
                            EmitMaterialDebris(ip + Vector3.up * 0.03f, Style.Glass, Vector3.up, 10);
                            if (ev.cause == "heli_crash") { pow?.Show("boom", ip + Vector3.up * 0.08f); Sparks(ip, 20, new Color(1f, 0.62f, 0.2f), 0.45f); }
                            Shake(Mathf.Clamp(0.24f + ev.n * 0.04f, 0.25f, 0.48f));
                        }
                    }
                    break;
                case "shield_hit": case "shield_break":
                    {
                        var sh = Shield(ev.id);
                        if (sh)
                        {
                            sh.sharedMaterial.SetFloat("_Hit", 1);
                            if (ev.pos.HasValue) sh.sharedMaterial.SetVector("_HitPos", new Vector4(ev.pos.Value.x, ev.pos.Value.y, ev.pos.Value.z, 1));
                        }
                        // 12-18 总部护盾被击中：震闪迸火花，弹不刷屏提示“先拆掉防御塔”
                        if (ev.cause == "hq_shield" || (VrHq.Hq != null && ev.id == VrHq.Hq.id))
                        {
                            var hp = ev.pos ?? (VrHq.Hq != null ? MonsterGame.TopOf(VrHq.Hq) : Vector3.zero);
                            VrHq.Shield?.PulseHit(hp);
                            Sparks(hp, 12, new Color(0.45f, 0.95f, 1f), 0.38f);
                            rings.Add(hp, Quaternion.identity, Vector3.one * 0.05f, new Color(0.25f, 0.9f, 1f, 0.85f), 1);
                            if (Time.time > beamBlockTold)
                            {
                                beamBlockTold = Time.time + 2.5f;
                                MonsterAudio.Play("sfx_shield", hp, 0.85f, 0.85f);
                                // 12-20 提示字外推到护盾外壳朝玩家一侧清晰上方，彻底避开大屏文字与防护罩穿模重叠
                                var hqBase = VrHq.Hq != null ? VrHq.Hq.Base : hp;
                                var toEye = game.headPos - hqBase; toEye.y = 0f;
                                var outDir = toEye.sqrMagnitude > 1e-4f ? toEye.normalized : -VrLevels.Front;
                                float pushOut = (VrHq.Hq != null ? VrHq.Hq.Foot * 0.85f : 0.16f) + 0.24f;
                                var tipPos = new Vector3(hqBase.x, Mathf.Max(hp.y + 0.18f, game.headPos.y - 0.14f), hqBase.z) + outDir * pushOut;
                                pow?.ShowText(Loc.T("总部护盾！先拆掉防御塔"), tipPos, new Color(0.45f, 0.95f, 1f), 1.25f, 13, 2.0f, true);
                            }
                            break;
                        }
                        // 光束被护盾挡住：命中点溅一圈火花、一个环；每 2.5 秒提醒一次“先断电”（不然玩家以为大招坏了）
                        if (ev.cause == "breath" && ev.pos.HasValue)
                        {
                            Sparks(ev.pos.Value, 8, new Color(0.5f, 0.95f, 1f), 0.3f); rings.Add(ev.pos.Value, Quaternion.identity, Vector3.one * 0.03f, new Color(0.15f, 0.8f, 0.9f, 0.8f), 1);
                            if (Time.time > beamBlockTold)
                            {
                                beamBlockTold = Time.time + 2.5f; MonsterAudio.Play("sfx_shield", ev.pos, 0.8f);
                                var toEye = game.headPos - ev.pos.Value; toEye.y = 0f;
                                var outDir = toEye.sqrMagnitude > 1e-4f ? toEye.normalized : Vector3.back;
                                pow?.ShowText(Loc.T("护盾挡住了！先断电"), ev.pos.Value + outDir * 0.16f + Vector3.up * 0.14f, new Color(0.45f, 1f, 0.95f), 1.2f, 13, 1.8f, true);
                            }
                        }
                        break;
                    }
                case "barrier":   // 12-14 扔出去的东西撞上 VR 屏障：屏障亮一圈波纹 + 一点火星和尘，东西顺着屏障滑落
                    if (ev.pos.HasValue) { float bs = Mathf.Clamp01(0.35f + ev.n * 0.5f); BarrierTouch(ev.pos.Value, bs, true); Sparks(ev.pos.Value, 5, new Color(0.5f, 0.95f, 1f), 0.15f + 0.1f * bs); }
                    break;
                case "uproot": OnUproot(ev); break;
                case "seal_break": OnSealBreak(ev); break;
                case "beam_hit":
                    if (ev.pos.HasValue)
                    {
                        // 大招命中：命中点炸开，碎片和火星顺着光束方向喷出去
                        var bp = ev.pos.Value; var bd = ev.dir ?? Vector3.forward;
                        AddBlast(bp, 0.06f); AddDust(bp, 0.04f); shake = Mathf.Max(shake, 0.35f);
                        for (int i = 0; i < 16; i++) shards.Add(new Shard { p = bp, v = bd * Random.Range(0.3f, 0.8f) + Random.insideUnitSphere * 0.25f + Vector3.up * 0.2f, r = Random.rotation, spin = Random.insideUnitSphere * 16, s = new Vector3(0.008f, 0.0016f, 0.004f), life = Random.Range(0.35f, 0.6f), c = i % 3 == 0 ? Color.white : i % 3 == 1 ? new Color(1f, 0.45f, 0.8f) : new Color(0.4f, 0.95f, 1f) });
                    }
                    break;
                case "clap":
                    if (ev.pos.HasValue) { pow?.Show("smack", ev.pos.Value + Vector3.up * 0.05f); Sparks(ev.pos.Value, 14, new Color(1f, 0.85f, 0.3f), 0.35f); AddDust(ev.pos.Value, 0.03f); shake = Mathf.Max(shake, 0.2f); }
                    break;
                case "quake":
                    if (ev.pos.HasValue)
                    {
                        // 双手砸地：两道贴着桌面扩出去的震波 + 一圈尘 + 震屏 + 永久弹坑
                        quakes.Add((ev.pos.Value, ev.r, 0)); shake = Mathf.Max(shake, 0.7f);
                        AddCrater(ev.pos.Value, ev.r * 0.55f, true);
                        AddDust(ev.pos.Value + Vector3.up * 0.004f, 0.07f);
                        for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4; AddDust(ev.pos.Value + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * ev.r * 0.6f + Vector3.up * 0.004f, 0.03f); }
                        pow?.Show("boom", ev.pos.Value + Vector3.up * 0.1f);
                    }
                    break;
                case "fizzle": if (ev.pos.HasValue) { AddDust(ev.pos.Value, 0.018f); blobs.Add(ev.pos.Value, 0.02f, new Color(1f, 0.9f, 0.6f, 0.8f), 1); } break;
                case "leave": onLeave?.Invoke(ev.id); break;
                case "mech_warn" when ev.pos.HasValue: pow?.ShowText(Loc.T("机甲空降！"), game.headPos + cam0.forward * 0.6f + cam0.up * 0.07f, new Color(1f, 0.3f, 0.4f), 1.6f, 18, 2.6f, true); MonsterAudio.Play("sfx_star_up", null, 0.8f, 0.7f); break;
                case "mech_block":
                    onEnemyEvent?.Invoke(ev);
                    if (ev.pos.HasValue)
                    {
                        var mp = ev.pos.Value + Vector3.up * 0.05f;
                        rings.Add(mp, Quaternion.identity, Vector3.one * 0.085f, new Color(0.35f, 0.88f, 1f, 0.88f), 1);
                        Sparks(mp, 12, new Color(0.55f, 0.95f, 1f), 0.32f);
                        MonsterAudio.Play("sfx_clang", mp, 0.85f, 0.78f);
                        if (Time.time > mechBlockTold)
                        {
                            mechBlockTold = Time.time + 4.5f;
                            pow?.ShowText(Loc.T("架盾！双手砸地或砸楼破防"), mp + Vector3.up * 0.09f, new Color(0.45f, 0.95f, 1f), 1.4f, 13, 1.7f, true);
                        }
                    }
                    break;
                case "mech_fall": case "mech_land": case "mech_charge": case "mech_fizzle": case "mech_stagger": case "mech_break": case "mech_slam": onEnemyEvent?.Invoke(ev); break;
                case "mech_hurt":
                    onEnemyEvent?.Invoke(ev);
                    if (ev.pos.HasValue)
                    {
                        Sparks(ev.pos.Value, 18, new Color(0.45f, 0.95f, 1f), 0.42f);
                        Sparks(ev.pos.Value, 10, new Color(1f, 0.72f, 0.25f), 0.34f);
                        rings.Add(ev.pos.Value, Quaternion.identity, Vector3.one * 0.09f, new Color(0.35f, 0.92f, 1f, 0.9f), 1);
                        Shake(0.28f);
                    }
                    break;
                case "tower_piece":
                    // 最后一座塔还攥在手里：提醒把它扔掉（塔的残骸不落地，封印不算解除）
                    pow?.ShowText(Loc.T("把塔扔出去！"), game.headPos + cam0.forward * 0.55f + Vector3.down * 0.08f, new Color(0.45f, 1f, 0.95f), 2.6f, 14, 2.6f, true); break;
                case "nuke_abort":
                    // 塔全倒了，核弹失去引导：发动机熄火，弹体翻滚着掉下去摔碎
                    if (nukeModel && nukeModel.gameObject.activeSelf) { AddBlast(nukePos, 0.04f); MonsterAudio.Play("sfx_clang", nukePos, 0.8f, 0.7f); AddWreck(nukeModel, Vector3.up * 0.2f); nukeModel = null; }
                    break;
            }
        }

        // ═══════════ 胜利过程（11-13 用户：胜利不能一下子就结束，要有过程）═══════════
        // 逻辑层确认“塔真的全没了”之后发 seal_break，到真正结束（出结算）之间有 Cfg.WinShow 秒：
        //   0s    最后一座塔的塔基炸开一圈，三道青色冲击波贴着桌面一圈圈扩出去；眼前“封印解除！”；背景乐淡出、一声“断电 + 上扬和弦”；
        //   0.6s  广播：“封印塔全部失守……全员撤离”；每座塔的废墟上，被封住的能量化成光点螺旋着升上天；
        //   0.9s～ 追兵一辆接一辆撤走（飞的掉头飞远，地上的被一道光柱吊走）；牌子上的核打击倒计时换成“封印解除”、通缉星一颗颗熄灭；
        //   5.4s  结束，结算纸弹出来。
        public System.Action<int> onLeave;   // 追兵撤离（EnemyView 接：不变成残骸，而是飞走 / 被吊走）
        float winFx = -1; Vector3 winAt; bool winVo; float beamBlockTold, mechBlockTold;
        public Vector3 WinAt => winFx >= 0 ? winAt : game.city.zones[0].Center;   // 最后一座塔的位置（结局的熄灯从这里往外扩）
        public System.Func<Vector3, bool> powerOff;                              // 结局：这个位置已经断电了吗（电站的护盾罩跟着碎掉）
        static readonly Color SealCyan = new(0.35f, 1f, 0.95f), SealPink = new(1f, 0.45f, 0.8f);
        void OnSealBreak(Ev ev)
        {
            winFx = 0; winVo = false; winAt = ev.pos ?? game.city.zones[0].Center;
            MonsterAudio.Music(null);
            MonsterAudio.Play("sfx_win", null, 0.9f);
            AddBlast(winAt + Vector3.up * 0.03f, 0.09f); AddDust(winAt + Vector3.up * 0.004f, 0.09f);
            pow?.ShowText(Loc.T("封印解除！"), game.headPos + cam0.forward * 0.6f + cam0.up * 0.05f, SealCyan, 3.2f, 24, 3f, true);
        }
        readonly List<(Vector3 p, float r, float t)> quakes = new();
        void UpdateQuakes(float dt)
        {
            for (int i = quakes.Count - 1; i >= 0; i--)
            {
                var (p, r, t) = quakes[i]; t += dt; if (t > 0.7f) { quakes.RemoveAt(i); continue; }
                quakes[i] = (p, r, t);
                for (int j = 0; j < 2; j++)
                {
                    float x = (t - j * 0.12f) / 0.5f; if (x <= 0 || x >= 1) continue;
                    float rr = Mathf.Lerp(0.03f, r, 1 - (1 - x) * (1 - x));
                    var c = j == 0 ? new Color(0.95f, 0.85f, 0.7f) : new Color(0.85f, 0.2f, 0.55f); c.a = (1 - x) * 0.7f;
                    rings.Add(p + Vector3.up * (0.006f + j * 0.004f), Quaternion.identity, new Vector3(rr, rr * 0.12f, rr), c, 1);
                }
            }
        }
        void UpdateVictory(float dt)
        {
            if (winFx < 0) return;
            winFx += dt; float t = winFx;
            if (!winVo && t > 0.6f) { winVo = true; if (game.tut == null || VrLevels.On) MonsterAudio.Voice("win", true); }
            // 冲击波：扁平的光带贴着桌面扩出去，越远越淡
            for (int i = 0; i < 3; i++)
            {
                float k = (t - i * 0.35f) / 1.5f; if (k <= 0 || k >= 1) continue;
                float r = Mathf.Lerp(0.03f, 0.7f, 1 - (1 - k) * (1 - k));
                var c = i == 1 ? new Color(0.85f, 0.2f, 0.55f) : new Color(0.1f, 0.7f, 0.75f); c.a = (1 - k) * 0.6f;   // 特效着色器会把自发光提亮 1.6 倍：用深一档的颜色，不然发白
                rings.Add(winAt + Vector3.up * (0.01f + i * 0.004f), Quaternion.identity, new Vector3(r, r * 0.08f, r), c, 1);
            }
            // 废墟上升起的光点（4.4 秒，最后 0.8 秒淡出）
            float fade = Mathf.Clamp01((4.4f - t) / 0.8f) * Mathf.Clamp01(t / 0.4f);
            if (fade > 0)
                foreach (var tw in game.city.towers)
                    for (int j = 0; j < 5; j++)
                    {
                        float ph = Mathf.Repeat(t * 0.4f + j * 0.2f + tw.id * 0.13f, 1);
                        float a = ph * 8 + j * 1.26f + tw.id, rad = 0.012f + 0.03f * ph;
                        var p = tw.Base + new Vector3(Mathf.Cos(a) * rad, 0.01f + ph * 0.42f, Mathf.Sin(a) * rad);
                        var c = j % 2 == 0 ? SealCyan : SealPink; c.a = fade * (1 - ph * ph);
                        blobs.Add(p, 0.013f * (1 - ph * 0.5f), c, 1);
                    }
        }
        /// <summary>细长的一道光（EnemyView：把撤离的地面载具吊走）</summary>
        public void FxStreak(Vector3 p, float w, float h, Color c) => blobs.Add(p, Quaternion.identity, new Vector3(w, h, w), c, 1);
        public void FxRing(Vector3 p, float r, Color c) => rings.Add(p, Quaternion.identity, new Vector3(r, r * 0.3f, r), c, 1);
        // 机甲（MechRig）用的小特效接口
        public void FxRingQ(Vector3 p, Quaternion q, Vector3 s, Color c) => rings.Add(p, q, s, c, 1);
        public void FxBlob(Vector3 p, float s, Color c) => blobs.Add(p, s, c, 1);
        public void FxBox(Vector3 p, Quaternion q, Vector3 s, Color c, float glow) => boxes.Add(p, q, s, c, glow);
        public void FxCone(Vector3 p, Vector3 dir, float w, float len, Color c) => cones.Add(p, YTo(dir), new Vector3(w, len, w), c, 1);
        public void FxSmoke(Vector3 p, Vector3 vel, float size, float life, Color c) => puffs.Add(new Puff { pos = p, vel = vel, size = size, life = life, col = c, cartoon = true });
        public void Sparks(Vector3 p, int n, Color c, float speed)
        {
            for (int i = 0; i < n; i++) shards.Add(new Shard { p = p, v = Random.insideUnitSphere * speed + Vector3.up * speed * 0.4f, r = Random.rotation, spin = Random.insideUnitSphere * 14, s = new Vector3(0.007f, 0.0014f, 0.003f), life = Random.Range(0.3f, 0.5f), c = i % 3 == 0 ? Color.white : c });
        }
        public void Shake(float k) => shake = Mathf.Max(shake, k);
        /// <summary>一段光管（a → b，粗 w）：layer 0 白芯（不透明）、1 青色中层、2 粉色外层 —— 和能量波的光柱是同一套三层材质</summary>
        public void FxTube(Vector3 a, Vector3 b, float w, Color c, int layer)
        {
            if (beamCore == null) return;
            var d = b - a; float len = d.magnitude; if (len < 1e-5f) return;
            (layer == 0 ? beamCore : layer == 1 ? beamMid : beamOuter).Add(a, Quaternion.LookRotation(d / len, Mathf.Abs(d.y) > len * 0.95f ? Vector3.forward : Vector3.up), new Vector3(w, w, len), c, 1);
        }
        public void OverlayPulse(float a) => overlay?.Pulse(a);
        public float HeartBeat => overlay ? overlay.Beat : 0;   // 濒死时的心跳强度（记分牌、手背的生命条跟着跳）
        public bool NearDeath => overlay && overlay.NearDeath;
        public void Pow(string kind, Vector3 at) => pow?.Show(kind, at);
        public void PowText(string text, Vector3 at, Color c, float extra, float size, float scale) => pow?.ShowText(text, at, c, extra, size, scale, true);
        public System.Action<Ev> onEnemyEvent;   // 机甲的事件（空降 / 蓄力 / 格挡 / 破绽 / 挨打）交给 EnemyView

        static Building B(MonsterGame g, int id) => g.city.byId.TryGetValue(id, out var b) ? b : null;

        void OnCollapse(Ev ev)
        {
            var b = B(game, ev.id); var v = builder.View(ev.id);
            if (b == null || !v) return;
            PanicAt(b.Base, 0.12f + 0.06f * Mathf.Max(0, ev.from - ev.to));   // 12-14 楼塌了：附近的车慌了（GameViewPanic）
            // 12-20 拔楼或整栋归零时当帧立刻重烘合批块（now: true），消除旧楼幻影延迟滞留盖住钢筋地基导致“过一会才长出地基”的错觉
            builder.Detach(v, ev.to == 0 || ev.cause == "uproot"); builder.Unmerge(v);   // 还原成一层层的（下面要按层克隆、关掉）；改完再排队重新合（见 CityBuilder.Remerge）
            if (ev.to > 0) builder.QueueRemerge(v);
            int from = Mathf.Min(ev.from, v.storeys.Length), to = Mathf.Clamp(ev.to, 0, from);
            var go = new List<Transform>();
            for (int i = to; i < from; i++)
            {
                var s = v.storeys[i]; if (!s.gameObject.activeSelf) continue;
                go.Add(Clone(s));
                s.gameObject.SetActive(false);
            }
            // 独立楼顶（自建楼 / 塔）：跟着倒下去一份，原来的那份落到剩下的最高层上
            if (v.crown && v.crown.gameObject.activeSelf)
            {
                if (from >= b.maxH || go.Count > 0) go.Add(Clone(v.crown));
                v.crown.localPosition = new Vector3(v.crown.localPosition.x, b.TopH(to), v.crown.localPosition.z);
                v.crown.gameObject.SetActive(to > 0);
            }
            var sh = Shield(b.id);
            if (sh) { float H = MonsterGame.HeightOf(b); sh.transform.localPosition = new Vector3(0, H * 0.5f, 0); sh.transform.localScale = new Vector3(sh.transform.localScale.x, Mathf.Max(0.001f, H * 1.25f), sh.transform.localScale.z); }
            if (ev.cause == "uproot")
            {
                // 11-11：被拔起来的楼不能走“原地拍扁 → 碎掉”
                // 12-18 拔起大楼后原地保留厚重的最底层钢筋混凝土地基残基，并迸出钢筋扯断火星、冲击波环与浓尘
                var grp = new GameObject("Uprooted").transform; grp.SetParent(fxRoot, false);
                grp.SetPositionAndRotation(v.transform.position, v.transform.rotation);
                foreach (var t in go) t.SetParent(grp, true);
                uprooted[b.id] = grp;
                AddStump(b);
                AddDust(b.Base + Vector3.up * 0.006f, 0.04f + b.Foot * 0.35f);
                Sparks(b.Base + Vector3.up * 0.014f, 14, new Color(1f, 0.82f, 0.42f), 0.36f);
                rings.Add(b.Base + Vector3.up * 0.01f, Quaternion.identity, new Vector3(Mathf.Clamp(b.Foot * 1.4f, 0.05f, 0.14f), 0.015f, Mathf.Clamp(b.Foot * 1.4f, 0.05f, 0.14f)), new Color(0.95f, 0.85f, 0.65f, 0.85f), 1);
                handView?.Surge("both", 1f);
                MonsterAudio.Play("sfx_clang", b.Base, 0.55f, 0.65f);
                return;
            }
            var top = b.Base + Vector3.up * (b.TopH(to) + b.modH * 0.5f);
            AddDust(top, 0.035f + Mathf.Min(8, from - to) * 0.01f);
            // 12-20 无论剩余楼层克隆列表是否为空，只要整栋归零就必留钢筋混凝土地基，彻底杜绝光秃秃地块
            if (ev.to == 0) AddStump(b);
            else if (ev.to > 0) AddCutCap(b, ev.to);
            if (go.Count == 0) return;
            if (ev.dir.HasValue && from - to >= 2)
            {
                // 11-16 用户：大招扫过去以后每栋楼也要留下废墟，不要光秃秃 —— 整栋从地基倒下去的时候，瓦砾全落在倒过去的那一头，原来的地块是空的。
                // 现在连根倒的楼（to == 0，不管是被光束轰倒、被手横着扫倒还是被别的楼砸倒）：最底下一截（约三成，至少一层）留在原地塌成瓦砾堆，上面的才倒出去
                int keep = to == 0 && go.Count >= 2 ? Mathf.Clamp(Mathf.RoundToInt(go.Count * 0.3f), 1, go.Count - 1) : 0;
                if (keep > 0)
                {
                    var crownT = v.crown; var lower = new List<Transform>(); int si = 0;
                    for (int i = 0; i < go.Count && si < keep; i++) { lower.Add(go[i]); si++; }
                    go.RemoveRange(0, lower.Count);
                    Crumble(b, lower, null);
                }
                if (go.Count >= 1) Topple(b, v, go, to + keep, ev.dir.Value, ev.cause == "breath" ? 3.4f : 0.6f);   // 被大招轰倒的：一上来就带着很大的角速度（是被轰倒的，不是慢慢歪倒）
            }
            else Crumble(b, go, ev.dir);
            leaningBldgs.Remove(b.id);
            if (ev.to == 0)
            {
                // 钢筋地基已在上方 507 行当帧生成，此处不再重复删建，直接处理街道连锁与警报余波
                BreakStreetProps(b.Base, Mathf.Max(b.fw, b.fd) * 0.9f, ev.dir ?? Vector3.forward);
                float alarmR = VrLevels.On ? 0.65f : 0.35f;
                if (Traffic.TriggerCarAlarms(b.Base, alarmR, out var carPos) > 0 && Time.time > carAlarmAudioCd)
                {
                    carAlarmAudioCd = Time.time + 2.2f;
                    MonsterAudio.Play("sfx_horn", carPos, 0.24f, 2.15f);
                }
                if (b.kind == BuildingKind.House && Random.value < 0.22f)
                    AddSmallFire(b.Base + Vector3.up * 0.008f, Random.Range(6f, 10f));
                if (b.kind == BuildingKind.Station)
                {
                    AddOutage(b.Base, 0.65f * (VrLevels.On ? 1.6f : 1f), 999f);   // 12-18 电站被毁：周边整片街区瞬间停电
                    AddSmallFire(b.Base + Vector3.up * 0.008f, 10f);
                    MonsterAudio.Play("sfx_blackout", b.Base, 0.72f, 0.9f);
                }
            }
            else if (ev.to > 0)
            {
                MarkLayerDamage(b, ev.to - 1, 0.7f);   // 残存断口顶层碎窗灭灯 + 裂纹
            }
            if (ev.to == 0 && b.kind == BuildingKind.Tower) AddBlast(b.Base + Vector3.up * 0.02f, 0.1f);
        }

        // 教学兜底重建：各层重新显示，整栋从地里升起来（0.9 秒，略回弹），脚下扬尘
        readonly List<(Transform t, float age, Vector3 s0)> regrowing = new();
        void Regrow(int id)
        {
            var b = B(game, id); var v = builder.View(id); if (b == null || !v) return;
            builder.Unmerge(v);
            foreach (var st in v.storeys) st.gameObject.SetActive(true);
            if (v.crown) { v.crown.localPosition = new Vector3(v.crown.localPosition.x, b.TopH(b.maxH), v.crown.localPosition.z); v.crown.gameObject.SetActive(true); }
            var s0 = v.transform.localScale;
            foreach (var r in regrowing) if (r.t == v.transform) s0 = r.s0;   // 正在长的又被要求长一次：用原始缩放
            regrowing.RemoveAll(r => r.t == v.transform);
            v.transform.localScale = new Vector3(s0.x, 0.001f, s0.z);
            regrowing.Add((v.transform, 0, s0));
            AddDust(b.Base + Vector3.up * 0.004f, 0.05f);
        }
        void UpdateRegrow(float dt)
        {
            for (int i = regrowing.Count - 1; i >= 0; i--)
            {
                var (t, age, s0) = regrowing[i]; age += dt;
                float x = Mathf.Clamp01(age / 0.9f); const float c1 = 1.3f;
                float e = 1 + (c1 + 1) * Mathf.Pow(x - 1, 3) + c1 * Mathf.Pow(x - 1, 2);
                if (t) t.localScale = new Vector3(s0.x, Mathf.Max(0.001f, e) * s0.y, s0.z);
                if (x >= 1) { if (t) t.localScale = s0; regrowing.RemoveAt(i); } else regrowing[i] = (t, age, s0);
            }
        }

        Transform Clone(Transform s)
        {
            var c = Instantiate(s.gameObject, s.position, s.rotation, fxRoot).transform;
            c.localScale = s.lossyScale;
            c.gameObject.SetActive(true);
            foreach (var r in c.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = true;
            // 11-13 用户：烧黑的楼拿起来又变回原来的浅色 —— 烧黑是加在原楼零件上的“临时颜色”（MaterialPropertyBlock），复制物体时不会跟着走：逐个抄过去
            var src = s.GetComponentsInChildren<MeshRenderer>(true); var dst = c.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < src.Length && i < dst.Length; i++)
                if (src[i].HasPropertyBlock()) { src[i].GetPropertyBlock(mpb); dst[i].SetPropertyBlock(mpb); }
            return c;
        }

        void Topple(Building b, BuildingView v, List<Transform> parts, int to, Vector3 dir, float w0 = 0.6f)
        {
            var d = new Vector3(dir.x, 0, dir.z).normalized;
            // 12-20 告别“整栋纸板式侧翻”：以底面中心略偏受击向为枢纽，执行真实物理垂直解体/逐层错位崩碎坍塌
            BuildingFoot(b, out var bc, out _, out _);
            var pivot = new GameObject("Falling").transform; pivot.SetParent(fxRoot, false);
            pivot.position = new Vector3(bc.x, b.Base.y + b.TopH(to), bc.z);
            pivot.rotation = Quaternion.identity;
            foreach (var p in parts) p.SetParent(pivot, true);
            bool heavyTower = b.maxH >= 4 && parts.Count >= 2 && w0 <= 2f;
            float warnT = w0 > 2f ? 0f : (heavyTower ? 0.22f : 0.12f);
            float totalH = Mathf.Max(b.modH, b.TopH(to + parts.Count) - b.TopH(to));
            falling.Add(new Falling
            {
                pivot = pivot, baseRot = pivot.rotation, p0 = pivot.position,
                axis = Vector3.Cross(Vector3.up, d), dir = d, w = Mathf.Min(w0, 1.1f),
                b = b, n = parts.Count, storeys = parts, len = totalH,
                layerStep = Mathf.Max(0.015f, totalH / Mathf.Max(1, parts.Count)),
                warn = warnT
            });
            if (w0 <= 2f)
            {
                MonsterAudio.Play("sfx_creak", pivot.position, heavyTower ? 0.78f : 0.55f, heavyTower ? Random.Range(0.66f, 0.78f) : Random.Range(0.85f, 1.1f));
                EmitMaterialDebris(pivot.position, b.style, d, heavyTower ? 10 : 6);
            }
        }

        void UpdateFalling(float dt)
        {
            for (int i = falling.Count - 1; i >= 0; i--)
            {
                var F = falling[i];
                if (F.warn > 0)
                {
                    // 12-20 取消高频正弦原地瞎晃：改为单向沉重断裂顿挫（承重柱受压微缩下坐 + 顺打击方向平滑加速初倾 + 断口狂喷碎玻璃与尘爆）
                    float totalW = F.b.maxH >= 4 && F.n >= 2 ? 0.22f : 0.12f;
                    F.warn -= dt;
                    float u = 1f - Mathf.Clamp01(F.warn / Mathf.Max(0.05f, totalW));
                    float ease = u * u;
                    bool heavy = F.b.maxH >= 4 && F.n >= 2;
                    float preTilt = ease * (heavy ? 4.2f : 2.6f);
                    F.pivot.rotation = Quaternion.AngleAxis(preTilt, F.axis) * F.baseRot;
                    F.pivot.localScale = new Vector3(1f + ease * 0.03f, 1f - ease * 0.05f, 1f + ease * 0.03f);
                    if (Random.value < dt * (heavy ? 28f : 18f)) AddDust(F.pivot.position + Vector3.up * 0.01f, heavy ? 0.032f : 0.022f);
                    if (Random.value < dt * (heavy ? 18f : 10f)) EmitMaterialDebris(F.pivot.position + Vector3.up * 0.015f, F.b.style, F.dir, 3);
                    if (heavy && Random.value < dt * 14f) Sparks(F.pivot.position + Vector3.up * 0.012f, 4, new Color(1f, 0.78f, 0.35f), 0.28f);
                    continue;
                }
                // 12-20 真实重力加速逐层压溃解体（绝不下沉穿地、绝不纸板侧翻）：重力加速度沉重下坐，每压碎一层喷出大量真实建材碎块与碎玻璃雨
                F.brokenH += dt;
                float gy = F.b.zone.origin.y;
                if (F.pivot.position.y > gy + 0.005f)
                {
                    F.vy += 2.8f * dt;
                    float dropY = Mathf.Max(gy, F.pivot.position.y - F.vy * dt);
                    F.ang = Mathf.Min(0.24f, F.ang + (0.35f + F.vy * 0.45f) * dt);
                    F.pivot.SetPositionAndRotation(new Vector3(F.p0.x, dropY, F.p0.z) + F.dir * (F.ang * 0.06f), Quaternion.AngleAxis(F.ang * Mathf.Rad2Deg, F.axis) * F.baseRot);
                }
                while (F.storeys.Count > 0 && F.brokenH >= 0.065f)
                {
                    F.brokenH -= 0.065f;
                    var bot = F.storeys[0]; F.storeys.RemoveAt(0);
                    if (bot)
                    {
                        var bp = bot.position;
                        bot.SetParent(fxRoot, true);
                        Shatter(bot, F.b, F.dir * 0.14f + Vector3.up * 0.06f);
                        AddDust(new Vector3(bp.x, Mathf.Max(gy + 0.01f, bp.y), bp.z), 0.042f);
                        EmitMaterialDebris(bp, F.b.style, F.dir, 7);
                        MonsterAudio.Play("sfx_collapse", bp, 0.38f, Random.Range(0.82f, 1.08f));
                    }
                }
                if (F.storeys.Count > 0) continue;
                {
                    float half = Mathf.Max(F.b.fw, F.b.fd) * 0.65f;
                    var a = F.p0; a.y = gy; var b2 = a + F.dir * Mathf.Min(F.len * 0.25f, half * 1.4f); b2.y = gy;
                    FlattenCarsAlong(a, b2, half, F.b.zone);
                }
                pow?.Show("crash", F.p0 + Vector3.up * 0.06f);
                AddDust(new Vector3(F.p0.x, gy + 0.015f, F.p0.z), 0.055f + F.n * 0.008f);
                Destroy(F.pivot.gameObject);
                falling.RemoveAt(i);
            }
        }

        // 往下拍（11-10 用户：楼塌还是一层层的；地基没了上面几层还悬在天上 —— 原来每层各自压扁叠成一摞、再从下往上逐层碎）：
        // 被拍掉的那一截作为一个整体：0.12 秒被拍扁（压到 12%、略外鼓、微歪）→ 停 0.1 秒（看得出“被拍扁了”）→ 一次性整体碎成瓦砾堆 + 尘浪
        class Squash { public Transform pivot; public Building b; public Pile pile; public float t, tilt; public int n; public Vector3 tiltAxis; public Quaternion rot0; }
        readonly List<Squash> squashes = new();
        void Crumble(Building b, List<Transform> parts, Vector3? dir)
        {
            if (parts.Count == 0) return;
            float baseY = b.Base.y + b.TopH(b.h);   // 剩下那截楼的真实楼顶
            BuildingFoot(b, out var bc, out _, out _);
            var pivot = new GameObject("Squash").transform; pivot.SetParent(fxRoot, false);
            var v = builder.View(b.id);
            pivot.SetPositionAndRotation(new Vector3(bc.x, baseY, bc.z), v ? v.transform.rotation : Quaternion.identity);
            foreach (var t in parts) t.SetParent(pivot, true);
            var ax = Random.insideUnitSphere; ax.y = 0;
            squashes.Add(new Squash { pivot = pivot, rot0 = pivot.rotation, b = b, pile = PileFor(b, parts.Count, baseY), n = parts.Count, tilt = Random.Range(2f, 4f), tiltAxis = ax.sqrMagnitude > 1e-4f ? ax.normalized : Vector3.right });
        }
        void UpdateSquashes(float dt)
        {
            for (int i = squashes.Count - 1; i >= 0; i--)
            {
                var S = squashes[i];
                if (!S.pivot) { squashes.RemoveAt(i); continue; }
                float t0 = S.t; S.t += dt;
                float e = Mathf.Clamp01(S.t / 0.12f); e *= e;   // 加速压下去（像被一巴掌拍下）
                S.pivot.localScale = new Vector3(1 + 0.12f * e, Mathf.Lerp(1, 0.12f, e), 1 + 0.12f * e);
                S.pivot.rotation = Quaternion.AngleAxis(S.tilt * e, S.tiltAxis) * S.rot0;
                if (t0 < 0.12f && S.t >= 0.12f)
                {
                    if (S.pile != null && S.pile.c.y < S.b.zone.origin.y + 0.004f) FlattenCars(S.pile.c, S.pile.R * 1.05f, 6, false);   // 塌到地面的瓦砾堆盖住的车
                    // 拍到底的一刻：贴地一圈尘浪 + 轻微震屏
                    AddDust(S.pivot.position + Vector3.up * 0.003f, 0.05f + Mathf.Min(10, S.n) * 0.008f);
                    if (S.n >= 2) pow?.Show("smash", S.pivot.position + Vector3.up * 0.06f);
                    shake = Mathf.Max(shake, 0.25f);
                }
                if (S.t >= 0.22f)
                {
                    // 整体一次碎掉（瓦砾数按原来的层数，不按压扁后的体积）
                    int per = Mathf.Clamp(6 + S.n, 8, 14);
                    var kids = new List<Transform>(); foreach (Transform c in S.pivot) kids.Add(c);
                    foreach (var c in kids) { c.SetParent(fxRoot, true); Shatter(c, S.b, Vector3.zero, per, S.pile, false); }
                    Destroy(S.pivot.gameObject);
                    squashes.RemoveAt(i);
                }
            }
        }

        /// <summary>追兵残骸：整台翻滚着飞出去、落回所在城区的地面（飞出边缘就掉到真实地板），过几秒碎成几块残片</summary>
        public void AddWreck(Transform t, Vector3 vel, float life = -1)
        {
            t.SetParent(fxRoot, true);
            Zone z = null; float best = float.MaxValue;
            foreach (var q in game.city.zones) { float d = Mathf.Abs(t.position.y - q.origin.y); if (d < best) { best = d; z = q; } }
            pieces.Add(new Piece { t = t, vel = vel, spin = Random.insideUnitSphere * 8, floor = z != null && t.position.y > z.origin.y - 0.02f ? z.origin.y : 0, zone = z ?? game.city.zones[0], life = life > 0 ? life : 0.45f + Random.value * 0.25f, rs = t.GetComponentsInChildren<Renderer>() });
            AddDust(t.position, 0.03f);
        }

        void AddPiece(Transform t, Building b, Vector3 vel, Vector3 spin) => pieces.Add(NewPiece(t, b, vel, spin));
        Piece NewPiece(Transform t, Building b, Vector3 vel, Vector3 spin) =>
            new Piece { t = t, b = b, vel = vel, spin = spin, floor = b.zone.origin.y, zone = b.zone, life = 3.2f + Random.value, rs = t.GetComponentsInChildren<Renderer>() };

        static Bounds Bounds(Piece P)
        {
            Bounds bb = default; bool any = false;
            if (P.rs != null) foreach (var r in P.rs) { if (!r) continue; if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
            return any ? bb : new Bounds(P.t.position, Vector3.zero);
        }
        /// <summary>12-18 建筑真实占地中心与半宽/半深（用 bodyW/bodyD + bodyOff，不再误用地块尺寸 fw/fd）</summary>
        public static void BuildingFoot(Building b, out Vector3 center, out float hw, out float hd)
        {
            hw = (b.bodyW > 0.001f ? b.bodyW : b.fw) * 0.5f;
            hd = (b.bodyD > 0.001f ? b.bodyD : b.fd) * 0.5f;
            center = b.Base + b.zone.v * b.bodyOff;
        }
        /// <summary>某点下方能托住碎块的高度：城区地面（出了城区就是真实地板 0），以及还立着的楼体真实屋面</summary>
        float Support(Zone z, Vector3 p, float floor) => SupportInfo(z, p, floor, out _, out _, out _, out _);
        float SupportInfo(Zone z, Vector3 p, float floor, out Building host, out Vector3 hc, out float hw, out float hd)
        {
            float f = FloorAt(z, p, floor); host = null; hc = default; hw = hd = 0;
            if (z == null) return f;
            foreach (var b in game.city.buildings)
            {
                if (b.h <= 0 || b.zone != z) continue;
                BuildingFoot(b, out var bc, out float bhw, out float bhd);
                var d = p - bc;
                if (Mathf.Abs(Vector3.Dot(d, z.u)) < bhw && Mathf.Abs(Vector3.Dot(d, z.v)) < bhd)
                {
                    float ry = RoofY(b, p);
                    if (ry > f) { f = ry; host = b; hc = bc; hw = bhw; hd = bhd; }
                }
            }
            return f;
        }

        // 11-13 用户：还有个别瓦砾悬在空中 —— 落在完好的楼上时，原来按“楼的最高点”停（最高点含天线、尖顶、楼顶招牌；尖顶摩天楼的最高点比屋面高十几厘米），
        // 瓦砾就悬在屋面上方。现在按真实屋面算：取最上面那一层模型里“朝上的面积最大的那个高度”当屋面（缓存，每种模型算一次）；
        // 落点在屋面范围以外（退台的外圈）就落到这一层的底（下面一层的顶）。被拍掉一截的楼顶是平的切面，照旧按层高算。
        readonly Dictionary<Mesh, (float y, Rect r)> decks = new();
        public float RoofY(Building b, Vector3 p)
        {
            float cut = b.Base.y + b.TopH(b.h);
            var v = builder.View(b.id);
            if (!v || v.storeys == null || b.h < 1 || b.h > v.storeys.Length) return cut;
            if (b.h < b.maxH && b.kind == BuildingKind.House) return cut;      // 切面：平的
            var st = v.storeys[b.h - 1]; if (!st) return cut;
            var mf = st.GetComponentInChildren<MeshFilter>(true); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return cut;
            if (!decks.TryGetValue(mf.sharedMesh, out var dk)) decks[mf.sharedMesh] = dk = Deck(mf.sharedMesh);
            float below = b.Base.y + b.TopH(b.h - 1);
            if (dk.r.width <= 0) return Mathf.Min(cut, below + 0.002f);
            var lp = mf.transform.InverseTransformPoint(p);
            if (lp.x < dk.r.xMin || lp.x > dk.r.xMax || lp.z < dk.r.yMin || lp.z > dk.r.yMax) return below;
            return Mathf.Clamp(mf.transform.TransformPoint(new Vector3(lp.x, dk.y, lp.z)).y, below, cut);
        }
        /// <summary>模型里朝上的面按高度分 40 档累计面积，面积最大的那一档 = 屋面；返回它的高度和水平范围（模型本地坐标）</summary>
        static (float y, Rect r) Deck(Mesh m)
        {
            var V = m.vertices; var T = m.triangles; var bb = m.bounds;
            if (bb.size.y < 1e-6f) return (bb.max.y, Rect.MinMaxRect(bb.min.x, bb.min.z, bb.max.x, bb.max.z));
            const int N = 40; var area = new float[N + 1];
            int Bin(float y) => Mathf.Clamp(Mathf.RoundToInt((y - bb.min.y) / bb.size.y * N), 0, N);
            for (int i = 0; i < T.Length; i += 3)
            {
                Vector3 a = V[T[i]], b = V[T[i + 1]], c = V[T[i + 2]]; var n = Vector3.Cross(b - a, c - a); float ar = n.magnitude * 0.5f;
                if (ar < 1e-10f || n.y / (ar * 2) < 0.9f) continue;
                area[Bin((a.y + b.y + c.y) / 3)] += ar;
            }
            int best = -1; for (int k = 1; k <= N; k++) if (area[k] > 0 && (best < 0 || area[k] > area[best] * 1.0001f)) best = k;   // 第 0 档是模型的底面，不算
            if (best < 0) return (bb.max.y, new Rect(0, 0, 0, 0));
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, ys = 0; int cnt = 0;
            for (int i = 0; i < T.Length; i += 3)
            {
                Vector3 a = V[T[i]], b = V[T[i + 1]], c = V[T[i + 2]]; var n = Vector3.Cross(b - a, c - a); float ar = n.magnitude * 0.5f;
                if (ar < 1e-10f || n.y / (ar * 2) < 0.9f || Bin((a.y + b.y + c.y) / 3) != best) continue;
                foreach (var q in new[] { a, b, c }) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.z); z1 = Mathf.Max(z1, q.z); ys += q.y; cnt++; }
            }
            return (ys / Mathf.Max(1, cnt), Rect.MinMaxRect(x0, z0, x1, z1));
        }

        static Color BuildingTint(Building b) => b.kind == BuildingKind.Tower ? Color.Lerp(b.color, Color.gray, 0.5f) : b.style switch
        {
            Style.Brick => new Color(0.62f, 0.36f, 0.3f), Style.Glass or Style.Modern or Style.Spire => new Color(0.55f, 0.62f, 0.7f),
            Style.Deco or Style.Condo => new Color(0.86f, 0.8f, 0.7f), Style.Warehouse => new Color(0.6f, 0.58f, 0.52f), _ => new Color(0.75f, 0.72f, 0.68f),
        };

        /// <summary>落点：还在原来的家具面上就落在面上，飞出边缘就掉到真实地板（y=0）</summary>
        static float FloorAt(Zone z, Vector3 p, float floor)
        {
            if (floor <= 0.001f) return 0;
            var d = p - z.origin; float a = Vector3.Dot(d, z.u), bb = Vector3.Dot(d, z.v);
            return a >= 0 && a <= z.w && bb >= 0 && bb <= z.h && z.LandNear(p, 0.01f) ? floor : 0;
        }

        void UpdatePieces(float dt)
        {
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var P = pieces[i]; P.age += dt;
                if (!P.t) { pieces.RemoveAt(i); continue; }
                if (!P.rest)
                {
                    P.vel += Vector3.up * (-2.6f * dt);
                    var pp0 = P.t.position; var pp1 = pp0 + P.vel * dt;
                    if (game.barrier != null && game.barrier.Bounce(pp0, ref pp1, ref P.vel, out var wph)) { P.spin *= 0.5f; BarrierTouch(wph, 0.4f, false); }   // 12-14 崩出去的碎块 / 残骸碰到 VR 屏障：弹回来落在边界里
                    P.t.position = pp1;
                    P.t.rotation = Quaternion.Euler(P.spin * (dt * Mathf.Rad2Deg)) * P.t.rotation;
                    float f = FloorAt(P.zone, P.t.position, P.floor);
                    if (f < P.floor) P.floor = f;
                    float sup = Support(P.zone, P.t.position, P.floor);
                    float minY = Bounds(P).min.y;
                    // 按真实包围盒落地：最低点碰到地面 / 楼顶就托住（不插进地里、不穿进别的楼）
                    if (minY < sup + 0.0005f && P.vel.y < 0)
                    {
                        P.t.position += Vector3.up * (sup + 0.0005f - minY);
                        P.vel *= 0.3f; P.spin *= 0.3f;
                        if (P.vel.magnitude < 0.03f) P.rest = true; else P.vel.y = -P.vel.y * 0.25f;
                    }
                }
                // 到时间不再缩小消失：在原地碎成几块瓦砾 + 一小团尘（追兵残骸等）
                if (P.age > P.life) { pieces.RemoveAt(i); Shatter(P.t, P.b, Vector3.zero, P.b == null ? 4 : 0); }
            }
            if (pieces.Count > 120) { for (int i = 0; i < pieces.Count - 120; i++) if (pieces[i].t) Shatter(pieces[i].t, pieces[i].b, Vector3.zero, 3); pieces.RemoveRange(0, pieces.Count - 120); }
            UpdateSquashes(dt);
            UpdateRubble(dt);
        }

        // ═══════════ 瓦砾：楼碎掉以后留在原地的一堆块（11-09 用户：不要缩小消失）═══════════
        // 一块 = 实例化的方块（几百块也只要几次绘制）；落定后平躺在地面 / 楼顶上（只留一点歪斜，不插进地里），
        // 躺在楼顶上的，下面的楼被拆了就重新往下掉。最多留 2400 块（超出时去掉最早的）。
        // 11-09 第二版（逐帧看过：第一版是一色米白小方块平铺一层，像方糖；瓦砾和烟共用透明材质，没有深度、发虚）：
        //   · 瓦砾不透明、写深度（rubMat：同一个 FxPuff，混合方式改属性）；
        //   · 一栋楼碎掉 = 一座“瓦砾堆”（Pile）：中间高、四周低（落定高度按到堆心的距离），底下垫一个低矮土丘（Mound）把缝补上；
        //   · 颜色 = 楼的主色深浅变化 6 成 + 混凝土灰 2.5 成 + 深色窗框 / 玻璃 1.5 成；形状 = 扁石板 + 长梁 + 不规则碎块。
        class Rub { public Matrix4x4 m; public bool hasM; public Vector3 p, v, s, spin; public Quaternion r; public Zone z; public Color c; public float floor, check, gone; public bool rest, chunk; public Pile pile; }
        // 12-17 用户（图 4）：塌下来的瓦砾悬在空中、上面那截塌的范围比下面楼还大。原因两条：
        //   ① 堆在剩下的楼顶上时按“长边一半”画圆 —— 长方形楼的窄边外圆伸出去一截，块躺在圆上 = 悬空（下面楼还在，也不会再掉）；
        //   ② 块的落定高度是一个比土丘高的抛物面，块和土丘之间有缝。
        // 现在：堆 = 跟楼朝向对齐的椭球（u / v 两个半轴 a / b、高 H），土丘就是这个椭球，块落定高度 = 椭球表面（略陷进去）；
        //   堆在楼顶上时半轴 = 楼顶的 0.78，绝不出楼顶；块的出生点也夹在堆的范围里，往外崩的速度小。
        class Pile
        {
            public Vector3 c, u = Vector3.right, v = Vector3.forward; public float a, b, H; public bool up;
            public float R => Mathf.Max(a, b);
            /// <summary>p 处堆面相对堆底的高度；出了堆的范围返回 -1</summary>
            public float Surf(Vector3 p)
            {
                var d = p - c; float x = Vector3.Dot(d, u) / a, z = Vector3.Dot(d, v) / b, q = x * x + z * z;
                return q >= 1 ? -1 : H * Mathf.Sqrt(1 - q);
            }
            /// <summary>把一个点的水平位置夹进堆的范围（k = 占半轴的比例）</summary>
            public Vector3 Clamp(Vector3 p, float k)
            {
                var d = p - c; float x = Vector3.Dot(d, u) / a, z = Vector3.Dot(d, v) / b, q = Mathf.Sqrt(x * x + z * z);
                if (q > k) { x *= k / q; z *= k / q; }
                return new Vector3(c.x, p.y, c.z) + u * (x * a) + v * (z * b);
            }
        }
        class Mound { public Vector3 p; public Vector3 s; public Quaternion r; public Color c; public float age, vy, check; public Zone z; }
        readonly List<Rub> rubs = new();
        readonly List<Mound> mounds = new();
        readonly List<FxBatch> rubBatches = new(), chunkBatches = new();
        FxBatch moundBatch; Material rubMat;
        const int RubMax = 5600, MoundMax = 120;   // 12-20 配合多片 FxBatch 扩大真建材废墟碎块容量，同时压低并收紧底层薄尘土丘告别大灰泥土堆

        Material RubMat()
        {
            if (rubMat) return rubMat;
            rubMat = new Material(Shader.Find("Monster/FxPuff")) { enableInstancing = true, name = "rubble", renderQueue = 2450 };
            rubMat.SetFloat("_SrcBlend", 1); rubMat.SetFloat("_DstBlend", 0); rubMat.SetFloat("_ZWrite", 1);
            return rubMat;
        }

        /// <summary>一栋楼被拍扁时的瓦砾堆：按真实楼体占地（bodyW/bodyD + bodyOff）定位，堆在楼顶时严格收窄到真实楼顶 68% 以内绝不超界</summary>
        Pile PileFor(Building b, int storeys, float y)
        {
            BuildingFoot(b, out var bc, out float hw, out float hd);
            bool up = y > b.zone.origin.y + 0.002f;   // 堆在剩下的楼顶上：严格收进真实楼体屋面内，绝不出边缘
            float k = up ? 0.68f : 0.96f;
            float a = hw * k + (up ? 0 : 0.002f), bb = hd * k + (up ? 0 : 0.002f);
            float H = Mathf.Clamp(Mathf.Min(5, storeys) * b.modH * (up ? 0.28f : 0.4f), 0.004f, Mathf.Min(a, bb) * (up ? 0.4f : 0.65f));
            var pile = new Pile { c = new Vector3(bc.x, y, bc.z), u = b.zone.u, v = b.zone.v, a = a, b = bb, H = H, up = up };
            if (!up || (a > 0.01f && bb > 0.01f)) AddMound(pile, BuildingTint(b));
            return pile;
        }

        void AddMound(Pile P, Color tint)
        {
            var c = Color.Lerp(tint, new Color(0.36f, 0.34f, 0.34f), 0.6f) * 0.72f; c.a = 1;   // 比瓦砾暗：只当堆底的阴影和填缝
            var fwd = P.v; fwd.y = 0; if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            // 12-18 土丘改用平底上半球（Dome：y ∈ [0, 0.5]），s.y = P.H * 2 恰好高出支撑面 P.H，绝不再从楼顶垂出下半球！
            var z = NearestZone(P.c);
            float gy = z != null ? z.origin.y : 0;
            Vector3 mp = P.c; float pa = P.a, pb = P.b, pH = P.H;
            // 二次安全校验：若土丘落点在某栋楼顶上，必须完全收进该楼真实屋面以内，否则直接改落地面
            float sup = SupportInfo(z, mp, gy, out var host, out var hc, out float hhw, out float hhd);
            if (sup > gy + 0.003f && host != null)
            {
                mp.y = sup;
                float maxA = hhw * 0.72f, maxB = hhd * 0.72f;
                pa = Mathf.Min(pa, maxA); pb = Mathf.Min(pb, maxB);
                pH = Mathf.Min(pH, Mathf.Min(pa, pb) * 0.42f);
                // 把土丘中心夹进屋面安全区（离屋面四边至少留出自身半轴 + 2mm）
                var d = mp - hc;
                float du = Mathf.Clamp(Vector3.Dot(d, z.u), -Mathf.Max(0, hhw - pa - 0.002f), Mathf.Max(0, hhw - pa - 0.002f));
                float dv = Mathf.Clamp(Vector3.Dot(d, z.v), -Mathf.Max(0, hhd - pb - 0.002f), Mathf.Max(0, hhd - pb - 0.002f));
                mp = new Vector3(hc.x, sup, hc.z) + z.u * du + z.v * dv;
                fwd = z.v; fwd.y = 0; if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
                if (pa < 0.008f || pb < 0.008f) return;   // 屋面太窄放不下土丘：只留瓦砾碎块（超出边沿的自动滑落地面）
            }
            else
            {
                mp.y = gy;
                // 12-20 彻底告别“横贯马路的巨大光滑灰土堆”：大幅收窄压薄底层垫层，只作为隐约暗色粉尘底衬，由上方丰富真实建材残片担纲主体
                float cap = VrLevels.On ? 0.068f : 0.045f;
                pa = Mathf.Min(pa * 0.68f, cap); pb = Mathf.Min(pb * 0.68f, cap);
                pH = Mathf.Min(pH * 0.40f, Mathf.Min(pa, pb) * 0.24f);
                c = Color.Lerp(c, new Color(0.20f, 0.19f, 0.22f, 1f), 0.45f);
            }
            mounds.Add(new Mound { p = mp, s = new Vector3(pa * 2, pH * 2, pb * 2), r = Quaternion.LookRotation(fwd.normalized, Vector3.up), c = c, z = z, check = 0.25f });
            if (mounds.Count > MoundMax) mounds.RemoveAt(0);
        }

        static Color RubColor(Color tint, int matType = 0)
        {
            // 12-20 真实建筑材料配色：0=外墙预制板/水泥 1=红砖墙体 2=蓝青碎玻璃幕墙 3=暗钢梁/铝窗框 4=浅灰机电管道/空调外壳
            Color c = matType switch
            {
                1 => new Color(0.60f, 0.30f, 0.24f) * Random.Range(0.82f, 1.08f),
                2 => new Color(0.32f, 0.56f, 0.68f) * Random.Range(0.88f, 1.15f),
                3 => new Color(0.21f, 0.22f, 0.27f) * Random.Range(0.85f, 1.10f),
                4 => new Color(0.66f, 0.67f, 0.70f) * Random.Range(0.86f, 1.06f),
                _ => Random.value < 0.62f ? tint * Random.Range(0.76f, 1.08f) : new Color(0.54f, 0.52f, 0.51f) * Random.Range(0.82f, 1.06f),
            };
            c.a = 1; return c;
        }

        /// <summary>把一截楼（或残骸）碎成瓦砾：按它的包围盒体积撒块，原物体删掉。pile 为空时按这截的包围盒自己堆一小堆</summary>
        void Shatter(Transform t, Building b, Vector3 push, int n = 0, Pile pile = null, bool dust = true) => ShatterCore(t, b, null, push, n, pile, dust);
        void ShatterTinted(Transform t, Color tint, Vector3 push, int n, Pile pile) => ShatterCore(t, null, tint, push, n, pile, true);
        void ShatterCore(Transform t, Building b, Color? tint0, Vector3 push, int n, Pile pile, bool dust)
        {
            if (!t) return;
            Bounds bb = default; bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (!r.enabled) continue; if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
            Destroy(t.gameObject);
            if (!any) return;
            var z = b != null ? b.zone : NearestZone(bb.center);
            var tint = tint0 ?? (b != null ? BuildingTint(b) : new Color(0.3f, 0.3f, 0.34f));
            float char_ = b != null ? burnt.GetValueOrDefault(b.id) : 0;   // 烧过的楼：瓦砾、土堆也发黑（举一反三：不只是拿起来的那份）
            if (char_ > 0) tint = Color.Lerp(tint, new Color(0.14f, 0.12f, 0.12f), char_ * 0.8f);
            var ext = bb.extents;
            float floor0 = FloorAt(z, bb.center, z != null ? z.origin.y : 0);
            // 12-09：落在城外真实地板上的（主要是在玩家头边被打下来的无人机残骸）原来永久留着，玩家脚边越积越多成一大片“散点”。
            // 现在城外地板上的瓦砾落定后躺 3～5 秒，再慢慢缩小消失（城里的废墟照旧保留）
            bool offCity = floor0 < 0.001f;
            if (pile == null)
            {
                // 12-18 侧倒 / 残骸碎裂：先查落点支撑面；若刚好落在某栋矮楼顶上，严格收窄进矮楼真实屋面，不按大包围盒建悬空大土丘
                float sup0 = SupportInfo(z, bb.center, floor0, out var host0, out var hc0, out float hhw0, out float hhd0);
                float maxR = VrLevels.On ? 0.14f : 0.08f;
                float pa = Mathf.Min(ext.x * 0.75f + 0.003f, maxR), pb = Mathf.Min(ext.z * 0.75f + 0.003f, maxR);
                if (sup0 > floor0 + 0.003f && host0 != null)
                {
                    pa = Mathf.Min(pa, hhw0 * 0.65f); pb = Mathf.Min(pb, hhd0 * 0.65f);
                    float H = Mathf.Clamp(ext.y * 0.25f, 0.003f, Mathf.Min(pa, pb) * 0.38f);
                    pile = new Pile { c = new Vector3(hc0.x, sup0, hc0.z), u = z.u, v = z.v, a = pa, b = pb, H = H, up = true };
                    if (b != null && pa > 0.01f && pb > 0.01f) AddMound(pile, tint);
                }
                else
                {
                    float H = Mathf.Clamp(ext.y * 0.42f, 0.003f, Mathf.Min(pa, pb) * 0.55f);
                    pile = new Pile { c = new Vector3(bb.center.x, floor0, bb.center.z), u = z != null ? z.u : Vector3.right, v = z != null ? z.v : Vector3.forward, a = pa, b = pb, H = H, up = false };
                    if (b != null && !offCity) AddMound(pile, tint);
                }
            }
            // 12-20 丰富真实建筑材料废墟：大块折断楼板/外墙板 + 暗钢工字梁/折断钢筋 + 红砖块 + 青蓝碎玻璃片 + 机电管道箱 + 混凝土碎石
            float unit = Mathf.Clamp(Mathf.Min(ext.x, ext.z) * 0.34f, 0.003f, 0.022f);
            if (n <= 0) n = Mathf.Clamp(Mathf.RoundToInt(ext.x * ext.y * ext.z * 11f / (unit * unit * unit) * 0.14f), 14, 24);
            for (int k = 0; k < n; k++)
            {
                var p = bb.center + Vector3.Scale(ext, new Vector3(Random.Range(-0.85f, 0.85f), Random.Range(-0.6f, 0.6f), Random.Range(-0.85f, 0.85f)));
                if (pile != null) p = pile.Clamp(p, 0.92f);
                var out_ = p - bb.center; out_.y = 0;
                float outV = pile != null && pile.up ? Random.Range(0.003f, 0.015f) : Random.Range(0.025f, 0.105f);
                float sz = unit * Random.Range(0.55f, 1.38f), kind = Random.value;
                Vector3 sc; int matType; bool isChunk = false;
                if (kind < 0.32f)
                {   // 1) 折断预制楼板 / 外墙残片（大薄板）
                    sc = new Vector3(sz * Random.Range(1.25f, 1.95f), sz * Random.Range(0.16f, 0.28f), sz * Random.Range(0.95f, 1.50f));
                    matType = 0;
                }
                else if (kind < 0.52f)
                {   // 2) 暗钢工字梁 / 扭曲深色金属窗框条（细长结构件）
                    sc = new Vector3(sz * Random.Range(0.14f, 0.24f), sz * Random.Range(0.14f, 0.24f), sz * Random.Range(2.1f, 3.4f));
                    matType = 3;
                }
                else if (kind < 0.68f)
                {   // 3) 青蓝反光碎玻璃幕墙片（轻薄锐片）
                    sc = new Vector3(sz * Random.Range(0.75f, 1.25f), sz * 0.08f, sz * Random.Range(0.60f, 1.05f));
                    matType = 2;
                }
                else if (kind < 0.82f)
                {   // 4) 红砖碎垛 / 砖石块
                    sc = new Vector3(sz * Random.Range(0.65f, 1.05f), sz * Random.Range(0.35f, 0.55f), sz * Random.Range(0.45f, 0.72f));
                    matType = 1;
                }
                else if (kind < 0.91f)
                {   // 5) 屋顶空调外机 / 浅灰通风管道残件
                    sc = new Vector3(sz * Random.Range(0.55f, 0.85f), sz * Random.Range(0.42f, 0.65f), sz * Random.Range(0.95f, 1.65f));
                    matType = 4;
                }
                else
                {   // 6) 棱角混凝土碎石块
                    sc = Vector3.one * sz * Random.Range(0.65f, 1.05f);
                    matType = 0; isChunk = true;
                }
                rubs.Add(new Rub
                {
                    p = p, s = sc, r = Random.rotation, chunk = isChunk, pile = pile,
                    v = push + out_.normalized * outV + Vector3.up * Random.Range(0.0f, pile != null && pile.up ? 0.03f : 0.09f),
                    spin = Random.insideUnitSphere * 7.5f, z = z, c = Color.Lerp(RubColor(tint, matType), new Color(0.14f, 0.12f, 0.12f), char_ * 0.7f), floor = floor0, check = Random.value * 0.3f, gone = offCity ? Random.Range(3f, 5f) : 0,
                });
            }
            if (rubs.Count > RubMax) rubs.RemoveRange(0, rubs.Count - RubMax);
            if (dust) AddDust(new Vector3(bb.center.x, floor0, bb.center.z), Mathf.Clamp(Mathf.Max(ext.x, ext.z) * 1.2f, 0.012f, 0.04f));
        }
        Zone NearestZone(Vector3 p)
        {
            Zone best = game.city.zones[0]; float bd = float.MaxValue;
            foreach (var q in game.city.zones) { float d = Mathf.Abs(p.y - q.origin.y); if (d < bd) { bd = d; best = q; } }
            return best;
        }

        void UpdateRubble(float dt)
        {
            int bi = 0, ci = 0;
            for (int i = 0; i < rubs.Count; i++)
            {
                var r = rubs[i];
                if (r.gone > 0 && r.rest)
                {
                    r.gone -= dt;
                    if (r.gone < 1.2f) { r.s *= Mathf.Exp(-dt * 3.5f); r.hasM = false; }
                    if (r.gone <= 0 || r.s.x < 0.0005f) { rubs.RemoveAt(i); i--; continue; }
                }
                if (r.rest)
                {
                    // 躺在楼顶上的：每 0.3 秒看一下下面还托不托得住
                    r.check -= dt;
                    if (r.check <= 0)
                    {
                        r.check = 0.3f;
                        if (r.floor > (r.z != null ? r.z.origin.y : 0) + 0.002f && Support(r.z, r.p, r.z != null ? r.z.origin.y : 0) < r.floor - 0.002f)
                        {
                            // 11-10 用户：上半截塌了瓦砾堆在剩下的楼顶，下半截再塌，瓦砾还悬在原高度 —— 原因是重新下落时还按旧堆的高度停。
                            // 托不住就掉，并且丢掉旧堆（旧堆的高度已经不存在了），落到新的支撑面上
                            r.rest = false; r.hasM = false; r.v = Vector3.zero; r.pile = null;
                        }
                    }
                }
                else
                {
                    r.v += Vector3.up * (-2.6f * dt); var rp1 = r.p + r.v * dt;
                    if (game.barrier != null && game.barrier.Bounce(r.p, ref rp1, ref r.v, out var rwh)) BarrierTouch(rwh, 0.15f, false);   // 12-14 瓦砾也不飞出 VR 屏障
                    r.p = rp1; r.r = Quaternion.Euler(r.spin * (dt * Mathf.Rad2Deg)) * r.r;
                    float sup = r.z != null ? Support(r.z, r.p, r.z.origin.y) : 0;
                    // 瓦砾堆：躺在土丘（椭球）表面上，略陷进去一点 → 块和土丘之间没有缝
                    float pileY = sup;
                    if (r.pile != null)
                    {
                        float hs = r.pile.Surf(r.p);
                        if (hs > 0 && Mathf.Abs(sup - r.pile.c.y) < 0.003f) pileY = Mathf.Max(sup, r.pile.c.y + hs * Random.Range(0.8f, 0.97f));
                    }
                    if (r.p.y - r.s.y * 0.5f < pileY && r.v.y < 0)
                    {
                        // 12-18 边缘滑落检查：若停在楼顶上，四角之一悬在楼顶边缘之外就滑落到地面，绝不悬空挂在屋檐边
                        float gy = r.z != null ? r.z.origin.y : 0;
                        if (r.z != null && sup > gy + 0.003f)
                        {
                            float pad = Mathf.Max(r.s.x, r.s.z) * 0.48f;
                            Vector3 slip = Vector3.zero;
                            foreach (var off in new[] { new Vector3(pad, 0, 0), new Vector3(-pad, 0, 0), new Vector3(0, 0, pad), new Vector3(0, 0, -pad) })
                                if (Support(r.z, r.p + off, gy) < sup - 0.005f) slip += off;
                            if (slip.sqrMagnitude > 1e-8f)
                            {
                                r.pile = null;
                                r.v = slip.normalized * 0.09f + Vector3.down * 0.06f;
                                r.p += slip.normalized * (pad * 0.6f);
                                goto SkipRest;
                            }
                        }
                        // 落定：大致平躺（石板最多歪 18°，碎块随意），底面贴在堆面 / 地面 / 楼顶上
                        r.floor = sup; r.rest = true;
                        if (sup < 0.001f && r.gone <= 0) r.gone = Random.Range(3f, 5f);   // 落在城外真实地板上的（崩飞出城的碎块、火星、树叶）同样躺一会儿就消失
                        r.r = r.chunk ? Random.rotation : Quaternion.Euler(Random.Range(-18f, 18f), Random.Range(0f, 360f), Random.Range(-18f, 18f));
                        r.p.y = pileY + r.s.y * 0.35f;
                    }
                    SkipRest: ;
                }
                // 落定的瓦砾不再动：矩阵算一次存起来（原来 2400 块每帧各重算一次，是“碎块”这一段耗时的大头）
                if (r.rest && !r.hasM) { r.m = Matrix4x4.TRS(r.p, r.r, r.s); r.hasM = true; }
                if (r.chunk)
                {
                    if (ci / 1000 >= chunkBatches.Count) chunkBatches.Add(new FxBatch(FxBatch.Blob(), RubMat()));
                    if (r.hasM) chunkBatches[ci / 1000].AddM(r.m, r.c); else chunkBatches[ci / 1000].Add(r.p, r.r, r.s, r.c); ci++;
                }
                else
                {
                    if (bi / 1000 >= rubBatches.Count) rubBatches.Add(new FxBatch(FxBatch.Box(), RubMat()));
                    if (r.hasM) rubBatches[bi / 1000].AddM(r.m, r.c); else rubBatches[bi / 1000].Add(r.p, r.r, r.s, r.c); bi++;
                }
            }
            // 土丘：0.35 秒从支撑面拱起来（平底上半球 Dome），之后贴在真实支撑面内
            if (mounds.Count > 0)
            {
                moundBatch ??= new FxBatch(FxBatch.Dome(), RubMat());
                for (int mi = mounds.Count - 1; mi >= 0; mi--)
                {
                    var m = mounds[mi];
                    // 土丘同样：下面的楼没了就往下掉（重力），落到新的支撑面；若落在楼顶则复检四边不超界
                    m.check -= dt;
                    if (m.check <= 0 || m.vy != 0)
                    {
                        m.check = 0.06f;
                        float gy = m.z != null ? m.z.origin.y : 0;
                        float sup = SupportInfo(m.z, m.p, gy, out var host, out var hc, out float hhw, out float hhd);
                        if (sup > gy + 0.003f && host != null)
                        {
                            // 若下面支撑楼顶比当前土丘窄：直接把土丘收窄进屋面安全区（绝不伸出下面楼房面积）
                            float maxW = hhw * 1.44f, maxD = hhd * 1.44f;
                            if (m.s.x > maxW || m.s.z > maxD)
                            {
                                m.s.x = Mathf.Min(m.s.x, maxW); m.s.z = Mathf.Min(m.s.z, maxD);
                                m.s.y = Mathf.Min(m.s.y, Mathf.Min(m.s.x, m.s.z) * 0.42f);
                            }
                            float hx = m.s.x * 0.5f, hz = m.s.z * 0.5f;
                            var d = m.p - hc;
                            float du = Mathf.Clamp(Vector3.Dot(d, m.z.u), -Mathf.Max(0, hhw - hx - 0.002f), Mathf.Max(0, hhw - hx - 0.002f));
                            float dv = Mathf.Clamp(Vector3.Dot(d, m.z.v), -Mathf.Max(0, hhd - hz - 0.002f), Mathf.Max(0, hhd - hz - 0.002f));
                            m.p = new Vector3(hc.x, m.p.y, hc.z) + m.z.u * du + m.z.v * dv;
                        }
                        if (m.p.y > sup + 0.002f) { m.vy -= 2.6f * dt; m.p.y = Mathf.Max(sup, m.p.y + m.vy * dt); if (m.p.y <= sup) m.vy = 0; }
                        else { m.p.y = sup; m.vy = 0; }
                    }
                    m.age += dt; float e = Mathf.Clamp01(m.age / 0.35f); e = 1 - (1 - e) * (1 - e);
                    var sc = new Vector3(m.s.x, m.s.y * e, m.s.z);
                    moundBatch.Add(m.p, m.r, sc, m.c);
                }
                moundBatch.Draw();
            }
            foreach (var b in rubBatches) b.Draw();
            foreach (var b in chunkBatches) b.Draw();
        }

        /// <summary>12-18 瓦砾零悬空/零超界自动巡检（编辑器测试脚本调用）</summary>
        public string AuditRubble(out int badRub, out int badMound)
        {
            badRub = 0; badMound = 0;
            foreach (var r in rubs)
            {
                if (!r.rest) continue;
                float gy = r.z != null ? r.z.origin.y : 0;
                float sup = Support(r.z, r.p, gy);
                float maxPile = r.pile != null ? Mathf.Max(0, r.pile.Surf(r.p)) : 0;
                if (r.p.y - r.s.y * 0.5f > sup + maxPile + 0.025f) badRub++;
                else if (r.z != null && sup > gy + 0.003f)
                {
                    float pad = Mathf.Max(r.s.x, r.s.z) * 0.42f;
                    foreach (var off in new[] { new Vector3(pad, 0, 0), new Vector3(-pad, 0, 0), new Vector3(0, 0, pad), new Vector3(0, 0, -pad) })
                        if (Support(r.z, r.p + off, gy) < sup - 0.006f) { badRub++; break; }
                }
            }
            foreach (var m in mounds)
            {
                if (m.vy != 0) continue;
                float gy = m.z != null ? m.z.origin.y : 0;
                float sup = SupportInfo(m.z, m.p, gy, out var host, out var hc, out float hhw, out float hhd);
                if (m.p.y > sup + 0.01f) { badMound++; continue; }
                if (sup > gy + 0.003f && host != null)
                {
                    var d = m.p - hc;
                    float eu = Mathf.Abs(Vector3.Dot(d, m.z.u)) + m.s.x * 0.5f;
                    float ev = Mathf.Abs(Vector3.Dot(d, m.z.v)) + m.s.z * 0.5f;
                    if (eu > hhw + 0.003f || ev > hhd + 0.003f) badMound++;
                }
            }
            return $"rubs={rubs.Count} mounds={mounds.Count} badRub={badRub} badMound={badMound}";
        }

        // ═══════════ 楼：着火、烧黑、护盾 ═══════════
        readonly List<(int, bool)> lineIds = new(); readonly List<object> keyBuf = new();
        bool InPlay(object key, bool prop) { foreach (var h in game.held.Values) if ((prop ? h.prop : (object)h.chunk) == key) return true; foreach (var f in game.flying) if ((prop ? f.prop : (object)f.chunk) == key) return true; return false; }
        /// <summary>12-18 总部护盾碎裂解体：青粉六边碎晶四散 + 冲击波光环 + 震屏 + 广播提示</summary>
        public void BurstHqShield(Vector3 center, float sw, float h)
        {
            shake = Mathf.Max(shake, 0.65f);
            MonsterAudio.Play("sfx_shield", center, 1f, 0.55f);
            MonsterAudio.Play("sfx_blast", center, 0.7f, 1.15f);
            AddBlast(center + Vector3.up * h * 0.45f, sw * 1.4f);
            rings.Add(center + Vector3.up * h * 0.35f, Quaternion.identity, Vector3.one * sw * 1.3f, new Color(0.35f, 0.95f, 1f, 0.92f), 1);
            rings.Add(center + Vector3.up * h * 0.65f, Quaternion.identity, Vector3.one * sw * 1.1f, new Color(1f, 0.4f, 0.85f, 0.88f), 1);
            Sparks(center + Vector3.up * h * 0.5f, 32, new Color(0.45f, 0.95f, 1f), 0.75f);
            for (int i = 0; i < 36; i++)
            {
                float ang = i * (Mathf.PI * 2f / 36f) + Random.Range(-0.15f, 0.15f);
                float yy = Random.Range(0.08f, h * 0.95f);
                var d = new Vector3(Mathf.Cos(ang), Random.Range(0.15f, 0.65f), Mathf.Sin(ang)).normalized;
                shards.Add(new Shard
                {
                    p = center + new Vector3(Mathf.Cos(ang) * sw * 0.62f, yy, Mathf.Sin(ang) * sw * 0.62f),
                    v = d * Random.Range(0.35f, 0.95f), r = Random.rotation, spin = Random.insideUnitSphere * 14f,
                    s = new Vector3(0.024f, 0.004f, 0.018f), life = Random.Range(0.65f, 1.2f),
                    c = i % 3 == 0 ? Color.white : i % 3 == 1 ? new Color(0.35f, 0.95f, 1f) : new Color(1f, 0.42f, 0.85f)
                });
            }
            pow?.ShowText(Loc.T("总部护盾已破！"), center + Vector3.up * (h + 0.12f), new Color(1f, 0.48f, 0.85f), 1.45f, 14, 2.0f, true);
        }

        void UpdateBuildings(float dt)
        {
            float t = Time.time;
            foreach (var b in game.city.buildings)
            {
                var sh = b.kind == BuildingKind.Tower ? Shield(b.id) : null;
                if (sh)
                {
                    bool on = b.h > 0 && game.IsShielded(b);
                    if (sh.gameObject.activeSelf != on) sh.gameObject.SetActive(on);
                    float hit = sh.sharedMaterial.GetFloat("_Hit");
                    if (hit > 0) sh.sharedMaterial.SetFloat("_Hit", Mathf.Max(0, hit - dt * 3));
                }
                if (b.h <= 0 || b.fire <= 0) continue;
                var top = MonsterGame.TopOf(b);
                float s = Mathf.Min(0.055f, Mathf.Min(b.fw, b.fd) * 0.6f) * Mathf.Min(1, 0.45f + b.fire * 0.25f);
                // 11-11 卡通火（第二版）。第一版是七根笔直对称的粉 / 黄 / 白尖锥，看着像一丛水晶不像火 —— 问题在颜色（粉）和形状（笔直不动）：
                //  · 颜色：外层橙红、中层橙、内芯黄（特效着色器会把发光体中间提亮，所以用深一档的颜色）；
                //  · 形状：每条火舌由两截圆锥拼成（下半截粗短、上半截细而且歪得更多）→ 弯弯的火苗；整体被风带歪，各自左右摆、一跳一跳；
                //  · 火苗尖上不断甩出小火团，往上飘着缩没；火星和深紫卡通烟团照旧。
                var wind = new Vector3(0.14f + 0.06f * Mathf.Sin(t * 1.3f + b.id), 0, 0.05f * Mathf.Sin(t * 0.9f + b.id * 2));
                for (int k = 0; k < 7; k++)
                {
                    float ph = t * 9 + b.id * 1.7f + k * 2.1f, ang = k * 0.9f, r = k == 0 ? 0 : s * (k < 4 ? 0.3f : 0.44f);
                    float jump = 1 + 0.28f * Mathf.Sin(ph) + 0.14f * Mathf.Sin(ph * 2.7f);
                    var basePos = top + new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r);
                    float h = s * (k == 0 ? 1.5f : k < 4 ? 1.0f : 0.62f) * jump, w = s * (k == 0 ? 0.66f : 0.4f);
                    var sway = new Vector3(Mathf.Sin(ph * 0.55f + k), 0, Mathf.Cos(ph * 0.43f + k * 1.7f)) * 0.16f;
                    var d1 = (Vector3.up + wind + sway).normalized; var d2 = (Vector3.up + (wind + sway) * 2.6f).normalized;
                    var q1 = YTo(d1); var q2 = YTo(d2);
                    for (int layer = 0; layer < (k < 4 ? 3 : 2); layer++)
                    {
                        float sc = layer == 0 ? 1 : layer == 1 ? 0.7f : 0.4f; var col = FireCol[layer];
                        cones.Add(basePos, q1, new Vector3(w * sc, h * 0.72f * sc, w * sc), col, 1);                                                   // 下半截：粗、短
                        cones.Add(basePos + d1 * h * 0.42f * sc, q2, new Vector3(w * 0.62f * sc, h * 0.62f * sc, w * 0.62f * sc), col, 1);   // 上半截：细、歪得更多
                    }
                }
                for (int k = 0; k < 3; k++)
                {
                    float ph = Mathf.Repeat(t * 1.1f + k * 0.37f + b.id * 0.13f, 1);
                    var fp = top + Vector3.up * s * (1.1f + ph * 1.1f) + wind * s * (1.5f + ph * 2.5f) + new Vector3(Mathf.Sin(k * 2.4f), 0, Mathf.Cos(k * 2.4f)) * s * 0.3f;
                    float sz = s * 0.26f * (1 - ph); var fq = YTo((Vector3.up + wind * 2).normalized);
                    cones.Add(fp, fq, new Vector3(sz, sz * 1.8f, sz), FireCol[1], 1);
                    cones.Add(fp, fq, new Vector3(sz * 0.55f, sz, sz * 0.55f), FireCol[2], 1);
                }
                smokeCd.TryGetValue(b.id, out var cd); cd -= dt;
                if (cd <= 0)
                {
                    cd = Random.Range(0.4f, 0.65f);
                    puffs.Add(new Puff { pos = top + new Vector3(Random.Range(-0.4f, 0.4f) * s, s * 1.2f, Random.Range(-0.4f, 0.4f) * s), vel = new Vector3(0.012f + Random.Range(-0.008f, 0.008f), 0.06f, Random.Range(-0.008f, 0.008f)), size = s * 0.3f, life = 1.5f, col = new Color(0.3f, 0.22f, 0.38f), cartoon = true });
                    // 火星
                    for (int e = 0; e < 3; e++)
                        puffs.Add(new Puff { pos = top + new Vector3(Random.Range(-0.4f, 0.4f) * s, s * 0.6f, Random.Range(-0.4f, 0.4f) * s), vel = new Vector3(Random.Range(-0.03f, 0.04f), Random.Range(0.08f, 0.16f), Random.Range(-0.03f, 0.03f)), size = 0.0022f, grow = -1, life = Random.Range(0.6f, 1.1f), col = new Color(1f, 0.8f, 0.3f), glow = 1 });
                }
                smokeCd[b.id] = cd;
                // 烧黑：逐渐压暗、熄掉窗灯
                float kb = Mathf.Min(1, b.fire / 8);
                burnt.TryGetValue(b.id, out var was);
                if (kb - was >= 0.08f) { burnt[b.id] = kb; Scorch(builder.View(b.id), kb); }
            }
        }

        void Scorch(BuildingView v, float k)
        {
            if (!v) return;
            foreach (var r in v.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.sharedMaterial == null || r.sharedMaterial.shader != CityMaterials.Toon) continue;
                r.GetPropertyBlock(mpb);
                var orig = r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white;
                mpb.SetColor("_BaseColor", Color.Lerp(orig, new Color(orig.r * 0.28f, orig.g * 0.24f, orig.b * 0.23f, orig.a), k * 0.85f));
                mpb.SetFloat("_NightGlow", 0);
                mpb.SetColor("_EmissionColor", Color.Lerp(new Color(1.6f, 1.25f, 0.7f), Color.black, k));
                r.SetPropertyBlock(mpb);
            }
        }

        readonly Dictionary<int, MeshRenderer> shields = new();
        MeshRenderer Shield(int id)
        {
            if (shields.TryGetValue(id, out var r)) return r;
            var v = builder.View(id); var t = v ? v.transform.Find("Shield") : null;
            return shields[id] = t ? t.GetComponent<MeshRenderer>() : null;
        }

        // ═══════════ 塔 → 电站的电线：光点从电站流向塔；盯住塔时变粗变亮 ═══════════
        readonly Dictionary<int, float> lineFade = new();
        void DrawLines()
        {
            float t = Time.time, dt = Time.deltaTime;
            foreach (var tw in game.city.towers)
            {
                if (tw.h <= 0) continue;
                bool focus = tw.scanUntil > game.time;
                // 11-10 用户：塔不是要看了才知道连着哪儿吗，怎么一开始就有 —— 平时不画；盯住塔 / 电站后，
                // 线从塔顶往电站一路“画”出去（0.6 秒），显示 6 秒后淡掉
                float f = lineFade.GetValueOrDefault(tw.id);
                f = Mathf.MoveTowards(f, focus ? 1 : 0, dt * (focus ? 1.7f : 1.2f));
                lineFade[tw.id] = f;
                if (f <= 0.01f) continue;
                var ids = lineIds; ids.Clear(); foreach (var pid in tw.powerIds) ids.Add((pid, false));
                if (tw.backupId >= 0) ids.Add((tw.backupId, true));
                foreach (var (sid, backup) in ids)
                {
                    var st = B(game, sid); if (st == null || st.h <= 0) continue;
                    var A = MonsterGame.TopOf(tw) + Vector3.up * 0.03f; var Bv = MonsterGame.TopOf(st) + Vector3.up * 0.02f;
                    float lift = Mathf.Max(0.1f, Vector3.Distance(A, Bv) * 0.3f);
                    const int N = 40;
                    for (int i = 0; i < N; i++)
                    {
                        if (backup && i % 3 != 0) continue;
                        float u = i / (float)(N - 1);
                        if (focus && u < 1 - f) continue;   // 渐显：从塔（u=1）往电站（u=0）长出去；淡出时整条变细
                        var p = Vector3.Lerp(Bv, A, u); p.y += Mathf.Sin(u * Mathf.PI) * lift;
                        float flow = Mathf.Repeat(u * 5 - t * 1.6f, 1);
                        float bs = 0.01f * (focus ? 1 : f);
                        if (st.online) blobs.Add(p, bs * (flow < 0.25f ? 1.5f : 0.8f), tw.color * (focus ? 1.5f : 1.1f), 1);
                        else blobs.Add(p, bs * 0.6f, new Color(0.33f, 0.33f, 0.4f), 0.3f);
                    }
                }
            }
        }

        // ═══════════ 电站：护甲灯 + 重启倒计时（11-11 新玩法）═══════════
        // 立着的电站：头顶一排护甲灯（还剩几格亮几盏，黄色；刚被打的那盏闪一下白）。
        // 被拆掉、正在重启的电站：废墟上一圈倒计时光环（塔的颜色，一格一格灭；最后 5 秒变红、慢闪）+ 中间一根越来越高的光柱（快好了）。
        readonly Dictionary<int, float> armorFlash = new();
        readonly Dictionary<int, Vector3> armorHitPos = new();
        void DrawStations()
        {
            float t = Time.time; int max = Mathf.Max(1, game.level.armor);
            foreach (var st in game.city.stations)
            {
                var tw = B(game, st.towerId);
                var col = tw != null ? tw.color : Color.white;
                // 护盾罩：护甲还剩不止一格时罩着；最后一层护甲被打掉（或电站直接被毁）那一刻碎掉
                {
                    bool want = st.h > 0 && st.armor > 1 && !(powerOff != null && powerOff(st.Base));
                    var sh = want || stShields.ContainsKey(st.id) ? ShieldOf(st, col) : null;
                    if (sh != null)
                    {
                        if (sh.on && !want) ShatterShield(st, col);
                        if (!sh.on && want) sh.pop = 0;
                        sh.on = want; sh.pop = Mathf.Min(1, sh.pop + Time.deltaTime * 2.5f);
                        if (sh.t.gameObject.activeSelf != want) sh.t.gameObject.SetActive(want);
                        if (want)
                        {
                            float e = 1 - Mathf.Pow(1 - sh.pop, 3);
                            sh.t.localScale = DomeScale(st) * Mathf.Lerp(0.6f, 1, e);
                            sh.m.SetFloat("_Crack", max > 1 ? 1 - (st.armor - 1) / (float)(max - 1) : 0);
                            sh.m.SetFloat("_Hit", Mathf.Clamp01(armorFlash.GetValueOrDefault(st.id)));
                            if (armorHitPos.TryGetValue(st.id, out var ahp)) sh.m.SetVector("_HitPos", new Vector4(ahp.x, ahp.y, ahp.z, 1));
                            sh.m.SetFloat("_Fade", e);
                        }
                    }
                }
                // 脚手架：重启前 1.6 秒从地里搭起来，新电站在里面升起（0.9 秒，四周冒施工的烟尘），升完脚手架收走
                {
                    bool building = buildFx.TryGetValue(st.id, out var bage);
                    if (building) { bage += Time.deltaTime; if (bage > 1.3f) buildFx.Remove(st.id); else buildFx[st.id] = bage; }
                    float sk = st.h <= 0 && st.restart >= 0 && st.restart < 1.6f ? 1 - st.restart / 1.6f : building ? (bage < 0.95f ? 1 : Mathf.Clamp01(1 - (bage - 0.95f) / 0.3f)) : 0;
                    if (sk > 0.01f)
                    {
                        var rot = Quaternion.LookRotation(-st.zone.v, Vector3.up); var yel = new Color(0.96f, 0.76f, 0.16f); var dk = new Color(0.2f, 0.18f, 0.24f);
                        float hx = st.fw * 0.5f + 0.005f, hz = st.fd * 0.5f + 0.005f, H = (st.TopH(1) + 0.014f) * sk;
                        foreach (var (px, pz) in new[] { (-hx, -hz), (hx, -hz), (-hx, hz), (hx, hz), (0f, -hz), (0f, hz) })
                            boxes.Add(st.Base + rot * new Vector3(px, H * 0.5f, pz), rot, new Vector3(0.0022f, H, 0.0022f), yel);
                        foreach (float lv in new[] { 0.5f, 1f })
                        {
                            foreach (float pz in new[] { -hz, hz }) boxes.Add(st.Base + rot * new Vector3(0, H * lv, pz), rot, new Vector3(hx * 2, 0.0018f, 0.0018f), lv < 1 ? dk : yel);
                            foreach (float px in new[] { -hx, hx }) boxes.Add(st.Base + rot * new Vector3(px, H * lv, 0), rot, new Vector3(0.0018f, 0.0018f, hz * 2), lv < 1 ? dk : yel);
                        }
                        if (building && bage < 0.95f && Time.frameCount % 5 == 0)
                        {
                            float a = Random.value * Mathf.PI * 2;
                            AddDust(st.Base + rot * new Vector3(Mathf.Cos(a) * hx, 0.004f + Random.value * H * 0.6f, Mathf.Sin(a) * hz), 0.012f);
                        }
                    }
                }
                if (st.h > 0)
                {
                    if (max <= 1) continue;
                    float fl = armorFlash.GetValueOrDefault(st.id); if (fl > 0) armorFlash[st.id] = fl - Time.deltaTime * 2.5f;
                    // 一小块正对玩家的“电池牌”：深色底板 + 一格一格的护甲条（亮 = 还在，暗 = 打掉了）
                    var c0 = MonsterGame.TopOf(st) + Vector3.up * 0.014f; const float cw = 0.0085f, ch = 0.0055f, gap = 0.0105f;
                    var toHead = game.headPos - c0; toHead.y = 0; var face = toHead.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(-toHead.normalized, Vector3.up) : Quaternion.identity;
                    var right = face * Vector3.right;
                    boxes.Add(c0 + face * Vector3.forward * 0.0012f, face, new Vector3(gap * max + 0.004f, ch + 0.004f, 0.0012f), new Color(0.07f, 0.06f, 0.1f), 0);
                    for (int i = 0; i < max; i++)
                    {
                        var p = c0 + right * ((i - (max - 1) * 0.5f) * gap);
                        bool lit = i < st.armor; var dim = new Color(0.22f, 0.2f, 0.28f);
                        var c = lit ? Color.Lerp(new Color(1f, 0.82f, 0.2f), Color.white, Mathf.Clamp01(fl)) : (i == st.armor && fl > 0 ? Color.Lerp(dim, Color.white, Mathf.Clamp01(fl)) : dim);
                        boxes.Add(p, face, new Vector3(cw, ch, 0.002f), c, lit || fl > 0 ? 1 : 0);
                    }
                    continue;
                }
                if (st.restart < 0 || game.level.restart <= 0) continue;
                float k = Mathf.Clamp01(st.restart / game.level.restart);
                bool hurry = st.restart < 5;
                float pulse = hurry ? 0.65f + 0.35f * Mathf.Sin(t * 9) : 1;   // 约 1.4Hz，不是频闪
                const int N = 16; float R = Mathf.Max(st.fw, st.fd) * 0.62f; int litN = Mathf.CeilToInt(k * N);
                var cOn = hurry ? new Color(1f, 0.3f, 0.3f) * pulse : col;
                for (int i = 0; i < N; i++)
                {
                    float a = (i + 0.5f) / N * Mathf.PI * 2;
                    var p = st.Base + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * R + Vector3.up * 0.012f;
                    bool lit = i < litN;
                    boxes.Add(p, Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0), new Vector3(0.0035f, 0.0035f, R * 2 * Mathf.PI / N * 0.62f), lit ? cOn : new Color(0.22f, 0.2f, 0.28f, 0.6f), lit ? 1 : 0);
                }
                // 中间的光柱：重启进度（越高越接近通电）
                float h = Mathf.Lerp(0.008f, 0.07f, 1 - k);
                boxes.Add(st.Base + Vector3.up * (0.006f + h * 0.5f), Quaternion.Euler(0, t * 60, 0), new Vector3(0.006f, h, 0.006f), cOn, 1);
            }
        }

        // ── 电站护盾罩（Shaders/StationShield）──
        class StSh { public Transform t; public Material m; public bool on; public float pop = 1; }
        readonly Dictionary<int, StSh> stShields = new();
        class Shard { public Vector3 p, v, spin, s; public Quaternion r; public float age, life; public Color c; }
        readonly List<Shard> shards = new();
        readonly List<(Vector3 c, float R, float t)> clearings = new();
        readonly Dictionary<int, float> buildFx = new();
        readonly List<(Vector3 p, float age)> flashes = new();
        static Mesh domeMesh;
        static Vector3 DomeP(int ring, int seg, int R, int S)
        {
            float th = ring / (float)R * Mathf.PI * 0.5f, a = (seg + (ring % 2) * 0.5f) / S * Mathf.PI * 2;
            return new Vector3(Mathf.Sin(th) * Mathf.Cos(a), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(a));
        }
        /// <summary>低面数半球（半径 1，顶在 +Y）：每个三角面独立顶点，uv = 重心坐标（画边线用），uv2.x = 这一面的随机号（裂纹 / 缺块用）</summary>
        static Mesh Dome()
        {
            if (domeMesh) return domeMesh;
            const int R = 3, S = 9;
            var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var U2 = new List<Vector2>(); var T = new List<int>();
            var rnd = new System.Random(7);
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                var n = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(n, a + b + c) < 0) { (b, c) = (c, b); n = -n; }
                float id = (float)rnd.NextDouble(); int o = V.Count;
                V.Add(a); V.Add(b); V.Add(c); N.Add(n); N.Add(n); N.Add(n);
                U.Add(new Vector2(1, 0)); U.Add(new Vector2(0, 1)); U.Add(new Vector2(0, 0));
                for (int k = 0; k < 3; k++) { U2.Add(new Vector2(id, 0)); T.Add(o + k); }
            }
            for (int ring = 0; ring < R; ring++)
                for (int seg = 0; seg < S; seg++)
                {
                    if (ring == 0) { Tri(Vector3.up, DomeP(1, seg, R, S), DomeP(1, seg + 1, R, S)); continue; }
                    Vector3 a = DomeP(ring, seg, R, S), b = DomeP(ring, seg + 1, R, S), c = DomeP(ring + 1, seg, R, S), d = DomeP(ring + 1, seg + 1, R, S);
                    if (ring % 2 == 1) { Tri(a, b, d); Tri(a, d, c); } else { Tri(a, b, c); Tri(b, d, c); }
                }
            domeMesh = new Mesh { name = "station_dome" };
            domeMesh.SetVertices(V); domeMesh.SetNormals(N); domeMesh.SetUVs(0, U); domeMesh.SetUVs(1, U2); domeMesh.SetTriangles(T, 0); domeMesh.RecalculateBounds();
            return domeMesh;
        }
        bool EnemyNear(Vector3 p, float r)
        {
            if (game == null) return false;
            foreach (var e in game.enemies)
            {
                if (e.dead || e.air || e.type == null || !Enemies.Types.TryGetValue(e.type, out var T) || T.fly) continue;
                var d = e.pos - p; d.y = 0; float rr = r + Enemies.R(e);
                if (d.sqrMagnitude < rr * rr) return true;
            }
            return false;
        }
        Vector3 DomeScale(Building st) => new Vector3(st.fw * 0.78f, MonsterGame.HeightOf(st) * 1.25f + 0.012f, st.fd * 0.82f);
        StSh ShieldOf(Building st, Color col)
        {
            if (stShields.TryGetValue(st.id, out var s) && s.t) return s;
            var sh = Shader.Find("Monster/StationShield"); if (!sh) return null;
            var go = new GameObject("StationShield"); go.transform.SetParent(fxRoot, false);
            go.transform.SetPositionAndRotation(st.Base, Quaternion.LookRotation(-st.zone.v, Vector3.up));
            go.AddComponent<MeshFilter>().sharedMesh = Dome();
            var m = new Material(sh) { name = "stationShield" }; m.SetColor("_Color", Color.Lerp(col, Color.white, 0.25f));
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            go.SetActive(false);
            return stShields[st.id] = new StSh { t = go.transform, m = m };
        }
        /// <summary>护盾碎掉：罩子上各处崩出一片片亮色的碎片（往外飞、翻着落下、缩没）+ 一圈扩开的光环 + “咔嚓！”</summary>
        void ShatterShield(Building st, Color col)
        {
            var sc = DomeScale(st); var rot = Quaternion.LookRotation(-st.zone.v, Vector3.up);
            for (int i = 0; i < 26; i++)
            {
                var d = Fib(i, 52); d.y = Mathf.Abs(d.y);
                var p = st.Base + rot * Vector3.Scale(d, sc);
                var outv = (p - st.Base).normalized;
                shards.Add(new Shard
                {
                    p = p, v = outv * Random.Range(0.12f, 0.3f) + Vector3.up * Random.Range(0.05f, 0.2f), r = Random.rotation, spin = Random.insideUnitSphere * 10,
                    s = new Vector3(Random.Range(0.005f, 0.011f), 0.001f, Random.Range(0.004f, 0.008f)), life = Random.Range(0.6f, 0.95f), c = i % 4 == 0 ? Color.white : Color.Lerp(col, Color.white, i % 2 == 0 ? 0.15f : 0.4f),
                });
            }
            bursts.Add(new Burst { pos = st.Base + Vector3.up * sc.y * 0.5f, r = Mathf.Max(sc.x, sc.z) * 0.5f, life = 0.5f, kind = "blast", dirs = new[] { Vector3.right, Vector3.left, Vector3.forward } });
            pow?.Show("crash", st.Base + Vector3.up * (sc.y + 0.04f));
            MonsterAudio.Play("sfx_shield", st.Base, 0.9f, 1.25f);
        }
        void UpdateStationFx(float dt)
        {
            // 碎片
            for (int i = shards.Count - 1; i >= 0; i--)
            {
                var s = shards[i]; s.age += dt;
                if (s.age >= s.life) { shards.RemoveAt(i); continue; }
                s.v += Vector3.down * (1.4f * dt); s.p += s.v * dt; s.r = Quaternion.Euler(s.spin * (dt * Mathf.Rad2Deg)) * s.r;
                float k = s.age / s.life;
                boxes.Add(s.p, s.r, s.s * (k < 0.7f ? 1 : 1 - (k - 0.7f) / 0.3f), s.c, 1);
            }
            // 清场：重启前把这块地上的瓦砾、土堆收走（缩没）+ 一阵阵扬尘，像被清运了
            for (int i = clearings.Count - 1; i >= 0; i--)
            {
                var (c, R, t) = clearings[i]; float t1 = t + dt;
                if (Mathf.FloorToInt(t / 0.14f) != Mathf.FloorToInt(t1 / 0.14f) && t < 0.8f) { var o = Random.insideUnitCircle * R * 0.7f; AddDust(c + new Vector3(o.x, 0.004f, o.y), 0.016f); }
                float shrink = Mathf.Exp(-dt * 7);
                for (int k = rubs.Count - 1; k >= 0; k--)
                {
                    var r = rubs[k]; var d = r.p - c;
                    if (d.x * d.x + d.z * d.z > R * R || Mathf.Abs(d.y) > 0.09f) continue;
                    r.s *= shrink; r.hasM = false; if (r.s.x < 0.0006f) rubs.RemoveAt(k);
                }
                for (int k = mounds.Count - 1; k >= 0; k--)
                {
                    var m = mounds[k]; var d = m.p - c;
                    if (d.x * d.x + d.z * d.z > R * R || Mathf.Abs(d.y) > 0.09f) continue;
                    m.s *= shrink; if (m.s.x < 0.002f) mounds.RemoveAt(k);
                }
                if (t1 > 1.3f) clearings.RemoveAt(i); else clearings[i] = (c, R, t1);
            }
            // 枪口火光（0.12 秒）：白芯 + 六根黄橙尖刺
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                var (p, age) = flashes[i]; age += dt;
                if (age > 0.12f) { flashes.RemoveAt(i); continue; }
                float k = 1 - age / 0.12f;
                blobs.Add(p, 0.014f * k, Color.white, 1);
                for (int j = 0; j < 6; j++) { var d = Fib(j, 6); cones.Add(p + d * 0.004f, YTo(d), new Vector3(0.006f, 0.024f * k, 0.006f), j % 2 == 0 ? new Color(1f, 0.86f, 0.2f) : new Color(1f, 0.5f, 0.12f), 1); }
                flashes[i] = (p, age);
            }
        }

        Transform cam0 => Camera.main ? Camera.main.transform : transform;
        // ═══════════ 广播台词的触发 ═══════════
        //  开局 1.5 秒：警告并威胁核打击；拆楼时：喊话让巨兽撤离（每 22 秒最多一句，三句轮换）；升星 / 塔倒 / 血低各一句；
        //  核打击倒计时 60 / 30 / 10 秒报时；发射、倒下、通关各一句。玩法关不播（那里是教学提示的地方）
        float voLeaveCd = 12; int voLeaveI; bool voStart, voWeak; float voLastLeft = 1e9f, voMiscCd;
        void TickVoice(float dt)
        {
            // 12-19 仅 MR 纯教学关屏蔽广播；VR 1-1 钟楼广场虽带引导但属正式第一关，正常播放战时广播
            if ((game.tut != null && !VrLevels.On) || game.result != null || game.Winning) return;
            voLeaveCd -= dt; voMiscCd -= dt;
            if (!voStart && game.time > 1.5f)
            {
                voStart = true;
                // 12-18 VR 模式开场报道已在睁眼之前提前响起（VrEntry.IntroVoicePlayed），不重复播放；MR 模式照常播放
                if (!VrLevels.On || !VrEntry.IntroVoicePlayed)
                    MonsterAudio.Voice(VrLevels.On && VrLevels.Cur.voice != null ? VrLevels.Cur.voice : "start", true);
            }
            float left = game.sealMax - game.seal;
            foreach (var (th, key) in new[] { (60f, "nuke60"), (30f, "nuke30"), (10f, "nuke10") })
                if (voLastLeft > th && left <= th && game.time > 13) MonsterAudio.Voice(key, true);   // 时限短的关开局就不到 60 秒：不让报时打断开场广播
            voLastLeft = left;
            // 12-19 仅在成功播响时才标记 voWeak，防止与其它广播撞车导致整局永丢
            if (!voWeak && game.hp < Cfg.HpMax * 0.3f && MonsterAudio.Voice("weak")) voWeak = true;
        }
        void VoiceEvent(Ev ev)
        {
            if (game.tut != null && !VrLevels.On) return;
            switch (ev.type)
            {
                case "collapse": if (voLeaveCd <= 0 && ev.cause is "smash" or "thrown" or "chain" && game.time > 10 && MonsterAudio.Voice("leave" + (1 + voLeaveI % 3))) { voLeaveI++; voLeaveCd = 22; } break;
                case "star_up": if (voMiscCd <= 0 && MonsterAudio.Voice("reinforce")) voMiscCd = 15; break;
                case "counter_warn": if (voMiscCd <= 0 && MonsterAudio.Voice("reinforce")) voMiscCd = 15; break;   // 12-09 喘息快结束：广播预告增援
                case "tower_down": if (game.city.towers.Any(tw => tw.h > 0)) MonsterAudio.Voice("tower", true); voLeaveCd = Mathf.Max(voLeaveCd, 8); break;   // 最后一座倒下不喊“集中火力”：紧接着就是“全员撤离”
                case "nuke_launch": MonsterAudio.Voice("nuke_launch", true); break;
                case "lose": if (ev.cause == "hp") MonsterAudio.Voice("down", true); break;
            }
        }
        // ═══════════ 核打击（11-12 用户：倒计时走完来一发核弹，一击致命）═══════════
        // 11-12 用户：“什么都要有个过程”“核弹要真的打到玩家脸上，想清楚导弹从哪来 —— 可以从桌子后面出现，还要有 危险 危险 危险 的警报”。
        // 全程 6.5 秒（Cfg.NukeFall）：
        //   0～2.2s  警报：眼前红色大字“危险！危险！危险！”、每 0.7 秒一声警报、视野四周红框慢慢脉动、牌子上“核弹来袭！”；
        //   1.2～3.4s 升空：导弹从桌子远边后面（桌面以下）竖直升起来，拖着一根烟柱，升到头顶以上；
        //   3.4～6.5s 俯冲：在最高点转向，朝玩家的脸越飞越快、越来越大，威胁指示弧一直指着它；
        //   命中：白光吞没视野（核爆）→ 眼睛合上 → 结算。
        Vector3 NukeTarget => game.headPos;
        float nukeBeep; Vector3 nukePos;
        void DrawNuke()
        {
            if (game.nukeT < 0 || game.result != null) return;
            float T = game.nukeT, t = Time.time; var z = game.city.zones[0];
            // 警报声 + 红框脉动
            if (T < 3.2f && T >= nukeBeep) { nukeBeep = T + 0.7f; MonsterAudio.Play("sfx_star_up", null, 0.9f, 0.75f); }
            overlay?.Alarm(T < 3.4f ? 0.2f + 0.1f * Mathf.Sin(T * 7f) : 0.18f + 0.3f * Mathf.InverseLerp(3.4f, Cfg.NukeFall, T));
            if (T < 1.2f) return;
            var silo = z.Point(z.w * 0.5f, -0.16f, -0.35f);                         // 桌子远边后面、桌面以下 35cm
            var apex = silo + Vector3.up * Mathf.Max(1.15f, game.headPos.y - silo.y + 0.45f);   // 升到比头高 45cm
            Vector3 pos, dir;
            if (T < 3.4f)
            {
                float k = Mathf.InverseLerp(1.2f, 3.4f, T); k = 1 - (1 - k) * (1 - k);
                pos = Vector3.Lerp(silo, apex, k); dir = Vector3.up;
            }
            else
            {
                float k = Mathf.InverseLerp(3.4f, Cfg.NukeFall, T); k = k * k;      // 越飞越快
                var ctrl = apex + (game.headPos - apex).normalized * 0.25f + Vector3.up * 0.2f;
                Vector3 B(float u) => (1 - u) * (1 - u) * apex + 2 * (1 - u) * u * ctrl + u * u * game.headPos;
                pos = B(k); dir = (B(Mathf.Min(1, k + 0.02f)) - pos); dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : (game.headPos - pos).normalized;
                if (!nukeDive) { nukeDive = true; MonsterAudio.Play("sfx_incoming", pos, 1f, 0.6f); }
            }
            nukePos = pos;
            // 弹体：正式模型（Tools/blender_military.py 的 nuke()：喷口、尾翼、鸭翼、警示带、弹头、两枚捆绑助推器；三渲二材质带描边），全长 26cm，慢慢自转
            if (!nukeModel)
            {
                var pf = Resources.Load<GameObject>("Modules/military/nuke");
                if (pf)
                {
                    nukeModel = Instantiate(pf).transform; nukeModel.name = "Nuke"; nukeModel.SetParent(fxRoot, false);
                    var m = NukeMat();
                    Bounds lb = default; bool any = false;
                    foreach (var r in nukeModel.GetComponentsInChildren<MeshRenderer>()) { r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; if (!any) { lb = r.bounds; any = true; } else lb.Encapsulate(r.bounds); }
                    float len = Mathf.Max(lb.size.x, Mathf.Max(lb.size.y, lb.size.z));
                    nukeModel.localScale = Vector3.one * (len > 1e-4f ? NukeLen / len * nukeModel.localScale.x : 0.028f);
                    // 模型的弹头朝哪根轴：包围盒最长的那根；正负号用“细的一头是弹头”判断不了，按导出约定（弹头朝模型 −Z）定，截图核对过
                    nukeNose = Quaternion.Euler(0, 180, 0);
                }
            }
            var up = Mathf.Abs(dir.y) > 0.95f ? Vector3.forward : Vector3.up;
            var rot = Quaternion.LookRotation(dir, up) * Quaternion.Euler(0, 0, T * 50);
            if (nukeModel) { nukeModel.gameObject.SetActive(true); nukeModel.SetPositionAndRotation(pos, rot * nukeNose); }
            // 尾焰：主喷口三层（橙 → 黄 → 白芯）一长一短地抖 + 喷口外一圈马赫环；两枚助推器各一小股
            var tail = pos - dir * NukeLen * 0.5f; float fl = 1 + 0.18f * Mathf.Sin(t * 37) + 0.1f * Mathf.Sin(t * 61);
            cones.Add(tail, YTo(-dir), new Vector3(0.036f, 0.17f * fl, 0.036f), new Color(1f, 0.42f, 0.08f), 1);
            cones.Add(tail, YTo(-dir), new Vector3(0.026f, 0.12f * fl, 0.026f), new Color(1f, 0.8f, 0.2f), 1);
            cones.Add(tail, YTo(-dir), new Vector3(0.014f, 0.07f * fl, 0.014f), Color.white, 1);
            for (int i = 0; i < 2; i++) rings.Add(tail - dir * (0.035f + i * 0.04f) * fl, YTo(dir), Vector3.one * (0.016f - i * 0.004f), new Color(1f, 0.9f, 0.6f, 0.8f), 1);
            foreach (int sgn in new[] { -1, 1 })
            {
                var side = rot * (Quaternion.Euler(0, 0, 135) * Vector3.right) * (sgn * NukeLen * 0.115f);
                cones.Add(tail + side + dir * NukeLen * 0.05f, YTo(-dir), new Vector3(0.014f, 0.07f * fl, 0.014f), new Color(1f, 0.62f, 0.12f), 1);
            }
            blobs.Add(tail - dir * 0.02f, 0.05f, new Color(1f, 0.5f, 0.12f, 0.45f), 1);
            // 烟：每帧两团带描边的卡通烟，先白后灰，慢慢散开；升空阶段更粗（烟柱立在桌子后面），俯冲阶段细长
            bool rising = T < 3.4f;
            for (int i = 0; i < (rising ? 2 : 1); i++)
                puffs.Add(new Puff { pos = tail - dir * (0.05f + i * 0.03f) + Random.insideUnitSphere * 0.012f, vel = Random.insideUnitSphere * (rising ? 0.035f : 0.02f) - dir * 0.05f, size = rising ? 0.04f : 0.024f, life = rising ? 2.2f : 1.1f, col = Random.value < 0.5f ? new Color(0.97f, 0.95f, 0.92f) : new Color(0.8f, 0.78f, 0.82f), cartoon = true });
            // 刚从桌子后面冒出来的那一下：发射井口一圈扬尘 + 火光
            if (!nukeOut && pos.y > z.origin.y - 0.1f) { nukeOut = true; for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4; AddDust(silo + new Vector3(Mathf.Cos(a) * 0.08f, 0.3f, Mathf.Sin(a) * 0.08f), 0.06f); } AddBlast(silo + Vector3.up * 0.25f, 0.09f); MonsterAudio.Play("sfx_blast", silo, 0.8f, 0.7f); }
        }
        const float NukeLen = 0.26f;
        Transform nukeModel; Quaternion nukeNose = Quaternion.identity; bool nukeOut; Material nukeMat;
        /// <summary>核弹的色板材质（和追兵同一套 16 格色板、三渲二 + 描边）</summary>
        Material NukeMat()
        {
            if (nukeMat) return nukeMat;
            var pal = new Texture2D(16, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "nuke_pal" };
            var emi = new Texture2D(16, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            string[] cols = { "#e9e6de", "#232c48", "#ff2d8a", "#4a4f57", "#26282d", "#ffb020", "#ece9e2", "#5b6340", "#f2c53a", "#1d2a3a", "#16161a", "#fff3c8", "#e8222e", "#2a7bff", "#2a2a30", "#c9ccd2" };
            for (int i = 0; i < 16; i++) { pal.SetPixel(i, 0, CityMaterials.Hex(cols[i])); emi.SetPixel(i, 0, Color.black); }
            emi.SetPixel(5, 0, CityMaterials.Hex("#ffb020")); emi.SetPixel(2, 0, CityMaterials.Hex("#ff2d8a") * 0.5f); emi.SetPixel(12, 0, CityMaterials.Hex("#e8222e") * 0.35f);
            pal.Apply(); emi.Apply();
            nukeMat = new Material(CityMaterials.Toon) { name = "nuke" };
            nukeMat.SetTexture("_BaseMap", pal); nukeMat.SetTexture("_EmissionMap", emi);
            nukeMat.SetColor("_EmissionColor", new Color(2.2f, 2.2f, 2.2f)); nukeMat.SetFloat("_NightGlow", 1); nukeMat.SetFloat("_OutlineWidth", 0.0014f);
            return nukeMat;
        }
        bool nukeDive;

        // ═══════════ 手背上的生命 / 怒气条（11-12 用户：手背那几条甲片看不出是血量；怒气满了也不知道）═══════════
        // 画在左手手背上方 3cm（左手不在就右手），一直朝着眼睛：上面一排 10 格生命（绿 → 黄 → 红，左边一个小十字），下面一排细的怒气（青；满了整排变粉、慢慢呼吸）
        void DrawHandGauge(GameInput gi)
        {
            if (gi?.hands == null || game.result != null) return;
            HandIn h = null; foreach (var x in gi.hands) if (x != null && x.present && (h == null || x.side == "left")) h = x;
            if (h == null) return;
            var c = h.palm - h.palmN * 0.03f + Vector3.up * 0.012f;
            var toHead = game.headPos - c; if (toHead.sqrMagnitude < 0.01f) return;
            var face = Quaternion.LookRotation(-toHead.normalized, Vector3.up); var right = face * Vector3.right; var up = face * Vector3.up;
            float hp = Mathf.Clamp01(game.hp / Cfg.HpMax), rg = Mathf.Clamp01(game.rage / Cfg.RageMax), t = Time.time;
            const float W = 0.066f, seg = W / 10;
            // （特效着色器会把发光体提亮，所以用深一档的颜色，不然发白）
            var hc = hp > 0.5f ? new Color(0.08f, 0.8f, 0.25f) : hp > 0.3f ? new Color(0.95f, 0.62f, 0.05f) : new Color(0.95f, 0.1f, 0.14f) * (0.72f + 0.28f * Mathf.Sin(t * 7.5f));
            hc = Color.Lerp(hc, Color.white, Mathf.Clamp01(hurtFlash));
            boxes.Add(c + face * Vector3.forward * 0.001f, face, new Vector3(W + 0.022f, 0.021f, 0.001f), new Color(0.06f, 0.05f, 0.1f, 0.85f));
            boxes.Add(c - right * (W / 2 + 0.005f) + up * 0.004f, face, new Vector3(0.007f, 0.0024f, 0.0015f), new Color(0.32f, 1f, 0.5f), 1);   // 小十字
            boxes.Add(c - right * (W / 2 + 0.005f) + up * 0.004f, face, new Vector3(0.0024f, 0.007f, 0.0015f), new Color(0.32f, 1f, 0.5f), 1);
            bool full = rg >= 0.999f; var rc = full ? new Color(0.95f, 0.1f, 0.55f) * (0.75f + 0.25f * Mathf.Sin(t * 6)) : new Color(0.05f, 0.55f, 0.95f);
            for (int i = 0; i < 10; i++)
            {
                var p = c + right * ((i - 4.5f) * seg + 0.004f);
                bool on = hp * 10 > i + 0.01f;
                boxes.Add(p + up * 0.004f, face, new Vector3(seg * 0.8f, 0.007f, 0.0015f), on ? hc : new Color(0.2f, 0.18f, 0.26f), on ? 1 : 0);
                bool ron = rg * 10 > i + 0.01f;
                boxes.Add(p - up * 0.0045f, face, new Vector3(seg * 0.8f, 0.0035f, 0.0015f), ron ? rc : new Color(0.16f, 0.15f, 0.22f), ron ? 1 : 0);
            }
        }

        // ═══════════ 威胁指示（11-12 用户给的参考：视野中心外一圈弧形标志，指出敌人 / 来袭方向）═══════════
        readonly List<(Vector3 pos, float t)> fired = new();
        readonly List<(Vector3 pos, float s, int kind)> threatBuf = new();
        void UpdateThreats(float dt)
        {
            threatBuf.Clear();
            for (int i = fired.Count - 1; i >= 0; i--) { var (p, t) = fired[i]; t -= dt; if (t <= 0) fired.RemoveAt(i); else { fired[i] = (p, t); threatBuf.Add((p, Mathf.Clamp01(t / 0.9f) * 0.75f, 0)); } }
            foreach (var e in game.enemies) if (!e.dead && e.lockT > 0) threatBuf.Add((e.pos, 0.7f + 0.3f * Mathf.Sin(Time.time * 6), 0));   // 导弹车锁定中
            if (game.nukeT >= 1.2f && game.result == null) threatBuf.Add((nukePos, 1f, 1));   // 核弹：红弧一直指着它
            foreach (var p in game.projectiles)
            {
                if (p.heldBy != null || Vector3.Dot(p.vel, game.headPos - p.pos) <= 0) continue;
                float d = Vector3.Distance(p.pos, game.headPos);
                if (d < 1.6f) threatBuf.Add((p.pos, Mathf.Clamp01(1.25f - d * 0.6f) * (p.kind == "bullet" ? 0.75f : 1f), 1));
            }
            overlay?.SetThreats(threatBuf);
        }

        // ═══════════ 回血球（11-12）：废墟上方浮着的一颗绿色生命球，白十字，外面一圈慢慢转的环；快消失时缩小 ═══════════
        void DrawOrbs()
        {
            float t = Time.time;
            foreach (var o in game.orbs)
            {
                float pop = Mathf.Clamp01(o.age / 0.3f); pop = 1 + (pop < 1 ? Mathf.Sin(pop * Mathf.PI) * 0.4f - (1 - pop) : 0);
                float left = o.life - o.age; float fade = left < 2.5f ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(left * 3.2f)) : 1;   // 最后 2.5 秒一明一暗（约 1Hz）
                float sc = pop * (left < 0.4f ? left / 0.4f : 1);
                var p = o.pos + Vector3.up * (Mathf.Sin(t * 2.2f + o.id) * 0.006f);
                var green = new Color(0.25f, 1f, 0.5f);
                var halo = green; halo.a = 0.3f * fade; blobs.Add(p, 0.05f * sc, halo, 1);
                var core = green; core.a = fade; blobs.Add(p, 0.03f * sc, core, 1);
                var toHead = game.headPos - p; var face = toHead.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(-toHead.normalized, Vector3.up) : Quaternion.identity;
                var fwd = face * Vector3.back * 0.017f * sc;
                boxes.Add(p + fwd, face, new Vector3(0.018f, 0.006f, 0.002f) * sc, Color.white, 1);
                boxes.Add(p + fwd, face, new Vector3(0.006f, 0.018f, 0.002f) * sc, Color.white, 1);
                rings.Add(p, Quaternion.Euler(70, t * 60, 0), Vector3.one * 0.032f * sc, new Color(0.7f, 1f, 0.8f, 0.8f * fade), 1);
                // 往上冒的小加号火花
                for (int i = 0; i < 3; i++)
                {
                    float ph = Mathf.Repeat(t * 0.8f + i * 0.33f + o.id * 0.17f, 1);
                    var sp = p + new Vector3(Mathf.Sin(i * 2.1f + o.id) * 0.02f, 0.02f + ph * 0.05f, Mathf.Cos(i * 2.1f + o.id) * 0.02f);
                    boxes.Add(sp, face, new Vector3(0.006f, 0.002f, 0.002f) * (1 - ph) * sc, green, 1); boxes.Add(sp, face, new Vector3(0.002f, 0.006f, 0.002f) * (1 - ph) * sc, green, 1);
                }
            }
        }
        void OnOrbTake(Ev ev)
        {
            if (!ev.pos.HasValue) return; var p = ev.pos.Value;
            pow?.ShowText("+" + Mathf.Max(1, Mathf.RoundToInt(ev.n)), p + Vector3.up * 0.03f, new Color(0.3f, 1f, 0.55f));
            for (int i = 0; i < 14; i++) shards.Add(new Shard { p = p, v = Fib(i, 14) * 0.18f + Vector3.up * 0.12f, r = Random.rotation, spin = Random.insideUnitSphere * 9, s = new Vector3(0.007f, 0.007f, 0.0015f), life = 0.55f, c = i % 2 == 0 ? new Color(0.3f, 1f, 0.55f) : Color.white });
            MonsterAudio.Play("sfx_heal", p, 0.9f);
            hurtFlash = 0;
        }

        void OnArmorHit(Ev ev)
        {
            var b = B(game, ev.id); if (b == null) return;
            armorFlash[b.id] = 1;
            var p = ev.pos ?? MonsterGame.TopOf(b);
            armorHitPos[b.id] = p;
            MonsterAudio.Play("sfx_clang", p, 0.9f);
            pow?.Show("clang", p + Vector3.up * 0.05f);
            // 火星：十几颗黄白小方块朝四周溅开
            for (int i = 0; i < 12; i++)
                rubs.Add(new Rub
                {
                    p = p + Random.insideUnitSphere * 0.012f, s = Vector3.one * Random.Range(0.002f, 0.0045f), r = Random.rotation, chunk = true,
                    v = new Vector3(Random.Range(-0.2f, 0.2f), Random.Range(0.08f, 0.26f), Random.Range(-0.2f, 0.2f)), spin = Random.insideUnitSphere * 12,
                    z = b.zone, c = i % 2 == 0 ? new Color(1f, 0.9f, 0.4f) : new Color(1f, 0.6f, 0.2f), floor = b.zone.origin.y, check = Random.value * 0.3f,
                });
            // 电站本体抖一下
            var v = builder.View(b.id); if (v) { builder.Detach(v); jolts.Add((v.transform, v.transform.localPosition, 0)); }
            shake = Mathf.Max(shake, 0.15f);
        }
        readonly List<(Transform t, Vector3 p0, float age)> jolts = new();
        void UpdateJolts(float dt)
        {
            for (int i = jolts.Count - 1; i >= 0; i--)
            {
                var (t, p0, age) = jolts[i]; age += dt;
                if (!t) { jolts.RemoveAt(i); continue; }
                if (age >= 0.3f) { t.localPosition = p0; jolts.RemoveAt(i); continue; }
                float k = 1 - age / 0.3f;
                t.localPosition = p0 + new Vector3(Mathf.Sin(age * 90) * 0.0025f * k, -0.002f * k, Mathf.Cos(age * 70) * 0.002f * k);
                jolts[i] = (t, p0, age);
            }
        }

        // 挨打了（11-11 用户：看不到自己的血量）：原来只有一声音效，画面上什么都没有。
        // 现在：伤害来的方向弹一个红色的“−5”，记分牌上的体力条闪一下（见 HpBar）
        public float hurtFlash; HurtOverlay overlay;
        void OnHurt(Ev ev)
        {
            hurtFlash = 1;
            var head = game.headPos; var from = ev.pos ?? head + Vector3.forward * 0.5f;
            var dir = from - head; if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            var at = head + dir.normalized * Mathf.Clamp(dir.magnitude, 0.42f, 0.6f) + Vector3.down * 0.12f;   // 不贴脸：离头至少 42cm、略低于视线
            pow?.ShowText("-" + Mathf.Max(1, Mathf.RoundToInt(ev.dmg)), at, new Color(1f, 0.25f, 0.3f));
            overlay?.Hit(from, ev.dmg);
            // 碰到带护盾的封印塔被弹开也会掉血：在手碰到的地方打一串电火花 + “滋——”，玩家才知道这一下是怎么掉的
            if (ev.cause == "shield" && ev.pos.HasValue)
            {
                pow?.Show("zap", ev.pos.Value + Vector3.up * 0.04f);
                for (int i = 0; i < 10; i++) shards.Add(new Shard { p = ev.pos.Value, v = Random.insideUnitSphere * 0.25f + Vector3.up * 0.1f, r = Random.rotation, spin = Random.insideUnitSphere * 14, s = new Vector3(0.006f, 0.0012f, 0.003f), life = 0.4f, c = i % 2 == 0 ? Color.white : new Color(0.5f, 0.95f, 1f) });
            }
        }

        // ═══════════ 炮弹 / 导弹 / 炸弹 / 子弹 ═══════════
        // ═══════════ 12-18 战时高空应急探照灯（3 星及以上激活 2 道轻量体积光柱缓慢扫过战区，零重渲染开销）═══════════
        Transform[] warLights; Material warLightMat;
        void UpdateSearchlights(float dt)
        {
            if (!VrLevels.On || game == null || game.result != null) return;
            bool need = game.stars >= 3;
            if (!need)
            {
                if (warLights != null) foreach (var wl in warLights) if (wl && wl.gameObject.activeSelf) wl.gameObject.SetActive(false);
                return;
            }
            if (warLights == null)
            {
                var sh = Shader.Find("Monster/VrBeam");
                if (!sh) return;
                warLightMat = new Material(sh) { name = "war_searchlight" };
                warLightMat.SetColor("_Color", new Color(0.40f, 0.64f, 0.96f, 1f));
                warLightMat.SetFloat("_K", 0.26f);
                // 必须用带完整 uv.y 与侧面法线的圆柱/圆台网格（FxBatch.Cone 无 uv.y 会被 VrBeam 裁掉）
                var mesh = CityMeshes.Cylinder(16, 0.08f);
                warLights = new Transform[2];
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("WarSearchlight_" + i); go.transform.SetParent(fxRoot, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = warLightMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                    warLights[i] = go.transform;
                }
            }
            float t = Time.time, spd = 0.35f + (game.stars - 3) * 0.16f;
            float baseY = game.city.zones.Count > 0 ? game.city.zones[0].origin.y : 0.75f;
            for (int i = 0; i < 2; i++)
            {
                var wl = warLights[i]; if (!wl) continue;
                if (!wl.gameObject.activeSelf) wl.gameObject.SetActive(true);
                float side = i == 0 ? -1f : 1f;
                var origin = new Vector3(side * 2.8f, baseY + 0.55f, 3.4f);
                var tgt = new Vector3(Mathf.Sin(t * spd + i * 2.1f) * 1.4f, baseY + 2.6f + Mathf.Cos(t * spd * 0.7f + i) * 0.6f, 1.8f + Mathf.Cos(t * spd * 0.8f + i) * 0.8f);
                var d = tgt - origin; float len = Mathf.Max(1.2f, d.magnitude * 1.55f);
                // Cylinder 底面 y=0 宽、顶面 y=1 窄：让窄端对齐楼顶灯源 origin，细柔光柱斜扫高空夜色
                wl.position = origin + d.normalized * len;
                wl.rotation = Quaternion.FromToRotation(Vector3.down, d.normalized);
                wl.localScale = new Vector3(0.28f, len, 0.28f);
            }
        }

        void DrawProjectiles()
        {
            // 12-18 敌军攻击过程预警：导弹车/坦克锁定蓄能红光与极细激光瞄准线 + 机甲蓄力核心过热发光
            if (game != null && game.enemies != null)
            {
                float now = Time.time;
                foreach (var e in game.enemies)
                {
                    if (e.dead || e.state != EState.Move) continue;
                    if (e.lockT > 0f)
                    {
                        var muz = e.muzzle ?? (e.pos + Vector3.up * 0.03f);
                        float pulse = 0.75f + 0.25f * Mathf.Sin(now * 26f);
                        blobs.Add(muz, 0.022f * pulse, new Color(1f, 0.22f, 0.15f, 0.9f), 1);
                        var toH = game.headPos - muz; float dist = toH.magnitude;
                        if (dist > 0.12f)
                        {
                            var q = Quaternion.LookRotation(toH / dist);
                            boxes.Add(muz + toH * 0.5f, q, new Vector3(0.0022f, 0.0022f, dist), new Color(1f, 0.22f, 0.16f, 0.36f * pulse), 1);
                        }
                    }
                    else if (e.type == "mech" && e.charging)
                    {
                        var core = e.pos + Vector3.up * (0.06f * Enemies.Scale);
                        float p2 = (0.65f + 0.35f * e.charge) * (0.82f + 0.18f * Mathf.Sin(now * 32f));
                        blobs.Add(core, (0.032f + 0.022f * e.charge) * p2, new Color(1f, 0.24f, 0.62f, 0.9f), 1);
                    }
                    // 12-20 武装直升机盘旋探照灯：柔化双层体积雾感 + 机腹灯珠光晕，彻底去掉生硬塑料圆锥感
                    else if (e.type == "heli")
                    {
                        var aimPos = game.headPos + Vector3.down * 0.28f;
                        var toP = aimPos - e.pos; float dist = toP.magnitude;
                        if (dist > 0.22f && dist < 2.2f)
                        {
                            float len = Mathf.Min(dist * 0.65f, 0.72f);
                            var dir = toP / dist;
                            var tip = e.pos - Vector3.up * 0.014f;
                            var q = Quaternion.FromToRotation(Vector3.up, -dir);
                            blobs.Add(tip, 0.011f, new Color(1f, 0.96f, 0.85f, 0.85f), 1f);
                            // 内芯极细微弱光束 + 外围极淡柔和雾散，随距离自然淡化
                            cones.Add(tip + dir * (len * 0.72f), q, new Vector3(len * 0.095f, len * 0.72f, len * 0.095f), new Color(0.92f, 0.95f, 1f, 0.058f), 0.6f);
                            cones.Add(tip + dir * len, q, new Vector3(len * 0.20f, len, len * 0.20f), new Color(0.80f, 0.89f, 1f, 0.026f), 0.5f);
                        }
                    }
                }
            }
            foreach (var p in game.projectiles)
            {
                var r = p.vel.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(p.vel) : Quaternion.identity;
                // 来袭的呼啸（11-12）：飞到离头 0.6m 以内、还在靠近时响一声，3D 播放 —— 背后 / 侧面来的也听得出方向
                if (!p.warned && p.heldBy == null && Vector3.Distance(p.pos, game.headPos) < 0.6f && Vector3.Dot(p.vel, game.headPos - p.pos) > 0)
                { p.warned = true; MonsterAudio.Play("sfx_incoming", p.pos, p.kind == "bullet" ? 0.85f : 1f, p.kind == "bullet" ? 1.5f : p.kind == "missile" ? 0.85f : 1.1f); }
                // 12-19 被手捏住的导弹持续在指尖滋滋冒蓝白蓄能电火花与收缩光环
                if (p.heldBy != null && p.superCharged)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 28f);
                    rings.Add(p.pos, Quaternion.Euler(Time.time * 240f, Time.time * 160f, 0), Vector3.one * (0.032f * pulse), new Color(0.35f, 0.95f, 1f, 0.9f), 1);
                    if (Random.value < Time.deltaTime * 18f) Sparks(p.pos, 2, new Color(0.55f, 0.96f, 1f), 0.14f);
                }
                switch (p.kind)
                {
                    case "bullet":
                        {
                            // 11-12 用户：不知道自己是怎么掉血的 —— 原来子弹只有 1.5mm 粗、12mm 长，头显里根本看不见。
                            // 现在：5mm 粗的亮黄弹头 + 橙色光晕 + 9cm 长的曳光尾迹
                            var fw = r * Vector3.forward;
                            blobs.Add(p.pos, r, new Vector3(0.011f, 0.011f, 0.03f), new Color(1f, 0.95f, 0.6f), 1);
                            blobs.Add(p.pos, r, new Vector3(0.02f, 0.02f, 0.036f), new Color(1f, 0.5f, 0.1f, 0.4f), 1);
                            boxes.Add(p.pos - fw * 0.08f, r, new Vector3(0.004f, 0.004f, 0.13f), new Color(1f, 0.8f, 0.3f, 0.55f), 1);
                            break;
                        }
                    case "fist":
                        {
                            // 机甲的加农炮（11-13 重做：原来是一个灰疙瘩）：洋红色的等离子弹 —— 白芯 + 洋红弹体 + 淡光晕 + 两道反着转的青色环 + 一串越来越小的尾迹
                            var fw = r * Vector3.forward; float tt = Time.time;
                            var halo = new Color(0.9f, 0.16f, 0.5f, 0.35f);
                            blobs.Add(p.pos, 0.07f, halo, 1);
                            blobs.Add(p.pos, r, new Vector3(0.036f, 0.036f, 0.05f), new Color(0.9f, 0.16f, 0.5f), 1);
                            blobs.Add(p.pos + fw * 0.004f, 0.02f, new Color(1f, 0.85f, 0.92f), 1);
                            rings.Add(p.pos, r * Quaternion.Euler(90, 0, 0) * Quaternion.Euler(tt * 220, 0, 25), Vector3.one * 0.03f, new Color(0.15f, 0.8f, 0.9f, 0.9f), 1);
                            rings.Add(p.pos - fw * 0.012f, r * Quaternion.Euler(90, 0, 0) * Quaternion.Euler(-tt * 180, 0, -30), Vector3.one * 0.024f, new Color(0.15f, 0.8f, 0.9f, 0.7f), 1);
                            for (int j = 1; j <= 5; j++) { var c = j % 2 == 0 ? new Color(0.9f, 0.16f, 0.5f) : new Color(0.15f, 0.8f, 0.9f); c.a = 0.75f - j * 0.12f; blobs.Add(p.pos - fw * (0.03f * j) + r * new Vector3(Mathf.Sin(tt * 14 + j) * 0.004f, Mathf.Cos(tt * 11 + j) * 0.004f, 0), 0.026f - j * 0.0035f, c, 1); }
                            break;
                        }
                    case "shell": if (Time.frameCount % 3 == 0) puffs.Add(new Puff { pos = p.pos - r * Vector3.forward * 0.02f, vel = Random.insideUnitSphere * 0.008f, size = 0.006f, grow = 2f, life = 0.45f, col = new Color(0.8f, 0.78f, 0.76f) }); blobs.Add(p.pos, r, new Vector3(0.02f, 0.02f, 0.034f), new Color(1f, 0.7f, 0.23f), 1); blobs.Add(p.pos, r, new Vector3(0.03f, 0.03f, 0.04f), new Color(1f, 0.35f, 0.1f, 0.35f), 1); boxes.Add(p.pos - r * Vector3.forward * 0.07f, r, new Vector3(0.006f, 0.006f, 0.11f), new Color(1f, 0.42f, 0.1f, 0.6f), 1); break;
                    case "missile":
                        {
                            // 11-10：头显里看不清 → 加粗加长，卡通配色（白弹身 + 红弹头 + 黑十字尾翼 + 黄火舌），拖一条一团团的卡通白烟
                            var fw = r * Vector3.forward;
                            boxes.Add(p.pos, r, new Vector3(0.008f, 0.008f, 0.04f), new Color(0.97f, 0.96f, 0.92f));
                            boxes.Add(p.pos + fw * 0.006f, r, new Vector3(0.0084f, 0.0084f, 0.006f), new Color(1f, 0.25f, 0.45f));   // 粉色色环
                            cones.Add(p.pos + fw * 0.02f, r * Quaternion.Euler(90, 0, 0), new Vector3(0.008f, 0.012f, 0.008f), new Color(0.95f, 0.18f, 0.22f));
                            boxes.Add(p.pos - fw * 0.016f, r, new Vector3(0.018f, 0.0018f, 0.008f), new Color(0.12f, 0.1f, 0.16f));
                            boxes.Add(p.pos - fw * 0.016f, r, new Vector3(0.0018f, 0.018f, 0.008f), new Color(0.12f, 0.1f, 0.16f));
                            float fl = 0.022f + Mathf.Sin(Time.time * 40 + p.age * 7) * 0.005f;
                            cones.Add(p.pos - fw * (0.02f + fl * 0.5f), r * Quaternion.Euler(-90, 0, 0), new Vector3(0.009f, fl, 0.009f), new Color(1f, 0.85f, 0.2f), 1);
                            // 12-18 来袭导弹醒目橙红警示光环与白橙螺旋尾烟，让玩家在头显中清楚把握反拍时机
                            if (p.heldBy == null && Vector3.Dot(p.vel, game.headPos - p.pos) > 0)
                            {
                                float ringS = 0.024f + 0.008f * Mathf.Sin(Time.time * 24f + p.age * 10f);
                                rings.Add(p.pos, r * Quaternion.Euler(90f, 0, 0), Vector3.one * ringS, new Color(1f, 0.36f, 0.14f, 0.88f), 1);
                            }
                            if (Time.frameCount % 2 == 0)
                                puffs.Add(new Puff { pos = p.pos - fw * 0.03f, vel = Random.insideUnitSphere * 0.01f, size = 0.007f, grow = 2.2f, life = 0.55f, col = new Color(0.98f, 0.97f, 0.95f) });
                            break;
                        }
                    case "bomb": blobs.Add(p.pos, r, new Vector3(0.012f, 0.012f, 0.02f), new Color(0.19f, 0.2f, 0.23f)); blobs.Add(p.pos - r * Vector3.forward * 0.012f, 0.006f, new Color(1f, 0.3f, 0.3f), 0.5f + 0.5f * Mathf.Sin(Time.time * 12)); break;
                }
            }
            // 被拍回去的炮弹
            foreach (var f in game.flying) if (f.kind == "shell") blobs.Add(f.pos, 0.008f, new Color(1f, 0.7f, 0.23f), 1);
            // 导弹预警（11-10 用户：那条射线看着头晕 —— 原来是车 → 玩家脸前一串每秒闪 8 次的红点 + 眼前一个圈）：
            // 不再往脸上画任何东西。改成车顶上方一个卡通“！”警示牌（黄底黑边，弹出后慢慢上下浮），管口慢慢变红发亮
            foreach (var e in game.enemies)
            {
                if (e.dead || e.lockT <= 0) continue;
                float lockDur = e.parked ? 1.6f : 3f, k = Mathf.Clamp01(1 - e.lockT / lockDur);
                float pop = Mathf.Min(1, k * lockDur / 0.25f); pop = 1 + (pop < 1 ? Mathf.Sin(pop * Mathf.PI) * 0.35f : 0) - (1 - Mathf.Min(1, k * lockDur / 0.25f));
                var top = e.pos + Vector3.up * (0.075f + Mathf.Sin(Time.time * 2.5f) * 0.004f);
                var toCam = game.headPos - top; toCam.y = 0;
                var rq = toCam.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(toCam.normalized, Vector3.up) : Quaternion.identity;
                float sc = 0.9f * pop;
                var ink = new Color(0.1f, 0.06f, 0.14f); var yel = new Color(1f, 0.86f, 0.12f);
                boxes.Add(top + Vector3.up * 0.012f * sc, rq, new Vector3(0.011f, 0.026f, 0.003f) * sc, ink);          // 黑描边
                boxes.Add(top + Vector3.up * 0.012f * sc + rq * Vector3.forward * 0.0012f, rq, new Vector3(0.007f, 0.022f, 0.003f) * sc, yel, 0.8f);
                blobs.Add(top - Vector3.up * 0.012f * sc, rq, new Vector3(0.011f, 0.011f, 0.004f) * sc, ink);
                blobs.Add(top - Vector3.up * 0.012f * sc + rq * Vector3.forward * 0.0012f, rq, new Vector3(0.0075f, 0.0075f, 0.004f) * sc, yel, 0.8f);
                if (e.muzzle.HasValue) blobs.Add(e.muzzle.Value, 0.008f + 0.004f * k, new Color(1f, 0.2f, 0.3f), 0.5f + 0.5f * Mathf.Sin(Time.time * 4) * 0.5f + k * 0.5f);
            }
        }

        // ═══════════ 吐息：从嘴前到落点的一串翻滚的能量团 ═══════════
        // ═══════════ 能量波（11-10：原来的吐息从眼前喷出去会晕 → 从两手之间发出，霓虹动漫风）═══════════
        // 蓄力：两手之间一团能量球（白芯 + 青色光晕 + 粉色尖刺慢慢转），怒气不满时只聚到三成、发灰、散掉；
        // 光束：白芯（不透明、最亮）+ 青色中层 + 粉色外层，沿光束往前跑的青 / 粉光环 + 白色速度线，命中处一个黄白卡通爆炸星。
        // 不做频闪：所有脉动都在 3Hz 以下、幅度小。
        FxBatch beamCore, beamMid, beamOuter, beamBits; float beamAge;
        static readonly Color WaveCyan = new(0.35f, 0.95f, 1f), WavePink = new(1f, 0.35f, 0.75f), WaveYellow = new(1f, 0.9f, 0.3f);
        // 光柱用的深一档的青 / 品红：特效着色器会把发光体中间提亮 1.6 倍，用浅色会发白成一团淡蓝雾，霓虹感全没了
        static readonly Color WaveCyanDeep = new(0.06f, 0.6f, 0.95f), WavePinkDeep = new(0.95f, 0.1f, 0.55f);
        /// <summary>把圆锥 / 圆环的轴（本地 +Y）转到方向 d</summary>
        static Quaternion YTo(Vector3 d) => Quaternion.FromToRotation(Vector3.up, d);
        /// <summary>均匀撒在球面上的第 i 个方向（黄金角螺旋）：特效里当“固定的随机方向”用，不用每帧取随机数</summary>
        static Vector3 Fib(int i, int n)
        {
            float y = 1 - 2 * (i + 0.5f) / n, r = Mathf.Sqrt(Mathf.Max(0, 1 - y * y)), a = i * 2.39996f;
            return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }

        // 11-11 用户：大招要从两只手中间发出去、位置要对、光波要更好看。第二版：
        //  蓄力：两手中间的能量球（白芯 + 青色光晕）+ 从四周往球里吸的彩色能量线 + 两道陀螺环 + 一圈向四周散开的爆炸星尖刺；
        //  发射：手里一直留着一个比光束粗的能量球（光束的源头，一眼看得出是从手里出去的）→ 喇叭口收成光束；
        //        白芯 / 青 / 粉三层光柱，两条螺旋光带缠着光束往前钻，一团团能量脉冲往前冲，外圈白色速度线；刚发射时两道冲击环从手里炸开；
        //  命中：正对玩家的爆炸星 + 贴地往外扩的冲击环 + 溅出去的火星 + 拟声大字。
        //  （原来的尖刺公式写错了：最后多乘了一个绕 X 转 90°，所有尖刺都指向同一个方向叠成一坨，不是星形。）
        // 不做频闪：整体明暗脉动都在 3Hz 以下、幅度小；转动的只是细小的光带。
        void DrawBreath()
        {
            float t = Time.time;
            if (beamCore == null)
            {
                // 三层光柱套在一起、包围盒一样，半透明物体之间谁先画是不确定的（有的帧粉色外层盖在青色上面，整根变成淡紫色）
                // → 各用一份材质、指定渲染顺序：外层最先画，中层其次，其余特效（能量球、螺旋光带、爆炸星）在它们之后
                beamCore = new FxBatch(FxBatch.Tube(14), RubMat());
                beamOuter = new FxBatch(FxBatch.Tube(14), new Material(fxMat) { name = "fx_beamOuter", renderQueue = 2998 });
                beamMid = new FxBatch(FxBatch.Tube(14), new Material(fxMat) { name = "fx_beamMid", renderQueue = 2999 });
                beamBits = new FxBatch(FxBatch.Box(), fxMat);
            }
            // ── 蓄力球 ──
            if (game.charge > 0.01f && game.breathing <= 0)
            {
                var dir0 = game.waveDir.sqrMagnitude > 0.5f ? game.waveDir : Vector3.forward;
                var c = game.waveMid + dir0 * Cfg.WaveMuzzle; float k = game.charge;
                bool weak = game.waveWant;
                var rq = Quaternion.LookRotation(dir0);
                float r = 0.018f + 0.05f * k;   // 能量球直径
                var cy = weak ? Color.Lerp(WaveCyan, new Color(0.5f, 0.55f, 0.6f), 0.6f) : WaveCyan;
                blobs.Add(c, r * 0.6f, Color.white, 1);
                var halo = cy; halo.a = 0.5f; blobs.Add(c, r * (1.05f + 0.06f * Mathf.Sin(t * 12)), halo, 1);
                // 从四周往球里吸的能量线（越靠近越短、越亮）
                int nl = weak ? 6 : 14;
                for (int i = 0; i < nl; i++)
                {
                    float ph = Mathf.Repeat(t * 1.5f + i * 0.283f, 1);
                    var dv = Fib(i, nl); float dist = Mathf.Lerp(0.10f, r * 0.45f, ph * ph);
                    var col = weak ? cy : (i % 3 == 0 ? WavePink : i % 3 == 1 ? WaveCyan : WaveYellow); col.a = Mathf.Min(1, ph * 3);
                    beamBits.Add(c + dv * dist, Quaternion.LookRotation(dv), new Vector3(0.0024f, 0.0024f, 0.01f + 0.024f * (1 - ph)), col, 1);
                }
                if (!weak)
                {
                    // 两道陀螺环，绕着发射方向反着转
                    rings.Add(c, Quaternion.AngleAxis(t * 150, dir0) * rq * Quaternion.Euler(65, 0, 0), Vector3.one * r * 0.85f, WavePink, 1);
                    rings.Add(c, Quaternion.AngleAxis(-t * 120, dir0) * rq * Quaternion.Euler(-60, 0, 50), Vector3.one * r, WaveCyan, 1);
                    // 爆炸星尖刺：垂直于发射方向往四周（长短交替），随蓄力变长
                    for (int i = 0; i < 8; i++)
                    {
                        var rad = rq * Quaternion.Euler(0, 0, i * 45 + t * 40) * Vector3.up;
                        float spike = r * (i % 2 == 0 ? 1.1f : 0.7f) * (0.85f + 0.15f * Mathf.Sin(t * 5 + i));
                        cones.Add(c + rad * r * 0.38f, YTo(rad), new Vector3(r * 0.3f, spike, r * 0.3f), i % 2 == 0 ? WaveYellow : WavePink, 1);
                    }
                }
            }
            // ── 光束 ──
            bool on = game.breathing > 0 && game.beam.HasValue && game.breathEnd.HasValue;
            var o = on ? game.beam.Value.origin : Vector3.zero; var e = on ? game.breathEnd.Value : Vector3.zero;
            var d = e - o; float L = d.magnitude;
            if (!on || L < 0.01f) { if (!on) beamAge = 0; beamCore.Draw(); beamMid.Draw(); beamOuter.Draw(); beamBits.Draw(); return; }
            float age0 = beamAge; beamAge += Time.deltaTime;
            var dir = d / L; var rot = Quaternion.LookRotation(dir);
            float grow = Mathf.Clamp01(beamAge / 0.12f), fade = Mathf.Clamp01(game.breathing / 0.25f);
            float len = L * grow, w = (1 + 0.07f * Mathf.Sin(t * 14)) * fade;
            beamCore.Add(o, rot, new Vector3(0.02f * w, 0.02f * w, len), Color.white, 1);
            var mid = WaveCyanDeep; mid.a = 0.9f; beamMid.Add(o, rot, new Vector3(0.034f * w, 0.034f * w, len), mid, 1);
            var outer = WavePinkDeep; outer.a = 0.55f; beamOuter.Add(o, rot, new Vector3(0.052f * w, 0.052f * w, len), outer, 1);
            // 手里的能量球：光束的源头，比光束粗一圈
            float orb = (0.058f + 0.005f * Mathf.Sin(t * 9)) * Mathf.Lerp(0.4f, 1, fade);
            blobs.Add(o, orb * 0.62f, Color.white, 1);
            var oh = WaveCyanDeep; oh.a = 0.6f; blobs.Add(o, orb, oh, 1);
            // 球 → 光束的喇叭口
            var fl = WavePinkDeep; fl.a = 0.5f; cones.Add(o, YTo(dir), new Vector3(orb * 1.15f, 0.13f * grow, orb * 1.15f), fl, 1);
            // 源头的爆炸星（垂直于光束、长短交替、慢慢转）
            for (int i = 0; i < 10; i++)
            {
                var rad = rot * Quaternion.Euler(0, 0, i * 36 - t * 55) * Vector3.up;
                float sl = (i % 2 == 0 ? 0.062f : 0.036f) * fade * (0.9f + 0.1f * Mathf.Sin(t * 6 + i * 2));
                cones.Add(o + rad * orb * 0.36f, YTo(rad), new Vector3(0.02f, sl, 0.02f), i % 2 == 0 ? WaveYellow : WavePink, 1);
            }
            // 刚发射的 0.4 秒：两道冲击环从手里炸开、往前推
            if (beamAge < 0.4f)
            {
                float k = beamAge / 0.4f, ek = 1 - (1 - k) * (1 - k);
                var c1 = WavePink; c1.a = 1 - k; rings.Add(o + dir * (0.02f + 0.05f * ek), Quaternion.identity, new Vector3(0.035f + 0.085f * ek, 0.012f, 0.035f + 0.085f * ek), c1, 1);
                var c2 = Color.white; c2.a = 1 - k; rings.Add(o + dir * (0.03f + 0.14f * ek), Quaternion.identity, new Vector3(0.03f + 0.05f * ek, 0.01f, 0.03f + 0.05f * ek), c2, 1);
            }
            // 两条螺旋光带缠着光束往前钻（黄 / 白；从源头的球里慢慢张开）
            const float Step = 0.0125f, Pitch = 0.15f, Flow = 0.55f;
            float hr = 0.034f * w;
            for (int si = 0; si * Step < len && si < 200; si++)
            {
                float s0 = si * Step, s1 = s0 + Step;
                for (int st = 0; st < 2; st++)
                {
                    float a0 = (s0 - t * Flow) / Pitch * 360f + st * 180f, a1 = a0 + Step / Pitch * 360f;
                    var r0 = rot * Quaternion.Euler(0, 0, a0) * Vector3.up; var r1 = rot * Quaternion.Euler(0, 0, a1) * Vector3.up;
                    var p0 = o + dir * s0 + r0 * hr * Mathf.Clamp01(s0 / 0.08f); var p1 = o + dir * s1 + r1 * hr * Mathf.Clamp01(s1 / 0.08f);
                    beamBits.Add((p0 + p1) * 0.5f, Quaternion.LookRotation(p1 - p0, r0), new Vector3(0.0095f * w, 0.0032f, (p1 - p0).magnitude * 1.1f), st == 0 ? WaveYellow : Color.white, 1);
                }
            }
            // 沿光束往前冲的能量脉冲（拉长的亮团）
            for (float s0 = Mathf.Repeat(t * 1.6f, 0.24f); s0 < len; s0 += 0.24f)
            {
                var pc = WaveCyan; pc.a = 0.42f * Mathf.Clamp01(s0 / 0.1f);
                blobs.Add(o + dir * s0, rot, new Vector3(0.064f * w, 0.064f * w, 0.11f), pc, 1);
            }
            // 外圈速度线
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45 + 20, ph = Mathf.Repeat(t * 2.2f + i * 0.37f, 1);
                var off = rot * Quaternion.Euler(0, 0, ang) * Vector3.up * (0.058f + 0.012f * (i % 3));
                var sc = new Color(1, 1, 1, 0.7f * (1 - ph));
                beamBits.Add(o + off + dir * (ph * len), rot, new Vector3(0.0016f, 0.0016f, 0.07f), sc, 1);
            }
            // 命中处
            if (grow >= 1)
            {
                if (age0 < 0.12f) pow?.Show("boom", e + Vector3.up * 0.1f);   // 光束刚打到：拟声大字
                var toCam = (game.headPos - e).normalized; var face = Quaternion.LookRotation(toCam);
                float pul = 1 + 0.12f * Mathf.Sin(t * 14);
                blobs.Add(e, 0.046f * pul * fade, Color.white, 1);
                var ih = WaveCyanDeep; ih.a = 0.5f; blobs.Add(e, 0.074f * pul * fade, ih, 1);
                // 卡通爆炸星：正对玩家、尖刺朝四周
                for (int i = 0; i < 10; i++)
                {
                    var rad = face * Quaternion.Euler(0, 0, i * 36 + Mathf.Sin(t * 2 + i) * 6) * Vector3.up;
                    float sp = (i % 2 == 0 ? 0.058f : 0.034f) * pul * fade;
                    cones.Add(e + rad * 0.024f, YTo(rad), new Vector3(0.018f, sp, 0.018f), i % 2 == 0 ? WaveYellow : WavePink, 1);
                }
                // 贴着命中处往外扩的冲击环（两道错开）
                for (int i = 0; i < 2; i++)
                {
                    float ph = Mathf.Repeat(t * 2.2f + i * 0.5f, 1);
                    var rc = i == 0 ? WaveCyan : WavePink; rc.a = (1 - ph) * fade;
                    rings.Add(e + Vector3.up * 0.004f, Quaternion.identity, Vector3.one * (0.03f + 0.10f * ph), rc, 1);
                }
                // 溅出去的火星（往上往外抛，再落下）
                for (int i = 0; i < 12; i++)
                {
                    float ph = Mathf.Repeat(t * 1.7f + i * 0.618f, 1);
                    var dv = Fib(i, 24);
                    var sp = e + dv * (0.03f + 0.15f * ph) + Vector3.down * (0.12f * ph * ph);
                    beamBits.Add(sp, Quaternion.Euler(ph * 300 + i * 40, i * 77, 0), Vector3.one * 0.008f * (1 - ph) * fade, i % 2 == 0 ? WaveYellow : Color.white, 1);
                }
            }
            beamCore.Draw(); beamMid.Draw(); beamOuter.Draw(); beamBits.Draw();
        }

        // ═══════════ 被拔起的楼：拿在手里 → 扔出去 → 落地散开 ═══════════
        readonly Dictionary<int, Transform> uprooted = new();
        void OnUproot(Ev ev)
        {
            var held = game.held.Values.FirstOrDefault(h => h.kind == "chunk" && h.chunk != null && h.chunk.from == ev.id);
            if (held == null) return;
            // OnCollapse(uproot) 已经把整栋的各层挂到一个组下面
            if (!uprooted.TryGetValue(ev.id, out var grp) || !grp) return;
            uprooted.Remove(ev.id);
            carried[held.chunk] = grp;
            pow?.Show("uproot", grp.position + Vector3.up * 0.05f);
        }

        /// <summary>12-19 双手生撕高楼：将原 Uprooted 组的楼层子物体无损拆给左手和右手各拎半截</summary>
        void OnTearSplit(Ev ev)
        {
            var sp = game.LastSplit;
            if (sp.oldSlab == null || sp.leftSlab == null || sp.rightSlab == null) return;
            if (!carried.TryGetValue(sp.oldSlab, out var grp) || !grp) return;
            carried.Remove(sp.oldSlab);
            shapeCache.Remove(grp);
            int total = grp.childCount;
            int splitAt = Mathf.Clamp(Mathf.RoundToInt(ev.n), 1, Mathf.Max(1, total - 1));
            var grpR = new GameObject("UprootedSplitR").transform; grpR.SetParent(fxRoot, false);
            grpR.SetPositionAndRotation(grp.position, grp.rotation);
            var moveList = new List<Transform>();
            for (int i = splitAt; i < total; i++) moveList.Add(grp.GetChild(i));
            foreach (var c in moveList) c.SetParent(grpR, true);
            // 将右半截子层局部高度归零对齐，避免抓握偏移
            if (grpR.childCount > 0)
            {
                float minY = float.MaxValue;
                for (int i = 0; i < grpR.childCount; i++) minY = Mathf.Min(minY, grpR.GetChild(i).localPosition.y);
                if (minY > 0.001f && minY < 10f)
                    for (int i = 0; i < grpR.childCount; i++) grpR.GetChild(i).localPosition -= Vector3.up * minY;
            }
            carried[sp.leftSlab] = grp;
            carried[sp.rightSlab] = grpR;
            var mp = ev.pos ?? grp.position;
            pow?.Show("tear", mp + Vector3.up * 0.06f);
            Sparks(mp, 24, new Color(1f, 0.72f, 0.28f), 0.45f);
            rings.Add(mp, Quaternion.identity, Vector3.one * 0.11f, new Color(1f, 0.36f, 0.72f, 0.92f), 1);
            AddDust(mp, 0.065f);
            MonsterAudio.Play("sfx_clang", mp, 0.95f, 0.58f);
            handView?.Surge("both", 1f);
            Shake(0.32f);
        }

        // ═══════════ 捏起来的民用车 / 树（11-11）：从场景里摘下来复制一份，跟手 → 飞 → 落地变残骸碎掉 ═══════════
        readonly Dictionary<object, Transform> props = new();
        /// <summary>
        /// 12-11 除了路上的车，别的东西也能捏起来扔（1-3 夜市楼上的招牌 / 灯箱）：实现这个接口、加进 propSources 即可。
        /// Peek 只看不摘（给吸附预选用），Take 把它从原处摘下来、交出一个独立的物体（之后跟手 / 飞 / 落地变残骸都走车的那一套）
        /// </summary>
        public interface IPropSource { bool Peek(Vector3 p, float r, out Vector3 at); Transform Take(Vector3 p, float r); }
        public readonly List<IPropSource> propSources = new();
        public StaticCars staticCars;   // 12-13 TrafficAudit 要读
        Vector3? PeekProp(Vector3 p, float r)
        {
            Vector3? best = null; float bd = float.MaxValue;
            foreach (var tr in Traffics) if (tr && tr.Peek(p, r, out _, out _, out var m)) { var q = (Vector3)m.GetColumn(3); float d = (q - p).sqrMagnitude; if (d < bd) { bd = d; best = q; } break; }
            foreach (var src in propSources) if (src != null && src.Peek(p, r, out var at)) { float d = (at - p).sqrMagnitude; if (d < bd) { bd = d; best = at; } }
            return best;
        }
        // 12-09：手正伸向一辆车、快合上了（MonsterGame.grabHint）→ 这辆车套一圈青白描边，告诉玩家“合手就抓它”。
        // 车是合批画的，单辆改不了属性块：用一份描边加粗、换色的材质，按它的矩阵再画一遍（本体和原来重合，只多出外面一圈描边）
        readonly Dictionary<Material, Material> hintMats = new();
        void DrawGrabHints()
        {
            foreach (var kv in game.grabHint)
            {
                var gh = kv.Value;
                float k = Mathf.Clamp01((game.time - gh.since) / 0.12f) * (0.82f + 0.18f * Mathf.Sin(Time.time * 14f));
                // 1) 可拔大楼外圈柔和青白描边预览（无需漂浮箭头，一眼知道合手可拔起）
                if (gh.building != null && gh.building.h > 0 && builder != null)
                {
                    var bv = builder.View(gh.building.id);
                    if (bv && bv.storeys != null)
                    {
                        int lim = Mathf.Min(gh.building.h, bv.storeys.Length);
                        for (int si = 0; si < lim; si++)
                        {
                            var st = bv.storeys[si]; if (!st) continue;
                            var mf = st.GetComponent<MeshFilter>(); var mr = st.GetComponent<MeshRenderer>();
                            if (!mf || !mf.sharedMesh || !mr || !mr.sharedMaterial) continue;
                            if (!hintMats.TryGetValue(mr.sharedMaterial, out var hm)) { hm = new Material(mr.sharedMaterial) { name = mr.sharedMaterial.name + "_hint" }; hintMats[mr.sharedMaterial] = hm; }
                            hm.SetColor("_OutlineColor", Color.Lerp(new Color(0.13f, 0.08f, 0.18f), new Color(0.45f, 0.96f, 1f), k));
                            hm.SetFloat("_OutlineWidth", Mathf.Lerp(0.0012f, 0.0068f, k));
                            Graphics.RenderMesh(new RenderParams(hm) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, layer = st.gameObject.layer }, mf.sharedMesh, 0, st.localToWorldMatrix);
                        }
                    }
                    continue;
                }
                if (!gh.hasProp) continue;
                bool drawn = false;
                foreach (var tr in Traffics)
                    if (tr && tr.Peek(gh.prop, 0.014f, out var mesh, out var mat, out var m))
                    {
                        drawn = true;
                        if (!hintMats.TryGetValue(mat, out var hm)) { hm = new Material(mat) { name = mat.name + "_hint" }; hintMats[mat] = hm; }
                        hm.SetColor("_OutlineColor", Color.Lerp(new Color(0.13f, 0.08f, 0.18f), new Color(0.55f, 1f, 0.95f), k));
                        hm.SetFloat("_OutlineWidth", Mathf.Lerp(0.0011f, 0.0078f, k));
                        Graphics.RenderMesh(new RenderParams(hm) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, layer = tr.gameObject.layer }, mesh, 0, m);
                        break;
                    }
                // 停着的 / 压扁的车（StaticCars）：同样的描边
                if (!drawn && staticCars != null && staticCars.PeekMesh(gh.prop, 0.014f, out var sm, out var smat, out var sxm))
                {
                    if (!hintMats.TryGetValue(smat, out var hm)) { hm = new Material(smat) { name = smat.name + "_hint" }; hintMats[smat] = hm; }
                    hm.SetColor("_OutlineColor", Color.Lerp(new Color(0.13f, 0.08f, 0.18f), new Color(0.55f, 1f, 0.95f), k));
                    hm.SetFloat("_OutlineWidth", Mathf.Lerp(0.0011f, 0.0078f, k));
                    Graphics.RenderMesh(new RenderParams(hm) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, layer = builder.root.gameObject.layer }, sm, 0, sxm);
                }
            }
        }
        // 12-09：拿在手里的楼 / 车的外形（给虚拟手贴着它握住用）：根物体的局部包围盒（第一次算好缓存）+ 根物体到世界的矩阵
        readonly Dictionary<Transform, Bounds> shapeCache = new();
        public bool HeldShape(string holder, out Matrix4x4 toWorld, out Bounds box)
        {
            toWorld = Matrix4x4.identity; box = default;
            if (game == null || !game.held.TryGetValue(holder, out var h)) return false;
            Transform t = null;
            if (h.kind == "chunk" && h.chunk != null) carried.TryGetValue(h.chunk, out t);
            else if (h.kind == "prop" && h.prop != null) props.TryGetValue(h.prop, out t);
            if (!t) return false;
            if (!shapeCache.TryGetValue(t, out box))
            {
                bool any = false; var w2l = t.worldToLocalMatrix;
                foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue;
                    var mb = mf.sharedMesh.bounds; var m = w2l * mf.transform.localToWorldMatrix;
                    for (int c = 0; c < 8; c++)
                    {
                        var q = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                        if (!any) { box = new Bounds(q, Vector3.zero); any = true; } else box.Encapsulate(q);
                    }
                }
                if (!any) return false;
                if (shapeCache.Count > 64) shapeCache.Clear();
                shapeCache[t] = box;
            }
            toWorld = t.localToWorldMatrix;
            return true;
        }

        // 12-09：渲染前手又挪了一点（MonsterInput.LateShift）：手里的车 / 楼跟着挪同样多，不落后于画出来的手
        void OnLateHands()
        {
            if (game == null || paused || !input) return;
            foreach (var kv in game.held)
            {
                var d = kv.Key == "left" ? input.LateShift[0] : kv.Key == "right" ? input.LateShift[1] : (input.LateShift[0] + input.LateShift[1]) * 0.5f;
                if (d == Vector3.zero) continue;
                var h = kv.Value;
                if (h.kind == "chunk" && h.chunk != null && carried.TryGetValue(h.chunk, out var g) && g) g.position += d;
                else if (h.kind == "prop" && h.prop != null && props.TryGetValue(h.prop, out var t) && t) t.position += d;
            }
        }

        object TakeProp(Vector3 p, float r)
        {
            // 别的来源（招牌）比最近的车更近：先摘它
            IPropSource near = null; float nd = float.MaxValue;
            foreach (var src in propSources) if (src != null && src.Peek(p, r, out var at)) { float d = (at - p).sqrMagnitude; if (d < nd) { nd = d; near = src; } }
            if (near != null)
            {
                bool carCloser = false;
                foreach (var tr in Traffics) if (tr && tr.Peek(p, r, out _, out _, out var m) && ((Vector3)m.GetColumn(3) - p).sqrMagnitude < nd) { carCloser = true; break; }
                if (!carCloser)
                {
                    var t = near.Take(p, r);
                    if (t) { t.SetParent(fxRoot, true); var key = new object(); props[key] = t; return key; }
                }
            }
            foreach (var tr in Traffics)
                if (tr && tr.TryTake(p, r, out var mesh, out var mat, out var m))
                {
                    var go = new GameObject("HeldCar"); go.transform.SetParent(fxRoot, false);
                    go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation); go.transform.localScale = m.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var key = new object(); props[key] = go.transform;
                    return key;
                }
            // 11-11 用户：树这类很小的东西不要能拿（太小了捏不住），但能被拍扁 / 压扁（见 CrushProps）
            return null;
        }

        // ───────── 被压扁的车（11-17 用户：楼压到车，车应该被压扁；车停下以后敌方载具会从停着的车里穿过去）─────────
        // 以前路上的车只有被手拍才有反应（拍成残骸翻两下、碎掉），楼倒在车上、瓦砾堆在车上、军车开过去，车都原样立在那儿、互相穿插。现在：
        //   · 压扁 FlattenCars：车在 0.1 秒里被压瘪（高度剩四分之一、摊开一点、歪着），留在原地不消失（最多留 80 辆）。
        //     触发：倒下的楼砸到的那一条、原地塌碎的楼的瓦砾堆范围、扔出去的楼 / 机甲落地的地方、双手砸地的震波、手拍、以及重型军车（坦克、装甲车、导弹车、机甲）碾过；
        //   · 撞开 RamCars：轻型军车（警车、维修车、巡逻艇）撞上停着的车，把它顺着路往前顶飞，翻滚半秒碎掉。
        // 两种都是把车从车流里摘出来（Traffic.TryTake），所以不会再和别的东西穿插。
        class FlatCar { public Transform t; public Vector3 s0, p0; public float age, minY, smokeT; public bool tight; }   // tight：前后紧贴着别的车，原样压扁（不摊开）
        readonly List<FlatCar> flats = new(); float flatSfx; Traffic[] traffics;
        Traffic[] Traffics => traffics ??= builder.root.GetComponentsInChildren<Traffic>(true);
        Transform CarObject(string name, Mesh mesh, Material mat, Matrix4x4 m)
        {
            var go = new GameObject(name); go.transform.SetParent(fxRoot, false);
            go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation); go.transform.localScale = m.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
        // 12-13 压扁一辆从车流里摘下来的车：随机歪一点、摊开一点（长 +8%、宽 +16%）—— 但摊开 / 歪斜后的车身要是盖到旁边紧跟着的车（巡检里 7mm），
        // 就原样压扁：不歪、不摊开，占地还是原来那块（原来那块在车流里本来就不和别的车重叠）
        bool SpreadHitsTraffic(Transform t, Mesh mesh)   // 摊开后（长 +8%、宽 +16%，按现在的朝向）的车身会不会盖到车流里的车
        {
            var e = mesh.bounds.extents; var ls = t.lossyScale;
            var half = new Vector2(e.z * ls.z * 1.08f, e.x * ls.x * 1.16f) + Vector2.one * 0.0005f;
            foreach (var tr in Traffics)
            {
                if (!tr || tr.name == "Boats") continue; float sc = tr.scale;
                foreach (var L in tr.lanes) foreach (var c in L.cars)
                {
                    if (c.hidden || !c.t || c.t.localScale.x < 0.5f) continue;
                    float hl = c.len * sc * 0.5f;
                    if (Enemies.Overlap(t.position, t.forward, half, c.t.position, c.t.forward, new Vector2(hl, hl * 0.45f))) return true;
                }
            }
            return false;
        }
        void ApplyFlatLook(Transform t, Mesh mesh)
        {
            // 12-18 压扁汽车保留清晰完整的原车形状（彻底去掉会遮糊车形的黑球与畸变拉扯），仅整体压暗变焦黑并熄灭车灯
            var mr = t.GetComponent<MeshRenderer>();
            if (mr)
            {
                mpb.Clear();
                Color orig = (mr.sharedMaterial && mr.sharedMaterial.HasProperty("_BaseColor")) ? mr.sharedMaterial.GetColor("_BaseColor") : Color.white;
                mpb.SetColor("_BaseColor", new Color(orig.r * 0.22f, orig.g * 0.21f, orig.b * 0.23f, orig.a));
                mpb.SetFloat("_NightGlow", 0f);
                mr.SetPropertyBlock(mpb);
            }
            Sparks(t.position + Vector3.up * 0.008f, 6, new Color(1f, 0.78f, 0.35f), 0.18f);
            AddDust(t.position + Vector3.up * 0.004f, 0.018f);
        }
        void FlattenTaken(Transform t, Mesh mesh, Quaternion baseRot)
        {
            var e = mesh.bounds.extents; var ls = t.lossyScale;
            t.rotation = baseRot * Quaternion.Euler(Random.Range(-5f, 5f), Random.Range(-11f, 11f), Random.Range(-8f, 8f));
            bool tight = SpreadHitsTraffic(t, mesh);
            if (tight) t.rotation = baseRot;
            ApplyFlatLook(t, mesh);
            flats.Add(new FlatCar { t = t, s0 = t.localScale, p0 = t.position, minY = mesh.bounds.min.y, tight = tight, smokeT = 3.5f });
            staticCars?.Add(t, true);   // 12-11：压扁的车也能抓
            Traffic.Obstacles.Add(new Traffic.Obstacle { t = t, r = e.z * ls.z * (tight ? 1 : 1.12f) });   // 12-13 压扁在车道上：后面的车停下、再把它顶到路边
        }
        /// <summary>把 p 周围 r 内的车压扁（最多 max 辆）。loud = 弹拟声字、出声音（成片压扁时只响一次）</summary>
        public int FlattenCars(Vector3 p, float r, int max = 4, bool loud = true)
        {
            int n = 0;
            foreach (var tr in Traffics)
            {
                // 12-18 严禁把海面巨型邮轮/货轮/船只当成小汽车直接压扁！
                if (!tr || tr.name == "Boats") continue;
                while (n < max && tr.TryTake(p, r, out var mesh, out var mat, out var m))
                {
                    var t = CarObject("FlatCar", mesh, mat, m); FlattenTaken(t, mesh, t.rotation);
                    n++;
                }
            }
            // 12-11：停着的车（停车场 / 院子）也会被压扁：原地压扁、留着，压扁后照样能抓（StaticCars）
            while (n < max && staticCars != null && staticCars.TakeForFlatten(p, r) is Transform st)
            {
                st.SetParent(fxRoot, true); st.rotation *= Quaternion.Euler(Random.Range(-4f, 4f), Random.Range(-9f, 9f), Random.Range(-7f, 7f));
                var smf = st.GetComponent<MeshFilter>();
                ApplyFlatLook(st, smf ? smf.sharedMesh : null);
                flats.Add(new FlatCar { t = st, s0 = st.localScale, p0 = st.position, minY = smf && smf.sharedMesh ? smf.sharedMesh.bounds.min.y : 0, tight = smf && smf.sharedMesh && SpreadHitsTraffic(st, smf.sharedMesh), smokeT = 3.5f });
                staticCars.Add(st, true);
                n++;
            }
            if (n > 0 && loud && Time.time > flatSfx) { flatSfx = Time.time + 0.3f; pow?.Show("smack", p + Vector3.up * 0.04f); MonsterAudio.Play("sfx_smash", p, 0.5f, 1.5f); }
            while (flats.Count > 80) { if (flats[0].t) Destroy(flats[0].t.gameObject); flats.RemoveAt(0); }
            return n;
        }
        /// <summary>沿一条线（倒下的楼）压扁</summary>
        public int FlattenCarsAlong(Vector3 a, Vector3 b, float r, Zone z)
        {
            int n = 0; float len = Vector3.Distance(a, b); int steps = Mathf.Max(1, Mathf.CeilToInt(len / Mathf.Max(0.01f, r)));
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector3.Lerp(a, b, (float)i / steps);
                if (z != null && Support(z, p, z.origin.y) > z.origin.y + 0.004f) continue;   // 这一点上有楼接着：瓦砾落在楼顶，压不到街上的车
                n += FlattenCars(p, r, 3, false);
            }
            return n;
        }
        /// <summary>军车开到 p（车头朝 fwd）：heavy 碾扁，否则把车顺着路顶飞</summary>
        /// <summary>12-13 敌车车身（长方形）碰上的民用车：重型碾扁、轻型顶飞 —— 转弯时车角先碰上，只看车头中点会晚一截、车身插进去 1cm 多</summary>
        public void RamCarsBox(Enemy e, bool heavy)
        {
            var f = e.fwd; f.y = 0; if (f.sqrMagnitude < 1e-6f) return; f.Normalize();
            var A = Enemies.FootOf(e) + new Vector2(0.001f, 0.0005f) * Enemies.Scale; var p = e.pos;
            foreach (var tr in Traffics)
            {
                if (!tr || tr.name == "Boats") continue; float sc = tr.scale;
                bool Hit(Traffic.Car c) { float hl = c.len * sc * 0.5f; var d = c.t.position - p; d.y = 0; return d.sqrMagnitude < (A.x + hl) * (A.x + hl) && Enemies.Overlap(p, f, A, c.t.position, c.t.forward, new Vector2(hl, hl * 0.45f)); }
                if (!tr.TryTakeWhere(Hit, out var mesh, out var mat, out var m)) continue;
                var t = CarObject(heavy ? "FlatCar" : "RammedCar", mesh, mat, m);
                if (heavy)
                {
                    FlattenTaken(t, mesh, t.rotation);
                }
                else AddWreck(t, f * 0.16f + Vector3.up * 0.2f, 0.5f);
                if (Time.time > flatSfx) { flatSfx = Time.time + 0.3f; pow?.Show("crash", p + Vector3.up * 0.04f); MonsterAudio.Play("sfx_clang", p, 0.5f, heavy ? 0.9f : 1.3f); }
                return;
            }
        }
        public void RamCars(Vector3 p, float r, Vector3 fwd, bool heavy)
        {
            if (heavy) { FlattenCars(p, r, 2); return; }
            foreach (var tr in Traffics)
                if (tr && tr.TryTake(p, r, out var mesh, out var mat, out var m))
                {
                    var t = CarObject("RammedCar", mesh, mat, m);
                    AddWreck(t, fwd * 0.16f + Vector3.up * 0.2f, 0.5f);
                    if (Time.time > flatSfx) { flatSfx = Time.time + 0.3f; pow?.Show("crash", p + Vector3.up * 0.04f); MonsterAudio.Play("sfx_clang", p, 0.5f, 1.3f); }
                    return;
                }
        }
        // 12-13 堵着的车等了 1.5 秒：把压扁的车慢慢顶到路边（1.2 秒：先往前拱一点、再横着蹭到路沿外、顺带转个角度），顶出去后不再挡路
        readonly Dictionary<Traffic.Obstacle, (Vector3 a, Vector3 b, Quaternion ra, Quaternion rb, float t)> shoves = new();
        void UpdateObstacles(float dt)
        {
            Traffic.Movers.Clear();
            if (game != null)
                foreach (var e in game.enemies)
                    if (!e.dead && !e.air && e.type != null && Enemies.Types.TryGetValue(e.type, out var T) && T.ground) Traffic.Movers.Add((e.pos, e.fwd, Enemies.FootOf(e)));
            var L = Traffic.Obstacles;
            for (int i = L.Count - 1; i >= 0; i--)
            {
                var o = L[i]; if (!o.t) { L.RemoveAt(i); shoves.Remove(o); continue; }
                if (!o.pushing && o.push > 1.5f && !o.fixedObs && Time.time >= o.holdUntil)
                {
                    var a = o.t.position; var b2 = a; var rb2 = o.t.rotation; bool found = false;
                    // 12-13 找一个不压任何车道的落点：右手边优先，再斜前 / 斜后 / 左边，由近到远（原来一律往右推 3.6cm，在路口里正好推进横向车道、还从路障名单里删了，车从它身上开过去）
                    float hw = o.r * 0.8f;   // 推完会转 18～35°：斜着的车身横向占得比半宽多
                    for (int ri = 0; ri < 6 && !found; ri++)
                    {
                        float dist = (0.036f + ri * 0.02f) * o.pushScale;   // 最远约 13.6cm（城里单位）：路口正中也够得到街角
                        for (int ai = 0; ai < 8 && !found; ai++)
                        {
                            float ang = (ai % 2 == 0 ? 1 : -1) * ((ai + 1) / 2) * 30f;   // 0, ±30, ±60, ±90 …（相对右手边）
                            var dir = Quaternion.AngleAxis(ang, Vector3.up) * o.pushDir;
                            var c2 = a + dir * dist;
                            var rr = Quaternion.AngleAxis(Random.Range(18f, 35f), Vector3.up) * o.t.rotation;
                            float oL = o.foot.x > 0 ? o.foot.x * 2 : o.r * 2, oW = o.foot.x > 0 ? o.foot.y * 2 : o.r * 0.9f;
                            if (!Traffic.OnAnyLane(c2, hw) && !Traffic.CarInPath(a, c2, hw * 0.8f) && KnockFits(NearestZone(c2), c2, rr, oL, oW, null, o.t)) { b2 = c2; rb2 = rr; found = true; }   // 12-14 整个车身都在路面上、不压任何车（停着的 / 撞开的）/ 护盾 / 状态牌（原来只看中心点在不在路面格子上）   // 12-14 还要落在路面格子上（原来可能顶进塌楼废墟 / 楼里）   // 落点不压车道、推过去的路上也没有车（原来横着推过对面车道，蹭进停在红灯前的车）
                        }
                    }
                    // 12-14 被军车硬顶、四周又找不到不压车道的落点：顶到车道边上也行（还是不压任何车、不进楼）—— 不然军车永远堵在它后面
                    if (!found && o.rammed)
                        for (int ri = 0; ri < 4 && !found; ri++)
                            for (int ai = 0; ai < 8 && !found; ai++)
                            {
                                float dist = (0.03f + ri * 0.015f) * o.pushScale, ang = (ai % 2 == 0 ? 1 : -1) * ((ai + 1) / 2) * 30f;
                                var c2 = a + Quaternion.AngleAxis(ang, Vector3.up) * o.pushDir * dist;
                                var rr = Quaternion.AngleAxis(Random.Range(25f, 45f), Vector3.up) * o.t.rotation;
                                float oL = o.foot.x > 0 ? o.foot.x * 2 : o.r * 2, oW = o.foot.x > 0 ? o.foot.y * 2 : o.r * 0.9f;
                                if (!Traffic.CarInPath(a, c2, hw * 0.6f) && KnockFits(NearestZone(c2), c2, rr, oL, oW, null, o.t)) { b2 = c2; rb2 = rr; found = true; }
                            }
                    if (!found && o.rammed)
                    {
                        // 12-14 四周挤满了车 / 路灯 / 楼：每半秒再找一次；找了 1.5 秒还是没地方，装甲车直接碾过去（不然它永远堵在这儿）
                        o.push = 0; o.ramFail += 0.5f; o.holdUntil = Time.time + 0.5f;
                        if (o.ramFail >= 1.5f) { RunOver(o.t); shoves.Remove(o); L.RemoveAt(i); }
                        continue;
                    }
                    if (!found) { o.push = 0; continue; }   // 四周都是车道：继续当路障（车照样停下等），过会儿再试
                    o.pushing = true;
                    shoves[o] = (a, b2, o.t.rotation, rb2, 0);
                    MonsterAudio.Play("sfx_clang", a, o.rammed ? 0.45f : 0.25f, o.rammed ? 0.65f : 0.8f);   // 军车硬顶：更重的一声
                    if (o.rammed) AddDust(a, 0.01f);
                }
                if (shoves.TryGetValue(o, out var sh))
                {
                    sh.t += dt / 1.2f; float k = Mathf.Clamp01(sh.t); k = k * k * (3 - 2 * k);
                    o.t.SetPositionAndRotation(Vector3.Lerp(sh.a, sh.b, k), Quaternion.Slerp(sh.ra, sh.rb, k));
                    if (sh.t >= 1)
                    {
                        shoves.Remove(o); AddDust(o.t.position, 0.008f);
                        // 12-14 放宽落点顶过去的（还压着车道边）：继续当路障（民用车照样停下，不从它身上开过去），下一辆军车再往外顶
                        if (o.rammed && Traffic.OnAnyLane(o.t.position, o.r * 0.8f)) { o.pushing = false; o.push = 0; o.rammed = false; continue; }
                        L.RemoveAt(i); continue;
                    }
                    shoves[o] = sh;
                }
            }
        }
        // 12-14 装甲车碾过一辆没处可顶的车：还没压扁的先压扁，然后压进路面、越来越薄，最后没了
        readonly List<(Transform t, float age, Vector3 s0, Vector3 p0)> grinds = new();
        void RunOver(Transform t)
        {
            if (!t) return;
            bool flat = flats.Exists(f => f.t == t);
            if (!flat)
            {
                var mf = t.GetComponent<MeshFilter>(); t.SetParent(fxRoot, true); t.name = "FlatCar";
                flats.Add(new FlatCar { t = t, s0 = t.localScale, p0 = t.position, minY = mf && mf.sharedMesh ? mf.sharedMesh.bounds.min.y : 0, tight = true });
                MonsterAudio.Play("sfx_smash", t.position, 0.45f, 1.3f);
            }
            else MonsterAudio.Play("sfx_clang", t.position, 0.35f, 0.55f);
            staticCars?.Forget(t);   // 正在被碾进路面：不能再抓
            AddDust(t.position + Vector3.up * 0.003f, 0.014f);
            grinds.Add((t, -3f, Vector3.zero, Vector3.zero));   // 等装甲车车身真的开上来（最多 3 秒）再往路面里碾 —— 消失过程被车身盖住，读起来是“碾过去了”，不是自己陷下去
        }
        void UpdateGrinds(float dt)
        {
            for (int i = grinds.Count - 1; i >= 0; i--)
            {
                var g = grinds[i]; if (!g.t) { grinds.RemoveAt(i); continue; }
                float a0 = g.age; g.age += dt;
                if (g.age < 0)
                {
                    // 有敌车的车身压到它上面了：马上开始碾（压扁动画至少走完 0.1 秒）
                    if (g.age > -2.85f)
                    {
                        var mf = g.t.GetComponent<MeshFilter>(); var ex = mf && mf.sharedMesh ? mf.sharedMesh.bounds.extents : Vector3.one * 0.01f; var ls = g.t.lossyScale;
                        var half = new Vector2(ex.z * ls.z, ex.x * ls.x);
                        foreach (var (mp, mfw, foot) in Traffic.Movers) if (Enemies.Overlap(mp, mfw, foot, g.t.position, g.t.forward, half)) { g.age = 0; break; }
                    }
                    grinds[i] = g; continue;
                }
                if (a0 < 0 || g.s0 == Vector3.zero) { g.s0 = g.t.localScale; g.p0 = g.t.position; flats.RemoveAll(f => f.t == g.t); }   // 从这一刻的样子开始碾
                float k = Mathf.Clamp01(g.age / 0.45f), e = k * k;
                g.t.localScale = new Vector3(g.s0.x * (1 + 0.06f * e), g.s0.y * Mathf.Lerp(1, 0.04f, e), g.s0.z * (1 + 0.04f * e));
                g.t.position = g.p0 - Vector3.up * 0.0015f * e;
                if (k >= 1) { AddDust(g.t.position, 0.008f); Destroy(g.t.gameObject); grinds.RemoveAt(i); continue; }
                grinds[i] = g;
            }
        }
        void UpdateFlats(float dt)
        {
            UpdateObstacles(dt); UpdateGrinds(dt);
            for (int i = flats.Count - 1; i >= 0; i--)
            {
                var f = flats[i]; if (!f.t) { flats.RemoveAt(i); continue; }
                // 压扁后持续几秒冒受损黑烟与偶发漏电火花（俯视辨识度极高）
                if (f.smokeT > 0)
                {
                    f.smokeT -= dt;
                    if (Random.value < dt * 2.4f && puffs.Count < 155)
                        puffs.Add(new Puff { pos = f.t.position + Vector3.up * 0.008f, vel = Vector3.up * 0.045f + Random.insideUnitSphere * 0.012f, size = 0.010f, grow = 1.9f, life = 0.9f, col = new Color(0.20f, 0.19f, 0.23f) });
                    if (Random.value < dt * 1.1f) Sparks(f.t.position + Vector3.up * 0.006f, 2, new Color(1f, 0.85f, 0.4f), 0.12f);
                }
                if (f.age >= 0.1f) continue;
                f.age += dt; float k = Mathf.Clamp01(f.age / 0.1f); k *= k; float sy = Mathf.Lerp(1, 0.24f, k);
                // 保持清晰汽车轮廓，仅极轻微外扩 4%，绝不压成看不出形状的一坨
                float g = f.tight ? 0 : k; f.t.localScale = new Vector3(f.s0.x * (1 + 0.04f * g), f.s0.y * sy, f.s0.z * (1 + 0.03f * g));
                f.t.position = f.p0 + Vector3.up * (f.minY * f.s0.y * (1 - sy));
            }
        }

        /// <summary>手拍 / 压到的地方：半径 r 内的街道可拆件（树/路灯/红绿灯/公交亭/喷泉/长椅/塔吊等）被破坏，路上的车被压扁</summary>
        int CrushProps(Vector3 p, float r)
        {
            int n = BreakStreetProps(p, r, Vector3.zero);
            n += FlattenCars(p, r, r > 0.08f ? 8 : 1);   // 手拍一辆；双手砸地的震波范围大，一次压一片
            if (r > 0.08f && Docks) n += Docks.HitPoint(p, Vector3.down * 0.4f, r, 1, 3);   // 12-14 震波：码头的箱子 / 岸桥 / 船也挨一下
            return n;
        }
        void UpdateProps(float dt)
        {
            foreach (var h in game.held.Values)
                if (h.kind == "prop" && h.prop != null && props.TryGetValue(h.prop, out var t) && t && h.hasPos)
                {
                    var b = PropBounds(t);
                    t.position += h.pos - b.center;   // 手捏住它的中间
                    t.rotation = Quaternion.Slerp(t.rotation, t.rotation * Quaternion.Euler(Mathf.Sin(Time.time * 9) * 4, 0, Mathf.Sin(Time.time * 7) * 5), 0.2f);
                }
            foreach (var f in game.flying)
                if (f.prop != null && props.TryGetValue(f.prop, out var t) && t)
                {
                    var b = PropBounds(t); t.position += f.pos - b.center;
                    t.rotation = Quaternion.Euler(f.spin * (dt * Mathf.Rad2Deg)) * t.rotation;
                }
            keyBuf.Clear(); foreach (var k0 in props.Keys) keyBuf.Add(k0);
            foreach (var key in keyBuf)
            {
                if (InPlay(key, true)) continue;
                var t = props[key]; props.Remove(key);
                if (!t) continue;
                // 12-20 扔出的集装箱落地绝不消失：交回 VrDocks 变为压扁压缩报废残骸（落海则溅水花涟漪）
                if (Docks && t.name.Contains("Container"))
                {
                    Docks.KeepDroppedContainer(t);
                    continue;
                }
                // 12-20 扔出的整段高架桥跨落地：炸碎成大瓦砾堆并在原地留下钢筋废墟
                if (t.name.Contains("GrabbedViaductSpan"))
                {
                    var p0 = t.position;
                    AddGenericRubbleBase(p0, 0.14f, 0.09f, new Color(0.52f, 0.52f, 0.56f), false, true);
                    ShatterChunk(t, new Color(0.52f, 0.52f, 0.56f), Vector3.up * 0.08f, 24, 0.65f);
                    AddDust(p0, 0.08f);
                    MonsterAudio.Play("sfx_collapse", p0, 0.85f, 0.85f);
                    continue;
                }
                AddWreck(t, new Vector3(Random.Range(-0.15f, 0.15f), 0.15f, Random.Range(-0.15f, 0.15f)));   // 其他小道具：翻滚一下变残骸
            }
        }
        static Bounds PropBounds(Transform t)
        {
            Bounds b = new(t.position, Vector3.zero); bool f = true;
            foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (f) { b = r.bounds; f = false; } else b.Encapsulate(r.bounds); }
            return b;
        }

        // 车砸在高楼中间（11-11）：楼不塌，只在撞击点崩出一把碎块（往撞来的反方向飞）+ 扬尘 + “咔！”
        /// <summary>子弹打在楼 / 桌沿上（11-17：弹药不再穿楼）：一小撮黄白火星朝来的方向溅回去 + 一点墙灰 + 很轻的一声“叮”</summary>
        void OnRicochet(Ev ev)
        {
            var p = ev.pos.Value; var back = ev.dir.HasValue ? -ev.dir.Value : Vector3.up;
            for (int i = 0; i < 5; i++)
                shards.Add(new Shard { p = p, v = (back + Random.insideUnitSphere * 0.8f).normalized * Random.Range(0.08f, 0.2f) + Vector3.up * 0.05f, r = Random.rotation, spin = Random.insideUnitSphere * 14, s = new Vector3(0.006f, 0.0013f, 0.0026f), life = Random.Range(0.22f, 0.4f), c = i % 2 == 0 ? Color.white : new Color(1f, 0.85f, 0.35f) });
            blobs.Add(p, 0.012f, new Color(1f, 0.92f, 0.6f, 0.9f), 1);
            MonsterAudio.Play("sfx_clang", p, 0.22f, 1.9f + Random.value * 0.4f);
        }

        void OnChip(Ev ev)
        {
            var b = B(game, ev.id); if (b == null || !ev.pos.HasValue) return;
            var p = ev.pos.Value; var back = ev.dir.HasValue ? -ev.dir.Value : Vector3.up;
            var tint = BuildingTint(b);
            int k = b.StoreyAt(Mathf.Max(0, p.y - b.Base.y));
            // 12-18 逐级损伤：在受击墙面砸出凹坑裂痕 + 碎玻璃灭灯 + 按材质飞溅碎片 + 拳面冲击气浪环（无手柄触觉视觉代偿）
            MarkLayerDamage(b, k, 0.48f);
            AddWallDent(b, k, p, ev.dir ?? Vector3.forward, b.modH * 0.72f);
            EmitMaterialDebris(p, b.style, back, Mathf.Clamp(4 + Mathf.RoundToInt(ev.n), 5, 10));
            float ringS = Mathf.Clamp(b.modH * 1.45f, 0.035f, 0.09f);
            rings.Add(p + back.normalized * 0.008f, Quaternion.identity, new Vector3(ringS, ringS * 0.16f, ringS), new Color(0.95f, 0.88f, 0.76f, 0.78f), 1);
            handView?.Surge("both", 0.65f);
            int n = Mathf.Clamp(4 + Mathf.RoundToInt(ev.n) * 2, 5, 14);
            for (int i = 0; i < n; i++)
            {
                float sz = b.modH * Random.Range(0.25f, 0.6f);
                rubs.Add(new Rub
                {
                    p = p + Random.insideUnitSphere * b.modH * 0.4f, s = new Vector3(sz, sz * Random.Range(0.3f, 0.6f), sz * Random.Range(0.6f, 1f)), r = Random.rotation,
                    v = (back + Random.insideUnitSphere * 0.6f).normalized * Random.Range(0.08f, 0.22f) + Vector3.up * 0.06f,
                    spin = Random.insideUnitSphere * 9, z = b.zone, c = RubColor(tint), floor = b.zone.origin.y, check = Random.value * 0.3f,
                });
            }
            AddDust(p, 0.03f);
            pow?.Show("crash", p + Vector3.up * 0.03f);
            // 12-18 VR 大建筑临断预警（大厦将倾态）：累积裂痕临近断折时，楼体永久微倾 2.6°–3.8° 并持续掉落零星混凝土碎屑与嘎吱声
            if (VrLevels.On && b.h >= 4 && b.dmg >= 2.6f)
            {
                var bv = builder.View(b.id);
                if (bv && !leaningBldgs.ContainsKey(b.id))
                {
                    builder.Detach(bv);
                    var tiltDir = ev.dir.HasValue && ev.dir.Value.sqrMagnitude > 1e-4f ? new Vector3(ev.dir.Value.x, 0, ev.dir.Value.z).normalized : Vector3.forward;
                    var ax = Vector3.Cross(Vector3.up, tiltDir);
                    float ang = Mathf.Clamp(2.6f + (b.h >= 8 ? 1.1f : 0.4f), 2.5f, 4.0f);
                    bv.transform.rotation = Quaternion.AngleAxis(ang, ax) * bv.transform.rotation;
                    leaningBldgs[b.id] = (b, Time.time + 0.35f);
                    MonsterAudio.Play("sfx_creak", p, 0.65f, 0.62f);
                }
            }
        }
        readonly Dictionary<int, (Building b, float nextDrop)> leaningBldgs = new();
        HandView FindHand()
        {
            if (handView) return handView;
            if (Time.time < handLookCd) return null;
            handLookCd = Time.time + 1.5f;
            foreach (var hv0 in FindObjectsByType<HandView>(FindObjectsSortMode.None)) if (!hv0.ghost) { handView = hv0; break; }
            return handView;
        }
        float handLookCd, rageSparkCd;
        readonly List<int> tmpRmIds = new();
        readonly List<int> tmpKeys = new();

        // 12-18 VR 模式连根拔楼结构感：拉扯蓄力期间楼身高频震颤 + 底座崩碎块/扬尘/火花/钢筋嘎吱断裂声
        readonly Dictionary<int, (BuildingView v, Vector3 p0, Quaternion r0, float until, float k)> pullShakes = new();
        void OnPullStrain(Ev ev)
        {
            var b = B(game, ev.id); var v = builder != null ? builder.View(ev.id) : null;
            if (b == null || !v) return;
            builder.Detach(v);
            float k = Mathf.Clamp01(ev.r);
            if (!pullShakes.TryGetValue(b.id, out var st)) st = (v, v.transform.position, v.transform.rotation, 0, k);
            pullShakes[b.id] = (v, st.p0, st.r0, Time.time + 0.16f, k);
            var bp = b.Base + Vector3.up * 0.008f;
            float rad = Mathf.Max(b.fw, b.fd) * 0.55f;
            AddDust(bp + new Vector3(Random.Range(-rad, rad), 0, Random.Range(-rad, rad)), 0.024f + k * 0.02f);
            Sparks(bp + new Vector3(Random.Range(-rad, rad), 0.01f, Random.Range(-rad, rad)), 4 + Mathf.RoundToInt(k * 6), new Color(1f, 0.82f, 0.45f), 0.22f);
            MonsterAudio.Play("sfx_creak", bp, 0.42f + k * 0.35f, 0.72f + k * 0.35f);
            // 12-18 拔楼蓄力时巨兽双爪脉动发亮、指缝迸过载电弧与扬尘
            var hvPull = FindHand();
            if (hvPull)
            {
                hvPull.Surge("both", 0.35f + k * 0.65f);
                for (int s = 0; s < 2; s++)
                    if (hvPull.TryPalmWorld(s == 1, out var hp))
                        Sparks(hp, 2 + Mathf.RoundToInt(k * 3), new Color(0.55f, 0.92f, 1f), 0.16f);
            }
            var tint = BuildingTint(b);
            for (int i = 0; i < 4; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                rubs.Add(new Rub
                {
                    p = bp + d * rad, s = Vector3.one * (b.modH * Random.Range(0.22f, 0.42f)), r = Random.rotation,
                    v = d * Random.Range(0.06f, 0.16f) + Vector3.up * Random.Range(0.08f, 0.18f),
                    spin = Random.insideUnitSphere * 11, z = b.zone, c = RubColor(tint), floor = b.zone.origin.y, check = 0.25f
                });
            }
            Shake(0.08f + k * 0.14f);
        }

        void UpdateCarried(float dt)
        {
            // 推进 VR 拔楼蓄力震颤与松手回正（零 GC 复用缓存列表）
            if (pullShakes.Count > 0)
            {
                tmpRmIds.Clear();
                float now = Time.time;
                foreach (var kv in pullShakes)
                {
                    var st = kv.Value;
                    if (!st.v || !st.v.gameObject.activeInHierarchy || now > st.until)
                    {
                        if (st.v) st.v.transform.SetPositionAndRotation(st.p0, st.r0);
                        tmpRmIds.Add(kv.Key);
                    }
                    else
                    {
                        // VR 拔楼沉重过程：振幅渐强、伴随缓慢拔离地基向上扯动与受力微倾
                        float amp = 0.004f + st.k * 0.011f;
                        float lift = st.k * st.k * 0.034f;
                        var j = new Vector3(Mathf.Sin(now * 62f + kv.Key) * amp, lift, Mathf.Cos(now * 68f + kv.Key) * amp);
                        st.v.transform.SetPositionAndRotation(st.p0 + j, st.r0 * Quaternion.Euler(Mathf.Sin(now * 38f) * 3.2f * st.k, 0, Mathf.Cos(now * 44f) * 3.2f * st.k));
                    }
                }
                for (int i = 0; i < tmpRmIds.Count; i++) pullShakes.Remove(tmpRmIds[i]);
            }
            // 12-18 临断微倾大楼持续掉落零星混凝土碎屑与嘎吱预警（零 GC 复用列表）
            if (leaningBldgs.Count > 0)
            {
                float now = Time.time;
                tmpRmIds.Clear(); tmpKeys.Clear();
                foreach (var k in leaningBldgs.Keys) tmpKeys.Add(k);
                for (int i = 0; i < tmpKeys.Count; i++)
                {
                    int id = tmpKeys[i];
                    var st = leaningBldgs[id];
                    if (st.b == null || st.b.h <= 0) { tmpRmIds.Add(id); continue; }
                    if (now >= st.nextDrop)
                    {
                        var sp = st.b.Base + Vector3.up * (st.b.TopH(st.b.h) * Random.Range(0.45f, 0.92f)) + Random.insideUnitSphere * (st.b.Foot * 0.38f);
                        rubs.Add(new Rub
                        {
                            p = sp, s = Vector3.one * (st.b.modH * Random.Range(0.14f, 0.28f)), r = Random.rotation,
                            v = Random.insideUnitSphere * 0.025f, spin = Random.insideUnitSphere * 7f,
                            z = st.b.zone, c = RubColor(BuildingTint(st.b)), floor = st.b.zone.origin.y, check = 0.25f
                        });
                        if (Random.value < 0.28f) MonsterAudio.Play("sfx_creak", sp, 0.28f, Random.Range(0.58f, 0.72f));
                        leaningBldgs[id] = (st.b, now + Random.Range(0.55f, 1.05f));
                    }
                }
                for (int i = 0; i < tmpRmIds.Count; i++) leaningBldgs.Remove(tmpRmIds[i]);
            }
            // 12-18 满怒实体化反馈：双掌自然间歇迸出紫粉等离子电弧火星，不用塑料 UI 弹窗提醒
            if (game != null && game.rage >= Cfg.RageMax * 0.99f && Time.time >= rageSparkCd)
            {
                rageSparkCd = Time.time + 0.22f;
                var hvRage = FindHand();
                if (hvRage)
                    for (int s = 0; s < 2; s++)
                        if (hvRage.TryPalmWorld(s == 1, out var hp))
                            Sparks(hp, 2, new Color(1f, 0.35f, 0.95f), 0.14f);
            }
            UpdateProps(dt);
            foreach (var h in game.held.Values)
                if (h.kind == "chunk" && carried.TryGetValue(h.chunk, out var g) && h.hasPos)
                {
                    // 抓哪儿就提哪儿；12-18 VR 模式拎起高楼带沉重惯性滞后感，不再像 MR 桌面小积木一样轻飘飘贴手
                    float gy = h.grabY >= 0 ? h.grabY : h.chunk.mods * h.chunk.modH * 0.5f;
                    var want = h.pos - Vector3.up * gy;
                    float lag = (want - g.position).magnitude;
                    bool heavyVr = VrLevels.On && h.chunk.mods >= 2;
                    if (heavyVr)
                    {
                        float k = 1 - Mathf.Exp(-dt * Mathf.Clamp(11f + lag * 45f, 10f, 32f));
                        g.position = Vector3.Lerp(g.position, want, k);
                    }
                    else
                    {
                        g.position = lag > 0.04f ? want : Vector3.Lerp(g.position, want, 1 - Mathf.Exp(-dt * Mathf.Lerp(30, 120, Mathf.Clamp01((lag - 0.01f) / 0.03f))));
                    }
                }
            foreach (var f in game.flying)
                if (f.kind == "chunk" && f.chunk != null && carried.TryGetValue(f.chunk, out var g)) { g.position = f.pos; g.rotation = Quaternion.Euler(f.spin * (dt * Mathf.Rad2Deg)) * g.rotation; }
            // 已经落地（不在手里也不在飞）的：散成碎片
            keyBuf.Clear(); foreach (var k0 in carried.Keys) keyBuf.Add(k0);
            foreach (var key in keyBuf)
            {
                var s = key as Slab;
                if (InPlay(key, false)) continue;
                var g = carried[key]; carried.Remove(key);
                var b = B(game, s.from);
                // 11-12 用户：扔出去的楼落地后还整块滚半天，很假 —— 落地（或撞上东西）那一刻整栋当场碎成瓦砾 + 尘 + “哗啦！”
                Bounds gb = PropBounds(g);
                foreach (Transform c in g.Cast<Transform>().ToList()) { c.SetParent(fxRoot, true); Shatter(c, b, new Vector3(Random.Range(-0.08f, 0.08f), 0, Random.Range(-0.08f, 0.08f)), 0, null, false); }
                AddDust(new Vector3(gb.center.x, gb.min.y + 0.004f, gb.center.z), 0.05f); pow?.Show("crash", gb.center + Vector3.up * 0.05f); shake = Mathf.Max(shake, 0.2f);
                { var zz = NearestZone(gb.center); if (zz != null && gb.min.y < zz.origin.y + 0.03f) FlattenCars(new Vector3(gb.center.x, zz.origin.y, gb.center.z), Mathf.Max(gb.extents.x, gb.extents.z), 6, false); }
                Destroy(g.gameObject);
            }
        }

        // ═══════════ 烟、尘、爆炸 ═══════════
        /// <summary>扬尘（11-11 第三版：霓虹动漫 + 美式卡通 —— 带黑描边的奶油 / 淡紫色卡通烟团，贴地一圈往外推，弹出来再缩没；
        /// 不透明、写深度（不发虚），个头小、贴地（不挡楼）），r = 推出去的半径</summary>
        static readonly Color DustC = new(0.96f, 0.9f, 0.8f), DustL = new(0.8f, 0.76f, 0.95f);
        public void AddDust(Vector3 p, float r)
        {
            int n = 9; float a0 = Random.value * Mathf.PI * 2;
            for (int k = 0; k < n; k++)
            {
                float a = a0 + k / (float)n * Mathf.PI * 2 + Random.Range(-0.25f, 0.25f);
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                puffs.Add(new Puff { pos = p + d * r * 0.2f + Vector3.up * r * 0.06f, vel = d * r * Random.Range(1.5f, 2.1f) + Vector3.up * r * 0.3f, size = r * Random.Range(0.17f, 0.25f), life = Random.Range(0.6f, 0.85f), col = (k % 3 == 0 ? DustL : DustC) * Random.Range(0.95f, 1.05f), cartoon = true });
            }
            for (int k = 0; k < 2; k++)
                puffs.Add(new Puff { pos = p + Random.insideUnitSphere * r * 0.15f, vel = Vector3.up * r * Random.Range(0.6f, 1f), size = r * 0.2f, life = 0.9f, col = DustC, cartoon = true });
        }

        public void AddBlast(Vector3 p, float r)
        {
            r = Mathf.Max(0.03f, r);
            var dirs = new Vector3[6];
            for (int k = 0; k < 6; k++) { float a = k / 6f * Mathf.PI * 2; dirs[k] = new Vector3(Mathf.Cos(a), Random.Range(0.6f, 1.2f), Mathf.Sin(a)); }
            bursts.Add(new Burst { pos = p, r = r, life = 0.9f, kind = "blast", dirs = dirs });
            if (r >= 0.05f) pow?.Show("boom", p + Vector3.up * (r + 0.02f));
            float d = Vector3.Distance(p, game.headPos);
            shake = Mathf.Max(shake, Mathf.Min(1, r * 4 / Mathf.Max(0.3f, d)));
        }

        void UpdatePuffs(float dt)
        {
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var p = puffs[i]; p.age += dt;
                if (p.age >= p.life) { puffs.RemoveAt(i); continue; }
                p.pos += p.vel * dt; p.vel *= 1 - dt * 1.5f;
                float k = p.age / p.life;
                if (p.cartoon)
                {
                    // 卡通烟团：0.15 秒鼓起来，之后慢慢缩到没（不淡出 —— 卡通烟是“缩没”的）
                    float pop = k < 0.18f ? k / 0.18f : Mathf.Pow(1 - (k - 0.18f) / 0.82f, 0.7f);
                    toonPuffs ??= new FxBatch(FxBatch.Blob(), RubMat());
                    toonPuffs.Add(p.pos, Quaternion.Euler(i * 23, i * 37, 0), Vector3.one * p.size * pop * (1 + 0.7f * k), p.col);
                    continue;
                }
                float s = p.grow >= 0 ? p.size * (1 + p.age * p.grow) : p.size * (1 - k);
                var c = p.col; c.a = p.grow >= 0 ? 0.42f * (1 - k * k) : 1;
                blobs.Add(p.pos, Quaternion.Euler(0, i * 37, 0), Vector3.one * s, c, p.glow);
            }
            if (puffs.Count > 400) puffs.RemoveRange(0, puffs.Count - 400);
            toonPuffs?.Draw();
        }
        FxBatch toonPuffs;

        // 爆炸（11-11 卡通化）：白芯 → 黄色爆炸星（尖刺朝四周、正对玩家）+ 粉色冲击环 → 深紫卡通烟团（带黑描边、缩没）
        void UpdateBursts(float dt)
        {
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var B = bursts[i]; float age0 = B.age; B.age += dt;
                float k = B.age / B.life;
                if (k >= 1) { bursts.RemoveAt(i); continue; }
                float e = 1 - Mathf.Pow(1 - Mathf.Min(1, k * 3f), 3);
                float fade = 1 - Mathf.Clamp01((k - 0.35f) / 0.4f);
                blobs.Add(B.pos, B.r * 0.75f * e * fade, Color.white, 1);
                var face = Quaternion.LookRotation((game.headPos - B.pos).normalized);
                for (int s2 = 0; s2 < 10; s2++)
                {
                    // 尖刺朝四周（原来多乘了一个绕 X 转 90°，十根尖刺全指向同一个方向）
                    var rad = face * Quaternion.Euler(0, 0, s2 * 36 + B.dirs[0].x * 40) * Vector3.up;
                    float len = B.r * (s2 % 2 == 0 ? 1.5f : 0.95f) * e * fade;
                    cones.Add(B.pos + rad * B.r * 0.35f * e, YTo(rad), new Vector3(B.r * 0.42f, len, B.r * 0.42f), s2 % 2 == 0 ? new Color(1f, 0.86f, 0.18f) : new Color(1f, 0.55f, 0.15f), 1);
                }
                if (k < 0.55f) rings.Add(B.pos, Quaternion.identity, Vector3.one * B.r * (0.6f + k * 2.6f), new Color(1f, 0.36f, 0.72f, 1 - k / 0.55f), 1);
                // 爆炸过了一小会儿：冒出几团深紫卡通烟
                if (age0 < B.life * 0.25f && B.age >= B.life * 0.25f)
                    foreach (var d in B.dirs)
                        puffs.Add(new Puff { pos = B.pos + d * B.r * 0.5f, vel = d * B.r * 0.8f + Vector3.up * B.r * 0.6f, size = B.r * 0.55f, life = 0.9f, col = new Color(0.32f, 0.24f, 0.4f), cartoon = true });
            }
        }
    }
}
