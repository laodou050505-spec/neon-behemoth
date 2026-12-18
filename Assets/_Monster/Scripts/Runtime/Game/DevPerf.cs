#if UNITY_EDITOR
// 编辑器自查用（12-18 用户：新增内容一律不许掉帧，Pico Space Pro 必须稳 90 帧）。
// 站在玩家眼睛的位置，依次朝 前 / 左前 / 右前 / 左 / 右 / 后 看（略低头，和玩家看城一样），每个方向停 40 帧（丢掉前 10 帧），
// 记录每帧的 绘制批次 / SetPass / 三角面（含描边 / 影子）/ 主线程毫秒，结果追加到 /tmp/monster_game/perf.txt。
// 编辑器毫秒只用来做前后对比（编辑器自身开销大），真正的帧率要装机看头显日志里的 [怪兽][性能]。
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace Monster.Game
{
    public class DevPerf : MonoBehaviour
    {
        static readonly float[] Yaws = { 0, -35, 35, -80, 80, 180 };
        string tag; Camera cam; Quaternion home, rot0; int dir, f;
        ProfilerRecorder rB, rS, rT, rM;
        long sB, sS, sT, n; long mB, mS, mT; double sM, mM;
        readonly StringBuilder sb = new();

        public static void Run(string tag)
        {
            var s = new GameObject("DevPerf").AddComponent<DevPerf>(); s.tag = tag;
        }
        void Start()
        {
            cam = Camera.main; rot0 = cam.transform.rotation;
            var f0 = VrLevels.On ? VrLevels.Front : Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            home = Quaternion.LookRotation(f0, Vector3.up);
            rB = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            rS = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            rT = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            rM = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            Aim();
        }
        void Aim() { cam.transform.rotation = home * Quaternion.Euler(22, Yaws[dir], 0); }
        void LateUpdate()
        {
            if (!cam) { Destroy(gameObject); return; }
            cam.transform.rotation = home * Quaternion.Euler(22, Yaws[dir], 0);
            f++;
            if (f > 10)
            {
                long b = rB.LastValue, s = rS.LastValue, t = rT.LastValue; double m = rM.LastValue * 1e-6;
                sB += b; sS += s; sT += t; sM += m; n++; if (b > mB) mB = b; if (s > mS) mS = s; if (t > mT) mT = t; if (m > mM) mM = m;
            }
            if (f < 40) return;
            sb.Append($"  {Yaws[dir],4:0}°: 批次 {sB / n} SetPass {sS / n} 三角 {sT / n / 1000}k 主线程 {sM / n:0.0}ms\n");
            sB = sS = sT = n = 0; sM = 0; f = 0; dir++;
            if (dir < Yaws.Length) { Aim(); return; }
            int nb = 0, nv = 0; foreach (var r in FindObjectsByType<Renderer>()) { if (!r.enabled || !r.gameObject.activeInHierarchy) continue; nb++; if (r.isVisible) nv++; }
            string line = $"[{tag}] 峰值 批次 {mB} SetPass {mS} 三角 {mT / 1000}k 主线程最慢 {mM:0.0}ms | 渲染器 {nb}（可见 {nv}）\n" + sb;
            System.IO.File.AppendAllText("/tmp/monster_game/perf.txt", line);
            Debug.Log("[怪兽][DevPerf] " + line);
            cam.transform.rotation = rot0;
            rB.Dispose(); rS.Dispose(); rT.Dispose(); rM.Dispose();
            Destroy(gameObject);
        }
    }
}
#endif
