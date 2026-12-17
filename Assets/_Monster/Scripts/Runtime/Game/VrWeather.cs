// 12-17 天气（VR 全套；MR 的雨夜关只有闪电 + 雷声 + 城区里一层淡低雾，见 InitMr）。每个场景一种（数值在 VrMood 里）：
//   场景一 1-1 / 1-2 晴（黄昏）、1-3 夜市小雨；场景二 海雾；场景三 雷暴（中雨 + 闪电 + 雷声）；场景四 大雨；场景五 晴（满天星，结局天亮）
//   · 雨：头部周围的雨丝（Monster/VrRain，位置全在着色器里算，CPU 每帧只传一个头的位置）+ 自己的雨声循环
//   · 路湿：全局量 _Wet / _RainAmt / _WetSky —— CityGround（城里的路）、VrStreet（城外的路）压暗 + 反射天色 + 雨点涟漪，路灯光斑朝玩家拉成倒影（CityGlowAdd 的 _WetK）
//   · 闪电：全局量 _Flash / _FlashL —— VrSky 在闪电方位画一道电光、云从里面亮起来，CityToon 的楼朝闪电那面被照亮，雨丝跟着亮；
//     一道闪电闪两三下（预警 → 主闪 → 余闪），0.4～1.8 秒后雷声传来（越晚越远：越小声、越闷）—— 有来路有去向，不是凭空一响
//   · 海雾：复用进场的低雾（VrEntry.BuildMist），清空半径放到城区外：只铺在海面和远处，不挡玩家眼前的城
using UnityEngine;

namespace Monster.Game
{
    public class VrWeather : MonoBehaviour
    {
        VrMood mood; Transform head; float ground;
        Material rainMat; Mesh rainMesh; AudioSource rainSrc, thunderSrc;
        GameObject fogGo; Material fogMat;
        float nextBolt, flashT = -10, thunderAt = -1, thunderVol, thunderPitch;
        /// <summary>编辑器验收用：立刻打一道闪电（delay = 雷声延迟）</summary>
        public static VrWeather I;
        /// <summary>编辑器截图用：≥ 0 时闪电亮度定在这个值（不随时间变）</summary>
        public static float HoldFlash = -1;

        public void Init(Zone zone, Vector3 center)
        {
            I = this; mood = VrMood.Cur; ground = center.y;
            if (mood == null) { enabled = false; return; }
            var cam = Camera.main; head = cam ? cam.transform : null;
            Shader.SetGlobalFloat("_Wet", mood.wet); Shader.SetGlobalFloat("_RainAmt", mood.rain); Shader.SetGlobalFloat("_Flash", 0);
            var f = mood.Fog; Shader.SetGlobalColor("_WetSky", new Color(f.r * 1.5f + 0.02f, f.g * 1.5f + 0.022f, f.b * 1.5f + 0.03f));
            if (mood.rain > 0) BuildRain();
            if (mood.seaFog > 0) BuildSeaFog(center);
            nextBolt = Time.time + Random.Range(5f, 8f);
        }

        /// <summary>MR 的雨夜关（time = "rain"）：不下雨丝、路面不湿（真实房间里不合适），只有闪电 + 雷声，城区里一层很淡、很矮的低雾（只铺在城区范围内，边上淡出，不漫到真实地板上）</summary>
        public void InitMr(Zone zone)
        {
            I = this; mood = new VrMood { storm = true }; ground = zone.origin.y;
            Shader.SetGlobalFloat("_Wet", 0); Shader.SetGlobalFloat("_RainAmt", 0); Shader.SetGlobalFloat("_Flash", 0);
            var c = zone.Center; float S = Vector3.Distance(zone.Point(0, 0), zone.Point(zone.w, zone.h)) * 0.5f;
            (fogGo, fogMat) = VrEntry.BuildMist(c, S, 0.35f);
            if (fogGo)
            {
                fogGo.name = "MrMist"; fogGo.transform.SetParent(transform, true);
                fogMat.SetFloat("_Far", S * 0.95f); fogMat.SetFloat("_Alpha", 0.45f); fogMat.SetFloat("_R", -0.6f); fogMat.SetFloat("_NScale", 14);   // 不留清空圈；噪声按桌上小城的尺寸放大（原尺度是给 44m 大雾的）
                fogMat.SetColor("_Color", new Color(0.3f, 0.32f, 0.42f)); fogMat.SetColor("_Color2", new Color(0.24f, 0.25f, 0.34f));
            }
            nextBolt = Time.time + Random.Range(6f, 10f);
        }

