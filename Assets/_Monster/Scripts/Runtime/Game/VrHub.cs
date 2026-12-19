// 12-15 VR 场景三「霓虹枢纽」的场景件摆放：按关卡的 elev 类型摆高架（VrElevated）/ 轻轨 / 总站。
//   坐标一律玩家视角（x 右、y 前，米），街区间距 0.6、马路中线在 ±0.3、±0.9、±1.5……
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public static class VrHub
    {
        public const float P = 0.6f;
        /// <summary>玩家视角平面坐标落在哪个空出来的街区里（Def.clear，玩家视角街区坐标）</summary>
        public static bool InClear(Vector2 p)
        {
            var d = VrLevels.All[Mathf.Clamp(VrLevels.Current, 0, VrLevels.All.Length - 1)];
            if (d.clear == null) return false;
            int mid = d.blocks / 2, bx = Mathf.RoundToInt(p.x / P) + mid, by = Mathf.RoundToInt(p.y / P) + mid;
            float ox = Mathf.Abs(p.x - (bx - mid) * P), oy = Mathf.Abs(p.y - (by - mid) * P);
            if (ox > 0.19f || oy > 0.19f) return false;   // 街区 0.4 见方，留 1cm 人行道
            foreach (var c in d.clear) if (c.x == bx && c.y == by) return true;
            return false;
        }

        public static List<VrElevated> Build(CityBuilder builder, GameView view, string kind, bool lit)
        {
            var list = new List<VrElevated>();
            if (builder == null || view == null) return list;
            if (kind == "interchange")
            {
                // 12-18 五岔路口多层立体大立交（双低层横线 + 双高层纵线 + 东西双大半径丝滑互通匝道，全可拆）：
                // 1) 北低层：正前方 y = 0.9，离地 0.15，东西两端为双互通匝道留平直并道口
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec
                {
                    name = "Low",
                    ctl = new[] { new Vector3(-2.7f, 0.9f, 0.15f), new Vector3(2.7f, 0.9f, 0.15f) },
                    open = new[]
                    {
                        new VrElevated.Open { a = new Vector2(2.26f, 0.9f), b = new Vector2(2.58f, 0.9f), toward = new Vector2(2.42f, 1.2f) },
                        new VrElevated.Open { a = new Vector2(-2.58f, 0.9f), b = new Vector2(-2.26f, 0.9f), toward = new Vector2(-2.42f, 1.2f) },
                    }
                }, lit, InClear));
                // 2) 南低层外环：身后 y = -0.9，离地 0.15，左右纵贯，让玩家四周都有立交穿梭
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec
                {
                    name = "LowS",
                    ctl = new[] { new Vector3(-2.7f, -0.9f, 0.15f), new Vector3(2.7f, -0.9f, 0.15f) },
                }, lit, InClear));
                // 3) 东高层：右手 x = 0.9，离地 0.28，南北纵贯跨过高低层
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec
                {
                    name = "High",
                    ctl = new[] { new Vector3(0.9f, -2.7f, 0.28f), new Vector3(0.9f, 2.7f, 0.28f) },
                    open = new[] { new VrElevated.Open { a = new Vector2(0.9f, 1.50f), b = new Vector2(0.9f, 1.82f), toward = new Vector2(1.2f, 1.65f) } }
                }, lit, InClear));
                // 4) 西高层：左手 x = -0.9，离地 0.28，南北纵贯与东高层左右合围
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec
                {
                    name = "HighW",
                    ctl = new[] { new Vector3(-0.9f, -2.7f, 0.28f), new Vector3(-0.9f, 2.7f, 0.28f) },
                    open = new[] { new VrElevated.Open { a = new Vector2(-0.9f, 1.50f), b = new Vector2(-0.9f, 1.82f), toward = new Vector2(-1.2f, 1.65f) } }
                }, lit, InClear));

                // 5) 东互通匝道：并道段与爬坡段、大半径平弯段严格分离（消除 S 形急扭与灯带断口）
                const float RY = 0.9f + 0.21f;   // 1.11，正好贴合主线外缘
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec
                {
                    name = "Ramp", cars = false, extendStart = false, extendEnd = false, fillet = 0.34f, filletMax = 0.92f, taper0 = 0.30f, taper1 = 0.30f,
                    ctl = new[]
                    {
                        new Vector3(2.58f, RY, 0.15f), new Vector3(2.26f, RY, 0.15f),
                        new Vector3(1.52f, RY, 0.28f), new Vector3(RY, RY, 0.28f),
                        new Vector3(RY, 1.50f, 0.28f), new Vector3(RY, 1.82f, 0.28f)
                    },
                    open = new[]
                    {
                        new VrElevated.Open { a = new Vector2(2.24f, RY), b = new Vector2(2.60f, RY), toward = new Vector2(2.42f, 0.9f) },
                        new VrElevated.Open { a = new Vector2(RY, 1.48f), b = new Vector2(RY, 1.84f), toward = new Vector2(0.9f, 1.65f) },
                    },
                }, lit, InClear));

                // 6) 西互通匝道：对称连接北低层西侧与西高层，空街区 (2,6)(1,6)(0,6) 零穿楼
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec
                {
                    name = "RampW", cars = false, extendStart = false, extendEnd = false, fillet = 0.34f, filletMax = 0.92f, taper0 = 0.30f, taper1 = 0.30f,
                    ctl = new[]
                    {
                        new Vector3(-2.58f, RY, 0.15f), new Vector3(-2.26f, RY, 0.15f),
                        new Vector3(-1.52f, RY, 0.28f), new Vector3(-RY, RY, 0.28f),
                        new Vector3(-RY, 1.50f, 0.28f), new Vector3(-RY, 1.82f, 0.28f)
                    },
                    open = new[]
                    {
                        new VrElevated.Open { a = new Vector2(-2.60f, RY), b = new Vector2(-2.24f, RY), toward = new Vector2(-2.42f, 0.9f) },
                        new VrElevated.Open { a = new Vector2(-RY, 1.48f), b = new Vector2(-RY, 1.84f), toward = new Vector2(-0.9f, 1.65f) },
                    },
                }, lit, InClear));
            }
            else if (kind == "rail")
            {
                // 主线：正前方 y = 0.3 那条马路上空，离地 0.14（站着伸手正好够到车厢），左右伸到地平线
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec { name = "Rail", kind = "rail", ctl = new[] { new Vector3(-2.7f, 0.3f, 0.14f), new Vector3(2.7f, 0.3f, 0.14f) } }, lit, InClear));
                // 副线：左手 x = -0.9 那条马路上空，离地 0.26，前后伸到地平线，在左前方从主线（车顶约 0.2）头顶跨过
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec { name = "Rail2", kind = "rail", ctl = new[] { new Vector3(-0.9f, -2.7f, 0.26f), new Vector3(-0.9f, 2.7f, 0.26f) } }, lit, InClear));
            }
            else if (kind == "terminal")
            {
                // 轻轨穿过总站大厅：前方 y = 1.5 那条马路上空，离地 0.14，左右伸到地平线
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec { name = "Rail", kind = "rail", ctl = new[] { new Vector3(-2.7f, 1.5f, 0.14f), new Vector3(2.7f, 1.5f, 0.14f) } }, lit, InClear));
                // 进城高架：从正前方地平线沿 x = 1.5 那条马路过来（离地 0.3，从轻轨头顶跨过），在右前方空街区里拐进 x = 1.2 一列、一路降到 (6,5) 街区落地 —— 开场车队就从这儿下来
                list.Add(VrElevated.Build(builder, view, new VrElevated.Spec
                {
                    name = "Flyover", cars = false, extendEnd = false, fillet = 0.16f,
                    ctl = new[] { new Vector3(1.5f, 2.7f, 0.3f), new Vector3(1.5f, 1.78f, 0.3f), new Vector3(1.2f, 1.48f, 0.26f), new Vector3(1.2f, 0.4f, 0.004f) },   // 12-17 用户（图 2）：原来终点桥面沉到地下 2.4cm、停在广场里 → 桥面顶在路边那条线上正好落到地面，接上 y = 0.3 那条马路
                }, lit, InClear));
                VrTerminal.Build(builder, lit);
            }
            return list;
        }
    }

    /// <summary>
    /// 3-3 霓虹总站：轻轨穿堂而过的拱顶大厅（玩家视角 x ∈ ±0.68、y ∈ 1.1～1.9，占 (3..5, 6..7) 六块空街区）。
    ///   做法照真实的铁路站棚：两排柱子 + 檐口大梁托着一榀榀钢拱（每 0.17m 一榀），拱之间铺深色玻璃、纵向檩条分格；
    ///   两头山墙是扇形玻璃窗（屋里的灯透出来），窗下敞开让列车进出；中间两条站台高架在马路上空（地面车照常从底下过）。
    ///   柱子都落在街区里、不落在马路上
    /// </summary>
    public static class VrTerminal
    {
        public const float X0 = -0.68f, X1 = 0.68f, Y0 = 1.1f, Y1 = 1.9f, YC = 1.5f, HS = 0.24f, HP = 0.5f;
        static Vector3 C, R, F;
        static Vector3 W(float x, float y, float h) => C + R * x + F * y + Vector3.up * h;
        /// <summary>拱上一点：u 0 → 1 从近侧檐口翻到远侧檐口</summary>
        static Vector3 Arch(float x, float u) { float a = Mathf.PI * u; return W(x, YC - Mathf.Cos(a) * (Y1 - Y0) * 0.5f, HS + Mathf.Sin(a) * (HP - HS)); }
        public static bool InHall(Vector2 p, float pad) => p.x > X0 - pad && p.x < X1 + pad && p.y > Y0 - pad && p.y < Y1 + pad;
        static Texture2D termGlassTex, termGlassEmis;
        /// <summary>12-18 专用火车总站钢结构玻璃拱顶贴图（彻底告别借用写字楼窗户贴图）：清爽深蓝灰钢化玻璃格 + 冷银铝框 + 柔和天窗内光</summary>
        static void EnsureTerminalGlass(out Material litGlass, out Material darkGlass, out Material steelMat)
        {
            if (!termGlassTex)
            {
                const int N = 256;
                termGlassTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "terminal_roof_glass", wrapMode = TextureWrapMode.Repeat };
                termGlassEmis = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "terminal_roof_emis", wrapMode = TextureWrapMode.Repeat };
                var px = new Color[N * N]; var em = new Color[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        // 4×4 均匀现代玻璃幕墙格 + 细铝框（绝不画办公窗帘/隔层）
                        int gx = x % 64, gy = y % 64;
                        bool frame = gx < 4 || gx >= 60 || gy < 4 || gy >= 60;
                        bool sub = (gx == 32 || gy == 32);
                        float u = gx / 64f, v = gy / 64f;
                        if (frame)
                        {
                            px[y * N + x] = new Color(0.24f, 0.28f, 0.34f, 1f);
                            em[y * N + x] = Color.black;
                        }
                        else if (sub)
                        {
                            px[y * N + x] = new Color(0.18f, 0.22f, 0.28f, 1f);
                            em[y * N + x] = Color.black;
                        }
                        else
                        {
                            // 12-19 提亮深蓝灰钢化玻璃并强化站厅内透暖琥珀光，彻底消除 3-3 东站拱顶黑铁锅感
                            float diag = Mathf.Exp(-Mathf.Pow((u + v - 0.95f) * 3.8f, 2f));
                            var gCol = Color.Lerp(new Color(0.14f, 0.21f, 0.33f), new Color(0.28f, 0.40f, 0.56f), v * 0.55f + diag * 0.45f);
                            px[y * N + x] = gCol;
                            float inner = (1f - Mathf.Abs(u - 0.5f) * 1.2f) * (1f - Mathf.Abs(v - 0.5f) * 1.2f);
                            em[y * N + x] = new Color(1.0f, 0.86f, 0.62f) * Mathf.Clamp01(0.25f + inner * 0.75f);
                        }
                    }
                termGlassTex.SetPixels(px); termGlassTex.Apply(true);
                termGlassEmis.SetPixels(em); termGlassEmis.Apply(true);
            }
            var sh = Shader.Find("Monster/CityToon");
            litGlass = new Material(sh) { name = "terminal_glass_lit", enableInstancing = true };
            litGlass.SetTexture("_BaseMap", termGlassTex);
            litGlass.SetTexture("_EmissionMap", termGlassEmis);
            litGlass.SetColor("_BaseColor", Color.white);
            litGlass.SetColor("_EmissionColor", new Color(1.65f, 1.32f, 0.92f, 1f));
            litGlass.SetFloat("_NightGlow", 1.18f);
            litGlass.SetFloat("_RandomLit", 0f);
            litGlass.SetFloat("_OutlineWidth", 0f);
            litGlass.SetShaderPassEnabled("SRPDefaultUnlit", false);

            darkGlass = new Material(litGlass) { name = "terminal_glass_dark" };
            darkGlass.SetFloat("_NightGlow", 0.48f);
            darkGlass.SetColor("_BaseColor", new Color(0.86f, 0.92f, 1.0f, 1f));
            darkGlass.SetColor("_EmissionColor", new Color(0.75f, 0.88f, 1.15f, 1f));

            steelMat = new Material(sh) { name = "terminal_steel", enableInstancing = true };
            steelMat.SetColor("_BaseColor", new Color(0.32f, 0.36f, 0.42f, 1f));
            steelMat.SetFloat("_NightGlow", 0f);
            steelMat.SetFloat("_OutlineWidth", 0.0018f);
        }

        public static GameObject Build(CityBuilder builder, bool lit)
        {
            var g = Object.FindAnyObjectByType<GameView>(); var z = g && g.game != null && g.game.city.zones.Count > 0 ? g.game.city.zones[0] : null;
            if (z == null) return null;
            C = z.Center; R = VrLevels.Right; F = VrLevels.Front;
            VrElevated.EnsureMats();
            var mb = new VrElevated.MB(); var glassLitMb = new VrElevated.MB(); var led = new VrElevated.MB(); var pal = new VrElevated.MB(); var dk = new VrElevated.MB();
            // 12-18 彻底替换为专用火车总站钢结构 + 幕墙玻璃拱顶材质（绝不借用写字楼办公窗贴图！）
            EnsureTerminalGlass(out var hallGlassLit, out var hallDark, out _);
            // 玻璃面走全幅 [0,1] 贴图平铺；钢柱/钢拱/站台保持多色分层调色板（白漆柱、深灰梁、钢灰拱肋、浅灰站台）
            glassLitMb.atlas = _ => new Rect(0, 0, 1, 1); glassLitMb.glass = _ => true;
            dk.atlas = _ => new Rect(0, 0, 1, 1); dk.glass = _ => true;
            var q = Quaternion.LookRotation(F, Vector3.up);   // 本地 x = 右、z = 前
            float[] colX = { -0.68f, -0.52f, -0.08f, 0.08f, 0.52f, 0.68f };   // 马路在 x = ±0.3（±0.1 宽），柱子都躲开
            foreach (float x in colX) foreach (float y in new[] { Y0, Y1 })
            {
                mb.Box(W(x, y, 0), q, new Vector3(0.03f, 0.006f, 0.03f), VrElevated.CConcD);              // 柱础
                mb.Box(W(x, y, 0), q, new Vector3(0.018f, HS - 0.012f, 0.018f), VrElevated.CPaint);       // 柱身（白漆钢柱）
                mb.Box(W(x, y, HS - 0.03f), q, new Vector3(0.024f, 0.018f, 0.03f), VrElevated.CSteel);    // 柱头托座
            }
            // 檐口大梁（跨过马路）+ 下沿青色灯带
            foreach (float y in new[] { Y0, Y1 })
            {
                foreach (var (xa, xb) in Segs(X0 - 0.03f, X1 + 0.03f))   // 12-17 长构件按可拆的段切开（一段塌了只掉这一截）
                {
                    mb.Beam(W(xa, y, HS - 0.006f), W(xb, y, HS - 0.006f), 0.026f, 0.026f, VrElevated.CConcD);
                    led.Beam(W(xa, y + (y < YC ? -0.0135f : 0.0135f), HS - 0.014f), W(xb, y + (y < YC ? -0.0135f : 0.0135f), HS - 0.014f), 0.002f, 0.004f, VrElevated.CLedCyan);
                }
            }
            // 钢拱：每 0.17m 一榀，每榀 16 段；拱脚一块三角托板
            const int NS = 16; var ribs = new List<float>();
            for (float x = X0; x <= X1 + 1e-3f; x += 0.17f) ribs.Add(x);
            foreach (float x in ribs)
            {
                for (int i = 0; i < NS; i++) mb.Beam(Arch(x, i / (float)NS), Arch(x, (i + 1) / (float)NS), 0.01f, 0.014f, VrElevated.CSteel);
                foreach (float y in new[] { Y0, Y1 }) mb.Box(W(x, y, HS - 0.002f), q, new Vector3(0.012f, 0.02f, 0.02f), VrElevated.CSteel);
            }
            // 玻璃屋面：相邻两榀之间按拱段铺深色玻璃（正反两面），纵向檩条 8 道分格；屋脊一道粉色灯带
            for (int k = 0; k + 1 < ribs.Count; k++)
                for (int i = 0; i < NS; i++)
                {
                    float u0 = i / (float)NS, u1 = (i + 1) / (float)NS;
                    Vector3 a = Arch(ribs[k], u0), b = Arch(ribs[k + 1], u0), c = Arch(ribs[k + 1], u1), d = Arch(ribs[k], u1);
                    var mid = (a + b + c + d) * 0.25f; var nOut = mid - (C + R * Vector3.Dot(mid - C, R) + F * YC + Vector3.up * HS); nOut.Normalize();
                    float lift = 0.003f; a += nOut * lift; b += nOut * lift; c += nOut * lift; d += nOut * lift;
                    int cell = (i >= 3 && i <= 12 && (i % 2 == 1 || (i >= 6 && i <= 9))) ? VrElevated.CGlass : VrElevated.CDark;   // 12-19 拱顶大片暖琥珀天窗透出站厅暖光，两侧通透钢蓝玻璃
                    (cell == VrElevated.CDark ? dk : glassLitMb).Quad(a, b, c, d, nOut, cell);
                }
            foreach (var (xa, xb) in Segs(X0, X1))
            {
                for (int i = 1; i < 8; i++) { float u = i / 8f; mb.Beam(Arch(xa, u), Arch(xb, u), 0.006f, 0.008f, VrElevated.CSteel); }
                led.Beam(Arch(xa, 0.5f) + Vector3.up * 0.008f, Arch(xb, 0.5f) + Vector3.up * 0.008f, 0.004f, 0.004f, VrElevated.CLedPink);
            }
            // 山墙：扇形玻璃窗（清爽幕墙玻璃分格）+ 放射窗棂 + 横楣；横楣以下敞开（列车进出）
            foreach (float x in new[] { X0, X1 })
            {
                float sx = x < 0 ? -1 : 1; var ctr = W(x, YC, HS); var nn = R * sx;
                for (int i = 0; i < NS; i++)
                {
                    var a = Arch(x, i / (float)NS); var b = Arch(x, (i + 1) / (float)NS);
                    var fb = i % 2 == 1 ? dk : glassLitMb;
                    int i0 = fb.Vert(ctr, nn, VrElevated.CGlass), i1 = fb.Vert(a, nn, VrElevated.CGlass), i2 = fb.Vert(b, nn, VrElevated.CGlass); fb.Tri(i0, i1, i2, nn);
                    int j0 = fb.Vert(ctr, -nn, VrElevated.CGlass), j1 = fb.Vert(a, -nn, VrElevated.CGlass), j2 = fb.Vert(b, -nn, VrElevated.CGlass); fb.Tri(j0, j1, j2, -nn);
                }
                for (int i = 1; i < 8; i++) mb.Beam(ctr + nn * 0.004f, Arch(x, i / 8f) + nn * 0.004f, 0.005f, 0.005f, VrElevated.CPaint);
                // 两道同心弧窗棂
                foreach (float rr in new[] { 0.45f, 0.75f })
                    for (int i = 0; i < NS; i++) mb.Beam(Vector3.Lerp(ctr, Arch(x, i / (float)NS), rr) + nn * 0.004f, Vector3.Lerp(ctr, Arch(x, (i + 1) / (float)NS), rr) + nn * 0.004f, 0.004f, 0.004f, VrElevated.CPaint);
                mb.Beam(W(x, Y0, HS - 0.004f) + nn * 0.004f, W(x, Y1, HS - 0.004f) + nn * 0.004f, 0.014f, 0.016f, VrElevated.CConcD);   // 横楣
            }
            // 站台：轨道两侧各一条，顶面和轨面齐平（0.142），白边 + 黄色安全线；站台下面的小墩也落在街区里
            foreach (float sd in new[] { -1f, 1f })
            {
                float yc = YC + sd * 0.205f;
                foreach (var (xa, xb) in Segs(X0, X1))
                {
                    mb.Box(W((xa + xb) * 0.5f, yc, 0.12f), q, new Vector3(xb - xa - 0.0005f, 0.022f, 0.19f), VrElevated.CConc);
                    pal.Box(W((xa + xb) * 0.5f, YC + sd * 0.116f, 0.142f), q, new Vector3(xb - xa - 0.0005f, 0.0012f, 0.008f), VrElevated.CYellow);
                }
                foreach (float x in colX) mb.Box(W(x, yc, 0), q, new Vector3(0.022f, 0.12f, 0.03f), VrElevated.CConc);
                // 站台灯柱 + 座椅
                for (float x = X0 + 0.085f; x < X1; x += 0.17f)
                {
                    var b0 = W(x, YC + sd * 0.25f, 0.142f);
                    mb.Box(b0, q, new Vector3(0.003f, 0.045f, 0.003f), VrElevated.CSteel);
                    led.Box(b0 + Vector3.up * 0.045f, q, new Vector3(0.012f, 0.003f, 0.006f), VrElevated.CLamp);
                    mb.Box(W(x + 0.04f, YC + sd * 0.25f, 0.142f), q, new Vector3(0.03f, 0.006f, 0.008f), VrElevated.CSteel);
                }
            }
            // 12-18 封闭站前石材广场台座 + 底层候车进站大厅实体（彻底告别大厅底下中空穿马路、私家车停进火车站厅底！）
            mb.Box(W(0, YC, 0), q, new Vector3(X1 - X0 + 0.14f, 0.012f, Y1 - Y0 + 0.16f), VrElevated.CConc);        // 抬高石材站前广场底板，盖住下方过路标线
            foreach (float xBay in new[] { -0.34f, 0.34f })
            {
                // 左右两座底层进站大厅玻璃立面 + 检票门廊（中间留出宽阔中央主进站广场）
                mb.Box(W(xBay, Y0 + 0.12f, 0.012f), q, new Vector3(0.46f, 0.108f, 0.22f), VrElevated.CConcD);
                glassLitMb.Box(W(xBay, Y0 + 0.008f, 0.020f), q, new Vector3(0.40f, 0.082f, 0.010f), VrElevated.CGlass);
                mb.Box(W(xBay, Y0 - 0.028f, 0.092f), q, new Vector3(0.48f, 0.012f, 0.068f), VrElevated.CSteel);     // 进站雨棚挑檐
                led.Box(W(xBay, Y0 - 0.062f, 0.094f), q, new Vector3(0.46f, 0.005f, 0.004f), VrElevated.CLamp);
            }
            // 中央主入口楼梯台阶 + 玻璃幕墙正厅
            mb.Box(W(0, Y0 + 0.14f, 0.012f), q, new Vector3(0.24f, 0.108f, 0.20f), VrElevated.CConcD);
            glassLitMb.Box(W(0, Y0 + 0.036f, 0.020f), q, new Vector3(0.20f, 0.086f, 0.010f), VrElevated.CGlass);
            for (int st = 0; st < 3; st++) mb.Box(W(0, Y0 - 0.03f - st * 0.018f, 0.012f), q, new Vector3(0.26f + st * 0.04f, 0.016f - st * 0.004f, 0.020f), VrElevated.CConc);
            // 清走站厅正下方及站前广场上的所有民用车，避免私家车停在火车站厅里
            var trs = builder.root.GetComponentsInChildren<Traffic>(true);
            foreach (var tr in trs)
                for (float xx = X0; xx <= X1; xx += 0.25f)
                    for (float yy = Y0; yy <= Y1; yy += 0.25f)
                        for (int k = 0; k < 6 && tr.TryTake(W(xx, yy, 0), 0.22f, out _, out _, out _); k++) { }

            var root = new GameObject("VrTerminal");
            void Add(VrElevated.MB m, string n, bool isLed, Material mat = null)
            {
                var go = new GameObject(n); go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m.Make("terminal_" + n);
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat ? mat : isLed && !lit ? VrElevated.DarkMat : VrElevated.LitMat;
                if (isLed) Leds.Add(r);
            }
            Leds.Clear(); Add(mb, "Hall", false); Add(pal, "Trim", false); Add(led, "Lights", true);
            if (!glassLitMb.Empty) Add(glassLitMb, "GlassLit", false, hallGlassLit);
            if (!dk.Empty) Add(dk, "GlassDark", false, hallDark);
            MakeBreakable(root, g);
            // 大厅底下的行道树拿掉（站台 0.12m 高，树冠会戳上来）
            builder.ClearTreesWhere((p, r) => { var v = new Vector2(Vector3.Dot(p - C, R), Vector3.Dot(p - C, F)); return InHall(v, r + 0.04f); });
            return root;
        }
        // 12-17 全可破坏：大厅沿轨道方向切成 4 段（每段约两榀拱 + 下面那截站台），每段 4 点血，能一段段拆；
        //   一段塌了压到邻段（2 点）和底下的车 / 街边的楼（连锁，限 3 层）。塌了的那段灯带也跟着灭
        const int NSeg = 4;
        /// <summary>把 [a, b] 按可拆分段的分界（X0 + k × 段长）切开</summary>
        static IEnumerable<(float, float)> Segs(float a, float b)
        {
            float L = (X1 - X0) / NSeg, x = a;
            for (int k = 1; k < NSeg; k++) { float cut = X0 + k * L; if (cut > x && cut < b) { yield return (x, cut); x = cut; } }
            yield return (x, b);
        }
        // 12-18 升级分结构破坏：按“上部玻璃钢构拱顶（4段）”与“下部站台及进站大厅（4段）”拆成 8 个独立结构块，
        // 每块先出立体裂痕再逐段坍塌（先砸裂并掀翻大拱顶玻璃钢架，露出底下站台轨道再继续拆！）
        static void MakeBreakable(GameObject root, GameView g)
        {
            float splitY = C.y + HS - 0.02f;
            int Key(Vector3 p)
            {
                int sx = Mathf.Clamp(Mathf.FloorToInt((Vector3.Dot(p - C, R) - X0) / ((X1 - X0) / NSeg)), 0, NSeg - 1);
                int layer = p.y >= splitY ? 1 : 0;   // 1 = 上部大玻璃拱顶钢架，0 = 下部站台与候车大厅
                return layer * NSeg + sx;
            }
            var bySeg = new Dictionary<int, List<Renderer>>();
            var leds = new List<MeshRenderer>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                bool isLed = Leds.Contains(r);
                foreach (var kv in Monster.Game.MeshSplit.Split(r, Key))
                {
                    if (!bySeg.TryGetValue(kv.Key, out var l)) bySeg[kv.Key] = l = new List<Renderer>();
                    l.Add(kv.Value); if (isLed) leds.Add(kv.Value);
                }
            }
            Leds.Clear(); Leds.AddRange(leds);
            var br = VrBreakable.Make("TerminalBreak", g, g ? g.builder : null, C.y);
            br.transform.SetParent(root.transform, true);
            foreach (var kv in bySeg)
            {
                bool isRoof = kv.Key >= NSeg;
                var pc = br.Add((isRoof ? "ArchRoof_" : "HallBase_") + (kv.Key % NSeg), kv.Value, isRoof ? 3 : 4, isRoof ? new Color(0.42f, 0.52f, 0.62f) : new Color(0.54f, 0.54f, 0.58f));
                if (pc != null) pc.solid = isRoof ? 0.18f : 0.45f;
            }
            br.Done();
        }
        public static readonly List<MeshRenderer> Leds = new();
        public static void SetLit(bool on) { foreach (var r in Leds) if (r) r.sharedMaterial = on ? VrElevated.LitMat : VrElevated.DarkMat; }
    }

    /// <summary>
    /// 3-3：追兵车队进城 —— 前方地平线一声汽笛，一列军车（警车开道、装甲车、坦克）从雾里沿进城高架冲过来，
    ///   在右前方顺着匝道一路降到地面，下了匝道分头开到各自的路口停住；开打时原地交给追兵 AI（和 1-2 警车封街同一套交接）
    /// </summary>
    public class ConvoyOpen : VrEntry.IOpening
    {
        class Car { public Enemy e; public readonly List<Vector3> path = new(); public readonly List<float> cum = new(); public float delay; public int ia, jb; }
        readonly List<Car> cars = new(); readonly List<PoliceGlow> glows = new();
        List<VrElevated> lines; MonsterGame game; Zone z; List<float> na, nb; bool horn, landed; float v = 1.6f;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f)
        {
            lines = VrHub.Build(builder, view, VrLevels.Cur.elev, false); VrTerminal.SetLit(false);
            game = view ? view.game : null; if (game == null || city.zones.Count == 0) return;
            VrElevated fly = null; foreach (var l in lines) if (l && l.name.EndsWith("Flyover")) fly = l;
            if (!fly) return;
            z = city.zones[0]; (na, nb) = CityLayout.Intersections(z);
            Vector3 Wp(float x, float y) => c + r * x + f * y;
            (int, int) Node(Vector3 w)
            {
                int bi = 0, bj = 0; float bd = float.MaxValue;
                for (int i = 0; i < na.Count; i++) for (int j = 0; j < nb.Count; j++) { float d = (z.Point(na[i], nb[j]) - w).sqrMagnitude; if (d < bd) { bd = d; bi = i; bj = j; } }
                return (bi, bj);
            }
            string[] kinds = { "police", "apc", "tank", "apc" };
            // 下了匝道（x = 1.2 落到 y = 0.3 那条路）：第 0、2 辆往左开（朝玩家这边）、第 1、3 辆往右；先走的停得远
            Vector2[] stop = { new(0.3f, 0.3f), new(2.1f, 0.3f), new(0.9f, 0.3f), new(1.5f, 0.3f) };
            float L = fly.Length;
            for (int k = 0; k < kinds.Length; k++)
            {
                var e = Enemies.Spawn(game, kinds[k], z); if (e == null) continue;
                var car = new Car { e = e, delay = k * 0.17f };
                // 高架段：从落地点往回 7.5m 起（开场时雾还没退，车从雾里冲出来），沿右侧车道
                for (float s = Mathf.Max(0, L - 7.5f); s < L; s += 0.05f) car.path.Add(fly.PointAt(s) + fly.LatAtS(s) * 0.05f);
                car.path.Add(fly.PointAt(L) + fly.LatAtS(L) * 0.05f);
                car.path.Add(Wp(1.2f, 0.33f) + Vector3.up * 0.004f);
                var (ia, jb) = Node(Wp(stop[k].x, stop[k].y)); car.ia = ia; car.jb = jb;
                car.path.Add(z.Point(na[ia], nb[jb], 0.004f));
                float acc = 0; car.cum.Add(0); for (int i = 1; i < car.path.Count; i++) { acc += Vector3.Distance(car.path[i - 1], car.path[i]); car.cum.Add(acc); }
                e.cd = 1e9f; e.pos = car.path[0]; e.fwd = (car.path[1] - car.path[0]).normalized; e.up = Vector3.up;
                if (kinds[k] == "police") glows.Add(PoliceGlow.Make(e, z.cell * 0.85f, k));
                cars.Add(car);
                // 下匝道以后要走的那段路上的民用车先挪走
                var trs = builder.root.GetComponentsInChildren<Traffic>(true);
                for (int i = car.path.Count - 3; i + 1 < car.path.Count; i++)
                    for (float t = 0; t <= 1; t += 0.1f) { var p = Vector3.Lerp(car.path[i], car.path[i + 1], t); foreach (var tr in trs) for (int gN = 0; gN < 3 && tr.TryTake(p, z.cell * 0.75f, out _, out _, out _); gN++) { } }
            }
            Debug.Log($"[怪兽][VR] 开场·车队进城：{cars.Count} 辆");
        }
        Vector3 At(Car c, float d, out Vector3 dir)
        {
            int i = 1; while (i < c.cum.Count - 1 && c.cum[i] < d) i++;
            float seg = c.cum[i] - c.cum[i - 1]; float u = seg > 1e-6f ? Mathf.Clamp01((d - c.cum[i - 1]) / seg) : 1;
            dir = (c.path[i] - c.path[i - 1]).normalized;
            return Vector3.Lerp(c.path[i - 1], c.path[i], u);
        }
        public void Tick(float t, bool quick)
        {
            float t0 = quick ? 0.15f : 1.8f, vv = quick ? 4.2f : v;   // 全版 1.8 秒起步，最后一辆约 7.9 秒停稳（8.2 秒开打交接）
            if (!horn && !quick && t > t0 - 0.9f) { horn = true; var cam = Camera.main ? Camera.main.transform.position : Vector3.zero; MonsterAudio.Play("sfx_horn", cam + VrLevels.Front * 2.5f + VrLevels.Right * 1.5f, 0.55f, 0.62f); }
            foreach (var c in cars)
            {
                if (c.e == null || c.e.dead) continue;
                float Lk = c.cum[c.cum.Count - 1], tau = t - t0 - c.delay; if (tau < 0) { c.e.pos = c.path[0]; continue; }
                // 匀速开，最后 0.25m 匀减速停住（接缝处速度连续）
                float brake = 0.25f, tau1 = (Lk - brake) / vv, d = tau < tau1 ? vv * tau : Lk - brake * Mathf.Pow(1 - Mathf.Clamp01((tau - tau1) / (2 * brake / vv)), 2);
                var p = At(c, d, out var dir);
                c.e.pos = p;
                var flat = dir; flat.y = 0; if (flat.sqrMagnitude > 1e-6f) c.e.fwd = Vector3.Slerp(c.e.fwd, flat.normalized, 0.25f);
                // 车身顺着坡度：上方向和行进方向垂直
                var side = Vector3.Cross(Vector3.up, dir); c.e.up = side.sqrMagnitude > 1e-6f ? Vector3.Cross(dir, side.normalized).normalized : Vector3.up;
                if (!landed && !quick && c == cars[0] && d > c.cum[c.cum.Count - 3]) { landed = true; MonsterAudio.Play("sfx_skid", p, 0.6f, 0.8f); }
            }
            if (t > t0) foreach (var l in lines) if (l) l.LightTo((t - t0) * (quick ? 30 : 8));
            if (t > t0 + 0.6f) VrTerminal.SetLit(true);
        }
        public void End()
        {
            foreach (var l in lines) if (l) l.SetLitAll(true); VrTerminal.SetLit(true);
            int k = 0;
            foreach (var c in cars)
            {
                var e = c.e; if (e == null || e.dead) continue;
                e.zone = z; e.netA = na; e.netB = nb;
                e.i = e.ni = c.ia; e.j = e.nj = c.jb; e.pi = e.pj = -1; e.prog = 1;
                e.pos = c.path[c.path.Count - 1]; e.up = Vector3.up;
                e.cd = 2.0f + k * 0.6f; k++;
            }
            cars.Clear();
            foreach (var g in glows) if (g) g.FadeOut(1.2f);
            glows.Clear();
        }
    }

    /// <summary>3-2：列车进站 —— 左边远处一声长鸣，一列车从雾里冲出来贴着眼前呼啸而过，灯带跟着从脚边往两头亮开</summary>
    public class TrainOpen : VrEntry.IOpening
    {
        List<VrElevated> lines; bool horn, placed;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f) { lines = VrHub.Build(builder, view, VrLevels.Cur.elev, false); }
        public void Tick(float t, bool quick)
        {
            float t0 = quick ? 0.3f : 3.6f, v = quick ? 30f : 7f;
            if (!placed && lines.Count > 0 && lines[0]) { placed = true; lines[0].PlaceTrainNear(1, quick ? 0.4f : 2.4f); }
            if (!horn && !quick && t > t0 - 1.4f && lines.Count > 0 && lines[0])
            {
                horn = true; var cam = Camera.main ? Camera.main.transform.position : Vector3.zero;
                MonsterAudio.Play("sfx_horn", cam - VrLevels.Right * 1.2f + VrLevels.Front * 0.3f, 0.6f, 1.25f);
            }
            if (t > t0) foreach (var l in lines) if (l) l.LightTo((t - t0) * v);
        }
        public void End() { foreach (var l in lines) if (l) l.SetLitAll(true); }
    }

    /// <summary>3-1：立交亮灯 —— 睁眼后高架的霓虹灯带从脚边往地平线一段段亮起来（城里的灯亮完以后），车灯跟着连成两条光河</summary>
    public class InterchangeOpen : VrEntry.IOpening
    {
        List<VrElevated> lines; bool said;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f) { lines = VrHub.Build(builder, view, VrLevels.Cur.elev, false); }
        public void Tick(float t, bool quick)
        {
            float t0 = quick ? 0.4f : 4.6f, v = quick ? 30f : 9f;
            if (t > t0) foreach (var l in lines) if (l) l.LightTo((t - t0) * v);
            if (!said && !quick && t > t0 + 0.2f) { said = true; MonsterAudio.Play("sfx_neon", Camera.main ? Camera.main.transform.position : Vector3.zero, 0.4f, 0.8f); }
        }
        public void End() { foreach (var l in lines) if (l) l.SetLitAll(true); }
    }
}
