// 12-15 VR 场景四「霓虹动力总部」：正前方空街区 (4,7) 里一栋比全城都高的集团总部（玻璃幕墙 + 横向灯带 + 楼顶天线），
//   正面挂一块朝着玩家的大屏（平时轮播集团标志，开场插播紧急广播，电网断一截就花屏一下）。
//   · 4-1 电网（Def.chain）：封印塔按顺序连成一串，相邻两座塔顶之间拉一道往上拱的能量链；前一座没倒，后一座的护盾就打不掉（规则在 MonsterGame.IsShielded）。
//     前一座倒下时链子从中间崩断、两截往两头缩回去、迸火花，然后下一座才看电站。
//   · 开场：4-1 "broadcast" 大屏开机插播广播 → 电网一节一节亮起来；4-2 "airdrop" 大屏红色警报“卫队出动”，开打后机甲按原规则预警 → 空降
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Monster.Game
{
    public static class VrHq
    {
        public const float X = 0f, Y = 1.8f;   // 楼心（玩家视角，街区 (4,7)）
        static Vector3 C, R, F;
        static Vector3 W(float x, float y, float h) => C + R * x + F * y + Vector3.up * h;
        public static Monster.Style Style = Monster.Style.Glass;   // 总部用哪一型模块楼
        const float Sw = 0.3f, TowerH = 1.25f;                     // 墙体宽、总高（全城最高）
        /// <summary>总部楼顶中心（世界坐标；5-2 的能量核心架在这上面）</summary>
        public static Vector3 Top;

        public static HqScreen Build(CityBuilder builder)
        {
            var g = Object.FindAnyObjectByType<GameView>(); var z = g && g.game != null && g.game.city.zones.Count > 0 ? g.game.city.zones[0] : null;
            if (z == null) return null;
            C = z.Center; R = VrLevels.Right; F = VrLevels.Front;
            VrElevated.EnsureMats();
            var mb = new VrElevated.MB();
            var q = Quaternion.LookRotation(F, Vector3.up);
            // 12-15 用户：所有楼都要和前面城里的楼同一种风格 → 总部不再用色块拼，改用城里同一套模块楼（底座 + 标准层 + 楼顶 + 楼顶设备）往上堆成全城最高；
            //   材质也是同一份（贴图窗格、夜里随机亮窗、三渲二描边）
            // 12-19 5-2 霓湾中心最终决战专属压低总部高度（0.98m），让楼顶能量核心正好处于平视黄金视觉焦点
            string curId = VrLevels.On && VrLevels.Cur != null ? VrLevels.Cur.id : "";
            float towerH = curId == "5-2" ? 0.98f : TowerH;
            var tower = builder.ModuleTower(Style, null, W(X, Y, 0), -F, Sw, towerH, 9017, out float frontZ, out float topY, "HqTower");
            if (!tower) return null;
            Top = W(X, Y, 0) + Vector3.up * topY;
            // 12-20 大屏改为紧贴四边的镂空细钢边框（不再背后垫一整块大黑板），严丝合缝贴合大楼立面
            const float SW = 0.27f, SH = 0.27f, S0 = 0.435f, fw = 0.008f; float face = Y - frontZ - 0.004f;
            float fz = face - 0.010f;
            mb.Box(W(X, fz, S0 + SH), q, new Vector3(SW + fw * 2f, fw, 0.014f), VrElevated.CSteel);                 // 上钢框
            mb.Box(W(X, fz, S0 - fw), q, new Vector3(SW + fw * 2f, fw, 0.014f), VrElevated.CSteel);                 // 下钢框
            mb.Box(W(X - (SW + fw) * 0.5f, fz, S0), q, new Vector3(fw, SH, 0.014f), VrElevated.CSteel);             // 左钢框
            mb.Box(W(X + (SW + fw) * 0.5f, fz, S0), q, new Vector3(fw, SH, 0.014f), VrElevated.CSteel);             // 右钢框
            mb.Box(W(X, face - 0.016f, S0 - 0.022f), q, new Vector3(0.06f, 0.012f, 0.014f), VrElevated.CSteel);     // 底下检修托架

            var root = new GameObject("VrHq");
            void Add(VrElevated.MB m, string n)
            {
                var go = new GameObject(n); go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m.Make("hq_" + n);
                go.AddComponent<MeshRenderer>().sharedMaterial = VrElevated.LitMat;
            }
            Add(mb, "ScreenFrame");
            tower.SetParent(root.transform, true);
            var scr = new GameObject("HqScreen").AddComponent<HqScreen>(); scr.transform.SetParent(root.transform, false);
            scr.Make(W(X, face - 0.024f, S0 + SH * 0.5f), Quaternion.LookRotation(F, Vector3.up), SW, SH);
            Register(builder, g, z, tower, root.transform.Find("ScreenFrame"), scr.transform, S0 + SH * 0.5f);
            builder.ClearTreesWhere((p, r) => { var v = new Vector2(Vector3.Dot(p - C, R), Vector3.Dot(p - C, F)); return Mathf.Abs(v.x - X) < 0.2f + r && Mathf.Abs(v.y - Y) < 0.2f + r; });
            // 12-18 地方实景补强：4-1 红砖厂烟囱/储罐/管廊；4-2/5-2 总部中轴水景雕塑广场
            string lid = VrLevels.Cur != null ? VrLevels.Cur.id : "";
            if (lid == "4-1") BuildFactoryProps(root.transform, builder, g, q);
            else if (lid == "4-2" || lid == "5-2") BuildHqPlaza(root.transform, builder, g, q);
            return scr;
        }

        /// <summary>12-17 全可破坏：总部登记成城里的一栋真楼（逻辑层 Building + 表现层 BuildingView）——
        /// 手拍 / 扔东西 / 大招 / 连锁都按城里楼的规则一层层拆、整截倒、塌成瓦砾；大屏和铁框挂在它所在的那层上，跟着那层一起掉</summary>
        public static Building Hq;
        public static VrHqShield Shield;
        static void Register(CityBuilder builder, GameView g, Zone z, Transform tower, Transform frame, Transform screen, float screenH)
        {
            Hq = null; Shield = null;
            var city = g.game.city;
            var storeys = new List<Transform>(); foreach (Transform t in tower) if (t.name.StartsWith("Storey_") || t.name == "Crown") storeys.Add(t);
            if (storeys.Count == 0) return;
            storeys.Sort((a, b) => a.localPosition.y.CompareTo(b.localPosition.y));
            var tops = new float[storeys.Count + 1];
            for (int i = 0; i < storeys.Count; i++) tops[i] = storeys[i].localPosition.y;
            { float top = 0; foreach (var r in storeys[^1].GetComponentsInChildren<MeshRenderer>()) if (r.name == "Body") top = Mathf.Max(top, r.bounds.max.y - tower.position.y); tops[^1] = Mathf.Max(top, tops[^2] + 0.05f); }
            int id = 1; foreach (var b0 in city.buildings) id = Mathf.Max(id, b0.id + 1);
            var d = tower.position - z.origin;
            var bd = new Building
            {
                id = id, zone = z, a = Vector3.Dot(d, z.u), b = Vector3.Dot(d, z.v), kind = BuildingKind.House, style = Style,
                h = storeys.Count, maxH = storeys.Count, modH = tops[^1] / storeys.Count, fw = Sw, fd = Sw, seed = 9017, tops = tops,
                bodyW = Sw, bodyD = Sw, lotW = 0.4f, lotD = 0.4f, hqShield = true,
            };
            city.buildings.Add(bd); city.byId[bd.id] = bd;
            var v = tower.gameObject.AddComponent<BuildingView>(); v.id = bd.id; v.storeys = storeys.ToArray(); v.modH = bd.modH;
            builder.RegisterView(v); builder.QueueRemerge(v);
            // 大屏 + 铁框：挂到屏幕中心所在的那一层
            // 大屏 + 铁框不挂进楼层（楼层会被合批，屏上的字会被合成死网格）：记住所在的那层，那层塌了大屏迸火花、黑屏、跟着掉下去碎掉
            int k = bd.StoreyAt(screenH);
            var hs = screen ? screen.GetComponent<HqScreen>() : null;
            if (hs) { hs.host = storeys[k]; hs.frame = frame; hs.view = g; hs.hq = bd; g.hittables.Add(hs); }
            Hq = bd;
            // 12-18 总部大型能量护盾 + 所有防御塔能量连线（全部塔倒下前保护总部，单塔倒断线削弱，末塔倒 0.65s 预警碎裂）
            if (city.towers.Count > 0)
                Shield = VrHqShield.Make(tower.parent, g, bd, hs, tower.position, Sw, tops[^1]);
        }

        /// <summary>4-1 红砖厂工业实景：在总部前 (4,6) 街区左右两翼添建高耸红砖烟囱（冒烟）、银灰储罐群与架空钢制管廊，可破坏、仅增 2 个合并网格</summary>
        static void BuildFactoryProps(Transform root, CityBuilder builder, GameView view, Quaternion q)
        {
            var fac = new GameObject("FactoryProps"); fac.transform.SetParent(root, false);
            var matBrick = CityMaterials.Solid("#7f3a2c");
            var matTank = CityMaterials.Solid("#9ea7b2");
            var smokeTops = new List<Vector3>();

            // 左右两翼工业区（|x| 在 0.11..0.18，y 在 1.05..1.35，完全在 (4,6) 街区内且彻底留空中轴视线）
            void BuildWing(float sx, float chimH, bool horizontalTanks)
            {
                var wing = new GameObject(sx < 0 ? "FactoryWingL" : "FactoryWingR"); wing.transform.SetParent(fac.transform, false);
                var mbW = new VrElevated.MB();
                // 1) 红砖大烟囱：12-19 前移至 cy=1.10/1.15 并微外扩，彻底远离总部蓝罩避免顶部擦穿
                float cx = sx * 0.168f, cy = sx < 0 ? 1.10f : 1.15f;
                mbW.Box(W(cx, cy, 0f), q, new Vector3(0.056f, 0.045f, 0.056f), VrElevated.CConcD);
                var chimGo = new GameObject("ChimneyBrick"); chimGo.transform.SetParent(wing.transform, false);
                chimGo.transform.SetPositionAndRotation(W(cx, cy, 0.045f), Quaternion.identity);
                chimGo.transform.localScale = new Vector3(0.036f, chimH, 0.036f);
                chimGo.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Cylinder(12, 0.62f);
                var cr = chimGo.AddComponent<MeshRenderer>(); cr.sharedMaterial = matBrick; cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                for (int ri = 0; ri < 3; ri++)
                {
                    float f = 0.25f + ri * 0.28f;
                    float w = Mathf.Lerp(0.039f, 0.026f, f);
                    mbW.Box(W(cx, cy, 0.045f + chimH * f), q, new Vector3(w, 0.005f, w), VrElevated.CDark);
                }
                mbW.Box(W(cx, cy, 0.045f + chimH - 0.004f), q, new Vector3(0.026f, 0.012f, 0.026f), VrElevated.CDark);
                smokeTops.Add(W(cx, cy, 0.045f + chimH + 0.014f));

                // 2) 工业储罐群（左翼立式圆罐 2 座 / 右翼卧式压力罐 2 座）
                float ty0 = 1.07f;
                if (!horizontalTanks)
                {
                    for (int ti = 0; ti < 2; ti++)
                    {
                        float tx = sx * (0.115f + ti * 0.055f);
                        var tk = new GameObject("TankV" + ti); tk.transform.SetParent(wing.transform, false);
                        tk.transform.SetPositionAndRotation(W(tx, ty0, 0.008f), Quaternion.identity);
                        tk.transform.localScale = new Vector3(0.044f, 0.088f, 0.044f);
                        tk.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Cylinder(12, 1f);
                        var tr = tk.AddComponent<MeshRenderer>(); tr.sharedMaterial = matTank; tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mbW.Box(W(tx, ty0, 0f), q, new Vector3(0.050f, 0.009f, 0.050f), VrElevated.CConcD);
                        mbW.Box(W(tx, ty0, 0.096f), q, new Vector3(0.042f, 0.004f, 0.042f), VrElevated.CSteel);
                    }
                }
                else
                {
                    for (int ti = 0; ti < 2; ti++)
                    {
                        float ty = ty0 + ti * 0.068f;
                        mbW.Box(W(sx * 0.145f, ty, 0f), q, new Vector3(0.072f, 0.014f, 0.020f), VrElevated.CConcD);
                        mbW.Box(W(sx * 0.145f, ty, 0.014f), q, new Vector3(0.076f, 0.036f, 0.034f), VrElevated.CSteel);
                        mbW.Box(W(sx * 0.145f, ty, 0.050f), q, new Vector3(0.066f, 0.004f, 0.008f), VrElevated.CDark);
                    }
                }

                // 3) 架空工业钢制管廊（双柱钢架 + 三根并排主管道 + 暖光厂区灯）
                float px = sx * 0.128f;
                foreach (float py in new[] { 1.07f, 1.18f, 1.29f })
                {
                    mbW.Box(W(px - 0.018f, py, 0f), q, new Vector3(0.005f, 0.105f, 0.005f), VrElevated.CDark);
                    mbW.Box(W(px + 0.018f, py, 0f), q, new Vector3(0.005f, 0.105f, 0.005f), VrElevated.CDark);
                    mbW.Box(W(px, py, 0.102f), q, new Vector3(0.044f, 0.005f, 0.006f), VrElevated.CDark);
                }
                for (int pi = -1; pi <= 1; pi++)
                    mbW.Beam(W(px + pi * 0.012f, 1.05f, 0.112f), W(px + pi * 0.012f, 1.32f, 0.112f), 0.007f, 0.007f, pi == 0 ? VrElevated.CConc : VrElevated.CSteel);
                mbW.Box(W(px, 1.18f, 0.098f), q, new Vector3(0.014f, 0.004f, 0.008f), VrElevated.CLamp);

                var mgo = new GameObject("SteelMesh"); mgo.transform.SetParent(wing.transform, false);
                mgo.AddComponent<MeshFilter>().sharedMesh = mbW.Make("fac_wing_" + (sx < 0 ? "l" : "r"));
                var mr = mgo.AddComponent<MeshRenderer>(); mr.sharedMaterial = VrElevated.LitMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            BuildWing(-1f, 0.36f, false);
            BuildWing(1f, 0.31f, true);

            var sm = fac.AddComponent<VrFactorySmoke>();
            sm.view = view; sm.tops = smokeTops.ToArray();

            if (view)
            {
                var br = VrBreakable.Make("FactoryBreak", view, builder, C.y); br.transform.SetParent(fac.transform, true);
                foreach (Transform ch in fac.transform)
                {
                    if (ch == br.transform) continue;
                    var pc = br.Add(ch.name, ch.GetComponentsInChildren<Renderer>(), 3, new Color(0.56f, 0.38f, 0.32f));
                    if (pc != null)
                    {
                        pc.solid = 0.55f;
                        var wingCenter = pc.box.center;
                        pc.onBreak = () =>
                        {
                            // 12-19 4-1 红砖厂骨牌奇观：红砖烟囱轰然倒塌，沿外侧砸穿邻近厚甲电站与周边建筑
                            if (view && view.game != null)
                            {
                                var dir = pc.hitDir.sqrMagnitude > 0.01f ? pc.hitDir.normalized : (wingCenter - C).normalized;
                                dir.y = 0; if (dir.sqrMagnitude > 1e-4f) dir.Normalize();
                                var landP = wingCenter + dir * 0.34f;
                                view.game.ChainArea(landP, 0.38f, dir, 1);
                                view.game.Blast(landP, 0.32f, 0, "chimney_fall");
                                foreach (var st in view.game.city.stations)
                                {
                                    if (st.h > 0 && Vector3.Distance(st.Base, landP) < 0.65f)
                                        view.game.ToppleAt(st, 0, dir, "chimney_fall");
                                }
                                view.Sparks(landP + Vector3.up * 0.04f, 18, new Color(1f, 0.65f, 0.25f), 0.42f);
                                view.Shake(0.45f);
                            }
                        };
                    }
                }
                br.Done();
            }
        }

        /// <summary>4-2 / 5-2 总部正前方 (4,5) 与 (4,6) 中轴广场：石砖拼花台座 + 八边形微光水景池 + 双翼金属地标雕塑 + 绿化树池</summary>
        static void BuildHqPlaza(Transform root, CityBuilder builder, GameView view, Quaternion q)
        {
            var plaza = new GameObject("HqPlaza"); plaza.transform.SetParent(root, false);
            var mb = new VrElevated.MB();
            var matGreen = CityMaterials.Solid("#2d6640");
            var greens = new List<CombineInstance>();
            void AddGreen(Vector3 p, Vector3 sz) => greens.Add(new CombineInstance { mesh = CityMeshes.Box(), transform = Matrix4x4.TRS(p, q, sz) });

            // 1) (4,5) 12-20 重做为赛博工业风「城市能源配电 / 雕塑塔」（多层检修平台+栏杆+4座带散热鳍片与电缆管道的高压变电柜+桁架能源核心塔+顶冠天线阵，走单网格零额外DrawCall）
            bool isSummit = VrLevels.On && VrLevels.Cur != null && VrLevels.Cur.id == "5-2";
            const float y0 = 0.60f;
            int accentLed = isSummit ? VrElevated.CLedPink : VrElevated.CLedCyan;
            int coreLed = isSummit ? VrElevated.CYellow : VrElevated.CLedCyan;
            int bodyMetal = isSummit ? VrElevated.CDark : VrElevated.CSteel;

            // A) 三层工业基座 + 四向检修踏步 + 外圈防坠护栏
            mb.Box(W(0, y0, 0f), q, new Vector3(0.36f, 0.006f, 0.36f), VrElevated.CConcD);
            mb.Box(W(0, y0, 0.006f), q, new Vector3(0.32f, 0.005f, 0.32f), VrElevated.CConc);
            mb.Box(W(0, y0, 0.011f), q, new Vector3(0.24f, 0.008f, 0.24f), VrElevated.CDark);
            mb.Box(W(0, y0, 0.011f), q * Quaternion.Euler(0, 45f, 0), new Vector3(0.23f, 0.008f, 0.23f), VrElevated.CDark);
            // 平台边缘一圈发光导引细灯槽 + 四向检修阶梯与严丝合缝护栏
            for (int d = 0; d < 4; d++)
            {
                float ang = d * Mathf.PI * 0.5f;
                float cx = Mathf.Cos(ang), sy = Mathf.Sin(ang);
                var qd = q * Quaternion.Euler(0, -d * 90f, 0);
                mb.Box(W(cx * 0.145f, y0 + sy * 0.145f, 0.006f), qd, new Vector3(0.022f, 0.005f, 0.056f), VrElevated.CSteel);
                mb.Box(W(cx * 0.130f, y0 + sy * 0.130f, 0.011f), qd, new Vector3(0.016f, 0.005f, 0.052f), VrElevated.CConcD);
                float rx = cx * 0.116f, ry = y0 + sy * 0.116f;
                mb.Box(W(rx, ry, 0.032f), qd, new Vector3(0.0024f, 0.0024f, 0.104f), VrElevated.CSteel);
                mb.Box(W(rx, ry, 0.025f), qd, new Vector3(0.0020f, 0.0020f, 0.104f), VrElevated.CSteel);
                for (int p = -1; p <= 1; p++)
                    mb.Box(W(rx - sy * (p * 0.048f), ry + cx * (p * 0.048f), 0.019f), qd, new Vector3(0.0028f, 0.014f, 0.0028f), VrElevated.CSteel);
            }

            // B) 中心重型八角法兰盘 + 4 根工业桁架立柱 + 交叉斜撑 + 内部多段发光能源芯与散热鳍片
            mb.Box(W(0, y0, 0.019f), q, new Vector3(0.105f, 0.014f, 0.105f), VrElevated.CConcD);
            mb.Box(W(0, y0, 0.019f), q * Quaternion.Euler(0, 45f, 0), new Vector3(0.105f, 0.014f, 0.105f), VrElevated.CConcD);
            mb.Box(W(0, y0, 0.033f), q, new Vector3(0.082f, 0.010f, 0.082f), VrElevated.CSteel);
            // 中心高能反应器核心（三层约束磁环 + 12 片径向金属散热鳍片 + 内部发光源柱）
            mb.Box(W(0, y0, 0.043f), q, new Vector3(0.034f, 0.125f, 0.034f), coreLed);
            mb.Box(W(0, y0, 0.043f), q * Quaternion.Euler(0, 45f, 0), new Vector3(0.034f, 0.125f, 0.034f), accentLed);
            for (int f = 0; f < 6; f++)
            {
                float fy = 0.052f + f * 0.020f;
                mb.Box(W(0, y0, fy), q, new Vector3(0.058f, 0.0042f, 0.058f), bodyMetal);
                mb.Box(W(0, y0, fy), q * Quaternion.Euler(0, 45f, 0), new Vector3(0.056f, 0.0042f, 0.056f), bodyMetal);
                if (f % 2 == 1)
                    mb.Box(W(0, y0, fy + 0.005f), q, new Vector3(0.064f, 0.0024f, 0.064f), accentLed);
            }
            // 四角重型钢骨外框立柱 + 三层环梁 + X 型抗震斜撑 + 顶部汇流冠环与通信避雷针阵
            Vector3[] cBot = new Vector3[4], cMid = new Vector3[4], cTop = new Vector3[4];
            for (int k = 0; k < 4; k++)
            {
                float a0 = k * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                float cx = Mathf.Cos(a0), sy = Mathf.Sin(a0);
                cBot[k] = W(cx * 0.072f, y0 + sy * 0.072f, 0.026f);
                cMid[k] = W(cx * 0.058f, y0 + sy * 0.058f, 0.108f);
                cTop[k] = W(cx * 0.044f, y0 + sy * 0.044f, 0.178f);
                mb.Beam(cBot[k], cMid[k], 0.011f, 0.011f, bodyMetal);
                mb.Beam(cMid[k], cTop[k], 0.009f, 0.009f, VrElevated.CSteel);
                // 顶部向外斜探的集电翼片 + 发光端头
                var wing = W(cx * 0.062f, y0 + sy * 0.062f, 0.194f);
                mb.Beam(cTop[k], wing, 0.006f, 0.006f, VrElevated.CSteel);
                mb.Box(wing, q, new Vector3(0.009f, 0.010f, 0.009f), accentLed);
            }
            for (int k = 0; k < 4; k++)
            {
                int nk = (k + 1) % 4;
                mb.Beam(cMid[k], cMid[nk], 0.0065f, 0.0065f, VrElevated.CSteel);
                mb.Beam(cTop[k], cTop[nk], 0.0065f, 0.0065f, accentLed);
                mb.Beam(cBot[k], cMid[nk], 0.0040f, 0.0040f, VrElevated.CConcD);
                mb.Beam(cMid[k], cTop[nk], 0.0038f, 0.0038f, VrElevated.CConcD);
            }
            // 顶部汇流盖板 + 避雷针天线阵
            mb.Box(W(0, y0, 0.172f), q, new Vector3(0.064f, 0.010f, 0.064f), VrElevated.CDark);
            mb.Box(W(0, y0, 0.182f), q, new Vector3(0.042f, 0.008f, 0.042f), VrElevated.CSteel);
            mb.Box(W(0, y0, 0.190f), q, new Vector3(0.0055f, 0.056f, 0.0055f), VrElevated.CSteel);
            mb.Box(W(0, y0, 0.246f), q, new Vector3(0.009f, 0.009f, 0.009f), accentLed);
            foreach (float ox in new[] { -0.016f, 0.016f })
                mb.Box(W(ox, y0, 0.190f), q, new Vector3(0.0035f, 0.032f, 0.0035f), VrElevated.CSteel);

            // C) 四角 4 座工业高压变电散热柜 + 绝缘子串 + 粗黑高压电缆弯管接入主塔（彻底替换原简单方墩插紫块）
            foreach (float sx in new[] { -0.128f, 0.128f })
                foreach (float sy in new[] { -0.128f, 0.128f })
                {
                    var bPos = W(sx, y0 + sy, 0.009f);
                    // 混凝土防震台座 + 变电主箱体
                    mb.Box(bPos, q, new Vector3(0.062f, 0.010f, 0.062f), VrElevated.CConcD);
                    mb.Box(W(sx, y0 + sy, 0.019f), q, new Vector3(0.046f, 0.044f, 0.042f), bodyMetal);
                    // 侧面 4 片工业散热鳍片
                    for (int fi = -1; fi <= 2; fi++)
                        mb.Box(W(sx, y0 + sy + (fi - 0.5f) * 0.009f, 0.024f), q, new Vector3(0.054f, 0.032f, 0.0032f), VrElevated.CSteel);
                    // 顶部两座高压陶瓷绝缘子柱 + 顶部告警状态灯条
                    foreach (float ix in new[] { -0.011f, 0.011f })
                    {
                        mb.Box(W(sx + ix, y0 + sy, 0.063f), q, new Vector3(0.007f, 0.016f, 0.007f), VrElevated.CConc);
                        mb.Box(W(sx + ix, y0 + sy, 0.072f), q, new Vector3(0.012f, 0.003f, 0.012f), VrElevated.CSteel);
                        mb.Box(W(sx + ix, y0 + sy, 0.079f), q, new Vector3(0.008f, 0.006f, 0.008f), accentLed);
                    }
                    // 高压电缆管道：从变电柜顶部斜拉至中心能源塔中腰汇流环
                    var cabA = W(sx * 0.84f, y0 + sy * 0.84f, 0.064f);
                    var cabMid = W(sx * 0.58f, y0 + sy * 0.58f, 0.042f);
                    var cabB = W(sx * 0.42f, y0 + sy * 0.42f, 0.072f);
                    mb.Beam(cabA, cabMid, 0.0065f, 0.0065f, VrElevated.CDark);
                    mb.Beam(cabMid, cabB, 0.0065f, 0.0065f, VrElevated.CDark);
                    // 地面低压电缆槽连回主座
                    mb.Beam(W(sx * 0.78f, y0 + sy * 0.78f, 0.014f), W(sx * 0.36f, y0 + sy * 0.36f, 0.014f), 0.010f, 0.005f, VrElevated.CConcD);
                    if (!isSummit)
                    {
                        // 4-2 广场在配电柜外角点缀紧凑绿化带，兼顾都市商业广场气息
                        AddGreen(W(sx * 1.18f, y0 + sy * 0.52f, 0.011f), new Vector3(0.022f, 0.012f, 0.048f));
                    }
                }

            // 2) (4,6) 总部前庭迎宾石砖步道 + 两侧对称树池与地灯（y = 1.20）
            const float y1 = 1.20f;
            mb.Box(W(0, y1, 0f), q, new Vector3(0.35f, 0.005f, 0.35f), VrElevated.CConcD);
            mb.Box(W(0, y1, 0.005f), q, new Vector3(0.14f, 0.004f, 0.34f), VrElevated.CTile);
            foreach (float sx in new[] { -0.125f, 0.125f })
            {
                mb.Box(W(sx, y1, 0.005f), q, new Vector3(0.075f, 0.011f, 0.24f), VrElevated.CConc);
                AddGreen(W(sx, y1, 0.016f), new Vector3(0.058f, 0.013f, 0.21f));
                foreach (float dy in new[] { -0.095f, 0.095f })
                {
                    mb.Box(W(sx * 0.65f, y1 + dy, 0.009f), q, new Vector3(0.007f, 0.020f, 0.007f), VrElevated.CDark);
                    mb.Box(W(sx * 0.65f, y1 + dy, 0.029f), q, new Vector3(0.007f, 0.005f, 0.007f), VrElevated.CLedCyan);
                }
            }

            var mainGo = new GameObject("PlazaMain"); mainGo.transform.SetParent(plaza.transform, false);
            mainGo.AddComponent<MeshFilter>().sharedMesh = mb.Make("hq_plaza_main");
            var mr1 = mainGo.AddComponent<MeshRenderer>(); mr1.sharedMaterial = VrElevated.LitMat; mr1.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var gm = new Mesh { name = "hq_plaza_green" }; gm.CombineMeshes(greens.ToArray(), true, true); gm.RecalculateBounds();
            var greenGo = new GameObject("PlazaGreen"); greenGo.transform.SetParent(plaza.transform, false);
            greenGo.AddComponent<MeshFilter>().sharedMesh = gm;
            var mr2 = greenGo.AddComponent<MeshRenderer>(); mr2.sharedMaterial = matGreen; mr2.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            if (view)
            {
                var br = VrBreakable.Make("HqPlazaBreak", view, builder, C.y); br.transform.SetParent(plaza.transform, true);
                var pc = br.Add("PlazaSculpture", new Renderer[] { mr1, mr2 }, 4, new Color(0.55f, 0.62f, 0.68f));
                if (pc != null) pc.solid = 0.25f;
                br.Done();
            }
        }
    }

    /// <summary>4-1 红砖厂烟囱顶部袅袅工业细烟（复用 FxBatch 粒子，0 新增材质）</summary>
    public class VrFactorySmoke : MonoBehaviour
    {
        public GameView view;
        public Vector3[] tops;
        float cd;
        int cur;
        void Update()
        {
            if (!view || view.paused || tops == null || tops.Length == 0) return;
            cd -= Time.deltaTime;
            if (cd > 0) return;
            cd = 0.42f;
            var p = tops[cur++ % tops.Length];
            view.AddDust(p + new Vector3(Random.Range(-0.006f, 0.006f), 0.01f, Random.Range(-0.006f, 0.006f)), 0.024f);
        }
    }

    /// <summary>
    /// 12-18 总部正面巨型 LED 大屏（设计贴图 + ScreenGlitch 着色器 + 三段受击故障过程）：
    ///   · 常态展示集团视觉设计画面（hq_corp_zh/en），警戒切红黑斜纹最终防线画面（hq_alert_zh/en），随中英语言自动切换；
    ///   · 实现 GameView.IHittable，可被手拍、扔物、爆炸直接击打：
    ///     1 击 → 剧烈花屏撕裂+RGB偏色+受击点局部坏块与蜘蛛网裂纹；
    ///     2 击 → 大面积黑屏坏块+高频闪烁+持续冒火花与黑烟；
    ///     3 击 → 整屏熄灭发黑+持续黑烟+半边脱扣歪挂在楼上晃动；
    ///     4 击或楼层倒塌 → 连同铁框脱落坠毁成瓦砾！
    /// </summary>
    public class HqScreen : MonoBehaviour, GameView.IHittable
    {
        Material mat; MeshRenderer panelMr; Transform panelTr;
        Texture2D texCorp, texAlert; bool loadedEn;
        float w, h, glitchT = -1, onT = -1, hitCd, sparkCd, smokeCd, hangT;
        bool on, alarm, dying, nextAlarm, hanging, dropped;
        int dmgStage;   // 0=完好 1=花屏轻损 2=大面积坏块闪烁 3=熄灭歪挂 4=坠落
        Vector2 hitUV = new(0.5f, 0.5f);
        static Mesh screenQuad;
        public Transform host, frame; public GameView view; public Building hq; bool hostGone;

        static Mesh ScreenQuad(float w, float h)
        {
            var m = new Mesh { name = "hq_screen_quad" };
            float hw = w * 0.5f, hh = h * 0.5f;
            // 12-20 面向 -Z（玩家方向）顺时针正面绕序 (0,3,2, 0,2,1)，配合 Cull Back 正面高清显示且背面绝不透黑板裂纹
            m.SetVertices(new[] { new Vector3(-hw, -hh, 0), new Vector3(hw, -hh, 0), new Vector3(hw, hh, 0), new Vector3(-hw, hh, 0) });
            m.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
            m.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            m.SetTriangles(new[] { 0, 3, 2, 0, 2, 1 }, 0);
            m.RecalculateBounds();
            return m;
        }

        void EnsureTextures()
        {
            if (texCorp != null && loadedEn == Loc.En) return;
            loadedEn = Loc.En;
            string suf = loadedEn ? "en" : "zh";
            texCorp = Resources.Load<Texture2D>("Signs/hq_corp_" + suf) ?? Resources.Load<Texture2D>("Signs/hq_corp_zh");
            texAlert = Resources.Load<Texture2D>("Signs/hq_alert_" + suf) ?? Resources.Load<Texture2D>("Signs/hq_alert_zh");
            if (mat) mat.mainTexture = alarm ? (texAlert ?? texCorp) : (texCorp ?? texAlert);
        }

        public void Make(Vector3 center, Quaternion faceAway, float w, float h)
        {
            this.w = w; this.h = h;
            transform.SetPositionAndRotation(center, faceAway);
            var sh = Shader.Find("Monster/ScreenGlitch") ?? Shader.Find("Monster/ComicCard");
            mat = new Material(sh) { name = "hq_screen_mat" };
            EnsureTextures();
            mat.mainTexture = texCorp ?? texAlert;
            mat.SetFloat("_Off", 1f);
            var go = new GameObject("Panel"); go.transform.SetParent(transform, false);
            panelTr = go.transform;
            go.AddComponent<MeshFilter>().sharedMesh = ScreenQuad(w, h);
            panelMr = go.AddComponent<MeshRenderer>(); panelMr.sharedMaterial = mat;
            panelMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; panelMr.receiveShadows = false;
        }

        /// <summary>开机 / 换台：常态展示集团设计画面，警戒展示红黑最终防线设计画面，带花屏切换</summary>
        public void Show(string zh, string sub, Color c, bool alarmOn = false)
        {
            if (dmgStage >= 3 || dropped) return;
            nextAlarm = alarmOn || (zh != null && (zh.Contains("警") || zh.Contains("危") || zh.Contains("防线") || zh.Contains("出动")));
            glitchT = 0;
            if (!on) { on = true; onT = 0; MonsterAudio.Play("sfx_neon", transform.position, 0.45f, 0.7f); }
        }

        /// <summary>结局熄灯扫到这里：花屏一下，然后黑屏（集团的霓虹不再亮）</summary>
        public void PowerOff()
        {
            if (!on || dying || dropped) return;
            dying = true; alarm = false; glitchT = 0;
            MonsterAudio.Play("sfx_blackout", transform.position, 0.35f, 1.3f);
        }

        public void Glitch() { if (on && dmgStage < 3 && !dropped) glitchT = 0; }

        /// <summary>大屏直接受击（手拍、扔物、爆炸或脚本测试）</summary>
        public bool TakeHit(Vector3 worldPos, float power = 1f)
        {
            if (dropped || hitCd > 0) return false;
            hitCd = 0.28f;
            // 计算受击点在屏幕上的真实 UV，坏块与蜘蛛网裂纹从实际砸中点扩散
            var lp = transform.InverseTransformPoint(worldPos);
            hitUV = new Vector2(Mathf.Clamp01(lp.x / Mathf.Max(0.01f, w) + 0.5f), Mathf.Clamp01(lp.y / Mathf.Max(0.01f, h) + 0.5f));
            // 总部护盾还在时，大屏先由护盾挡住并轻微花屏反馈，不掉耐久
            if (view && view.game != null && hq != null && view.game.IsHqShielded(hq))
            {
                Glitch();
                view.game.Emit(new Ev { type = "shield_hit", id = hq.id, pos = worldPos, cause = "hq_shield" });
                return true;
            }
            dmgStage++;
            if (view)
            {
                view.Sparks(worldPos, dmgStage >= 3 ? 26 : 14, new Color(0.55f, 0.95f, 1f), 0.42f);
                view.Sparks(worldPos, 8, new Color(1f, 0.55f, 0.2f), 0.28f);
                view.AddDust(worldPos, 0.04f);
            }
            if (dmgStage == 1)
            {
                // 第 1 击：剧烈花屏撕裂 + 偏色 + 初始坏块与裂纹
                glitchT = 0;
                MonsterAudio.Play("sfx_twang", worldPos, 0.65f, 1.25f);
                MonsterAudio.Play("sfx_clang", worldPos, 0.45f, 1.1f);
            }
            else if (dmgStage == 2)
            {
                // 第 2 击：大面积局部黑屏坏块 + 裂纹蔓延 + 高频闪烁冒火花
                glitchT = 0;
                MonsterAudio.Play("sfx_blackout", worldPos, 0.55f, 1.25f);
                MonsterAudio.Play("sfx_twang", worldPos, 0.6f, 0.9f);
            }
            else if (dmgStage == 3)
            {
                // 第 3 击：整屏熄灭发黑 + 冒黑烟 + 半边脱扣歪挂在铁框上晃动
                on = false; hanging = true; hangT = 0;
                MonsterAudio.Play("sfx_blackout", worldPos, 0.75f, 0.85f);
                MonsterAudio.Play("sfx_clang", worldPos, 0.65f, 0.75f);
            }
            else
            {
                // 第 4 击：彻底脱落砸落地面
                DropWreck();
            }
            return true;
        }

        void DropWreck()
        {
            if (dropped) return;
            dropped = true; hostGone = true; on = false; hanging = false;
            if (mat) { mat.SetFloat("_Off", 1f); mat.SetFloat("_Glitch", 0f); }
            MonsterAudio.Play("sfx_blackout", transform.position, 0.65f, 0.85f);
            if (view)
            {
                view.hittables.Remove(this);
                view.Sparks(transform.position, 28, new Color(0.6f, 0.9f, 1f), 0.5f);
                var grp = new GameObject("HqScreenFall").transform; grp.position = transform.position;
                transform.SetParent(grp, true); if (frame) frame.SetParent(grp, true);
                view.AddWreck(grp, Vector3.down * 0.06f - transform.forward * 0.14f, 2.5f);
            }
        }

        bool NearPanel(Vector3 p, float pad)
        {
            var lp = transform.InverseTransformPoint(p);
            return Mathf.Abs(lp.x) <= w * 0.5f + pad && Mathf.Abs(lp.y) <= h * 0.5f + pad && Mathf.Abs(lp.z) <= 0.06f + pad;
        }

        public int HitHand(HandIn hand, float speed)
        {
            if (dropped || speed < 0.45f) return 0;
            if (!NearPanel(hand.pos, 0.045f)) return 0;
            return TakeHit(hand.pos, speed) ? 1 : 0;
        }

        public bool HitFly(Vector3 p, Vector3 v, float r)
        {
            if (dropped || !NearPanel(p, r + 0.03f)) return false;
            return TakeHit(p, v.magnitude);
        }

        void Update()
        {
            if (!mat || dropped) return;
            EnsureTextures();
            float dt = Time.deltaTime;
            if (hitCd > 0) hitCd -= dt;
            // 所在楼层倒塌 → 大屏直接迸火花、熄灭并整块坠毁
            if (host && !hostGone && !host.gameObject.activeInHierarchy) { DropWreck(); return; }

            // 第 3 阶段：熄灭后半边脱扣歪挂摇晃 + 冒黑烟和残余电火花
            if (hanging && panelTr)
            {
                hangT += dt;
                float swing = Mathf.Lerp(0f, -15.5f, Mathf.Clamp01(hangT / 0.35f)) + Mathf.Sin(hangT * 5.2f) * 2.4f * Mathf.Exp(-hangT * 0.35f);
                panelTr.localRotation = Quaternion.Euler(4f, 0f, swing);
                panelTr.localPosition = new Vector3(0.012f, -0.022f, -0.012f);
            }

            // 受损期（阶段 2/3）持续间歇迸电火花 + 冒烟
            if (dmgStage >= 2 && view && !view.paused)
            {
                sparkCd -= dt;
                if (sparkCd <= 0)
                {
                    sparkCd = dmgStage == 2 ? Random.Range(0.45f, 1.0f) : Random.Range(0.9f, 1.8f);
                    var sp = transform.TransformPoint(new Vector3((hitUV.x - 0.5f) * w, (hitUV.y - 0.5f) * h, -0.01f));
                    view.Sparks(sp, 6, new Color(0.5f, 0.95f, 1f), 0.28f);
                }
                smokeCd -= dt;
                if (smokeCd <= 0)
                {
                    smokeCd = dmgStage == 3 ? 0.32f : 0.65f;
                    var sp = transform.TransformPoint(new Vector3((hitUV.x - 0.5f) * w * 0.7f, (hitUV.y - 0.5f) * h * 0.7f, -0.015f));
                    view.AddDust(sp, 0.032f);
                }
            }

            // 换台/花屏计时
            float glitchVal = 0f;
            if (glitchT >= 0)
            {
                glitchT += dt;
                float dur = dmgStage > 0 ? 0.65f : 0.38f;
                glitchVal = 1f - Mathf.Clamp01(glitchT / dur) * 0.65f;
                if (glitchT >= dur * 0.5f && alarm != nextAlarm)
                {
                    alarm = nextAlarm;
                    mat.mainTexture = alarm ? (texAlert ?? texCorp) : (texCorp ?? texAlert);
                }
                if (glitchT >= dur)
                {
                    glitchT = -1;
                    if (dying) on = false;
                }
            }
            if (onT >= 0) { onT += dt; if (onT > 0.45f) onT = -1; }

            float offVal = !on || dmgStage >= 3 ? 1f : (onT >= 0 ? 1f - Mathf.Clamp01(onT / 0.45f) : 0f);
            float dmgVal = dmgStage == 1 ? 0.38f : dmgStage >= 2 ? 0.82f : 0f;
            mat.SetFloat("_Glitch", glitchVal);
            mat.SetFloat("_Damage", dmgVal);
            mat.SetFloat("_Off", offVal);
            mat.SetFloat("_Alarm", alarm && dmgStage < 3 ? 1f : 0f);
            mat.SetVector("_HitUV", new Vector4(hitUV.x, hitUV.y, 0, 0));
            mat.SetColor("_Color", Color.white);
        }

        void OnDestroy()
        {
            if (view) view.hittables.Remove(this);
            if (mat) Destroy(mat);
        }
    }

    /// <summary>
    /// 4-1 电网的能量链：相邻两座塔顶之间一道往上拱的电弧（贝塞尔曲线 + 沿线抖动），粉青交替流动。
    ///   前一座塔倒了 → 这道链从中间崩断（火花 + 一声电流断开），两截在 0.6 秒里往两头缩回去、淡掉
    /// </summary>
    public class VrChain : MonoBehaviour
    {
        class Link { public Building a, b; public LineRenderer l; public Material m; public float lit = -1, brk = -1; public bool dead; }
        readonly List<Link> links = new(); GameView view; HqScreen screen; Material mat; static Texture2D tex;
        const int N = 28;
        public static VrChain Make(GameView view, HqScreen screen)
        {
            var g = new GameObject("VrChain").AddComponent<VrChain>(); g.view = view; g.screen = screen;
            if (!tex)
            {
                tex = new Texture2D(4, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "chain_glow" };
                for (int y = 0; y < 32; y++) { float d = Mathf.Abs(y - 15.5f) / 15.5f; float a = Mathf.Pow(1 - d, 1.6f); for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1, 1, 1, a)); }
                tex.Apply();
            }
            g.mat = new Material(Shader.Find("Monster/CityGlowAdd")) { name = "chain" }; g.mat.SetTexture("_BaseMap", tex); g.mat.SetVector("_Blackout", Vector4.zero);
            var ts = view.game.city.towers;
            for (int k = 1; k < ts.Count; k++)
            {
                if (ts[k].chainPrev != ts[k - 1].id) continue;
                var lgo = new GameObject("Link" + k); lgo.transform.SetParent(g.transform, false);
                var lm = new Material(g.mat) { name = "chain_link" }; var l = lgo.AddComponent<LineRenderer>(); l.sharedMaterial = lm; l.positionCount = N; l.useWorldSpace = true; l.textureMode = LineTextureMode.Stretch;
                l.alignment = LineAlignment.View; l.widthMultiplier = 0.02f; l.numCornerVertices = 0; l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; l.receiveShadows = false; l.enabled = false;
                g.links.Add(new Link { a = ts[k - 1], b = ts[k], l = l, m = lm });
            }
            return g;
        }
        public int Count => links.Count;
        /// <summary>开场：第 i 道链在 0.35 秒里从前一座塔“长”到后一座</summary>
        public void LightLink(int i) { if (i < links.Count && links[i].lit < 0) { links[i].lit = 0; MonsterAudio.Play("sfx_shield", MonsterGame.TopOf(links[i].b), 0.4f, 1.1f + i * 0.08f); } }
        public void LightAll() { foreach (var l in links) if (l.lit < 0) l.lit = 1; }
        Vector3 Pt(Link k, float u, float t)
        {
            Vector3 a = MonsterGame.TopOf(k.a) + Vector3.up * 0.02f, b = MonsterGame.TopOf(k.b) + Vector3.up * 0.02f;
            var m = (a + b) * 0.5f + Vector3.up * (0.05f + 0.06f * Vector3.Distance(a, b));   // 往上拱一点（别像一道天线那么高）
            var p = (1 - u) * (1 - u) * a + 2 * u * (1 - u) * m + u * u * b;
            // 抖动：两头钉死，中间按噪声往两侧和上下晃（电弧感）
            float env = Mathf.Sin(u * Mathf.PI), j = 0.016f * env;
            var side = Vector3.Cross(b - a, Vector3.up).normalized;
            p += side * (Mathf.PerlinNoise(u * 6 + t * 7, 0.3f) - 0.5f) * 2 * j + Vector3.up * (Mathf.PerlinNoise(u * 6 - t * 6, 1.7f) - 0.5f) * 2 * j;
            return p;
        }
        void Update()
        {
            if (view == null || view.game == null) return;
            float dt = view.paused ? 0 : Time.deltaTime, t = Time.time;
            foreach (var k in links)
            {
                if (k.dead) continue;
                if (k.lit < 0) { k.l.enabled = false; continue; }
                if (k.lit < 1) k.lit = Mathf.Min(1, k.lit + Time.deltaTime / 0.35f);
                if (k.brk < 0 && k.a.h <= 0)
                {
                    k.brk = 0; var mid = Pt(k, 0.5f, t);
                    view.Sparks(mid, 14, new Color(0.6f, 0.95f, 1f), 0.35f); view.Sparks(mid, 8, new Color(1f, 0.4f, 0.85f), 0.25f);
                    MonsterAudio.Play("sfx_twang", mid, 0.6f, 1.3f); MonsterAudio.Play("sfx_shield", mid, 0.5f, 0.6f);
                    if (screen) screen.Glitch();
                }
                // 断开：两截各自往自己那头缩（u 区间 [0, 0.5·(1−s)] 和 [0.5 + 0.5·s, 1]），同时淡掉
                float s = k.brk < 0 ? 0 : Mathf.Clamp01((k.brk += dt) / 0.6f);
                if (s >= 1) { k.dead = true; k.l.enabled = false; continue; }
                k.l.enabled = true;
                float grow = k.lit, gap = s;
                for (int i = 0; i < N; i++)
                {
                    float u = i / (float)(N - 1);
                    float uu = s > 0 ? (u < 0.5f ? u * (1 - gap) : 1 - (1 - u) * (1 - gap)) : u * grow;
                    k.l.SetPosition(i, Pt(k, uu, t));
                }
                float pulse = 0.75f + 0.25f * Mathf.Sin(t * 5 + k.GetHashCode() % 7);
                var c = Color.Lerp(new Color(0.35f, 0.9f, 1f), new Color(1f, 0.35f, 0.85f), 0.5f + 0.5f * Mathf.Sin(t * 1.3f)) * (pulse * (1 - s));
                k.m.SetColor("_Color", c * 1.6f);   // CityGlowAdd 只认 _Color（不吃顶点色）
                k.l.widthMultiplier = 0.02f * (1 - 0.5f * s);
            }
        }
        void OnDestroy() { if (mat) Destroy(mat); foreach (var k in links) if (k.m) Destroy(k.m); }
    }

    /// <summary>4-1：总部大屏开机插播紧急广播 → 电网一节一节接通（塔顶之间的能量链依次亮起）</summary>
    public class BroadcastOpen : VrEntry.IOpening
    {
        HqScreen scr; VrChain chain; int step;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f)
        {
            scr = VrHq.Build(builder);
            if (VrLevels.Cur.chain && view) chain = VrChain.Make(view, scr);
        }
        public void Tick(float t, bool quick)
        {
            float k = quick ? 0.25f : 1f;
            if (step == 0 && t > 3.8f * k) { step = 1; scr?.Show("霓虹动力", "紧急广播", NeonKit.Pink); if (!quick) MonsterAudio.Voice("vr9_hq", true); }
            if (step == 1 && t > 5.0f * k) { step = 2; scr?.Show("电网合闸", "全城封印塔已串联", NeonKit.Cyan); }
            if (step >= 2 && chain && t > 5.4f * k) { int want = Mathf.FloorToInt((t - 5.4f * k) / (0.45f * k)) + 1; for (int i = 0; i < Mathf.Min(want, chain.Count); i++) chain.LightLink(i); }
        }
        public void End() { if (chain) chain.LightAll(); if (scr) scr.Show("霓虹动力", "守住电网", NeonKit.Pink); }
    }

    /// <summary>4-2：大屏切成红色警报“卫队出动” —— 开打后两台机甲按原规则先在落点打靶标预警、再空降</summary>
    public class AirdropOpen : VrEntry.IOpening
    {
        HqScreen scr; int step;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f) { scr = VrHq.Build(builder); }
        public void Tick(float t, bool quick)
        {
            float k = quick ? 0.25f : 1f;
            if (step == 0 && t > 3.6f * k) { step = 1; scr?.Show("霓虹动力", "安保系统启动", NeonKit.Cyan); }
            if (step == 1 && t > 5.2f * k) { step = 2; scr?.Show("警告", "卫队出动", new Color(1f, 0.3f, 0.3f), true); if (!quick) { MonsterAudio.Play("sfx_incoming", Camera.main ? Camera.main.transform.position : Vector3.zero, 0.45f, 0.8f); MonsterAudio.Voice("vr10_mech", true); } }
        }
        public void End() { }
    }

    /// <summary>
    /// 12-18 总部大型六边形能量护盾 + 防御塔供能连线：
    ///   · 场上仍有任意防御塔立着时，护盾完整保护总部，每座活着的防御塔顶都拉一道弧光能量线连向总部护盾顶环；
    ///   · 每拆一座塔：对应连线从中间崩断迸火花并向两端收回（0.55s），护盾剧烈闪烁并随剩余塔数变弱，总部大屏花屏一次；
    ///   · 最后一座塔倒下：护盾进入 0.65s 过载预警（急闪 + 电流火花）→ 轰然碎裂成青粉碎晶 + 冲击波环 + 震屏，开放总部可拆！
    /// </summary>
    public class VrHqShield : MonoBehaviour
    {
        class Tether { public Building tw; public LineRenderer l; public Material m; public float brk = -1; public bool dead; }
        readonly List<Tether> tethers = new();
        GameView view; Building hq; HqScreen screen;
        GameObject dome; Material domeMat, lineBaseMat; static Texture2D glowTex;
        Vector3 basePos; float sw, h, hitFlash, warnT = -1, sparkCd;
        int totalTowers, lastAlive = -1; bool shattered;
        const int Seg = 24;

        public static VrHqShield Make(Transform parent, GameView view, Building hq, HqScreen screen, Vector3 basePos, float sw, float h)
        {
            var go = new GameObject("VrHqShield"); go.transform.SetParent(parent, false);
            var s = go.AddComponent<VrHqShield>();
            s.view = view; s.hq = hq; s.screen = screen; s.basePos = basePos; s.sw = sw; s.h = h;
            // 12-19 微收护盾宽至 2.02× 避免 4-1 烟囱边缘擦穿；5-2 终极决战切换为猩红紫金过载能量护盾，与 4-2 明显拉开层次
            bool isSummit = VrLevels.On && VrLevels.Cur != null && VrLevels.Cur.id == "5-2";
            s.dome = new GameObject("HqDome"); s.dome.transform.SetParent(go.transform, false);
            s.dome.transform.position = basePos;
            s.dome.transform.rotation = Quaternion.Euler(0, 22.5f, 0);
            s.dome.transform.localScale = new Vector3(sw * 2.02f, h * 1.10f, sw * 2.02f);
            s.dome.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Cylinder(8, 0.94f);
            s.domeMat = new Material(Shader.Find("Monster/SealShield")) { name = "hq_shield" };
            var shieldTint = isSummit ? new Color(1f, 0.24f, 0.62f, 1f) * 1.55f : new Color(0.28f, 0.92f, 1f, 1f) * 1.45f;
            s.domeMat.SetColor("_Color", shieldTint);
            s.domeMat.SetFloat("_GroundY", basePos.y);
            s.domeMat.SetFloat("_HexScale", 14f);
            s.domeMat.SetFloat("_Alpha", 0.92f);
            var mr = s.dome.AddComponent<MeshRenderer>(); mr.sharedMaterial = s.domeMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;

            if (!glowTex)
            {
                glowTex = new Texture2D(4, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "hq_tether_glow" };
                for (int y = 0; y < 32; y++) { float d = Mathf.Abs(y - 15.5f) / 15.5f; float a = Mathf.Pow(1f - d, 1.6f); for (int x = 0; x < 4; x++) glowTex.SetPixel(x, y, new Color(1, 1, 1, a)); }
                glowTex.Apply();
            }
            s.lineBaseMat = new Material(Shader.Find("Monster/CityGlowAdd")) { name = "hq_tether" };
            s.lineBaseMat.SetTexture("_BaseMap", glowTex); s.lineBaseMat.SetVector("_Blackout", Vector4.zero);
            var ts = view.game.city.towers;
            s.totalTowers = Mathf.Max(1, ts.Count); s.lastAlive = ts.Count;
            for (int i = 0; i < ts.Count; i++)
            {
                var lgo = new GameObject("HqTether_" + i); lgo.transform.SetParent(go.transform, false);
                var lm = new Material(s.lineBaseMat) { name = "hq_tether_" + i };
                var lr = lgo.AddComponent<LineRenderer>();
                lr.sharedMaterial = lm; lr.positionCount = Seg; lr.useWorldSpace = true; lr.textureMode = LineTextureMode.Stretch;
                lr.alignment = LineAlignment.View; lr.widthMultiplier = 0.016f; lr.numCornerVertices = 0;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                s.tethers.Add(new Tether { tw = ts[i], l = lr, m = lm });
            }
            return s;
        }

        public void PulseHit(Vector3 pos)
        {
            hitFlash = 1f;
            if (domeMat) domeMat.SetFloat("_Hit", 1f);
            if (screen) screen.Glitch();
        }

        Vector3 TetherPt(Building tw, float u, float t)
        {
            Vector3 a = MonsterGame.TopOf(tw) + Vector3.up * 0.02f;
            Vector3 b = basePos + Vector3.up * (h * 0.86f);
            float dist = Vector3.Distance(a, b);
            Vector3 mid = (a + b) * 0.5f + Vector3.up * (0.08f + dist * 0.14f);
            Vector3 p = (1 - u) * (1 - u) * a + 2 * u * (1 - u) * mid + u * u * b;
            float env = Mathf.Sin(u * Mathf.PI), amp = 0.012f * env;
            var side = Vector3.Cross(b - a, Vector3.up).normalized;
            p += side * (Mathf.PerlinNoise(u * 5f + t * 6f, tw.id * 0.37f) - 0.5f) * 2f * amp;
            p += Vector3.up * (Mathf.PerlinNoise(u * 5f - t * 5f, tw.id * 0.71f) - 0.5f) * 2f * amp;
            return p;
        }

        void Update()
        {
            if (view == null || view.game == null || hq == null) return;
            float dt = view.paused ? 0 : Time.deltaTime, t = Time.time;
            int alive = 0;
            foreach (var k in tethers)
            {
                if (k.tw.h > 0) alive++;
                if (k.dead) continue;
                if (k.brk < 0 && k.tw.h <= 0)
                {
                    k.brk = 0;
                    var mid = TetherPt(k.tw, 0.5f, t);
                    view.Sparks(mid, 16, new Color(0.45f, 0.95f, 1f), 0.42f);
                    view.Sparks(basePos + Vector3.up * (h * 0.84f), 12, new Color(1f, 0.42f, 0.85f), 0.35f);
                    MonsterAudio.Play("sfx_twang", mid, 0.65f, 1.15f);
                    hitFlash = 1f;
                    if (screen) screen.Glitch();
                }
                float s = k.brk < 0 ? 0 : Mathf.Clamp01((k.brk += dt) / 0.55f);
                if (s >= 1f) { k.dead = true; k.l.enabled = false; continue; }
                k.l.enabled = true;
                for (int i = 0; i < Seg; i++)
                {
                    float u = i / (float)(Seg - 1);
                    float uu = s > 0 ? (u < 0.5f ? u * (1f - s) : 1f - (1f - u) * (1f - s)) : u;
                    k.l.SetPosition(i, TetherPt(k.tw, uu, t));
                }
                float flow = 0.72f + 0.28f * Mathf.Sin(t * 5.5f + k.tw.id);
                var col = Color.Lerp(new Color(0.25f, 0.92f, 1f), new Color(1f, 0.38f, 0.85f), 0.45f + 0.45f * Mathf.Sin(t * 1.6f + k.tw.id));
                k.m.SetColor("_Color", col * (1.45f * flow * (1f - s)));
                k.l.widthMultiplier = 0.016f * (1f - 0.5f * s);
            }

            if (alive < lastAlive) lastAlive = alive;
            if (shattered) return;

            if (alive == 0)
            {
                if (warnT < 0)
                {
                    warnT = 0;
                    MonsterAudio.Play("sfx_shield", basePos + Vector3.up * h * 0.5f, 0.9f, 1.35f);
                    if (screen) screen.Glitch();
                }
                warnT += dt;
                // 0.65 秒过载预警：急促闪烁 + 高频火花迸发
                float flick = Mathf.Sin(warnT * 55f) > 0 ? 1.85f : 0.35f;
                if (domeMat)
                {
                    domeMat.SetFloat("_Hit", 0.5f + 0.5f * Mathf.Sin(warnT * 42f));
                    domeMat.SetColor("_Color", Color.Lerp(new Color(0.35f, 0.95f, 1f), new Color(1f, 0.35f, 0.78f), warnT / 0.65f) * flick);
                }
                sparkCd -= dt;
                if (sparkCd <= 0)
                {
                    sparkCd = 0.09f;
                    var sp = basePos + new Vector3(Random.Range(-sw * 0.55f, sw * 0.55f), Random.Range(0.15f, h * 0.95f), Random.Range(-sw * 0.55f, sw * 0.55f));
                    view.Sparks(sp, 8, new Color(0.55f, 0.95f, 1f), 0.35f);
                }
                if (warnT >= 0.65f)
                {
                    shattered = true;
                    if (dome) dome.SetActive(false);
                    view.BurstHqShield(basePos, sw, h);
                    if (screen) screen.Show("警告", "护盾失守", new Color(1f, 0.25f, 0.25f), true);
                }
                return;
            }

            // 常态护盾随剩余防御塔数量平滑变弱，直观反馈“还差几座塔”；12-19 5-2 终极决战专属猩红紫金过载色
            if (hitFlash > 0) hitFlash = Mathf.Max(0, hitFlash - dt * 2.6f);
            float ratio = Mathf.Clamp01((float)alive / totalTowers);
            float strength = Mathf.Lerp(0.75f, 1.55f, ratio) + hitFlash * 0.8f;
            bool isSummit = VrLevels.On && VrLevels.Cur != null && VrLevels.Cur.id == "5-2";
            var baseCol = isSummit
                ? Color.Lerp(new Color(1f, 0.72f, 0.25f), new Color(1f, 0.22f, 0.58f), ratio)
                : Color.Lerp(new Color(1f, 0.42f, 0.85f), new Color(0.28f, 0.92f, 1f), ratio);
            if (domeMat)
            {
                domeMat.SetColor("_Color", baseCol * strength);
                domeMat.SetFloat("_Hit", hitFlash);
            }
        }

        void OnDestroy()
        {
            if (domeMat) Destroy(domeMat);
            if (lineBaseMat) Destroy(lineBaseMat);
            foreach (var k in tethers) if (k.m) Destroy(k.m);
        }
    }
}
