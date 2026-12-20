// 12-15 VR 2-2 霓虹大桥：倒 Y 单塔斜拉桥（概念图 概念图/19_全境沉浸_霓虹港湾/2-2_霓虹大桥.png；原创造型：单根倒 Y 钢灰塔 + 青色拉索）。
// 世界坐标直接摆（不挂在放大 2 倍的城区根节点下），按玩家进关时的正前 F / 左 Lv：
//   · 桥轴在玩家前方 fwd0（= 桥头堡那块街区的中线），沿 Lv 往左跨海；“L” = 离玩家往左的水平距离（米）
//   · 近端桥头堡（Tools/blender_bridge.py 的 bridge_head）在近圈左前那块街区，车行门洞朝海；对岸同一个模型掉头放在对岸第一排街区
//   · 桥塔（bridge_pylon）立在 L=PylonL 的海里；桥面顶高 H(L)（离水面）：两头 0.12（= 门洞底 8 米），主跨中间拱到 0.33，货轮从主跨底下过
//   · 拉索 44 根：两个索面 × 边跨 / 主跨 × 11，上端在塔柱两侧锚块（和 Blender 同一公式），下端在桥面护栏顶
// 模型比例：真实 1 米 = 世界 0.015 米（城区 0.0075 × VR 放大 2）。
// 玩法（关卡提示“斜拉索能打断：桥面没了拉索就会塌”）：
//   · 扔出去的东西擦到拉索（GameViewDocks 每帧问 HitPoint）→ 闪白、迸火花、钢索绷断声，断口两头各自回弹缩短：上半截挂在塔上晃，下半截甩过护栏垂下去，青光熄灭
//   · 主跨断够 MainBreak 根 → 塌桥（凡事有过程）：预警（吱呀、灯带和剩下的索乱闪、桥面轻颤、桥上的车急刹）→ 剩下的索一根接一根崩、桥面从中间往下沉
//     → 中间断开，两半各绕自己的支点翻下去（连车一起），砸进海里溅起水柱 → 慢慢沉没；两头的车停在断口前排队
//   · 船（两条航道都在主跨底下）：预警一响，桥下的船鸣笛全速冲出去，没进桥下的停在桥外；桥下清空了才往下塌（最多等 6 秒），沉完放行
//   · 边跨底下有两座墩撑着：索断了不塌
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrBridge : MonoBehaviour
    {
        public const float S = 0.015f;                    // 真实米 → 世界米
        public const float PylonL = 2.4f;                 // 桥塔离玩家（往左）
        public const float H0 = 0.12f, Hc = 0.33f;        // 桥头 / 拱顶桥面高（离水面）
        public const float CrestL = 3.0f, RampIn = 0.8f, RampOut = 4.6f;
        public const float HalfW = 0.13f, Depth = 0.024f; // 桥面半宽（含护栏）/ 箱梁高
        const float HeadNearL = 0.6f;                     // 近端桥头堡中心
        public static float HeadFarL => VrLevels.FarShore + 0.4f;   // 对岸桥头堡中心（对岸第一排街区中线）

        /// <summary>桥面顶离水面的高度：两头平、中间按余弦拱起（近岸一段缓、对岸一段陡一点）</summary>
        public static float H(float L)
        {
            if (L <= RampIn || L >= RampOut) return H0;
            if (L <= CrestL) return H0 + (Hc - H0) * (1 - Mathf.Cos(Mathf.PI * (L - RampIn) / (CrestL - RampIn))) * 0.5f;
            return H0 + (Hc - H0) * (1 + Mathf.Cos(Mathf.PI * (L - CrestL) / (RampOut - CrestL))) * 0.5f;
        }

        /// <summary>桥头堡所在街区（玩家视角坐标，bx 右 / by 前）；没有桥 = null</summary>
        public static Vector2Int? HeadBlock { get { var d = VrLevels.All[Mathf.Clamp(VrLevels.Current, 0, VrLevels.All.Length - 1)]; return d.bridge != null && d.bridge.Length > 0 ? d.bridge[0] : null; } }
        /// <summary>对岸桥头堡在远景街区网格里的坐标（i 往右、j 往前；玩家所在街区 = 0,0）</summary>
        public static Vector2Int FarHeadBlock() { var hb = HeadBlock ?? new Vector2Int(3, 5); return new Vector2Int(-(VrLevels.FarBlocks + 1), hb.y - 4); }

        public class Cable { public Transform t; public MeshRenderer r; public Vector3 top, foot; public int side, span, k; public bool lit, broken; }
        public readonly List<Cable> cables = new();
        class Car { public Transform t; public float L, v; public int dir; }
        float bridgeHaltT;
        /// <summary>断索的一半：绕锚点甩（角弹簧 + 阻尼）、长度回弹缩短；frozen = 已经跟着桥面掉下去，不再模拟</summary>
        class Half { public Transform t; public Vector3 anchor, dir, w, target; public float len, lenT, flash, age; public bool frozen; public int seg = -1; }
        readonly List<Half> halves = new();
        /// <summary>桥面分段（按 L）：近端 / 塔区 / 主跨前半 / 主跨后半 / 对岸端。主跨两半各挂在自己的铰点（pivot）下，塌的时候绕铰点翻下去</summary>
        class Seg { public float a, b; public Transform pivot, holder; public Vector3 axis, tip; public float ang, angV, sinkV; public bool loose, tipSplash, gone; public readonly List<MeshRenderer> leds = new(); }
        Seg[] segs; int cur;
        public const int MainBreak = 8;   // 主跨（22 根）断几根就塌
        int cstate; float ct, snapT;
        readonly List<Traffic> boats = new(); readonly Dictionary<Traffic.Car, (float cruise, float accel)> boatHeld = new(); bool hornDone;
        GameView view; Material cableFlash;
        public bool Collapsed => cstate >= 3;
        public int State => cstate;   // 0 完好 / 1 预警 / 2 下沉 / 3 翻落 / 4 沉完（巡检脚本读）
        readonly List<Car> cars = new();
        public Transform root;
        Vector3 C, F, Lv; float waterY, fwd0;
        Material palMat, cableOn, cableOff, ledOn, ledOff;
        public float speed = 0.11f;
        public int Cables => cables.Count;

        // ───── 坐标 ─────
        /// <summary>桥面顶中线上一点（L：往左的距离；x：沿 F 的横向偏移；y：离桥面顶）</summary>
        public Vector3 P(float L, float x = 0, float y = 0) => C + F * (fwd0 + x) + Lv * L + Vector3.up * (waterY - C.y + H(L) + y);
        /// <summary>世界坐标 → 桥坐标 (L 往左距离, x 横向偏离桥轴, y 离桥面顶)：巡检 / 打击判定用</summary>
        public Vector3 Local(Vector3 w) { float L = Vector3.Dot(w - C, Lv); return new Vector3(L, Vector3.Dot(w - C, F) - fwd0, w.y - (waterY + H(L))); }
        public float NearHeadL => HeadNearL;
        Vector3 Tan(float L) => (P(L + 0.01f) - P(L - 0.01f)).normalized;

        public static VrBridge Build(CityBuilder builder, GameView view, bool lit)
        {
            var hb = HeadBlock; if (hb == null || view == null) return null;
            var go = new GameObject("VrBridge"); go.transform.SetParent(builder.root, true); var b = go.AddComponent<VrBridge>(); b.root = go.transform;   // 挂在城市根下：换关时跟着城一起清掉
            b.view = view; b.signMat = builder.SignMaterial("neonbay");
            var srcHead = builder.ModuleMat(Monster.Style.Office);
            if (srcHead)
            {
                // 12-18 去发白素模感：克隆桥头堡专属材质并压深岩灰蓝调，凸显建筑窗格与夜景层次
                b.headMat = new Material(srcHead) { name = "bridge_head_mat" };
                b.headMat.SetColor("_BaseColor", new Color(0.56f, 0.60f, 0.68f, 1f));
            }
            foreach (var tr in builder.root.GetComponentsInChildren<Traffic>(true)) if (tr.name == "Boats") b.boats.Add(tr);
            var z = view.game.city.zones[0];
            b.C = z.Center; b.F = VrLevels.Front; b.Lv = -VrLevels.Right;
            b.waterY = b.C.y + 0.0028f * VrLevels.K;   // 和 CityStreets.Waterline 一致（城区比例 × VR 放大）
            b.fwd0 = (hb.Value.y - 4) * 3 * CityConst.Cell * VrLevels.K;
            b.BuildAll(lit);
            SceneryBreak.SetupBridge(b, view, builder);   // 12-17 桥头堡 / 桥塔可拆
            return b;
        }

        // ───── 静态件合并：同材质的零件攒到一起，最后每种材质一个网格 ─────
        readonly Dictionary<(int, Material), List<CombineInstance>> parts = new();
        void Add(Mesh m, Matrix4x4 mx, Material mat)
        {
            if (!parts.TryGetValue((cur, mat), out var l)) parts[(cur, mat)] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = m, transform = mx });
        }
        int SegOf(float L) { for (int i = 0; i < segs.Length; i++) if (L < segs[i].b) return i; return segs.Length - 1; }
        /// <summary>方块：底面中心在 pos，size = (沿桥, 高, 横向)，按桥轴摆（可再给一个额外旋转）</summary>
        void Box(Vector3 pos, Vector3 size, Material mat, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.LookRotation(F, Vector3.up);   // 本地 z = 横向（F），x = 往右（-Lv）
            Add(CityMeshes.Box(), Matrix4x4.TRS(pos, q, new Vector3(size.x, size.y, size.z)), mat);
        }
        void Flush()
        {
            foreach (var kv in parts)
            {
                var (si, mat) = kv.Key; var sg = segs[si];
                var m = new Mesh { name = "bridge_" + mat.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(kv.Value.ToArray(), true, true); m.RecalculateBounds();
                var g = new GameObject("Bridge_" + mat.name); g.transform.SetParent(sg.holder, false);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
                if (mat == ledOff || mat == ledOn) { sg.leds.Add(r); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            }
            parts.Clear();
        }

        static Material Toon(string hex, float outline = 0.0016f)
        {
            var m = new Material(CityMaterials.Toon) { name = "bridge_" + hex.TrimStart('#') };
            m.SetColor("_BaseColor", CityMaterials.Hex(hex)); m.SetFloat("_OutlineWidth", outline);
            return m;
        }

        /// <summary>Blender 模型（真实米）读进来按 S 缩放，色板格 0 换成 body 格</summary>
        static Mesh Model(string n, int body)
        {
            var go = Resources.Load<GameObject>($"Modules/harbor/{n}");
            var src = go ? go.GetComponentInChildren<MeshFilter>().sharedMesh : null;
            if (!src) return null;
            var m = Object.Instantiate(src); m.name = n;
            var v = m.vertices; var uv = m.uv;
            for (int i = 0; i < v.Length; i++) { v[i] *= S; if (uv[i].x < 1f / 16f) uv[i].x = (body + 0.5f) / 16f; }
            m.vertices = v; m.uv = uv; CityMeshes.BakeSmoothNormals(m); m.RecalculateBounds();
            return m;
        }

        void BuildAll(bool lit)
        {
            var (pal, emi) = CityBuilder.CarPalette();
            palMat = new Material(CityMaterials.Toon) { name = "bridge_pal" };
            palMat.SetTexture("_BaseMap", pal); palMat.SetTexture("_EmissionMap", emi);
            palMat.SetColor("_EmissionColor", new Color(2.4f, 2.4f, 2.4f)); palMat.SetFloat("_NightGlow", 1); palMat.SetFloat("_OutlineWidth", 0.0016f);
            var asphalt = Toon("#2c2b33", 0.0012f); var conc = Toon("#8f97a3"); var concD = Toon("#5d6470"); var barrier = Toon("#b5bcc6", 0.0012f);
            var steel = Toon("#9aa3ad", 0.001f);
            var yellow = CityMaterials.Glow("#ffcf4a", 0.9f); var white = CityMaterials.Glow("#e9edf2", 0.7f);
            ledOn = new Material(CityMaterials.Glow("#3ef0ff", 2.2f)) { name = "bridge_led_on" };
            ledOff = new Material(CityMaterials.Glow("#0d2a33", 0.4f)) { name = "bridge_led_off" };
            cableOn = new Material(CityMaterials.Glow("#3ef0ff", 1.8f)) { name = "bridge_cable_on" };
            cableOff = new Material(CityMaterials.Glow("#1b3c47", 0.5f)) { name = "bridge_cable_off" };
            var lampHead = CityMaterials.Glow("#fff1c8", 2.0f);

            float La = HeadNearL, Lb = HeadFarL;
            cableFlash = CityMaterials.Glow("#f4feff", 3.2f);
            // 分段：铰点在箱梁底（主跨前半铰在塔区那头、后半铰在对岸墩那头）
            float[] cut = { La, 2.25f, 2.55f, 3.42f, VrLevels.FarShore - 0.12f, Lb };
            segs = new Seg[5];
            for (int i = 0; i < 5; i++)
            {
                var sg = segs[i] = new Seg { a = cut[i], b = cut[i + 1] };
                float hl = i == 3 ? sg.b : sg.a;
                var hinge = P(hl, 0, -Depth);
                sg.pivot = new GameObject("BridgeSeg" + i).transform; sg.pivot.SetParent(root, false); sg.pivot.SetPositionAndRotation(hinge, Quaternion.identity);
                sg.holder = new GameObject("Holder").transform; sg.holder.SetParent(sg.pivot, false); sg.holder.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (i == 2 || i == 3)
                {   // 翻下去的转轴：让自由端往下走
                    var free = (i == 2 ? Lv : -Lv); var ax = Vector3.Cross(free, Vector3.down).normalized;
                    if (Vector3.Dot(Quaternion.AngleAxis(5, ax) * free, Vector3.down) < 0) ax = -ax;
                    sg.axis = ax; sg.tip = P(i == 2 ? sg.b : sg.a, 0, -Depth);
                }
            }
            // ── 桥面：沿桥轴扫掠横截面（护栏 + 外挑翼缘 + 斜腹板 + 底板 + 沥青面 + 车道线 + 翼缘外侧的青色灯带），每段单独扫（段与段之间是伸缩缝）
            for (cur = 0; cur < 5; cur++) {
            float s0 = segs[cur].a, s1 = segs[cur].b;
            var secs = new List<float>(); for (float L = s0; L < s1 - 0.005f; L += 0.04f) secs.Add(L); secs.Add(s1 - (cur < 4 ? 0.0015f : 0));
            // 横截面折线（x 横向、y 离桥面顶）：从右侧护栏内侧开始绕一圈回到左侧护栏内侧
            var loop = new (float x, float y, int mat)[]
            {
                (0.118f, 0f, 0), (0.118f, 0.012f, 0), (0.13f, 0.012f, 0), (0.13f, -0.006f, 1), (0.105f, -0.006f, 1), (0.08f, -Depth, 1),
                (-0.08f, -Depth, 1), (-0.105f, -0.006f, 1), (-0.13f, -0.006f, 1), (-0.13f, 0.012f, 0), (-0.118f, 0.012f, 0), (-0.118f, 0f, 0),
            };
            Sweep(secs, loop, new[] { barrier, concD });
            Sweep(secs, new[] { (-0.118f, 0f, 0), (0.118f, 0f, 0) }, new[] { asphalt }, open: true);   // 沥青面
            Sweep(secs, new[] { (-0.0028f, 0.0004f, 0), (-0.0008f, 0.0004f, 0) }, new[] { yellow }, open: true);   // 中央双黄线
            Sweep(secs, new[] { (0.0008f, 0.0004f, 0), (0.0028f, 0.0004f, 0) }, new[] { yellow }, open: true);
            Sweep(secs, new[] { (0.1f, 0.0004f, 0), (0.104f, 0.0004f, 0) }, new[] { white }, open: true);         // 车行道边线
            Sweep(secs, new[] { (-0.104f, 0.0004f, 0), (-0.1f, 0.0004f, 0) }, new[] { white }, open: true);
            // 青色灯带：翼缘外侧面往外 0.8mm，一条 3mm 高
            var ledMat = lit ? ledOn : ledOff;
            Sweep(secs, new[] { (0.1308f, -0.0012f, 0), (0.1308f, -0.0045f, 0) }, new[] { ledMat }, open: true);   // 往下走 = 法线朝外
            Sweep(secs, new[] { (-0.1308f, -0.0045f, 0), (-0.1308f, -0.0012f, 0) }, new[] { ledMat }, open: true);
            }
            cur = 0;

            // ── 12-20 跨海大桥 3 座辅助桥墩拆成独立物体（BridgePier_0/1/2），接入 VrBreakable 受击出裂纹且桥塌联动落水沉没 ──
            float[] pierLs = { 1.15f, 1.8f, VrLevels.FarShore - 0.12f };
            for (int pi = 0; pi < pierLs.Length; pi++)
            {
                float L = pierLs[pi];
                float top = waterY + H(L) - Depth;   // 箱梁底
                var bp = C + F * fwd0 + Lv * L; bp.y = waterY - 0.02f;
                var pierGo = new GameObject("BridgePier_" + pi); pierGo.transform.SetParent(transform, true);
                pierGo.transform.position = bp;
                void AddPierPart(Mesh mesh, Material mat, Vector3 wp, Vector3 sc, string pn)
                {
                    var pg = new GameObject(pn); pg.transform.SetParent(pierGo.transform, true);
                    pg.transform.SetPositionAndRotation(wp, Quaternion.LookRotation(Lv, Vector3.up));
                    pg.transform.localScale = sc;
                    pg.AddComponent<MeshFilter>().sharedMesh = mesh;
                    pg.AddComponent<MeshRenderer>().sharedMaterial = mat;
                }
                AddPierPart(CityMeshes.Box(), concD, bp, new Vector3(0.07f, 0.03f, 0.26f), "Foot");
                foreach (var sx in new[] { -1f, 1f })
                {
                    var cp = bp + F * (sx * 0.075f); cp.y = waterY + 0.01f;
                    AddPierPart(CityMeshes.Cylinder(10), conc, cp, new Vector3(0.024f, Mathf.Max(0.02f, top - 0.012f - cp.y), 0.024f), "Col");
                    var bb = bp + F * (sx * 0.075f); bb.y = top - 0.0022f;
                    AddPierPart(CityMeshes.Box(), steel, bb, new Vector3(0.014f, 0.0024f, 0.014f), "Bearing");
                }
                var cap = bp; cap.y = top - 0.012f;
                AddPierPart(CityMeshes.Box(), conc, cap, new Vector3(0.04f, 0.0098f, 0.24f), "Cap");
            }

            // ── 桥塔 + 两头桥头堡（Blender 模型）
            var py = Model("bridge_pylon", 6);
            if (py) Place(py, C + F * fwd0 + Lv * PylonL + Vector3.up * (waterY - C.y), Lv, "BridgePylon");
            // 12-15 用户：所有楼都要和城里的楼同一种风格 → 桥头门楼按城里 office 楼的图集做 UV（Tools/blender_part.py 图集模式），用同一份模块楼材质
            var hd = headMat ? AtlasModel("bridge_head") : Model("bridge_head", 6);
            if (hd)
            {
                var nearPos = C + F * fwd0 + Lv * La + Vector3.up * (waterY - C.y + H0 - 8f * S);
                var farPos = C + F * fwd0 + Lv * Lb + Vector3.up * (waterY - C.y + H0 - 8f * S);
                var nearGo = Place(hd, nearPos, Lv, "BridgeHeadNear", headMat);
                var farGo = Place(hd, farPos, -Lv, "BridgeHeadFar", headMat);
                HeadSign(nearGo); HeadSign(farGo);
                // 12-20 桥头堡屋顶机电间、女儿墙压顶与红色航空警示灯挂到桥头堡本体下，桥头堡拆毁时同步随楼爆裂解体，不再浮空跟着桥面翻
                var beacon = CityMaterials.Glow("#ff3838", 2.3f);
                void AddRoofBox(Transform parent, Vector3 wp, Vector3 sz, Material mat, string n)
                {
                    var rg = new GameObject(n); rg.transform.SetParent(parent, true);
                    rg.transform.SetPositionAndRotation(wp, Quaternion.LookRotation(F, Vector3.up));
                    rg.transform.localScale = sz;
                    rg.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Box();
                    rg.AddComponent<MeshRenderer>().sharedMaterial = mat;
                }
                foreach (var (posH, hGo) in new[] { (nearPos, nearGo), (farPos, farGo) })
                {
                    if (!hGo) continue;
                    float ry = posH.y + 15.8f * S;
                    var rp = new Vector3(posH.x, ry, posH.z);
                    AddRoofBox(hGo.transform, rp - Lv * (1.2f * S), new Vector3(0.085f, 0.024f, 0.105f), concD, "RoofRoom");
                    AddRoofBox(hGo.transform, rp - Lv * (1.2f * S) + Vector3.up * 0.024f, new Vector3(0.090f, 0.004f, 0.110f), steel, "RoofCap");
                    AddRoofBox(hGo.transform, rp + F * 0.075f - Lv * (2.6f * S), new Vector3(0.032f, 0.016f, 0.032f), steel, "RoofAC1");
                    AddRoofBox(hGo.transform, rp - F * 0.075f - Lv * (2.6f * S), new Vector3(0.032f, 0.016f, 0.032f), steel, "RoofAC2");
                    AddRoofBox(hGo.transform, rp - Lv * (1.2f * S) + Vector3.up * 0.028f, new Vector3(0.004f, 0.042f, 0.004f), steel, "RoofMast");
                    AddRoofBox(hGo.transform, rp - Lv * (1.2f * S) + Vector3.up * 0.070f, new Vector3(0.008f, 0.008f, 0.008f), beacon, "RoofBeacon");
                }
            }

            // ── 路灯：两侧护栏内，每 0.32 米一盏（错开），灯臂伸向车道
            int li = 0;
            for (float L = 0.95f; L < VrLevels.FarShore - 0.05f; L += 0.16f, li++)
            {
                cur = SegOf(L);
                float sx = li % 2 == 0 ? 1 : -1; var b = P(L, sx * 0.112f);
                Box(b, new Vector3(0.0026f, 0.07f, 0.0026f), steel, Quaternion.LookRotation(F, Vector3.up));
                var arm = P(L, sx * 0.104f, 0.068f); Box(arm, new Vector3(0.0022f, 0.0022f, 0.018f), steel);
                Box(P(L, sx * 0.097f, 0.0655f), new Vector3(0.006f, 0.0025f, 0.008f), lampHead);
            }

            // ── 拉索
            var pylonBase = C + F * fwd0 + Lv * PylonL + Vector3.up * (waterY - C.y);
            for (int span = 0; span < 2; span++)
                for (int k = 0; k < 11; k++)
                    for (int side = 0; side < 2; side++)
                    {
                        float sx = side == 0 ? 1 : -1, sy = span == 0 ? -1 : 1;
                        float zr = 78f + 2f * k, half = 3.6f + (2.7f - 3.6f) * (zr - 66.8f) / (100f - 66.8f);
                        var top = pylonBase + F * (sx * (half + 0.45f) * S) + Lv * (sy * 1.2f * S) + Vector3.up * (zr * S);
                        float Lf = span == 0 ? PylonL - (0.22f + k * 0.115f) : PylonL + 0.22f + k * 0.17f;
                        var foot = P(Lf, sx * 0.124f, 0.012f);
                        cur = SegOf(Lf);
                        Box(foot + Vector3.down * 0.0015f, new Vector3(0.012f, 0.004f, 0.01f), steel);   // 锚头护罩（坐在护栏顶上）
                        var c = new Cable { side = side, span = span, k = k, top = top, foot = foot };
                        var g = new GameObject("BridgeCable"); g.transform.SetParent(root, false);
                        var d = top - foot;
                        g.transform.SetPositionAndRotation(foot, Quaternion.FromToRotation(Vector3.up, d));
                        g.transform.localScale = new Vector3(0.0042f, d.magnitude, 0.0042f);
                        g.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Cylinder(6);
                        c.r = g.AddComponent<MeshRenderer>(); c.r.sharedMaterial = lit ? cableOn : cableOff; c.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        c.t = g.transform; c.lit = lit;
                        cables.Add(c);
                    }
            cur = 0;
            Flush();

            // ── 桥上车流：两条车道（往对岸走右侧 = +F 一侧），从桥头堡门洞里的坡道上来、开进对岸门洞再沿坡道下去（不凭空出现 / 消失）
            var rng = new System.Random(2202);
            var carMat = new Material(CityMaterials.Toon) { name = "bridge_cars" };
            carMat.SetTexture("_BaseMap", pal); carMat.SetTexture("_EmissionMap", emi);
            carMat.SetColor("_EmissionColor", new Color(2.4f, 2.4f, 2.4f)); carMat.SetFloat("_NightGlow", 1); carMat.SetFloat("_OutlineWidth", 0.0012f);
            string[] kinds = { "sedan", "taxi", "suv", "van", "sedan", "sports", "pickup" };
            foreach (int dir in new[] { 1, -1 })
            {
                // 一圈（CarL0 → CarL1，两头都藏在门洞里的坡道下）按车数均分再加点抖动：开到尽头跳回起点时接缝处的车距也够（以前随机摆，接缝处会叠车）
                float ring = CarL1 - CarL0; int n = 7 + rng.Next(0, 3); float pitch = ring / n, off = (float)rng.NextDouble() * pitch;
                for (int q = 0; q < n; q++)
                {
                    string kind = kinds[rng.Next(kinds.Length)];
                    var m = CityBuilder.BakeCarMesh(kind, rng.Next(0, 9), false, VrLevels.K);
                    if (!m) break;
                    var g = new GameObject("BridgeCar"); g.transform.SetParent(root, false);
                    g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = carMat;
                    float L = CarL0 + Mathf.Repeat(off + q * pitch + ((float)rng.NextDouble() - 0.5f) * pitch * 0.3f, ring);
                    var car = new Car { t = g.transform, L = L, dir = dir, v = speed }; cars.Add(car); PoseCar(car);
                }
            }
        }

        const float CarL0 = 0.5f;
        float CarL1 => HeadFarL + 0.1f;
        void PoseCar(Car c)
        {
            float x = c.dir > 0 ? 0.05f : -0.05f;
            // 门洞里的坡道：离开 / 进入桥头堡门洞 8cm 内往下沉到洞内路面以下（被楼板挡住）
            float portalN = HeadNearL + 0.12f, portalF = HeadFarL - 0.12f;
            float Sink(float L) => Mathf.Clamp01((portalN - L) / 0.08f) * 0.045f + Mathf.Clamp01((L - portalF) / 0.08f) * 0.045f;
            Vector3 At(float L) => P(L, x) + Vector3.down * Sink(L);
            var p = At(c.L);
            var t = (At(c.L + c.dir * 0.01f) - At(c.L - c.dir * 0.01f)).normalized;
            c.t.SetPositionAndRotation(p, Quaternion.LookRotation(t, Vector3.up));   // 车头顺着坡道 / 桥面纵坡
        }

        // ───── 打击：扔出去的东西擦到拉索 ─────
        /// <summary>p / v：飞行物位置和速度，r：飞行物半径。这一帧扫过的线段离哪根没断的索够近就绷断它（每次最多两根）。返回断了几根</summary>
        public int HitPoint(Vector3 p, Vector3 v, float r)
        {
            if (cstate >= 3) return 0;
            var p0 = p - v * Mathf.Max(Time.deltaTime, 0.011f);   // 这一帧的起点：快的东西一帧能飞 4cm，只看终点会穿过去
            int n = 0;
            foreach (var c in cables)
            {
                if (c.broken) continue;
                var (d, at) = SegDist(p0, p, c.foot, c.top);
                if (d < r + 0.006f) { Snap(c, at, true); if (++n >= 2) break; }
            }
            return n;
        }

        /// <summary>12-20 全桥结构物理联动：近岸桥头堡/近岸桥墩毁→segs[0]塌；桥塔毁→segs[1]及塔上断索全坠海；对岸桥头堡/对岸桥墩毁→segs[4]塌；彻底杜绝任何悬空断桥/断索/汽车</summary>
        bool headNearBroken, pylonSegFall, farSegFall;
        class DropCar { public Transform t; public Vector3 vel, spin; public bool splashed; }
        readonly List<DropCar> dropCars = new();

        void ReleaseCarsInRange(float a, float b)
        {
            for (int i = cars.Count - 1; i >= 0; i--)
            {
                var c = cars[i];
                if (c.L < a || c.L > b) continue;
                if (c.t)
                {
                    c.t.SetParent(transform, true);
                    dropCars.Add(new DropCar { t = c.t, vel = Lv * (c.dir * 0.12f) + Vector3.up * 0.05f, spin = new Vector3(Random.Range(-4f, 4f), Random.Range(-2f, 2f), Random.Range(-5f, 5f)) });
                }
                cars.RemoveAt(i);
            }
        }

        void CollapseSeg(int idx, Vector3 freeDir)
        {
            if (segs == null || idx < 0 || idx >= segs.Length) return;
            var sg = segs[idx];
            if (sg == null || sg.gone || sg.angV > 0f) return;
            var ax = Vector3.Cross(freeDir, Vector3.down).normalized;
            if (ax.sqrMagnitude < 1e-4f) ax = F;
            if (Vector3.Dot(Quaternion.AngleAxis(5, ax) * freeDir, Vector3.down) < 0) ax = -ax;
            sg.axis = ax;
            sg.tip = P(idx == 3 || idx == 4 ? sg.a : sg.b, 0, -Depth);
            sg.angV = 24f;
            // 12-20 同步绷断锚点落在本桥段上的所有斜拉索（如 segs[0] 边跨塌陷时彻底断开边跨拉索，绝不悬空斜插水面）
            foreach (var cb in cables)
            {
                if (cb.broken) continue;
                float Lf = Vector3.Dot(cb.foot - C, Lv);
                if (SegOf(Lf) == idx) Snap(cb, Vector3.Lerp(cb.foot, cb.top, 0.35f), false);
            }
            foreach (var h in halves)
            {
                if (!h.t) continue;
                bool match = h.seg == idx || (idx == 1 && h.seg == -1);
                if (match && !h.frozen) { h.frozen = true; h.t.SetParent(sg.holder, true); }
            }
            ReleaseCarsInRange(sg.a - 0.10f, sg.b + 0.10f);
        }

        public void HeadNearDown()
        {
            if (headNearBroken) return;
            headNearBroken = true;
            CollapseSeg(0, Lv);
            // 联动摧毁边跨两座水域辅助桥墩入水
            var br = GetComponentInChildren<VrBreakable>();
            if (br)
            {
                for (int pi = 0; pi < 2; pi++)
                {
                    var pier = transform.Find("BridgePier_" + pi);
                    if (pier) br.HitArea(pier.position + Vector3.up * 0.06f, 0.14f, 10, 0);
                }
            }
        }

        /// <summary>12-20 对岸桥头堡或对岸水域桥墩被毁：segs[4] 失去支撑翻折入海并释放其上车辆</summary>
        public void FarDown()
        {
            if (farSegFall) return;
            farSegFall = true;
            CollapseSeg(4, -Lv);
            var br = GetComponentInChildren<VrBreakable>();
            if (br)
            {
                var pier2 = transform.Find("BridgePier_2");
                if (pier2) br.HitArea(pier2.position + Vector3.up * 0.06f, 0.14f, 10, 0);
            }
        }

        /// <summary>12-20 桥塔被打倒（SceneryBreak）：主跨/边跨拉索立即连环绷断，且塔区桥面 segs[1] 失去塔体支撑立刻翻折坠海，绝不留悬空桥段与悬空钢索</summary>
        public void PylonDown()
        {
            if (!pylonSegFall)
            {
                pylonSegFall = true;
                CollapseSeg(1, Lv);
            }
            if (cstate >= 3) return;
            float d = 0;
            foreach (int span in new[] { 1, 0 })   // 先崩主跨（够数就塌桥），再崩边跨（塔没了，边跨的索也没处挂）
                foreach (var cb in cables) if (!cb.broken && cb.span == span) { var c2 = cb; d += 0.03f; StartCoroutine(SnapLater(c2, d)); }
        }
        System.Collections.IEnumerator SnapLater(Cable c, float t) { yield return new WaitForSeconds(t); if (!c.broken) Snap(c, Vector3.Lerp(c.foot, c.top, 0.7f), false); }
        public float WaterY => waterY;
        public string DebugState { get { int n = 0, br = 0; foreach (var c in cables) { n++; if (c.broken) br++; } return $"cables {n} broken {br} cstate {cstate}"; } }

        /// <summary>12-17 范围伤害（楼倒下来砸到 / 震地 / 爆炸）：c 周围 r 内的拉索崩断（每次最多 3 根）</summary>
        public int HitArea(Vector3 c, float r)
        {
            if (cstate >= 3) return 0;
            int n = 0;
            foreach (var cb in cables)
            {
                if (cb.broken) continue;
                var (d, at) = SegDist(c, c, cb.foot, cb.top);
                if (d < r) { Snap(cb, at, true); if (++n >= 3) break; }
            }
            return n;
        }
        /// <summary>12-17 大招光束扫到拉索：扫到的全断（一次最多 4 根）</summary>
        public bool HitBeam(Vector3 a, Vector3 b)
        {
            if (cstate >= 3) return false;
            int n = 0;
            foreach (var cb in cables)
            {
                if (cb.broken) continue;
                var (d, at) = SegDist(a, b, cb.foot, cb.top);
                if (d < 0.02f) { Snap(cb, at, true); if (++n >= 4) break; }
            }
            return n > 0;
        }

        /// <summary>两条线段的最近距离，返回（距离, 第二条线段上的最近点）</summary>
        static (float, Vector3) SegDist(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            Vector3 u = a1 - a0, w = b1 - b0, r = a0 - b0;
            float a = Vector3.Dot(u, u), e = Vector3.Dot(w, w), f = Vector3.Dot(w, r), s, t;
            if (a < 1e-8f) { s = 0; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(u, r), b = Vector3.Dot(u, w), den = a * e - b * b;
                s = den > 1e-9f ? Mathf.Clamp01((b * f - c * e) / den) : 0;
                t = (b * s + f) / e;
                if (t < 0) { t = 0; s = Mathf.Clamp01(-c / a); } else if (t > 1) { t = 1; s = Mathf.Clamp01((b - c) / a); }
            }
            var pb = b0 + w * t; return (Vector3.Distance(a0 + u * s, pb), pb);
        }

        /// <summary>绷断一根索：原索藏掉，从断点拆成上下两半各自回弹。big = 被打断的（火花大、加怒气）；塌桥连锁崩断的 big=false</summary>
        void Snap(Cable c, Vector3 at, bool big)
        {
            c.broken = true; c.r.enabled = false;
            var d = c.top - c.foot; float len = d.magnitude, s = Mathf.Clamp(Vector3.Dot(at - c.foot, d) / (len * len), 0.08f, 0.92f);
            Vector3 sx = F * (c.side == 0 ? 1 : -1), sy = Lv * (c.span == 0 ? -1 : 1);
            // 上半截：若桥塔仍完好则挂在塔锚块晃动；桥塔已倒则不再空中凭空留断索
            if (!pylonSegFall)
            {
                var up = MakeHalf(c.top, -d / len, len * (1 - s));
                up.target = (Vector3.down + sx * 0.4f + sy * 0.3f).normalized; up.lenT = Mathf.Min(up.len * 0.3f, 0.3f);
                up.w = Vector3.Cross(up.dir, up.target).normalized * 260f;   // 断那一下往外抽（度/秒）
            }
            // 下半截：若所在桥段尚未沉海才生成，否则直接入水不悬空
            float Lf = Vector3.Dot(c.foot - C, Lv);
            int si = SegOf(Lf);
            if (segs == null || !segs[si].gone)
            {
                var lo = MakeHalf(c.foot, d / len, len * s);
                lo.target = (Vector3.down * 0.8f + sx).normalized; lo.lenT = Mathf.Min(lo.len * 0.3f, H(Lf) * 0.55f, 0.12f);
                lo.w = Vector3.Cross(lo.dir, lo.target).normalized * 320f; lo.seg = si;
                if (segs != null && segs[si].angV > 0f) { lo.frozen = true; lo.t.SetParent(segs[si].holder, true); }
            }
            if (view)
            {
                view.Sparks(at, big ? 12 : 5, new Color(0.75f, 0.98f, 1f), big ? 0.3f : 0.18f);
                if (big) { view.Shake(0.15f); view.game.AddRage(Cfg.RageMax * 0.03f); }
            }
            MonsterAudio.Play("sfx_twang", at, big ? 0.9f : 0.5f, Random.Range(0.92f, 1.12f));
        }

        Half MakeHalf(Vector3 anchor, Vector3 dir, float len)
        {
            var g = new GameObject("BridgeCableHalf"); g.transform.SetParent(root, false);
            g.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Cylinder(6);
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = cableFlash; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var h = new Half { t = g.transform, anchor = anchor, dir = dir, len = len, flash = 0.15f };
            halves.Add(h); PoseHalf(h); return h;
        }
        void PoseHalf(Half h)
        {
            h.t.SetPositionAndRotation(h.anchor, Quaternion.FromToRotation(Vector3.up, h.dir));
            h.t.localScale = new Vector3(0.0042f, h.len, 0.0042f);
        }
        void UpdateHalves(float dt)
        {
            for (int hi = halves.Count - 1; hi >= 0; hi--)
            {
                var h = halves[hi];
                if (!h.t) { halves.RemoveAt(hi); continue; }
                // 12-20 所属桥段或桥塔已沉海：立即清理残索，绝不允许一根钢索浮在半空
                bool parentGone = (h.seg >= 0 && segs != null && segs[h.seg].gone) || (h.seg == -1 && pylonSegFall && segs != null && segs[1].gone);
                if (parentGone) { Destroy(h.t.gameObject); halves.RemoveAt(hi); continue; }
                if (h.frozen) continue;
                if (h.flash > 0 && (h.flash -= dt) <= 0) h.t.GetComponent<MeshRenderer>().sharedMaterial = cableOff;   // 闪白 → 熄灭（断了就没电）
                h.age += dt;
                if (h.age < 1.5f && view && Random.value < dt * 7f) view.Sparks(h.anchor + h.dir * h.len, 2, new Color(0.75f, 0.98f, 1f), 0.08f);   // 断口还在漏电：间歇冒几颗火星，看得出这根断了
                // 角弹簧：朝目标方向拉 + 阻尼，过冲几下停住（钢索甩两下才垂稳）
                var torque = Vector3.Cross(h.dir, h.target) * (60f * Mathf.Rad2Deg) - h.w * 4f;
                h.w += torque * dt;
                float wm = h.w.magnitude; if (wm > 1e-3f) h.dir = (Quaternion.AngleAxis(wm * dt, h.w / wm) * h.dir).normalized;
                h.len += (h.lenT - h.len) * (1 - Mathf.Exp(-9f * dt));   // 回弹缩短
                PoseHalf(h);
            }
        }

        // ───── 塌桥：0 完好 → 1 预警 → 2 下沉连锁崩索 → 3 断开翻落 → 4 沉完 ─────
        void UpdateCollapse(float dt)
        {
            if (cstate == 0)
            {
                int n = 0; foreach (var c in cables) if (c.span == 1 && c.broken) n++;
                if (n < MainBreak) return;
                cstate = 1; ct = 0;
                MonsterAudio.Play("sfx_creak", P(3.4f), 1f, 0.6f);
                MonsterAudio.Play("sfx_skid", P(3.0f), 0.6f, 1f);
                view?.Shake(0.3f);
            }
            ct += dt;
            bool clear = cstate <= 3 && ClearBoats();   // 预警到翻落全程：桥下的船冲出去、新来的停在桥外
            if (cstate == 1)
            {   // 预警：灯带和剩下的主跨索乱闪、主跨轻颤，越来越厉害
                float k = Mathf.Clamp01(ct / 1.6f);
                bool on = Random.value > 0.25f + 0.5f * k;
                for (int i = 2; i <= 3; i++) { foreach (var r in segs[i].leds) r.sharedMaterial = on ? ledOn : ledOff; segs[i].ang = Mathf.Sin(ct * 47f + i) * 0.25f * k; }
                foreach (var c in cables) if (c.span == 1 && !c.broken && c.lit) c.r.sharedMaterial = Random.value > 0.3f + 0.4f * k ? cableOn : cableOff;
                if (ct > 0.8f && ct - dt <= 0.8f) MonsterAudio.Play("sfx_creak", P(2.9f), 0.9f, 0.5f);
                if (ct >= 1.6f && (clear || ct >= 6f)) { cstate = 2; ct = 0; snapT = 0; MonsterAudio.Play("sfx_collapse", P(3.4f), 1f, 0.8f); view?.Shake(0.45f); foreach (int i in new[] { 2, 3 }) foreach (var r in segs[i].leds) r.sharedMaterial = ledOff; }
            }
            else if (cstate == 2)
            {   // 剩下的主跨索一根接一根崩（从跨中往塔），桥面从中间往下沉到 3°
                if ((snapT -= dt) <= 0)
                {
                    snapT = 0.07f; Cable pick = null;
                    foreach (var c in cables) if (c.span == 1 && !c.broken && (pick == null || c.k > pick.k)) pick = c;
                    if (pick != null) Snap(pick, Vector3.Lerp(pick.foot, pick.top, Random.Range(0.3f, 0.7f)), false);
                }
                float k = Mathf.SmoothStep(0, 1, ct / 1.2f);
                for (int i = 2; i <= 3; i++) segs[i].ang = 3f * k + Mathf.Sin(ct * 40f) * 0.15f;
                if (ct >= 1.2f) BeginFall();
            }
            else if (cstate == 3)
            {
                bool all = true;
                for (int i = 2; i <= 3; i++) { FallSeg(segs[i], dt); all &= segs[i].gone; }
                if (all) { cstate = 4; ReleaseBoats(); }
            }
            for (int i = 2; i <= 3; i++) PoseSeg(segs[i]);
        }

        void BeginFall()
        {
            cstate = 3; ct = 0;
            foreach (var c in cables) if (c.span == 1 && !c.broken) Snap(c, Vector3.Lerp(c.foot, c.top, 0.5f), false);
            float a = segs[2].a, b = segs[3].b;
            // 桥上的车、断索下半截跟着自己那段一起掉
            for (int i = cars.Count - 1; i >= 0; i--)
            {
                var c = cars[i]; if (c.L <= a || c.L >= b) continue;
                c.t.SetParent(segs[c.L < segs[2].b ? 2 : 3].holder, true); cars.RemoveAt(i);
            }
            foreach (var h in halves) if (h.seg == 2 || h.seg == 3) { h.frozen = true; h.t.SetParent(segs[h.seg].holder, true); }
            // 12-20 主跨坍塌时联动震毁水域辅助桥墩入水（绝不留孤立桥墩柱子戳在水面）
            var br = GetComponentInChildren<VrBreakable>();
            if (br)
            {
                for (int pi = 0; pi < 3; pi++)
                {
                    var pier = transform.Find("BridgePier_" + pi);
                    if (pier) br.HitArea(pier.position + Vector3.up * 0.06f, 0.16f, 10, 0);
                }
            }
            MonsterAudio.Play("sfx_tower_down", P(3.4f), 1f, 0.9f);
            if (view)
            {
                view.Shake(0.8f); view.HitStop(0.08f); view.game.AddRage(Cfg.RageMax * 0.3f);
                // 跨中断口和两个铰点：混凝土崩碎的灰 + 钢筋拉断的火花
                foreach (float L in new[] { segs[2].a, segs[2].b, segs[3].b }) { view.AddDust(P(L, 0, -Depth), 0.05f); view.Sparks(P(L, 0, -Depth * 0.5f), 10, new Color(1f, 0.8f, 0.45f), 0.25f); }
            }
        }

        /// <summary>主跨的一半：先绕铰点加速翻（自由端砸水溅一下），翻到 70° 铰点那头也脱开整段掉下去（再溅一下），然后慢慢沉、沉没了藏掉</summary>
        void FallSeg(Seg s, float dt)
        {
            if (s.gone) return;
            if (!s.loose)
            {
                s.angV += (90f + s.ang * 6f) * dt; s.ang += s.angV * dt;
                var tip = s.pivot.position + Quaternion.AngleAxis(s.ang, s.axis) * (s.tip - s.pivot.position);
                if (!s.tipSplash && tip.y < waterY) { s.tipSplash = true; Splash(new Vector3(tip.x, waterY, tip.z), 0.22f); }
                if (s.ang >= 70f) { s.loose = true; s.sinkV = 0.15f; }
            }
            else
            {
                float y0 = s.pivot.position.y;
                s.sinkV = s.pivot.position.y > waterY ? s.sinkV + 1.4f * dt : Mathf.MoveTowards(s.sinkV, 0.04f, 2f * dt);   // 水上自由落体，入水后被水拖慢
                s.pivot.position += Vector3.down * s.sinkV * dt;
                s.ang = Mathf.MoveTowards(s.ang, 84f, 12f * dt);
                if (y0 > waterY && s.pivot.position.y <= waterY) Splash(new Vector3(s.pivot.position.x, waterY, s.pivot.position.z), 0.18f);
                if (s.pivot.position.y < waterY - 0.06f) { s.gone = true; s.pivot.gameObject.SetActive(false); }   // 最高的铰点那头也没进水里了：整段看不见，藏掉
            }
        }
        void Splash(Vector3 p, float size)
        {
            view?.Splash(p, size); view?.Shake(0.35f);
            MonsterAudio.Play("sfx_splash", p, 1f, 0.8f);
        }
        void PoseSeg(Seg s) { if (s.axis != Vector3.zero) s.pivot.rotation = Quaternion.AngleAxis(s.ang, s.axis); }

        // ───── 车流：跟车（前车太近 / 前面是断口就刹），塌桥预警时全体急刹 ─────
        float cableHintT; bool cableHintDone;
        void Update()
        {
            if (segs == null) return;   // 12-15 换场景那一帧还没搭好
            float dt = Time.deltaTime;
            // 12-19 开局环境可供性微提示：开场 2.4~4.5 秒让离玩家最近的 2 根斜拉索闪过亮白电光+细微火花，不用文字也能本能想到打断拉索
            if (!cableHintDone && cstate == 0 && MonsterMR.CityShown)
            {
                cableHintT += dt;
                if (cableHintT > 2.4f && cableHintT < 4.5f)
                {
                    int pulseIdx = (int)((cableHintT - 2.4f) * 3.5f) % 2;
                    int shown = 0;
                    foreach (var cb in cables)
                    {
                        if (cb.broken || cb.span != 1 || cb.k > 1) continue;
                        bool litNow = shown == pulseIdx;
                        cb.r.sharedMaterial = litNow ? cableFlash : (cb.lit ? cableOn : cableOff);
                        if (litNow && view && Random.value < dt * 9f)
                            view.Sparks(Vector3.Lerp(cb.foot, cb.top, Mathf.Repeat(cableHintT * 1.8f, 1f)), 2, new Color(0.55f, 0.96f, 1f), 0.08f);
                        shown++;
                        if (shown >= 2) break;
                    }
                }
                else if (cableHintT >= 4.5f)
                {
                    cableHintDone = true;
                    foreach (var cb in cables) if (!cb.broken && cb.span == 1 && cb.k <= 1) cb.r.sharedMaterial = cb.lit ? cableOn : cableOff;
                }
            }
            UpdateHalves(dt);
            UpdateCollapse(dt);
            // 12-20 跨海大桥各非主跨段（近岸 segs[0]、塔区 segs[1]、对岸 segs[4]）失去桥头堡/桥塔/桥墩支撑时全部重力翻折落海
            if (headNearBroken && segs[0] != null && !segs[0].gone) { FallSeg(segs[0], dt); PoseSeg(segs[0]); }
            if (pylonSegFall && segs[1] != null && !segs[1].gone) { FallSeg(segs[1], dt); PoseSeg(segs[1]); }
            if (farSegFall && segs[4] != null && !segs[4].gone) { FallSeg(segs[4], dt); PoseSeg(segs[4]); }
            for (int di = dropCars.Count - 1; di >= 0; di--)
            {
                var dc = dropCars[di];
                if (!dc.t) { dropCars.RemoveAt(di); continue; }
                dc.vel.y -= 1.8f * dt;
                dc.t.position += dc.vel * dt;
                dc.t.Rotate(dc.spin * dt * Mathf.Rad2Deg, Space.World);
                if (!dc.splashed && dc.t.position.y <= waterY)
                {
                    dc.splashed = true;
                    Splash(new Vector3(dc.t.position.x, waterY, dc.t.position.z), 0.065f);
                }
                if (dc.t.position.y < waterY - 0.15f) { Destroy(dc.t.gameObject); dropCars.RemoveAt(di); }
            }
            float ring = CarL1 - CarL0, gapA = headNearBroken ? segs[0].a : (pylonSegFall ? segs[1].a - 0.06f : segs[2].a - 0.06f), gapB = farSegFall ? segs[4].b : segs[3].b + 0.06f;
            if (Traffic.Halt) bridgeHaltT += dt; else bridgeHaltT = 0;
            for (int ci = cars.Count - 1; ci >= 0; ci--)
            {
                var c = cars[ci];
                int si = SegOf(c.L);
                bool deckLost = (si == 0 && headNearBroken) || (si == 1 && pylonSegFall) || (si == 4 && farSegFall) || ((si == 2 || si == 3) && cstate >= 3) || segs[si].gone || segs[si].angV > 0f;
                if (deckLost)
                {
                    if (c.t)
                    {
                        c.t.SetParent(transform, true);
                        dropCars.Add(new DropCar { t = c.t, vel = Lv * (c.dir * Mathf.Max(0.08f, c.v)) + Vector3.up * 0.04f, spin = new Vector3(Random.Range(-4f, 4f), Random.Range(-2f, 2f), Random.Range(-5f, 5f)) });
                    }
                    cars.RemoveAt(ci);
                    continue;
                }
                float target = speed;
                if (cstate == 1 || cstate == 2 || (Traffic.Halt && bridgeHaltT > 1.8f + (ci % 6) * 0.45f)) target = 0;
                else
                {
                    float ahead = 9;
                    foreach (var o in cars) if (o != c && o.dir == c.dir) { float d = Mathf.Repeat((o.L - c.L) * c.dir, ring); if (d > 1e-4f) ahead = Mathf.Min(ahead, d); }
                    if (cstate >= 3 || pylonSegFall || headNearBroken || farSegFall)
                    {
                        if (c.dir > 0 && c.L < gapA) ahead = Mathf.Min(ahead, gapA - c.L + 0.05f);
                        if (c.dir < 0 && c.L > gapB) ahead = Mathf.Min(ahead, c.L - gapB + 0.05f);
                    }
                    target = speed * Mathf.Clamp01((ahead - 0.1f) / 0.1f);
                }
                c.v = Mathf.MoveTowards(c.v, target, (target < c.v ? 0.35f : 0.12f) * dt);
                c.L += c.dir * c.v * dt;
                if (c.dir > 0 && c.L > CarL1) c.L -= ring;   // 减一整圈（保持车距），不是直接放回起点
                if (c.dir < 0 && c.L < CarL0) c.L += ring;
                PoseCar(c);
            }
        }

        // ───── 船：塌桥前清空桥下 ─────
        /// <summary>每帧（预警阶段）：压在桥面投影带里的船 + 它前面 2 米内的船全速冲出去；还没进来的停在带外。返回桥下是否已经清空</summary>
        bool ClearBoats()
        {
            const float Band = HalfW + 0.03f;   // 桥面投影带半宽（加一点余量）
            float La = segs[2].a - 0.15f, Lb = segs[3].b + 0.15f; bool clear = true;
            var axis0 = C + F * fwd0;
            foreach (var tr in boats)
            {
                if (!tr) continue;
                foreach (var lane in tr.lanes)
                {
                    float fleeFrom = float.MaxValue;
                    foreach (var c in lane.cars)
                    {
                        if (c.hidden || !c.t) continue;
                        var pos = c.t.position; float L = Vector3.Dot(pos - C, Lv);
                        if (L < La || L > Lb) continue;
                        var fw = c.t.forward; float hl = c.len * tr.scale * 0.5f;
                        float ext = hl * Mathf.Abs(Vector3.Dot(fw, F)) + hl * 0.45f * Mathf.Abs(Vector3.Dot(fw, Lv));
                        float dz = Vector3.Dot(pos - axis0, F), head = Mathf.Sign(Vector3.Dot(lane.dir, F));
                        bool inside = Mathf.Abs(dz) < ext + Band, before = dz * head < 0;   // before = 还没开到桥轴（正朝桥开）
                        if (inside) { clear = false; Hold(c); c.cruise = 6f; c.accel = 0.3f; c.stopAt = -1; fleeFrom = Mathf.Min(fleeFrom, c.s); if (!hornDone) { hornDone = true; MonsterAudio.Play("sfx_horn", pos, 0.9f, 0.9f); } }
                        else if (before)
                        {   // 停在桥外：船头离投影带边 2 厘米（lane 坐标 = 世界 / scale）
                            Hold(c); c.stopAt = c.s + (Mathf.Abs(dz) - ext - Band - 0.02f) / tr.scale; c.stopT = 9999;
                        }
                    }
                    // 冲出去的船前面 2 米内的船也一起加速（别被前船挡在桥下）
                    if (fleeFrom < float.MaxValue)
                        foreach (var c in lane.cars) if (!c.hidden && c.t && c.s > fleeFrom && (c.s - fleeFrom) * tr.scale < 2f) { Hold(c); c.cruise = 6f; c.accel = 0.3f; c.stopAt = -1; }
                }
            }
            return clear;
        }
        void Hold(Traffic.Car c) { if (!boatHeld.ContainsKey(c)) boatHeld[c] = (c.cruise, c.accel); }
        /// <summary>桥沉完：放行停着的船，冲出去的恢复原速</summary>
        void ReleaseBoats()
        {
            foreach (var kv in boatHeld) { var c = kv.Key; c.cruise = kv.Value.cruise; c.accel = kv.Value.accel; if (c.stopT > 999) { c.stopAt = -1; c.stopT = 0; } }
            boatHeld.Clear();
        }
        void OnDestroy() { ReleaseBoats(); if (headMat) Destroy(headMat); }

        GameObject Place(Mesh m, Vector3 pos, Vector3 facing, string name, Material mat = null)
        {
            var g = new GameObject(name); g.transform.SetParent(root, false);
            g.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(facing, Vector3.up));
            g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = mat ? mat : palMat;
            return g;
        }

        Material headMat;
        /// <summary>图集 UV 的 Blender 模型（城里模块楼同一张图集，uv2 = 每扇窗的随机号）：只按 S 缩放，UV 和硬边法线原样保留</summary>
        static Mesh AtlasModel(string n)
        {
            var go = Resources.Load<GameObject>($"Modules/harbor/{n}");
            var src = go ? go.GetComponentInChildren<MeshFilter>().sharedMesh : null;
            if (!src) return null;
            var m = Object.Instantiate(src); m.name = n;
            var v = m.vertices; for (int i = 0; i < v.Length; i++) v[i] *= S;
            m.vertices = v; m.RecalculateBounds();
            return m;
        }

        Material signMat;
        /// <summary>门楼门楣上的 NEON BAY 霓虹字牌：Blender 里留了 10.6×3.0 米的黑底板（前脸 y=11.35、中心 z=16.95），
        /// 招牌图宽高比 4.4 → 9.67×2.2 米居中贴上，面片朝门洞外（模型本地 +Z），绝不拉伸</summary>
        void HeadSign(GameObject head)
        {
            if (!signMat || !head) return;
            var tex = signMat.GetTexture("_BaseMap"); float asp = tex ? tex.width / (float)tex.height : 4.4f;
            float h = Mathf.Min(2.2f, 9.67f / asp), w = h * asp;
            var g = new GameObject("NeonBaySign"); g.transform.SetParent(head.transform, false);
            g.transform.localPosition = new Vector3(0, (16.95f - h * 0.5f) * S, 11.37f * S);
            g.transform.localScale = new Vector3(w * S, h * S, 1);
            g.AddComponent<MeshFilter>().sharedMesh = CityMeshes.SignQuad(0, 1);
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = signMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>沿桥轴扫掠一条横截面折线（每段边单独法线 = 硬边）；open = 不闭合（单条面带）</summary>
        void Sweep(List<float> secs, (float x, float y, int mat)[] prof, Material[] mats, bool open = false)
        {
            int n = prof.Length, segs = open ? n - 1 : n;
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var uv = new List<Vector2>();
            var tris = new List<int>[mats.Length]; for (int i = 0; i < mats.Length; i++) tris[i] = new List<int>();
            for (int e = 0; e < segs; e++)
            {
                var a = prof[e]; var b = prof[(e + 1) % n]; int mi = Mathf.Clamp(a.mat, 0, mats.Length - 1);
                for (int s = 0; s < secs.Count; s++)
                {
                    float L = secs[s]; var T = Tan(L); var N = Vector3.Cross(T, F).normalized; if (N.y < 0) N = -N;
                    var o = P(L);
                    var pa = o + F * a.x + N * a.y; var pb = o + F * b.x + N * b.y;
                    var en = Vector3.Cross(T, pb - pa).normalized;   // 这条边的法线（朝截面外）
                    vs.Add(pa); vs.Add(pb); ns.Add(en); ns.Add(en); uv.Add(new Vector2(0.5f, 0.5f)); uv.Add(new Vector2(0.5f, 0.5f));
                    if (s > 0)
                    {
                        int i0 = vs.Count - 4;
                        tris[mi].AddRange(new[] { i0, i0 + 1, i0 + 3, i0, i0 + 3, i0 + 2 });
                    }
                }
            }
            var m = new Mesh { name = "deck_sweep", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(vs); m.SetNormals(ns); m.SetUVs(0, uv); m.subMeshCount = mats.Length;
            for (int i = 0; i < mats.Length; i++) m.SetTriangles(tris[i], i);
            // 绕序：三角形法线要和边法线同向，反了就翻
            for (int i = 0; i < mats.Length; i++)
            {
                var t = tris[i]; if (t.Count == 0) continue;
                var fn = Vector3.Cross(vs[t[1]] - vs[t[0]], vs[t[2]] - vs[t[0]]);
                if (Vector3.Dot(fn, ns[t[0]]) < 0) { for (int j = 0; j < t.Count; j += 3) (t[j + 1], t[j + 2]) = (t[j + 2], t[j + 1]); m.SetTriangles(t, i); }
            }
            m.RecalculateBounds();
            for (int i = 0; i < mats.Length; i++)
            {
                if (tris[i].Count == 0) continue;
                var sub = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; sub.SetVertices(vs); sub.SetNormals(ns); sub.SetUVs(0, uv); sub.SetTriangles(m.GetTriangles(i), 0);
                Add(sub, Matrix4x4.identity, mats[i]);
            }
            Object.Destroy(m);
        }

        // ───── 开场“吊桥亮灯”：拉索从塔顶往两头一对一对亮，桥面灯带跟着亮 ─────
        /// <summary>第 i 步点亮：同一个 k（离塔第几根）的四根索一起亮</summary>
        public void LightStep(int k)
        {
            foreach (var c in cables) if (c.k == k && !c.broken && !c.lit) { c.lit = true; c.r.sharedMaterial = cableOn; }
            if (k >= 3) SetLed(true);
        }
        public void LightAll() { for (int k = 0; k < 11; k++) LightStep(k); SetLed(true); }
        void SetLed(bool on) { foreach (var s in segs) if (!(cstate >= 1 && (s == segs[2] || s == segs[3]))) foreach (var r in s.leds) r.sharedMaterial = on ? ledOn : ledOff; }
    }
}
