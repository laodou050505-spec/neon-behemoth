// 头显输入：PICO 手部追踪 + 眼动 → MonsterGame 的 GameInput。读法照《将军沙盘》MRInput（真机验证过）：
// 捏合 = 拇指食指尖距离（开 4.0cm / 松 5.5cm）且中无名小指至少一根没握死（握拳、自然蜷着不算捏）；
// 追踪丢 0.15 秒内保持上一帧（12-09：捏着 / 握着时延长到 0.5 秒，位置按丢之前的速度往前推、速度慢慢衰减）；眼动拿不到（未校准 / 眨眼）时退回头部朝向。
// 12-09 改版方案（PICO 反馈：快速移动虚拟手不跟手、手小的人捏不准）：
//   · 捏合阈值按手的大小换算：手掌长（腕 → 中指根）÷ 8.8cm 当比例（0.78～1.25），开 4.0cm / 松 5.5cm 都乘它；
//   · 渲染前（Application.onBeforeRender）再读一次关节，只更新画手用的关节和“这一帧手挪了多少”（LateShift），不改捏合等判定 ——
//     画面上的手和拿着的东西少落后一帧；再按掌心速度往前预测 10ms（慢的时候不预测，免得停手时冲过头）
// 手的位置：捏着时用捏合点（抓东西），否则用掌心（拍楼）；速度是掌心位置的平滑差分（拍 / 扔都看它）。
using System.Collections.Generic;
using ByteDance.PICO.XR;
using UnityEngine;
using UnityEngine.XR;

namespace Monster.Game
{
    public class MonsterInput : MonoBehaviour
    {
        public Camera cam;
        public Transform origin;
        public float gazeSmoothing = 0.035f;
        const float PinchOn = 0.04f, PinchOff = 0.055f, LostGrace = 0.15f, HoldGrace = 0.5f, VelSmooth = 0.04f, PalmRef = 0.088f, Predict = 0.010f;
        /// <summary>渲染前重读后，每只手（0 左 1 右）相对这一帧判定用的位置挪了多少（世界坐标）；表现层拿它把手里的东西一起挪</summary>
        public readonly Vector3[] LateShift = new Vector3[2];
        public event System.Action LateHands;

        public bool Active => XRSettings.isDeviceActive && cam;
        public bool EyeTracked { get; private set; }
        public Ray Gaze { get; private set; }
        public readonly HandIn left = new() { side = "left" }, right = new() { side = "right" };
        /// <summary>给表现层画手用：每只手 26 个关节的世界坐标（没追踪到时为 null）</summary>
        public Vector3[] jointsL, jointsR;
        public float[] radL = new float[26], radR = new float[26];   // 关节半径（PICO 给的，巨兽之手按它定粗细）
        public string Diag { get; private set; } = "";

        HandJointLocations locs = new() { jointLocations = new HandJointLocation[(int)HandJoint.JointMax] };
        EyeTrackingData eye = new() { eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount] };
        bool eyeStarted, eyeTried;
        readonly bool[] pinch = new bool[2], grip = new bool[2];
        readonly float[] lostT = { -9f, -9f }, tipDist = { 9f, 9f };
        readonly Vector3[] lastPalm = new Vector3[2];
        readonly bool[] hasLast = new bool[2];
        Vector3 gazeDir; float diagT;
        readonly GameInput gi = new() { hands = new List<HandIn>() };

        void OnDisable()
        {
            if (eyeStarted) { var stop = new EyeTrackingStopInfo(); PXR_MotionTracking.StopEyeTracking(ref stop); eyeStarted = false; eyeTried = false; }
        }

        Vector3 World(Vector3 p) => origin ? origin.TransformPoint(p) : p;
        Quaternion WorldRot(Quaternion q) => origin ? origin.rotation * q : q;