        // ───────── 雨丝：2600 条，按雨量只显示前几成 ─────────
        void BuildRain()
        {
            var sh = Shader.Find("Monster/VrRain"); if (!sh) return;
            const int N = 2600; var rnd = new System.Random(17);
            var V = new Vector3[N * 4]; var U0 = new Vector2[N * 4]; var U1 = new Vector4[N * 4]; var T = new int[N * 6];
            for (int i = 0; i < N; i++)
            {
                var s = new Vector4((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble(), (i + 0.5f) / N);
                for (int c = 0; c < 4; c++) { U1[i * 4 + c] = s; U0[i * 4 + c] = new Vector2(c == 0 || c == 3 ? -1 : 1, c < 2 ? 0 : 1); }
                int b = i * 4; T[i * 6] = b; T[i * 6 + 1] = b + 1; T[i * 6 + 2] = b + 2; T[i * 6 + 3] = b; T[i * 6 + 4] = b + 2; T[i * 6 + 5] = b + 3;
            }
            rainMesh = new Mesh { name = "vr_rain" }; rainMesh.vertices = V; rainMesh.uv = U0; rainMesh.SetUVs(1, U1); rainMesh.triangles = T;
            rainMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000);   // 位置在着色器里算：包围盒给大，永不被剔除
            rainMat = new Material(sh) { name = "vr_rain" };
            float r = mood.rain;
            rainMat.SetFloat("_Amt", r); rainMat.SetFloat("_Ground", ground);
            rainMat.SetFloat("_Fall", Mathf.Lerp(2.6f, 3.8f, r)); rainMat.SetFloat("_Len", Mathf.Lerp(0.045f, 0.075f, r)); rainMat.SetFloat("_Alpha", Mathf.Lerp(0.38f, 0.5f, r));
            var f = mood.Fog; rainMat.SetColor("_Color", new Color(0.5f + f.r * 0.6f, 0.55f + f.g * 0.6f, 0.68f + f.b * 0.6f));   // 灰蓝为主，带一点这个场景的天色
            var go = new GameObject("VrRain"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = rainMesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = rainMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            rainSrc = gameObject.AddComponent<AudioSource>(); rainSrc.clip = Resources.Load<AudioClip>("Audio/amb_rain"); rainSrc.loop = true; rainSrc.spatialBlend = 0;
            rainSrc.volume = MonsterAudio.SfxVol * Mathf.Lerp(0.22f, 0.5f, r); if (rainSrc.clip) rainSrc.Play();
        }

        // ───────── 海雾（场景二）：低雾只铺在城区外（清空半径 2.5m），颜色是港湾的青灰 ─────────
        void BuildSeaFog(Vector3 c)
        {
            (fogGo, fogMat) = VrEntry.BuildMist(c, 42); if (!fogGo) return;
            fogGo.name = "VrSeaFog"; fogGo.transform.SetParent(transform, true);
            var f = mood.Fog;
            fogMat.SetFloat("_R", 2.5f); fogMat.SetFloat("_Alpha", 0.9f * mood.seaFog); fogMat.SetFloat("_Sea", 1);
            fogMat.SetColor("_Color", new Color(0.3f + f.r, 0.35f + f.g * 0.6f, 0.38f + f.b * 0.5f));   // 月光下的海雾：灰白偏青（比海水亮、比霓虹青灰）
            fogMat.SetColor("_Color2", new Color(f.r * 1.15f + 0.02f, f.g * 1.12f + 0.02f, f.b * 1.12f + 0.02f));   // 远处的雾 = 地平线雾色：海天交界被雾吃掉，没有一道硬线
        }

        /// <summary>打一道闪电：方位大致在玩家前方 ±110°（转身也偶尔能在背后看到），雷声 delay 秒后传来</summary>
        public void Bolt(float delay = -1)
        {
            var fv = VrLevels.On ? VrLevels.Front : (head ? head.forward : Vector3.forward); float fwd = Mathf.Atan2(fv.x, fv.z) * Mathf.Rad2Deg;
            float a = (fwd + Random.Range(-110f, 110f)) * Mathf.Deg2Rad;
            Shader.SetGlobalVector("_FlashL", new Vector4(Mathf.Sin(a) * 0.95f, 0.3f, Mathf.Cos(a) * 0.95f, Random.Range(0f, 50f)));
            flashT = Time.time;
            if (delay < 0) delay = Random.Range(0.4f, 1.8f);
            thunderAt = Time.time + delay; thunderVol = Mathf.Lerp(1f, 0.55f, (delay - 0.4f) / 1.4f); thunderPitch = Mathf.Lerp(1.05f, 0.82f, (delay - 0.4f) / 1.4f);
        }

        static float Pulse(float t, float s, float d) => t < s ? 0 : Mathf.Exp(-(t - s) / d);
        void LateUpdate()
        {
            if (mood == null) return;   // 编辑器里播放中重新编译会清空（真机不会）
            if (rainMat && head) rainMat.SetVector("_Center", head.position);
            if (!head && Camera.main) head = Camera.main.transform;
            if (rainSrc) rainSrc.volume = MonsterAudio.SfxVol * Mathf.Lerp(0.22f, 0.5f, mood.rain);
            if (!mood.storm) return;
            if (Time.time > nextBolt) { Bolt(); nextBolt = Time.time + Random.Range(9f, 17f); }
            // 一道闪电闪三下：先一下弱的（预警）→ 主闪 → 余闪，0.8 秒内结束
            float t = Time.time - flashT;
            float k = t > 1.2f ? 0 : Mathf.Clamp01(0.35f * Pulse(t, 0, 0.03f) * (t < 0.07f ? 1 : 0) + Pulse(t, 0.09f, 0.07f) * (t >= 0.09f ? 1 : 0) + 0.55f * Pulse(t, 0.3f, 0.09f));
            Shader.SetGlobalFloat("_Flash", HoldFlash >= 0 ? HoldFlash : k);
            if (thunderAt > 0 && Time.time >= thunderAt)
            {
                thunderAt = -1;
                if (!thunderSrc) { thunderSrc = gameObject.AddComponent<AudioSource>(); thunderSrc.clip = Resources.Load<AudioClip>("Audio/sfx_thunder"); thunderSrc.spatialBlend = 0; }
                if (thunderSrc.clip) { thunderSrc.volume = MonsterAudio.SfxVol * 0.75f * thunderVol; thunderSrc.pitch = thunderPitch; thunderSrc.Play(); }
            }
        }

        void OnDestroy()
        {
            if (I == this) I = null;
            Shader.SetGlobalFloat("_Wet", 0); Shader.SetGlobalFloat("_RainAmt", 0); Shader.SetGlobalFloat("_Flash", 0);
            if (rainMat) Destroy(rainMat); if (rainMesh) Destroy(rainMesh); if (fogMat) Destroy(fogMat);
            if (fogGo) { var mf = fogGo.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) Destroy(mf.sharedMesh); }
        }
    }
}
