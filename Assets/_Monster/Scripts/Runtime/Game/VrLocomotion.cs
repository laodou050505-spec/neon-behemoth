// 12-21 VR 可玩区内自由移动（真实空间走动优先，小空间随时用单手限距瞬移）：
//   · 动作：「食指指路 → 食指拇指捏合蓄满 0.6 秒瞬移」
//     1) 空手看向可玩区目标空地，单手伸出食指指路（中/无名/小指自然收拢）→ 地面亮起精致青金落点环（单次上限 0.90m，严控在 VrBarrier 安全区内并避开完整高楼与深海）；
//     2) 顺势食指与拇指捏合保持 0.60 秒 → 落点环外圈同步亮起 0°→360° 进度弧，蓄满即空间折跃过去（不撞毁途经建筑，0.16s 极短防晕暗角、零视角旋转）；
//     3) 中途松开捏合或抓到物体立刻取消；完成一次传送后须先松手再触发下一次，防连跳；无食指指路起手的普通抓车捏合、掌心朝脸系统手势、握拳砸楼、双掌大招均完全隔离。
//   · 纯手势识别状态机拆在 LocomotionGestureState（零 MonoBehaviour 依赖），供自动化边缘手势测试全量覆盖。
using UnityEngine;

namespace Monster.Game
{
    public enum LocoGestureEvent { None, BlinkTrigger }

    /// <summary>
    /// 纯数据驱动的 VR 移动手势状态机（食指指路瞄准 → 食指拇指捏合蓄满 0.6s 触发限距瞬移）。
    /// </summary>
    public class LocomotionGestureState
    {
        public const float PointIndexMinExt = 1.38f;   // 食指伸直比例下限（其余手指自然微蜷）
        public const float PointOtherMaxExt = 1.36f;   // 中/无名/小指收拢判定上限（至少两根收拢，区分于五指张开拍掌）
        public const float PointHoldMin = 0.08f;       // 食指指路最短稳定时长（确保先出落点再捏合，防直接抓车误触）
        public const float PointGrace = 0.45f;         // 从食指指路过渡到捏合的衔接宽容窗口（弯曲食指去碰拇指的瞬间不丢瞄准）
        public const float PinchChargeDur = 0.60f;     // 捏合蓄满触发时长（秒）
        public const float MaxWristSpeed = 1.25f;      // 手腕高速挥动上限（区分甩手/拍楼）
        public const float BlinkCooldown = 0.45f;

        struct SideTrack
        {
            public bool pointed;       // 已通过最短指路时长，允许接捏合蓄力
            public float pointT;       // 连续食指指路时长
            public float graceT;       // 脱离纯指路态后的衔接宽容计时（让食指自然弯向拇指完成捏合）
            public float chargeT;      // 捏合蓄力累计时长（0 ~ PinchChargeDur）
            public float coastT;       // 短时追踪跟丢容错计时
            public bool needRelease;   // 刚传送完须先松开一次捏合，防止一直捏着连跳
        }

        readonly SideTrack[] tracks = new SideTrack[2];
        public float BlinkCd { get; private set; }

        /// <summary>当前正在瞄准/蓄力的手（-1 无，0 左手，1 右手）</summary>
        public int AimSide { get; private set; } = -1;
        /// <summary>当前捏合蓄力进度 0~1（0 = 仅食指指路瞄准，0~1 = 捏合充能中）</summary>
        public float ChargeProgress { get; private set; }
        /// <summary>最近一次触发瞬移的手（0 左，1 右）</summary>
        public int LastSide { get; private set; } = -1;

        public void Reset()
        {
            tracks[0] = tracks[1] = default;
            AimSide = -1; ChargeProgress = 0f; LastSide = -1;
        }

        static bool PalmFacingHead(HandIn h, Vector3 headPos)
        {
            var toHead = headPos - h.palm;
            return toHead.sqrMagnitude > 1e-4f && Vector3.Dot(h.palmN, toHead.normalized) > 0.58f;
        }

        /// <summary>判断是否为「食指指路」姿态：食指伸直，中/无名/小指至少两根收拢，非握拳、非捏合、非五指大张</summary>
        public static bool IsPointPose(HandIn h)
        {
            if (h == null || !h.present || !h.hasFingerTips) return false;
            if (h.pinch || h.grip || h.open) return false;
            if (h.indexExt < PointIndexMinExt) return false;
            int folded = 0;
            if (h.middleExt < PointOtherMaxExt) folded++;
            if (h.ringCurled) folded++;
            if (h.littleCurled) folded++;
            return folded >= 2;
        }