        bool ReadHand(HandType type, int side, HandIn h, ref Vector3[] joints)
        {
            if (!PXR_HandTracking.GetJointLocations(type, ref locs) || locs.isActive == 0 || locs.jointLocations == null) return false;
            const ulong need = (ulong)HandLocationStatus.PositionValid;
            bool Ok(HandJoint j) => ((ulong)locs.jointLocations[(int)j].locationStatus & need) != 0;
            if (!(Ok(HandJoint.JointWrist) && Ok(HandJoint.JointThumbTip) && Ok(HandJoint.JointIndexTip))) return false;
            joints ??= new Vector3[(int)HandJoint.JointMax];
            var rad = side == 0 ? radL : radR;
            for (int i = 0; i < joints.Length; i++) { joints[i] = World(locs.jointLocations[i].pose.Position.ToVector3()); rad[i] = locs.jointLocations[i].radius; }
            var J = joints;
            Vector3 P(HandJoint j) => J[(int)j];
            var wrist = P(HandJoint.JointWrist); var thumb = P(HandJoint.JointThumbTip);
            var tips = new[] { P(HandJoint.JointIndexTip), P(HandJoint.JointMiddleTip), P(HandJoint.JointRingTip), P(HandJoint.JointLittleTip) };
            var prox = new[] { P(HandJoint.JointIndexProximal), P(HandJoint.JointMiddleProximal), P(HandJoint.JointRingProximal), P(HandJoint.JointLittleProximal) };
            int ext = 0, curled = 0;
            float indexExt = 0, middleExt = 0; bool ringCurled = false, littleCurled = false;
            for (int i = 0; i < 4; i++)
            {
                float r = Vector3.Distance(tips[i], wrist) / Mathf.Max(1e-3f, Vector3.Distance(prox[i], wrist));
                if (i == 0) indexExt = r; else if (i == 1) middleExt = r;
                if (r > 1.45f) ext++;
                if (r < 1.22f) { curled++; if (i == 2) ringCurled = true; if (i == 3) littleCurled = true; }
            }
            float d = Vector3.Distance(thumb, tips[0]);
            tipDist[side] = d; h.pinchD = d;
            // 手的大小：手掌长（腕 → 中指根）相对成年人平均 8.8cm 的比例，慢慢跟（单帧抖动不影响）
            float palmLen = Vector3.Distance(wrist, prox[1]);
            if (palmLen > 0.04f && palmLen < 0.14f) h.scale = Mathf.Lerp(h.scale, HandScale(palmLen), 0.05f);
            // 11-11 用户：捏经常拿不起来 —— 原来还要求“至少一根别的手指伸直”，整只手握过去就判不成。去掉；另加“握”（四指里三根以上蜷起来）
            pinch[side] = PinchNext(pinch[side], d, h.scale);
            grip[side] = grip[side] ? curled >= 2 : curled >= 3;
            h.grip = grip[side];
            var palm = (wrist + prox[0] + prox[1] + prox[3]) * 0.25f;
            // 速度：掌心位置差分，再做一阶平滑（单帧追踪抖动不会被当成猛拍）
            float dt = Mathf.Max(1e-3f, Time.deltaTime);
            if (hasLast[side])
            {
                var v = (palm - lastPalm[side]) / dt;
                float k = 1f - Mathf.Exp(-dt / VelSmooth);
                h.vel = Vector3.Lerp(h.vel, v, k);
            }
            else h.vel = Vector3.zero;
            lastPalm[side] = palm; hasLast[side] = true;
            h.present = true; h.coasting = false; h.pinch = pinch[side]; h.open = ext >= 3;
            h.opened = ext >= 3 || (curled <= 1 && !pinch[side]);   // 张开（或至少没蜷）的手 —— 玩法层据此记时间：握拳抓东西要“刚张开过、再合上”才算（见 MonsterGame.TickHands）
            // 抓取点：捏 = 拇指食指之间；握 = 四指指尖和掌心的中间（手心里）
            h.pos = pinch[side] ? (thumb + tips[0]) * 0.5f : grip[side] ? (palm + (tips[1] + tips[2]) * 0.5f) * 0.5f : palm;
            // 手心法线：食指根、小指根相对手腕的叉乘（左手手心方向 = cross，右手相反；纯几何，和坐标系手性无关）
            var cr = Vector3.Cross(prox[0] - wrist, prox[3] - wrist).normalized;
            h.palm = palm; h.palmN = side == 0 ? cr : -cr;
            h.wrist = wrist; h.fwd = (P(HandJoint.JointMiddleProximal) - wrist).normalized;   // 手指方向（腕 → 中指根）：能量波掌心相对时按它定方向
            // 12-21 响指/跳跃手势所需的指尖特征
            h.hasFingerTips = true;
            h.thumbTip = thumb; h.indexTip = tips[0]; h.middleTip = tips[1]; h.ringTip = tips[2]; h.littleTip = tips[3];
            h.middleDist = Vector3.Distance(thumb, tips[1]);
            h.middlePalmDist = Vector3.Distance(tips[1], palm);
            h.indexExt = indexExt; h.middleExt = middleExt; h.ringCurled = ringCurled; h.littleCurled = littleCurled;
            if (h.pts == null || h.pts.Length < 12) h.pts = new Vector3[12];
            h.pts[0] = palm; h.pts[1] = thumb; h.pts[2] = tips[0]; h.pts[3] = tips[1]; h.pts[4] = tips[2]; h.pts[5] = tips[3]; h.pts[6] = P(HandJoint.JointIndexIntermediate);
            // 11-13 用户：握拳砸下去要和往下拍一样 —— 握拳时指尖都缩在手心里，真正先碰到东西的是拳面（四个指根关节）和拳底（小指一侧的掌缘）：
            // 握着拳的时候把这几处也算成接触点（直拳、砸拳、手刀都靠它们）；张开手时不加（免得伸手去拿楼时手背蹭到旁边的楼）
            for (int i = 0; i < 4; i++) h.pts[7 + i] = prox[i];
            h.pts[11] = (prox[3] + wrist) * 0.5f;
            h.nPts = h.grip ? 12 : 7;
            return true;
        }

