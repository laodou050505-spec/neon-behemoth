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
        const float SlabIn = 0.04f;   // 立面从上沿到底一共往里收多少（瀑布口还在用）
        // 12-08 晚 用户：山太厚、没了城市感 —— 底座改回薄的，做成“城市地基剖面”：近乎垂直的混凝土挡土墙 + 管线层 + 地基桩，下沿渐隐进淡雾
        const float WallIn = 0.007f;  // 挡土墙从上沿到底只往里收 7mm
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
            foreach (var z in city.zones) if (z.rock) mtTop = Mathf.Min(mtTop, z.origin.y + PadY - 0.03f);
            foreach (var z in city.zones) if (z.rock) BuildSlab(z);
            if (canyon != null) BuildCanyon(canyon);
            BuildMountain();
            foreach (var z in city.zones) if (z.rock && z.LandRows <= 0) BuildRiverFall(z);
            foreach (var z in city.zones) if (z.rock) BuildRoadblocks(z);
            foreach (var z in city.zones) if (z.rock) BuildFringe(z);
        }

        // 12-08 晚 用户：新加的东西要精细、和之前的模型一样，摆放要规整，之前的模型都可以用 ——
        // 城边改成“按街区网格对齐”的一圈城市设施，全部用城里已有的模型 / 做法：
        //   · 每条直的外边：对着每个街区放一组设施（设备小院：Tripo 水箱 + 空调外机 + 围栏；通讯站：卫星锅 + 设备间 + 通风口；
        //     路边停车带：画线 + 两辆停着的车；公交站），按顺序轮换，正面朝路、退线一致；
        //   · 外边是一条顺边的路：每个路口对着的地方一盏路灯（和街上的路灯同一个样子）；
        //   · 崖边一圈栏杆（立柱 + 两道横杆），接缝、瀑布口、马路尽头不做
        // 每组都过 GrassFree（整块在草地上、离崖边 ≥ 8mm、不压马路街区、不碰楼和已摆的东西），放不下就整组不放（宁缺不乱）
        /// <summary>现实入侵：建城时给暂停钮预留的空草地（底座中心，世界坐标）；PauseButton 优先用它</summary>
        public Vector3? pauseRock;
        void BuildFringe(Zone z)
        {
            if (!groundLoop.TryGetValue(z, out var L) || L.Count < 8) return;
            float c = z.cell; int nx = z.Cols, ny = z.LandRows; float gy0 = GrassY(z);
            float Mt(float meters) => meters * K * scale;                                   // 真实米 → 世界
            var parts = new Dictionary<Material, List<CombineInstance>>();
            void AddM(Material m, Mesh mesh, Matrix4x4 M) { if (!mesh) return; if (!parts.TryGetValue(m, out var l)) parts[m] = l = new List<CombineInstance>(); l.Add(new CombineInstance { mesh = mesh, transform = M }); }
            var box = CityMeshes.Box(); var cyl = CityMeshes.Cylinder(8); var cyl12 = CityMeshes.Cylinder(12);
            var steel = PM("#3d3f48", 0.0008f); var pad = PM("#b8b0a8", 0.0006f); var padD = PM("#8d8693", 0.0006f); var asph = PM("#34323c", 0.0004f);
            var paint = PM("#f1eeea", 0.0002f); var curb = PM("#cfc8bf", 0.0006f); var chain = PM("#9aa0aa", 0.0005f); var yel = PM("#e0c34a", 0.0005f);
            var bulb = GlowM("#f3ead2", "#ffd28a", 1.0f, 2.4f); var propM = PropMaterial();
            var stuff = SmallStuff();
            Vector3? outlet = canyon != null ? new Vector3((canyon.xa + canyon.xb) * 0.5f, 0, canyon.zNear) : null;
            bool NearOutlet(Vector3 p) => outlet.HasValue && new Vector2(p.x - outlet.Value.x, p.z - outlet.Value.z).magnitude < 0.1f;
            // 道具（Tripo 模型，真实米）按“占地最长边”缩放到目标尺寸
            void Prop(string n, Vector3 p, Quaternion r, float meters)
            {
                var mesh = PropMesh(n); if (!mesh) return;
                float s = Mt(meters) / (Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.z));
                var ctr = new Vector3(mesh.bounds.center.x, mesh.bounds.min.y, mesh.bounds.center.z) * s;
                AddM(propM, mesh, Matrix4x4.TRS(p - r * ctr, r, Vector3.one * s));
            }
            void Bx(Material m, Vector3 o, Quaternion r, Vector3 lp, Vector3 sz) => AddM(m, box, Matrix4x4.TRS(o + r * lp, r, sz));
            void Cy(Material m, Vector3 o, Quaternion r, Vector3 lp, Vector3 sz) => AddM(m, cyl, Matrix4x4.TRS(o + r * lp, r, sz));
            // 围栏：矩形四边，立柱等距 + 上下两道横杆（朝路那边留门）
            void Fence(Vector3 o, Quaternion r, float w, float d, float h)
            {
                float pt = Mt(0.12f), rt = Mt(0.08f);
                var cs = new[] { new Vector2(-w / 2, -d / 2), new Vector2(w / 2, -d / 2), new Vector2(w / 2, d / 2), new Vector2(-w / 2, d / 2) };
                for (int e = 0; e < 4; e++)
                {
                    var A = cs[e]; var B = cs[(e + 1) % 4]; float len = (B - A).magnitude; int np = Mathf.Max(1, Mathf.RoundToInt(len / Mt(2.5f)));
                    bool gate = e == 2;   // +z 边朝路：中间留门
                    for (int k = 0; k <= np; k++) { var q = Vector2.Lerp(A, B, k / (float)np); Cy(steel, o, r, new Vector3(q.x, 0, q.y), new Vector3(pt, h, pt)); }
                    var dirE = (B - A).normalized; float yaw = Mathf.Atan2(dirE.x, dirE.y) * Mathf.Rad2Deg;
                    foreach (float hy in new[] { h * 0.95f, h * 0.45f })
                    {
                        if (gate) { float gw = Mt(3f); foreach (var (a0, a1) in new[] { (0f, len / 2 - gw / 2), (len / 2 + gw / 2, len) }) { var m0 = A + dirE * ((a0 + a1) / 2); AddM(chain, box, Matrix4x4.TRS(o + r * new Vector3(m0.x, hy, m0.y), r * Quaternion.Euler(0, yaw, 0), new Vector3(rt, rt, a1 - a0))); } }
                        else { var m0 = (A + B) / 2; AddM(chain, box, Matrix4x4.TRS(o + r * new Vector3(m0.x, hy, m0.y), r * Quaternion.Euler(0, yaw, 0), new Vector3(rt, rt, len))); }
                    }
                }
            }
            Bounds RectBounds(Vector3 o, Quaternion r, float w, float d)
            {
                var ax = r * Vector3.right; var az = r * Vector3.forward;
                return new Bounds(o + Vector3.up * 0.008f, new Vector3(Mathf.Abs(ax.x) * w + Mathf.Abs(az.x) * d, 0.016f, Mathf.Abs(ax.z) * w + Mathf.Abs(az.z) * d));
            }
            bool OnLand(Vector3 p, float m) { foreach (var o in new[] { Vector3.zero, z.u * m, -z.u * m, z.v * m, -z.v * m }) { var l = p + o - z.origin; if (z.Land(Vector3.Dot(l, z.u), Vector3.Dot(l, z.v))) return true; } return false; }
            // 一组城边设施（本地 +z 朝路 / 朝城里；w 沿边宽、d 进深）
            void Lamp(Vector3 lp, Quaternion lr)
            {
                Cy(steel, lp, lr, Vector3.zero, new Vector3(0.0022f, 0.0045f, 0.0022f) * scale);
                Cy(steel, lp, lr, Vector3.zero, new Vector3(0.0013f, 0.056f, 0.0013f) * scale);
                Bx(steel, lp, lr, new Vector3(0, 0.0545f, 0.007f) * scale, new Vector3(0.0012f, 0.0012f, 0.014f) * scale);
                Bx(steel, lp, lr, new Vector3(0, 0.0532f, 0.0135f) * scale, new Vector3(0.0034f, 0.0018f, 0.0055f) * scale);
                Bx(bulb, lp, lr, new Vector3(0, 0.0526f, 0.0135f) * scale, new Vector3(0.0028f, 0.0007f, 0.0046f) * scale);
            }
            void Unit(int kind, Vector3 o, Quaternion r, float w, float d, uint seed)
            {
                switch (kind)
                {
                    case 0:   // 设备小院：水泥地坪 + 围栏 + 两个水箱 + 一排空调外机
                        Bx(pad, o, r, new Vector3(0, 0, 0), new Vector3(w, Mt(0.25f), d));
                        Fence(o, r, w - Mt(0.6f), d - Mt(0.6f), Mt(1.8f));
                        Prop("water_tank", o + r * new Vector3(-w * 0.3f, Mt(0.25f), -d * 0.12f), r, 4.2f);
                        Prop("water_tank", o + r * new Vector3(-w * 0.08f, Mt(0.25f), -d * 0.12f), r * Quaternion.Euler(0, 90, 0), 4.2f);
                        for (int k = 0; k < 3; k++) Prop("ac_unit", o + r * new Vector3(w * (0.14f + k * 0.12f), Mt(0.25f), d * 0.05f), r, 2.2f);
                        Bx(yel, o, r, new Vector3(0, Mt(0.25f), d / 2 - Mt(0.3f)), new Vector3(Mt(3f), Mt(0.02f), Mt(0.25f)));   // 门口黄线
                        break;
                    case 1:   // 路边停车带：沥青 + 路缘 + 车位线 + 两辆停着的车（顺着外边停）
                        {
                            Bx(asph, o, r, Vector3.zero, new Vector3(w, Mt(0.12f), d));
                            foreach (float sz in new[] { -1f, 1f }) Bx(curb, o, r, new Vector3(0, 0, sz * (d / 2 - Mt(0.15f))), new Vector3(w, Mt(0.3f), Mt(0.3f)));
                            int ns = Mathf.Max(1, Mathf.FloorToInt(w / Mt(10.5f)));   // 车本身是放大 1.6 倍的，车位按车长留够余量
                            var crng = new Rng(seed);
                            float iw = w - Mt(1.2f);   // 车位线往里收，不压路缘外沿
                            for (int k = 0; k <= ns; k++) Bx(paint, o, r, new Vector3(-iw / 2 + iw * k / ns, Mt(0.12f), 0), new Vector3(Mt(0.22f), Mt(0.02f), d - Mt(1.4f)));
                            Bx(paint, o, r, new Vector3(0, Mt(0.12f), -d / 2 + Mt(0.75f)), new Vector3(iw, Mt(0.02f), Mt(0.22f)));   // 车位底线
                            int first = crng.Int(0, ns - 1);   // 至少停一辆，不留整块空沥青
                            for (int k = 0; k < ns; k++)
                            {
                                if (k != first && !crng.Chance(0.75f)) continue;
                                var ck = PickCar(crng, false); var cm = CarMesh(ck, PickColor(ck, crng), true); if (!cm) continue;
                                var cp = o + r * new Vector3(-iw / 2 + iw * (k + 0.5f) / ns, Mt(0.12f), 0);
                                AddM(CarMat(), cm, Matrix4x4.TRS(cp, r * Quaternion.Euler(0, crng.Chance(0.5f) ? 90 : -90, 0), Vector3.one * scale));
                            }
                            // 一端立一块蓝色 P 牌（立杆 + 蓝底 + 白字条）
                            var sp = new Vector3(w / 2 - Mt(0.5f), 0, d / 2 - Mt(0.5f));
                            Cy(steel, o, r, sp, new Vector3(Mt(0.12f), Mt(2.4f), Mt(0.12f)));
                            Bx(PM("#2f5fb8", 0.0004f), o, r, sp + new Vector3(0, Mt(2.0f), Mt(0.08f)), new Vector3(Mt(0.9f), Mt(0.9f), Mt(0.08f)));
                            Bx(paint, o, r, sp + new Vector3(-Mt(0.12f), Mt(2.15f), Mt(0.13f)), new Vector3(Mt(0.14f), Mt(0.55f), Mt(0.02f)));
                            Bx(paint, o, r, sp + new Vector3(Mt(0.05f), Mt(2.48f), Mt(0.13f)), new Vector3(Mt(0.36f), Mt(0.14f), Mt(0.02f)));
                            Bx(paint, o, r, sp + new Vector3(Mt(0.05f), Mt(2.28f), Mt(0.13f)), new Vector3(Mt(0.36f), Mt(0.12f), Mt(0.02f)));
                            Bx(paint, o, r, sp + new Vector3(Mt(0.2f), Mt(2.34f), Mt(0.13f)), new Vector3(Mt(0.12f), Mt(0.3f), Mt(0.02f)));
                        }
                        break;
                    case 2:   // 通讯站：地坪 + 围栏 + 两口卫星锅 + 设备间 + 通风口
                        Bx(padD, o, r, Vector3.zero, new Vector3(w, Mt(0.25f), d));
                        Fence(o, r, w - Mt(0.6f), d - Mt(0.6f), Mt(1.8f));
                        Prop("stair_hut", o + r * new Vector3(-w * 0.27f, Mt(0.25f), -d * 0.08f), r, 4.6f);
                        Prop("dish", o + r * new Vector3(w * 0.05f, Mt(0.25f), 0), r * Quaternion.Euler(0, 200, 0), 3.4f);
                        Prop("dish", o + r * new Vector3(w * 0.27f, Mt(0.25f), -d * 0.1f), r * Quaternion.Euler(0, 160, 0), 3.0f);
                        Prop("vent", o + r * new Vector3(w * 0.38f, Mt(0.25f), d * 0.22f), r, 1.4f);
                        break;
                    case 4:   // 街角小广场：双色铺装 + 铺装缝 + 收边 + 中心树池 + 两条长椅 + 两个花坛 + 垃圾桶 + 挡车矮柱 + 一盏路灯
                        {
                            var rngP = new Rng(seed);
                            var tileA = PM("#c9bfb3", 0.0004f); var tileB = PM("#b2a79b", 0.0003f); var joint = PM("#9d9287", 0f);
                            var wood = PM("#b07a50", 0.0005f); var stone = PM("#8a7f74", 0.0006f);
                            float th = Mt(0.15f);
                            Bx(tileA, o, r, Vector3.zero, new Vector3(w, th, d));
                            Bx(tileB, o, r, new Vector3(0, th, 0), new Vector3(w - Mt(1.6f), Mt(0.02f), d - Mt(1.6f)));            // 里圈换一种砖色
                            int nj = Mathf.Max(2, Mathf.RoundToInt(w / Mt(2.4f)));
                            for (int k = 1; k < nj; k++) Bx(joint, o, r, new Vector3(-w / 2 + w * k / nj, th + Mt(0.02f), 0), new Vector3(Mt(0.06f), Mt(0.01f), d - Mt(1.6f)));   // 铺装缝
                            int nk = Mathf.Max(2, Mathf.RoundToInt(d / Mt(2.4f)));
                            for (int k = 1; k < nk; k++) Bx(joint, o, r, new Vector3(0, th + Mt(0.02f), -d / 2 + d * k / nk), new Vector3(w - Mt(1.6f), Mt(0.01f), Mt(0.06f)));
                            foreach (float sz in new[] { -1f, 1f }) Bx(curb, o, r, new Vector3(0, 0, sz * (d / 2 - Mt(0.12f))), new Vector3(w, Mt(0.25f), Mt(0.24f)));
                            foreach (float sx in new[] { -1f, 1f }) Bx(curb, o, r, new Vector3(sx * (w / 2 - Mt(0.12f)), 0, 0), new Vector3(Mt(0.24f), Mt(0.25f), d));
                            // 中心树池：方形石沿 + 一棵和街上同样做法的树（树干 + 两团树冠）
                            var tc = new Vector3(0, th, 0);
                            foreach (var (ex, ez, lx, lz) in new[] { (0f, 1f, 2.2f, 0.25f), (0f, -1f, 2.2f, 0.25f), (1f, 0f, 0.25f, 2.2f), (-1f, 0f, 0.25f, 2.2f) })
                                Bx(stone, o, r, tc + new Vector3(ex * Mt(0.98f), 0, ez * Mt(0.98f)), new Vector3(Mt(lx), Mt(0.35f), Mt(lz)));
                            Bx(PM("#6a5a48", 0.0004f), o, r, tc, new Vector3(Mt(1.75f), Mt(0.2f), Mt(1.75f)));
                            float trH = rngP.Range(0.024f, 0.03f) * scale, crR = rngP.Range(0.013f, 0.016f) * scale;
                            var leafM = PM(new[] { "#3f8f4e", "#4f9d55", "#5aa65a", "#3b7f52" }[rngP.Int(0, 3)], 0.0008f);
                            AddM(PM("#6b4a34", 0.0008f), CityMeshes.Cylinder(6), Matrix4x4.TRS(o + r * tc, r, new Vector3(0.0018f * scale, trH * 0.55f, 0.0018f * scale)));
                            AddM(leafM, CityMeshes.Sphere(), Matrix4x4.TRS(o + r * (tc + new Vector3(0, trH * 0.4f, 0)), r * Quaternion.Euler(0, rngP.Range(0, 360), 0), new Vector3(crR, crR * 0.85f, crR)));
                            AddM(leafM, CityMeshes.Sphere(), Matrix4x4.TRS(o + r * (tc + new Vector3(crR * 0.25f, trH * 0.4f + crR * 0.45f, 0)), r, new Vector3(crR * 0.7f, crR * 0.6f, crR * 0.7f)));
                            // 两条长椅对着树：座板 + 靠背 + 两个铁脚
                            foreach (float sx in new[] { -1f, 1f })
                            {
                                var bp = new Vector3(sx * Mt(3.4f), th, 0); var br = r * Quaternion.Euler(0, sx * 90, 0);
                                Bx(wood, o + r * bp, br, new Vector3(0, Mt(0.45f), 0), new Vector3(Mt(1.8f), Mt(0.08f), Mt(0.5f)));
                                Bx(wood, o + r * bp, br, new Vector3(0, Mt(0.5f), -Mt(0.24f)), new Vector3(Mt(1.8f), Mt(0.5f), Mt(0.06f)));
                                foreach (float lx in new[] { -0.75f, 0.75f }) Bx(steel, o + r * bp, br, new Vector3(Mt(lx), 0, -Mt(0.04f)), new Vector3(Mt(0.08f), Mt(0.45f), Mt(0.5f)));
                            }
                            // 两角花坛（石沿 + 灌木）
                            foreach (float sx in new[] { -1f, 1f })
                            {
                                var pp = new Vector3(sx * (w / 2 - Mt(1.6f)), th, -d / 2 + Mt(1.5f));
                                Bx(stone, o, r, pp, new Vector3(Mt(1.6f), Mt(0.55f), Mt(1.6f)));
                                AddM(PM("#4f9d55", 0.0006f), CityMeshes.Sphere(), Matrix4x4.TRS(o + r * (pp + new Vector3(0, Mt(0.55f), 0)), r, new Vector3(Mt(1.7f), Mt(1.2f), Mt(1.7f))));
                            }
                            // 垃圾桶 + 朝路一侧一排挡车矮柱
                            Cy(PM("#4a5a52", 0.0004f), o, r, new Vector3(Mt(3.4f), th, Mt(1.5f)), new Vector3(Mt(0.55f), Mt(0.9f), Mt(0.55f)));
                            for (int k = -2; k <= 2; k++) if (k != 0) Cy(steel, o, r, new Vector3(k * Mt(1.5f), th, d / 2 - Mt(0.6f)), new Vector3(Mt(0.22f), Mt(0.75f), Mt(0.22f)));
                            Lamp(o + r * new Vector3(w / 2 - Mt(1.2f), th, d / 2 - Mt(1.2f)), r * Quaternion.Euler(0, 180, 0));
                        }
                        break;
                    default:  // 公交站（和街上的同一个样子）+ 两边各一个花坛
                        {
                            float s = scale;
                            Bx(curb, o, r, Vector3.zero, new Vector3(w, Mt(0.15f), d));
                            Bx(PM("#e9e6df", 0.0008f), o, r, new Vector3(0, 0.018f * s, 0.001f * s), new Vector3(0.03f, 0.0016f, 0.012f) * s);
                            Bx(PM("#8fc3d6", 0.0006f), o, r, new Vector3(0, 0.002f * s, -0.0045f * s), new Vector3(0.028f, 0.016f, 0.0008f) * s);
                            foreach (var x in new[] { -0.0145f, 0.0145f }) Bx(steel, o, r, new Vector3(x * s, 0, -0.0045f * s), new Vector3(0.0012f, 0.018f, 0.0012f) * s);
                            Bx(GlowM("#f2d7e6", "#ff6fb8", 1.0f, 1.8f), o, r, new Vector3(0.0145f * s, 0.003f * s, 0.0005f * s), new Vector3(0.0008f, 0.012f, 0.008f) * s);
                            Bx(PM("#b07a50", 0.0006f), o, r, new Vector3(-0.002f * s, 0.0035f * s, -0.002f * s), new Vector3(0.02f, 0.0012f, 0.003f) * s);
                            foreach (float sx in new[] { -1f, 1f })
                            {
                                Bx(PM("#8a7f74", 0.0006f), o, r, new Vector3(sx * w * 0.4f, 0, 0), new Vector3(Mt(1.4f), Mt(0.6f), Mt(1.4f)));
                                AddM(PM("#4f9d55", 0.0006f), CityMeshes.Sphere(), Matrix4x4.TRS(o + r * new Vector3(sx * w * 0.4f, Mt(0.55f), 0), r, new Vector3(Mt(1.5f), Mt(1.1f), Mt(1.5f))));
                            }
                        }
                        break;
                }
            }
            // 暂停钮的位置先占住（玩家正前方、主城近边的空草地；和 PauseButton 同一套找法），城边设施和栏杆都让开它
            if (z == city.zones[0])
            {
                var hd = Camera.main ? Camera.main.transform.position : z.Center;
                float a0 = Mathf.Clamp(Vector3.Dot(hd - z.origin, z.u), 0.06f, z.w - 0.06f);
                var prot = Quaternion.LookRotation(-z.v, Vector3.up); var near0 = z.Point(a0, z.h);
                pauseRock = null;
                for (float b = 0.08f; b > -0.25f && pauseRock == null; b -= 0.01f) { var cc = near0 + z.v * b; cc.y = gy0; if (GrassFree(z, cc, new Vector2(0.035f, 0.0175f), prot, 0.022f, 0.006f)) pauseRock = cc; }
                if (pauseRock.HasValue) stuff.Add(RectBounds(pauseRock.Value, prot, 0.07f + 0.024f, 0.035f + 0.024f));
            }
            int placed = 0;
            var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            for (int di = 0; di < 4; di++)
            {
                var (dx, dy) = dirs[di]; bool alongY = dx != 0;   // 外边沿 b 方向排（左右两侧）还是沿 a 方向排（前后两侧）
                var outW = (z.u * dx + z.v * dy).normalized; var face = Quaternion.LookRotation(-outW, Vector3.up);   // 本地 +z 朝路
                int nAlong = alongY ? ny : nx, nAcross = alongY ? nx : ny;
                for (int t = 0; t < nAlong; t++)
                {
                    // 这一排最外面的陆地格
                    int edge = -1;
                    for (int s = 0; s < nAcross; s++) { int gx = alongY ? (dx > 0 ? nx - 1 - s : s) : t, gyy = alongY ? t : (dy > 0 ? ny - 1 - s : s); if (z.CellLand(gx, gyy)) { edge = s; break; } }
                    if (edge < 0) continue;
                    int ex = alongY ? (dx > 0 ? nx - 1 - edge : edge) : t, ey = alongY ? t : (dy > 0 ? ny - 1 - edge : edge);
                    var faceC = z.Point((ex + 0.5f + dx * 0.5f) * c, (ey + 0.5f + dy * 0.5f) * c); faceC.y = gy0;
                    if (OtherLand(z, faceC + outW * c * 0.5f, 0.004f) || NearOutlet(faceC)) continue;
                    // 顺边的路（这一格是平行于外边的路）：路口对着的格子立路灯
                    bool parallelRoad = alongY ? ex % 3 == 0 : ey % 3 == 0;
                    if (parallelRoad && t % 3 == 0)
                    {
                        var lp = faceC + outW * Mt(1.2f); var lr = face;
                        if (GrassFree(z, lp, new Vector2(Mt(0.4f), Mt(0.4f)), lr, 0.006f, 0.001f))
                        {
                            Lamp(lp, lr);
                            stuff.Add(new Bounds(lp + Vector3.up * 0.014f, new Vector3(Mt(1f), 0.028f, Mt(1f)))); placed++;
                        }
                    }
                    // 每个街区对着的地方（t = 3m + 1, 3m + 2 两格都在外边上）一组设施
                    if (t % 3 != 1 || t + 1 >= nAlong) continue;
                    {
                        int edge2 = -1;
                        for (int s = 0; s < nAcross; s++) { int gx = alongY ? (dx > 0 ? nx - 1 - s : s) : t + 1, gyy = alongY ? t + 1 : (dy > 0 ? ny - 1 - s : s); if (z.CellLand(gx, gyy)) { edge2 = s; break; } }
                        if (edge2 != edge) continue;   // 两格外沿不齐（凹口）不放
                    }
                    var mid = faceC + (alongY ? z.v : z.u) * (c * 0.5f);
                    // 这里草地有多深（顺着往外量到离崖边 8mm）
                    float avail = 0; for (float q = 0.004f; q < 0.08f; q += 0.002f) { if (GroundDist(z, mid + outW * q) < 0.008f) break; avail = q; }
                    int kind = (t / 3 + di * 2 + (Mathf.Abs(z.id.GetHashCode()) & 3)) % 4;   // 0 设备小院 1 停车带 2 通讯站 3 公交站
                    float fw = c * 1.55f;
                    for (int tries = 0; tries < 4; tries++, kind = (kind + 1) % 4)
                    {
                        float d = kind == 3 ? Mt(3.6f) : kind == 1 ? Mt(6.2f) : Mt(7.5f);
                        float set = Mt(1.0f);
                        if (avail < set + d) continue;
                        var o = mid + outW * (set + d / 2); var r = face;
                        if (!GrassFree(z, o, new Vector2(fw / 2, d / 2), r, 0.008f, 0.001f)) continue;
                        float w = kind == 3 ? Mt(8.5f) : fw;
                        Unit(kind, o, r, w, d, (uint)(t * 31 + di * 7 + 5));
                        stuff.Add(RectBounds(o, r, w, d));
                        placed++;
                        break;
                    }
                }
            }
            // 大块空草地（拐角的大弧、郊区外面）：按城区方向排成整齐的网格，一格一组设施，朝向最近的城里
            {
                float fw = c * 1.55f, dd = Mt(7.5f), px = fw + 0.014f, py = dd + 0.016f;
                int ia = 0;
                for (float a = -0.4f; a < z.w + 0.4f; a += px, ia++)
                {
                    int ib = 0;
                    for (float b = -0.4f; b < z.h + 0.4f; b += py, ib++)
                    {
                        // 格子卡在弧边上放不下时，按 1/3 格对齐微移再试（仍然顺着城区轴线成行成列）；先试大的正常朝向，再试窄的
                        bool done = false;
                        foreach (var (sa, sb) in new[] { (0f, 0f), (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f), (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
                        {
                            var o = z.Point(a + sa * px / 3, b + sb * py / 3); o.y = gy0;
                            if (GroundDist(z, o) < 0.016f || OnLand(o, 0.01f) || NearOutlet(o) || OtherLand(z, o, 0.01f)) continue;
                            // 朝向：往 ±u / ±v 四个方向找最近的陆地（城里），本地 +z 朝它
                            Vector3 best = -z.v; float bd = 9;
                            foreach (var dv in new[] { z.u, -z.u, z.v, -z.v })
                                for (float q = 0.01f; q < Mathf.Min(bd, 0.4f); q += 0.01f) if (OnLand(o + dv * q, 0)) { if (q < bd) { bd = q; best = dv; } break; }
                            var r = Quaternion.LookRotation(best, Vector3.up);
                            bool rotated = Mathf.Abs(Vector3.Dot(best, z.u)) > 0.5f;   // 朝 ±u 时设施的宽边顺着 v 排，格子是 px × py，这时候换成窄的
                            foreach (bool small in new[] { false, true })
                            {
                                float w = rotated ? Mathf.Min(fw, py - 0.012f) : fw, d = rotated ? Mathf.Min(dd, px - 0.012f) : dd;
                                int kind = new[] { 0, 1, 4, 2, 1, 4 }[(ia * 2 + ib * 3 + (Mathf.Abs(z.id.GetHashCode()) & 7)) % 6];
                                if (rotated) kind = new[] { 4, 1 }[(ia + ib) & 1];   // 窄格放得下的
                                if (small) { w = Mathf.Min(w, Mt(13f)); d = Mathf.Min(d, Mt(6.2f)); kind = new[] { 4, 1 }[(ia + ib + 1) & 1]; }   // 小一号：街角小广场 / 短停车带
                                if (!GrassFree(z, o, new Vector2(w / 2, d / 2), r, 0.009f, 0.003f)) continue;
                                Unit(kind, o, r, w, d, (uint)(ia * 131 + ib * 17 + 3));
                                stuff.Add(RectBounds(o, r, w, d));
                                placed++; done = true; break;
                            }
                            if (done) break;
                        }
                    }
                }
            }
            // 崖边栏杆：顺着草地轮廓往里 5mm，立柱每 1.2cm，两道横杆；接缝 / 瀑布口 / 挨着马路的地方断开
            {
                int n = L.Count; float h = Mt(1.1f), inset = 0.005f;
                var cum = new float[n + 1]; for (int i = 0; i < n; i++) cum[i + 1] = cum[i] + (L[(i + 1) % n] - L[i]).magnitude;
                Vector3? prev = null;
                for (float s0 = 0; s0 < cum[n]; s0 += 0.012f)
                {
                    int i = 0; while (i < n - 1 && cum[i + 1] < s0) i++;
                    var A = L[i]; var B = L[(i + 1) % n]; float f = (s0 - cum[i]) / Mathf.Max(1e-6f, cum[i + 1] - cum[i]);
                    var p2 = Vector2.Lerp(A, B, f); var t2 = (B - A).normalized; var n2 = new Vector2(t2.y, -t2.x);
                    var p3 = new Vector3(p2.x, gy0, p2.y); var nn = new Vector3(n2.x, 0, n2.y);
                    var inward = GroundDist(z, p3 + nn * 0.004f) > GroundDist(z, p3 - nn * 0.004f) ? nn : -nn;
                    var q = p3 + inward * inset;
                    bool ok = !OtherLand(z, p3 - inward * 0.02f, 0.004f) && !NearOutlet(q) && !OnLand(q, 0.004f) && GroundDist(z, q) > 0.003f;
                    if (ok) foreach (var b in stuff) { var dd = new Vector2(Mathf.Max(0, Mathf.Abs(q.x - b.center.x) - b.extents.x), Mathf.Max(0, Mathf.Abs(q.z - b.center.z) - b.extents.z)); if (dd.magnitude < 0.002f && b.max.y > gy0 - 0.005f && b.min.y < gy0 + 0.05f) { ok = false; break; } }
                    if (!ok) { prev = null; continue; }
                    AddM(steel, cyl, Matrix4x4.TRS(q, Quaternion.identity, new Vector3(Mt(0.14f), h, Mt(0.14f))));
                    if (prev.HasValue)
                    {
                        var seg = q - prev.Value; float len = seg.magnitude;
                        if (len < 0.02f)
                        {
                            var rr = Quaternion.LookRotation(seg / len, Vector3.up);
                            foreach (float hy in new[] { h, h * 0.5f }) AddM(steel, box, Matrix4x4.TRS((q + prev.Value) * 0.5f + Vector3.up * (hy - Mt(0.05f)), rr, new Vector3(Mt(0.1f), Mt(0.1f), len)));
                        }
                    }
                    prev = q;
                }
            }
            if (parts.Count == 0) return;
            var root = new GameObject("Fringe_" + z.id).transform; root.SetParent(this.root, false);
            int mi = 0;
            foreach (var kv in parts)
            {
                var mesh = new Mesh { name = "fringe" + mi, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.CombineMeshes(kv.Value.ToArray(), true, true); mesh.RecalculateBounds();
                var go = new GameObject("F" + mi++); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = kv.Key; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // 12-08 用户：路的边要和地图边对上，路的尽头可以有路障，更真实 ——
        // 每条断头路（往前没路了、后面有路；不是 T 字路口、前面也不是接着走的别的城区 / 桥）在尽头横一道红白条纹路障，旁边两个锥桶，路障顶上两盏小黄灯
        void BuildRoadblocks(Zone z)
        {
            float c = z.cell; int nx = z.Cols, ny = z.LandRows;
            var mats = new[] { CityMaterials.Solid("#2b2833"), CityMaterials.Solid("#e8433a"), CityMaterials.Solid("#f1eeea"), CityMaterials.Solid("#ff8a1f"), CityMaterials.Glow("#ffb020", 1.6f), CityMaterials.Solid("#6f6a74"), CityMaterials.Solid("#1d1a22") };
            var parts = new List<CombineInstance>[mats.Length]; for (int i = 0; i < parts.Length; i++) parts[i] = new List<CombineInstance>();
            var box = CityMeshes.Box(); var cone = CityMeshes.Cylinder(10, 0.12f); var cyl = CityMeshes.Cylinder(8); var jersey = JerseyMesh();
            float Mt(float meters) => meters * K * scale;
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
                        var rot = Quaternion.LookRotation(dirW, Vector3.up);                    // 本地 x = 横跨路面，本地 +z = 往外（崖边）
                        var o = endW - dirW * c * 0.16f; o.y = z.origin.y;
                        void Add(int m, Mesh mesh, Vector3 lp, Vector3 sz, float yaw = 0, float roll = 0) => parts[m].Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(o + rot * lp, rot * Quaternion.Euler(0, yaw, roll), sz) });
                        float road = c * 0.92f;
                        // 1. 最外面一排水马（橙白相间，首尾相接横跨整条路）
                        {
                            int nj = Mathf.Max(3, Mathf.RoundToInt(road / Mt(2.0f))); float jl = road / nj;
                            for (int k = 0; k < nj; k++) Add((k & 1) == 0 ? 3 : 2, jersey, new Vector3(-road / 2 + jl * (k + 0.5f), 0, c * 0.08f), new Vector3(jl * 0.97f, Mt(0.95f), Mt(0.65f)));
                        }
                        // 2. 中间一道 A 字架栏杆：两副 A 字腿 + 三道红白横板 + 腿顶黄灯 + 正中“道路封闭”牌
                        {
                            float W = road * 0.62f, H = Mt(1.6f);
                            foreach (float sx in new[] { -1f, 1f })
                            {
                                foreach (float lz in new[] { -1f, 1f }) Add(0, box, new Vector3(sx * W * 0.46f, 0, lz * Mt(0.35f)), new Vector3(Mt(0.12f), H, Mt(0.12f)), 0, 0);
                                Add(0, box, new Vector3(sx * W * 0.46f, H * 0.18f, 0), new Vector3(Mt(0.1f), Mt(0.1f), Mt(0.75f)));   // 腿间横撑
                                Add(0, box, new Vector3(sx * W * 0.46f, 0, 0), new Vector3(Mt(0.3f), Mt(0.08f), Mt(0.9f)));        // 底脚
                                Add(4, cyl, new Vector3(sx * W * 0.46f, H, 0), new Vector3(Mt(0.28f), Mt(0.22f), Mt(0.28f)));     // 黄灯
                                Add(0, cyl, new Vector3(sx * W * 0.46f, H - Mt(0.05f), 0), new Vector3(Mt(0.32f), Mt(0.06f), Mt(0.32f)));
                            }
                            int seg = 8;
                            for (int band = 0; band < 3; band++)
                                for (int k = 0; k < seg; k++)
                                    Add(((k + band) & 1) == 0 ? 1 : 2, box, new Vector3(-W / 2 + W * (k + 0.5f) / seg, H * (0.38f + band * 0.2f), -Mt(0.4f)), new Vector3(W / seg + 0.0001f, Mt(0.22f), Mt(0.06f)));
                            // 封闭牌：白底红边，中间一道黑色字条
                            float sw = Mt(2.2f), sh = Mt(0.9f); var sp = new Vector3(0, H + Mt(0.1f), -Mt(0.42f));
                            Add(0, box, new Vector3(0, H * 0.96f, -Mt(0.4f)), new Vector3(Mt(0.08f), Mt(0.5f), Mt(0.06f)));
                            Add(1, box, sp, new Vector3(sw, sh, Mt(0.05f)));
                            Add(2, box, sp + new Vector3(0, Mt(0.08f), -Mt(0.02f)), new Vector3(sw - Mt(0.22f), sh - Mt(0.22f), Mt(0.03f)));
                            Add(6, box, sp + new Vector3(0, sh * 0.5f, -Mt(0.04f)), new Vector3(sw * 0.62f, Mt(0.16f), Mt(0.02f)));
                            Add(6, box, sp + new Vector3(0, sh * 0.28f, -Mt(0.04f)), new Vector3(sw * 0.42f, Mt(0.1f), Mt(0.02f)));
                        }
                        // 3. 城里那侧三个锥桶（橙色锥身 + 两道反光白圈 + 黑色方底）
                        foreach (float sx in new[] { -0.34f, 0f, 0.34f })
                        {
                            var cp = new Vector3(sx * road, 0, -c * 0.12f);
                            Add(0, box, cp, new Vector3(Mt(0.55f), Mt(0.06f), Mt(0.55f)));
                            Add(3, cone, cp + new Vector3(0, Mt(0.06f), 0), new Vector3(Mt(0.42f), Mt(0.85f), Mt(0.42f)));
                            Add(2, cyl, cp + new Vector3(0, Mt(0.38f), 0), new Vector3(Mt(0.3f), Mt(0.1f), Mt(0.3f)));
                            Add(2, cyl, cp + new Vector3(0, Mt(0.6f), 0), new Vector3(Mt(0.21f), Mt(0.08f), Mt(0.21f)));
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

        // 水马截面（长 1 沿 x，底宽 1 沿 z，高 1）：底部宽、往上收窄，上沿一道圆棱 —— 和真实的塑料防撞水马一样的轮廓
        static Mesh jerseyMesh;
        static Mesh JerseyMesh()
        {
            if (jerseyMesh) return jerseyMesh;
            var prof = new[] { new Vector2(-0.5f, 0), new Vector2(-0.5f, 0.12f), new Vector2(-0.34f, 0.3f), new Vector2(-0.2f, 0.88f), new Vector2(-0.12f, 1f), new Vector2(0.12f, 1f), new Vector2(0.2f, 0.88f), new Vector2(0.34f, 0.3f), new Vector2(0.5f, 0.12f), new Vector2(0.5f, 0) };
            var v = new List<Vector3>(); var t = new List<int>(); int n = prof.Length;
            // 侧面（每条边单独两个点，保持硬边）
            for (int i = 0; i < n - 1; i++)
            {
                var a = prof[i]; var b = prof[i + 1]; int b0 = v.Count;
                v.Add(new Vector3(-0.5f, a.y, a.x)); v.Add(new Vector3(0.5f, a.y, a.x)); v.Add(new Vector3(-0.5f, b.y, b.x)); v.Add(new Vector3(0.5f, b.y, b.x));
                t.AddRange(new[] { b0, b0 + 1, b0 + 2, b0 + 1, b0 + 3, b0 + 2 });
            }
            // 两头封口（扇形）
            foreach (float ex in new[] { -0.5f, 0.5f })
            {
                int b0 = v.Count; foreach (var p in prof) v.Add(new Vector3(ex, p.y, p.x));
                for (int i = 1; i < n - 1; i++) { if (ex < 0) t.AddRange(new[] { b0, b0 + i, b0 + i + 1 }); else t.AddRange(new[] { b0, b0 + i + 1, b0 + i }); }
            }
            var m = new Mesh { name = "jersey" }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            // 法线朝外检查：侧面第一片要朝 -z
            if (Vector3.Dot(m.normals[0], Vector3.back) < 0) { var tt = m.triangles; for (int i = 0; i < tt.Length; i += 3) (tt[i + 1], tt[i + 2]) = (tt[i + 2], tt[i + 1]); m.triangles = tt; m.RecalculateNormals(); }
            return jerseyMesh = m;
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
            static float Tin(float t) => WallIn * (1 - Mathf.Pow(1 - t, 1.8f)) * 0.55f + WallIn * t * 0.45f;
            float In(int i, float t, float per) => Mathf.Min(rad[i] * 0.85f, Mathf.Lerp(t * 0.004f, Tin(t), fk[i]) + fk[i] * (Mathf.PerlinNoise(ox + per * 11f, t * 14f) - 0.5f) * 0.0015f * t);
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
                rockMat.SetTexture("_BaseMap", UrbanTex()); rockMat.SetFloat("_OutlineWidth", 0.0012f);
                FaceOut(MeshPart(root, "Wall", wv, wu, wt, rockMat, false), o0);
            }
            // 岩壁底沿（世界 xz）：拼成整座山的山顶轮廓
            {
                var f = new List<Vector2>(N); foreach (var q in Q[Rings]) { var w = W3(q); f.Add(new Vector2(w.x, w.z)); } feet.Add(f);
                // 贴图坐标也记下来：山体接在这圈底沿下面，从这里接着往下铺，岩块才连得上（不然交界是一道横线）
                float vOff = (z.origin.y + PadY - mtTop) / 0.24f;
                for (int i = 0; i < N; i++) footUV.Add((f[i], cum[i] / 0.24f, vOff));
            }
            // （12-08 去掉了自由边外沿的小光点：底座改成城市地基后，它们成了飘在崖外半空的白方块）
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
                var b = r.bounds; if (b.extents.x > 0.06f || b.extents.z > 0.06f) continue;   // 地面、岩壁、整片马路，还有合并过的整片小件（包围盒很大，不能当占地）
                var n = r.gameObject.name; if (n == "Ground" || n == "Wall" || n == "Cap" || n == "Mist" || n == "Skirt" || n == "Pool" || n == "Pit" || n.StartsWith("Chunk_") || n.StartsWith("Merged_")) continue;
                smallStuff.Add(b);
            }
            // 楼（含郊区小地块）按整块地块登记（楼的网格多半合并进了 Batched，单看渲染器找不到）
            foreach (var bd in city.buildings)
            {
                var z = bd.zone; if (z == null) continue;
                var ctr = z.Point(bd.a, bd.b); float hw = Mathf.Max(bd.lotW, bd.fw) * 0.5f, hd = Mathf.Max(bd.lotD, bd.fd) * 0.5f;
                var ext = new Vector3(Mathf.Abs(z.u.x) * hw + Mathf.Abs(z.v.x) * hd, 0.05f, Mathf.Abs(z.u.z) * hw + Mathf.Abs(z.v.z) * hd);
                smallStuff.Add(new Bounds(ctr + Vector3.up * 0.05f, ext * 2));
            }
            foreach (var o in city.opens)
            {
                var z = o.zone; if (z == null) continue;
                var ctr = z.Point(o.a, o.b); float hw = o.w * 0.5f, hd = o.d * 0.5f;
                smallStuff.Add(new Bounds(ctr + Vector3.up * 0.03f, new Vector3(Mathf.Abs(z.u.x) * hw + Mathf.Abs(z.v.x) * hd, 0.03f, Mathf.Abs(z.u.z) * hw + Mathf.Abs(z.v.z) * hd) * 2));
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
            // 有朝向的矩形 vs 小物件的包围盒（xz 平面分离轴：世界 x、z 和矩形自己的两条轴）
            var ax2 = new Vector2(ax.x, ax.z); var az2 = new Vector2(az.x, az.z); float hx = half.x + clear * 0.5f, hz = half.y + clear * 0.5f;
            foreach (var b in SmallStuff())
            {
                if (!(b.max.y > GrassY(z) - 0.01f && b.min.y < GrassY(z) + 0.3f)) continue;
                var dc = new Vector2(b.center.x - c.x, b.center.z - c.z);
                float rx = Mathf.Abs(ax2.x) * hx + Mathf.Abs(az2.x) * hz, rz = Mathf.Abs(ax2.y) * hx + Mathf.Abs(az2.y) * hz;
                if (Mathf.Abs(dc.x) > rx + b.extents.x || Mathf.Abs(dc.y) > rz + b.extents.z) continue;
                if (Mathf.Abs(Vector2.Dot(dc, ax2)) > hx + Mathf.Abs(ax2.x) * b.extents.x + Mathf.Abs(ax2.y) * b.extents.z) continue;
                if (Mathf.Abs(Vector2.Dot(dc, az2)) > hz + Mathf.Abs(az2.x) * b.extents.x + Mathf.Abs(az2.y) * b.extents.z) continue;
                return false;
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
        const float MtH = 0.022f, MtSkirt = 0.03f;   // 整体地基：最低城区挡土墙下面再 2.2cm，然后 3cm 渐隐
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
                    float d = 0;   // 薄地基：竖直往下，不再往外放成山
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
            mtMat.SetTexture("_BaseMap", UrbanTex()); mtMat.SetFloat("_OutlineWidth", 0.0012f);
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
            // 渐隐下沿：地基桩那一层接着往下 3cm，透明度渐到 0（不再是实心山）
            {
                var sv = new List<Vector3>(); var su = new List<Vector2>(); var st = new List<int>();
                for (int i = 0; i < N; i++)
                {
                    int j = (i + 1) % N; float ua = mu0[i], ub = mu0[j];
                    float step = ((j == 0 ? perim : cum[j]) - cum[i]) / 0.24f;
                    if (Mathf.Abs(ub - ua) > step * 3 + 0.02f) ub = ua + step * Mathf.Sign(ub - ua == 0 ? 1 : ub - ua);
                    int b0 = sv.Count; var qa = Qp[K - 1][i]; var qb = Qp[K - 1][j];
                    sv.Add(new Vector3(qa.x, Y[K - 1][i] + 0.0005f, qa.y)); su.Add(new Vector2(ua, 0));
                    sv.Add(new Vector3(qb.x, Y[K - 1][j] + 0.0005f, qb.y)); su.Add(new Vector2(ub, 0));
                    sv.Add(new Vector3(qa.x, Y[K - 1][i] - MtSkirt, qa.y)); su.Add(new Vector2(ua, 1));
                    sv.Add(new Vector3(qb.x, Y[K - 1][j] - MtSkirt, qb.y)); su.Add(new Vector2(ub, 1));
                    st.AddRange(new[] { b0, b0 + 2, b0 + 1, b0 + 1, b0 + 2, b0 + 3 });
                }
                var skMat = new Material(CityMaterials.FadeShader) { name = "baseskirt" }; skMat.SetTexture("_BaseMap", UrbanSkirtTex());
                var sk = MeshPart(root, "Skirt", sv, su, st, skMat, false); FaceOutAt(sk, 0, new Vector3(nrm[0].x, 0, nrm[0].y));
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
            for (float s0 = rng.Range(0, 0.05f); s0 < perim; s0 += rng.Range(0.05f, 0.09f))
            {
                int i = 0; while (i < N - 1 && cum[i + 1] < s0) i++;
                var o = new Vector3(nrm[i].x, 0, nrm[i].y); var q = Qp[K - 1][i];
                var c = new Vector3(q.x, Y[K - 1][i] - MtSkirt * rng.Range(0.3f, 0.9f), q.y) + o * Mathf.Min(capS[i], rng.Range(0.005f, 0.03f));
                float w = rng.Range(0.10f, 0.18f); Puff(c, o, w, w * rng.Range(0.35f, 0.5f), 0.45f);
            }
            var mistMat = new Material(CityMaterials.FadeShader) { name = "mountainmist" }; mistMat.SetTexture("_BaseMap", MistTex()); mistMat.SetColor("_BaseColor", new Color(0.86f, 0.84f, 1f, 0.5f));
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

        // 12-08 晚：城市地基剖面贴图（u 沿周长可平铺，1 张 = 0.24m；v = 从本城区草地往下的深度 / 0.24m，0 = 顶）：
        //   草皮垂边 → 一道土 → 浅色压顶 → 混凝土挡土墙（3.4cm 一块墙板：接缝、泄水孔、水渍）→ 电缆托架 →
        //   管线层（锈色大管、蓝色水管、成束的电缆套管截面）→ 地基板（钢筋头）→ 一根根地基桩
        static Texture2D urbanTex, urbanSkirtTex;
        static Color32 PileAt(int x, int y, float dark)
        {
            // 地基桩层：深色土，每 32px 一根浅色桩（左亮右暗），桩之间零星石子
            int px = (x + 16) & 31; var bg = Color32.Lerp(C("#4a4154"), C("#352e40"), dark);
            float n = Mathf.Lerp(Mathf.PerlinNoise(x * 0.11f, y * 0.11f), Mathf.PerlinNoise((x - 256) * 0.11f, y * 0.11f), x / 256f);
            if (px >= 12 && px < 21) { var c = Color32.Lerp(C("#7b7287"), C("#5e5669"), dark); if (px == 12) c = C("#958ca0"); else if (px == 20) c = C("#3e3649"); return c; }
            if (n > 0.72f) return Color32.Lerp(bg, C("#6a5f72"), 0.5f);
            return bg;
        }
        static Texture2D UrbanTex()
        {
            if (urbanTex) return urbanTex;
            const int W = 256, H = 256; var px = new Color32[W * H];
            var grass = C("#5f8f4c"); var grassD = C("#4b7640"); var soil = C("#5a3a32");
            var cope = C("#cfc5bb"); var copeL = C("#efe6dc"); var wallA = C("#8f8797"); var wallB = C("#978e9e"); var seam = C("#463d52"); var seamL = C("#b3aabb");
            var util = C("#51475c"); var tray = C("#a59cae"); var dark = C("#241d2d");
            float Tile(float x, float y, float f) => Mathf.Lerp(Mathf.PerlinNoise(x * f, y * f), Mathf.PerlinNoise((x - W) * f, y * f), x / W);
            var rng = new Rng(7311);
            var drains = new int[8]; for (int i = 0; i < 8; i++) drains[i] = rng.Chance(0.6f) ? rng.Int(8, 24) : -1;   // 每块墙板的泄水孔位置（没有 = -1）
            var stains = new float[8]; for (int i = 0; i < 8; i++) stains[i] = rng.Range(0, 1);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float n = Tile(x, y, 0.07f), n2 = Tile(x + 31, y + 7, 0.16f);
                    float g = 7 + Tile(x, 3, 0.09f) * 3 + (n2 > 0.66f ? 2 : 0);
                    Color32 c;
                    if (y < g) c = n2 > 0.55f ? grassD : grass;                          // 草皮垂边
                    else if (y < g + 2) c = soil;                                         // 一道土
                    else if (y < 13) c = y < 11 ? (y == 10 ? copeL : cope) : seam;        // 压顶（上面一道亮边）+ 下面的阴影缝
                    else if (y < 40)                                                      // 挡土墙板
                    {
                        int panel = x >> 5, lx = x & 31;
                        c = (panel & 1) == 0 ? wallA : wallB;
                        c = Color32.Lerp(c, C("#7c7486"), Mathf.Clamp01((n - 0.5f) * 1.4f));
                        // 水渍：从上往下几道竖向暗痕
                        float st = Mathf.Abs(lx - 6 - stains[panel] * 20) < 2 + n2 * 2 ? Mathf.Clamp01((y - 13) / 20f) * 0.35f : 0;
                        int d = drains[panel];
                        if (d >= 0 && Mathf.Abs(lx - d) <= 1 && y >= 30 && y <= 32) c = dark;                 // 泄水孔
                        else if (d >= 0 && Mathf.Abs(lx - d) <= 1 && y > 32) c = Color32.Lerp(c, C("#5d5367"), 0.55f);   // 孔下的水痕
                        else if (st > 0) c = Color32.Lerp(c, C("#6a6175"), st);
                        if (lx == 0) c = seam; else if (lx == 1) c = seamL;                                     // 竖缝
                        if (y == 26) c = seam; else if (y == 27) c = Color32.Lerp(c, seamL, 0.6f);              // 横缝
                    }
                    else if (y < 42) c = dark;                                            // 墙脚阴影
                    else if (y < 44) c = y == 42 ? tray : C("#7d7488");                   // 电缆托架
                    else if (y < 66)                                                      // 管线层
                    {
                        c = Color32.Lerp(util, C("#463c50"), Mathf.Clamp01((n - 0.4f) * 1.5f));
                        Pipe(ref c, x, y, 20, 55, 7.5f, C("#c27b4c"), C("#e5a47a"));     // 锈色大管
                        Pipe(ref c, x, y, 148, 54, 7.5f, C("#c27b4c"), C("#e5a47a"));
                        Pipe(ref c, x, y, 70, 57, 5f, C("#5d8fc6"), C("#9cc3ea"));       // 蓝色水管
                        Pipe(ref c, x, y, 196, 56, 5f, C("#5d8fc6"), C("#9cc3ea"));
                        foreach (int bx in new[] { 104, 232 })                            // 成束的电缆套管
                            for (int k = 0; k < 3; k++) Pipe(ref c, x, y, bx + k * 6, 52 + (k & 1) * 5, 2.6f, C("#a69db3"), C("#d8d0e2"));
                        Pipe(ref c, x, y, 120, 59, 3.4f, C("#e0c34a"), C("#f6e59a"));    // 黄色燃气管
                    }
                    else if (y < 70) c = y == 66 ? C("#8a8195") : C("#6c6377");         // 地基板上沿
                    else if (y < 82) { c = C("#625a6d"); if (((x + (y / 6) * 8) % 16) == 0 && (y % 6) == 3) c = C("#b07a5a"); }   // 地基板（钢筋头）
                    else c = PileAt(x, y, Mathf.Clamp01((y - 82) / 120f));               // 地基桩
                    px[y * W + x] = c;
                }
            urbanTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "urbanbase", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            urbanTex.wrapModeV = TextureWrapMode.Clamp;
            urbanTex.SetPixels32(px); urbanTex.Apply(true);
            return urbanTex;
        }
        // 管道截面：外圈管壁（左上一道高光）+ 黑色管口
        static void Pipe(ref Color32 c, int x, int y, int cx, int cy, float r, Color32 wall, Color32 hi)
        {
            float dx = Mathf.DeltaAngle(0, (x - cx) * 360f / 256f) * 256f / 360f, dy = y - cy;   // 横向按 256 环绕
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d > r + 0.8f) return;
            if (d > r) { c = C("#241d2d"); return; }                        // 描边
            if (d < r * 0.58f) { c = C("#1d1725"); return; }                // 管口
            c = (dx + dy) < -r * 0.35f ? hi : wall;
        }
        // 地基桩往下渐隐（v 0 → 1：不透明 → 透明，边带噪声）
        static Texture2D UrbanSkirtTex()
        {
            if (urbanSkirtTex) return urbanSkirtTex;
            const int W = 256, H = 64; var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = y / (float)(H - 1);
                    float nz = Mathf.Lerp(Mathf.PerlinNoise(x * 0.06f, y * 0.12f), Mathf.PerlinNoise((x - W) * 0.06f, y * 0.12f), x / (float)W);
                    float al = Mathf.Clamp01(1 - v * 1.15f + (nz - 0.5f) * 0.4f); al *= al;
                    var c = PileAt(x, 120 + y / 2, 0.55f + v * 0.3f); c.a = (byte)(al * 255); px[y * W + x] = c;
                }
            urbanSkirtTex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "urbanskirt", wrapMode = TextureWrapMode.Repeat }; urbanSkirtTex.wrapModeV = TextureWrapMode.Clamp;
            urbanSkirtTex.SetPixels32(px); urbanSkirtTex.Apply(true);
            return urbanSkirtTex;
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
