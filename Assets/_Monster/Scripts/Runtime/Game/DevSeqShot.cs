#if UNITY_EDITOR
// 编辑器自查用（12-17）：按时间点连拍主相机画面（过程类效果逐帧看：塌、连锁、倒下）。
// 用法：DevSeqShot.Start("名字", 相机位置, 看向, fov, new[]{0f, 0.2f, 0.5f ...})；拍完的图在 /tmp/monster_game/shots/seq/名字_NN.png
using UnityEngine;

namespace Monster.Game
{
    public class DevSeqShot : MonoBehaviour
    {
        string nm; Vector3 pos, look; float fov; float[] times; int i; float t0;
        public static DevSeqShot Start(string name, Vector3 pos, Vector3 look, float fov, float[] times)
        {
            var s = new GameObject("DevSeqShot").AddComponent<DevSeqShot>();
            s.nm = name; s.pos = pos; s.look = look; s.fov = fov; s.times = times; s.t0 = Time.time;
            // 相机上的受伤红晕 / 怒气遮罩不拍（同 vrshot）
            foreach (var ho in FindObjectsByType<HurtOverlay>()) { ho.enabled = false; foreach (Transform c in ho.transform) if (!c.GetComponent<HandView>() && !c.GetComponent<Camera>() && c.name != "DuskSky") c.gameObject.SetActive(false); }
            foreach (var hr in FindObjectsByType<Renderer>()) if (hr.sharedMaterial && hr.sharedMaterial.shader && hr.sharedMaterial.shader.name == "Monster/HurtVignette") hr.enabled = false;
            System.IO.Directory.CreateDirectory("/tmp/monster_game/shots/seq");
            return s;
        }
        void LateUpdate()
        {
            if (i >= times.Length) { Destroy(gameObject); return; }
            if (Time.time - t0 < times[i]) return;
            var mr = FindAnyObjectByType<MonsterMR>(); if (!mr) return;
            var cam = mr.cam; const int w = 1200, h = 750;
            var oP = cam.transform.position; var oR = cam.transform.rotation; float oF = cam.fieldOfView; var oT = cam.targetTexture;
            var sky = cam.transform.Find("DuskSky"); if (sky) sky.SetParent(null, true);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            try
            {
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos)); cam.fieldOfView = fov; cam.targetTexture = rt; cam.aspect = (float)w / h; cam.Render();
                RenderTexture.active = rt; var tx = new Texture2D(w, h, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, w, h), 0, 0); tx.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes($"/tmp/monster_game/shots/seq/{nm}_{i:00}.png", tx.EncodeToPNG()); DestroyImmediate(tx);
            }
            finally
            {
                if (sky) { sky.SetParent(cam.transform, false); sky.localPosition = new Vector3(0, 0, 1); }
                cam.targetTexture = oT; cam.ResetAspect(); cam.transform.SetPositionAndRotation(oP, oR); cam.fieldOfView = oF; rt.Release(); DestroyImmediate(rt);
            }
            i++;
        }
    }
}

namespace Monster.Game
{
    // 编辑器自查用（12-17）：记录一段时间里的帧耗时 / 连锁队列峰值 / 倒塌栋数，写到 /tmp/monster_game/framestat.txt
    public class DevFrameStat : MonoBehaviour
    {
        float dur, t0, sum, mx; int n, qMax, slow; MonsterGame g; int fallen0;
        static int Fallen(MonsterGame g) { int c = 0; foreach (var b in g.city.buildings) if (b.h < b.maxH) c++; return c; }
        public static void Start(MonsterGame g, float seconds)
        {
            var s = new GameObject("DevFrameStat").AddComponent<DevFrameStat>();
            s.g = g; s.dur = seconds; s.t0 = Time.realtimeSinceStartup; s.fallen0 = Fallen(g);
        }
        void Update()
        {
            float dt = Time.unscaledDeltaTime * 1000f; sum += dt; n++; mx = Mathf.Max(mx, dt); if (dt > 33f) slow++;
            qMax = Mathf.Max(qMax, g.ChainQueued);
            if (Time.realtimeSinceStartup - t0 < dur) return;
            System.IO.File.WriteAllText("/tmp/monster_game/framestat.txt", $"frames={n} avg={sum / n:F1}ms max={mx:F1}ms slow(>33ms)={slow} chainQmax={qMax} fallen+={Fallen(g) - fallen0}");
            Destroy(gameObject);
        }
    }
}
#endif
