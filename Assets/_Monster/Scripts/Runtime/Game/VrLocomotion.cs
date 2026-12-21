// 12-21 VR 可玩区内自由移动（真实空间走动优先，小空间随时用游戏内移动）：
//   · 方式一「灭霸响指瞬移」：空手、看着可玩区内目标方向 → 拇指尖轻贴中指尖蓄势（地面浮现青金落点环，受固定单次距离上限 1.35m 与安全屏障钳制）→ 中指弹向掌心迅速分离即瞬移过去。
//   · 方式二「巨兽摆臂蓄力跳」：空手、双手分开（≥24cm，与双掌并拢大招 100% 互斥）举到眼前停留 ≥0.20s（地面出现最远 2.0m 落点圈 + 抛物线引导弧）→ 双手同步往下摆臂即沿舒适抛物线跃过去并砸起落地扬尘。
//   · 全程零视角旋转 + 柔和周边舒适暗角防晕；落点严格锁在 VrBarrier 可玩区内，并自动避开完整高楼与深海。
//   · 纯手势识别核心拆在 LocomotionGestureState（无 MonoBehaviour 依赖），供自动化边缘手势测试全量覆盖。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public enum LocoGestureEvent { None, SnapTrigger, JumpLaunch }

    /// <summary>
    /// 纯数据驱动的 VR 移动手势状态机（响指瞬移 + 摆臂蓄力跳），独立于 Unity 生命周期，便于边缘手势自动化单元测试。
    /// </summary>
    public class LocomotionGestureState
    {
        // ── 响指参数（按手掌 scale 缩放，兼顾大小手与真机 1~2cm 抖动）──
        public const float SnapTouchDist = 0.038f;     // 拇指-中指蓄势贴近阈值（m × scale）
        public const float SnapOpenDist = 0.052f;      // 弹开分离阈值（m × scale）
        public const float SnapDeltaMin = 0.016f;      // 相对最小贴近距离的拉开量（m × scale）
        public const float SnapHoldMin = 0.065f;       // 蓄势最短停留（防偶然掠过）
        public const float SnapWindow = 0.38f;         // 脱离贴近后允许完成弹指的时间窗
        public const float SnapMaxWristV = 1.25f;      // 手腕整体速度上限（区分甩手/挥拳）
        public const float SnapCooldown = 0.55f;

        // ── 摆臂跳跃参数（与双掌并拢大招 <0.16m 完全几何互斥）──
        public const float JumpMinGap = 0.24f;         // 双手分开的最小距离（防与双掌大招冲突）
        public const float JumpHoldMin = 0.20f;        // 双手举眼前最短停留（防双拳瞬时砸楼误触）
        public const float JumpMinDrop = 0.13f;        // 触发起跳的双手平均下降高度（m）
        public const float JumpSideDrop = 0.075f;      // 单侧最低下降量（要求双手同步放下）
        public const float JumpSwingV = -0.35f;        // 同步下摆最低向下速度（m/s）
        public const float JumpFastSwingV = -0.60f;    // 单手较快下摆的宽容兜底阈值
        public const float JumpCancelDrop = 0.23f;     // 缓慢放下超过该距离平滑取消（防不想跳时误触发）
        public const float JumpCooldown = 0.75f;

        struct SnapTrack
        {
            public bool ready;         // 已通过最短蓄势时间，正在瞄准
            public float touchT;       // 连续贴近时长
            public float releaseT;     // 脱离贴近后的计时（>0 说明正在分离窗口内）
            public float minDist;      // 本次蓄势最小拇指-中指距
            public float palmAtReady;  // 蓄势时的中指-掌心距（用于检验中指往掌心内弹）
            public float prevDist;     // 上一帧拇指-中指距（算瞬时分离速度）
            public float coastT;       // 追踪短时跟丢兜底计时
        }

        readonly SnapTrack[] snaps = new SnapTrack[2];
        float jumpHoldT, jumpAimGrace, jumpBaseY, slowDropT;
        public float SnapCd { get; private set; }
        public float JumpCd { get; private set; }

        /// <summary>当前是否处于响指瞄准态（-1 无，0 左手，1 右手）</summary>
        public int SnapAimSide { get; private set; } = -1;
        /// <summary>当前是否处于双手举眼前跳跃蓄力态</summary>
        public bool JumpAiming { get; private set; }
        /// <summary>蓄力进度 0~1（用于双手微光和落点环呼吸）</summary>
        public float JumpArmProgress => JumpAiming ? 1f : Mathf.Clamp01(jumpHoldT / JumpHoldMin);
        /// <summary>最近一次触发响指的手（0 左，1 右）</summary>
        public int LastSnapSide { get; private set; } = -1;

        public void Reset()
        {
            snaps[0] = snaps[1] = default;
            SnapAimSide = -1; LastSnapSide = -1;
            JumpAiming = false; jumpHoldT = 0; jumpAimGrace = 0; slowDropT = 0;
        }

        static bool PalmFacingHead(HandIn h, Vector3 headPos)
        {
            var toHead = headPos - h.palm;
            return toHead.sqrMagnitude > 1e-4f && Vector3.Dot(h.palmN, toHead.normalized) > 0.58f;
        }

        /// <summary>
        /// 单帧步进判定。返回本帧是否触发响指瞬移或摆臂跳跃（互斥：正在跳跃蓄力/飞行时不触发响指）。
        /// </summary>
        public LocoGestureEvent Step(
            float dt, Vector3 headPos, Vector3 headFwd,
            HandIn L, HandIn R,
            bool heldL, bool heldR, bool inWave, bool inFlight)
        {
            dt = Mathf.Clamp(dt, 0.001f, 0.1f);
            SnapCd = Mathf.Max(0, SnapCd - dt);
            JumpCd = Mathf.Max(0, JumpCd - dt);

            if (inWave || inFlight)
            {
                Reset();
                return LocoGestureEvent.None;
            }

            // 1) 优先评估双手摆臂跳跃（双手同时动作优先级高于单手响指，避免双臂举起时单手误判）
            var jumpEv = StepJump(dt, headPos, headFwd, L, R, heldL || heldR);
            if (jumpEv == LocoGestureEvent.JumpLaunch)
            {
                snaps[0] = snaps[1] = default;
                SnapAimSide = -1;
                return LocoGestureEvent.JumpLaunch;
            }

            if (JumpAiming || jumpHoldT > 0.10f)
            {
                snaps[0] = snaps[1] = default;
                SnapAimSide = -1;
                return LocoGestureEvent.None;
            }

            // 2) 评估左右手「灭霸响指」
            SnapAimSide = -1;
            for (int side = 0; side < 2; side++)
            {
                var h = side == 0 ? L : R;
                bool held = side == 0 ? heldL : heldR;
                if (StepSnap(side, dt, headPos, h, held))
                {
                    LastSnapSide = side;
                    SnapCd = SnapCooldown;
                    snaps[0] = snaps[1] = default;
                    SnapAimSide = -1;
                    return LocoGestureEvent.SnapTrigger;
                }
                if (snaps[side].ready && SnapAimSide < 0) SnapAimSide = side;
            }

            return LocoGestureEvent.None;
        }

        bool StepSnap(int side, float dt, Vector3 headPos, HandIn h, bool held)
        {
            ref var st = ref snaps[side];
            if (SnapCd > 0 || held || h == null || !h.present || !h.hasFingerTips)
            {
                st = default;
                return false;
            }
            // 短时跟丢容错：保持蓄势但不误触发
            if (h.coasting)
            {
                st.coastT += dt;
                if (st.coastT > 0.14f) st = default;
                return false;
            }
            st.coastT = 0;

            // 严禁抢占 PICO 掌心朝脸系统手势；也禁止剧烈挥拳/甩手时误触发
            if (PalmFacingHead(h, headPos) || h.vel.magnitude > SnapMaxWristV)
            {
                st = default;
                return false;
            }

            float s = Mathf.Clamp(h.scale, 0.78f, 1.25f);
            float touchTh = SnapTouchDist * s;
            float openTh = SnapOpenDist * s;

            // 防与食指捏合（抓车/抓集装箱/点菜单）混淆：如果食指明显比中指更贴近拇指且正在捏合，绝不当成响指
            bool indexPinching = h.pinch && h.pinchD < h.middleDist * 0.92f;
            if (indexPinching && !st.ready)
            {
                st = default;
                return false;
            }

            // 握死成实心拳（食指完全蜷进掌心）不当成响指蓄势
            bool solidFist = h.grip && h.indexExt < 1.18f && h.middleExt < 1.18f;
            bool touching = h.middleDist <= touchTh && !indexPinching && !solidFist
                && (h.middleDist <= h.pinchD * 1.12f || h.indexExt > 1.25f);

            if (touching)
            {
                st.touchT += dt;
                st.releaseT = 0;
                st.minDist = st.touchT <= dt * 1.5f ? h.middleDist : Mathf.Min(st.minDist, h.middleDist);
                if (st.touchT >= SnapHoldMin)
                {
                    if (!st.ready) { st.ready = true; st.palmAtReady = h.middlePalmDist; }
                    else st.palmAtReady = Mathf.Lerp(st.palmAtReady, h.middlePalmDist, 0.25f);
                }
                st.prevDist = h.middleDist;
                return false;
            }

            // 已进入蓄势态，现处于弹指分离时间窗内
            if (st.ready)
            {
                st.releaseT += dt;
                float sepSpeed = (h.middleDist - st.prevDist) / dt;
                st.prevDist = h.middleDist;

                if (st.releaseT > SnapWindow || indexPinching)
                {
                    st = default;
                    return false;
                }

                bool wideEnough = h.middleDist >= openTh && (h.middleDist - st.minDist) >= SnapDeltaMin * s;
                // 核心区分：响指是中指往掌心弹收（middlePalmDist 变小或中指蜷向掌心），而不是五指同时张开松手
                bool middleSnappedIn = h.middlePalmDist <= st.palmAtReady - 0.007f * s || h.middleExt < 1.32f;
                bool fastFlick = sepSpeed >= 0.26f * s && !h.open && (h.ringCurled || h.littleCurled || h.middleExt < 1.38f);

                if (wideEnough && (middleSnappedIn || fastFlick))
                    return true;
                return false;
            }

            st = default;
            return false;
        }

        LocoGestureEvent StepJump(float dt, Vector3 headPos, Vector3 headFwd, HandIn L, HandIn R, bool anyHeld)
        {
            if (JumpCd > 0 || anyHeld || L == null || R == null || !L.present || !R.present)
            {
                JumpAiming = false; jumpHoldT = 0; jumpAimGrace = 0; slowDropT = 0;
                return LocoGestureEvent.None;
            }

            // 任意一只手短时跟丢给 0.12s 宽容，防止摆臂瞬间追踪抖断
            if (L.coasting || R.coasting)
            {
                jumpAimGrace += dt;
                if (jumpAimGrace > 0.12f) { JumpAiming = false; jumpHoldT = 0; slowDropT = 0; }
                return LocoGestureEvent.None;
            }
            jumpAimGrace = 0;

            float gap = Vector3.Distance(L.palm, R.palm);
            // 与双掌并拢大招（gap < 0.16m）严格互斥
            if (gap < (JumpAiming ? 0.18f : JumpMinGap))
            {
                JumpAiming = false; jumpHoldT = 0; slowDropT = 0;
                return LocoGestureEvent.None;
            }
            // 双掌同时朝脸视为系统手势，不触发
            if (PalmFacingHead(L, headPos) && PalmFacingHead(R, headPos))
            {
                JumpAiming = false; jumpHoldT = 0; slowDropT = 0;
                return LocoGestureEvent.None;
            }

            var fwdFlat = new Vector3(headFwd.x, 0, headFwd.z);
            fwdFlat = fwdFlat.sqrMagnitude > 1e-4f ? fwdFlat.normalized : Vector3.forward;

            bool raisedL = L.palm.y >= headPos.y - 0.34f && L.palm.y <= headPos.y + 0.24f && Vector3.Dot(L.palm - headPos, fwdFlat) > 0.11f;
            bool raisedR = R.palm.y >= headPos.y - 0.34f && R.palm.y <= headPos.y + 0.24f && Vector3.Dot(R.palm - headPos, fwdFlat) > 0.11f;

            if (!JumpAiming)
            {
                // 双手稳定举在眼前（不是正在向下砸楼）
                bool steady = L.vel.y > -0.45f && R.vel.y > -0.45f && !L.pinch && !R.pinch;
                if (raisedL && raisedR && steady)
                {
                    jumpHoldT += dt;
                    if (jumpHoldT >= JumpHoldMin)
                    {
                        JumpAiming = true;
                        jumpBaseY = (L.palm.y + R.palm.y) * 0.5f;
                        slowDropT = 0;
                    }
                }
                else
                {
                    jumpHoldT = Mathf.Max(0, jumpHoldT - dt * 2.5f);
                }
                return LocoGestureEvent.None;
            }

            // 已进入跳跃蓄力瞄准态：若玩家继续把双手抬高，同步抬高起跳基准线
            float avgY = (L.palm.y + R.palm.y) * 0.5f;
            if (avgY > jumpBaseY) jumpBaseY = Mathf.Lerp(jumpBaseY, avgY, 0.5f);

            float dropL = jumpBaseY - L.palm.y;
            float dropR = jumpBaseY - R.palm.y;
            float dropAvg = (dropL + dropR) * 0.5f;
            float avgVy = (L.vel.y + R.vel.y) * 0.5f;

            bool bothDown = dropAvg >= JumpMinDrop && dropL >= JumpSideDrop && dropR >= JumpSideDrop;
            bool swingFast = (L.vel.y <= JumpSwingV && R.vel.y <= JumpSwingV)
                || (Mathf.Min(L.vel.y, R.vel.y) <= JumpFastSwingV && avgVy <= -0.28f);

            if (bothDown && swingFast)
            {
                JumpAiming = false; jumpHoldT = 0; slowDropT = 0;
                JumpCd = JumpCooldown;
                return LocoGestureEvent.JumpLaunch;
            }

            // 缓慢垂手放弃跳跃 → 利落平滑取消，不误跳也不拖延隐藏落点
            if (dropAvg >= JumpCancelDrop && avgVy > -0.24f)
            {
                slowDropT += dt;
                if (slowDropT >= 0.06f) { JumpAiming = false; jumpHoldT = 0; slowDropT = 0; }
            }
            else if (!raisedL && !raisedR && dropAvg < JumpMinDrop * 0.7f)
            {
                // 双手收回身后/旁侧
                slowDropT += dt;
                if (slowDropT >= 0.25f) { JumpAiming = false; jumpHoldT = 0; slowDropT = 0; }
            }
            else slowDropT = 0;

            return LocoGestureEvent.None;
        }
    }

    /// <summary>
    /// VR 可玩区内自由移动控制器：真实走动优先 + 灭霸响指限距瞬移 + 巨兽摆臂蓄力跳。
    /// </summary>
    public class VrLocomotion : MonoBehaviour
    {
        public Transform origin;
        public Camera cam;
        public MonsterGame game;
        public GameView view;
        public MonsterInput input;
        public HandView handView;

        // ── 距离与飞行参数（12-21 收紧单次步幅：响指约 1.5 街区、跳跃约 2 街区，绝不一步跨半城）──
        public const float SnapMinDist = 0.25f, SnapMaxDist = 0.90f;   // 响指单次固定最大传送距离（m）
        public const float JumpMinDist = 0.30f, JumpMaxDist = 1.15f;   // 摆臂跳跃单次最大距离（m）
        const float JumpDur = 0.42f, JumpArcH = 0.26f;                 // 舒适低弧腾跃时长与抬高（零晕动）
        const int ArcDots = 14;

        public readonly LocomotionGestureState gesture = new();

        // ── 运行状态 ──
        bool jumping; float jumpT; Vector3 jumpStartOrigin, jumpEndOrigin, jumpStartWorld, jumpLandWorld;
        readonly HashSet<int> jumpTouchedIds = new();
        bool deskJumpAiming;
        bool hasSmoothSpot; Vector3 smoothSpot; bool lastClamped;
        float boundaryPingCd, onceTipT = -1; bool onceTipShown;
        HurtOverlay hurt;

        // ── 轻量级可视化（零 GC，仅在瞄准时显示）──
        Transform visRoot, ringOuter, ringInner, ringCenter;
        MeshRenderer mrOuter, mrInner, mrCenter;
        Material matSnap, matJump, matArc;
        readonly Transform[] arcPts = new Transform[ArcDots];
        readonly MeshRenderer[] arcMrs = new MeshRenderer[ArcDots];
        static AudioClip snapClip;

        public bool IsJumping => jumping;
        public bool IsAiming => gesture.SnapAimSide >= 0 || gesture.JumpAiming || deskJumpAiming;
        public Vector3 CurrentSpot => smoothSpot;

        void Start()
        {
            if (!origin) origin = transform;
            if (!cam) cam = Camera.main;
            BuildVisuals();
            EnsureSnapClip();
        }

        void OnDestroy()
        {
            if (visRoot) Destroy(visRoot.gameObject);
            if (matSnap) Destroy(matSnap);
            if (matJump) Destroy(matJump);
            if (matArc) Destroy(matArc);
        }

        /// <summary>生成清脆响指 + 空间微震程序音效（无需外部文件，真机即响）</summary>
        static void EnsureSnapClip()
        {
            if (snapClip) return;
            const int sr = 24000, len = 7200; // 0.30s
            var data = new float[len];
            var rng = new System.Random(1221);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                // 前 18ms 清脆指尖弹击（2.6kHz + 4.4kHz 瞬态 + 宽带瞬态噪）
                float clickEnv = Mathf.Exp(-t * 170f);
                float click = (Mathf.Sin(t * 2f * Mathf.PI * 2650f) * 0.55f
                             + Mathf.Sin(t * 2f * Mathf.PI * 4300f) * 0.35f
                             + ((float)rng.NextDouble() * 2f - 1f) * 0.45f) * clickEnv;
                // 随后的短促空间折跃低频回弹（120Hz → 68Hz 扫频，约 0.22s）
                float subEnv = t > 0.012f ? Mathf.Exp(-(t - 0.012f) * 14f) * Mathf.Clamp01((t - 0.012f) / 0.015f) : 0f;
                float sub = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(135f, 65f, Mathf.Clamp01(t / 0.2f))) * 0.55f * subEnv;
                data[i] = Mathf.Clamp((click * 0.9f + sub * 0.7f), -0.95f, 0.95f);
            }
            snapClip = AudioClip.Create("sfx_finger_snap", len, 1, sr, false);
            snapClip.SetData(data, 0);
        }

        /// <summary>生成精致平贴地面的双面细光环（内半径 rIn ~ 外半径 1.0），告别粗重圆管</summary>
        static Mesh FlatRingMesh(int seg, float rIn)
        {
            var v = new Vector3[seg * 2];
            var tri = new int[seg * 6];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                v[i * 2] = new Vector3(c * rIn, 0f, s * rIn);
                v[i * 2 + 1] = new Vector3(c, 0f, s);
                int n = (i + 1) % seg;
                int b = i * 6;
                // 绕序朝 +Y（Unity 左手系俯视可见，正面朝上贴地）
                tri[b] = i * 2; tri[b + 1] = n * 2 + 1; tri[b + 2] = i * 2 + 1;
                tri[b + 3] = i * 2; tri[b + 4] = n * 2; tri[b + 5] = n * 2 + 1;
            }
            var m = new Mesh { name = "LocoFlatRing" };
            m.SetVertices(v); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        void BuildVisuals()
        {
            var sh = Shader.Find("Monster/CityGlowAdd") ?? Shader.Find("Monster/ComicCard") ?? Shader.Find("Universal Render Pipeline/Unlit");
            matSnap = new Material(sh) { name = "LocoSnapMat", color = new Color(0.28f, 0.94f, 1f, 0.85f), renderQueue = 3040 };
            matJump = new Material(sh) { name = "LocoJumpMat", color = new Color(1f, 0.78f, 0.22f, 0.82f), renderQueue = 3040 };
            matArc = new Material(sh) { name = "LocoArcMat", color = new Color(1f, 0.86f, 0.36f, 0.72f), renderQueue = 3038 };

            visRoot = new GameObject("VrLocomotionVis").transform;
            var ringMesh = FlatRingMesh(40, 0.87f);
            var innerRingMesh = FlatRingMesh(32, 0.80f);
            var dotMesh = FxBatch.Drop();

            GameObject MakeRing(string n, Mesh m, out MeshRenderer mr)
            {
                var g = new GameObject(n); g.transform.SetParent(visRoot, false);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterial = matSnap;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return g;
            }

            ringOuter = MakeRing("RingOuter", ringMesh, out mrOuter).transform;
            ringInner = MakeRing("RingInner", innerRingMesh, out mrInner).transform;
            ringCenter = MakeRing("RingCenter", dotMesh, out mrCenter).transform;

            for (int i = 0; i < ArcDots; i++)
            {
                var g = MakeRing("ArcDot_" + i, dotMesh, out arcMrs[i]);
                arcMrs[i].sharedMaterial = matArc;
                arcPts[i] = g.transform;
                g.SetActive(false);
            }
            visRoot.gameObject.SetActive(false);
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
                if (!jumping) { gesture.Reset(); deskJumpAiming = false; SetVisActive(false); }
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
                    view.PowText(Loc.T("可走动 · 打响指瞬移 · 双手举眼前放下跳跃"),
                        cam.transform.position + cam.transform.forward * 0.62f + Vector3.down * 0.12f,
                        new Color(0.45f, 0.96f, 1f), 2.8f, 10, 1.8f);
                }
            }

            // 1) 若正在跳跃抛物线飞行中：推进位置与舒适暗角
            if (jumping)
            {
                TickJumpFlight(dt);
                return;
            }

            // 2) 读取手势输入（优先真机手追）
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

            var ev = gesture.Step(dt, cam.transform.position, cam.transform.forward, L, R, heldL, heldR, inWave, false);

            // 3) 响应手势触发
            if (ev == LocoGestureEvent.SnapTrigger)
            {
                var spot = ComputeLandingPoint(gazeRay, SnapMinDist, SnapMaxDist, false, out bool clamped);
                ExecuteSnap(spot, gesture.LastSnapSide == 0 ? L : R, clamped);
                SetVisActive(false); hasSmoothSpot = false;
                return;
            }
            if (ev == LocoGestureEvent.JumpLaunch)
            {
                var spot = ComputeLandingPoint(gazeRay, JumpMinDist, JumpMaxDist, true, out bool clamped);
                StartJump(spot, clamped);
                SetVisActive(false); hasSmoothSpot = false;
                return;
            }

            // 4) 瞄准预警可视化（响指落点环 / 摆臂跳跃落点环 + 抛物线虚线弧）
            bool showJump = gesture.JumpAiming || deskJumpAiming;
            bool showSnap = !showJump && gesture.SnapAimSide >= 0;
            if (showJump || showSnap)
            {
                var raw = ComputeLandingPoint(gazeRay, showJump ? JumpMinDist : SnapMinDist, showJump ? JumpMaxDist : SnapMaxDist, showJump, out bool clamped);
                smoothSpot = hasSmoothSpot ? Vector3.Lerp(smoothSpot, raw, 1f - Mathf.Exp(-dt * 16f)) : raw;
                hasSmoothSpot = true; lastClamped = clamped;

                UpdateAimVisuals(showJump, smoothSpot);

                // 手部轻微聚能反馈
                if (handView)
                {
                    if (showJump) handView.Surge("both", 0.35f);
                    else handView.Surge(gesture.SnapAimSide == 0 ? "left" : "right", 0.35f);
                }
                // 落点顶到可玩区边界时，轻闪屏障告知“最远到这里”
                if (clamped && Time.time > boundaryPingCd && game.barrier != null)
                {
                    boundaryPingCd = Time.time + 0.55f;
                    var bp = game.barrier.Foot(smoothSpot); bp.y = cam.transform.position.y - 0.15f;
                    view.BarrierTouch(bp, 0.45f, false);
                }
            }
            else
            {
                hasSmoothSpot = false;
                SetVisActive(false);
            }
        }

        // ── 桌面调试快捷触发（仅编辑器 DeskSim 使用，真机不触发）──
        public void DebugTriggerSnap(Ray gaze)
        {
            if (!VrLevels.On || jumping || game == null) return;
            var spot = ComputeLandingPoint(gaze, SnapMinDist, SnapMaxDist, false, out bool clamped);
            ExecuteSnap(spot, null, clamped);
        }
        public void DebugSetJumpAim(bool aiming, Ray gaze)
        {
            if (!VrLevels.On || jumping || game == null) return;
            if (aiming)
            {
                deskJumpAiming = true;
                var raw = ComputeLandingPoint(gaze, JumpMinDist, JumpMaxDist, true, out bool clamped);
                smoothSpot = hasSmoothSpot ? Vector3.Lerp(smoothSpot, raw, 0.45f) : raw;
                hasSmoothSpot = true; lastClamped = clamped;
                UpdateAimVisuals(true, smoothSpot);
            }
            else if (deskJumpAiming)
            {
                deskJumpAiming = false;
                var spot = ComputeLandingPoint(gaze, JumpMinDist, JumpMaxDist, true, out bool clamped);
                StartJump(spot, clamped);
                SetVisActive(false); hasSmoothSpot = false;
            }
        }

        void UpdateAimVisuals(bool isJump, Vector3 spot)
        {
            SetVisActive(true);
            float t = Time.time;
            float gy = game.city.zones.Count > 0 ? game.city.zones[0].origin.y : 0.75f;
            var p = new Vector3(spot.x, gy + 0.008f, spot.z);

            var mat = isJump ? matJump : matSnap;
            mrOuter.sharedMaterial = mat; mrInner.sharedMaterial = mat; mrCenter.sharedMaterial = mat;

            float pulse = 1f + 0.05f * Mathf.Sin(t * (isJump ? 5f : 7f));
            float baseR = isJump ? 0.26f : 0.18f;
            ringOuter.position = p; ringOuter.rotation = Quaternion.Euler(0, t * (isJump ? 28f : 48f), 0);
            ringOuter.localScale = new Vector3(baseR * pulse, 1f, baseR * pulse);

            ringInner.position = p + Vector3.up * 0.002f; ringInner.rotation = Quaternion.Euler(0, -t * 36f, 0);
            ringInner.localScale = new Vector3(baseR * 0.56f, 1f, baseR * 0.56f);

            ringCenter.position = p + Vector3.up * 0.012f;
            ringCenter.localScale = Vector3.one * (isJump ? 0.022f : 0.018f);

            // 跳跃蓄力时显示从脚前到落点的优雅抛物线虚线弧
            var start = new Vector3(cam.transform.position.x, gy + 0.04f, cam.transform.position.z);
            float scroll = Mathf.Repeat(t * 1.6f, 1f / ArcDots);
            for (int i = 0; i < ArcDots; i++)
            {
                if (!arcPts[i]) continue;
                arcPts[i].gameObject.SetActive(isJump);
                if (!isJump) continue;
                float u = Mathf.Clamp01((i + 0.5f) / ArcDots + scroll * 0.6f);
                var pt = Vector3.Lerp(start, p, u);
                pt.y += 4f * (JumpArcH + 0.08f) * u * (1f - u);
                arcPts[i].position = pt;
                float s = Mathf.Lerp(0.014f, 0.024f, Mathf.Sin(u * Mathf.PI));
                arcPts[i].localScale = Vector3.one * s;
            }
        }

        /// <summary>
        /// 计算可玩区内安全落点：严格限距（响指 ≤0.90m、跳跃 ≤1.15m）、钳制在 VrBarrier 安全边界内、跳跃路径遇护盾塔拦截停在盾前、避开深海与完整高楼内部。
        /// </summary>
        public Vector3 ComputeLandingPoint(Ray gaze, float minDist, float maxDist, bool isJump, out bool clampedByBarrier)
        {
            clampedByBarrier = false;
            var z = game.city.zones.Count > 0 ? game.city.zones[0] : null;
            float gy = z != null ? z.origin.y : 0.75f;
            var head = cam.transform.position;
            var headXZ = new Vector3(head.x, gy, head.z);

            var dirFlat = new Vector3(gaze.direction.x, 0, gaze.direction.z);
            dirFlat = dirFlat.sqrMagnitude > 1e-4f ? dirFlat.normalized : Vector3.forward;

            // 视线与城地面求交；平视或仰视时默认按该方式最大步距的 85% 沿水平视线投射
            Vector3 desired;
            if (gaze.direction.y < -0.06f)
            {
                float tHit = (gy - gaze.origin.y) / gaze.direction.y;
                if (tHit > 0.1f && tHit < 15f)
                {
                    desired = gaze.GetPoint(tHit);
                    desired.y = gy;
                }
                else desired = headXZ + dirFlat * (maxDist * 0.85f);
            }
            else desired = headXZ + dirFlat * (maxDist * 0.85f);

            var delta = desired - headXZ; delta.y = 0;
            float dist = delta.magnitude;
            if (dist < 1e-3f) delta = dirFlat * minDist;
            else delta = delta.normalized * Mathf.Clamp(dist, minDist, maxDist);

            var cand = headXZ + delta;

            // 0) 实体跳跃路径护盾拦截：途中若直撞带护盾的封印塔或总部大楼，自动停在护盾前方，绝不穿盾飞过去
            if (isJump)
            {
                var path = cand - headXZ; float pathLen = path.magnitude;
                if (pathLen > 0.05f)
                {
                    var pDir = path / pathLen;
                    float stopLen = pathLen;
                    foreach (var b in game.city.buildings)
                    {
                        if (b.h <= 0 || !game.HasShield(b)) continue;
                        var toB = b.Base - headXZ; toB.y = 0;
                        float along = Vector3.Dot(toB, pDir);
                        if (along <= 0.08f || along >= stopLen) continue;
                        float perp = (toB - pDir * along).magnitude;
                        float shieldR = Mathf.Max(b.fw, b.fd) * 0.55f + 0.16f;
                        if (perp < shieldR)
                            stopLen = Mathf.Min(stopLen, Mathf.Max(minDist * 0.7f, along - shieldR - 0.06f));
                    }
                    if (stopLen < pathLen - 0.02f) cand = headXZ + pDir * stopLen;
                }
            }

            // 1) 严格限制在 VrBarrier 可玩区内（留 22% 边缘呼吸余量，落地视野清爽不立刻贴脸亮屏障，再迈步才触发屏障提醒）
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

            // 2) 港口关不落进深海区（停在岸边陆地内 0.16m）
            if (z != null && z.harbor && z.waterRows > 0)
            {
                var rel = cand - z.origin;
                float a = Vector3.Dot(rel, z.u), b = Vector3.Dot(rel, z.v);
                float maxLandV = (z.h - z.waterRows * z.cell * VrLevels.K) - 0.16f;
                if (b > maxLandV) cand = z.origin + z.u * a + z.v * Mathf.Max(0.2f, maxLandV);
            }

            // 3) 避开完整高楼中心（防止传送/跳进楼体内部穿模）：如命中完整高楼则螺旋微移到最近街面/空地
            if (InsideTallBuilding(cand, gy))
            {
                var backDir = (headXZ - cand); backDir.y = 0;
                backDir = backDir.sqrMagnitude > 1e-4f ? backDir.normalized : -dirFlat;
                var sideDir = Vector3.Cross(Vector3.up, backDir);
                bool found = false;
                for (float r = 0.16f; r <= 0.72f && !found; r += 0.14f)
                {
                    for (int k = 0; k < 8; k++)
                    {
                        float ang = k * Mathf.PI * 0.25f;
                        var probe = cand + (backDir * Mathf.Cos(ang) + sideDir * Mathf.Sin(ang)) * r;
                        if (game.barrier != null && game.barrier.F(probe) > 0.87f) continue;
                        if (!InsideTallBuilding(probe, gy)) { cand = probe; found = true; break; }
                    }
                }
            }

            cand.y = gy;
            return cand;
        }

        bool InsideTallBuilding(Vector3 p, float gy)
        {
            if (game == null || game.city == null) return false;
            const float pad = 0.12f;
            foreach (var b in game.city.buildings)
            {
                if (b.h <= 0) continue;
                float topY = MonsterGame.TopOf(b).y;
                if (topY < gy + 0.32f) continue;   // 很矮的废墟/小房可以直接跨站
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

        void ExecuteSnap(Vector3 spot, HandIn snapHand, bool clamped)
        {
            float gy = game.city.zones.Count > 0 ? game.city.zones[0].origin.y : 0.75f;
            var oldHead = cam.transform.position;
            var oldFoot = new Vector3(oldHead.x, gy + 0.01f, oldHead.z);
            var delta = new Vector3(spot.x - oldHead.x, 0f, spot.z - oldHead.z);

            // 1) 极短舒适暗角闪过 + 响指清脆声 + 指尖火花
            hurt?.SetComfortVignette(0.68f);
            if (snapClip) AudioSource.PlayClipAtPoint(snapClip, snapHand != null ? snapHand.palm : oldHead, 0.85f);
            if (snapHand != null)
            {
                view.AddDust(snapHand.middleTip, 0.03f);
                view.FxStreak(snapHand.thumbTip, 0.016f, 0.14f, new Color(0.45f, 0.98f, 1f, 0.9f));
                handView?.Flash(snapHand.side);
            }
            view.AddDust(oldFoot, 0.07f);

            // 2) 平移 XR Origin（完全保留玩家真实站位偏移与真实身高，不旋转视角）
            origin.position += delta;

            // 3) 落点波纹与边界反馈
            view.AddDust(new Vector3(spot.x, gy + 0.01f, spot.z), 0.10f);
            if (clamped && game.barrier != null)
            {
                var bp = game.barrier.Foot(spot); bp.y = cam.transform.position.y - 0.15f;
                view.BarrierTouch(bp, 0.6f, false);
            }
            game.Emit(new Ev { type = "move_snap", pos = spot });
            PlayerPrefs.SetInt("monster.vr.tip.loco", 1);
            Debug.Log($"[怪兽][移动] 响指瞬移：{delta.magnitude:0.00}m → ({spot.x:0.00}, {spot.z:0.00})");
        }

        void StartJump(Vector3 spot, bool clamped)
        {
            float gy = game.city.zones.Count > 0 ? game.city.zones[0].origin.y : 0.75f;
            var oldHead = cam.transform.position;
            var delta = new Vector3(spot.x - oldHead.x, 0f, spot.z - oldHead.z);

            jumping = true; jumpT = 0f;
            jumpStartOrigin = origin.position;
            jumpEndOrigin = origin.position + delta;
            jumpStartWorld = new Vector3(oldHead.x, gy, oldHead.z);
            jumpLandWorld = new Vector3(spot.x, gy, spot.z);
            jumpTouchedIds.Clear();

            // 起跳预警反馈：蹬地声 + 原地扬尘 + 双爪能量脉冲
            MonsterAudio.Play("sfx_whoosh", oldHead, 0.75f, 0.72f);
            view.AddDust(new Vector3(oldHead.x, gy + 0.01f, oldHead.z), 0.13f);
            handView?.Flash("both");
            hurt?.SetComfortVignette(0.55f);

            if (clamped && game.barrier != null)
            {
                var bp = game.barrier.Foot(spot); bp.y = cam.transform.position.y - 0.15f;
                view.BarrierTouch(bp, 0.6f, false);
            }
            Debug.Log($"[怪兽][移动] 巨兽蓄力起跳：{delta.magnitude:0.00}m → ({spot.x:0.00}, {spot.z:0.00})");
        }

        void TickJumpFlight(float dt)
        {
            jumpT += dt / JumpDur;
            float u = Mathf.Clamp01(jumpT);
            // 缓入缓出水平位移 + 平滑低弧抛物线抬高（兼顾腾空体感与零晕动）
            float e = u * u * (3f - 2f * u);
            float arc = 4f * JumpArcH * u * (1f - u);
            var p = Vector3.Lerp(jumpStartOrigin, jumpEndOrigin, e);
            p.y = jumpStartOrigin.y + arc;
            origin.position = p;

            // 12-21 跳跃途经建筑真实物理反馈：
            //   · 矮于巨兽腾空弧线的建筑：从头顶掠过，楼顶激起一圈风压扬尘（楼保持完好，真跨过去）
            //   · 高过腾空弧线且挡在航线上的无盾高楼：擦撞削断突出楼顶，崩出碎块与轰鸣（绝不幽灵穿墙）
            if (u > 0.12f && u < 0.88f)
            {
                var curXZ = Vector3.Lerp(jumpStartWorld, jumpLandWorld, e);
                float gy = jumpLandWorld.y;
                float clearH = gy + 0.18f + arc * 1.15f;   // 巨兽跃起脚底掠过高度
                var jumpDir = jumpLandWorld - jumpStartWorld; jumpDir.y = 0;
                jumpDir = jumpDir.sqrMagnitude > 1e-4f ? jumpDir.normalized : Vector3.forward;
                foreach (var b in game.city.buildings)
                {
                    if (b.h <= 0 || jumpTouchedIds.Contains(b.id)) continue;
                    var d = curXZ - b.Base; d.y = 0;
                    float rHit = Mathf.Max(b.fw, b.fd) * 0.45f + 0.12f;
                    if (d.sqrMagnitude > rHit * rHit) continue;
                    jumpTouchedIds.Add(b.id);
                    var top = MonsterGame.TopOf(b);
                    if (game.HasShield(b)) continue;
                    if (top.y > clearH)
                    {
                        // 挡路超高楼：擦撞削顶（横推削断突出楼层）
                        game.SmashBuilding(b, top - Vector3.up * 0.04f, jumpDir * 1.9f + Vector3.down * 0.2f);
                        view.AddDust(top, 0.12f);
                    }
                    else
                    {
                        // 矮楼：巨兽从楼顶飞掠，下洗风压在屋顶激起一圈灰尘波纹
                        view.AddDust(top + Vector3.up * 0.01f, 0.08f);
                    }
                }
            }

            // 腾空全程保持温和舒适暗角锁定周边视流
            hurt?.SetComfortVignette(0.52f * Mathf.Sin(u * Mathf.PI) + 0.18f);

            if (jumpT >= 1f)
            {
                jumping = false;
                origin.position = jumpEndOrigin;
                OnJumpLand();
            }
        }

        void OnJumpLand()
        {
            // 沉重着陆轰鸣 + 脚下扬尘冲击波 + 脚边矮楼踩塌/震损 + 震飞民用车
            MonsterAudio.Play("sfx_land", jumpLandWorld, 0.92f, 0.78f);
            view.AddDust(jumpLandWorld + Vector3.up * 0.01f, 0.22f);
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3f;
                view.AddDust(jumpLandWorld + new Vector3(Mathf.Cos(a), 0.02f, Mathf.Sin(a)) * 0.16f, 0.09f);
            }
            // 落脚紧邻（≤24cm）的无盾矮楼/设施受踩踏冲击损毁一层，绝不穿进完整楼体
            foreach (var b in game.city.buildings)
            {
                if (b.h <= 0 || game.HasShield(b) || b.kind == BuildingKind.Tower) continue;
                var d = b.Base - jumpLandWorld; d.y = 0;
                float rFoot = Mathf.Max(b.fw, b.fd) * 0.45f + 0.14f;
                if (d.sqrMagnitude < rFoot * rFoot)
                {
                    var top = MonsterGame.TopOf(b);
                    game.SmashBuilding(b, top, Vector3.down * 1.8f);
                }
            }
            // 震开脚边民用车并留下落地裂痕（不伤玩家、不误伤岸桥）
            view.JumpLandShock(jumpLandWorld);
            game.Emit(new Ev { type = "move_jump", pos = jumpLandWorld });
            PlayerPrefs.SetInt("monster.vr.tip.loco", 1);
        }
    }
}
