// 12-08「现实入侵」：城市脚下（第三版）。
// 用户（看过概念图 15、浮岛版、平面版之后）：城市要有纵深，地面不是一张平面，可以带一点沙盘感；照概念图做；城市不拉伸；桥要好看。
//   · 每块城区是一整块有厚度的地块：顶面草地，四周是岩石 / 土层的立面（不规整、略往里收），下沿再往下一截渐隐进薄雾；
//   · 主城在高一层的台地上（CityLayout.TerraceH），港口区低一层，贴着主城：交界处就是主城露出来的一道岩石台阶；
//   · 主城和右翼之间一道笔直的峡谷：两边是岩壁，谷底一条小河，靠玩家那头河水冲出峡谷落下去成瀑布，下面是雾；
//     一座斜拉桥垂直跨过峡谷，两头正好落在两边的马路上；
//   · 不再有路沿 / 步行道 / 串灯那一圈方框（那是沙盘味的来源，见 CityEdge 里跳过 rock 城区）。
// 按真实尺寸在城市缩放之后生成，挂在城市根节点下（不跟着出场动画长）。
using System.Collections.Generic;
using UnityEngine;

namespace Monster
{
    public partial class CityBuilder
    {
        const float PadM = 0.035f;    // 地块比城区每边多出来的（自由边）
        // 12-08 用户：断崖别太陡、别像一刀切下去 —— 立面改成一道往下收的斜坡：上沿先圆圆地往下弯（草皮包过边），
        // 往下越来越陡、一路往里收（总共收进 SlabIn），最后一截才渐隐进雾里。自由边还带不规则的进出
        const float SlabT = 0.06f;    // 立面高（顶面往下）
        const float SlabIn = 0.04f;   // 立面从上沿到底一共往里收多少
        const float SkirtH = 0.04f;   // 立面下面再往下渐隐的那一截
        const float PadY = -0.0028f;  // 顶面（草地）高度：比城区地面低，马路透明处露出草地
        static Texture2D rockTex, skirtTex, streakTex, puffTex;

        // ───────── 有厚度的地块（12-08 第四版：轮廓跟着“哪里有地”走）─────────
        // 用户：边缘别全是方方正正的块，城市边缘规划别这么死板。城区缺了街区以后，地块轮廓按下面这样算：
        //   1. 在城区平面上铺一张 4mm 的格子图，标出哪里有地（马路 / 街区 / 河面）、哪里是别的城区；
        //   2. 距离场（每个点离最近的地有多远，进地里为负）；轮廓 = 距离等于“草坡宽”的那条等值线 ——
        //      自由边草坡宽 4.5～6.5cm 起伏（不是一条直线），挨着别的城区宽度收到 0（接缝处是直壁 / 台阶），峡谷两边 4mm；
        //   3. 等值线（marching squares）抽出来，模糊一下再平滑：凸角自然是 ≥4.5cm 的圆角，缺口的凹角也是圆的；
        //   4. 立面每个点沿自己的法线往里收（凸角处收的距离不超过圆角半径，不会交叉翻面）；顶面草地用耳切法三角化（轮廓不是凸的）。
        const float FreeM = 0.045f, FreeMVar = 0.02f;
        const float Close = 0.10f, CloseVar = 0.05f;   // 闭运算半径（10～15cm 起伏）
        CanyonInfo canyon;

        void BuildRocks()
        {
            canyon = CanyonSpan();
            // 12-08 第六版：所有城区脚下是一整座山。山顶 = 最低那块城区的草地往下 3.5cm；每块城区的岩壁只做到山顶稍下
            feet.Clear(); footUV.Clear(); mtTop = 1e9f;
            foreach (var z in city.zones) if (z.rock) mtTop = Mathf.Min(mtTop, z.origin.y + PadY - 0.035f);
            foreach (var z in city.zones) if (z.rock) BuildSlab(z);
            if (canyon != null) BuildCanyon(canyon);
            BuildMountain();
            foreach (var z in city.zones) if (z.rock && z.LandRows <= 0) BuildRiverFall(z);
            foreach (var z in city.zones) if (z.rock) BuildRoadblocks(z);
            foreach (var z in city.zones) if (z.rock) BuildFringe(z);
        }

        // 12-08 用户：城市边缘别留太空，多加点建筑和小构筑物 —— 草地外沿（离崖边 2～5cm）每隔 6～11cm 找一块空地，
        // 摆水塔 / 信号塔 / 小棚屋 / 路边霓虹小广告牌 / 配电箱 / 一堆石头（树要能捏起来，走的是街道那套，这里不种树）。
        // 每个都过 GrassFree（整块在草地上、不压马路街区、不碰楼树灯和已摆的东西），离玩家近的地方不放高的
        void BuildFringe(Zone z)
        {
            if (!groundLoop.TryGetValue(z, out var L) || L.Count < 8) return;
            float c = z.cell; var rng = new Rng((uint)(Mathf.Abs(z.id.GetHashCode()) % 9973) + 401u);
            var mats = new List<Material> { CityMaterials.Solid("#3a3644"), CityMaterials.Solid("#c9b8a6"), CityMaterials.Solid("#8f9bb0"), CityMaterials.Solid("#b98a6a"), CityMaterials.Solid("#7d4e44"),
                CityMaterials.Glow("#ff3355", 1.8f), CityMaterials.Glow("#ff4fb8", 1.5f), CityMaterials.Glow("#3ec5ff", 1.5f), CityMaterials.Solid("#6f7d6a"), CityMaterials.Solid("#e0c34a") };
            var boulder = new Material(CityMaterials.Toon) { name = "boulder" }; boulder.SetTexture("_BaseMap", MountTex()); boulder.SetFloat("_OutlineWidth", 0.0008f); mats.Add(boulder);
            const int Dark = 0, Tank = 1, Steel = 2, Wood = 3, Roof = 4, Red = 5, Pink = 6, Cyan = 7, Box = 8, Yel = 9, Rock = 10;
            var parts = new List<CombineInstance>[mats.Count]; for (int i = 0; i < parts.Length; i++) parts[i] = new List<CombineInstance>();
            var box = CityMeshes.Box(); var cyl = CityMeshes.Cylinder(12); var roofM = CityMeshes.Pyramid(); var cone = CityMeshes.Cylinder(12, 0.08f);
            int n = L.Count; var cum = new float[n + 1];
            for (int i = 0; i < n; i++) cum[i + 1] = cum[i] + (L[(i + 1) % n] - L[i]).magnitude;
            float per = cum[n]; var stuff = SmallStuff();
            Vector3? outlet = canyon != null ? new Vector3((canyon.xa + canyon.xb) * 0.5f, 0, canyon.zNear) : null;
            int placed = 0;
            // 两排：靠崖边一排（2.4～5cm）+ 再往里一排（6～11cm，草地宽的地方才放得下）
            for (int row = 0; row < 2; row++)
            for (float s0 = rng.Range(0, 0.05f); s0 < per; s0 += row == 0 ? rng.Range(0.05f, 0.09f) : rng.Range(0.07f, 0.12f))
            {
                int i = 0; while (i < n - 1 && cum[i + 1] < s0) i++;
                var A = L[i]; var B = L[(i + 1) % n]; float f = (s0 - cum[i]) / Mathf.Max(1e-6f, cum[i + 1] - cum[i]);
                var p2 = Vector2.Lerp(A, B, f); var t2 = (B - A).normalized; var n2 = new Vector2(t2.y, -t2.x);
                var p3 = new Vector3(p2.x, GrassY(z), p2.y); var nn = new Vector3(n2.x, 0, n2.y);
                var inward = GroundDist(z, p3 + nn * 0.01f) > GroundDist(z, p3 - nn * 0.01f) ? nn : -nn;
                if (OtherLand(z, p3 - inward * 0.02f, 0.004f)) continue;                                  // 贴着别的城区 / 峡谷对岸
                if (outlet.HasValue && new Vector2(p3.x - outlet.Value.x, p3.z - outlet.Value.z).magnitude < 0.1f) continue;   // 瀑布口
                float dP = float.IsNaN(Player.x) ? 9 : (new Vector2(p3.x, p3.z) - Player).magnitude;
                // 类型：0 水塔 1 信号塔 2 小棚屋 3 霓虹小广告牌 4 配电箱 5 石头堆（离玩家 55cm 内只放矮的）
                int type = dP < 0.55f ? new[] { 2, 4, 5, 2, 5 }[rng.Int(0, 4)] : new[] { 0, 1, 2, 2, 3, 3, 4, 5, 5 }[rng.Int(0, 8)];
                Vector2 half = type switch { 0 => new(0.24f * c, 0.24f * c), 1 => new(0.14f * c, 0.14f * c), 2 => new(0.3f * c, 0.24f * c), 3 => new(0.36f * c, 0.08f * c), 4 => new(0.2f * c, 0.12f * c), _ => new(0.22f * c, 0.22f * c) };
                Quaternion rot;
                if (type == 3 && !float.IsNaN(Player.x)) { var to = new Vector3(Player.x - p3.x, 0, Player.y - p3.z); rot = Quaternion.LookRotation(-to.normalized, Vector3.up); }   // 广告牌牌面朝玩家
                else rot = Quaternion.LookRotation(-inward, Vector3.up) * Quaternion.Euler(0, rng.Range(-25f, 25f), 0);
                var spot = GrassSpot(z, p3 + inward * (row == 0 ? rng.Range(0.024f, 0.05f) : rng.Range(0.06f, 0.11f)), 0.025f, half, rot, 0.01f, 0.006f);
                if (!spot.HasValue) continue;
                var o = spot.Value;
                void Add(int m, Mesh mesh, Vector3 lp, Vector3 sz, Quaternion? lr = null) => parts[m].Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(o + rot * lp, rot * (lr ?? Quaternion.identity), sz) });
                float top = 0;
                switch (type)
                {
                    case 0:   // 水塔：四条腿 + 斜撑 + 圆罐 + 尖顶
                        foreach (var (lx, lz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) Add(Dark, box, new Vector3(lx * 0.15f * c, 0, lz * 0.15f * c), new Vector3(0.03f * c, 0.9f * c, 0.03f * c));
                        Add(Dark, box, new Vector3(0, 0.45f * c, 0), new Vector3(0.32f * c, 0.025f * c, 0.32f * c));
                        Add(Tank, cyl, new Vector3(0, 0.9f * c, 0), new Vector3(0.46f * c, 0.34f * c, 0.46f * c));
                        Add(Roof, cone, new Vector3(0, 1.24f * c, 0), new Vector3(0.5f * c, 0.14f * c, 0.5f * c));
                        top = 1.38f * c; break;
                    case 1:   // 信号塔：细塔身 + 三道横杆 + 顶上红灯
                        Add(Dark, box, Vector3.zero, new Vector3(0.18f * c, 0.04f * c, 0.18f * c));
                        Add(Steel, box, Vector3.zero, new Vector3(0.06f * c, 1.7f * c, 0.06f * c));
                        for (int k = 1; k <= 3; k++) Add(Steel, box, new Vector3(0, (0.45f + k * 0.3f) * c, 0), new Vector3(0.22f * c, 0.02f * c, 0.02f * c));
                        Add(Red, cyl, new Vector3(0, 1.7f * c, 0), new Vector3(0.07f * c, 0.06f * c, 0.07f * c));
                        top = 1.76f * c; break;
                    case 2:   // 小棚屋：墙 + 坡顶 + 门
                        { float w = 0.56f * c, d = 0.42f * c, h = 0.28f * c;
                          Add(rng.Chance(0.5f) ? Wood : Steel, box, Vector3.zero, new Vector3(w, h, d));
                          Add(Roof, roofM, new Vector3(0, h, 0), new Vector3(w * 1.12f, 0.14f * c, d * 1.15f));
                          Add(Dark, box, new Vector3(-w * 0.2f, 0, -d * 0.5f - 0.0004f), new Vector3(w * 0.26f, h * 0.7f, 0.002f));
                          top = h + 0.14f * c; }
                        break;
                    case 3:   // 路边霓虹小广告牌：两根柱 + 深色背板 + 发光牌面
                        { float w = 0.66f * c, h = 0.3f * c, y = 0.48f * c;
                          foreach (float sx in new[] { -0.32f, 0.32f }) Add(Dark, box, new Vector3(sx * w, 0, 0), new Vector3(0.035f * c, y, 0.035f * c));
                          Add(Dark, box, new Vector3(0, y, 0.006f), new Vector3(w + 0.03f * c, h + 0.03f * c, 0.02f * c));
                          Add(rng.Chance(0.5f) ? Pink : Cyan, box, new Vector3(0, y + 0.015f * c, -0.004f), new Vector3(w, h, 0.004f));
                          top = y + h; }
                        break;
                    case 4:   // 配电箱：两三个箱子 + 黄色警示条
                        for (int k = 0, nk = rng.Int(2, 3); k < nk; k++)
                        {
                            var lp = new Vector3((k - (nk - 1) * 0.5f) * 0.13f * c, 0, 0); float h = rng.Range(0.14f, 0.2f) * c;
                            Add(Box, box, lp, new Vector3(0.11f * c, h, 0.09f * c));
                            Add(Yel, box, lp + new Vector3(0, h * 0.6f, -0.046f * c), new Vector3(0.1f * c, 0.02f * c, 0.002f));
                            top = Mathf.Max(top, h);
                        }
                        break;
                    default:  // 石头堆
                        for (int k = 0, nk = rng.Int(2, 4); k < nk; k++)
                        {
                            float sz = rng.Range(0.12f, 0.22f) * c;
                            Add(Rock, RockChunk(rng.Int(0, 3)), new Vector3(rng.Range(-0.12f, 0.12f) * c, sz * 0.3f, rng.Range(-0.12f, 0.12f) * c), new Vector3(sz * 1.2f, sz, sz * 1.1f), Quaternion.Euler(rng.Range(-15, 15), rng.Range(0, 360), rng.Range(-15, 15)));
                            top = Mathf.Max(top, sz);
                        }
                        break;
                }
                stuff.Add(new Bounds(o + Vector3.up * top * 0.5f, new Vector3(half.x * 2.4f, top, half.x * 2.4f)));
                placed++;
            }
            if (placed == 0) return;
            var root = new GameObject("Fringe_" + z.id).transform; root.SetParent(this.root, false);
            for (int m = 0; m < mats.Count; m++)
            {
                if (parts[m].Count == 0) continue;
                var mesh = new Mesh { name = "fringe" + m, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.CombineMeshes(parts[m].ToArray(), true, true); mesh.RecalculateBounds();
                var go = new GameObject("F" + m); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mats[m];
            }
        }

