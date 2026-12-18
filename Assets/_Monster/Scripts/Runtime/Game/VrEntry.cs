// VR「全境沉浸」进场（12-10，设计见 Docs/02_全境沉浸_关卡与进场设计.md）。舒适第一：全程不移动、不转动玩家视角，只靠眼皮、雾、灯和世界里的东西动。
//  ① 选关后：透视画面上下眼皮慢慢合上（一声呼吸）→ 眼皮全合上才关透视、切进 VR；闭眼期间城市在后台生成、楼分批显示（睁眼那一刻不卡）
//  ② 睁开一条缝：城里的灯全灭、月光压暗，齐腰的低雾，一道探照灯扫过雾面，远处地鸣
//  ③ 完全睁开：雾从脚边往外退，灯从地平线一圈圈往近处亮起来（城里 _Blackout、远景 _LitR 两个半径同步缩），巨兽之手出现
//  ④ 正前方楼顶的灯箱逐字通电亮出关名 → 封印塔依次升起护盾 → 警报由远及近 → 开打（车流开始走）；灯箱开打几秒后闪两下熄掉
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Monster.Game
{
    public class VrEntry : MonoBehaviour
    {
        public Camera cam;
        public float OpenAt = -1;   // 睁眼开始的时刻（编辑器逐帧自查用）
        /// <summary>12-18 眼皮即将睁开（未见画面先闻其声）时是否已播本关开场报道语音，供 GameView 防重播</summary>
        public static bool IntroVoicePlayed;
        const int UILayer = 5;
        Material lidMat; Transform lidQ; float lid; VrHeli heli;
        Transform loadTipRoot; TextMeshPro loadMainTx, loadSubTx; float loadAlpha;

        // ───────── 12-18 黑屏切关/加载沉浸式剧情提示（按每关真实地点动态显示，随闭眼黑屏渐显、睁眼自然淡出）─────────
        static (string main, string sub) LoadingCopy()
        {
            string id = VrLevels.On ? VrLevels.Cur.id : "";
            bool en = Loc.En;
            return id switch
            {
                "1-1" => en ? ("APPROACHING · NIWAN AVE", "Energy seal detected ahead. Entering containment zone...") : ("正在前往 · 霓湾大道封印区", "侦测到前方能量封印波动，即将苏醒"),
                "1-2" => en ? ("ADVANCING · OLD QUARTER", "Defense forces closing perimeter. Entering zone...") : ("正在挺进 · 霓湾旧街", "防卫警力正在合围，即将切入战区"),
                "1-3" => en ? ("APPROACHING · NEON NIGHT MARKET", "District power surge detected. Approaching seal...") : ("正在逼近 · 霓虹夜市", "街区电网负荷激增，正在靠近封印点"),
                "2-1" => en ? ("LANDING · PIER 7 HARBOR", "Harbor under emergency lockdown. Entering port...") : ("正在登陆 · 七号码头", "港区紧急封锁中，正在前往海岸封印区"),
                "2-2" => en ? ("CROSSING · XINGANG BRIDGE", "Sea crossing sealed off. Approaching bridge...") : ("正在跨越 · 新港大桥", "跨海通道已全面戒严，正在逼近桥塔"),
                "3-1" => en ? ("ENTERING · FIVE-WAY JUNCTION", "Expressway traffic evacuating. Approaching hub...") : ("正在突入 · 五岔路口", "高架车流紧急疏散中，正在前往枢纽封印区"),
                "3-2" => en ? ("ARRIVING · BEISHAN RAIL", "Light rail halted. Entering transit corridor...") : ("正在抵达 · 北山路轻轨段", "轨道交通已紧急停运，正在接近目标区域"),
                "3-3" => en ? ("APPROACHING · NIWAN EAST STATION", "High-energy seal active at rail hub...") : ("正在逼近 · 霓湾东站", "枢纽封印塔高能运转中，即将抵达站前"),
                "4-1" => en ? ("BREACHING · BAY AVENUE", "Corporate outer defense line engaged...") : ("正在突入 · 海湾大道", "霓虹动力外围防线已启动，正在前往战区"),
                "4-2" => en ? ("CONFRONTING · NEON POWER HQ", "Maximum defense shield online. Entering core...") : ("正在直面 · 霓虹动力总部", "最高级护盾警戒中，正在接近总部广场"),
                "5-1" => en ? ("ENTERING · NEON DOME SEAL ZONE", "Citywide energy dome closing overhead...") : ("正在前往 · 霓虹天穹封印区", "全城穹顶能量合拢中，正在切入核心外围"),
                "5-2" => en ? ("BREACHING · DOME CORE", "Final containment breach imminent...") : ("正在深入 · 穹顶核心封印区", "最终防线能量满载，决战即将打响"),
                _     => en ? ("ENTERING SEAL ZONE", "Loading city environment...") : ("正在前往封印区", "正在切入城市环境，请稍候")
            };
        }

        void EnsureLoadTip()
        {
            if (loadTipRoot || !cam) return;
            var font = Resources.Load<TMP_FontAsset>("Fonts/Corp SDF");
            if (!font) return;
            var root = new GameObject("VrLoadTip") { layer = UILayer };
            loadTipRoot = root.transform;
            loadTipRoot.SetParent(cam.transform, false);
            loadTipRoot.localPosition = new Vector3(0, -0.015f, 0.86f);
            loadTipRoot.localRotation = Quaternion.identity;

            TextMeshPro Make(string nm, float y, float sz, Color col)
            {
                var g = new GameObject(nm) { layer = UILayer };
                g.transform.SetParent(loadTipRoot, false);
                g.transform.localPosition = new Vector3(0, y, 0);
                var t = g.AddComponent<TextMeshPro>();
                t.font = font; t.fontSize = sz; t.alignment = TextAlignmentOptions.Center;
                t.color = col; t.textWrappingMode = TextWrappingModes.NoWrap;
                t.rectTransform.sizeDelta = new Vector2(0.95f, 0.14f);
                var mr = g.GetComponent<MeshRenderer>();
                if (mr && mr.sharedMaterial)
                {
                    var ov = Shader.Find("TextMeshPro/Distance Field Overlay");
                    var m = new Material(mr.sharedMaterial) { renderQueue = 4010 };
                    if (ov) m.shader = ov;
                    mr.sharedMaterial = m;
                }
                return t;
            }
            // 头显 0.86m 处 fontSize=0.36（主行约 2.4° 视角）/ 0.21（副行约 1.4° 视角），Overlay 渲染永不被 3D 物体遮挡
            loadMainTx = Make("LoadMain", 0.030f, 0.36f, new Color(0.92f, 0.96f, 1f, 0f));
            loadSubTx = Make("LoadSub", -0.024f, 0.21f, new Color(0.62f, 0.78f, 0.90f, 0f));
            root.SetActive(false);
        }

        void RefreshLoadCopy()
        {
            EnsureLoadTip();
            if (!loadMainTx || !loadSubTx) return;
            var (m, s) = LoadingCopy();
            loadMainTx.text = m;
            loadSubTx.text = s;
        }

        // ───────── 眼皮（复用受伤遮罩 HurtVignette 的 _Lid：其余参数为 0 时只画眼皮）─────────
        void EnsureLid()
        {
            if (lidMat || !cam) return;
            var sh = Shader.Find("Monster/HurtVignette"); if (!sh) return;
            lidMat = new Material(sh) { name = "vrLid", renderQueue = 4000 };
            var m = new Mesh { name = "fullscreen" };
            m.SetVertices(new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) });
            m.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0); m.bounds = new Bounds(Vector3.zero, Vector3.one * 1000);
            var go = new GameObject("VrLid") { layer = UILayer }; lidQ = go.transform; lidQ.SetParent(cam.transform, false); lidQ.localPosition = new Vector3(0, 0, 1);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = lidMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }
        void LateUpdate()
        {
            if (!lidMat || !cam) return;
            lidMat.SetFloat("_Lid", lid); float wh = heli ? heli.White : 0; lidMat.SetFloat("_White", wh);   // 12-17 直升机探照灯扫过眼睛：视野发白一下
            var ct = cam.transform; lidMat.SetVector("_HeadR", ct.right); lidMat.SetVector("_HeadU", ct.up); lidMat.SetVector("_HeadF", ct.forward); lidMat.SetVector("_HeadP", ct.position);
            if (lidQ) lidQ.gameObject.SetActive(lid > 0.001f || wh > 0.001f);
            // 仅在眼皮接近全闭/全黑加载期间柔和显示剧情行进提示，一旦开始睁眼立即平滑淡出
            float targetA = lid > 0.85f ? Mathf.InverseLerp(0.85f, 0.98f, lid) : 0f;
            loadAlpha = Mathf.MoveTowards(loadAlpha, targetA, Time.unscaledDeltaTime * (targetA > loadAlpha ? 2.4f : 4.2f));
            if (loadTipRoot)
            {
                bool show = loadAlpha > 0.01f;
                if (loadTipRoot.gameObject.activeSelf != show) loadTipRoot.gameObject.SetActive(show);
                if (show && loadMainTx && loadSubTx)
                {
                    float pulse = 0.86f + 0.14f * Mathf.Sin(Time.unscaledTime * 2.6f);
                    int dots = ((int)(Time.unscaledTime * 2.2f)) % 4;
                    var (_, subBase) = LoadingCopy();
                    loadMainTx.color = new Color(0.92f, 0.96f, 1f, loadAlpha * pulse);
                    loadSubTx.color = new Color(0.62f, 0.78f, 0.90f, loadAlpha * 0.88f);
                    loadSubTx.text = subBase + new string('·', dots);
                }
            }
        }
        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        /// <summary>选关后：眼皮在透视画面上慢慢合上（1.4 秒），闭眼进入黑屏即先声夺人播响本关战时报道</summary>
        public IEnumerator CloseEyes()
        {
            EnsureLid();
            RefreshLoadCopy();
            IntroVoicePlayed = false;
            MonsterAudio.Play("sfx_breath", null, 0.55f, 0.85f);
            for (float t = 0; t < 1.4f; t += Time.unscaledDeltaTime) { lid = Ease(t / 1.4f); yield return null; }
            lid = 1;
            // 12-18 闭眼黑屏一落定就插入本关报道语音（先闻其声、后睁眼见城，沉浸感更早进入）
            if (VrLevels.On)
            {
                IntroVoicePlayed = true;
                string vk = VrLevels.Cur.voice != null ? VrLevels.Cur.voice : "start";
                MonsterAudio.Voice(vk, true);
            }
            yield return new WaitForSecondsRealtime(0.25f);
        }
        /// <summary>直接从闭眼开始（结算后“再来一次 / 下一关”重进时，立刻播本关报道声）</summary>
        public void StartClosed()
        {
            EnsureLid(); lid = 1; loadAlpha = 1; RefreshLoadCopy(); IntroVoicePlayed = false;
            if (VrLevels.On)
            {
                IntroVoicePlayed = true;
                string vk = VrLevels.Cur.voice != null ? VrLevels.Cur.voice : "start";
                MonsterAudio.Voice(vk, true);
            }
        }

        // ───────── 睁眼到开打 ─────────
        /// <summary>进场时间线（秒，从开始睁眼算）。看过的关走短版（约 3 秒，不放雾和探照灯，灯一口气亮、关名一次亮全、护盾几乎一起升）</summary>
        class Tl
        {
            public float slitEnd = 1.2f, slitHold = 1.8f, openDur = 1.2f;   // 眼皮：开一条缝 → 停一下 → 全开
            public float mist0 = 3.0f, mistDur = 3.0f, mistFade = 5.4f;    // 雾从脚下退
            public float wave0 = 2.4f, waveDur = 3.2f;                     // 亮灯波
            public float hands = 4.0f, sign = 5.2f, letter = 0.35f;        // 手出现 / 灯箱通电 / 每个字的间隔
            public float shield0 = 6.4f, shieldGap = 0.4f, shieldDur = 0.6f, siren = 6.6f, end = 8.2f;
            public bool fx = true;                                          // 雾 + 探照灯
            public static readonly Tl Full = new(), Quick = new()
            {
                slitEnd = 0.35f, slitHold = 0.45f, openDur = 0.7f, wave0 = 0.25f, waveDur = 1.3f, hands = 0.9f, sign = 1.2f, letter = 0.07f,
                shield0 = 1.7f, shieldGap = 0.12f, shieldDur = 0.45f, siren = 1.8f, end = 3.0f, fx = false,
            };
        }
        /// <summary>每关专属的开场事件（12-11：1-2 警车四路封街、1-3 夜市招牌成片通电）：Begin 在睁眼前搭好，Tick(t, tl) 每帧推进，End 开打时收尾</summary>
        public interface IOpening { void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f); void Tick(float t, bool quick); void End(); }
        public IOpening opening;

        public IEnumerator Open(CityBuilder builder, GameView view, CityLayout city, VrBackdrop backdrop, string levelName, System.Action showHands, bool quick = false)
        {
            EnsureLid(); lid = 1; var T = quick ? Tl.Quick : Tl.Full;
            var z = city.zones[0]; var C = z.Center; var R = VrLevels.Right; var F = VrLevels.Front;   // 12-12 港湾关城区转了 90°，zone.v 不是正前方
            var head = cam ? cam.transform.position : C + Vector3.up * VrLevels.EyeAbove;
            // 全黑的城：窗灯 / 霓虹 / 路灯全灭（_Blackout 半径以内熄灯），远景同样；月光压到三成半；车流停住
            Shader.SetGlobalVector("_Blackout", new Vector4(C.x, C.y, C.z, 80));
            if (backdrop) backdrop.SetLights(1, 200);
            var traffic = builder.root.GetComponentsInChildren<Traffic>(true); foreach (var tr in traffic) { tr.enabled = true; tr.hold = true; } VrTraffic.Frozen = true;   // 远景车流跟着一起停（不然城里不动、城外在动，一眼看出边界）
            Light moon = null; foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude)) if (l.type == LightType.Directional && (moon == null || l.intensity > moon.intensity)) moon = l;
            float moon0 = moon ? moon.intensity : 0; if (moon) moon.intensity = moon0 * 0.35f;
            // 护盾先收起来（暂停期间 GameView 不更新它们，开打后它自己接管）
            var shields = new List<(Transform t, Vector3 s0, Vector3 p0, Material m, Building b)>();
            foreach (var tw in city.towers)
            {
                var v = builder.View(tw.id); var t = v ? v.transform.Find("Shield") : null; if (!t) continue;
                var mr = t.GetComponent<MeshRenderer>(); shields.Add((t, t.localScale, t.localPosition, mr ? mr.sharedMaterial : null, tw)); t.gameObject.SetActive(false);
            }
            // 闭眼期间把楼分批显示出来（每帧 40 栋），睁眼时整座城已经就位
            builder.root.gameObject.SetActive(true); MonsterMR.CityShown = true;
            builder.BeginReveal();
            int k = 0; foreach (var b in city.buildings) { var v = builder.View(b.id); if (v) builder.RevealShow(v); if (++k % 40 == 0) yield return null; }
            yield return builder.EndReveal();
            var mist = T.fx ? BuildMist(C) : (null, null); var beam = T.fx ? BuildBeam(city, builder, C, F) : (null, null, null);
            if (opening == null && VrLevels.On) opening = VrOpenings.For(VrLevels.Cur.opening);
            opening?.Begin(city, builder, view, C, R, F);
            // 12-17 关名牌改成每关一件“长在这里”的实物（PlaceSign）；2-2 的桥塔在 opening.Begin 里才建，所以放在它后面
            IOpenSign sign = PlaceSign.Build(city, builder, view, head, (need, h) => PickWall(city, builder, C, F, head, need, h));
            // 12-17 第⑥步 B：玩家走一步城里咚一下（开场起就算）；完整开场多一架直升机（探照灯扫过玩家的脸）
            var steps = GetComponent<VrSteps>(); if (!steps) steps = gameObject.AddComponent<VrSteps>(); steps.Init(view, cam, C.y);
            if (heli) Destroy(heli.gameObject); heli = null;
            if (T.fx)
            {
                float carLen = 0; foreach (var tr in traffic) if (tr && tr.vmax >= Traffic.Vmax * 0.9f) { carLen = tr.TypicalLen(); if (carLen > 0) break; }
                heli = VrHeli.Make(builder, C, R, F, head, carLen > 0 ? carLen : 0.045f);
            }
            yield return null;

            // 睁眼这一刻封面音乐淡出（1.5 秒），亮灯波时城市环境声进来、灯箱通电时游戏音乐进来；结算后重进本来就是游戏音乐 / 静音，不打断
            if (MonsterAudio.CurMusic != "music_game") MonsterAudio.Music(null);
            // 若闭眼阶段因跳过等原因尚未播放本关报道，在此兜底立即播响
            if (!IntroVoicePlayed && VrLevels.On)
            {
                IntroVoicePlayed = true;
                string vk = VrLevels.Cur.voice != null ? VrLevels.Cur.voice : "start";
                MonsterAudio.Voice(vk, true);
            }
            float t0 = Time.time; OpenAt = t0; bool hands = false, rumble = false, amb = false, mus = false; int litN = 0, shieldN = 0; float nextBuzz = 0;
            AudioSource siren = null;
            // 12-17 第⑥步 B：亮灯波走完车流就放开（原来等到开打）；完整开场时脚边的车看见巨兽 —— 按喇叭、原地掉头、猛踩油门跑
            if (heli) heli.Go(t0, T.end);
            float relT = T.wave0 + T.waveDur + 0.2f; int carStep = 0; bool br1 = false, br2 = false; var fled = new List<Traffic.Car>();
            while (true)
            {
                float t = Time.time - t0;
                // 眼皮：0～1.2 秒睁开一条缝（停在 0.72），1.8～3.0 秒完全睁开
                lid = t < T.slitEnd ? Mathf.Lerp(1, 0.72f, Ease(t / T.slitEnd)) : t < T.slitHold ? 0.72f : Mathf.Lerp(0.72f, 0, Ease((t - T.slitHold) / T.openDur));
                opening?.Tick(t, quick);
                if (carStep == 0 && t > relT)
                {
                    carStep = 1; foreach (var tr in traffic) if (tr) tr.hold = false; VrTraffic.Frozen = false;
                    if (!quick)
                    {
                        int want = Random.Range(2, 4); fled.Clear();
                        foreach (var tr in traffic) if (tr && tr.name != "Boats" && fled.Count < want) tr.TryUTurn(C, 0.25f, 1.2f, want - fled.Count, fled);
                        foreach (var c in fled) if (c.t) MonsterAudio.Play(Random.value < 0.5f ? "sfx_carhorn" : "sfx_carhorn_l", c.t.position, 0.6f, Random.Range(0.92f, 1.08f));
                        Debug.Log($"[怪兽][VR] 开场·掉头逃跑：{fled.Count} 辆");
                    }
                }
                if (carStep == 1 && t > relT + 0.35f) { carStep = 2; if (!quick) foreach (var c in fled) if (c.t) MonsterAudio.Play("sfx_skid", c.t.position, 0.5f, Random.Range(0.95f, 1.1f)); }
                if (carStep == 2 && t > relT + 0.7f)
                {
                    carStep = 3;
                    if (!quick) { var rush = new List<Traffic.Car>(); foreach (var tr in traffic) if (tr && tr.name != "Boats") tr.TryRush(C, 1.4f, 4 - rush.Count, null, rush); for (int i = 0; i < rush.Count && i < 3; i++) if (rush[i].t) MonsterAudio.Play(i % 2 == 0 ? "sfx_carhorn_l" : "sfx_carhorn", rush[i].t.position, 0.4f, Random.Range(0.9f, 1.1f)); }
                }
                // 喘气：完整开场 3.4 秒（眼睛刚睁开）和 7 秒（城亮起来以后）各喘一口
                if (!quick && !br1 && t > 3.4f) { br1 = true; MonsterAudio.Play("sfx_breath", null, 0.38f, 0.78f); }
                if (!quick && !br2 && t > 7.0f) { br2 = true; MonsterAudio.Play("sfx_breath", null, 0.32f, 0.74f); }
                if (!rumble && t > 0.3f) { rumble = true; MonsterAudio.Play("sfx_land", null, 0.5f, 0.55f); MonsterAudio.Play("sfx_breath", null, 0.4f, 0.8f); }
                // 12-18 眼皮快要睁开、还未看见城面时先声夺人：播响本关新闻/电台/指挥部紧急报道声（全 12 关通用）
                if (!IntroVoicePlayed && t > 0.06f && VrLevels.On)
                {
                    IntroVoicePlayed = true;
                    string vk = VrLevels.Cur.voice != null ? VrLevels.Cur.voice : "start";
                    MonsterAudio.Voice(vk, true);
                }
                // 声音跟着城一起醒：亮灯波一起城市环境声进来，灯箱通电（关名亮起）时游戏音乐进来（交叉淡入 1.5 秒）
                if (!amb && t > T.wave0) { amb = true; MonsterAudio.Ambience(true); }
                if (!mus && t > T.sign) { mus = true; MonsterAudio.Music("music_game"); }
                // 雾：眼睛全睁开（3 秒）后才退，3.0～6.0 秒从脚边往外退（清空半径 0.25 → 16m，城边 2.8m 大约在 4.6 秒）；亮灯波先在雾里亮起来，5.4～6.6 秒整体淡掉
                if (mist.m)
                {
                    float mk = Ease((t - T.mist0) / T.mistDur);   // 清空半径从脚下 25cm 开始
                    mist.m.SetFloat("_R", Mathf.Lerp(0.25f, 16, mk * mk));
                    mist.m.SetFloat("_Alpha", 1 - Ease((t - T.mistFade) / 1.2f));
                }
                // 探照灯：前方城边一栋高楼楼顶射向夜空（在找怪兽），0.5 秒亮起，从右往左慢慢扫过去再回一点，5 秒后熄
                if (beam.t)
                {
                    float u = Mathf.Clamp01((t - 0.3f) / 5.0f), yaw = Mathf.Lerp(38, -30, Ease(u)) + 8 * Mathf.Sin(u * Mathf.PI * 2.2f), pitch = 28 + 10 * Mathf.Sin(u * Mathf.PI * 1.3f);
                    beam.t.rotation = Quaternion.LookRotation(F) * Quaternion.Euler(-pitch, yaw, 0);
                    float bk = Ease((t - 0.4f) / 0.5f) * (1 - Ease((t - 4.9f) / 0.7f)) * (t > 0.55f && t < 0.62f ? 0.4f : 1);   // 通电时闪一下
                    beam.m.SetFloat("_K", bk); if (beam.head) beam.head.SetColor("_Color", new Color(1.6f, 1.8f, 2.4f) * bk);
                }
                // 亮灯波：2.4～5.6 秒，半径 60m → 0（外圈先亮，越到近处越慢）；月光一起回来
                float wk = Mathf.Clamp01((t - T.wave0) / T.waveDur);
                float wr = 60 * Mathf.Pow(1 - wk, 2.2f) - 0.3f * wk;
                Shader.SetGlobalVector("_Blackout", new Vector4(C.x, C.y, C.z, Mathf.Max(0, wr)));
                if (backdrop) backdrop.SetLights(1, wr);
                if (moon) moon.intensity = moon0 * Mathf.Lerp(0.35f, 1, Ease(wk));
                if (wk > 0 && wk < 1 && wr < 5 && Time.time > nextBuzz) { nextBuzz = Time.time + 0.35f; MonsterAudio.Play("sfx_neon", null, 0.18f, Random.Range(0.85f, 1.15f)); }
                if (!hands && t > T.hands) { hands = true; showHands?.Invoke(); }
                // 灯箱：5.2 秒起灯管通电，然后逐字点亮（每字 0.35 秒，刚通电的字闪两下）
                if (sign != null)
                {
                    float st = t - T.sign, lead = quick ? 0.15f : 0.4f, letter = T.letter * sign.LetterK;
                    sign.TubeK(Ease(st / 0.35f) * (st > 0.12f && st < 0.2f ? 0.3f : 1));
                    int want = st < lead ? 0 : Mathf.Min(sign.Letters, 1 + Mathf.FloorToInt((st - lead) / letter));
                    while (litN < want) { litN++; if (!quick || litN == 1) MonsterAudio.Play("sfx_neon", sign.SignRoot.position, 0.5f, 0.9f + Mathf.Min(litN, 8) * 0.05f); }
                    float since = quick ? 1 : st - lead - (litN - 1) * letter;
                    sign.Lit(litN - (litN > 0 && since < 0.22f && Mathf.Repeat(since, 0.1f) < 0.05f ? 1 : 0));
                }
                // 护盾：6.4 秒起依次从地面升起（每座 0.6 秒，间隔 0.4 秒）
                for (int i = 0; i < shields.Count; i++)
                {
                    var s = shields[i]; float x = (t - T.shield0 - i * T.shieldGap) / T.shieldDur; if (x <= 0 || !s.t) continue;
                    if (!s.t.gameObject.activeSelf) { s.t.gameObject.SetActive(true); shieldN++; MonsterAudio.Play("sfx_shield", s.b.Base, 0.7f, 1); }
                    float e = Ease(x); float bottom = s.p0.y - s.s0.y * 0.5f;
                    s.t.localScale = new Vector3(s.s0.x * Mathf.Lerp(0.6f, 1, e), Mathf.Max(0.001f, s.s0.y * e), s.s0.z * Mathf.Lerp(0.6f, 1, e));
                    s.t.localPosition = new Vector3(s.p0.x, bottom + s.s0.y * e * 0.5f, s.p0.z);
                    if (s.m) s.m.SetFloat("_Alpha", e);
                }
                // 警报：6.6 秒起由远及近（音量渐强），开打后两秒退掉
                if (t > T.siren && siren == null)
                {
                    siren = gameObject.AddComponent<AudioSource>(); siren.clip = Resources.Load<AudioClip>("Audio/loop_siren"); siren.loop = true; siren.spatialBlend = 0; siren.volume = 0;
                    if (siren.clip) siren.Play();
                }
                if (siren) siren.volume = MonsterAudio.SfxVol * 0.4f * Ease((t - T.siren) / 1.4f) * (1 - Ease((t - T.end - 0.4f) / 1.8f));
                if (t > T.end) break;
                yield return null;
            }
            // 开打：一切归位
            lid = 0; Shader.SetGlobalVector("_Blackout", Vector4.zero); if (backdrop) backdrop.SetLights(1, -1000);
            if (moon) moon.intensity = moon0;
            foreach (var s in shields) if (s.t) { s.t.localScale = s.s0; s.t.localPosition = s.p0; if (s.m) s.m.SetFloat("_Alpha", 1); }
            foreach (var tr in traffic) if (tr) tr.hold = false;
            VrTraffic.Frozen = false;
            if (!hands) showHands?.Invoke();
            if (mist.go) Destroy(mist.go); if (mist.m) Destroy(mist.m); if (beam.t) Destroy(beam.t.gameObject); if (beam.m) Destroy(beam.m); if (beam.head) Destroy(beam.head);
            if (sign != null) sign.StartPlay(view);
            opening?.End();
            if (!mus) MonsterAudio.Music("music_game"); if (!amb) MonsterAudio.Ambience(true);
            VrLevels.MarkSeen(VrLevels.Current);
            view.paused = false; steps.opening = false;
            // 警报再响两秒退掉
            for (float t = 0; siren && t < 2.0f; t += Time.deltaTime) { siren.volume = MonsterAudio.SfxVol * 0.4f * (1 - Ease((t + 0.4f) / 1.8f)); yield return null; }
            if (siren) Destroy(siren);
        }

        // ───────── 低雾：6 层贴地薄片（地面以上 1.5～29cm，各层共用一份噪声、越高门槛越高 → 立体的雾堆），44m 见方；噪声贴图运行时生成一张 128² 可平铺的 ─────────
        public static (GameObject go, Material m) BuildMist(Vector3 c, float S = 22, float hk = 1)   // 12-17 场景二的海雾也用它（VrWeather）
        {
            var sh = Shader.Find("Monster/VrMist"); if (!sh) return (null, null);
            var m = new Material(sh) { name = "vr_mist" }; m.SetTexture("_Noise", NoiseTex()); m.SetVector("_Center", c);
            float[] hy = { 0.015f, 0.06f, 0.11f, 0.165f, 0.225f, 0.29f }, w = { 0.5f, 0.45f, 0.4f, 0.36f, 0.32f, 0.28f };
            var V = new List<Vector3>(); var UV = new List<Vector2>(); var T = new List<int>();
            for (int i = 0; i < hy.Length; i++)
            {
                int b = V.Count; float y = c.y + hy[i] * hk;
                V.Add(new Vector3(c.x - S, y, c.z - S)); V.Add(new Vector3(c.x + S, y, c.z - S)); V.Add(new Vector3(c.x + S, y, c.z + S)); V.Add(new Vector3(c.x - S, y, c.z + S));
                for (int j = 0; j < 4; j++) UV.Add(new Vector2(w[i], i / (float)(hy.Length - 1)));
                T.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
            var mesh = new Mesh { name = "vr_mist" }; mesh.SetVertices(V); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0); mesh.RecalculateBounds();
            var go = new GameObject("VrMist"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return (go, m);
        }
        static Texture2D noise;
        static Texture2D NoiseTex()
        {
            if (noise) return noise;
            const int N = 128; var px = new Color32[N * N]; var rnd = new System.Random(7);
            float[,] Grid(int g) { var a = new float[g, g]; for (int i = 0; i < g; i++) for (int j = 0; j < g; j++) a[i, j] = (float)rnd.NextDouble(); return a; }
            var grids = new[] { Grid(8), Grid(16), Grid(32) }; float[] amp = { 0.55f, 0.3f, 0.15f };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float v = 0;
                for (int o = 0; o < 3; o++)
                {
                    int g = grids[o].GetLength(0); float fx = x * g / (float)N, fy = y * g / (float)N; int x0 = (int)fx, y0 = (int)fy; float tx = fx - x0, ty = fy - y0;
                    tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
                    float a = grids[o][x0 % g, y0 % g], b = grids[o][(x0 + 1) % g, y0 % g], c = grids[o][x0 % g, (y0 + 1) % g], d = grids[o][(x0 + 1) % g, (y0 + 1) % g];
                    v += Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty) * amp[o];
                }
                byte bv = (byte)Mathf.Clamp(v * 255, 0, 255); px[y * N + x] = new Color32(bv, bv, bv, 255);
            }
            noise = new Texture2D(N, N, TextureFormat.RGBA32, true, true) {   // linear：噪声是数据不是颜色，按 sRGB 采样会整体变暗
                name = "vr_mist_noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            noise.SetPixels32(px); noise.Apply(true, true);
            return noise;
        }

        // ───────── 探照灯：前方城边（2～2.8m）最高的一栋楼楼顶，加色圆锥射向夜空，长 22m；灯头一个小光点 ─────────
        /// <summary>探照灯光锥：顶点在原点、沿 +Z 长 1、末端半径 1 的开口圆锥（楼顶探照灯和开场直升机共用）</summary>
        public static Mesh ConeMesh()
        {
            const int S = 16; var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>(); var T = new List<int>();
            for (int i = 0; i <= S; i++)
            {
                float a = i * Mathf.PI * 2 / S; var o = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                V.Add(o * 0.02f); N.Add(o); UV.Add(new Vector2(i / (float)S, 0));
                V.Add(o + Vector3.forward); N.Add(o); UV.Add(new Vector2(i / (float)S, 1));
            }
            for (int i = 0; i < S; i++) { int a = i * 2; T.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 }); }
            var mesh = new Mesh { name = "vr_beam" }; mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0); mesh.bounds = new Bounds(Vector3.forward * 0.5f, Vector3.one * 2.2f);
            return mesh;
        }
        (Transform t, Material m, Material head) BuildBeam(CityLayout city, CityBuilder builder, Vector3 c, Vector3 f)
        {
            var sh = Shader.Find("Monster/VrBeam"); if (!sh) return (null, null, null);
            Building best = null; float bh = 0;
            foreach (var b in city.buildings)
            {
                if (b.kind != BuildingKind.House || !builder.View(b.id)) continue;
                var d = b.Base - c; d.y = 0; float dist = d.magnitude; if (dist < 1.9f || dist > 2.9f || Vector3.Angle(d, f) > 50) continue;
                float h = MonsterGame.TopOf(b).y; if (h > bh) { bh = h; best = b; }
            }
            if (best == null) return (null, null, null);
            var m = new Material(sh) { name = "vr_beam" }; m.SetFloat("_K", 0);
            var mesh = ConeMesh();
            var go = new GameObject("VrBeam"); go.transform.position = MonsterGame.TopOf(best) + Vector3.up * 0.03f;
            var mg = new GameObject("Cone"); mg.transform.SetParent(go.transform, false); mg.transform.localScale = new Vector3(0.75f, 0.75f, 22);
            mg.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = mg.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            // 灯头：小亮点（加色发光球）
            var hm = new Material(CityMaterials.GlowShader) { name = "vr_beam_head" }; hm.SetColor("_Color", Color.black);
            var hd = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(hd.GetComponent<Collider>()); hd.name = "Head";
            hd.transform.SetParent(go.transform, false); hd.transform.localScale = Vector3.one * 0.022f;
            var hr = hd.GetComponent<MeshRenderer>(); hr.sharedMaterial = hm; hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return (go.transform, m, hm);
        }

        // ───────── 关名灯箱：正前方第 2～3 圈、楼顶比眼睛低的一栋楼顶上 ─────────
        // 关名灯箱挂在正前方一栋楼朝玩家的外墙上、屋顶线下面（市中心楼又高又密，楼顶几乎都被前排挡住；挂墙上离得近、不挡后面的城）
        // 12-17：只负责挑楼（2-1 手刷大字 / 4-1 铁皮厂名挂在它朝玩家那面墙上），牌子本身由 PlaceSign 做；need = 要多宽、sh = 牌子多高
        public static Building PickWall(CityLayout city, CityBuilder builder, Vector3 c, Vector3 f, Vector3 head, float need, float sh)
        {
            Building best = null; float bs = 99, bestK = 1; float eye = head.y - c.y;
            // 12-12：灯箱要多宽 —— 中文字 5.8cm、英文字母约 3.3cm（以前一律按 5.8cm 算，英文关名几乎找不到够宽的墙）；墙略窄时整块灯箱缩小（最多缩到 78%）
            // 12-12：状态立牌在玩家正前方视线下 12°，灯箱挂在它正后方会被牌子挡住 —— 落在牌子张角里（左右多留 3°、上下多留 2°，再加灯箱自身半宽 / 半高）的楼不选
            Vector3 bg = default; float bch = 0;
            bool hasBoard = VrLevels.On && city.zones.Count > 0 && VrLevels.BoardSpot(city.zones[0], head, out bg, out _, out bch);
            float bYaw = 0, bPitch = 0, bHalf = 0, bHalfV = 8;
            if (hasBoard)
            {
                var bc = bg + Vector3.up * bch - head; float bd = new Vector2(bc.x, bc.z).magnitude;
                bYaw = Mathf.Atan2(Vector3.Dot(bc, VrLevels.Right), Vector3.Dot(bc, f)) * Mathf.Rad2Deg; bPitch = Mathf.Atan2(bc.y, bd) * Mathf.Rad2Deg;
                bool tut = VrLevels.TutDef(VrLevels.Cur); float bv = city.zones[0].boardView; bHalf = VrLevels.BoardHalf(tut, bv) + 3; bHalfV = VrLevels.BoardHalfV(tut, bv) + 2;
            }
            foreach (var b in city.buildings)
            {
                if (b.kind != BuildingKind.House || b.h <= 0 || !builder.View(b.id)) continue;
                var d = b.Base - c; d.y = 0; float dist = d.magnitude; if (dist < 0.8f || dist > 2.8f) continue;
                float ang = Vector3.Angle(d, f); if (ang > 40) continue;
                if (!VrSign.Spot(builder.View(b.id), head, sh, out var sp, out _, out float faceW)) continue;
                // 墙面要比灯箱宽（不然伸出楼边悬空）：墙窄就整块缩小，但字在眼里要有 1.1° 以上（字高 5.5cm × 缩放 / 距离），看不清就不选
                float k = Mathf.Min(1, (faceW - 0.008f) / need); if (0.055f * k / Mathf.Max(0.5f, dist) < 0.0192f) continue;
                float sy = sp.y - c.y; if (sy < 0.22f || sy > eye - 0.08f) continue;   // 灯箱要比眼睛低
                if (Blocked(city, b, head, sp)) continue;
                if (hasBoard)
                {
                    var q = sp - head; float qd = new Vector2(q.x, q.z).magnitude;
                    float qy = Mathf.Atan2(Vector3.Dot(q, VrLevels.Right), Vector3.Dot(q, f)) * Mathf.Rad2Deg, qp = Mathf.Atan2(q.y, qd) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(qy, bYaw)) < bHalf + Mathf.Atan(need * k * 0.5f / qd) * Mathf.Rad2Deg && Mathf.Abs(qp - bPitch) < bHalfV + Mathf.Atan(sh * k * 0.5f / qd) * Mathf.Rad2Deg) continue;
                }
                float score = ang / 32f + Mathf.Abs(dist - 1.4f) * 0.8f + Mathf.Abs(sy - (eye - 0.22f)) * 2 + (1 - k) * 3;
                if (b.zone != null && b.zone.SignBlock(Mathf.FloorToInt(b.a / (3 * CityConst.Cell)), Mathf.FloorToInt(b.b / (3 * CityConst.Cell)))) score -= 2;   // 专门留的招牌楼优先
                if (score < bs) { bs = score; best = b; bestK = k; }
            }
            if (best == null) Debug.Log("[怪兽][VR] 关名牌：前方没有能挂牌子的楼");
            return best;
        }
        /// <summary>从眼睛看 p 这条视线，有没有更近的楼高过视线（横向 0.2m 以内算挡住）</summary>
        public static bool Blocked(CityLayout city, Building self, Vector3 head, Vector3 p)
        {
            var hp = new Vector2(head.x, head.z); var to = new Vector2(p.x, p.z) - hp; float L = to.magnitude; var dir = to / L;
            foreach (var o in city.buildings)
            {
                if (o == self || o.h <= 0) continue;
                var q = new Vector2(o.Base.x, o.Base.z) - hp; float along = Vector2.Dot(q, dir); if (along < 0.1f || along > L - 0.05f) continue;
                float side = Mathf.Abs(q.x * dir.y - q.y * dir.x); if (side > 0.2f) continue;
                float lineY = Mathf.Lerp(head.y, p.y, (along - 0.12f) / L);   // 按楼的近边算（往回收 12cm）
                if (MonsterGame.TopOf(o).y > lineY - 0.01f) return true;
            }
            return false;
        }
    }

    /// <summary>楼顶的关名灯箱：两根铁架 + 深色底板 + 外粉内青两圈灯管 + 霓虹字（暗字常驻，亮字逐个通电）。楼被拆了它就跟着倒下去</summary>
    public class VrSign : MonoBehaviour
    {
        public Transform root; public int N; Building b;
        TextMeshPro on, off; Material tubeA, tubeB; Color cA, cB; float playT = -1; bool falling; float fallT;
        /// <summary>灯箱大约多宽（米）：中文字 5.8cm、英文 / 数字约 3.3cm，加两边留白</summary>
        public static float Width(string name) { float w = 0.07f; foreach (var ch in name) w += ch < 128 ? (ch == ' ' ? 0.02f : 0.033f) : 0.058f; return w; }
        public void Build(Building bd, Component view, Vector3 head, string name, float scale = 1)
        {
            b = bd; root = transform;
            var top = MonsterGame.TopOf(b); var to = top - head; to.y = 0; var d = to.normalized;
            const float ch = 0.055f, q = 3010;   // q：排在雾（3005）和光柱（3006）之后画 —— 底板不写深度，先画的话后面远处的雾会盖到灯箱上
            var fontSize = ch * 1250;
            off = NeonKit.Text(root, new Vector3(0, 0, -0.003f), fontSize, new Color(0.42f, 0.22f, 0.36f), (int)q + 2);
            off.text = name;   // 没通电的灯管字：暗玫红，看得出是字
            var pv = off.GetPreferredValues(name, 9999, 0) * 0.01f;
            float w = pv.x + ch * 0.9f, h = H;
            // 缩小的灯箱：挂点（屋顶线下、离墙 Gap）按缩小后的高度重新算，贴墙不悬空
            if (Spot(view, head, h * scale, out var p, out var n)) { if (scale < 1) p += n * Gap * (1 - scale); root.SetPositionAndRotation(p, Quaternion.LookRotation(n, Vector3.up)); }   // 面朝 −Z 的板子朝墙外
            else root.SetPositionAndRotation(top - d * 0.2f, Quaternion.LookRotation(d, Vector3.up));
            on = NeonKit.Text(root, new Vector3(0, 0, -0.0035f), fontSize, NeonKit.Pink, (int)q + 3); on.text = name; on.maxVisibleCharacters = 0;
            var fm = on.fontMaterial;
            if (fm.HasProperty("_GlowColor")) { fm.EnableKeyword("GLOW_ON"); fm.SetColor("_GlowColor", new Color(1f, 0.3f, 0.65f, 0.8f)); fm.SetFloat("_GlowOuter", 0.55f); fm.SetFloat("_GlowPower", 0.6f); fm.SetFloat("_GlowOffset", 0.1f); }
            on.ForceMeshUpdate(); N = on.textInfo.characterCount;
            NeonKit.Shape(root, "Ink", NeonKit.RoundRect(w + 0.01f, h + 0.01f, 0.012f), new Vector3(0, 0, 0.002f), NeonKit.Mat(NeonKit.Ink, (int)q - 2));
            NeonKit.Shape(root, "Board", NeonKit.RoundRect(w, h, 0.01f), Vector3.zero, NeonKit.Mat(new Color(0.07f, 0.05f, 0.13f), (int)q - 1));
            var glow = CityMaterials.GlowShader;
            cA = CityMaterials.Hex("#ff4fb8") * 1.5f; cB = CityMaterials.Hex("#4ff3ff") * 1.2f;   // 再亮就过曝成白管了
            tubeA = new Material(glow) { name = "sign_tubeA" }; tubeB = new Material(glow) { name = "sign_tubeB" }; TubeK(0);
            NeonKit.Tube(root, NeonKit.RectPath(w - 0.006f, h - 0.006f, 0.009f, 0), 0.0018f, tubeA, -0.003f);
            NeonKit.Tube(root, NeonKit.RectPath(w - 0.02f, h - 0.02f, 0.006f, 0), 0.001f, tubeB, -0.0022f);
            // 四根短支架从板背后伸进墙里
            var steel = NeonKit.Mat(new Color(0.16f, 0.15f, 0.2f), (int)q - 3);
            foreach (var x in new[] { -w * 0.36f, w * 0.36f }) foreach (var y in new[] { -h * 0.3f, h * 0.3f })
                Bar(new Vector3(x, y, 0.003f + Gap * 0.5f + 0.002f), new Vector3(0.004f, 0.004f, Gap + 0.004f), steel);
            root.localScale = Vector3.one * scale; scale0 = scale;
        }
        float scale0 = 1;
        public const float H = 0.055f * 1.75f, Gap = 0.014f;   // 灯箱高、离墙距离
        /// <summary>灯箱挂点：楼身（Body 网格并集）朝玩家最正对的那面外墙，屋顶线（第二高那块的顶，跳过退台 / 楼冠）下 1.2cm；n = 墙的朝里方向</summary>
        public static bool Spot(Component view, Vector3 head, float h, out Vector3 p, out Vector3 n) => Spot(view, head, h, out p, out n, out _);
        public static bool Spot(Component view, Vector3 head, float h, out Vector3 p, out Vector3 n, out float faceW)
        {
            p = n = default; faceW = 0; if (!view) return false;
            Bounds bb = default; bool any = false; var tops = new List<float>();
            foreach (var r in view.GetComponentsInChildren<Renderer>()) if (r.name.StartsWith("Body")) { if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); tops.Add(r.bounds.max.y); }
            if (!any) return false;
            tops.Sort(); float roof = tops.Count > 1 ? tops[tops.Count - 2] : tops[0];
            var d = bb.center - head; d.y = 0;
            n = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(d.z));
            float e = Mathf.Abs(n.x) * bb.extents.x + Mathf.Abs(n.z) * bb.extents.z; faceW = 2 * (Mathf.Abs(n.z) * bb.extents.x + Mathf.Abs(n.x) * bb.extents.z);
            p = new Vector3(bb.center.x, roof - 0.012f - h / 2, bb.center.z) - n * (e + Gap);
            return true;
        }
        void Bar(Vector3 p, Vector3 s, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(root, false); g.transform.localPosition = p; g.transform.localScale = s;
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        public void TubeK(float k) { if (tubeA) tubeA.SetColor("_Color", Color.Lerp(new Color(0.18f, 0.06f, 0.14f), cA, k)); if (tubeB) tubeB.SetColor("_Color", Color.Lerp(new Color(0.05f, 0.12f, 0.14f), cB, k)); }
        public void Lit(int n) { if (on) on.maxVisibleCharacters = Mathf.Clamp(n, 0, N); }
        /// <summary>开打：几秒后闪两下熄掉（灯箱本身留在楼顶）；楼被拆就跟着倒下去</summary>
        public void StartPlay(GameView v) { playT = 0; }
        void Update()
        {
            if (playT < 0) return;
            playT += Time.deltaTime;
            if (playT > 5f && playT < 6f)
            {
                float x = playT - 5f; bool blink = x < 0.6f && Mathf.Repeat(x, 0.2f) < 0.09f;
                float k = x < 0.6f ? (blink ? 0.15f : 1) : 0; Lit(k > 0.5f ? N : 0); TubeK(k);
                if (x > 0.1f && x < 0.13f) MonsterAudio.Play("sfx_neon", root.position, 0.3f, 0.7f);
            }
            if (!falling && b != null && b.h < b.maxH) { falling = true; fallT = 0; }
            if (falling)
            {
                fallT += Time.deltaTime;
                root.position += Vector3.down * (fallT * 1.8f * Time.deltaTime); root.Rotate(Vector3.right, 95 * Time.deltaTime, Space.Self);
                root.localScale = Vector3.one * scale0 * Mathf.Max(0.001f, 1 - Mathf.Max(0, fallT - 0.5f) / 0.4f);
                if (fallT > 0.9f) Destroy(gameObject);
            }
        }
        void OnDestroy() { if (tubeA) Destroy(tubeA); if (tubeB) Destroy(tubeB); }
    }
}