        public LocoGestureEvent Step(
            float dt, Vector3 headPos, Vector3 headFwd,
            HandIn L, HandIn R,
            bool heldL, bool heldR, bool inWave)
        {
            dt = Mathf.Clamp(dt, 0.001f, 0.1f);
            BlinkCd = Mathf.Max(0, BlinkCd - dt);

            if (inWave)
            {
                Reset();
                return LocoGestureEvent.None;
            }

            AimSide = -1;
            ChargeProgress = 0f;

            for (int side = 0; side < 2; side++)
            {
                var h = side == 0 ? L : R;
                bool held = side == 0 ? heldL : heldR;
                if (StepHand(side, dt, headPos, h, held))
                {
                    LastSide = side;
                    BlinkCd = BlinkCooldown;
                    // 标记该手须先松手再进行下一次传送，清掉另一只手状态
                    tracks[side] = new SideTrack { needRelease = true };
                    tracks[1 - side] = default;
                    AimSide = -1; ChargeProgress = 0f;
                    return LocoGestureEvent.BlinkTrigger;
                }
            }

            // 若有手在蓄力或瞄准，优先展示蓄力进度高的那只手
            int best = -1; float bestScore = -1f;
            for (int side = 0; side < 2; side++)
            {
                if (!tracks[side].pointed) continue;
                float sc = 1f + tracks[side].chargeT;
                if (sc > bestScore) { bestScore = sc; best = side; }
            }
            if (best >= 0)
            {
                AimSide = best;
                ChargeProgress = Mathf.Clamp01(tracks[best].chargeT / PinchChargeDur);
            }
            return LocoGestureEvent.None;
        }

        bool StepHand(int side, float dt, Vector3 headPos, HandIn h, bool held)
        {
            ref var st = ref tracks[side];

            // 刚传送完：要求先松开捏合，防止一直捏着连跳
            if (st.needRelease)
            {
                if (h == null || !h.present || !h.pinch) st.needRelease = false;
                return false;
            }

            if (BlinkCd > 0 || held || h == null || !h.present || !h.hasFingerTips)
            {
                st = default;
                return false;
            }

            // 短时跟丢容错（≤0.14s）：保持当前指路/蓄力进度不骤断，也不误触发
            if (h.coasting)
            {
                st.coastT += dt;
                if (st.coastT > 0.14f) st = default;
                return false;
            }
            st.coastT = 0;

            // 严禁抢占 PICO 掌心朝脸系统手势；高速挥手砸楼/扔东西时禁止进入
            if (PalmFacingHead(h, headPos) || h.vel.magnitude > MaxWristSpeed)
            {
                st = default;
                return false;
            }

            bool pointing = IsPointPose(h);
            // 宽容捏合判断：MonsterInput.pinch 或 拇指食指靠近（已进入指路瞄准态后允许更顺滑衔接）
            float s = Mathf.Clamp(h.scale, 0.78f, 1.25f);
            bool pinching = h.pinch || (st.pointed && h.pinchD < 0.045f * s && !h.open);

            // 1) 未进入指路态：必须先稳定做出「食指指路」（直接捏合抓车绝不触发）
            if (!st.pointed)
            {
                if (pointing)
                {
                    st.pointT += dt;
                    if (st.pointT >= PointHoldMin)
                    {
                        st.pointed = true;
                        st.graceT = 0f;
                        st.chargeT = 0f;
                    }
                }
                else
                {
                    st.pointT = Mathf.Max(0, st.pointT - dt * 3f);
                }
                return false;
            }

            // 2) 已在指路瞄准态：
            //    · 继续保持食指指路 → 持续刷新落点、蓄力回零
            //    · 食指与拇指捏合 → 蓄力计时累计，满 0.60s 触发瞬移
            //    · 过渡态（食指正在弯向拇指的 0.45s 内）→ 保持瞄准不断档，超时或张开五指/握死成拳则平滑退出
            if (pinching)
            {
                st.graceT = 0f;
                st.chargeT += dt;
                if (st.chargeT >= PinchChargeDur)
                    return true;
                return false;
            }

            if (pointing)
            {
                st.graceT = 0f;
                // 中途松开捏合回到指路 → 蓄力进度迅速回落，保留落点环方便重新捏
                st.chargeT = Mathf.Max(0f, st.chargeT - dt * 3.5f);
                return false;
            }

            // 若五指大张或明确握成拳头（不是在捏合）：快速退出瞄准
            if (h.open || h.grip)
            {
                st = default;
                return false;
            }

            // 食指从伸直弯向拇指捏合的短暂过渡窗（0.45s 内不丢瞄准）
            st.graceT += dt;
            if (st.chargeT > 0f && st.graceT > 0.14f)
            {
                // 曾经在捏合蓄力、随后主动松开且没再指路 → 平滑取消
                st = default;
                return false;
            }
            if (st.graceT > PointGrace)
            {
                st = default;
                return false;
            }
            return false;
        }
    }

    /// <summary>
    /// VR 可玩区内自由移动控制器：真实空间走动优先 + 小空间「食指指路 + 捏合 0.6 秒限距瞬移」。
    /// </summary>
    public class VrLocomotion : MonoBehaviour
    {
        public Transform origin;
        public Camera cam;
        public MonsterGame game;
        public GameView view;
        public MonsterInput input;
        public HandView handView;

        // ── 单次瞬移距离限制（12-21 舒适步幅：单次最远 1.25m ≈ 2 个街区，落在自然视线中前区、既不觉得在脚底下也不一步跨半城）──
        public const float BlinkMinDist = 0.28f, BlinkMaxDist = 1.25f;
        const float BlockedMinMove = 0.14f; // 已贴边/贴墙导致位移不足该值时禁止原地空瞬移

        public readonly LocomotionGestureState gesture = new();

        bool hasSmoothSpot; Vector3 smoothSpot; bool lastClamped, lastBlocked;
        bool deskAiming, deskPinching, deskToggleAim; float deskCharge;
        float boundaryPingCd, blockTipCd, onceTipT = -1; bool onceTipShown;
        HurtOverlay hurt;

