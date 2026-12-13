// 12-11 VR 串关：前面拆过的关留在身后的地平线上 —— 每拆过一关，身后远处（11～16 米）多一片还在冒烟的废墟：
//   三根卡通烟柱（和城里塌楼的烟同一种块状烟团，往上飘、被风吹歪、越高越大越淡），底下一团跳动的火光打在地上。
//   不用游戏里的烟（GameView 暂停时不更新）：自己画，进场睁眼时就已经在冒烟。转身就能看到“我是从那边一路拆过来的”
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrRemnants : MonoBehaviour
    {
        class Col { public Vector3 p; public float rate, cd, h; }
        class Puff { public Vector3 p, v; public float age, life, s; public int seed; }
        readonly List<Col> cols = new(); readonly List<Puff> puffs = new();
        readonly List<(Material m, float ph)> fires = new();
        FxBatch batch; Vector3 wind;
        static Texture2D glowTex;

        public static VrRemnants Build(Transform parent, Vector3 c, Vector3 R, Vector3 F, int levels, bool seaLeft = false)
        {
            var go = new GameObject("VrRemnants"); go.transform.SetParent(parent, false);
            var m = go.AddComponent<VrRemnants>();
            var mat = new Material(Shader.Find("Monster/FxPuff")) { enableInstancing = true, name = "remnant_smoke", renderQueue = 2450 };
            mat.SetFloat("_SrcBlend", 1); mat.SetFloat("_DstBlend", 0); mat.SetFloat("_ZWrite", 1);
            m.batch = new FxBatch(FxBatch.Blob(), mat);
            m.wind = (R * 0.7f + F * 0.3f).normalized * 0.08f;
            var rnd = new System.Random(77);
            for (int j = 0; j < levels; j++)
            {
                // 第 j 关（0 = 1-1）：身后偏左 / 偏右交替，越早的关越远
                float ang = 180 + (j % 2 == 0 ? -24 : 30) + j * 6, dist = 11 + j * 4.5f;
                if (seaLeft) ang = 180 - 16 - j * 9;   // 12-12 港湾关左边是海：前几关的废墟都留在身后偏右的陆地上
                var dir = Quaternion.AngleAxis(ang, Vector3.up) * F;
                var cen = c + dir * dist;
                for (int k = 0; k < 3; k++)
                {
                    var p = cen + Quaternion.AngleAxis(k * 120 + (float)rnd.NextDouble() * 40, Vector3.up) * F * (0.5f + (float)rnd.NextDouble() * 0.9f);
                    m.cols.Add(new Col { p = p, rate = 0.16f + k * 0.05f, h = 1 });
                }
                m.fires.Add((Fire(go.transform, cen, 2.6f), (float)rnd.NextDouble() * 6));
            }
            // 先让烟柱“已经冒了一阵”：预演 13 秒，第一眼就是完整的烟柱而不是刚冒头
            for (int i = 0; i < 260; i++) m.Step(0.05f);
            return m;
        }

        static Material Fire(Transform parent, Vector3 p, float r)
        {
            if (!glowTex)
            {
                glowTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "remnant_glow" };
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { float d = Mathf.Clamp01(new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f); glowTex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(1 - d, 2f))); }
                glowTex.Apply();
            }
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(g.GetComponent<Collider>()); g.name = "RemnantFire";
            g.transform.SetParent(parent, false); g.transform.SetPositionAndRotation(p + Vector3.up * 0.01f, Quaternion.Euler(90, 0, 0)); g.transform.localScale = Vector3.one * r * 2;
            var m = new Material(Shader.Find("Monster/CityGlowAdd")) { name = "remnant_fire" }; m.SetTexture("_BaseMap", glowTex);
            var mr = g.GetComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return m;
        }

        void Step(float dt)
        {
            foreach (var c in cols)
            {
                c.cd -= dt;
                if (c.cd > 0) continue;
                c.cd = c.rate * Random.Range(0.8f, 1.2f);
                puffs.Add(new Puff { p = c.p + Random.insideUnitSphere * 0.12f, v = Vector3.up * Random.Range(0.5f, 0.6f) + Random.insideUnitSphere * 0.04f, life = Random.Range(11f, 13f), s = Random.Range(0.22f, 0.32f), seed = Random.Range(0, 999) });
            }
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var p = puffs[i]; p.age += dt;
                if (p.age >= p.life) { puffs.RemoveAt(i); continue; }
                float k = p.age / p.life;
                p.v.y *= 1 - dt * 0.06f;
                p.p += (p.v + wind * (0.3f + k * 2.2f)) * dt;   // 越往上被风吹得越歪
            }
        }

        void Update()
        {
            if (batch == null) return;   // 编辑器播放中重编译后不可序列化字段被清空
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Step(dt);
            for (int i = 0; i < puffs.Count; i++)
            {
                var p = puffs[i]; float k = p.age / p.life;
                // 卡通烟：0.15 秒鼓起来，往上越来越大，最后缩没；底下被火光映成橙色、往上变成灰紫
                float pop = k < 0.04f ? k / 0.04f : k > 0.8f ? Mathf.Pow(1 - (k - 0.8f) / 0.2f, 0.7f) : 1;
                float s = p.s * (1 + 2.4f * k) * pop;
                var col = Color.Lerp(new Color(0.5f, 0.25f, 0.15f), new Color(0.12f, 0.1f, 0.15f), Mathf.SmoothStep(0, 1, Mathf.Clamp01(k / 0.12f)));   // Mathf.SmoothStep 是“在两数之间插值”，不是 shader 的阈值 smoothstep
                batch.Add(p.p, Quaternion.Euler(p.seed * 23, p.seed * 37, 0), Vector3.one * s, col, k < 0.12f ? 0.6f * (1 - k / 0.12f) : 0);
            }
            batch.Draw();
            float t = Time.time;
            foreach (var (m, ph) in fires)
                if (m) m.SetColor("_Color", new Color(1f, 0.45f, 0.16f) * (0.55f + 0.12f * Mathf.Sin(t * 7 + ph) + 0.08f * Mathf.Sin(t * 13.3f + ph * 2)));
        }
    }
}
