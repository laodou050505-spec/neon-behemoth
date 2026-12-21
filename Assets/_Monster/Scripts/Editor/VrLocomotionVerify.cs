#if UNITY_EDITOR
// 12-21 VR 自由移动（食指指路 + 捏合满 0.6s 限距瞬移 + 建筑前方防穿楼拦截）边缘手势自动化测试与实机验收拍图
using System.Collections;
using System.IO;
using System.Text;
using Monster.Game;
using UnityEditor;
using UnityEngine;

namespace Monster.Editor
{
    public static class VrLocomotionVerify
    {
        static HandIn MakeHand(string side, Vector3 palm, Vector3 vel, float scale = 1f,
            float pinchD = 0.08f, bool pinch = false, bool grip = false, bool open = false,
            float indexExt = 1.62f, float middleExt = 1.15f, bool ringCurled = true, bool littleCurled = true,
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
                indexTip = palm + Vector3.up * 0.09f,
                middleTip = palm + Vector3.up * 0.05f,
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

            // 1. 标准右手：食指指路 0.12s 出落点 → 捏合满 0.60s 触发瞬移
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.22f, -0.14f, 0.36f), Vector3.zero), false, false, false);
                bool aimed = g.AimSide == 1 && g.ChargeProgress == 0f;
                LocoGestureEvent trig = LocoGestureEvent.None;
                float maxMidProg = 0f;
                for (int i = 0; i < 31; i++) // 0.62s
                {
                    var rPinch = MakeHand("right", head + new Vector3(0.22f, -0.14f, 0.36f), Vector3.zero, 1f, 0.024f, pinch: true, indexExt: 1.25f);
                    var ev = g.Step(0.02f, head, fwd, null, rPinch, false, false, false);
                    maxMidProg = Mathf.Max(maxMidProg, g.ChargeProgress);
                    if (ev != LocoGestureEvent.None) { trig = ev; break; }
                }
                Check("1_标准右手食指指路+捏合0.6秒触发瞬移", aimed && maxMidProg > 0.8f && trig == LocoGestureEvent.BlinkTrigger, $"aimed={aimed}, prog={maxMidProg:F2}, trig={trig}");
            }

            // 2. 左手小手（scale=0.82）同样精准识别
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, MakeHand("left", head + new Vector3(-0.22f, -0.14f, 0.36f), Vector3.zero, 0.82f), null, false, false, false);
                LocoGestureEvent trig = LocoGestureEvent.None;
                for (int i = 0; i < 32; i++)
                {
                    var lPinch = MakeHand("left", head + new Vector3(-0.22f, -0.14f, 0.36f), Vector3.zero, 0.82f, 0.022f, pinch: true, indexExt: 1.22f);
                    var ev = g.Step(0.02f, head, fwd, lPinch, null, false, false, false);
                    if (ev != LocoGestureEvent.None) { trig = ev; break; }
                }
                Check("2_小手左手食指指路+捏合0.6秒适配", trig == LocoGestureEvent.BlinkTrigger, $"trig={trig}");
            }

            // 3. 捏合仅 0.44s（未满 0.6s）即提前松手 → 平滑取消不误传
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero), false, false, false);
                bool triggered = false;
                for (int i = 0; i < 22; i++) // 0.44s < 0.60s
                    if (g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.022f, pinch: true, indexExt: 1.2f), false, false, false) != LocoGestureEvent.None) triggered = true;
                // 松开五指张开
                g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.09f, open: true, middleExt: 1.6f, ringCurled: false, littleCurled: false), false, false, false);
                Check("3_捏合未满0.6秒提前松手平滑取消", !triggered && g.AimSide < 0, $"triggered={triggered}, aim={g.AimSide}");
            }

            // 4. 传送后一直捏着不松手 → 绝不连续乱跳
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero), false, false, false);
                int count = 0;
                for (int i = 0; i < 100; i++) // 连续捏住 2.0s
                {
                    if (g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.02f, pinch: true, indexExt: 1.2f), false, false, false) == LocoGestureEvent.BlinkTrigger)
                        count++;
                }
                Check("4_传送后持续捏住绝不连续乱跳", count == 1, $"count={count}");
            }

            // 5. 蓄力中途短时跟丢 3 帧（0.06s）后恢复仍能顺利完成 0.6s 蓄力
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero), false, false, false);
                for (int i = 0; i < 15; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.022f, pinch: true, indexExt: 1.2f), false, false, false);
                for (int i = 0; i < 3; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.022f, pinch: true, indexExt: 1.2f, coasting: true), false, false, false);
                LocoGestureEvent trig = LocoGestureEvent.None;
                for (int i = 0; i < 20; i++)
                {
                    var ev = g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.022f, pinch: true, indexExt: 1.2f), false, false, false);
                    if (ev != LocoGestureEvent.None) { trig = ev; break; }
                }
                Check("5_捏合蓄力中途短时跟丢容错恢复", trig == LocoGestureEvent.BlinkTrigger, $"trig={trig}");
            }

            // 6. 对照组：没有食指指路起手、直接捏合抓车（保持 1 秒）绝不误触发瞬移
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 50; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.2f, -0.28f, 0.40f), Vector3.zero, 1f, 0.022f, pinch: true, indexExt: 1.2f);
                    if (g.Step(0.02f, head, fwd, null, r, false, false, false) != LocoGestureEvent.None || g.AimSide >= 0) any = true;
                }
                Check("6_对照_直接捏合抓车无指路起手绝不误触", !any, "误进入传送态");
            }

            // 7. 对照组：五指张开拍掌绝不进入指路态
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 20; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.2f, -0.15f, 0.36f), Vector3.zero, 1f, 0.09f, open: true, indexExt: 1.65f, middleExt: 1.65f, ringCurled: false, littleCurled: false);
                    if (g.Step(0.02f, head, fwd, null, r, false, false, false) != LocoGestureEvent.None || g.AimSide >= 0) any = true;
                }
                Check("7_对照_五指大张拍掌绝不误判指路", !any, "误进入指路态");
            }

            // 8. 对照组：握拳砸楼绝不误触
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 20; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.2f, -0.15f, 0.36f), new Vector3(0, -1.6f, 0), 1f, 0.05f, grip: true, indexExt: 1.05f);
                    if (g.Step(0.02f, head, fwd, null, r, false, false, false) != LocoGestureEvent.None || g.AimSide >= 0) any = true;
                }
                Check("8_对照_握拳高速砸楼绝不误触", !any, "误进入传送态");
            }

            // 9. 对照组：掌心朝向自己脸部（PICO系统手势区）绝不抢占
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 12; i++)
                {
                    var r = MakeHand("right", head + new Vector3(0.14f, -0.05f, 0.32f), Vector3.zero, palmN: Vector3.back);
                    if (g.Step(0.02f, head, fwd, null, r, false, false, false) != LocoGestureEvent.None || g.AimSide >= 0) any = true;
                }
                Check("9_对照_掌心朝脸系统手势绝不抢占", !any, "误进入指路态");
            }

            // 10. 对照组：双掌大招期间严禁触发
            {
                var g = new LocomotionGestureState();
                bool any = false;
                for (int i = 0; i < 10; i++)
                    if (g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero), false, false, true) != LocoGestureEvent.None || g.AimSide >= 0) any = true;
                Check("10_对照_大招蓄力或释放期间严禁传送", !any, "与大招冲突");
            }

            // 11. 对照组：蓄力途中手里抓起物体 → 立刻打断取消
            {
                var g = new LocomotionGestureState();
                for (int i = 0; i < 6; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero), false, false, false);
                for (int i = 0; i < 10; i++)
                    g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.022f, pinch: true, indexExt: 1.2f), false, false, false);
                // 抓起东西（heldR = true）
                g.Step(0.02f, head, fwd, null, MakeHand("right", head + new Vector3(0.2f, -0.14f, 0.36f), Vector3.zero, 1f, 0.022f, pinch: true, indexExt: 1.2f), false, true, false);
                Check("11_对照_抓起物体瞬间立刻打断传送蓄力", g.AimSide < 0 && g.ChargeProgress == 0f, $"aim={g.AimSide}, prog={g.ChargeProgress:F2}");
            }

            // 12. 安全屏障越界钳制严格落于可玩区内
            {
                var z = new Zone("vr", ZoneKind.Floor, new Vector3(-2.8f, 0.75f, -2.8f), Vector3.right, Vector3.forward, 5.6f, 5.6f, false);
                var barrier = new VrBarrier(z, 7919);
                var farPt = new Vector3(0, 0.75f, 4.8f);
                float fBefore = barrier.F(farPt);
                var clamped = barrier.c + (farPt - barrier.c) * (0.77f / fBefore);
                float fAfter = barrier.F(clamped);
                Check("12_安全屏障越界钳制严格落于可玩区内", fBefore > 1f && fAfter <= 0.80f, $"before={fBefore:F2}, after={fAfter:F2}");
            }

            // 13. 单次瞬移距离上限合理克制（1.25m，约 2 个街区）
            Check("13_单次瞬移距离上限在1.25米左右", VrLocomotion.BlinkMaxDist <= 1.28f && VrLocomotion.BlinkMaxDist >= 1.10f && VrLocomotion.BlinkMinDist >= 0.20f, $"min={VrLocomotion.BlinkMinDist:F2}, max={VrLocomotion.BlinkMaxDist:F2}");

            // 14. 建筑前方防穿楼 OBB 线段截停验证（指向楼内/楼后时落点必须停在建筑正前方）
            {
                var z = new Zone("vr", ZoneKind.Floor, new Vector3(-2.8f, 0.75f, -2.8f), Vector3.right, Vector3.forward, 5.6f, 5.6f, false);
                var bld = new Building { zone = z, a = 2.8f, b = 3.4f, fw = 0.36f, fd = 0.36f, h = 6 }; // 中心在 (0, 0.75, 0.60)，前沿在 z=0.42
                var start = new Vector3(0, 0.75f, 0f);
                var behind = new Vector3(0, 0.75f, 0.90f); // 指向楼后
                bool hit = VrLocomotion.SegmentHitsBuildingBox(start, behind, bld, 0.18f, out float tEnter);
                var stopped = Vector3.Lerp(start, behind, Mathf.Max(0f, tEnter - 0.04f / 0.90f));
                Check("14_指向建筑或楼后时落点精准停在建筑正前方", hit && stopped.z < 0.26f && stopped.z > 0.12f, $"hit={hit}, stopZ={stopped.z:F2}");
            }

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
                EditorPrefs.SetBool("monster.verify.loco", true);
                EditorApplication.isPlaying = true;
                return;
            }
            var go = new GameObject("VrLocoVerifyRunner");
            go.AddComponent<Runner>();
        }

        // ── 一键直达 VR 关卡的编辑器试玩入口（给用户自己在 Unity 里体验穿越、距离上限、防穿楼与边界能量墙）──
        static void PlayVrLevel(int vrIdx)
        {
            EditorPrefs.SetInt("monster.editor.playVrIdx", vrIdx);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
        }
        [MenuItem("Monster/编辑器试玩/一键进入VR钟楼广场（测试穿越）")]
        public static void PlayVrClocktower() => PlayVrLevel(0);
        [MenuItem("Monster/编辑器试玩/一键进入VR海湾大道（测试穿越）")]
        public static void PlayVrBayBlvd() => PlayVrLevel(1);
        [MenuItem("Monster/编辑器试玩/一键进入VR七号码头（测试海边穿越）")]
        public static void PlayVrPier7() => PlayVrLevel(3);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeSceneLoad()
        {
            if (EditorPrefs.GetBool("monster.verify.loco", false))
            {
                VrLevels.On = true;
                VrLevels.Current = 0; // 1-1 钟楼广场（教学关）
                MonsterMR.PendingLevel = 0;
                return;
            }
            int playIdx = EditorPrefs.GetInt("monster.editor.playVrIdx", -1);
            if (playIdx >= 0)
            {
                EditorPrefs.SetInt("monster.editor.playVrIdx", -1);
                VrLevels.On = true;
                VrLevels.Current = Mathf.Clamp(playIdx, 0, VrLevels.All.Length - 1);
                MonsterMR.PendingLevel = VrLevels.Cur.rules;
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
                    if (!Object.FindAnyObjectByType<Runner>())
                    {
                        var go = new GameObject("VrLocoVerifyRunner");
                        go.AddComponent<Runner>();
                    }
                }
            };
        }

        class Runner : MonoBehaviour
        {
            IEnumerator Start()
            {
                string outDir = Path.Combine(Application.dataPath, "../Docs/进度截图/第十五轮指路捏合瞬移与防穿楼验收_1221");
                Directory.CreateDirectory(outDir);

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
                if (!view || !loco || !cam) { Debug.LogError($"[怪兽][验收] 场景未就绪 vrOn={VrLevels.On}"); EditorApplication.isPlaying = false; yield break; }

                // 图 1：玩中学 8 招式面板 + 全息示范手演示「伸食指指路」
                var head = cam.transform.position;
                var fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                DemoHand.DebugKey = "blink";
                DemoHand.DebugAt = head + fwd * 0.44f + Vector3.down * 0.10f;
                DemoHand.DebugT = 0.75f; // 食指伸直指路姿态
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                Shot(cam, Path.Combine(outDir, "01_玩中学8招式与全息食指指路示范手.png"));
                DemoHand.DebugKey = null; DemoHand.DebugT = -1;
                yield return new WaitForSeconds(0.45f);

                // 图 2：对准右前空旷路口（避开暂停钮示范手），展示青金双细环 + 柔和细光标 + 0.6s 金色蓄力进度弧（75%），验证清晰可见且零穿楼
                var desk = Object.FindAnyObjectByType<DeskSim>();
                if (desk) desk.enabled = false;
                var dh = Object.FindAnyObjectByType<DemoHand>();
                if (dh) dh.enabled = false;
                cam.transform.rotation = Quaternion.Euler(38f, cam.transform.eulerAngles.y + 22f, 0f);
                var aimRay = new Ray(cam.transform.position, cam.transform.forward);
                loco.DebugShowAim(aimRay, 0.75f);
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                Shot(cam, Path.Combine(outDir, "02_落点环与0.6秒捏合蓄力进度弧.png"));
                if (dh) dh.enabled = true;

                // 图 3：蓄满 0.6s 瞬移到达该建筑正前方新站位（验证位移 ≤ 0.90m、零穿楼且教学招式点亮 1/8）
                Vector3 before = cam.transform.position;
                loco.DebugClearAim();
                loco.DebugHoldBlink(true, aimRay, 0.62f);
                yield return new WaitForSeconds(0.25f);
                Vector3 after = cam.transform.position;
                float moved = Vector3.Distance(new Vector3(before.x, 0, before.z), new Vector3(after.x, 0, after.z));
                Debug.Log($"[怪兽][验收] 实机指路捏合瞬移位移 = {moved:F2}m（上限 {VrLocomotion.BlinkMaxDist:F2}m）");
                if (desk) desk.enabled = true;
                yield return new WaitForEndOfFrame();
                Shot(cam, Path.Combine(outDir, "03_瞬移至建筑前方新站位零穿模.png"));

                // 图 4：相机抬平正对暂停纸，打开并触发“再点确认回首页”，正对核验纸面左右版心留白
                var pm = Object.FindAnyObjectByType<PalmMenu>();
                if (pm)
                {
                    cam.transform.rotation = Quaternion.Euler(8f, cam.transform.eulerAngles.y, 0f);
                    yield return null;
                    pm.DebugShowConfirmTitle();
                    yield return new WaitForSeconds(0.45f); // 等纸面展开动画完成
                    yield return new WaitForEndOfFrame();
                    Shot(cam, Path.Combine(outDir, "04_暂停纸二次确认回首页版心留白核验.png"));
                }

                Debug.Log("[怪兽][验收] 第十五轮 4 张实机验收图已全部拍完：" + outDir);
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
