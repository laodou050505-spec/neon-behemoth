// 12-10 用户：VR 里玩家脚下不要像专门留出来的一块空地，可以是废墟，但别占太多性能。
// 玩家（巨兽）是从这里冒出来的 —— 正中那个街区是一栋塌掉的砖楼：裂开、微微翘起的地基板，沿四边断断续续的矮残墙，
// 两块斜靠着的楼板，几十块碎块和几根钢筋头。全部贴地（最高约 5cm，手伸下去拆近圈的楼时不挡），
// 用砖楼模块的同一张图集（墙 / 底商 / 楼板 / 屋面 / 金属分区，所有楼型的图集分区一样），合成一个网格、一个材质，约一千个三角面。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrRuin : MonoBehaviour
    {
        Transform root; Material mat; Mesh mesh;
        // 暂停台的柱子立在废墟街区里（PauseButton）：左前方各 0.15m，斜板和碎块让开这一圈
        public const float PostU = 0.15f, PostV = 0.15f;
        static bool NearPost(Vector3 p, float r) => new Vector2(p.x + PostU, p.z - PostV).magnitude < r;
        // 模块图集分区（Tools/blender_buildings.py 的统一布局，meta.json 的 atlas）：u0, v0, u1, v1
        static readonly Vector4 Wall = new(0, 0.5f, 0.5f, 1), Base = new(0, 0, 0.5f, 0.4f), Slab = new(0.25f, 0.4f, 0.5f, 0.5f),
                                Roof = new(0.5f, 0.25f, 0.75f, 0.5f), Metal = new(0.5f, 0, 0.75f, 0.25f);

        readonly List<Vector3> V = new(), N = new(); readonly List<Vector2> UV = new(); readonly List<int> T = new();
        System.Random rnd;
        float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        public void Build(Zone zone, int seed)
        {
            OnDestroy(); V.Clear(); N.Clear(); UV.Clear(); T.Clear();   // 换关重建
            rnd = new System.Random(seed);
            var set = ModuleSet.Get(Style.Brick);
            mat = new Material(CityMaterials.Toon) { name = "vr_ruin" };
            if (set != null) mat.SetTexture("_BaseMap", set.albedo);
            mat.SetFloat("_OutlineWidth", 0);
            mat.SetColor("_BaseColor", new Color(0.82f, 0.8f, 0.84f));   // 烟熏过，比完好的楼暗一点
            float half = CityConst.Cell * VrLevels.K;   // 一个街区边长 2 格 → 半边 1 格

            // ① 地基板：3×3 块，接缝错开，每块微微翘起；缺两块露出下面
            int skipA = rnd.Next(9), skipB = rnd.Next(9);
            float[] cut = { -half, -half / 3 + Rf(-0.03f, 0.03f), half / 3 + Rf(-0.03f, 0.03f), half };
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    if (i * 3 + j == skipA || i * 3 + j == skipB) continue;
                    float x0 = cut[i] + 0.004f, x1 = cut[i + 1] - 0.004f, z0 = cut[j] + 0.004f, z1 = cut[j + 1] - 0.004f;
                    var rot = Quaternion.Euler(Rf(-5, 5), Rf(-8, 8), Rf(-5, 5));
                    Box(new Vector3((x0 + x1) / 2, 0.004f + Rf(-0.002f, 0.004f), (z0 + z1) / 2), new Vector3(x1 - x0, 0.008f, z1 - z0), rot, rnd.NextDouble() < 0.5 ? Slab : Roof);
                }
            // ② 残墙：沿四边一段一段，高低不齐、有缺口
            for (int side = 0; side < 4; side++)
            {
                for (float a = -half; a < half - 0.01f; a += 0.05f)
                {
                    if (rnd.NextDouble() < 0.3) continue;
                    float h = Rf(0.006f, 0.045f), len = 0.05f - 0.004f;
                    var p = side switch
                    {
                        0 => new Vector3(a + len / 2, h / 2, -half + 0.006f),
                        1 => new Vector3(a + len / 2, h / 2, half - 0.006f),
                        2 => new Vector3(-half + 0.006f, h / 2, a + len / 2),
                        _ => new Vector3(half - 0.006f, h / 2, a + len / 2),
                    };
                    bool alongX = side < 2;
                    var rot = Quaternion.Euler(Rf(-4, 4), Rf(-3, 3), Rf(-6, 6));
                    Box(p, alongX ? new Vector3(len, h, 0.012f) : new Vector3(0.012f, h, len), rot, h > 0.025f ? Base : Wall);
                    // 墙头偶尔露出钢筋
                    if (rnd.NextDouble() < 0.18)
                        Box(p + Vector3.up * (h / 2 + 0.008f), new Vector3(0.0015f, 0.02f, 0.0015f), Quaternion.Euler(Rf(-25, 25), 0, Rf(-25, 25)), Metal);
                }
            }
            // ③ 斜靠着的两块楼板（一边着地，一边搭在碎块上）
            for (int k = 0; k < 2; k++)
            {
                Vector3 p; int tries = 0;
                do p = new Vector3(Rf(-half * 0.6f, half * 0.6f), 0.022f, Rf(-half * 0.6f, half * 0.6f)); while (NearPost(p, 0.1f) && ++tries < 20);
                Box(p, new Vector3(Rf(0.09f, 0.13f), 0.008f, Rf(0.06f, 0.09f)), Quaternion.Euler(Rf(14, 22) * (rnd.NextDouble() < 0.5 ? 1 : -1), Rf(0, 180), Rf(-6, 6)), Slab);
            }
            // ④ 碎块：多半堆在墙根和板缝里，半埋在地基里
            for (int k = 0; k < 46; k++)
            {
                float sz = Rf(0.006f, 0.024f);
                Vector3 p;
                if (rnd.NextDouble() < 0.6)
                {
                    int side = rnd.Next(4); float a = Rf(-half, half), in_ = Rf(0.01f, 0.06f);
                    p = side switch { 0 => new(a, 0, -half + in_), 1 => new(a, 0, half - in_), 2 => new(-half + in_, 0, a), _ => new(half - in_, 0, a) };
                }
                else p = new Vector3(Rf(-half, half), 0, Rf(-half, half));
                if (NearPost(p, 0.035f)) continue;
                p.y = sz * 0.3f;
                Box(p, new Vector3(sz, sz * Rf(0.5f, 0.9f), sz * Rf(0.6f, 1.1f)), Quaternion.Euler(Rf(0, 360), Rf(0, 360), Rf(0, 360)), rnd.NextDouble() < 0.7 ? Wall : Base);
            }

            mesh = new Mesh { name = "vr_ruin" };
            mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0); mesh.RecalculateBounds();
            root = new GameObject("VrRuin").transform;
            root.SetPositionAndRotation(zone.Center, Quaternion.LookRotation(VrLevels.On ? VrLevels.Front : zone.v));
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = root.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Debug.Log($"[怪兽][VR] 脚下废墟 {T.Count / 3} 三角面");
        }

        // 一个盒子：每个面在图集分区里取一块和面大小成比例的窗口（约 15cm 一整块分区），位置随机
        void Box(Vector3 c, Vector3 size, Quaternion r, Vector4 reg)
        {
            var h = size * 0.5f;
            Vector3[] n = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var f in n)
            {
                // 面的两条边方向
                Vector3 u = Mathf.Abs(f.y) > 0.5f ? Vector3.right : Vector3.Cross(Vector3.up, f), v = Vector3.Cross(f, u);
                float hu = Mathf.Abs(Vector3.Dot(h, u)), hv = Mathf.Abs(Vector3.Dot(h, v)), hf = Mathf.Abs(Vector3.Dot(h, f));
                var fc = c + r * (f * hf);
                var a = fc + r * (-u * hu - v * hv); var b = fc + r * (u * hu - v * hv); var cc = fc + r * (u * hu + v * hv); var d = fc + r * (-u * hu + v * hv);
                float rw = reg.z - reg.x, rh = reg.w - reg.y;
                float uw = Mathf.Min(1, hu * 2 / 0.15f) * rw, vh = Mathf.Min(1, hv * 2 / 0.15f) * rh;
                float u0 = reg.x + Rf(0, rw - uw), v0 = reg.y + Rf(0, rh - vh);
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(cc); V.Add(d);
                var nw = r * f; for (int k = 0; k < 4; k++) N.Add(nw);
                UV.Add(new Vector2(u0, v0)); UV.Add(new Vector2(u0 + uw, v0)); UV.Add(new Vector2(u0 + uw, v0 + vh)); UV.Add(new Vector2(u0, v0 + vh));
                // v = Cross(f, u)：从外面看 a→b→c→d 是顺时针（Unity 正面）
                T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }
        }

        void OnDestroy() { if (root) Destroy(root.gameObject); if (mat) Destroy(mat); if (mesh) Destroy(mesh); }
    }
}