        void OnEnable() { Application.onBeforeRender += LateRead; }
        void OnDestroy() { Application.onBeforeRender -= LateRead; }
        HandJointLocations lateLocs = new() { jointLocations = new HandJointLocation[(int)HandJoint.JointMax] };
        /// <summary>渲染前重读关节：只挪画手用的关节（jointsL / jointsR），算出这一帧手又挪了多少（LateShift），再按速度预测一点</summary>
        void LateRead()
        {
            LateShift[0] = LateShift[1] = Vector3.zero;
            if (!Active || readFrame != Time.frameCount) return;
            bool any = false;
            for (int side = 0; side < 2; side++)
            {
                var h = side == 0 ? left : right; var J = side == 0 ? jointsL : jointsR;
                if (!h.present || h.coasting || J == null) continue;
                if (!PXR_HandTracking.GetJointLocations(side == 0 ? HandType.HandLeft : HandType.HandRight, ref lateLocs) || lateLocs.isActive == 0 || lateLocs.jointLocations == null) continue;
                if (((ulong)lateLocs.jointLocations[(int)HandJoint.JointWrist].locationStatus & (ulong)HandLocationStatus.PositionValid) == 0) continue;
                var wNew = World(lateLocs.jointLocations[(int)HandJoint.JointWrist].pose.Position.ToVector3());
                float sp = h.vel.magnitude;
                var pred = sp > 0.5f ? h.vel * (Predict * Mathf.Clamp01((sp - 0.5f) / 0.5f)) : Vector3.zero;   // 慢的时候不预测
                var shift = wNew - J[(int)HandJoint.JointWrist] + pred;
                if (shift.sqrMagnitude > 0.15f * 0.15f) continue;   // 一帧挪 15cm 以上多半是追踪跳了：不跟
                for (int i = 0; i < J.Length; i++) J[i] = World(lateLocs.jointLocations[i].pose.Position.ToVector3()) + pred;
                LateShift[side] = shift; any = true;
            }
            if (any) LateHands?.Invoke();
        }

        bool ReadEye(out Ray ray)
        {
            ray = default;
            if (!eyeTried)
            {
                eyeTried = true;
                var start = new EyeTrackingStartInfo { needCalibration = 0, mode = EyeTrackingMode.PXR_ETM_BOTH };
                eyeStarted = PXR_MotionTracking.StartEyeTracking(ref start) == 0;
            }
            if (!eyeStarted) return false;
            var info = new EyeTrackingDataGetInfo { displayTime = 0, flags = EyeTrackingDataGetFlags.PXR_EYE_POSITION | EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION };
            if (PXR_MotionTracking.GetEyeTrackingData(ref info, ref eye) != 0 || eye.eyeDatas == null) return false;
            var cmb = eye.eyeDatas[(int)PerEyeUsage.Combined];
            if (cmb.isPoseValid == 0) return false;
            if (cmb.isOpennessValid != 0 && cmb.openness < 0.2f) return false;
            var o = new Vector3(cmb.pose.position.x, cmb.pose.position.y, -cmb.pose.position.z);
            var q = new Quaternion(cmb.pose.orientation.x, cmb.pose.orientation.y, -cmb.pose.orientation.z, -cmb.pose.orientation.w);
            ray = new Ray(World(o), (WorldRot(q) * Vector3.forward).normalized);
            return true;
        }

