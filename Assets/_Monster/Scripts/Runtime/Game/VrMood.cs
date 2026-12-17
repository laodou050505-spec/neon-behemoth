// 12-16 用户看完场景三～五概念图：每个场景要看得出不同，别都像同一个东西 —— 但画风必须统一。
//   画风不动（三渲二描边、模块楼同一张图集、楼身暗 + 窗灯稀疏）；变的是“氛围”：
//   天幕（天顶 / 地平线 / 脚下 / 月亮 / 云的颜色和云量 / 星星）、地平线雾色（远景楼和海面都融进这个雾）、环境光偏色，外加每个场景一样招牌氛围件（VrAtmos）。
//   场景一 霓虹街区：1-1 / 1-2 黄昏余晖，1-3 夜市暖夜（小雨）
//   场景二 霓虹港湾：海雾 —— 青绿的地平线、冷月亮亮、云少星多
//   场景三 霓虹枢纽：低云压城 —— 云底被城里的钠灯照成琥珀色，没有月亮、星星很少
//   场景四 霓虹总部：干净冷峻 —— 钢蓝黑的天、深夜大雨（12-17），远处几道探照灯光柱慢慢扫天
//   场景五 霓虹天穹：紫夜 —— 紫色的天和地平线（穹顶的青色细线从这片紫里透出来），星星最满
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrMood
    {
        public Color zenith, horizon, ground, glow, moon, cloudLit, cloudDark, ambient = Color.white;
        public float band = 0.5f, haze = 1, stars = 1, clouds = 0.5f, cloudScale = 0.45f, stretch = 1, moonSize = 0.032f, moonElev = 25;   // clouds：云的噪声阈值（越小云越多）；moonElev：月亮仰角（度，负 = 太阳在地平线下的黄昏）
        /// <summary>地平线雾色（远景楼群、海面都融进它）= 天空在地平线上的颜色</summary>
        /// <summary>12-17 天气（VrWeather）：rain 雨量 0～1、wet 路面湿度 0～1、seaFog 海雾浓度、storm 有闪电雷声</summary>
        public float rain, wet, seaFog; public bool storm;
        public Color Fog => new(horizon.r + glow.r, horizon.g + glow.g, horizon.b + glow.b);

        /// <summary>当前 VR 关属于第几个场景（关卡号 "3-2" 的第一位）；不在 VR = 0</summary>
        public static int Scene => VrLevels.On ? (PreviewScene > 0 ? PreviewScene : VrLevels.Cur.id[0] - '0') : 0;
        /// <summary>编辑器验收用：强制按某个场景的氛围出图（0 = 按关卡）</summary>
        public static int PreviewScene;
        /// <summary>这一关的天空氛围（不在 VR = null，MR 用 DuskSky 原来那套）</summary>
        public static VrMood Cur => VrLevels.On ? For(Scene, VrLevels.Cur.market) : null;
        public static VrMood For(int scene, bool market = false) => scene switch { 2 => Harbor, 3 => Hub, 4 => Hq, 5 => Dome, _ => market ? Market : Dusk };

        // 场景一（1-1 / 1-2）：黄昏将入夜 —— 太阳刚落，地平线一抹粉橙余晖，云底被晚霞照成玫瑰色，天顶深蓝，星星刚出来
        static readonly VrMood Dusk = new()
        {
            zenith = new(0.014f, 0.016f, 0.07f), horizon = new(0.22f, 0.07f, 0.15f), ground = new(0.012f, 0.01f, 0.04f), glow = new(0.2f, 0.06f, 0.12f),
            moon = new(1f, 0.52f, 0.36f, 0.75f), moonElev = -2, cloudLit = new(0.55f, 0.2f, 0.28f), cloudDark = new(0.05f, 0.035f, 0.1f),
            stars = 0.55f, band = 0.15f, clouds = 0.49f, cloudScale = 0.4f,
        };
        // 1-3 夜市：入夜的暖夜 —— 夜市的暖光把低空染成琥珀粉；12-17 起下小雨，月亮藏进云里
        static readonly VrMood Market = new()
        {
            zenith = new(0.008f, 0.008f, 0.03f), horizon = new(0.08f, 0.04f, 0.09f), ground = new(0.01f, 0.008f, 0.02f), glow = new(0.17f, 0.08f, 0.06f),
            moon = new(1f, 0.9f, 0.75f, 0f), moonElev = 24, moonSize = 0.032f, cloudLit = new(0.24f, 0.13f, 0.13f), cloudDark = new(0.02f, 0.015f, 0.035f),
            ambient = new(1.05f, 0.97f, 0.92f), stars = 0.25f, band = 0.1f, clouds = 0.47f, rain = 0.3f, wet = 0.6f,   // 12-17 夜市小雨（月亮藏进云里、星星少）
        };
        // 场景二 霓虹港湾：海雾 —— 青绿的地平线、又大又亮的冷月亮（海面上一道月光）、云少星多
        static readonly VrMood Harbor = new()
        {
            zenith = new(0.004f, 0.012f, 0.03f), horizon = new(0.04f, 0.095f, 0.115f), ground = new(0.004f, 0.012f, 0.018f), glow = new(0.025f, 0.08f, 0.09f),
            moon = new(0.78f, 0.92f, 1f, 0.8f), moonElev = 22, moonSize = 0.04f, cloudLit = new(0.12f, 0.22f, 0.26f), cloudDark = new(0.008f, 0.02f, 0.03f),
            ambient = new(0.85f, 1f, 1.05f), stars = 1f, band = 0.8f, clouds = 0.54f, cloudScale = 0.55f, stretch = 2.2f, seaFog = 1, wet = 0.25f,   // 12-17 海雾
        };
        // 场景三 霓虹枢纽：低云压城 —— 厚厚的低云被城里的钠灯照成琥珀色，没有月亮、星星几乎看不见
        static readonly VrMood Hub = new()
        {
            zenith = new(0.014f, 0.01f, 0.014f), horizon = new(0.09f, 0.045f, 0.022f), ground = new(0.016f, 0.01f, 0.008f), glow = new(0.19f, 0.085f, 0.032f),
            moon = new(1f, 0.75f, 0.5f, 0f), cloudLit = new(0.34f, 0.17f, 0.075f), cloudDark = new(0.035f, 0.022f, 0.02f),
            ambient = new(1.08f, 0.96f, 0.82f), stars = 0.2f, band = 0, clouds = 0.37f, cloudScale = 0.5f, haze = 1.3f, rain = 0.6f, wet = 0.85f, storm = true,   // 12-17 雷暴
        };
        // 场景四 霓虹总部：干净冷峻 —— 钢蓝黑的天、高空几缕拉长的卷云，月亮小而冷；远处探照灯光柱扫天（VrAtmos）
        static readonly VrMood Hq = new()
        {
            zenith = new(0.002f, 0.005f, 0.016f), horizon = new(0.018f, 0.032f, 0.07f), ground = new(0.003f, 0.005f, 0.014f), glow = new(0.028f, 0.045f, 0.095f),
            moon = new(0.62f, 0.72f, 1f, 0f), moonElev = 32, moonSize = 0.026f, cloudLit = new(0.08f, 0.11f, 0.2f), cloudDark = new(0.005f, 0.008f, 0.02f),
            ambient = new(0.85f, 0.92f, 1.12f), stars = 0.3f, band = 0.15f, clouds = 0.43f, stretch = 4, cloudScale = 0.5f, haze = 0.8f, rain = 1, wet = 1,   // 12-17 深夜大雨（月亮藏在云后，探照灯光柱在雨里更显眼）
        };
        // 场景五 霓虹天穹：紫夜 —— 紫色的天和地平线（穹顶的青色细线从这片紫里透出来），星星最满
        static readonly VrMood Dome = new()
        {
            zenith = new(0.01f, 0.004f, 0.03f), horizon = new(0.075f, 0.022f, 0.1f), ground = new(0.01f, 0.004f, 0.02f), glow = new(0.12f, 0.035f, 0.15f),
            moon = new(0.86f, 0.76f, 1f, 0.5f), moonElev = 36, moonSize = 0.034f, cloudLit = new(0.22f, 0.09f, 0.28f), cloudDark = new(0.016f, 0.006f, 0.03f),
            ambient = new(1f, 0.86f, 1.1f), stars = 1f, band = 1f, clouds = 0.6f,
        };

        /// <summary>天空材质（VrSky）填参数；alpha 一律 1（VR 是全不透明的天）</summary>
        public void ApplySky(Material m)
        {
            static Color O(Color c) { c.a = 1; return c; }
            m.SetColor("_Zenith", O(zenith)); m.SetColor("_Horizon", O(horizon)); m.SetColor("_Ground", O(ground)); m.SetColor("_Glow", O(glow)); m.SetColor("_Sun", moon);
            m.SetColor("_CloudLit", O(cloudLit)); m.SetColor("_CloudDark", O(cloudDark));
            m.SetFloat("_CloudAmt", clouds); m.SetFloat("_Seed", VrLevels.Current * 13.7f);   // 12-17 每关云的排布不一样
             m.SetFloat("_Band", band); m.SetFloat("_Haze", haze); m.SetFloat("_CloudScale", cloudScale); m.SetFloat("_CloudStretch", stretch); m.SetFloat("_MoonSize", moonSize);
        }
        /// <summary>月亮方向：沿给定的水平方位、按本场景的仰角抬起来</summary>
        public Vector3 MoonDir(Vector3 dir) { dir.y = 0; dir.Normalize(); float e = moonElev * Mathf.Deg2Rad; return dir * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e); }
    }

    /// <summary>12-16 每个场景的招牌氛围件（画风统一，只是多一样东西让场景认得出来）。场景重新加载时随场景一起销毁</summary>
    public class VrAtmos : MonoBehaviour
    {
        readonly List<(Transform t, Material m, float phase, float yaw0)> beams = new();

        public void Init(Zone zone, Vector3 center)
        {
            if (VrMood.Scene == 4) BuildSearchlights(zone, center);
            gameObject.AddComponent<VrWeather>().Init(zone, center);   // 12-17 天气
        }

        // 场景四：城外远处（6～9m，雾里）几座楼顶的探照灯，冷白光柱慢慢来回扫天 —— 公司城的戒备感；淡、慢，不抢城里的灯
        void BuildSearchlights(Zone zone, Vector3 c)
        {
            var sh = Shader.Find("Monster/VrBeam"); if (!sh) return;
            var mesh = Cone();
            var f = zone.v; f.y = 0; f.Normalize(); var r = Vector3.Cross(Vector3.up, f);
            // 方位（相对玩家正前方，度）：左前、右前、正右偏后、左后 —— 转身也能看到一两道
            float[] yaws = { -38, 30, 105, -140 }; float[] dists = { 7.5f, 8.5f, 7f, 9f };
            for (int i = 0; i < yaws.Length; i++)
            {
                var d = Quaternion.AngleAxis(yaws[i], Vector3.up) * f;
                var go = new GameObject("Searchlight" + i); go.transform.SetParent(transform, false);
                go.transform.position = c + d * dists[i] + Vector3.up * 0.9f;
                var m = new Material(sh) { name = "vr_searchlight" }; m.SetColor("_Color", new Color(0.5f, 0.6f, 0.9f)); m.SetFloat("_K", 0.45f);
                var cg = new GameObject("Cone"); cg.transform.SetParent(go.transform, false); cg.transform.localScale = new Vector3(0.9f, 0.9f, 30);
                cg.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = cg.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                beams.Add((go.transform, m, i * 1.7f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg));
            }
        }

        static Mesh Cone()
        {
            const int S = 16; var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>(); var T = new List<int>();
            for (int i = 0; i <= S; i++)
            {
                float a = i * Mathf.PI * 2 / S; var o = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                V.Add(o * 0.02f); N.Add(o); UV.Add(new Vector2(i / (float)S, 0));
                V.Add(o + Vector3.forward); N.Add(o); UV.Add(new Vector2(i / (float)S, 1));
            }
            for (int i = 0; i < S; i++) { int a = i * 2; T.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 }); }
            var mesh = new Mesh { name = "vr_searchlight" }; mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0);
            mesh.bounds = new Bounds(Vector3.forward * 0.5f, Vector3.one * 2.2f);
            return mesh;
        }

        void Update()
        {
            float t = Time.time;
            foreach (var b in beams)
            {
                // 光柱大致朝城外偏上（背向玩家，不扫到脸上），左右各摆 25°、仰角 40～62° 慢慢变
                float yaw = b.yaw0 + 25 * Mathf.Sin(t * 0.16f + b.phase), pitch = 51 + 11 * Mathf.Sin(t * 0.11f + b.phase * 1.3f);
                b.t.rotation = Quaternion.Euler(-pitch, yaw, 0);
            }
        }
    }
}