        // ── 地面双细光环 + 0°~360° 蓄力进度弧 + 柔和矮光标（零 GC）──
        Transform visRoot, ringOuter, ringInner, ringCenter, ringProg, beaconPin;
        MeshRenderer mrOuter, mrInner, mrCenter, mrProg, mrPin;
        Mesh progMesh;
        Material matBase, matProg, matPin;
        static readonly Color ColNormal = new(0.24f, 0.96f, 1f, 0.88f);
        static readonly Color ColEdge = new(1f, 0.68f, 0.18f, 0.92f);     // 顶到可玩区边界时的琥珀警示色
        static readonly Color ColBlocked = new(1f, 0.24f, 0.42f, 0.92f);  // 已在边界边缘/贴墙无法再前进时的洋红禁行色
        const int ProgSegs = 40;
        Vector3[] progVerts; int[] progTris;
        static AudioClip blinkClip;

        public bool IsAiming => gesture.AimSide >= 0 || deskAiming;
        public float ChargeProgress => deskAiming ? Mathf.Clamp01(deskCharge / LocomotionGestureState.PinchChargeDur) : gesture.ChargeProgress;
        public Vector3 CurrentSpot => smoothSpot;

        void Start()
        {
            if (!origin) origin = transform;
            if (!cam) cam = Camera.main;
            BuildVisuals();
            EnsureBlinkClip();
        }

        void OnDestroy()
        {
            if (visRoot) Destroy(visRoot.gameObject);
            if (matBase) Destroy(matBase);
            if (matProg) Destroy(matProg);
            if (matPin) Destroy(matPin);
            if (progMesh) Destroy(progMesh);
        }