        // 12-08 用户：路的边要和地图边对上，路的尽头可以有路障，更真实 ——
        // 每条断头路（往前没路了、后面有路；不是 T 字路口、前面也不是接着走的别的城区 / 桥）在尽头横一道红白条纹路障，旁边两个锥桶，路障顶上两盏小黄灯
        void BuildRoadblocks(Zone z)
        {
            float c = z.cell; int nx = z.Cols, ny = z.LandRows;
            var mats = new[] { CityMaterials.Solid("#2b2833"), CityMaterials.Solid("#e8433a"), CityMaterials.Solid("#f1eeea"), CityMaterials.Solid("#ff8a1f"), CityMaterials.Glow("#ffb020", 1.6f) };
            var parts = new List<CombineInstance>[mats.Length]; for (int i = 0; i < parts.Length; i++) parts[i] = new List<CombineInstance>();
            var box = CityMeshes.Box(); var cone = CityMeshes.Cylinder(10, 0.12f); var cyl = CityMeshes.Cylinder(8);
            float? bz = null;
            if (canyon != null && canyon.gyBridge >= 0) bz = canyon.east.Point(0, (canyon.gyBridge + 0.5f) * canyon.east.cell).z;
            int count = 0;
            for (int gx = 0; gx < nx; gx++)
                for (int gy = 0; gy < ny; gy++)
                {
                    if (!z.CellLand(gx, gy)) continue;
                    bool rx = gx % 3 == 0, ry = gy % 3 == 0; if (!rx && !ry) continue;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        if (dx != 0 ? !ry : !rx) continue;                                       // 沿着路走的方向
                        if (z.CellLand(gx + dx, gy + dy) || !z.CellLand(gx - dx, gy - dy)) continue;   // 前面还有路 / 后面没路（孤格）
                        if (rx && ry && (dx != 0 ? z.CellLand(gx, gy + 1) || z.CellLand(gx, gy - 1) : z.CellLand(gx + 1, gy) || z.CellLand(gx - 1, gy))) continue;   // T 字路口
                        var dirW = (z.u * dx + z.v * dy).normalized;
                        var endW = z.Point((gx + 0.5f + dx * 0.5f) * c, (gy + 0.5f + dy * 0.5f) * c);
                        if (OtherLand(z, endW + dirW * c * 0.6f, 0.003f)) continue;            // 接缝：路接到别的城区
                        if (bz.HasValue && Mathf.Abs(endW.z - bz.Value) < c && endW.x > canyon.xa - 2 * c && endW.x < canyon.xb + 2 * c) continue;   // 桥头
                        var rot = Quaternion.LookRotation(dirW, Vector3.up);                    // 本地 x = 横跨路面
                        var o = endW - dirW * c * 0.2f; o.y = z.origin.y;
                        void Add(int m, Mesh mesh, Vector3 lp, Vector3 sz, float yaw = 0) => parts[m].Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(o + rot * lp, rot * Quaternion.Euler(0, yaw, 0), sz) });
                        float L = c * 0.78f, legH = c * 0.24f;
                        foreach (float sx in new[] { -1f, 1f })
                        {
                            Add(0, box, new Vector3(sx * L * 0.44f, 0, 0), new Vector3(c * 0.05f, legH, c * 0.05f));
                            Add(0, box, new Vector3(sx * L * 0.44f, 0, 0), new Vector3(c * 0.07f, c * 0.025f, c * 0.2f));   // 底脚
                            Add(4, cyl, new Vector3(sx * L * 0.44f, legH, 0), new Vector3(c * 0.06f, c * 0.05f, c * 0.06f));   // 黄灯
                        }
                        // 横板：红白相间 6 段，上下两道
                        for (int band = 0; band < 2; band++)
                            for (int k = 0; k < 6; k++)
                                Add(((k + band) & 1) == 0 ? 1 : 2, box, new Vector3(-L / 2 + L * (k + 0.5f) / 6, legH * (band == 0 ? 0.72f : 0.36f), 0), new Vector3(L / 6 + 0.0002f, c * 0.06f, c * 0.03f));
                        // 两个锥桶：路障前面（靠城里那侧）左右各一个
                        foreach (float sx in new[] { -0.3f, 0.3f })
                        {
                            var cp = new Vector3(sx * L, 0, -c * 0.16f);
                            Add(3, cone, cp, new Vector3(c * 0.09f, c * 0.15f, c * 0.09f));
                            Add(2, cyl, cp + new Vector3(0, c * 0.06f, 0), new Vector3(c * 0.07f, c * 0.025f, c * 0.07f));   // 反光白圈
                            Add(0, box, cp, new Vector3(c * 0.12f, c * 0.012f, c * 0.12f));   // 底座
                        }
                        count++;
                    }
                }
            if (count == 0) return;
            var root = new GameObject("Roadblocks_" + z.id).transform; root.SetParent(this.root, false);
            for (int m = 0; m < mats.Length; m++)
            {
                if (parts[m].Count == 0) continue;
                var mesh = new Mesh { name = "roadblock" + m, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.CombineMeshes(parts[m].ToArray(), true, true); mesh.RecalculateBounds();
                var go = new GameObject("RB" + m); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mats[m]; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        bool OtherLand(Zone z, Vector3 p, float pad = 0)
        {
            foreach (var o in city.zones) if (o != z && o.rock && (pad <= 0 ? o.LandAt(p) : o.LandNear(p, pad))) return true;
            return false;
        }
        Zone OtherZone(Zone z, Vector3 p, float pad)
        {
            foreach (var o in city.zones) if (o != z && o.rock && o.LandNear(p, pad)) return o;
            return null;
        }
        bool HigherLand(Zone z, Vector3 p)
        {
            foreach (var o in city.zones) if (o != z && o.rock && o.origin.y > z.origin.y + 0.005f && o.LandNear(p, 0.006f)) return true;
            return false;
        }

        // 河（整片水面的城区）的下游头（a = w）：前面是更低的一段河 → 小跌水；什么都没有 → 从地块边上泻下去
        Zone RiverBelow(Zone z)
        {
            var p = z.Point(z.w + 0.012f, z.h * 0.5f);
            foreach (var o in city.zones) if (o != z && o.rock && o.LandRows <= 0 && o.origin.y < z.origin.y - 0.005f && o.LandAt(p)) return o;
            return null;
        }

        bool RiverAbove(Zone z)
        {
            var p = z.Point(-0.012f, z.h * 0.5f);
            foreach (var o in city.zones) if (o != z && o.rock && o.LandRows <= 0 && o.origin.y > z.origin.y + 0.005f && o.LandAt(p)) return true;
            return false;
        }

        void BuildSlab(Zone z)
        {
            var root = FurnitureRoot(z);
            root.SetPositionAndRotation(z.origin, Quaternion.identity); root.localScale = Vector3.one;
            var rng = new Rng((uint)(Mathf.Abs(z.id.GetHashCode()) % 100000) + 17u);
            float ox = rng.Range(0, 100);
            bool river = z.LandRows <= 0;
            // ── 1. 格子图 ──
            const float R = 0.004f, E = 0.17f;
            int nx = Mathf.CeilToInt((z.w + 2 * E) / R) + 1, ny = Mathf.CeilToInt((z.h + 2 * E) / R) + 1;
            Vector2 AB(int i, int j) => new(-E + i * R, -E + j * R);
            var land = new bool[nx * ny]; var other = new bool[nx * ny]; var notLand = new bool[nx * ny];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    var ab = AB(i, j); int k = j * nx + i;
                    land[k] = z.Land(ab.x, ab.y) || z.LotLand(ab.x, ab.y); notLand[k] = !land[k];   // 郊区小地块也要在草地上
                    other[k] = !land[k] && OtherLand(z, z.Point(ab.x, ab.y));
                }
            var dOut = EDT(land, nx, ny); var dIn = EDT(notLand, nx, ny); var dOth = EDT(other, nx, ny);
            // 峡谷出口（主城和右翼之间的瀑布）前面：别的城区不往外铺草坡（右臂草地会接住瀑布）
            Vector3? outlet = canyon != null && z != canyon.main && z != canyon.east ? new Vector3((canyon.xa + canyon.xb) * 0.5f, 0, canyon.zNear) : null;
            var g = new float[nx * ny]; var sdA = new float[nx * ny];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int k = j * nx + i; var ab = AB(i, j); var wp = z.Point(ab.x, ab.y);
                    float sd = (dOut[k] - dIn[k]) * R, dO = dOth[k] * R;
                    float M = FreeM + FreeMVar * Mathf.PerlinNoise(ox + wp.x * 9f, wp.z * 9f);
                    if (river) M = Mathf.Lerp(0.004f, M, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.02f, 0.08f, z.w - ab.x)));   // 下游头是瀑布口，地块边齐着河口
                    float m = Mathf.Lerp(Mathf.Min(0.004f, dO), M, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.09f, 0.2f, dO)));
                    if (outlet.HasValue) { var d = wp - outlet.Value; d.y = 0; m = Mathf.Lerp(-0.006f, m, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.04f, 0.12f, d.magnitude))); }
                    sdA[k] = sd; g[k] = m;
                }
            // 12-08 第五版：闭运算（先往外胀 Close，再往回收）——一个街区宽的缺口、台阶状的凹角被草坡填平成大弧线，
            // 直边不受影响（胀多少收多少）。只在自己这块城区里填，不会往别的城区 / 峡谷里长。
            {
                var dil = new bool[nx * ny]; var notDil = new bool[nx * ny];
                for (int k = 0; k < nx * ny; k++) { float C = Close + CloseVar * Mathf.PerlinNoise(ox * 0.7f + (k % nx) * R * 4f, (k / nx) * R * 4f); dil[k] = sdA[k] <= C; notDil[k] = !dil[k]; sdA[k] = C; }
                var eOut = EDT(dil, nx, ny); var eIn = EDT(notDil, nx, ny);
                for (int k = 0; k < nx * ny; k++) g[k] = (eOut[k] - eIn[k]) * R + sdA[k] - g[k];
            }
            Blur(g, nx, ny, 4); Blur(g, nx, ny, 4);
            // 12-08 用户：马路伸出地图边、悬在缝上 —— 模糊把拐角磨圆后路角 / 街区角会伸出草地。
            // 陆地格往外 λ 以内一律算“草地里面”（λ = 12mm；贴着别的城区的地方 λ 收到 2mm，不往人家地里长）
            for (int k = 0; k < nx * ny; k++)
            {
                float lam = Mathf.Lerp(0.002f, 0.012f, Mathf.Clamp01(dOth[k] * R / 0.012f));   // 后面的轮廓平滑会把凸角磨进去几毫米，这里多留
                g[k] = Mathf.Min(g[k], (dOut[k] - dIn[k]) * R - lam);
            }
            // ── 2. 等值线 → 轮廓 ──
            var loop = Contour(g, nx, ny);
            if (loop.Count < 8) return;
            var pts = new List<Vector2>(loop.Count); foreach (var q in loop) pts.Add(new Vector2(-E + q.x * R, -E + q.y * R));
            pts = Resample(pts, 0.01f);
            for (int it = 0; it < 2; it++) { var s = new List<Vector2>(pts); int n0 = pts.Count; for (int i = 0; i < n0; i++) pts[i] = s[i] * 0.5f + (s[(i + n0 - 1) % n0] + s[(i + 1) % n0]) * 0.25f; }
            if (Area(pts) < 0) pts.Reverse();   // 统一成逆时针（a 右、b 上）
            int N = pts.Count;
            var nrm = new Vector2[N]; var tan = new Vector2[N];
            for (int i = 0; i < N; i++) { var t = (pts[(i + 2) % N] - pts[(i + N - 2) % N]).normalized; tan[i] = t; nrm[i] = new Vector2(t.y, -t.x); }
            // 凸角的曲率半径：往里收不能超过它
            var rad = new float[N];
            for (int i = 0; i < N; i++)
            {
                var t0 = tan[(i + N - 3) % N]; var t1 = tan[(i + 3) % N];
                float turn = Mathf.Atan2(t0.x * t1.y - t0.y * t1.x, Vector2.Dot(t0, t1));   // 逆时针轮廓：左转 = 凸
                float s = (pts[(i + 3) % N] - pts[(i + N - 3) % N]).magnitude;
                rad[i] = turn > 1e-3f ? s / turn : 1e9f;
            }
            // 急转角旁边的点也不能收太多（否则直边收过了转角圆心，和另一边交叉成燕尾折叠 = 灰白翻面细片）：
            // 允许收的深度从急转角沿轮廓按 1:1 往外放开
            {
                var radC = new float[N];
                for (int i = 0; i < N; i++)
                {
                    float m = rad[i], d = 0;
                    for (int k = 1; k <= 24 && d < 0.06f; k++) { d += (pts[(i + k) % N] - pts[(i + k - 1) % N]).magnitude; m = Mathf.Min(m, rad[(i + k) % N] + d); }
                    d = 0;
                    for (int k = 1; k <= 24 && d < 0.06f; k++) { d += (pts[(i - k + 2 * N) % N] - pts[(i - k + 1 + 2 * N) % N]).magnitude; m = Mathf.Min(m, rad[(i - k + 2 * N) % N] + d); }
                    radC[i] = m;
                }
                rad = radC;
            }
            Vector3 P(Vector2 ab, float y) => z.u * ab.x + z.v * ab.y + Vector3.up * y;
            Vector3 W3(Vector2 ab) => z.origin + P(ab, 0);
            Vector3 O3(Vector2 n) => (z.u * n.x + z.v * n.y).normalized;
            // 每个点：贴着别的城区（直壁）/ 被更高的城区盖住（不做立面）
            var pinned = new bool[N]; var hidden = new bool[N]; var pinD = new float[N];
            float Df = z.origin.y + PadY - mtTop + 0.008f;   // 自由边岩壁一直做到山顶下 8mm（插进山里）
            for (int i = 0; i < N; i++)
            {
                var w = W3(pts[i]); var o = O3(nrm[i]);
                var nb = OtherZone(z, w + o * 0.012f, 0.004f);
                pinned[i] = nb != null || OtherLand(z, w + o * (CityLayout.CanyonW + 0.012f), 0.004f);
                hidden[i] = HigherLand(z, w + o * 0.012f);
                // 贴着更低一层台地的直壁只做到下层草地稍下（原来一律 6cm，在外侧转角戳出下层的崖壁 = 尖角）；贴着峡谷 / 同高的照旧
                pinD[i] = nb != null && nb.origin.y < z.origin.y - 0.005f ? z.origin.y - nb.origin.y + 0.008f : SlabT;
            }
            var cum = new float[N]; for (int i = 1; i < N; i++) cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).magnitude;
            float perim = cum[N - 1] + (pts[0] - pts[N - 1]).magnitude;
            var fk = new float[N]; var pd = new float[N];
            for (int i = 0; i < N; i++)
            {
                pd[i] = pinD[i];
                if (pinned[i]) continue;
                float dmin = 1e9f;
                for (int j = 0; j < N; j++) if (pinned[j]) { float d = Mathf.Abs(cum[i] - cum[j]); d = Mathf.Min(d, perim - d); if (d < dmin) { dmin = d; pd[i] = pinD[j]; } }
                fk[i] = Mathf.SmoothStep(0, 1, Mathf.Clamp01(dmin / 0.15f));   // 直壁 → 斜坡的过渡拉长到 15cm（太短岩壁会剪切翻面）
            }
            // ── 3. 顶面草地 ──
            var tv = new List<Vector3>(); var tu = new List<Vector2>();
            Vector2 TU(Vector2 ab) => new((ab.x + PlinthM) / (z.w + PlinthM * 2), (ab.y + PlinthM) / (z.h + PlinthM * 2));
            foreach (var q in pts) { tv.Add(P(q, PadY)); tu.Add(TU(q)); }
            { var gl = new List<Vector2>(N); foreach (var q in pts) { var w = W3(q); gl.Add(new Vector2(w.x, w.z)); } groundLoop[z] = gl; }
            var tt = EarClip(pts);
            MeshPart(root, "Ground", tv, tu, tt, Mat(TerrainTex(z), "terrain", 0), true).receiveShadows = true;
            // ── 4. 立面 + 渐隐下沿 ──
            var wv = new List<Vector3>(); var wu = new List<Vector2>(); var wt = new List<int>();
            var sv = new List<Vector3>(); var su = new List<Vector2>(); var st = new List<int>();
            const int Rings = 6;
            static float Ty(float t) => Mathf.Pow(t, 1.35f);
            static float Tin(float t) => SlabIn * (1 - Mathf.Pow(1 - t, 1.8f)) * 0.55f + SlabIn * t * 0.45f;
            float In(int i, float t, float per) => Mathf.Min(rad[i] * 0.85f, Mathf.Lerp(t * 0.004f, Tin(t), fk[i]) + fk[i] * (Mathf.PerlinNoise(ox + per * 11f, t * 14f) - 0.5f) * 0.008f * t);
            // 先把每一圈（6 圈立面 + 底沿 + 裙边下沿）每个点往里收好的位置算出来，再消掉交叉：
            // 急转角上相邻两点沿各自法线收进去以后可能前后颠倒（= 翻面的灰白细片），颠倒的两点并到中点
            float yb = PadY - SlabT;
            // 沿距离场的梯度往里走 d（距离场的流线只会汇合、不会交叉）—— 急转角 / 小鼓包处也不会折出燕尾翻面
            float Gs(Vector2 q)
            {
                float fx = Mathf.Clamp((q.x + E) / R, 0, nx - 1.001f), fy = Mathf.Clamp((q.y + E) / R, 0, ny - 1.001f);
                int i0 = (int)fx, j0 = (int)fy; float tx = fx - i0, ty = fy - j0;
                float g00 = g[j0 * nx + i0], g10 = g[j0 * nx + i0 + 1], g01 = g[(j0 + 1) * nx + i0], g11 = g[(j0 + 1) * nx + i0 + 1];
                return Mathf.Lerp(Mathf.Lerp(g00, g10, tx), Mathf.Lerp(g01, g11, tx), ty);
            }
            Vector2 March(Vector2 q, float d)
            {
                float went = 0;
                for (int k = 0; k < 200 && went < d - 1e-5f; k++)
                {
                    var gr = new Vector2(Gs(q + new Vector2(R, 0)) - Gs(q - new Vector2(R, 0)), Gs(q + new Vector2(0, R)) - Gs(q - new Vector2(0, R))) / (2 * R);
                    if (gr.sqrMagnitude < 0.01f) break;   // 到了中轴（两边的流线在这里汇合），不再往里
                    float st = Mathf.Min(0.0015f, d - went);
                    q -= gr.normalized * st; went += st;
                }
                return q;
            }
            var Q = new Vector2[Rings + 2][];
            for (int r = 0; r <= Rings + 1; r++)
            {
                Q[r] = new Vector2[N];
                for (int i = 0; i < N; i++)
                {
                    float d = r <= Rings ? In(i, r / (float)Rings, cum[i]) : Mathf.Min(rad[i] * 0.95f, In(i, 1, cum[i]) + 0.03f * fk[i] + 0.004f);
                    Q[r][i] = March(pts[i], d);
                }
                for (int pass = 0; pass < 6; pass++)
                {
                    bool any = false;
                    for (int i = 0; i < N; i++)
                    {
                        int j = (i + 1) % N;
                        if (Vector2.Dot(Q[r][j] - Q[r][i], pts[j] - pts[i]) > 1e-7f) continue;
                        var mid = (Q[r][i] + Q[r][j]) * 0.5f; Q[r][i] = mid; Q[r][j] = mid; any = true;
                    }
                    if (!any) break;
                }
            }
            float per = 0; int seg0 = -1;
            for (int i = 0; i < N; i++)
            {
                int j = (i + 1) % N;
                float len = (pts[j] - pts[i]).magnitude;
                if (hidden[i] && hidden[j]) { per += len; continue; }
                if (seg0 < 0) seg0 = i;
                int baseW = wv.Count;
                for (int r = 0; r <= Rings; r++)
                {
                    float t = r / (float)Rings;
                    float yI = PadY - Mathf.Lerp(pd[i], Df, fk[i]) * Ty(t), yJ = PadY - Mathf.Lerp(pd[j], Df, fk[j]) * Ty(t);
                    wv.Add(P(Q[r][i], yI)); wu.Add(new Vector2(per / 0.24f, (PadY - yI) / 0.24f));
                    wv.Add(P(Q[r][j], yJ)); wu.Add(new Vector2((per + len) / 0.24f, (PadY - yJ) / 0.24f));
                    if (r < Rings) { int k = baseW + r * 2; wt.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
                }
                per += len;
            }
            if (seg0 >= 0)
            {
                var o0 = O3(nrm[seg0]);
                var rockMat = new Material(CityMaterials.Toon) { name = "rockwall", enableInstancing = true };
                rockMat.SetTexture("_BaseMap", RockTex()); rockMat.SetFloat("_OutlineWidth", 0.0012f);
                FaceOut(MeshPart(root, "Wall", wv, wu, wt, rockMat, false), o0);
            }
            // 岩壁底沿（世界 xz）：拼成整座山的山顶轮廓
            {
                var f = new List<Vector2>(N); foreach (var q in Q[Rings]) { var w = W3(q); f.Add(new Vector2(w.x, w.z)); } feet.Add(f);
                // 贴图坐标也记下来：山体接在这圈底沿下面，从这里接着往下铺，岩块才连得上（不然交界是一道横线）
                float vOff = (z.origin.y + PadY - mtTop) / 0.24f;
                for (int i = 0; i < N; i++) footUV.Add((f[i], cum[i] / 0.24f, vOff));
            }
            // 自由边外沿：零星几颗小光点
            var dots = new List<CombineInstance>(); var cube = CityMeshes.Box();
            for (int i = 0; i < N; i++)
            {
                if (fk[i] < 0.99f || !rng.Chance(0.12f)) continue;
                float sz = rng.Range(0.0012f, 0.0024f);
                var wp = P(pts[i] + nrm[i] * rng.Range(0.004f, 0.04f), PadY - rng.Range(0.0f, 0.07f));
                dots.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(wp, Quaternion.Euler(rng.Range(0, 90), rng.Range(0, 90), 0), Vector3.one * sz) });
            }
            if (dots.Count > 0)
            {
                var m = new Mesh { name = "dots_" + z.id }; m.CombineMeshes(dots.ToArray(), true, true); m.RecalculateBounds();
                var go = new GameObject("EdgeDots"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = CityMaterials.Glow("#a9f6ff", 1.5f); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // 立面网格朝外：第一段立面的第一个三角形法线要和那一段的朝外方向一致；反了就整体翻面
        static void FaceOut(MeshRenderer r, Vector3 outward)
        {
            var mf = r.GetComponent<MeshFilter>(); var m = mf.sharedMesh; if (m.vertexCount < 3) return;
            var v = m.vertices; var t = m.triangles;
            var n = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]);
            if (Vector3.Dot(r.transform.TransformDirection(n), outward) < 0) { for (int i = 0; i < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]); m.triangles = t; m.RecalculateNormals(); }
        }
        static void FaceOutFrom(MeshRenderer r, Vector3 center)
        {
            var mf = r.GetComponent<MeshFilter>(); var m = mf.sharedMesh; if (m.vertexCount < 3) return;
            var o = r.transform.TransformPoint(m.vertices[m.triangles[0]]) - center; o.y = 0; FaceOut(r, o);
        }

        // ───── 几何小工具 ─────
        // 二维欧氏距离变换（Felzenszwalb）：feat = true 的格子距离 0，返回每格到最近 feat 格子的距离（格子单位）
        static float[] EDT(bool[] feat, int nx, int ny)
        {
            const float INF = 1e12f; var f = new float[nx * ny];
            for (int k = 0; k < f.Length; k++) f[k] = feat[k] ? 0 : INF;
            int n = Mathf.Max(nx, ny); var d1 = new float[n]; var f1 = new float[n]; var v = new int[n]; var zz = new float[n + 1];
            void Pass(int len)
            {
                const float BIG = 1e20f;
                float S(int q, int p) => ((f1[q] + q * q) - (f1[p] + p * p)) / (2f * q - 2f * p);
                int k = 0; v[0] = 0; zz[0] = -BIG; zz[1] = BIG;
                for (int q = 1; q < len; q++)
                {
                    float s = S(q, v[k]);
                    while (s <= zz[k]) { k--; s = S(q, v[k]); }
                    k++; v[k] = q; zz[k] = s; zz[k + 1] = BIG;
                }
                k = 0;
                for (int q = 0; q < len; q++) { while (zz[k + 1] < q) k++; float dq = q - v[k]; d1[q] = dq * dq + f1[v[k]]; }
            }
            for (int i = 0; i < nx; i++) { for (int j = 0; j < ny; j++) f1[j] = f[j * nx + i]; Pass(ny); for (int j = 0; j < ny; j++) f[j * nx + i] = d1[j]; }
            for (int j = 0; j < ny; j++) { for (int i = 0; i < nx; i++) f1[i] = f[j * nx + i]; Pass(nx); for (int i = 0; i < nx; i++) f[j * nx + i] = d1[i]; }
            for (int k = 0; k < f.Length; k++) f[k] = f[k] >= INF * 0.5f ? 1e6f : Mathf.Sqrt(f[k]);
            return f;
        }

        static void Blur(float[] g, int nx, int ny, int r)
        {
            var t = new float[g.Length];
            for (int j = 0; j < ny; j++) { float s = 0; int c = 0; for (int i = -r; i < nx + r; i++) { if (i + r < nx) { s += g[j * nx + i + r]; c++; } if (i - r - 1 >= 0) { s -= g[j * nx + i - r - 1]; c--; } if (i >= 0 && i < nx) t[j * nx + i] = s / c; } }
            for (int i = 0; i < nx; i++) { float s = 0; int c = 0; for (int j = -r; j < ny + r; j++) { if (j + r < ny) { s += t[(j + r) * nx + i]; c++; } if (j - r - 1 >= 0) { s -= t[(j - r - 1) * nx + i]; c--; } if (j >= 0 && j < ny) g[j * nx + i] = s / c; } }
        }

        // marching squares：g < 0 是里面，抽出 g = 0 的所有闭合线，返回最长那条（格子坐标）
        static List<Vector2> Contour(float[] g, int nx, int ny)
        {
            var next = new Dictionary<long, long>(); var pos = new Dictionary<long, Vector2>();
            long HK(int i, int j) => ((long)j * nx + i) * 2; long VK(int i, int j) => ((long)j * nx + i) * 2 + 1;
            Vector2 HP(int i, int j) { float a = g[j * nx + i], b = g[j * nx + i + 1]; return new Vector2(i + a / (a - b), j); }
            Vector2 VP(int i, int j) { float a = g[j * nx + i], b = g[(j + 1) * nx + i]; return new Vector2(i, j + a / (a - b)); }
            void Seg(long k0, Vector2 p0, long k1, Vector2 p1) { next[k0] = k1; pos[k0] = p0; pos[k1] = p1; }
            for (int j = 0; j < ny - 1; j++)
                for (int i = 0; i < nx - 1; i++)
                {
                    // 角：0 (i,j) 1 (i+1,j) 2 (i+1,j+1) 3 (i,j+1)；里面（<0）记 1。边：下 H(i,j)、右 V(i+1,j)、上 H(i,j+1)、左 V(i,j)
                    int c = (g[j * nx + i] < 0 ? 1 : 0) | (g[j * nx + i + 1] < 0 ? 2 : 0) | (g[(j + 1) * nx + i + 1] < 0 ? 4 : 0) | (g[(j + 1) * nx + i] < 0 ? 8 : 0);
                    if (c == 0 || c == 15) continue;
                    long B = HK(i, j), Rt = VK(i + 1, j), T = HK(i, j + 1), L = VK(i, j);
                    Vector2 pB() => HP(i, j); Vector2 pR() => VP(i + 1, j); Vector2 pT() => HP(i, j + 1); Vector2 pL() => VP(i, j);
                    // 方向：里面一律在走向的右边（各情形一致才能首尾接上；最后按面积统一成逆时针）
                    switch (c)
                    {
                        case 1: Seg(L, pL(), B, pB()); break;
                        case 2: Seg(B, pB(), Rt, pR()); break;
                        case 3: Seg(L, pL(), Rt, pR()); break;
                        case 4: Seg(Rt, pR(), T, pT()); break;
                        case 6: Seg(B, pB(), T, pT()); break;
                        case 7: Seg(L, pL(), T, pT()); break;
                        case 8: Seg(T, pT(), L, pL()); break;
                        case 9: Seg(T, pT(), B, pB()); break;
                        case 11: Seg(T, pT(), Rt, pR()); break;
                        case 12: Seg(Rt, pR(), L, pL()); break;
                        case 13: Seg(Rt, pR(), B, pB()); break;
                        case 14: Seg(B, pB(), L, pL()); break;
                        case 5: Seg(L, pL(), T, pT()); Seg(Rt, pR(), B, pB()); break;
                        case 10: Seg(B, pB(), L, pL()); Seg(T, pT(), Rt, pR()); break;
                    }
                }
            var used = new HashSet<long>(); List<Vector2> best = new();
            foreach (var k0 in next.Keys)
            {
                if (used.Contains(k0)) continue;
                var l = new List<Vector2>(); long k = k0; int guard = 0;
                while (!used.Contains(k) && next.ContainsKey(k) && guard++ < 1000000) { used.Add(k); l.Add(pos[k]); k = next[k]; }
                if (k == k0 && l.Count > best.Count) best = l;
            }
            return best;
        }

        static List<Vector2> Resample(List<Vector2> p, float step)
        {
            int n = p.Count; float total = 0; for (int i = 0; i < n; i++) total += (p[(i + 1) % n] - p[i]).magnitude;
            int m = Mathf.Max(8, Mathf.RoundToInt(total / step)); float ds = total / m;
            var r = new List<Vector2>(m); int seg = 0; float acc = 0, segLen = (p[1 % n] - p[0]).magnitude;
            for (int k = 0; k < m; k++)
            {
                float s = k * ds;
                while (acc + segLen < s && seg < n - 1) { acc += segLen; seg++; segLen = (p[(seg + 1) % n] - p[seg]).magnitude; }
                float t = segLen > 1e-9f ? (s - acc) / segLen : 0;
                r.Add(Vector2.Lerp(p[seg], p[(seg + 1) % n], Mathf.Clamp01(t)));
            }
            return r;
        }

        static float Area(List<Vector2> p) { float a = 0; for (int i = 0; i < p.Count; i++) { var q = p[i]; var w = p[(i + 1) % p.Count]; a += q.x * w.y - w.x * q.y; } return a * 0.5f; }

        // 耳切法三角化（逆时针多边形）
        static List<int> EarClip(List<Vector2> p)
        {
            int n = p.Count; var idx = new List<int>(n); for (int i = 0; i < n; i++) idx.Add(i);
            var tris = new List<int>(n * 3);
            static float Cr(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            int k = 0, fails = 0;
            while (idx.Count > 3 && fails <= idx.Count)
            {
                int c = idx.Count; int i0 = idx[(k + c - 1) % c], i1 = idx[k % c], i2 = idx[(k + 1) % c];
                Vector2 a = p[i0], b = p[i1], d = p[i2];
                bool ear = Cr(a, b, d) > 1e-12f;
                if (ear)
                    foreach (int j in idx)
                    {
                        if (j == i0 || j == i1 || j == i2) continue;
                        var q = p[j];
                        if (Cr(a, b, q) >= 0 && Cr(b, d, q) >= 0 && Cr(d, a, q) >= 0) { ear = false; break; }
                    }
                if (ear) { tris.Add(i0); tris.Add(i1); tris.Add(i2); idx.RemoveAt(k % c); fails = 0; if (k >= idx.Count) k = 0; }
                else { k = (k + 1) % c; fails++; }
            }
            if (idx.Count >= 3) for (int i = 1; i < idx.Count - 1; i++) { tris.Add(idx[0]); tris.Add(idx[i]); tris.Add(idx[i + 1]); }
            return tris;
        }

        static MeshRenderer MeshPart(Transform parent, string name, List<Vector3> v, List<Vector2> uv, List<int> t, Material mat, bool faceUp)
        {
            var m = new Mesh { name = name }; if (v.Count > 60000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals();
            if (faceUp && m.normals.Length > 0 && m.normals[0].y < 0) { for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]); m.SetTriangles(t, 0); m.RecalculateNormals(); }
            m.RecalculateBounds();
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        // ───────── 峡谷：主城右边和右翼左边之间（两边是两块地块的岩壁）─────────
        class CanyonInfo { public Zone main, east; public float xa, xb, zNear, zFar, topY; public int gyBridge = -1; }

        // 峡谷的范围：主城最右一列和右翼最左一列两边都有地的那一段（最长的连续一段）；桥选这一段里居中的一条马路
        CanyonInfo CanyonSpan()
        {
            var main = city.zones.Find(z => z.rock && z.id == "table"); var east = city.zones.Find(z => z.rock && z.id == "east");
            if (main == null || east == null) return null;
            float c = east.cell; float xm = main.Point(main.w - c * 0.5f, 0).x, xe = east.Point(c * 0.5f, 0).x;
            bool Ok(int gy) { float zz = east.Point(0, (gy + 0.5f) * c).z; return main.LandAt(new Vector3(xm, 0, zz)) && east.LandAt(new Vector3(xe, 0, zz)); }
            int b0 = -1, b1 = -2, st = -1;
            for (int gy = 0; gy <= east.Rows; gy++)
            {
                if (gy < east.Rows && Ok(gy)) { if (st < 0) st = gy; }
                else if (st >= 0) { if (gy - 1 - st > b1 - b0) { b0 = st; b1 = gy - 1; } st = -1; }
            }
            if (b0 < 0 || b1 - b0 < 3) return null;
            var ci = new CanyonInfo { main = main, east = east };
            ci.topY = Mathf.Min(main.origin.y, east.origin.y) + PadY;
            ci.xa = main.Point(main.w, 0).x + 0.004f; ci.xb = east.Point(0, 0).x - 0.004f;
            ci.zFar = east.Point(0, b0 * c).z + 0.004f; ci.zNear = east.Point(0, (b1 + 1) * c).z - 0.004f;   // 两头和地块外沿齐（峡谷两边的草坡宽收到 4mm）
            var roads = new List<int>(); for (int gy = b0; gy <= b1; gy++) if (gy % CityConst.RoadEvery == 0) roads.Add(gy);
            if (roads.Count > 0) ci.gyBridge = roads[roads.Count / 2];
            return ci;
        }

        // ───────── 峡谷：主城右边和右翼左边之间（两边是两块地块的岩壁）─────────
        void BuildCanyon(CanyonInfo ci)
        {
            var main = ci.main; var east = ci.east;
            var root = new GameObject("Canyon").transform; root.SetParent(this.root, false);
            var rng = new Rng(4242);
            float topY = ci.topY;
            float floorY = topY - 0.035f;                      // 谷底：比两边地面低 3.5cm
            float xa = ci.xa, xb = ci.xb, zFar = ci.zFar, zNear = ci.zNear;
            // 谷底 + 河面
            var floorMat = new Material(CityMaterials.Toon) { name = "canyonfloor" }; floorMat.SetTexture("_BaseMap", MountTex()); floorMat.SetFloat("_OutlineWidth", 0);
            var fv = new List<Vector3> { new(xa, floorY, zFar), new(xb, floorY, zFar), new(xa, floorY, zNear), new(xb, floorY, zNear) };
            MeshPart(root, "Floor", fv, new List<Vector2> { new(xa / 0.24f, zFar / 0.24f), new(xb / 0.24f, zFar / 0.24f), new(xa / 0.24f, zNear / 0.24f), new(xb / 0.24f, zNear / 0.24f) }, new List<int> { 0, 2, 1, 1, 2, 3 }, floorMat, true);
            var water = new Material(Shader.Find("Monster/CityWater")) { name = "canyonRiver" };
            float L = zFar - zNear, W = xb - xa;
            water.SetFloat("_Night", night ? 1 : 0); water.SetFloat("_Len", L + 0.3f); water.SetFloat("_Wid", W * 2.4f);
            var rv = new List<Vector3>(); var ru = new List<Vector2>(); var rt = new List<int>();
            for (int i = 0; i <= 12; i++)
            {
                float f = i / 12f, zz = Mathf.Lerp(zFar, zNear, f);
                rv.Add(new Vector3(xa + 0.006f, floorY + 0.004f, zz)); ru.Add(new Vector2((0.15f + f * L) / (L + 0.3f), 0.05f));
                rv.Add(new Vector3(xb - 0.006f, floorY + 0.004f, zz)); ru.Add(new Vector2((0.15f + f * L) / (L + 0.3f), 0.4f));
                if (i < 12) { int k = i * 2; rt.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            MeshPart(root, "River", rv, ru, rt, water, true);
            var rockMat = new Material(CityMaterials.Toon) { name = "rock", enableInstancing = true };
            rockMat.SetTexture("_BaseMap", RockTex()); rockMat.SetFloat("_OutlineWidth", 0.0012f);
            // 出口下面的岩壁：谷底往下到地块底，再往下渐隐（和地块立面同一套贴图）
            {
                float yb = mtTop - 0.008f;
                var ov = new List<Vector3> { new(xa - 0.004f, floorY, zNear), new(xb + 0.004f, floorY, zNear), new(xa - 0.004f, yb, zNear + 0.004f), new(xb + 0.004f, yb, zNear + 0.004f) };
                float ov1 = 0.3f + (floorY - yb) / 0.24f; var ou = new List<Vector2> { new(0, 0.3f), new(W / 0.24f, 0.3f), new(0, ov1), new(W / 0.24f, ov1) };
                var wall = MeshPart(root, "OutletWall", ov, ou, new List<int> { 0, 1, 2, 1, 3, 2 }, rockMat, false);
                FaceOutFrom(wall, new Vector3((xa + xb) * 0.5f, floorY, zNear + 0.2f));
            }
            // 谷底两边的石块（岩壁脚下）
            var parts = new List<CombineInstance>();
            void Chunk(Vector3 p, float sz) => parts.Add(new CombineInstance { mesh = RockChunk(rng.Int(0, 3)), transform = Matrix4x4.TRS(p, Quaternion.Euler(rng.Range(-20, 20), rng.Range(0, 360), rng.Range(-20, 20)), new Vector3(sz * rng.Range(0.85f, 1.25f), sz * rng.Range(0.6f, 0.95f), sz * rng.Range(0.85f, 1.25f))) });
            foreach (var (x, dir) in new[] { (xa, 1f), (xb, -1f) })
                for (float zz = zFar - 0.01f; zz > zNear + 0.01f; zz -= rng.Range(0.012f, 0.02f))
                    Chunk(new Vector3(x + dir * rng.Range(0.004f, 0.012f), floorY + 0.002f, zz), rng.Range(0.012f, 0.02f));
            // 瀑布：峡谷近头的出口，河水冲出来往下落（一片往外弯的水帘，往下渐隐），落到地块下沿以下，下面一团雾
            const float Fall = 0.11f;
            Waterfall(root, new Vector3(xa + 0.008f, floorY + 0.004f, zNear - 0.006f), new Vector3(xb - 0.008f, floorY + 0.004f, zNear - 0.006f), Vector3.back, Fall, true, rng);
            // 瀑布两侧：两堆大石头，从谷底一直往下垒到地块下沿（瀑布是从石头中间冲出来的）
            foreach (var (x, dir) in new[] { (xa, 1f), (xb, -1f) })
                for (int k = 0; k < 3; k++)
                    Chunk(new Vector3(x + dir * rng.Range(-0.002f, 0.008f), floorY + 0.002f - k * 0.004f, zNear + 0.012f - k * 0.012f), rng.Range(0.02f, 0.03f));
            if (parts.Count > 0)
            {
                var m = new Mesh { name = "canyonRocks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.CombineMeshes(parts.ToArray(), true, true); m.RecalculateBounds();
                var go = new GameObject("Rocks"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = rockMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // 桥：落在两边共有的一条马路上（两块城区按格对齐，马路行是同一组 b）
            if (ci.gyBridge >= 0)
            {
                float bz = east.Point(0, (ci.gyBridge + 0.5f) * east.cell).z;
                float xA = main.Point(main.w - 0.5f * main.cell, 0).x, xB = east.Point(0.5f * east.cell, 0).x;
                BuildBridge(root, new Vector3(xA, topY - PadY, bz), new Vector3(xB, topY - PadY, bz), main.cell * 0.72f);
            }
        }

        // 瀑布：lipA → lipB 是水面上的出水口，水帘朝 outDir 往外弯着落 fall 米、往下渐隐；mist = 脚下一团雾
        void Waterfall(Transform root, Vector3 lipA, Vector3 lipB, Vector3 outDir, float fall, bool mist, Rng rng)
        {
            var wv = new List<Vector3>(); var wu = new List<Vector2>(); var wt = new List<int>();
            const int ws = 8, wr = 8; outDir.y = 0; outDir.Normalize();
            float bulge = Mathf.Lerp(0.004f, 0.014f, Mathf.InverseLerp(0.02f, 0.11f, fall));
            for (int r = 0; r <= wr; r++)
            {
                float t = r / (float)wr;
                for (int i = 0; i <= ws; i++)
                {
                    float f = i / (float)ws;
                    var p = Vector3.Lerp(lipA, lipB, f) + Vector3.down * (fall * t) + outDir * (SlabIn * 0.2f * t * (fall / 0.11f) + bulge * Mathf.Sqrt(t));
                    wv.Add(p); wu.Add(new Vector2(f * 1.5f * (lipB - lipA).magnitude / 0.06f, t));
                    if (r < wr && i < ws) { int k = r * (ws + 1) + i; wt.AddRange(new[] { k, k + 1, k + ws + 1, k + 1, k + ws + 2, k + ws + 1 }); }
                }
            }
            var fallMat = new Material(CityMaterials.FadeShader) { name = "waterfall" }; fallMat.SetTexture("_BaseMap", StreakTex()); fallMat.SetColor("_BaseColor", new Color(0.82f, 0.97f, 1f, 1f));
            var wf = MeshPart(root, "Waterfall", wv, wu, wt, fallMat, false);
            wf.gameObject.AddComponent<UvScroll>().speed = new Vector2(0.08f, 0);
            if (!mist) return;
            var puffMat = new Material(CityMaterials.FadeShader) { name = "fallmist" }; puffMat.SetTexture("_BaseMap", PuffTex()); puffMat.SetColor("_BaseColor", new Color(0.88f, 0.92f, 1f, 0.6f));
            var bottom = (lipA + lipB) * 0.5f + Vector3.down * (fall - 0.01f) + outDir * 0.024f;
            for (int k = 0; k < 5; k++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(q.GetComponent<Collider>()); q.name = "Mist"; q.transform.SetParent(root, false);
                q.transform.position = bottom + new Vector3(rng.Range(-0.025f, 0.025f), k * 0.014f, rng.Range(-0.02f, 0.02f));
                q.transform.rotation = Quaternion.Euler(0, k * 36f, 0); q.transform.localScale = Vector3.one * rng.Range(0.08f, 0.13f);
                var qr = q.GetComponent<MeshRenderer>(); qr.sharedMaterial = puffMat; qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // 外侧那条河的下游头：前面接着更低一段河 → 一道小跌水；什么都没有 → 从地块边上泻下去（和峡谷瀑布一样，下面有雾）
        void BuildRiverFall(Zone z)
        {
            float wl = 0.0028f * scale, bw = z.h + 0.035f * scale;   // 和 CityStreets.BuildHarbor 的河面一致（设计尺寸 × 城市比例）
            var below = RiverBelow(z);
            var root = new GameObject("RiverFall_" + z.id).transform; root.SetParent(this.root, false);
            var rng = new Rng((uint)(Mathf.Abs(z.id.GetHashCode()) % 9999) + 3u);
            float fall = below != null ? z.origin.y - below.origin.y + 0.001f : 0.11f;
            Waterfall(root, z.Point(z.w, 0.006f, wl), z.Point(z.w, bw - 0.008f, wl), z.u, fall, below == null, rng);
        }

        // 斜拉桥：桥面 + 护栏 + 车道线 + 峡谷正中一座门形桥塔 + 每侧 4 对斜拉索 + 塔顶航空灯。a / b 是桥两头（马路中线上），桥面高 = 地面
        void BuildBridge(Transform root, Vector3 a, Vector3 b, float BW)
        {
            var e = b - a; e.y = 0; float L = e.magnitude; if (L < 0.03f) return; e.Normalize();
            var mid = (a + b) * 0.5f;
            var rot = Quaternion.LookRotation(e, Vector3.up);
            var deck = PM("#3a3844", 0.0012f); var rail = PM("#d6d2de", 0.0008f); var tower = PM("#e2deea", 0.0012f); var cable = PM("#eeeaf4", 0);
            Transform T(Material m, Vector3 local, Vector3 size, string n, Quaternion? r = null) => Part(root, CityMeshes.Box(), m, mid + rot * local, size, n, rot * (r ?? Quaternion.identity));
            T(deck, new Vector3(0, -0.0045f, 0), new Vector3(BW, 0.0045f, L), "BridgeDeck");
            T(PM("#26242e", 0.0008f), new Vector3(0, -0.009f, 0), new Vector3(BW * 0.6f, 0.0045f, L * 0.96f), "BridgeGirder");
            T(CityMaterials.Glow("#ffd24a", 1.2f), new Vector3(0, 0.0002f, 0), new Vector3(0.0012f, 0.0003f, L * 0.9f), "BridgeLine");
            foreach (var sx in new[] { -1, 1 }) T(rail, new Vector3(sx * (BW / 2 - 0.0008f), 0, 0), new Vector3(0.0014f, 0.0035f, L), "BridgeRail");
            float th = Mathf.Clamp(L * 0.45f, 0.045f, 0.075f);
            foreach (var sx in new[] { -1, 1 }) T(tower, new Vector3(sx * (BW / 2 + 0.0025f), -0.03f, 0), new Vector3(0.004f, th + 0.03f, 0.004f), "BridgeTower");
            T(tower, new Vector3(0, th * 0.86f, 0), new Vector3(BW + 0.009f, 0.0035f, 0.0035f), "BridgeTowerBeam");
            T(tower, new Vector3(0, -0.012f, 0), new Vector3(BW + 0.009f, 0.0035f, 0.0035f), "BridgeTowerBeamLow");
            foreach (var sx in new[] { -1, 1 }) T(CityMaterials.Glow("#ff3344", 2), new Vector3(sx * (BW / 2 + 0.0025f), th + 0.0005f, 0), Vector3.one * 0.003f, "BridgeBeacon");
            foreach (var sx in new[] { -1, 1 })
                foreach (var sz in new[] { -1, 1 })
                    for (int k = 1; k <= 4; k++)
                    {
                        var top = new Vector3(sx * (BW / 2 + 0.0025f), th * (0.97f - k * 0.05f), 0);
                        var bot = new Vector3(sx * (BW / 2 - 0.0008f), 0.0035f, sz * (L / 2) * (0.22f * k));
                        var d = bot - top;
                        Part(root, CityMeshes.Box(), cable, mid + rot * top, new Vector3(0.0007f, d.magnitude, 0.0007f), "BridgeCable", rot * Quaternion.FromToRotation(Vector3.up, d));
                    }
        }

        // ───────── 12-08 第六版：整座山（用户：城市底座要像山岩，底下化成雾，这样也不像沙盘）─────────
        // 1. 每块城区岩壁的底沿拼起来（扫描线填进一张 6mm 格子图），闭运算填掉峡谷口 / 接缝处的缝，再往外 4mm 把岩壁底沿包住；
        // 2. 从这条山顶轮廓往下 26cm：三段陡崖夹两段缓坡（像岩层），每个点沿距离场梯度往里收（流线不交叉），收多少沿周长低频起伏；
        // 3. 岩壁上嵌碎石；最后一段渐隐，山脚绕一圈雾。
        // ── 草地查询（暂停钮、通缉牌、边缘小物件用）──
        readonly Dictionary<Zone, List<Vector2>> groundLoop = new();   // 每块城区草地的外轮廓（世界 xz）
        List<Bounds> smallStuff;
        /// <summary>点（世界）到城区草地轮廓的有符号距离：&gt;0 在草地里面；不是岩石城区返回 -1</summary>
        public float GroundDist(Zone z, Vector3 w)
        {
            if (!groundLoop.TryGetValue(z, out var L)) return -1;
            var p = new Vector2(w.x, w.z); bool inside = false; float best = 1e9f;
            for (int a = 0, b = L.Count - 1; a < L.Count; b = a++)
            {
                var A = L[b]; var B = L[a];
                if ((A.y > p.y) != (B.y > p.y) && p.x < A.x + (p.y - A.y) / (B.y - A.y) * (B.x - A.x)) inside = !inside;
                var ab = B - A; float t = Mathf.Clamp01(Vector2.Dot(p - A, ab) / Mathf.Max(1e-9f, ab.sqrMagnitude));
                best = Mathf.Min(best, (A + ab * t - p).magnitude);
            }
            return inside ? best : -best;
        }
        public bool IsRock(Zone z) => groundLoop.ContainsKey(z);
        public float GrassY(Zone z) => z.origin.y + PadY;
        /// <summary>城区里所有小物件（楼、树、灯、车…）的包围盒，第一次用时收集</summary>
        public List<Bounds> SmallStuff()
        {
            if (smallStuff != null) return smallStuff;
            smallStuff = new List<Bounds>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<Monster.Game.PauseButton>()) continue;
                var b = r.bounds; if (b.extents.x > 0.25f || b.extents.z > 0.25f) continue;   // 地面、岩壁、山体、整片马路
                var n = r.gameObject.name; if (n == "Ground" || n == "Wall" || n == "Cap" || n == "Mist") continue;
                smallStuff.Add(b);
            }
            return smallStuff;
        }
        /// <summary>一块矩形占地（中心 c、半宽 half、朝向 rot）是否整块落在空草地上：离草地边 ≥ edge、离马路 / 街区 ≥ clear、不碰小物件</summary>
        public bool GrassFree(Zone z, Vector3 c, Vector2 half, Quaternion rot, float edge, float clear)
        {
            var ax = rot * Vector3.right; var az = rot * Vector3.forward;
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    var p = c + ax * (half.x * i / 2f) + az * (half.y * j / 2f);
                    if (GroundDist(z, p) < edge) return false;
                    var q = c + ax * ((half.x + clear) * i / 2f) + az * ((half.y + clear) * j / 2f);
                    var l = q - z.origin; if (z.Land(Vector3.Dot(l, z.u), Vector3.Dot(l, z.v))) return false;
                }
            float R = new Vector2(half.x, half.y).magnitude + clear * 0.5f;
            foreach (var b in SmallStuff())
            {
                var d = new Vector2(Mathf.Max(0, Mathf.Abs(c.x - b.center.x) - b.extents.x), Mathf.Max(0, Mathf.Abs(c.z - b.center.z) - b.extents.z));
                if (d.magnitude < R && b.max.y > GrassY(z) - 0.01f && b.min.y < GrassY(z) + 0.3f) return false;
            }
            return true;
        }
        /// <summary>从 target 往外一圈圈找最近的一块空草地（同上的条件），找不到返回 null</summary>
        public Vector3? GrassSpot(Zone z, Vector3 target, float maxR, Vector2 half, Quaternion rot, float edge, float clear)
        {
            for (float rr = 0; rr <= maxR; rr += 0.006f)
            {
                int n = rr < 1e-4f ? 1 : Mathf.Max(8, Mathf.CeilToInt(rr * 2 * Mathf.PI / 0.008f));
                for (int k = 0; k < n; k++)
                {
                    float a = k * Mathf.PI * 2 / n;
                    var c = target + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rr; c.y = GrassY(z);
                    if (GrassFree(z, c, half, rot, edge, clear)) return c;
                }
            }
            return null;
        }

        // 12-08 用户：城市底座像山石、底部是雾（别像沙盘）；之前否过“往下收窄的浮岛” —— 所以是一座从云海里升起来的山：往下越来越宽，山脚没进雾里
        const float MtH = 0.30f, MtOut = 0.18f;
        /// <summary>玩家站的位置（世界 xz）：山脚往外放宽时离玩家至少留 36cm，别伸到身上。NaN = 不限</summary>
        public static Vector2 Player = new(float.NaN, float.NaN);
        float mtTop;
        readonly List<List<Vector2>> feet = new();
        readonly List<(Vector2 p, float u, float v)> footUV = new();   // 每圈城区岩壁底沿各点：世界 xz、岩壁贴图 u、山顶处的 v
        static Texture2D mtTex, mistTex;

        void BuildMountain()
        {
            if (feet.Count == 0) return;
            float x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f;
            foreach (var f in feet) foreach (var p in f) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
            const float R = 0.006f, E = 0.36f;
            x0 -= E; z0 -= E; x1 += E; z1 += E;
            int nx = Mathf.CeilToInt((x1 - x0) / R) + 1, ny = Mathf.CeilToInt((z1 - z0) / R) + 1;
            var ins = new bool[nx * ny]; var xs = new List<float>();
            foreach (var f in feet)
            {
                int n = f.Count;
                for (int j = 0; j < ny; j++)
                {
                    float zz = z0 + j * R; xs.Clear();
                    for (int a = 0, b = n - 1; a < n; b = a++)
                    {
                        var A = f[b]; var B = f[a];
                        if ((A.y > zz) != (B.y > zz)) xs.Add(A.x + (zz - A.y) / (B.y - A.y) * (B.x - A.x));
                    }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                    {
                        int i0 = Mathf.Max(0, Mathf.CeilToInt((xs[k] - x0) / R)), i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((xs[k + 1] - x0) / R));
                        for (int i = i0; i <= i1; i++) ins[j * nx + i] = true;
                    }
                }
            }
            var outs = new bool[nx * ny]; for (int k = 0; k < ins.Length; k++) outs[k] = !ins[k];
            var dO = EDT(ins, nx, ny); var dI = EDT(outs, nx, ny);
            var dil = new bool[nx * ny]; var nd = new bool[nx * ny];
            for (int k = 0; k < ins.Length; k++) { dil[k] = (dO[k] - dI[k]) * R <= Close; nd[k] = !dil[k]; }
            var eO = EDT(dil, nx, ny); var eI = EDT(nd, nx, ny);
            var g = new float[nx * ny];
            for (int k = 0; k < g.Length; k++) g[k] = (eO[k] - eI[k]) * R + Close + 0.002f;   // 山顶轮廓收进城区岩壁底沿 2mm（原来往外 6mm，露出一圈亮边 = 横线）
            Blur(g, nx, ny, 2); Blur(g, nx, ny, 2);
            var loop = Contour(g, nx, ny); if (loop.Count < 8) return;
            var pts = new List<Vector2>(loop.Count); foreach (var q in loop) pts.Add(new Vector2(x0 + q.x * R, z0 + q.y * R));
            pts = Resample(pts, 0.012f);
            for (int it = 0; it < 2; it++) { var sm = new List<Vector2>(pts); int n0 = pts.Count; for (int i = 0; i < n0; i++) pts[i] = sm[i] * 0.5f + (sm[(i + n0 - 1) % n0] + sm[(i + 1) % n0]) * 0.25f; }
            if (Area(pts) < 0) pts.Reverse();
            int N = pts.Count;
            var cum = new float[N]; for (int i = 1; i < N; i++) cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).magnitude;
            var nrm = new Vector2[N];
            for (int i = 0; i < N; i++) { var t = (pts[(i + 2) % N] - pts[(i + N - 2) % N]).normalized; nrm[i] = new Vector2(t.y, -t.x); }

            float Gs(Vector2 q)
            {
                float fx = Mathf.Clamp((q.x - x0) / R, 0, nx - 1.001f), fy = Mathf.Clamp((q.y - z0) / R, 0, ny - 1.001f);
                int i0 = (int)fx, j0 = (int)fy; float tx = fx - i0, ty = fy - j0;
                return Mathf.Lerp(Mathf.Lerp(g[j0 * nx + i0], g[j0 * nx + i0 + 1], tx), Mathf.Lerp(g[(j0 + 1) * nx + i0], g[(j0 + 1) * nx + i0 + 1], tx), ty);
            }
            Vector2 March(Vector2 q, float d)
            {
                float went = 0;
                for (int k = 0; k < 400 && went < d - 1e-5f; k++)
                {
                    var gr = new Vector2(Gs(q + new Vector2(R, 0)) - Gs(q - new Vector2(R, 0)), Gs(q + new Vector2(0, R)) - Gs(q - new Vector2(0, R))) / (2 * R);
                    if (gr.sqrMagnitude < 0.01f) break;
                    float st = Mathf.Min(0.002f, d - went); q += gr.normalized * st; went += st;   // 往外（距离场增大的方向）
                }
                return q;
            }
            // 离玩家近的地方山脚不往外放（每点最多放宽到离玩家 36cm；沿周长平滑，别一格一格跳）
            var cap = new float[N];
            for (int i = 0; i < N; i++) cap[i] = float.IsNaN(Player.x) ? 9 : Mathf.Max(0, (pts[i] - Player).magnitude - 0.36f);
            var capS = new float[N];
            for (int i = 0; i < N; i++) { float m = cap[i]; for (int k = -12; k <= 12; k++) m = Mathf.Min(m, cap[(i + k + N) % N] + Mathf.Abs(k) * 0.012f * 0.7f); capS[i] = m; }
            // 剖面：往下的深度比例 PT / 往外放的比例 PO —— 陡崖、岩台、陡崖、岩台、陡崖、缓坡没进雾里
            float[] PT = { 0, 0.16f, 0.22f, 0.42f, 0.50f, 0.70f, 0.78f, 1f };
            float[] PO = { 0, 0.04f, 0.24f, 0.30f, 0.52f, 0.58f, 0.82f, 1f };
            int K = PT.Length;
            var rng = new Rng(9137); float ox = rng.Range(0, 100);
            var Qp = new Vector2[K][]; var Y = new float[K][]; var dd = new float[K][];
            var sc = new float[N]; var hs = new float[N];
            for (int i = 0; i < N; i++)
            {
                sc[i] = 0.55f + 0.9f * Mathf.PerlinNoise(ox + cum[i] * 4.2f, 0.37f) + 0.35f * (Mathf.PerlinNoise(ox + cum[i] * 15f, 1.7f) - 0.5f);   // 大起伏 + 一道道山脊
                hs[i] = 0.85f + 0.3f * Mathf.PerlinNoise(ox + cum[i] * 2.5f, 5.1f);
            }
            for (int r = 0; r < K; r++)
            {
                Qp[r] = new Vector2[N]; Y[r] = new float[N]; dd[r] = new float[N];
                for (int i = 0; i < N; i++)
                {
                    float jit = r > 0 && r < K - 1 ? (Mathf.PerlinNoise(ox + cum[i] * 7f, r * 3.3f) - 0.5f) : 0;
                    float d = Mathf.Min(capS[i], MtOut * Mathf.Max(0.2f, sc[i]) * Mathf.Max(0, PO[r] + jit * 0.12f));
                    if (r > 0) d = Mathf.Max(d, dd[r - 1][i]);
                    dd[r][i] = d;
                    Qp[r][i] = r == 0 ? pts[i] : March(pts[i], d);
                    Y[r][i] = mtTop - MtH * hs[i] * Mathf.Clamp01(PT[r] + jit * 0.04f);
                }
                for (int pass = 0; pass < 6; pass++)
                {
                    bool any = false;
                    for (int i = 0; i < N; i++)
                    {
                        int j = (i + 1) % N;
                        if (Vector2.Dot(Qp[r][j] - Qp[r][i], pts[j] - pts[i]) > 1e-7f) continue;
                        var mid = (Qp[r][i] + Qp[r][j]) * 0.5f; Qp[r][i] = mid; Qp[r][j] = mid; any = true;
                    }
                    if (!any) break;
                }
            }
            var root = new GameObject("Mountain").transform; root.SetParent(this.root, false);
            float perim = cum[N - 1] + (pts[0] - pts[N - 1]).magnitude;
            // 山体贴图坐标：每点取最近的城区岩壁底沿那一点的 u / v，往下接着铺（岩块在交界处连得上）；v 的起点沿周长平滑，台阶交界处不突变
            var mu0 = new float[N]; var mv0 = new float[N];
            for (int i = 0; i < N; i++)
            {
                float bd = 1e9f; mu0[i] = cum[i] / 0.24f;
                foreach (var (fp, fu, fv) in footUV) { float d = (fp - pts[i]).sqrMagnitude; if (d < bd) { bd = d; mu0[i] = fu; mv0[i] = fv; } }
            }
            { var sm = new float[N]; for (int i = 0; i < N; i++) { float a = 0; for (int k = -8; k <= 8; k++) a += mv0[(i + k + N) % N]; sm[i] = a / 17; } mv0 = sm; }
            // 山体（各圈之间的带子）
            var rv = new List<Vector3>(); var ru = new List<Vector2>(); var rt = new List<int>();
            for (int i = 0; i < N; i++)
            {
                int j = (i + 1) % N; float ua = mu0[i], ub = mu0[j];
                float step = ((j == 0 ? perim : cum[j]) - cum[i]) / 0.24f;
                if (Mathf.Abs(ub - ua) > step * 3 + 0.02f) ub = ua + step * Mathf.Sign(ub - ua == 0 ? 1 : ub - ua);   // 换到另一块城区 / 绕回起点：这一段按长度续上，不把整张贴图挤进一格
                for (int r = 0; r < K - 1; r++)
                {
                    int b0 = rv.Count;
                    foreach (var (q, y, u, vo) in new[] { (Qp[r][i], Y[r][i], ua, mv0[i]), (Qp[r][j], Y[r][j], ub, mv0[j]), (Qp[r + 1][i], Y[r + 1][i], ua, mv0[i]), (Qp[r + 1][j], Y[r + 1][j], ub, mv0[j]) })
                    { rv.Add(new Vector3(q.x, y, q.y)); ru.Add(new Vector2(u, vo + (mtTop - y) / 0.24f)); }
                    rt.AddRange(new[] { b0, b0 + 2, b0 + 1, b0 + 1, b0 + 2, b0 + 3 });
                }
            }
            var mtMat = new Material(CityMaterials.Toon) { name = "mountain", enableInstancing = true };
            mtMat.SetTexture("_BaseMap", MountTex()); mtMat.SetFloat("_OutlineWidth", 0.0012f);
            var rockR = MeshPart(root, "Rock", rv, ru, rt, mtMat, false); FaceOutAt(rockR, 0, new Vector3(nrm[0].x, 0, nrm[0].y));
            rockR.receiveShadows = false; rockR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 城块草地边投在山崖上的阴影边像一道道半透明的带子
            // 山顶盖（只在城区岩壁之间的缝、峡谷底下露出来）
            {
                var cv = new List<Vector3>(); var cu = new List<Vector2>();
                foreach (var q in pts) { cv.Add(new Vector3(q.x, mtTop - 0.003f, q.y)); cu.Add(new Vector2(q.x / 0.24f, q.y / 0.24f)); }
                MeshPart(root, "Cap", cv, cu, EarClip(pts), mtMat, true);
            }
            // 山底封口（蹲低从下面看也不是空的）：最外圈 → 山顶轮廓的一圈 + 中间
            {
                var bv = new List<Vector3>(); var bu = new List<Vector2>(); var bt = new List<int>();
                for (int i = 0; i < N; i++) { var q = Qp[K - 1][i]; bv.Add(new Vector3(q.x, Y[K - 1][i], q.y)); bu.Add(new Vector2(q.x / 0.24f, q.y / 0.24f)); }
                for (int i = 0; i < N; i++) { var q = pts[i]; bv.Add(new Vector3(q.x, Y[K - 1][i], q.y)); bu.Add(new Vector2(q.x / 0.24f, q.y / 0.24f)); }
                for (int i = 0; i < N; i++) { int j = (i + 1) % N; bt.AddRange(new[] { i, j, N + i, j, N + j, N + i }); }
                foreach (var t in EarClip(pts)) bt.Add(N + t);
                for (int k = 0; k < bt.Count; k += 3)
                    if (Vector3.Cross(bv[bt[k + 1]] - bv[bt[k]], bv[bt[k + 2]] - bv[bt[k]]).y > 0) (bt[k + 1], bt[k + 2]) = (bt[k + 2], bt[k + 1]);
                var br = MeshPart(root, "Bottom", bv, bu, bt, mtMat, false); br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // 碎石：嵌在岩台上、陡崖脚下
            var parts = new List<CombineInstance>();
            for (float s0 = rng.Range(0, 0.04f); s0 < perim; s0 += rng.Range(0.022f, 0.05f))
            {
                int i = 0; while (i < N - 1 && cum[i + 1] < s0) i++;
                int r = new[] { 1, 3, 5, 2, 4, 6 }[rng.Int(0, 5)];
                float f = rng.Range(0.2f, 0.9f);
                var q = Vector2.Lerp(Qp[r][i], Qp[r + 1][i], f); float y = Mathf.Lerp(Y[r][i], Y[r + 1][i], f);
                var o = new Vector3(nrm[i].x, 0, nrm[i].y);
                float sz = rng.Range(0.014f, 0.036f);
                parts.Add(new CombineInstance { mesh = RockChunk(rng.Int(0, 3)), transform = Matrix4x4.TRS(new Vector3(q.x, y, q.y) - o * sz * 0.2f, Quaternion.Euler(rng.Range(-25, 25), rng.Range(0, 360), rng.Range(-25, 25)), new Vector3(sz * rng.Range(0.9f, 1.4f), sz * rng.Range(0.6f, 1.0f), sz * rng.Range(0.9f, 1.4f))) });
            }
            if (parts.Count > 0)
            {
                var m = new Mesh { name = "mtchunks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.CombineMeshes(parts.ToArray(), true, true); m.RecalculateBounds();
                var go = new GameObject("Chunks"); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = m;
                var cr = go.AddComponent<MeshRenderer>(); cr.sharedMaterial = mtMat; cr.receiveShadows = false; cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // 山脚的云雾：两层软雾片（朝外、往上斜，从上往下看也看得到）—— 一层贴着山脚，一层更低更大，连成云海
            var mv = new List<Vector3>(); var mu = new List<Vector2>(); var mt = new List<int>();
            void Puff(Vector3 c, Vector3 o, float w, float h, float tilt)
            {
                var fwd = (o * tilt + Vector3.up).normalized;
                var right = Vector3.Cross(Vector3.up, o).normalized; var up = Vector3.Cross(fwd, right).normalized;
                int b0 = mv.Count;
                mv.Add(c - right * w / 2 - up * h / 2); mv.Add(c + right * w / 2 - up * h / 2); mv.Add(c - right * w / 2 + up * h / 2); mv.Add(c + right * w / 2 + up * h / 2);
                mu.Add(new Vector2(0, 0)); mu.Add(new Vector2(1, 0)); mu.Add(new Vector2(0, 1)); mu.Add(new Vector2(1, 1));
                mt.AddRange(new[] { b0, b0 + 2, b0 + 1, b0 + 1, b0 + 2, b0 + 3 });
            }
            for (float s0 = rng.Range(0, 0.05f); s0 < perim; s0 += rng.Range(0.035f, 0.06f))
            {
                int i = 0; while (i < N - 1 && cum[i + 1] < s0) i++;
                var o = new Vector3(nrm[i].x, 0, nrm[i].y); float f = rng.Range(0.2f, 1f);
                var q = Vector2.Lerp(Qp[K - 2][i], Qp[K - 1][i], f);
                var c = new Vector3(q.x, Mathf.Lerp(Y[K - 2][i], Y[K - 1][i], f) + rng.Range(-0.005f, 0.02f), q.y) + o * Mathf.Min(capS[i], rng.Range(0.0f, 0.04f));
                float w = rng.Range(0.14f, 0.26f); Puff(c, o, w, w * rng.Range(0.4f, 0.6f), 0.55f);
            }
            for (float s0 = rng.Range(0, 0.08f); s0 < perim; s0 += rng.Range(0.06f, 0.1f))
            {
                int i = 0; while (i < N - 1 && cum[i + 1] < s0) i++;
                var o = new Vector3(nrm[i].x, 0, nrm[i].y); var q = Qp[K - 1][i];
                var c = new Vector3(q.x, Y[K - 1][i] + rng.Range(-0.03f, 0.005f), q.y) + o * Mathf.Min(capS[i], rng.Range(0.02f, 0.09f));
                float w = rng.Range(0.26f, 0.42f); Puff(c, o, w, w * rng.Range(0.45f, 0.6f), 0.25f);
            }
            var mistMat = new Material(CityMaterials.FadeShader) { name = "mountainmist" }; mistMat.SetTexture("_BaseMap", MistTex()); mistMat.SetColor("_BaseColor", new Color(0.86f, 0.84f, 1f, 0.75f));
            var mr = MeshPart(root, "Mist", mv, mu, mt, mistMat, false);
            // 雾片要朝上外侧：逐片检查
            {
                var mf = mr.GetComponent<MeshFilter>(); var mm = mf.sharedMesh; var v = mm.vertices; var t = mm.triangles;
                for (int k = 0; k < t.Length; k += 3)
                    if (Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]).y < 0) (t[k + 1], t[k + 2]) = (t[k + 2], t[k + 1]);
                mm.triangles = t; mm.RecalculateNormals();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
        // 按第 tri 个三角形的朝向判断，整块网格朝 outward
        static void FaceOutAt(MeshRenderer r, int tri, Vector3 outward)
        {
            var m = r.GetComponent<MeshFilter>().sharedMesh; if (m.vertexCount < 3) return;
            var v = m.vertices; var t = m.triangles; int k = tri * 3;
            var n = Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]);
            if (Vector3.Dot(n, outward) < 0) { for (int i = 0; i < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]); m.triangles = t; m.RecalculateNormals(); }
        }

        // 山岩贴图（u、v 都可平铺，1 张 = 0.24m 见方）：不规则的岩块切面（竖长的 Voronoi 块），
        // 每块一个灰紫 / 灰粉的底色，上沿一道暖色亮边、下沿一道暗边、块与块之间一条暗缝 —— 像卡通画里的山石，而不是一层层的土
        static Color32[] rockPx;
        static Color32[] RockFacets()
        {
            if (rockPx != null) return rockPx;
            const int W = 256, H = 256, NC = 34; const float SY = 0.42f;   // SY < 1：岩块竖长（像山崖的节理）
            var rng = new Rng(5821);
            var cx = new float[NC]; var cy = new float[NC]; var col = new Color32[NC];
            var pal = new[] { C("#8a6f86"), C("#7b6380"), C("#94788a"), C("#6c5877"), C("#9d7e8c"), C("#806779"), C("#74607e") };
            for (int i = 0; i < NC; i++) { cx[i] = rng.Range(0, W); cy[i] = rng.Range(0, H); col[i] = pal[rng.Int(0, pal.Length - 1)]; }
            var lit = C("#dcae9c"); var shade = C("#4b3b5a"); var crack = C("#2a1f35");
            float T(float x, float y, float fx, float fy) { float a = Mathf.Lerp(Mathf.PerlinNoise(x * fx, y * fy), Mathf.PerlinNoise((x - W) * fx, y * fy), x / W); float b = Mathf.Lerp(Mathf.PerlinNoise(x * fx, (y - H) * fy), Mathf.PerlinNoise((x - W) * fx, (y - H) * fy), x / W); return Mathf.Lerp(a, b, y / H); }
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int b1 = 0, b2 = 0; float d1 = 1e9f, d2 = 1e9f, v1x = 0, v1y = 0, v2x = 0, v2y = 0;
                    for (int i = 0; i < NC; i++)
                    {
                        float dx = x - cx[i], dy = y - cy[i];
                        if (dx > W / 2f) dx -= W; else if (dx < -W / 2f) dx += W;
                        if (dy > H / 2f) dy -= H; else if (dy < -H / 2f) dy += H;
                        dy *= SY; float d = dx * dx + dy * dy;
                        if (d < d1) { d2 = d1; b2 = b1; v2x = v1x; v2y = v1y; d1 = d; b1 = i; v1x = dx; v1y = dy; }
                        else if (d < d2) { d2 = d; b2 = i; v2x = dx; v2y = dy; }
                    }
                    // 到两块分界线的距离；ny > 0 = 相邻那块在下面（y 往下增大：贴图第 0 行 = 上沿）
                    float ex = v2x - v1x, ey = v2y - v1y, L = Mathf.Sqrt(ex * ex + ey * ey) + 1e-4f;
                    float e = (d2 - d1) / (2 * L), ny = -ey / L, nx = -ex / L;
                    int lo = Mathf.Min(b1, b2), hi = Mathf.Max(b1, b2);
                    bool deep = ((lo * 73 + hi * 151) % 100) < 52;   // 只有一半的分界是深缝，另一半只是转折（几块连成一大片岩体）
                    var c = col[b1];
                    // 块内：左上亮、右下暗（每块像一个斜切面）
                    float rel = Mathf.Clamp((v1y * 0.8f + v1x * 0.35f) / 18f, -1, 1);
                    c = Color32.Lerp(c, rel < 0 ? lit : shade, Mathf.Abs(rel) * 0.22f);
                    float n = T(x, y, 0.025f, 0.025f), st = T(x + 40, y + 9, 0.09f, 0.012f);   // 大块明暗 + 竖向雨痕
                    c = Color32.Lerp(c, n > 0.5f ? shade : lit, Mathf.Abs(n - 0.5f) * 0.35f);
                    c = Color32.Lerp(c, st > 0.5f ? shade : lit, Mathf.Abs(st - 0.5f) * 0.25f);
                    bool up = ny < -0.3f || (nx < -0.6f && ny < 0.2f), down = ny > 0.3f;
                    if (deep)
                    {
                        if (e < 1.2f) c = crack;
                        else if (e < 4.5f && up) c = Color32.Lerp(c, lit, 0.6f);
                        else if (e < 3.2f && down) c = Color32.Lerp(c, shade, 0.6f);
                    }
                    else if (e < 2.5f) c = Color32.Lerp(c, up ? lit : shade, 0.28f);
                    px[y * W + x] = c;
                }
            return rockPx = px;
        }
        static Texture2D MountTex()
        {
            if (mtTex) return mtTex;
            mtTex = new Texture2D(256, 256, TextureFormat.RGBA32, true) { name = "mountain", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            mtTex.SetPixels32(RockFacets()); mtTex.Apply(true);
            return mtTex;
        }
        // 雾片：横向椭圆、边缘软、带一点云絮噪声
        static Texture2D MistTex()
        {
            if (mistTex) return mistTex;
            int W = 128, H = 64; var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x - W / 2f) / (W / 2f), dy = (y - H / 2f) / (H / 2f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1 - d); a = a * a * (0.55f + 0.45f * Mathf.PerlinNoise(x * 0.09f, y * 0.13f));
                    px[y * W + x] = new Color32(238, 236, 255, (byte)(a * 255));
                }
            mistTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "mist", wrapMode = TextureWrapMode.Clamp };
            mistTex.SetPixels32(px); mistTex.Apply(true);
            return mistTex;
        }

        // 小石块：几种不规则的低面数石头（球面加噪声），原点在中心
        static Mesh[] rockChunks;
        static Mesh RockChunk(int i)
        {
            rockChunks ??= new Mesh[4];
            if (rockChunks[i]) return rockChunks[i];
            var src = CityMeshes.Sphere(7, 5); var v = src.vertices; var rng = new Rng((uint)(i * 97 + 5));
            var map = new Dictionary<Vector3Int, Vector3>();
            for (int k = 0; k < v.Length; k++)
            {
                var key = Vector3Int.RoundToInt(v[k] * 1000);
                if (!map.TryGetValue(key, out var p)) { var c = v[k] - new Vector3(0, 0.5f, 0); p = c * rng.Range(0.75f, 1.2f); p.y *= 0.8f; map[key] = p; }
                v[k] = p;
            }
            var m = new Mesh { name = "rockchunk" + i }; m.vertices = v; m.uv = src.uv; m.triangles = src.triangles; m.RecalculateNormals(); m.RecalculateBounds();
            return rockChunks[i] = m;
        }

        // 岩壁贴图（u 沿周长可平铺，v = 往下的深度 / 0.24m，0 = 顶）：顶上一圈草皮垂边（约 1.2cm），一层薄土，往下就是和山体同一套岩块
        static Texture2D RockTex()
        {
            if (rockTex) return rockTex;
            const int Wt = 256, Ht = 256; var px = new Color32[Wt * Ht]; var rk = RockFacets();
            var grass = C("#5f8f4c"); var grassD = C("#4b7640"); var soil = C("#6e4a3c"); var soilD = C("#5a3a32"); var crack = C("#2a1f35");
            float Tile(float x, float y, float f) => Mathf.Lerp(Mathf.PerlinNoise(x * f, y * f), Mathf.PerlinNoise((x - Wt) * f, y * f), x / Wt);
            for (int y = 0; y < Ht; y++)
                for (int x = 0; x < Wt; x++)
                {
                    float n = Tile(x, y, 0.045f), n2 = Tile(x + 31, y + 7, 0.12f);
                    float g = 11 + Tile(x, 3, 0.07f) * 6 + (n2 > 0.62f ? 3 : 0), s = g + 7 + (n - 0.5f) * 6;
                    Color32 c;
                    if (y < g) c = n2 > 0.55f ? grassD : grass;
                    else if (y < s) c = n2 > 0.6f ? soilD : soil;
                    else if (y < s + 1.2f) c = crack;
                    else c = rk[y * Wt + x];
                    px[y * Wt + x] = c;
                }
            rockTex = new Texture2D(Wt, Ht, TextureFormat.RGBA32, true) { name = "rockwall", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            rockTex.wrapModeV = TextureWrapMode.Clamp;
            rockTex.SetPixels32(px); rockTex.Apply(true);
            return rockTex;
        }

        // 渐隐下沿：深紫岩色，v = 0 不透明 → 1 透明（边界带噪声）
        static Texture2D SkirtTex()
        {
            if (skirtTex) return skirtTex;
            int W = 128, H = 64; var px = new Color32[W * H];
            var a = C("#5c3f66"); var b = C("#4a3256");
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = y / (float)(H - 1);   // 0 = 上沿（不透明）→ 1 = 下沿（透明）
                    float nz = Mathf.Lerp(Mathf.PerlinNoise(x * 0.08f, y * 0.1f), Mathf.PerlinNoise((x - W) * 0.08f, y * 0.1f), x / (float)W);
                    float al = Mathf.Clamp01(1 - v * 1.2f + (nz - 0.5f) * 0.45f); al *= al;
                    var c = nz > 0.55f ? b : a; c.a = (byte)(al * 255); px[y * W + x] = c;
                }
            skirtTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "slabskirt", wrapMode = TextureWrapMode.Repeat }; skirtTex.wrapModeV = TextureWrapMode.Clamp;
            skirtTex.SetPixels32(px); skirtTex.Apply(true);
            return skirtTex;
        }

        // 瀑布贴图：竖向白色水纹，往下渐隐
        static Texture2D StreakTex()
        {
            if (streakTex) return streakTex;
            int W = 64, H = 128; var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = y / (float)(H - 1);   // 0 = 上（不透明）→ 1 = 下（透明）
                    float st = Mathf.PerlinNoise(x * 0.35f, y * 0.035f);
                    float a = Mathf.Clamp01(1.15f - v * 1.1f) * (0.6f + 0.4f * st);
                    px[y * W + x] = new Color32((byte)(205 + st * 50), 245, 255, (byte)(a * 255));
                }
            streakTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "waterfall", wrapMode = TextureWrapMode.Repeat }; streakTex.wrapModeV = TextureWrapMode.Clamp;
            streakTex.SetPixels32(px); streakTex.Apply(true);
            return streakTex;
        }

        // 软雾片：中间不透明、四周淡出的圆
        static Texture2D PuffTex()
        {
            if (puffTex) return puffTex;
            int N = 64; var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = new Vector2(x - N / 2f, y - N / 2f).magnitude / (N / 2f);
                    float a = Mathf.Clamp01(1 - d); a = a * a * (0.7f + 0.3f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f));
                    px[y * N + x] = new Color32(235, 238, 255, (byte)(a * 255));
                }
            puffTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "puff", wrapMode = TextureWrapMode.Clamp };
            puffTex.SetPixels32(px); puffTex.Apply(true);
            return puffTex;
        }
    }

    /// <summary>贴图滚动（瀑布水纹往下流）</summary>
    public class UvScroll : MonoBehaviour
    {
        public Vector2 speed;
        Material m; Vector2 off;
        void Start() { var r = GetComponent<Renderer>(); if (r) m = r.material; }
        void Update() { if (!m) return; off += speed * Time.deltaTime; off.x %= 1; off.y %= 1; m.SetTextureOffset("_BaseMap", off); }
    }
}