        // ── 纯计算的小规则（不碰 PXR，编辑器边缘手势测试直接调）──
        /// <summary>手掌长（腕 → 中指根）换算成手的大小比例：成年人平均 8.8cm = 1，限制在 0.78～1.25</summary>
        public static float HandScale(float palmLen) => Mathf.Clamp(palmLen / PalmRef, 0.78f, 1.25f);
        /// <summary>捏合滞回：没捏着时拇指食指 4cm×比例 内算捏上，捏着时 5.5cm×比例 外才算松开</summary>
        public static bool PinchNext(bool was, float d, float scale) => was ? d < PinchOff * scale : d < PinchOn * scale;
        /// <summary>追踪丢了、手里还捏着东西：按丢之前的速度往前推一帧，速度按 0.12 秒衰减</summary>
        public static void Coast(HandIn h, Vector3[] joints, float dt)
        {
            var step = h.vel * dt; h.vel *= Mathf.Exp(-dt / 0.12f); h.coasting = true;
            h.pos += step; h.palm += step; h.wrist += step;
            if (h.hasFingerTips) { h.thumbTip += step; h.indexTip += step; h.middleTip += step; h.ringTip += step; h.littleTip += step; }
            if (h.pts != null) for (int i = 0; i < h.pts.Length; i++) h.pts[i] += step;
            if (joints != null) for (int i = 0; i < joints.Length; i++) joints[i] += step;
        }
        public static float GraceFor(bool closed) => closed ? HoldGrace : LostGrace;

        void Track(HandType type, int side, HandIn h, ref Vector3[] joints, bool handsOn)
        {
            float now = Time.time;
            if (handsOn && ReadHand(type, side, h, ref joints)) { lostT[side] = now; return; }
            // 丢一两帧：保持上一帧（不松开捏合）。捏着 / 握着（多半手里拿着东西、正在甩）丢得久一点也不松：
            // 最多 0.5 秒，期间位置按丢之前的速度往前推、速度按 0.12 秒衰减（快速挥手时追踪最容易丢，不能一丢就把楼扔了）
            bool closed = pinch[side] || grip[side];
            if (now - lostT[side] < GraceFor(closed))
            {
                if (closed) Coast(h, joints, Time.deltaTime);
                return;
            }
            h.present = false; h.pinch = false; h.grip = false; h.hasFingerTips = false; h.middleDist = 9; h.middlePalmDist = 9; pinch[side] = false; grip[side] = false; hasLast[side] = false; h.vel = Vector3.zero; joints = null;
        }

        /// <summary>每帧调用一次，返回给 MonsterGame.Tick 的输入</summary>
        int readFrame = -1;
        public GameInput Read()
        {
            if (readFrame == Time.frameCount) return gi;   // 同一帧多处调用（玩法 / 界面 / 漫画）只读一次，手速才不会被算成 0
            readFrame = Time.frameCount;
            gi.hands.Clear();
            if (!Active) { gi.hasHead = gi.hasGaze = false; return gi; }
            var t = cam.transform;
            bool handsOn = PXR_HandTracking.GetActiveInputDevice() == ActiveInputDevice.HandTrackingActive;
            Track(HandType.HandLeft, 0, left, ref jointsL, handsOn);
            Track(HandType.HandRight, 1, right, ref jointsR, handsOn);
            EyeTracked = ReadEye(out var e);
            var target = EyeTracked ? e : new Ray(t.position, t.forward);
            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.001f, gazeSmoothing));
            gazeDir = gazeDir == Vector3.zero ? target.direction : Vector3.Slerp(gazeDir, target.direction, k);
            Gaze = new Ray(target.origin, gazeDir.normalized);
            gi.hasHead = true; gi.headPos = t.position; gi.headFwd = t.forward;
            gi.hasGaze = true; gi.gaze = Gaze; gi.eyeGaze = EyeTracked;
            gi.hands.Add(left); gi.hands.Add(right);
            if (Time.time - diagT > 5f)
            {
                diagT = Time.time;
                Diag = $"L={(left.present ? (left.pinch ? "捏" : "开") : "无")} {tipDist[0] * 100:0.0}cm R={(right.present ? (right.pinch ? "捏" : "开") : "无")} {tipDist[1] * 100:0.0}cm 眼动={EyeTracked}";
                Debug.Log("[怪兽][输入] " + Diag);
            }
            return gi;
        }
    }
}
