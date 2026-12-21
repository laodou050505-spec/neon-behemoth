#if UNITY_EDITOR
// 12-21 VR 自由移动（灭霸响指瞬移 + 巨兽摆臂蓄力跳）边缘手势自动化测试 + 编辑器可视化验收拍图
using System;
using System.Collections;
using System.IO;
using System.Text;
using Monster.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Monster.Editor
{
    public static class VrLocomotionVerify
    {
        static HandIn MakeHand(string side, Vector3 palm, Vector3 vel, float scale = 1f,
            float pinchD = 0.08f, float midD = 0.08f, float midPalmD = 0.085f,
            bool pinch = false, bool grip = false, bool open = false,
            float indexExt = 1.55f, float middleExt = 1.50f, bool ringCurled = true, bool littleCurled = true,
            Vector3? palmN = null, bool coasting = false)
        {
            return new HandIn
            {
                side = side, present = true, pinch = pinch, grip = grip, open = open, opened = open,
                pos = palm, palm = palm, wrist = palm - Vector3.forward * 0.08f,
                palmN = (palmN ?? Vector3.forward).normalized, fwd = Vector3.forward,
                vel = vel, pinchD = pinchD, scale = scale, coasting = coasting,
                hasFingerTips = true,
                thumbTip = palm + Vector3.up * 0.04f,
                indexTip = palm + Vector3.up * 0.08f,
                middleTip = palm + Vector3.up * 0.07f,
                middleDist = midD, middlePalmDist = midPalmD,
                indexExt = indexExt, middleExt = middleExt,
                ringCurled = ringCurled, littleCurled = littleCurled,
            };
        }

        [MenuItem("Monster/Verify/运行VR移动边缘手势测试")]
        public static void RunEdgeGestureTests()
        {
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            void Check(string name, bool ok, string detail = "")
            {
                if (ok) { pass++; sb.AppendLine($"[PASS] {name}"); }
                else { fail++; sb.AppendLine($"[FAIL] {name} — {detail}"); }
            }

            var head = new Vector3(0, 1.6f, 0);
            var fwd = Vector3.forward;

            // 1. 标准右手打响指（拇指中指贴紧 0.10s → 快速分离且中指弹进掌心）
            {
                var g = new LocomotionGestureState();
                LocoGestureEvent trig = LocoGestureEvent.None;
                for (int i = 0; i < 8; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.22f, -0.12f, 0.35f), Vector3.zero, 1f, 0.068f, 0.024f, 0.078f, false, false, false, 1.55f, 1.36f);
                    trig = g.Step(0.02f, head, fwd, null, r, false, false, false, false);
                }
                bool aimed = g.SnapAimSide == 1;
                var rFlick = MakeHand("right", head + new Vector3(0.22f, -0.11f, 0.35f), new Vector3(0, 0.1f, 0), 1f, 0.072f, 0.064f, 0.056f, false, false, false, 1.55f, 1.12f);
                trig = g.Step(0.02f, head, fwd, null, rFlick, false, false, false, false);
                Check("1_标准右手响指瞬移", aimed && trig == LocoGestureEvent.SnapTrigger, $"aimed={aimed}, trig={trig}");
            }

            // 2. 小手左手响指（scale=0.82）
            {
                var g = new LocomotionGestureState();
                LocoGestureEvent trig = LocoGestureEvent.None;
                for (int i = 0; i < 6; i++)
                {
                    var l = MakeHand("left", head + new Vector3(-0.22f, -0.10f, 0.36f), Vector3.zero, 0.82f, 0.055f, 0.022f, 0.068f);
                    g.Step(0.02f, head, fwd, l, null, false, false, false, false);
                }
                bool aimed = g.SnapAimSide == 0;
                var lFlick = MakeHand("left", head + new Vector3(-0.22f, -0.10f, 0.36f), Vector3.zero, 0.82f, 0.060f, 0.052f, 0.048f, false, false, false, 1.50f, 1.15f);
                trig = g.Step(0.02f, head, fwd, lFlick, null, false, false, false, false);
                Check("2_小手左手响指缩放适配", aimed && trig == LocoGestureEvent.SnapTrigger, $"aimed={aimed}, trig={trig}");
            }

            // 3. 响指蓄势中途短时跟丢 3 帧（0.06s）后恢复弹指仍触发
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.1f, 0.35f), Vector3.zero, 1f, 0.065f, 0.025f, 0.076f), false, false, false, false);
                for (int i = 0; i < 3; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.1f, 0.35f), Vector3.zero, 1f, 0.065f, 0.025f, 0.076f, coasting: true), false, false, false, false);
                var trig = g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.1f, 0.35f), Vector3.zero, 1f, 0.070f, 0.062f, 0.054f, middleExt: 1.12f), false, false, false, false);
                Check("3_响指短时跟丢容错恢复", trig == LocoGestureEvent.SnapTrigger, $"trig={trig}");
            }

            // 4. 对照组：食指捏合抓车（绝不触发响指）
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 8; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.2f, -0.25f, 0.4f), Vector3.zero, 1f, 0.022f, 0.036f, 0.078f, pinch: true);
                    if (g.Step(0.02f, head, fwd, null, r, false, false, false, false) != LocoGestureEvent.None || g.SnapAimSide >= 0) any = true;
                }
                var rRel = MakeHand("right", head + new Vector3(0.2f, -0.25f, 0.4f), Vector3.zero, 1f, 0.068f, 0.068f, 0.088f, pinch: false, open: true);
                if (g.Step(0.02f, head, fwd, null, rRel, false, false, false, false) != LocoGestureEvent.None) any = true;
                Check("4_对照_食指捏合抓车绝不误判响指", !any, "误判成了响指");
            }

            // 5. 对照组：五指同时张开松手（中指往外伸开而非弹入掌心，绝不触发响指）
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.1f, 0.35f), Vector3.zero, 1f, 0.065f, 0.026f, 0.072f), false, false, false, false);
                var rOpen = MakeHand("right", head + new Vector3(0.2f, -0.1f, 0.35f), Vector3.zero, 1f, 0.09f, 0.085f, 0.095f, open: true, middleExt: 1.62f, ringCurled: false, littleCurled: false);
                var trig = g.Step(0.02f, head, fwd, null, rOpen, false, false, false, false);
                Check("5_对照_五指张开松手绝不误判响指", trig == LocoGestureEvent.None, $"trig={trig}");
            }

            // 6. 对照组：掌心朝脸（PICO系统手势区）绝不触发响指
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 6; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.15f, -0.05f, 0.32f), Vector3.zero, 1f, 0.065f, 0.024f, 0.075f, palmN: Vector3.back);
                    if (g.Step(0.02f, head, fwd, null, r, false, false, false, false) != LocoGestureEvent.None || g.SnapAimSide >= 0) any = true;
                }
                Check("6_对照_掌心朝脸系统手势绝不抢占", !any, "误进入响指态");
            }

            // 7. 对照组：高速挥拳砸楼绝不触发响指
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 6; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.2f, -0.2f, 0.35f), new Vector3(0, -1.8f, 0.3f), 1f, 0.06f, 0.025f, 0.07f);
                    if (g.Step(0.02f, head, fwd, null, r, false, false, false, false) != LocoGestureEvent.None || g.SnapAimSide >= 0) any = true;
                }
                Check("7_对照_高速挥拳砸楼绝不误判响指", !any, "误进入响指态");
            }

            // 8. 标准双手举眼前蓄力 → 同步下摆触发巨兽跳跃
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 14; i++) // 0.28s > 0.20s
                {
                    var l = MakeHand("left", head + new Vector3(-0.18f, -0.04f, 0.32f), Vector3.zero, open: true);
                    var r = MakeHand("right", head + new Vector3(0.18f, -0.04f, 0.32f), Vector3.zero, open: true);
                    g.Step(0.02f, head, fwd, l, r, false, false, false, false);
                }
                bool aimed = g.JumpAiming;
                var lDown = MakeHand("left", head + new Vector3(-0.19f, -0.24f, 0.28f), new Vector3(0, -0.75f, 0));
                var rDown = MakeHand("right", head + new Vector3(0.19f, -0.24f, 0.28f), new Vector3(0, -0.72f, 0));
                var trig = g.Step(0.02f, head, fwd, lDown, rDown, false, false, false, false);
                Check("8_标准双手举眼前再下摆触发跳跃", aimed && trig == LocoGestureEvent.JumpLaunch, $"aimed={aimed}, trig={trig}");
            }

            // 9. 摆臂跳跃左右手轻微不同步宽容
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 14; i++)
                    g.Step(0.02f, head, fwd,
                        MakeHand("left", head + new Vector3(-0.18f, -0.05f, 0.32f), Vector3.zero),
                        MakeHand("right", head + new Vector3(0.18f, -0.05f, 0.32f), Vector3.zero), false, false, false, false);
                var trig = g.Step(0.02f, head, fwd,
                    MakeHand("left", head + new Vector3(-0.18f, -0.23f, 0.30f), new Vector3(0, -0.72f, 0)),
                    MakeHand("right", head + new Vector3(0.18f, -0.17f, 0.30f), new Vector3(0, -0.24f, 0)), false, false, false, false);
                Check("9_摆臂跳跃左右手轻微时差容错", trig == LocoGestureEvent.JumpLaunch, $"trig={trig}");
            }

            // 10. 对照组：双掌并拢大招姿势（gap=0.12m）绝不触发跳跃
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 16; i++)
                {
                    var l = MakeHand("left", head + new Vector3(-0.06f, -0.06f, 0.34f), Vector3.zero, open: true);
                    var r = MakeHand("right", head + new Vector3(0.06f, -0.06f, 0.34f), Vector3.zero, open: true);
                    if (g.Step(0.02f, head, fwd, l, r, false, false, false, false) != LocoGestureEvent.None || g.JumpAiming) any = true;
                }
                Check("10_对照_双掌并拢推大招绝不触发跳跃", !any, "与大招冲突");
            }

            // 11. 对照组：双拳瞬时砸楼（仅抬 0.06s 就下砸）绝不触发跳跃
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 3; i++)
                    g.Step(0.02f, head, fwd,
                        MakeHand("left", head + new Vector3(-0.18f, -0.05f, 0.32f), Vector3.zero, grip: true),
                        MakeHand("right", head + new Vector3(0.18f, -0.05f, 0.32f), Vector3.zero, grip: true), false, false, false, false);
                var trig = g.Step(0.02f, head, fwd,
                    MakeHand("left", head + new Vector3(-0.18f, -0.25f, 0.32f), new Vector3(0, -1.6f, 0), grip: true),
                    MakeHand("right", head + new Vector3(0.18f, -0.25f, 0.32f), new Vector3(0, -1.6f, 0), grip: true), false, false, false, false);
                Check("11_对照_双拳瞬时砸楼绝不误触发跳跃", trig == LocoGestureEvent.None && !g.JumpAiming, $"trig={trig}");
            }

            // 12. 对照组：举手看到落点后不想跳，缓慢垂手取消
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 14; i++)
                    g.Step(0.02f, head, fwd,
                        MakeHand("left", head + new Vector3(-0.18f, -0.04f, 0.32f), Vector3.zero),
                        MakeHand("right", head + new Vector3(0.18f, -0.04f, 0.32f), Vector3.zero), false, false, false, false);
                bool launched = false;
                for (int i = 0; i < 18; i++)
                {
                    float y = -0.04f - i * 0.018f;
                    var ev = g.Step(0.02f, head, fwd,
                        MakeHand("left", head + new Vector3(-0.18f, y, 0.32f), new Vector3(0, -0.10f, 0)),
                        MakeHand("right", head + new Vector3(0.18f, y, 0.32f), new Vector3(0, -0.10f, 0)), false, false, false, false);
                    if (ev != LocoGestureEvent.None) launched = true;
                }
                Check("12_对照_缓慢垂手平滑取消绝不误跳", !launched && !g.JumpAiming, $"launched={launched}, aiming={g.JumpAiming}");
            }

            // 13. 对照组：手里抓着楼/车时严禁响指与跳跃
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 15; i++)
                {
                    var l = MakeHand("left", head + new Vector3(-0.18f, -0.04f, 0.32f), Vector3.zero);
                    var r = MakeHand("right", head + new Vector3(0.18f, -0.04f, 0.32f), Vector3.zero, 1f, 0.06f, 0.024f, 0.075f);
                    if (g.Step(0.02f, head, fwd, l, r, false, true, false, false) != LocoGestureEvent.None || g.JumpAiming || g.SnapAimSide >= 0) any = true;
                }
                Check("13_对照_抓取物体期间严禁移动手势", !any, "抓物期间误进入移动态");
            }

            // 14. 距离限制与安全屏障钳制纯几何核验
            {
                var z = new Zone("vr", ZoneKind.Floor, new Vector3(-2.8f, 0.75f, -2.8f), Vector3.right, Vector3.forward, 5.6f, 5.6f, false);
                var barrier = new VrBarrier(z, 7919);
                var farPt = new Vector3(0, 0.75f, 4.8f); // 明显超出 5.6m 城边界
                float fBefore = barrier.F(farPt);
                var clamped = barrier.c + (farPt - barrier.c) * (0.85f / fBefore);
                float fAfter = barrier.F(clamped);
                Check("14_安全屏障越界钳制严格落于可玩区内", fBefore > 1f && fAfter <= 0.88f, $"before={fBefore:F2}, after={fAfter:F2}");
            }

            // 15. 距离上限合理性检查（单次不可过远：响指 ≤ 0.90m，跳跃 ≤ 1.15m）
            Check("15_单次移动距离上限克制合理", VrLocomotion.SnapMaxDist <= 0.92f && VrLocomotion.JumpMaxDist <= 1.18f && VrLocomotion.JumpMaxDist > VrLocomotion.SnapMaxDist,
                $"snapMax={VrLocomotion.SnapMaxDist:F2}, jumpMax={VrLocomotion.JumpMaxDist:F2}");

            string report = $"[怪兽][手势测试] 完成：{pass} 通过 / {fail} 失败\n" + sb;
            Debug.Log(report);
            File.WriteAllText(Path.Combine(Application.dataPath, "../Logs/vr_loco_edge_tests.txt"), report, Encoding.UTF8);
            if (fail > 0) Debug.LogError($"[怪兽][手势测试] 有 {fail} 项未通过，请查看详细报告！");
        }

        [MenuItem("Monster/Verify/拍摄VR移动与沉浸感验收图")]
        public static void CaptureVerificationShots()
        {
            RunEdgeGestureTests();
            if (!EditorApplication.isPlaying)
            {
                VrLevels.On = true;
                VrLevels.Current = 0; // 1-1 钟楼广场（教学关）
                MonsterMR.PendingLevel = 0;
                EditorPrefs.SetBool("monster.verify.loco", true);
                EditorApplication.isPlaying = true;
                return;
            }
            var go = new GameObject("VrLocoVerifyRunner");
            go.AddComponent<Runner>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeSceneLoad()
        {
            if (EditorPrefs.GetBool("monster.verify.loco", false))
            {
                VrLevels.On = true;
                VrLevels.Current = 0; // 1-1 钟楼广场（教学关）
                MonsterMR.PendingLevel = 0;
            }
        }

        [InitializeOnLoadMethod]
        static void OnReload()
        {
            EditorApplication.playModeStateChanged += st =>
            {
                if (st == PlayModeStateChange.EnteredPlayMode && EditorPrefs.GetBool("monster.verify.loco", false))
                {
                    EditorPrefs.SetBool("monster.verify.loco", false);
                    var go = new GameObject("VrLocoVerifyRunner");
                    go.AddComponent<Runner>();
                }
            };
            EditorApplication.delayCall += () =>
            {
                string flag = Path.Combine(Application.dataPath, "../Logs/run_vr_loco_verify.flag");
                if (File.Exists(flag))
                {
                    File.Delete(flag);
                    CaptureVerificationShots();
                }
            };
        }

        class Runner : MonoBehaviour
        {
            IEnumerator Start()
            {
                string outDir = Path.Combine(Application.dataPath, "../Docs/进度截图/第十四轮VR自由移动与沉浸感验收_1221");
                Directory.CreateDirectory(outDir);

                // 等城市、进场演出和游戏启动完毕（最多 35s）
                GameView view = null; VrLocomotion loco = null; Camera cam = null; HandView hv = null;
                float wait = 0;
                while (wait < 35f)
                {
                    view = FindAnyObjectByType<GameView>();
                    loco = FindAnyObjectByType<VrLocomotion>();
                    cam = Camera.main;
                    hv = FindAnyObjectByType<HandView>();
                    if (view && loco && cam && !view.paused) break;
                    wait += Time.unscaledDeltaTime;
                    yield return null;
                }
                yield return new WaitForSeconds(1.2f);
                if (!view || !loco || !cam) { Debug.LogError($"[怪兽][验收] 场景未就绪 view={view != null} loco={loco != null} cam={cam != null} vrOn={VrLevels.On}"); EditorApplication.isPlaying = false; yield break; }

                // 图 1：玩中学面板 + 3D 全息示范手「灭霸打响指」瞬间（Thumb+Middle 蓄势）
                var head = cam.transform.position;
                var fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                DemoHand.DebugKey = "snap";
                DemoHand.DebugAt = head + fwd * 0.42f + Vector3.down * 0.14f;
                DemoHand.DebugT = 0.85f;
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                Shot(cam, Path.Combine(outDir, "01_玩中学与全息响指示范手.png"));

                // 图 2：3D 全息示范手「双手分开举眼前准备摆臂跳」
                DemoHand.DebugKey = "jump";
                DemoHand.DebugAt = head + fwd * 0.56f + Vector3.down * 0.14f;
                DemoHand.DebugT = 0.95f;
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                Shot(cam, Path.Combine(outDir, "02_全息摆臂跳跃示范手.png"));
                DemoHand.DebugKey = null; DemoHand.DebugT = -1;
                yield return new WaitForSeconds(0.45f); // 等示范手彻底淡出再拍图 3，避免遮挡落点环

                // 图 3：巨兽摆臂跳跃落点圈 + 抛物线虚线弧 + 巨兽双手手腕暗甲（验证消除白圈）
                cam.transform.rotation = Quaternion.Euler(22f, cam.transform.eulerAngles.y, 0f);
                var aimRay = new Ray(cam.transform.position, cam.transform.forward);
                loco.DebugSetJumpAim(true, aimRay);
                if (hv)
                {
                    hv.hidden = false;
                    var rPose = HandPoseLib.Make(HandPoseLib.Pose.Open, false, cam.transform.position + cam.transform.forward * 0.34f + cam.transform.right * 0.16f - cam.transform.up * 0.14f, Quaternion.LookRotation(cam.transform.forward, Vector3.up));
                    var lPose = HandPoseLib.Make(HandPoseLib.Pose.Open, true, cam.transform.position + cam.transform.forward * 0.34f - cam.transform.right * 0.16f - cam.transform.up * 0.14f, Quaternion.LookRotation(cam.transform.forward, Vector3.up));
                    hv.debugR = rPose.j; hv.debugL = lPose.j;
                }
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                Shot(cam, Path.Combine(outDir, "03_摆臂跳跃抛物线落点与手腕暗甲.png"));

                // 图 4：执行响指限距瞬移 + 重要提示暗底清晰度核验
                loco.DebugSetJumpAim(false, aimRay);
                yield return new WaitForSeconds(0.55f); // 等跳跃落地完
                Vector3 posBeforeSnap = cam.transform.position;
                loco.DebugTriggerSnap(new Ray(cam.transform.position, Quaternion.Euler(14f, cam.transform.eulerAngles.y + 35f, 0) * Vector3.forward));
                Vector3 posAfterSnap = cam.transform.position;
                float snapMoved = Vector3.Distance(new Vector3(posBeforeSnap.x, 0, posBeforeSnap.z), new Vector3(posAfterSnap.x, 0, posAfterSnap.z));
                Debug.Log($"[怪兽][验收] 实机响指瞬移位移 = {snapMoved:F2}m（上限 {VrLocomotion.SnapMaxDist:F2}m）");
                view.PowText(Loc.T("大招就绪！双掌并拢往前推"), cam.transform.position + cam.transform.forward * 0.62f + Vector3.down * 0.06f, new Color(1f, 0.45f, 0.8f), 2.5f, 11, 2.2f);
                if (hv) { hv.debugL = null; hv.debugR = null; }
                yield return new WaitForSeconds(0.22f);
                yield return new WaitForEndOfFrame();
                Shot(cam, Path.Combine(outDir, "04_响指瞬移新站位与暗底提示清晰度.png"));

                Debug.Log("[怪兽][验收] 第十四轮 4 张实机验收图已全部拍完：" + outDir);
                EditorApplication.isPlaying = false;
            }

            static void Shot(Camera cam, string path)
            {
                int w = 1280, h = 720;
                var rt = new RenderTexture(w, h, 24);
                var prev = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                cam.targetTexture = prev;
                RenderTexture.active = null;
                Destroy(rt);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Destroy(tex);
            }
        }
    }
}
#endif
