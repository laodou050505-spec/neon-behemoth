// 12-10 VR「全境沉浸」：可玩城区以外的城市，一直铺到地平线（定稿图 16 的“远景到地平线、不四面环海”）。
// 不可交互、只求便宜：所有楼合成一张网格、一个材质（Monster/VrSkyline：顶点色楼体 + 哈希窗灯 + 距离雾）。
// 街区网格接着可玩城区的网格往外延伸（同样的街区 + 马路间距，马路就是楼与楼之间的空当），越往外街区越大、楼越高：
//   ① 城区边 ~ 12m：和城区同样的 72cm 街区，楼比城区略高；② 12 ~ 30m：两倍街区；③ 30 ~ 75m：四倍街区的摩天楼
// 地面是一整块深色大地（城区地面贴图透明的地方也靠它垫底）
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrBackdrop : MonoBehaviour
    {
        public Material mat;
        Transform root;

        static readonly Color[] Body =
        {
            new(0.16f, 0.17f, 0.24f), new(0.2f, 0.18f, 0.22f), new(0.13f, 0.15f, 0.2f), new(0.22f, 0.2f, 0.26f), new(0.17f, 0.14f, 0.17f),
        };

        /// <summary>zone = 可玩城区（VrLevels.Zones 摆的那一整块）；fog = 地平线雾色（跟天幕的地平线一致）</summary>
        public void Build(Zone zone, Color fog, int seed)
        {
            var sh = Shader.Find("Monster/VrSkyline");
            mat = new Material(sh) { name = "VrSkyline" };
            mat.SetColor("_Fog", fog);
            root = new GameObject("VrBackdrop").transform;
            var c = zone.Center; var R = zone.u; var F = zone.v;
            float half = zone.w / 2, pitch = 3 * CityConst.Cell * VrLevels.K, block = 2 * CityConst.Cell * VrLevels.K;
            var rnd = new System.Random(seed);
            float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

            var v = new List<Vector3>(); var col = new List<Color>(); var uv = new List<Vector4>(); var tri = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Color k, Vector4 ua, Vector4 ub, Vector4 uc, Vector4 ud)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(cc); v.Add(d);
                col.Add(k); col.Add(k); col.Add(k); col.Add(k); uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
            }
            // 一栋楼：中心 p（地面）、沿 R / F 的半宽、高；窗格：列宽 cw、层高 fh
            void Box(Vector3 p, float hx, float hz, float h, Color k, float cw, float fh)
            {
                float s = Rf(0, 97);
                var x = R * hx; var z = F * hz; var up = Vector3.up * h;
                Vector3[] q = { p - x - z, p + x - z, p + x + z, p - x + z };   // 底面四角（逆时针从左前看）
                float[] len = { hx * 2, hz * 2, hx * 2, hz * 2 };
                for (int e = 0; e < 4; e++)
                {
                    var a = q[e]; var b = q[(e + 1) % 4]; float L = len[e] / cw, H = h / fh;
                    // 外法线朝外：从外面看 a → b 是从左到右
                    Quad(a, b, b + up, a + up, k * (e % 2 == 0 ? 1f : 0.82f), new Vector4(0, 0, s, 1), new Vector4(L, 0, s, 1), new Vector4(L, H, s, 1), new Vector4(0, H, s, 1));
                }
                var top = k * 1.15f;
                Quad(q[0] + up, q[1] + up, q[2] + up, q[3] + up, top, Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero);
            }
            // 地面
            {
                float G = 90; var g = c + Vector3.down * 0.003f; var k = new Color(0.035f, 0.036f, 0.055f).linear;
                Quad(g - R * G - F * G, g + R * G - F * G, g + R * G + F * G, g - R * G + F * G, k,Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero);
            }
            // 三圈街区
            (float r0, float r1, int mult, float hMin, float hMax)[] rings = { (0, 12, 1, 0.4f, 1.2f), (12, 30, 2, 1.1f, 3.6f), (30, 75, 4, 2.2f, 8f) };
            int n = 0;
            foreach (var (r0, r1, m, hMin, hMax) in rings)
            {
                float P = pitch * m, B = P - pitch + block;   // 大街区 = m 个小街区并成一块（中间的路也盖楼），外面留一条路宽
                int N = Mathf.CeilToInt(r1 / P) + 1;
                for (int ix = -N; ix <= N; ix++)
                    for (int iz = -N; iz <= N; iz++)
                    {
                        // 街区中心：和城区网格对齐（城区中心那个街区在 (0, 0)）
                        float cx = ix * P, cz = iz * P; float r = Mathf.Sqrt(cx * cx + cz * cz);
                        if (r < r0 || r >= r1) continue;
                        if (Mathf.Abs(cx) - B / 2 < half + 0.02f && Mathf.Abs(cz) - B / 2 < half + 0.02f) continue;   // 和可玩城区重叠
                        var bc = c + R * cx + F * cz;
                        float t = Mathf.InverseLerp(r0, r1, r);
                        // 每个街区 1～4 栋：随机切成 1 / 2 / 4 块
                        int cut = rnd.NextDouble() < 0.35 ? 1 : rnd.NextDouble() < 0.5 ? 2 : 4;
                        for (int k = 0; k < cut; k++)
                        {
                            float sx = cut == 4 ? (k % 2 == 0 ? -1 : 1) : cut == 2 ? (k == 0 ? -1 : 1) : 0, sz = cut == 4 ? (k < 2 ? -1 : 1) : 0;
                            float lw = cut == 1 ? B : B / 2, ld = cut == 4 ? B / 2 : B;
                            var p = bc + R * (sx * B / 4) + F * (sz * B / 4);
                            float h = Mathf.Lerp(hMin, hMax, t * 0.6f) * Rf(0.55f, 1.5f);
                            if (rnd.NextDouble() < 0.04) h *= 1.8f;   // 偶尔一栋地标高楼
                            var kk = (Body[rnd.Next(Body.Length)] * Rf(0.85f, 1.1f)).linear; kk.a = 1;   // 顶点色不做色彩空间换算：按线性值写进去，否则在线性工作流里被提亮成灰白
                            float fh = 0.03f * VrLevels.K * m, cw = 0.026f * VrLevels.K * m;   // 越远窗格越大（避免远处窗格细到闪）
                            Box(p, lw / 2 * Rf(0.72f, 0.9f), ld / 2 * Rf(0.72f, 0.9f), h, kk, cw, fh);
                            n++;
                        }
                    }
            }
            var mesh = new Mesh { name = "vr_backdrop", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetColors(col); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            var go = new GameObject("Skyline"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            Debug.Log($"[怪兽][VR] 远景楼群 {n} 栋，{v.Count} 顶点 / {tri.Count / 3} 三角面");
        }

        /// <summary>亮灯波（进场用）：lit = 整体亮灯程度，radius = 灯已经亮到离玩家多近（米）</summary>
        public void SetLights(float lit, float radius) { if (mat) { mat.SetFloat("_Lit", lit); mat.SetFloat("_LitR", radius); } }

        void OnDestroy() { if (root) Destroy(root.gameObject); if (mat) Destroy(mat); }
    }
}