        /// <summary>柔和清脆的空间折跃程序音效（零外部依赖）</summary>
        static void EnsureBlinkClip()
        {
            if (blinkClip) return;
            const int sr = 24000, len = 6400; // 0.27s
            var data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 14f);
                float f1 = Mathf.Lerp(540f, 960f, Mathf.Clamp01(t / 0.14f));
                float f2 = Mathf.Lerp(145f, 72f, Mathf.Clamp01(t / 0.20f));
                float sig = Mathf.Sin(t * 2f * Mathf.PI * f1) * 0.42f + Mathf.Sin(t * 2f * Mathf.PI * f2) * 0.58f;
                data[i] = Mathf.Clamp(sig * env, -0.9f, 0.9f);
            }
            blinkClip = AudioClip.Create("sfx_blink_move", len, 1, sr, false);
            blinkClip.SetData(data, 0);
        }

        static Mesh WithWhiteColors(Mesh src)
        {
            var m = Object.Instantiate(src);
            var cols = new Color[m.vertexCount];
            for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
            m.colors = cols;
            return m;
        }

        static Mesh FlatRingMesh(int seg, float rIn)
        {
            var v = new Vector3[seg * 2];
            var uv = new Vector2[seg * 2];
            var col = new Color[seg * 2];
            var tri = new int[seg * 6];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                v[i * 2] = new Vector3(c * rIn, 0f, s * rIn);
                v[i * 2 + 1] = new Vector3(c, 0f, s);
                uv[i * 2] = new Vector2(i / (float)seg, 0f);
                uv[i * 2 + 1] = new Vector2(i / (float)seg, 1f);
                col[i * 2] = col[i * 2 + 1] = Color.white;
                int n = (i + 1) % seg;
                int b = i * 6;
                tri[b] = i * 2; tri[b + 1] = n * 2 + 1; tri[b + 2] = i * 2 + 1;
                tri[b + 3] = i * 2; tri[b + 4] = n * 2; tri[b + 5] = n * 2 + 1;
            }
            var m = new Mesh { name = "LocoFlatRing" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        void BuildVisuals()
        {
            // 使用双面高对比透明着色器 Monster/ComicCard（Cull Off，深浅路面皆清晰锐利，不受熄灯全局量影响）
            var sh = Shader.Find("Monster/ComicCard") ?? Shader.Find("Monster/CityGlowAdd") ?? Shader.Find("Universal Render Pipeline/Unlit");
            matBase = new Material(sh) { name = "LocoBaseMat", color = new Color(0.24f, 0.96f, 1f, 0.88f), renderQueue = 3040 };
            matProg = new Material(sh) { name = "LocoProgMat", color = new Color(1f, 0.86f, 0.22f, 0.96f), renderQueue = 3042 };
            matPin = new Material(sh) { name = "LocoPinMat", color = new Color(0.32f, 0.98f, 1f, 0.50f), renderQueue = 3039 };

            visRoot = new GameObject("VrLocomotionVis").transform;
            // 12-21 大幅收细落点双圈描边（外环约 1cm、内环约 0.8cm），质感精致克制
            var outerMesh = FlatRingMesh(48, 0.945f);
            var innerMesh = FlatRingMesh(36, 0.925f);
            var dotMesh = WithWhiteColors(FxBatch.Drop());
            var pinMesh = WithWhiteColors(FxBatch.Tube(12));

            GameObject MakePart(string n, Mesh m, Material mat, out MeshRenderer mr)
            {
                var g = new GameObject(n); g.transform.SetParent(visRoot, false);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return g;
            }

            ringOuter = MakePart("RingOuter", outerMesh, matBase, out mrOuter).transform;
            ringInner = MakePart("RingInner", innerMesh, matBase, out mrInner).transform;
            ringCenter = MakePart("RingCenter", dotMesh, matBase, out mrCenter).transform;
            beaconPin = MakePart("BeaconPin", pinMesh, matPin, out mrPin).transform;

            // 动态进度环网格（补齐白色顶点色，兼容 Monster/ComicCard 在 Metal/Vulkan 下的全平台渲染）
            progMesh = new Mesh { name = "LocoProgArc" };
            progMesh.MarkDynamic();
            progVerts = new Vector3[(ProgSegs + 1) * 2];
            var progUvs = new Vector2[(ProgSegs + 1) * 2];
            var progCols = new Color[(ProgSegs + 1) * 2];
            progTris = new int[ProgSegs * 6];
            for (int i = 0; i <= ProgSegs; i++)
            {
                progUvs[i * 2] = new Vector2(i / (float)ProgSegs, 0f);
                progUvs[i * 2 + 1] = new Vector2(i / (float)ProgSegs, 1f);
                progCols[i * 2] = progCols[i * 2 + 1] = Color.white;
            }
            for (int i = 0; i < ProgSegs; i++)
            {
                int b = i * 6;
                progTris[b] = i * 2; progTris[b + 1] = (i + 1) * 2 + 1; progTris[b + 2] = i * 2 + 1;
                progTris[b + 3] = i * 2; progTris[b + 4] = (i + 1) * 2; progTris[b + 5] = (i + 1) * 2 + 1;
            }
            UpdateProgressMesh(0f);
            progMesh.uv = progUvs;
            progMesh.colors = progCols;
            ringProg = MakePart("RingProg", progMesh, matProg, out mrProg).transform;

            visRoot.gameObject.SetActive(false);
        }

        void UpdateProgressMesh(float frac)
        {
            frac = Mathf.Clamp01(frac);
            // 12-21 蓄力进度线大幅收细（从 6.8cm 宽带收细至约 2.0cm 精致亮金细弧线，紧贴外环边缘）
            const float rIn = 0.915f, rOut = 1.02f;
            float maxAng = frac * Mathf.PI * 2f;
            for (int i = 0; i <= ProgSegs; i++)
            {
                float a = (i / (float)ProgSegs) * maxAng;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                progVerts[i * 2] = new Vector3(c * rIn, 0f, s * rIn);
                progVerts[i * 2 + 1] = new Vector3(c * rOut, 0f, s * rOut);
            }
            progMesh.vertices = progVerts;
            if (progMesh.triangles.Length == 0) progMesh.triangles = progTris;
            progMesh.RecalculateBounds();
        }

        void SetVisActive(bool on)
        {
            if (visRoot && visRoot.gameObject.activeSelf != on) visRoot.gameObject.SetActive(on);
        }

        void Update()
        {
            if (!VrLevels.On || game == null || view == null || !cam || !origin) { SetVisActive(false); return; }
            if (view.paused || game.result != null || game.Winning)
            {
                gesture.Reset(); deskAiming = false; deskPinching = false; deskToggleAim = false; deskCharge = 0f; SetVisActive(false);
                return;
            }
            if (!hurt) hurt = FindAnyObjectByType<HurtOverlay>();

            float dt = Time.deltaTime;

            // 非教学关首次温和提示（只提示一次，记入存档；教学关由玩中学面板+示范手教）
            if (game.tut == null && !onceTipShown && PlayerPrefs.GetInt("monster.vr.tip.loco", 0) == 0)
            {
                if (onceTipT < 0) onceTipT = 0;
                onceTipT += dt;
                if (onceTipT >= 4.5f)
                {
                    onceTipShown = true;
                    PlayerPrefs.SetInt("monster.vr.tip.loco", 1); PlayerPrefs.Save();
                    view.PowText(Loc.T("可走动 · 伸食指指路，捏合0.6秒瞬移"),
                        cam.transform.position + cam.transform.forward * 0.62f + Vector3.down * 0.12f,
                        new Color(0.45f, 0.96f, 1f), 2.8f, 10, 1.8f);
                }
            }

            // 读取真机手追输入
            var gi = input && input.Active ? input.Read() : null;
            HandIn L = null, R = null;
            if (gi != null && gi.hands != null)
            {
                foreach (var h in gi.hands)
                {
                    if (h == null) continue;
                    if (h.side == "left") L = h; else if (h.side == "right") R = h;
                }
            }

            bool heldL = game.held.ContainsKey("left") || game.held.ContainsKey("both");
            bool heldR = game.held.ContainsKey("right") || game.held.ContainsKey("both");
            bool inWave = game.breathing > 0 || game.charge > 0.04f;
            var gazeRay = (gi != null && gi.hasGaze) ? gi.gaze : new Ray(cam.transform.position, cam.transform.forward);

            var ev = gesture.Step(dt, cam.transform.position, cam.transform.forward, L, R, heldL, heldR, inWave);

            if (ev == LocoGestureEvent.BlinkTrigger)
            {
                var spot = hasSmoothSpot ? smoothSpot : ComputeLandingPoint(gazeRay, out lastClamped, out lastBlocked);
                if (lastBlocked) NotifyBoundaryBlocked(spot);
                else ExecuteBlink(spot, gesture.LastSide == 0 ? L : R, lastClamped);
                SetVisActive(false); hasSmoothSpot = false;
                return;
            }

            bool show = gesture.AimSide >= 0 || deskAiming;
            if (show)
            {
                float prog = ChargeProgress;
                // 捏合蓄力中（prog > 0.15）放缓落点跟随速度，防止临近满 0.6s 时眼动微抖偏移落点
                var raw = ComputeLandingPoint(gazeRay, out bool clamped, out bool blocked);
                float lerpRate = prog > 0.15f ? 4f : 16f;
                smoothSpot = hasSmoothSpot ? Vector3.Lerp(smoothSpot, raw, 1f - Mathf.Exp(-dt * lerpRate)) : raw;
                hasSmoothSpot = true; lastClamped = clamped; lastBlocked = blocked;

                UpdateAimVisuals(smoothSpot, prog, clamped, blocked);

                if (handView && gesture.AimSide >= 0)
                    handView.Surge(gesture.AimSide == 0 ? "left" : "right", 0.25f + prog * 0.65f);

                if ((clamped || blocked) && Time.time > boundaryPingCd && game.barrier != null)
                {
                    boundaryPingCd = Time.time + 0.42f;
                    var bp = game.barrier.Foot(smoothSpot); bp.y = cam.transform.position.y - 0.18f;
                    view.BarrierTouch(bp, blocked ? 0.72f : 0.48f, false);
                }
            }
            else
            {
                hasSmoothSpot = false;
                SetVisActive(false);
            }
        }

        void NotifyBoundaryBlocked(Vector3 spot)
        {
            if (game.barrier != null)
            {
                var bp = game.barrier.Foot(spot); bp.y = cam.transform.position.y - 0.15f;
                view.BarrierTouch(bp, 0.85f, true);
            }
            if (Time.time > blockTipCd)
            {
                blockTipCd = Time.time + 1.6f;
                view.PowText(Loc.T("已达安全边界，请退回可玩区"),
                    cam.transform.position + cam.transform.forward * 0.62f + Vector3.down * 0.08f,
                    new Color(1f, 0.62f, 0.26f), 1.4f, 12, 1.4f);
            }
        }

        // ── 桌面调试快捷入口（仅编辑器 DeskSim 使用，打包真机不触发）：
        //   · T 键按住 / G 键切换：模拟「伸食指指路」实时看落点环、0.75m 距离上限、建筑前方截停与可玩区边界网格
        //   · F 键按住（或按住 T + 左键）满 0.6s：模拟「食指拇指捏合 0.6 秒」看金色进度弧绕满并瞬移
        public void DebugDesktopControl(bool holdPointKey, bool togglePointPressed, bool holdPinchKey, Ray gaze, float dt)
        {
            if (!VrLevels.On || game == null || view == null || view.paused || game.result != null) return;
            if (togglePointPressed) deskToggleAim = !deskToggleAim;
            bool wantAim = holdPointKey || deskToggleAim || holdPinchKey;
            if (!wantAim)
            {
                if (deskHolding || deskPinching)
                {
                    deskHolding = false; deskPinching = false; deskAiming = false; deskCharge = 0f;
                    hasSmoothSpot = false; SetVisActive(false);
                }
                return;
            }

            deskHolding = true; deskAiming = true;
            var raw = ComputeLandingPoint(gaze, out bool clamped, out bool blocked);
            float lerpRate = holdPinchKey ? 5f : 18f;
            smoothSpot = hasSmoothSpot ? Vector3.Lerp(smoothSpot, raw, 1f - Mathf.Exp(-dt * lerpRate)) : raw;
            hasSmoothSpot = true; lastClamped = clamped; lastBlocked = blocked;

            if (holdPinchKey && !blocked)
            {
                deskPinching = true;
                deskCharge += dt;
                float prog = Mathf.Clamp01(deskCharge / LocomotionGestureState.PinchChargeDur);
                UpdateAimVisuals(smoothSpot, prog, clamped, false);
                if (deskCharge >= LocomotionGestureState.PinchChargeDur)
                {
                    ExecuteBlink(smoothSpot, null, lastClamped);
                    deskCharge = 0f; deskPinching = false;
                    if (!deskToggleAim && !holdPointKey) { deskHolding = false; deskAiming = false; hasSmoothSpot = false; SetVisActive(false); }
                }
            }
            else
            {
                if (holdPinchKey && blocked && !deskPinching) { deskPinching = true; NotifyBoundaryBlocked(smoothSpot); }
                if (!holdPinchKey) deskPinching = false;
                deskCharge = Mathf.Max(0f, deskCharge - dt * 3.5f);
                UpdateAimVisuals(smoothSpot, Mathf.Clamp01(deskCharge / LocomotionGestureState.PinchChargeDur), clamped, blocked);
            }
        }

        bool deskHolding;
        /// <summary>兼容自动化验收脚本：按住蓄力满 0.6s 触发一次瞬移</summary>
        public void DebugHoldBlink(bool holding, Ray gaze, float dt)
        {
            if (!VrLevels.On || game == null) return;
            if (holding)
            {
                deskHolding = true; deskAiming = true;
                deskCharge += dt;
                var raw = ComputeLandingPoint(gaze, out bool clamped, out bool blocked);
                smoothSpot = hasSmoothSpot ? Vector3.Lerp(smoothSpot, raw, 0.4f) : raw;
                hasSmoothSpot = true; lastClamped = clamped; lastBlocked = blocked;
                UpdateAimVisuals(smoothSpot, Mathf.Clamp01(deskCharge / LocomotionGestureState.PinchChargeDur), clamped, blocked);
                if (deskCharge >= LocomotionGestureState.PinchChargeDur)
                {
                    if (!blocked) ExecuteBlink(smoothSpot, null, lastClamped);
                    deskHolding = false; deskAiming = false; deskCharge = 0f; hasSmoothSpot = false; SetVisActive(false);
                }
            }
            else if (deskHolding)
            {
                deskHolding = false; deskAiming = false; deskCharge = 0f; hasSmoothSpot = false; SetVisActive(false);
            }
        }

        /// <summary>编辑器截图专用：直接显示指定进度（0~1）的落点环与进度弧</summary>
        public void DebugShowAim(Ray gaze, float chargeFrac)
        {
            if (!VrLevels.On || game == null) return;
            deskAiming = true;
            deskCharge = Mathf.Clamp01(chargeFrac) * LocomotionGestureState.PinchChargeDur;
            smoothSpot = ComputeLandingPoint(gaze, out lastClamped, out lastBlocked);
            hasSmoothSpot = true;
            UpdateAimVisuals(smoothSpot, Mathf.Clamp01(chargeFrac), lastClamped, lastBlocked);
        }

        public void DebugClearAim()
        {
            deskHolding = false; deskPinching = false; deskToggleAim = false; deskAiming = false; deskCharge = 0f; hasSmoothSpot = false; SetVisActive(false);
        }

        void UpdateAimVisuals(Vector3 spot, float prog, bool clamped = false, bool blocked = false)
        {
            SetVisActive(true);
            float t = Time.time;
            float gy = game.city.zones.Count > 0 ? game.city.zones[0].origin.y : 0.75f;
            var p = new Vector3(spot.x, gy + 0.014f, spot.z);

            // 正常空地 = 清亮霓虹青；顶到可玩区边界 = 琥珀警示色；已贴边/贴墙无法再前进 = 洋红禁行色
            var ringCol = blocked ? ColBlocked : (clamped ? ColEdge : ColNormal);
            if (matBase) matBase.color = ringCol;
            if (matPin) matPin.color = new Color(ringCol.r, ringCol.g, ringCol.b, blocked ? 0.65f : 0.50f);

            float pulse = 1f + 0.05f * Mathf.Sin(t * (blocked ? 15f : prog > 0.01f ? 12f : 6f));
            const float baseR = 0.20f;
            ringOuter.position = p; ringOuter.rotation = Quaternion.Euler(0, t * 42f, 0);
            ringOuter.localScale = new Vector3(baseR * pulse, 1f, baseR * pulse);

            ringInner.position = p + Vector3.up * 0.002f; ringInner.rotation = Quaternion.Euler(0, -t * 36f, 0);
            ringInner.localScale = new Vector3(baseR * 0.62f, 1f, baseR * 0.62f);

            ringCenter.position = p + Vector3.up * 0.010f;
            ringCenter.localScale = Vector3.one * (0.010f + 0.006f * prog);

            // 13cm 纤细微光针：落点截停在近处楼前时一眼可见、绝不显粗重
            if (beaconPin)
            {
                float hPin = 0.13f + 0.05f * prog;
                beaconPin.position = p + Vector3.up * (hPin * 0.5f);
                beaconPin.rotation = Quaternion.identity;
                beaconPin.localScale = new Vector3(0.0055f + 0.003f * prog, hPin, 0.0055f + 0.003f * prog);
            }

            // 捏合蓄力进度弧（0° → 360° 绕满 0.6s；禁行态不画金色进度弧）
            bool showProg = !blocked && prog > 0.01f;
            if (ringProg.gameObject.activeSelf != showProg) ringProg.gameObject.SetActive(showProg);
            if (showProg)
            {
                UpdateProgressMesh(prog);
                ringProg.position = p + Vector3.up * 0.004f;
                ringProg.rotation = Quaternion.identity;
                ringProg.localScale = new Vector3(baseR, 1f, baseR);
            }
        }

        /// <summary>
        /// 2D OBB 线段求交（Slab Method）：求从 a 到 b 的水平线段最早进入建筑外扩包围盒的归一化参数 tEnter（0~1）。
        /// </summary>
        public static bool SegmentHitsBuildingBox(Vector3 a, Vector3 b, Building bld, float pad, out float tEnter)
        {
            tEnter = 1f;
            float hw, v0, v1;
            if (bld.bodyD > 0) { hw = bld.bodyW * 0.5f; v0 = bld.bodyOff - bld.bodyD * 0.5f; v1 = bld.bodyOff + bld.bodyD * 0.5f; }
            else { hw = bld.fw * 0.5f; v0 = -bld.fd * 0.5f; v1 = bld.fd * 0.5f; }
            float minU = -hw - pad, maxU = hw + pad, minV = v0 - pad, maxV = v1 + pad;

            var da = a - bld.Base; var db = b - bld.Base;
            float au = Vector3.Dot(da, bld.zone.u), av = Vector3.Dot(da, bld.zone.v);
            float bu = Vector3.Dot(db, bld.zone.u), bv = Vector3.Dot(db, bld.zone.v);
            float du = bu - au, dv = bv - av;

            float tMin = 0f, tMax = 1f;
            // U 轴 Slab
            if (Mathf.Abs(du) < 1e-6f) { if (au < minU || au > maxU) return false; }
            else
            {
                float t1 = (minU - au) / du, t2 = (maxU - au) / du;
                if (t1 > t2) (t1, t2) = (t2, t1);
                tMin = Mathf.Max(tMin, t1); tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
            // V 轴 Slab
            if (Mathf.Abs(dv) < 1e-6f) { if (av < minV || av > maxV) return false; }
            else
            {
                float t1 = (minV - av) / dv, t2 = (maxV - av) / dv;
                if (t1 > t2) (t1, t2) = (t2, t1);
                tMin = Mathf.Max(tMin, t1); tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
            tEnter = tMin;
            return true;
        }

        /// <summary>
        /// 计算可玩区内安全落点：
        ///   1) 视线直击建筑外墙时，落点落在建筑正前方；
        ///   2) 严格限距（0.25m ~ 0.90m）；
        ///   3) 路径 OBB 线段扫描：遇到任何未倒建筑自动截停在建筑正前方，绝不穿越到建筑内部或背面；
        ///   4) 钳制在 VrBarrier 可玩区内（留 22% 呼吸余量）并避开深海，最后做终态防穿楼复检。
        /// </summary>
        public Vector3 ComputeLandingPoint(Ray gaze, out bool clampedByBarrier)
            => ComputeLandingPoint(gaze, out clampedByBarrier, out _);

        public Vector3 ComputeLandingPoint(Ray gaze, out bool clampedByBarrier, out bool blockedAtEdge)
        {
            clampedByBarrier = false; blockedAtEdge = false;
            var z = game.city.zones.Count > 0 ? game.city.zones[0] : null;
            float gy = z != null ? z.origin.y : 0.75f;
            var head = cam.transform.position;
            var headXZ = new Vector3(head.x, gy, head.z);

            var dirFlat = new Vector3(gaze.direction.x, 0, gaze.direction.z);
            dirFlat = dirFlat.sqrMagnitude > 1e-4f ? dirFlat.normalized : Vector3.forward;

            // 0) 视线先测是否直接看中某栋建筑外墙：若看中，把期望落点放在这栋建筑外墙正前方（不落到楼内/楼后）
            Vector3 desired;
            var bHit = game.Raycast(gaze, BlinkMaxDist + 2.5f, false);
            if (bHit.HasValue && bHit.Value.b != null && bHit.Value.b.h > 0 && MonsterGame.TopOf(bHit.Value.b).y > gy + 0.16f)
            {
                var ptXZ = new Vector3(bHit.Value.point.x, gy, bHit.Value.point.z);
                var toPlayer = headXZ - ptXZ; toPlayer.y = 0;
                var pullDir = toPlayer.sqrMagnitude > 1e-4f ? toPlayer.normalized : -dirFlat;
                desired = ptXZ + pullDir * 0.20f;
            }
            else if (gaze.direction.y < -0.06f)
            {
                float tHit = (gy - gaze.origin.y) / gaze.direction.y;
                if (tHit > 0.1f && tHit < 15f)
                {
                    desired = gaze.GetPoint(tHit);
                    desired.y = gy;
                }
                else desired = headXZ + dirFlat * (BlinkMaxDist * 0.85f);
            }
            else desired = headXZ + dirFlat * (BlinkMaxDist * 0.85f);

            var delta = desired - headXZ; delta.y = 0;
            float dist = delta.magnitude;
            if (dist < 1e-3f) delta = dirFlat * BlinkMinDist;
            else delta = delta.normalized * Mathf.Clamp(dist, BlinkMinDist, BlinkMaxDist);

            var cand = headXZ + delta;

            // 1) 路径防穿楼：从玩家当前位置到目标落点扫描所有未倒建筑，途中遇到建筑则自动停在该建筑正前方
            const float bodyPad = 0.18f;
            float bestT = 1f;
            foreach (var b in game.city.buildings)
            {
                if (b.h <= 0 || MonsterGame.TopOf(b).y < gy + 0.16f) continue;
                if (SegmentHitsBuildingBox(headXZ, cand, b, bodyPad, out float tEnter))
                {
                    // tEnter > 0.02 说明玩家起点本来在楼外、线段撞到了楼正面 → 停在楼前
                    if (tEnter > 0.02f && tEnter < bestT) bestT = tEnter;
                }
            }
            if (bestT < 0.999f)
            {
                float pathLen = (cand - headXZ).magnitude;
                float safeT = Mathf.Max(0f, bestT - 0.04f / Mathf.Max(pathLen, 0.1f));
                cand = Vector3.Lerp(headXZ, cand, safeT);
            }

            // 2) 严格限制在 VrBarrier 可玩区内（留 22% 边缘呼吸余量，落地视野清爽不立刻贴脸亮屏障）
            if (game.barrier != null)
            {
                float f = game.barrier.F(cand);
                if (f > 0.78f)
                {
                    clampedByBarrier = true;
                    var c = game.barrier.c; c.y = gy;
                    var fromC = cand - c;
                    if (fromC.sqrMagnitude > 1e-4f) cand = c + fromC * (0.77f / f);
                }
            }

            // 3) 港口关不落进深海区
            if (z != null && z.harbor && z.waterRows > 0)
            {
                var rel = cand - z.origin;
                float a = Vector3.Dot(rel, z.u), b = Vector3.Dot(rel, z.v);
                float maxLandV = (z.h - z.waterRows * z.cell * VrLevels.K) - 0.16f;
                if (b > maxLandV) cand = z.origin + z.u * a + z.v * Mathf.Max(0.2f, maxLandV);
            }

            // 4) 终态防穿楼复检：确保即使经过边界/岸线钳制后也绝不落入任何未倒建筑内部（优先往玩家方向退到建筑前方）
            if (InsideAnyBuilding(cand, gy, bodyPad))
            {
                var backDir = headXZ - cand; backDir.y = 0;
                backDir = backDir.sqrMagnitude > 1e-4f ? backDir.normalized : -dirFlat;
                var sideDir = Vector3.Cross(Vector3.up, backDir);
                bool found = false;
                for (float r = 0.14f; r <= 0.78f && !found; r += 0.12f)
                {
                    // 优先正前方退回，再尝试左右微偏，绝不绕到楼后面去
                    float[] angs = { 0f, 0.45f, -0.45f, 0.95f, -0.95f, 1.5f, -1.5f };
                    foreach (float ang in angs)
                    {
                        var probe = cand + (backDir * Mathf.Cos(ang) + sideDir * Mathf.Sin(ang)) * r;
                        if (game.barrier != null && game.barrier.F(probe) > 0.79f) continue;
                        if (!InsideAnyBuilding(probe, gy, bodyPad)) { cand = probe; found = true; break; }
                    }
                }
                if (!found) cand = headXZ; // 极端情况下保底停原地，绝不穿进楼里
            }

            cand.y = gy;
            // 若已被边界或前方墙体压缩到几乎无法前移（< 0.14m），标记为禁行态避免原地空瞬移
            if ((cand - headXZ).magnitude < BlockedMinMove) blockedAtEdge = true;
            return cand;
        }

        /// <summary>检查点 p 是否落入立牌（教学牌 / 状态广告牌）近身禁入区，防止瞬移后一脑袋贴在牌面上</summary>
        bool NearBoard(Vector3 p)
        {
            if (game == null || game.city == null || game.city.zones.Count == 0) return false;
            var z = game.city.zones[0];
            if (z.board.x < 0) return false;
            var bg = z.Point((3 * z.board.x + 2) * CityConst.Cell * VrLevels.K, (3 * z.board.y + 2) * CityConst.Cell * VrLevels.K, 0);
            var d = p - bg; d.y = 0;
            return d.sqrMagnitude < 0.34f * 0.34f;
        }

        bool InsideAnyBuilding(Vector3 p, float gy, float pad)
        {
            if (NearBoard(p)) return true;
            if (game == null || game.city == null) return false;
            foreach (var b in game.city.buildings)
            {
                if (b.h <= 0) continue;
                if (MonsterGame.TopOf(b).y < gy + 0.16f) continue;
                var d = p - b.Base;
                float u = Mathf.Abs(Vector3.Dot(d, b.zone.u));
                float v = Vector3.Dot(d, b.zone.v);
                float hw, v0, v1;
                if (b.bodyD > 0) { hw = b.bodyW * 0.5f; v0 = b.bodyOff - b.bodyD * 0.5f; v1 = b.bodyOff + b.bodyD * 0.5f; }
                else { hw = b.fw * 0.5f; v0 = -b.fd * 0.5f; v1 = b.fd * 0.5f; }
                if (u < hw + pad && v > v0 - pad && v < v1 + pad) return true;
            }
            return false;
        }

        void ExecuteBlink(Vector3 spot, HandIn hand, bool clamped)
        {
            float gy = game.city.zones.Count > 0 ? game.city.zones[0].origin.y : 0.75f;
            var oldHead = cam.transform.position;
            var oldFoot = new Vector3(oldHead.x, gy + 0.01f, oldHead.z);
            var delta = new Vector3(spot.x - oldHead.x, 0f, spot.z - oldHead.z);

            hurt?.SetComfortVignette(0.62f);
            if (blinkClip) AudioSource.PlayClipAtPoint(blinkClip, hand != null ? hand.palm : oldHead, 0.85f);
            if (hand != null)
            {
                view.AddDust(hand.indexTip, 0.03f);
                view.FxStreak(hand.indexTip, 0.015f, 0.14f, new Color(0.42f, 0.98f, 1f, 0.9f));
                handView?.Flash(hand.side);
            }
            view.AddDust(oldFoot, 0.07f);

            // 平移 XR Origin（保留玩家真实物理偏移与真实身高，绝不旋转视角；空间折跃不撞毁途经建筑）
            origin.position += delta;

            view.AddDust(new Vector3(spot.x, gy + 0.01f, spot.z), 0.10f);
            if (clamped && game.barrier != null)
            {
                var bp = game.barrier.Foot(spot); bp.y = cam.transform.position.y - 0.15f;
                view.BarrierTouch(bp, 0.55f, false);
            }
            game.Emit(new Ev { type = "move_blink", pos = spot });
            PlayerPrefs.SetInt("monster.vr.tip.loco", 1);
            Debug.Log($"[怪兽][移动] 指路捏合瞬移：{delta.magnitude:0.00}m → ({spot.x:0.00}, {spot.z:0.00})");
        }
    }
}
