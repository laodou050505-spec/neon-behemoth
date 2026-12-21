// 示范手（12-09 改版：示范手教学）：玩法关里，提示让你试哪一招，目标旁边就浮出一只（能量波是一双）半透明青色的巨兽之手，
// 循环演示这个动作 —— 往下拍楼、横扫楼顶、捏车甩出、环住楼往里一收拔起来、侧拍导弹、双手推能量波、按住暂停钮。
// 学会了（招式打勾）或提示换了就淡出。用的是巨兽之手同一个骨骼模型（HandView ghost 模式 + Monster/HandGhost 着色器），关节由 HandPoseLib 生成。
// 关键帧都在“演示坐标系”里写：原点 = 目标点，z = 从玩家指向目标的水平方向，y = 上；关键帧之间关节逐个插值（缓入缓出）。
// 每一招的关节在切换时一次算好（局部坐标），之后每帧只做变换和插值，不产生垃圾。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class DemoHand : MonoBehaviour
    {
        public MonsterGame game;
        /// <summary>截图验收：直接指定演示哪一招、在哪儿（null = 跟教程走）</summary>
        public static string DebugKey; public static Vector3 DebugAt; public static float DebugT = -1;   // DebugT ≥ 0：定在这一秒（截图）
        HandView hv; string key; float t, alpha; Vector3 at; bool hasAt;
        readonly Vector3[] bufL = new Vector3[26], bufR = new Vector3[26];

        struct K { public float t; public HandPoseLib.Pose pose; public Vector3 pos; public Quaternion rot; }
        class Clip { public float len; public K[] r, l; public Vector3[][] jr, jl; }
        static readonly Dictionary<string, Clip> clips = new();

        static K Key(float t, HandPoseLib.Pose p, float x, float y, float z, Quaternion r) => new K { t = t, pose = p, pos = new Vector3(x, y, z), rot = r };
        static readonly Quaternion Flat = Quaternion.identity;                                               // 手背朝上、手指朝前
        static readonly Quaternion Down30 = Quaternion.Euler(30, 0, 0);                                       // 手指朝前下
        static readonly Quaternion Side = Quaternion.LookRotation(Vector3.forward, Vector3.left);              // 手掌朝右（横扫）
        static readonly Quaternion SideL = Quaternion.LookRotation(Vector3.forward, Vector3.right);            // 手掌朝左（侧拍）
        static readonly Quaternion Glass = Quaternion.LookRotation(Vector3.right, Vector3.back);              // 像握杯子：手掌朝前、手指朝右、拇指朝上
        static readonly Quaternion Push = Quaternion.LookRotation(Vector3.up, Vector3.back);                  // 掌心朝前、手指朝上（推掌）
        const HandPoseLib.Pose O = HandPoseLib.Pose.Open, S = HandPoseLib.Pose.Slap, P = HandPoseLib.Pose.Pinch, F = HandPoseLib.Pose.Fist, R = HandPoseLib.Pose.Relaxed,
            SR = HandPoseLib.Pose.SnapReady, SF = HandPoseLib.Pose.SnapFlick;

        static Clip Make(string k)
        {
            var c = new Clip();
            switch (k)
            {
                case "smash":   // 手掌抬高 → 啪地拍到楼顶 → 停一下 → 收回
                    c.len = 2.2f; c.r = new[] { Key(0, O, 0, 0.2f, -0.07f, Flat), Key(0.55f, S, 0, 0.2f, -0.07f, Flat), Key(0.8f, S, 0, 0.03f, -0.07f, Flat), Key(1.35f, S, 0, 0.03f, -0.07f, Flat), Key(2.0f, O, 0, 0.2f, -0.07f, Flat) }; break;
                case "pause":   // 手掌慢慢按到按钮上、按住不放（约一秒）、再抬起
                    c.len = 2.6f; c.r = new[] { Key(0, O, 0, 0.13f, -0.065f, Flat), Key(0.5f, S, 0, 0.13f, -0.065f, Flat), Key(0.85f, S, 0, 0.018f, -0.065f, Flat), Key(1.95f, S, 0, 0.018f, -0.065f, Flat), Key(2.4f, O, 0, 0.13f, -0.065f, Flat) }; break;
                case "topple":  // 手竖起来，从左往右快速横扫楼的上半截
                    c.len = 2.2f; c.r = new[] { Key(0, O, -0.16f, -0.01f, -0.08f, Side), Key(0.5f, S, -0.16f, -0.01f, -0.08f, Side), Key(0.8f, S, 0.13f, -0.01f, -0.08f, Side), Key(1.3f, S, 0.13f, -0.01f, -0.08f, Side), Key(2.0f, O, -0.16f, 0.02f, -0.08f, Side) }; break;
                case "throw":   // 伸到车上方 → 捏住 → 往回提 → 往前甩、松手
                    c.len = 2.4f; c.r = new[] { Key(0, O, 0.01f, 0.13f, -0.1f, Down30), Key(0.5f, O, 0.01f, 0.035f, -0.105f, Down30), Key(0.8f, P, 0.01f, 0.035f, -0.105f, Down30), Key(1.25f, P, 0.01f, 0.16f, -0.16f, Flat), Key(1.5f, P, 0.01f, 0.21f, 0.04f, Flat), Key(1.62f, O, 0.01f, 0.22f, 0.08f, Flat), Key(2.2f, O, 0.01f, 0.22f, 0.08f, Flat) }; break;
                case "uproot":  // 像握杯子一样环住楼身 → 往里一收（握拳）→ 整栋提起来
                    c.len = 2.6f; c.r = new[] { Key(0, O, -0.075f, 0.09f, -0.07f, Glass), Key(0.55f, R, -0.075f, 0.0f, -0.05f, Glass), Key(1.0f, F, -0.07f, 0.0f, -0.045f, Glass), Key(1.6f, F, -0.07f, 0.13f, -0.045f, Glass), Key(2.3f, F, -0.07f, 0.13f, -0.045f, Glass) }; break;
                case "parry":   // 手竖着，从右往左一巴掌拍开飞来的导弹
                    c.len = 2.0f; c.r = new[] { Key(0, O, 0.17f, 0.02f, 0, SideL), Key(0.5f, S, 0.17f, 0.02f, 0, SideL), Key(0.72f, S, -0.1f, 0.04f, 0.02f, SideL), Key(1.2f, S, -0.1f, 0.04f, 0.02f, SideL), Key(1.8f, O, 0.17f, 0.02f, 0, SideL) }; break;
                case "wave":    // 双手张开、掌根并拢，从胸前往前推
                    c.len = 2.6f;
                    c.r = new[] { Key(0, O, 0.035f, -0.12f, -0.14f, Push), Key(0.6f, O, 0.03f, -0.11f, -0.12f, Push), Key(1.5f, O, 0.03f, -0.1f, 0.1f, Push), Key(2.2f, O, 0.03f, -0.1f, 0.1f, Push) };
                    c.l = new[] { Key(0, O, -0.035f, -0.12f, -0.14f, Push), Key(0.6f, O, -0.03f, -0.11f, -0.12f, Push), Key(1.5f, O, -0.03f, -0.1f, 0.1f, Push), Key(2.2f, O, -0.03f, -0.1f, 0.1f, Push) };
                    break;
                case "snap":    // 12-21 灭霸打响指：略侧转 30° 展示拇指中指贴紧蓄势 → 迅猛弹开（中指扣进掌心、拇指外弹）
                    c.len = 2.2f;
                    var snapRot = Quaternion.Euler(0, -28f, 0) * Push;
                    c.r = new[]
                    {
                        Key(0f, R, 0.06f, -0.05f, 0.02f, snapRot),
                        Key(0.45f, SR, 0.06f, -0.03f, 0.04f, snapRot),
                        Key(1.05f, SR, 0.06f, -0.03f, 0.04f, snapRot),
                        Key(1.18f, SF, 0.07f, -0.01f, 0.05f, snapRot),
                        Key(1.85f, SF, 0.07f, -0.01f, 0.05f, snapRot),
                        Key(2.15f, R, 0.06f, -0.05f, 0.02f, snapRot),
                    };
                    break;
                case "jump":    // 12-21 巨兽摆臂跳：双手分开（间距 32cm，与大招并拢完全区分）在视野正中抬起蓄力 → 同步利落向下摆臂起跳
                    c.len = 2.6f;
                    c.r = new[]
                    {
                        Key(0f, R, 0.16f, -0.16f, 0.04f, Flat),
                        Key(0.55f, O, 0.16f, -0.01f, 0.08f, Push),
                        Key(1.30f, O, 0.16f, 0.00f, 0.08f, Push),
                        Key(1.62f, R, 0.17f, -0.22f, 0.00f, Down30),
                        Key(2.15f, R, 0.17f, -0.22f, 0.00f, Down30),
                        Key(2.55f, R, 0.16f, -0.16f, 0.04f, Flat),
                    };
                    c.l = new[]
                    {
                        Key(0f, R, -0.16f, -0.16f, 0.04f, Flat),
                        Key(0.55f, O, -0.16f, -0.01f, 0.08f, Push),
                        Key(1.30f, O, -0.16f, 0.00f, 0.08f, Push),
                        Key(1.62f, R, -0.17f, -0.22f, 0.00f, Down30),
                        Key(2.15f, R, -0.17f, -0.22f, 0.00f, Down30),
                        Key(2.55f, R, -0.16f, -0.16f, 0.04f, Flat),
                    };
                    break;
                default: return null;
            }
            c.jr = Bake(c.r, false); c.jl = c.l != null ? Bake(c.l, true) : null;
            return c;
        }
        static Vector3[][] Bake(K[] ks, bool left)
        {
            var o = new Vector3[ks.Length][];
            for (int i = 0; i < ks.Length; i++) o[i] = HandPoseLib.Make(ks[i].pose, left, ks[i].pos, ks[i].rot).j;
            return o;
        }

        void Start()
        {
            hv = new GameObject("DemoHands").AddComponent<HandView>();
            hv.transform.SetParent(transform, false); hv.ghost = true; hv.ghostAlpha = 0;
        }
        void OnDestroy() { if (hv) Destroy(hv.gameObject); }

        void LateUpdate()
        {
            if (!hv) return;
            var tut = game?.tut; if (tut == null && DebugKey == null) { hv.debugL = hv.debugR = null; return; }
            string want = DebugKey ?? (tut != null && game.result == null && !game.Winning ? tut.DemoKey : null);
            // 换招式：先淡出，淡完再换、从头演
            if (DebugKey != null && DebugT >= 0) { key = DebugKey; alpha = 1; }
            if (want != key) { alpha = Mathf.MoveTowards(alpha, 0, Time.deltaTime * 3); if (alpha <= 0) { key = want; t = 0; hasAt = false; } }
            else if (key != null) alpha = Mathf.MoveTowards(alpha, 1, Time.deltaTime * 2);
            if (key == null || alpha <= 0) { hv.debugL = hv.debugR = null; return; }
            if (!clips.TryGetValue(key, out var c)) clips[key] = c = Make(key);
            if (c == null) { hv.debugL = hv.debugR = null; return; }
            // 目标会动（车在开）：演示原点平滑跟着
            var want0 = DebugKey != null ? DebugAt : tut.DemoAt; at = hasAt ? Vector3.Lerp(at, want0, 1 - Mathf.Exp(-Time.deltaTime * 10)) : want0; hasAt = true;
            var fwd = at - game.headPos; fwd.y = 0; if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            var frame = Matrix4x4.TRS(at, Quaternion.LookRotation(fwd.normalized, Vector3.up), Vector3.one);
            t = DebugT >= 0 ? Mathf.Min(DebugT, c.len - 0.001f) : (t + Time.deltaTime) % c.len;
            // 每一圈的头尾淡一下，看得出是循环演示
            float edge = Mathf.Min(Mathf.Clamp01(t / 0.25f), Mathf.Clamp01((c.len - t) / 0.3f));
            hv.ghostAlpha = alpha * Mathf.Lerp(0.35f, 1, edge);
            Sample(c.r, c.jr, frame, bufR); hv.debugR = bufR;
            if (c.l != null) { Sample(c.l, c.jl, frame, bufL); hv.debugL = bufL; } else hv.debugL = null;
        }

        void Sample(K[] ks, Vector3[][] js, Matrix4x4 frame, Vector3[] o)
        {
            int i = 0; while (i < ks.Length - 2 && t >= ks[i + 1].t) i++;
            float a = ks[i].t, b = ks[i + 1].t, u = b > a ? Mathf.Clamp01((t - a) / (b - a)) : 1;
            if (t >= ks[ks.Length - 1].t) { i = ks.Length - 2; u = 1; }
            u = u * u * (3 - 2 * u);   // 缓入缓出
            var A = js[i]; var B = js[i + 1];
            for (int k = 0; k < 26; k++) o[k] = frame.MultiplyPoint3x4(Vector3.LerpUnclamped(A[k], B[k], u));
        }
    }
}
