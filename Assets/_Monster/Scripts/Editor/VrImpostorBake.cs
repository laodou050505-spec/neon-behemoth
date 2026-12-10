// 12-10 VR 远景楼“替身”烘焙：用户要远处的楼也好看、只是面数降下来，不能一看就是背景板。
// 做法（立面烘焙 + 视觉外壳）：把城里真实的楼模块正交拍成贴图，远景楼用几十个面的低模贴上这些图。
//   每种楼型、每个配色变体一张 1024² 的图（打成 2D 贴图数组），16 像素 / 米，模块坐标 x、z 都在 ±16 米内：
//     左半 x 0～512 = 正面（从模块 -Z 看，楼的临街面），右半 512～1024 = 侧面（从模块 -X 看，楼的右侧）
//     y 0～128：两层标准层（A 在下、B 在上，运行时按两层一节竖着重复）；128～256：底座；256～768：楼顶（含楼顶附件、楼顶招牌，最高 32 米）
//     y 768～1024：左 256 = 顶视图（8 像素 / 米，含最上一层标准层的楼板）；右 768 = 竖招牌（横过来放）
//   自发光另成一组（每楼型一张，512²，UV 和底色图一一对应）：RGB = 自发光 ÷ 5，α = 窗户编号（运行时按楼、按层哈希决定亮哪些窗）
//   楼顶的立体形状：楼顶模块 + 附件 + 楼顶招牌的三角面撒点 → 3.2 米一格的高度场 → 每格顶面 + 比邻格高出来的侧面（合并共线段），
//   运行时侧面再用正 / 侧视图的透明度镂空出真实轮廓（水箱、天线、尖顶）。
// 输出 Assets/_Monster/Resources/VrImpostor/：albedo.png（6×6 宫格）、emission.png（4×3 宫格）、layout.json
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Monster.EditorTools
{
    public static class VrImpostorBake
    {
        public static readonly Style[] Styles = { Style.Glass, Style.Deco, Style.Office, Style.Apt, Style.Condo, Style.Brick, Style.Modern, Style.Spire, Style.Mixed, Style.Shop, Style.Warehouse };
        const string Dir = "Assets/_Monster/Resources/VrImpostor";
        const int S = 1024, SS = 2048;          // 成品单张 / 渲染时两倍再缩（抗锯齿）
        const float PPM = 16f, Half = 16f;     // 像素 / 米；模块坐标范围 ±16 米
        const float Cell = 3.2f;               // 楼顶高度场一格（米）：轮廓细节靠镂空，外壳只管大体块
        const int AlbCols = 6, EmiCols = 4, EmiRows = 3;

        [System.Serializable] public class Hull { public List<float> tops = new(); public List<float> sides = new(); }
        [System.Serializable] public class StyleOut
        {
            public string style; public List<int> alb = new(); public int emi;
            public float W, D, cx, cz, sH, bW, bD, bcx, bcz, bH, cH; public int midOffset, minMids;
            public Hull hull = new();
            public bool blade; public float bladeX, bladeZ, bladeY0, bladeY1, bladeW; public float bladeAsp;
        }
        [System.Serializable] public class Layout { public int albCols = AlbCols, emiCols = EmiCols; public List<StyleOut> styles = new(); }

        [MenuItem("Monster/烘焙 VR 远景楼替身")]
        public static string Run()
        {
            Directory.CreateDirectory(Dir);
            var sh = Shader.Find("Hidden/Monster/ImpostorBake");
            var mat = new Material(sh);
            var albAll = new Texture2D(AlbCols * S, AlbCols * S, TextureFormat.RGBA32, false);
            var emiAll = new Texture2D(EmiCols * 512, EmiRows * 512, TextureFormat.RGBA32, false);
            Fill(albAll, new Color32(0, 0, 0, 0)); Fill(emiAll, new Color32(0, 0, 0, 0));
            var layout = new Layout();
            var rtA = new RenderTexture(SS, SS, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var rtE = new RenderTexture(SS, SS, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            int albSlot = 0, emiSlot = 0;
            var log = new System.Text.StringBuilder();
            var props = Resources.Load<Texture2D>("Modules/props/albedo");
            foreach (var st in Styles)
            {
                var set = ModuleSet.Get(st);
                if (set == null) { log.AppendLine(st + " 没有模块"); continue; }
                var o = new StyleOut { style = st.ToString(), midOffset = set.midOffset, minMids = set.minMids };
                var sb = set.storeyA.bounds; var bb = set.baseMesh.bounds;
                o.W = sb.size.x; o.D = sb.size.z; o.cx = sb.center.x; o.cz = sb.center.z; o.sH = set.storeyH;
                o.bW = bb.size.x; o.bD = bb.size.z; o.bcx = bb.center.x; o.bcz = bb.center.z; o.bH = set.baseH;

                // ── 要画的东西（模块坐标）：每项 = 网格 + 矩阵 + 哪一段（0 两层、1 底座、2 楼顶、3 顶视图）+ 材质参数 ──
                var draws = new List<(Mesh m, Matrix4x4 M, int band, Texture alb, Texture emi, Color es, bool win)>();
                Color winE = new Color(1.6f, 1.25f, 0.7f) * 2.25f / 5f, signE = Color.white * (3.2f * 1.4f / 5f);
                draws.Add((set.storeyA, Matrix4x4.identity, 0, null, set.emission, winE, true));
                draws.Add((set.storeyB, Matrix4x4.Translate(Vector3.up * set.storeyH), 0, null, set.emission, winE, true));
                draws.Add((set.baseMesh, Matrix4x4.identity, 1, null, set.emission, winE, true));
                draws.Add((set.crownMesh, Matrix4x4.identity, 2, null, set.emission, winE, true));
                draws.Add((set.storeyA, Matrix4x4.Translate(Vector3.down * set.storeyH), 3, null, set.emission, winE, true));
                draws.Add((set.crownMesh, Matrix4x4.identity, 3, null, set.emission, winE, true));
                var hullTris = new List<Vector3>();
                AddTris(hullTris, set.crownMesh, Matrix4x4.identity);
                if (CityBuilder.RoofProps.TryGetValue(st, out var rp))
                    foreach (var p in rp)
                    {
                        var go = Resources.Load<GameObject>($"Modules/props/{p.name}");
                        var pm = go ? go.GetComponentInChildren<MeshFilter>()?.sharedMesh : null;
                        if (!pm) continue;
                        // 运行时：楼本地 (-bx, bz, -by)，楼本地 = 模块转 180° → 模块坐标 (bx, bz, by)
                        var M = Matrix4x4.TRS(new Vector3(p.bx, p.bz, p.by), Quaternion.identity, Vector3.one * p.k);
                        draws.Add((pm, M, 2, props, null, Color.black, false)); draws.Add((pm, M, 3, props, null, Color.black, false));
                        AddTris(hullTris, pm, M);
                    }
                if (CityBuilder.Signs.TryGetValue(st, out var signs))
                    foreach (var sg in signs)
                    {
                        var tex = Resources.Load<Texture2D>($"Signs/{sg.n}"); var emis = Resources.Load<Texture2D>($"Signs/{sg.n}_emis");
                        if (!tex) continue;
                        float asp = tex.width / (float)tex.height;
                        bool front = sg.face == "Front";
                        float W = sg.w, H = sg.h;
                        if (W / H > asp) W = H * asp; else H = W / asp;
                        if (sg.h > sg.w * 3)
                        {
                            // 竖招牌：跨好多层，运行时单独一片；图横着放进右上角
                            o.blade = true; o.bladeX = sg.bx; o.bladeZ = sg.by - sg.t * 0.5f - 0.05f; o.bladeY0 = sg.bz; o.bladeY1 = sg.bz + sg.h; o.bladeW = W; o.bladeAsp = asp;
                            continue;
                        }
                        // 模块坐标：位置 (bx, y, by)；正面朝模块 -Z，右侧面朝模块 -X
                        float y0 = sg.bz + (sg.roof ? 0 : 0), yc = y0 + H * 0.5f;
                        if (!sg.roof && sg.h <= sg.w * 3) yc = sg.bz + sg.h * 0.5f;
                        var pos = front ? new Vector3(sg.bx, yc, sg.by - sg.t * 0.5f - 0.02f) : new Vector3(sg.bx - sg.t * 0.5f - 0.02f, yc, sg.by);
                        var rot = front ? Quaternion.identity : Quaternion.Euler(0, 90, 0);
                        var M = Matrix4x4.TRS(pos, rot, new Vector3(W, H, 1));
                        int band = sg.roof ? 2 : 1;
                        draws.Add((QuadMesh(), M, band, tex, emis, signE, false));
                        if (sg.roof) { draws.Add((QuadMesh(), M, 3, tex, emis, signE, false)); AddTris(hullTris, QuadMesh(), M); }
                    }

                // ── 楼顶高度场 → 外壳 ──
                o.hull = BuildHull(hullTris, out float topH);
                o.cH = Mathf.Max(set.crownH, topH);

                // ── 拍照：每个配色变体一张底色图；自发光一张 ──
                int nVar = Mathf.Max(1, set.albedos.Count);
                for (int v = 0; v < nVar; v++)
                {
                    Render(rtA, mat, draws, 0, set.albedos.Count > v ? set.albedos[v] : set.albedo);
                    var img = Downsample(rtA, S, true);
                    if (o.blade) Blade(img, Resources.Load<Texture2D>($"Signs/{BladeName(st)}"), false);
                    Paste(albAll, img, S, albSlot % AlbCols, AlbCols - 1 - albSlot / AlbCols);
                    o.alb.Add(albSlot++);
                }
                Render(rtE, mat, draws, 1, null);
                var e = Downsample(rtE, 512, false);
                if (o.blade) Blade(e, Resources.Load<Texture2D>($"Signs/{BladeName(st)}_emis"), true);
                Paste(emiAll, e, 512, emiSlot % EmiCols, EmiRows - 1 - emiSlot / EmiCols);
                o.emi = emiSlot++;
                layout.styles.Add(o);
                log.AppendLine($"{st}: 变体 {nVar}，外壳 {o.hull.tops.Count / 5} 顶 + {o.hull.sides.Count / 7} 侧，楼顶高 {o.cH:F1}m{(o.blade ? "，竖招牌" : "")}");
            }
            rtA.Release(); rtE.Release(); Object.DestroyImmediate(mat);
            File.WriteAllBytes($"{Dir}/albedo.png", albAll.EncodeToPNG());
            File.WriteAllBytes($"{Dir}/emission.png", emiAll.EncodeToPNG());
            File.WriteAllText($"{Dir}/layout.json", JsonUtility.ToJson(layout));
            AssetDatabase.Refresh();
            Import($"{Dir}/albedo.png", AlbCols, AlbCols, true);
            Import($"{Dir}/emission.png", EmiCols, EmiRows, false);
            return log.ToString();
        }

        static string BladeName(Style s) => s == Style.Glass ? "nexus_blade" : s == Style.Deco ? "hotel_blade" : "parking_blade";

        static void Import(string path, int cols, int rows, bool srgb)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureShape = TextureImporterShape.Texture2DArray;
            var ts = new TextureImporterSettings(); ti.ReadTextureSettings(ts);
            ts.flipbookColumns = cols; ts.flipbookRows = rows; ts.textureShape = TextureImporterShape.Texture2DArray;
            ti.SetTextureSettings(ts);
            ti.sRGBTexture = srgb; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
            ti.maxTextureSize = 8192; ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 8192, format = srgb ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_5x5 });
            ti.SaveAndReimport();
        }

        // ───────── 渲染 ─────────
        static void Render(RenderTexture rt, Material mat, List<(Mesh m, Matrix4x4 M, int band, Texture alb, Texture emi, Color es, bool win)> draws, int mode, Texture albedo)
        {
            var cb = new CommandBuffer();
            cb.SetRenderTarget(rt);
            cb.ClearRenderTarget(true, true, new Color(0, 0, 0, 0));
            float k = SS / (float)S;
            // 段：视口（成品像素）+ 竖向范围（米）
            (Rect vp, float y0, float y1)[] bands = { (new Rect(0, 0, 512, 128), 0, 8), (new Rect(0, 128, 512, 128), 0, 8), (new Rect(0, 256, 512, 512), 0, 32) };
            foreach (var d in draws)
            {
                MaterialPropertyBlock Mk()
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetFloat("_Mode", mode); mpb.SetFloat("_WinMode", d.win ? 1 : 0);
                    var alb = d.alb ? d.alb : albedo; if (alb) mpb.SetTexture("_BaseMap", alb);
                    mpb.SetTexture("_EmissionMap", d.emi ? d.emi : Texture2D.blackTexture);
                    mpb.SetColor("_EmisScale", d.es); mpb.SetColor("_Tint", Color.white);
                    return mpb;
                }
                if (d.band < 3)
                {
                    var (vp, y0, y1) = bands[d.band];
                    // 正面：相机在 -Z 看 +Z（屏幕右 = +X）
                    Draw(cb, mat, Mk(), d.m, d.M, new Rect(vp.x * k, vp.y * k, vp.width * k, vp.height * k), Quaternion.identity, new Vector3(0, (y0 + y1) / 2, -100), Half, (y1 - y0) / 2);
                    // 侧面：相机在 -X 看 +X（屏幕右 = -Z）
                    Draw(cb, mat, Mk(), d.m, d.M, new Rect((vp.x + 512) * k, vp.y * k, vp.width * k, vp.height * k), Quaternion.Euler(0, 90, 0), new Vector3(-100, (y0 + y1) / 2, 0), Half, (y1 - y0) / 2);
                }
                else
                    // 顶视图：相机在上方往下看，屏幕右 = +X、上 = +Z
                    Draw(cb, mat, Mk(), d.m, d.M, new Rect(0, 768 * k, 256 * k, 256 * k), Quaternion.Euler(90, 0, 0), new Vector3(0, 100, 0), Half, Half);
            }
            Graphics.ExecuteCommandBuffer(cb);
            cb.Release();
        }

        static void Draw(CommandBuffer cb, Material mat, MaterialPropertyBlock mpb, Mesh m, Matrix4x4 M, Rect vp, Quaternion rot, Vector3 camPos, float hw, float hh)
        {
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(camPos, rot, Vector3.one).inverse;
            var proj = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-hw, hw, -hh, hh, 0.1f, 300f), true);
            mpb.SetMatrix("_MVP", proj * view * M);
            var fwd = M.inverse.MultiplyVector(rot * Vector3.forward).normalized;   // 镜头朝向（转到网格本地，算朝向明暗）
            mpb.SetVector("_ViewOS", new Vector4(fwd.x, rot == Quaternion.Euler(90, 0, 0) ? -1 : fwd.y, fwd.z, 0));
            cb.SetViewport(vp);
            for (int s = 0; s < m.subMeshCount; s++) cb.DrawMesh(m, Matrix4x4.identity, mat, s, 0, mpb);
        }

        // 两倍图缩成一倍：颜色按 α 加权平均（透明处不发黑），α 取平均；自发光的窗户编号取左下那个样本（编号不能平均）。
        // 之后把颜色往透明处“外扩”8 圈，免得远处 mip 混进黑边
        static Color32[] Downsample(RenderTexture rt, int size, bool colorPad)
        {
            RenderTexture.active = rt;
            var t = new Texture2D(SS, SS, TextureFormat.RGBA32, false, rt.sRGB == false);
            t.ReadPixels(new Rect(0, 0, SS, SS), 0, 0); t.Apply(); RenderTexture.active = null;
            var src = t.GetPixels32(); Object.DestroyImmediate(t);
            int f = SS / size; var dst = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0, w = 0;
                    for (int j = 0; j < f; j++)
                        for (int i = 0; i < f; i++)
                        {
                            var c = src[(y * f + j) * SS + x * f + i];
                            float ca = colorPad ? c.a / 255f : 1;
                            r += c.r * ca; g += c.g * ca; b += c.b * ca; w += ca; a += c.a;
                        }
                    a /= f * f;
                    var s0 = src[(y * f) * SS + x * f];
                    dst[y * size + x] = w > 0 ? new Color32((byte)(r / w), (byte)(g / w), (byte)(b / w), colorPad ? (byte)a : s0.a) : new Color32(0, 0, 0, 0);
                }
            if (colorPad) Pad(dst, size, 8);
            return dst;
        }

        static void Pad(Color32[] p, int n, int rounds)
        {
            var has = new bool[p.Length]; for (int i = 0; i < p.Length; i++) has[i] = p[i].a > 8;
            for (int r = 0; r < rounds; r++)
            {
                var add = new List<(int, Color32)>();
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x; if (has[i]) continue;
                        int cr = 0, cg = 0, cb = 0, c = 0;
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= n || yy >= n) continue;
                                int j = yy * n + xx; if (!has[j]) continue; cr += p[j].r; cg += p[j].g; cb += p[j].b; c++;
                            }
                        if (c > 0) add.Add((i, new Color32((byte)(cr / c), (byte)(cg / c), (byte)(cb / c), p[i].a)));
                    }
                foreach (var (i, c) in add) { p[i] = c; has[i] = true; }
            }
        }

        // 竖招牌横过来放进右上角 768×256（成品像素）：贴图的竖向 → 区域的横向
        static void Blade(Color32[] img, Texture2D tex, bool emis)
        {
            if (!tex) return;
            int n = (int)Mathf.Sqrt(img.Length), x0 = n / 4, y0 = n * 3 / 4, w = n * 3 / 4, h = n / 4;
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, emis ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(tex, rt); RenderTexture.active = rt;
            var t = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, emis); t.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); t.Apply(); RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            float k = emis ? 3.2f * 1.4f / 5f : 1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // 区域 (x, y) → 贴图 (u = 1 - y/h, v = x/w)：招牌顶端在区域右边
                    var c = t.GetPixelBilinear(1 - (y + 0.5f) / h, (x + 0.5f) / w);
                    img[(y0 + y) * n + x0 + x] = emis ? new Color(c.r * k, c.g * k, c.b * k, 0) : new Color(c.r, c.g, c.b, 1);
                }
            Object.DestroyImmediate(t);
        }

        static void Paste(Texture2D all, Color32[] img, int size, int cx, int cy) => all.SetPixels32(cx * size, cy * size, size, size, img);
        static void Fill(Texture2D t, Color32 c) { var p = new Color32[t.width * t.height]; for (int i = 0; i < p.Length; i++) p[i] = c; t.SetPixels32(p); }

        static Mesh quad;
        static Mesh QuadMesh()
        {
            if (quad) return quad;
            quad = new Mesh { name = "bake_quad" };
            // 面朝 -Z（正面）：从 -Z 看过去左下 → 右上
            quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            quad.uv2 = new[] { Vector2.one * 2, Vector2.one * 2, Vector2.one * 2, Vector2.one * 2 };
            quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            return quad;
        }

        static void AddTris(List<Vector3> dst, Mesh m, Matrix4x4 M)
        {
            var v = m.vertices; var t = m.triangles;
            foreach (var i in t) dst.Add(M.MultiplyPoint3x4(v[i]));
        }

        // ───────── 楼顶高度场外壳 ─────────
        // tops：每块顶面 [x0, z0, x1, z1, h]；sides：每片侧面 [朝向轴 0=X 1=Z, 正负 ±1, 所在坐标, 起, 止, 下沿高, 上沿高]
        static Hull BuildHull(List<Vector3> tris, out float topH)
        {
            int N = Mathf.CeilToInt(2 * Half / Cell);
            var h = new float[N, N]; topH = 0;
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 a = tris[t], b = tris[t + 1], c = tris[t + 2];
                float L = Mathf.Max((a - b).magnitude, (b - c).magnitude, (c - a).magnitude);
                int n = Mathf.Clamp(Mathf.CeilToInt(L / (Cell * 0.3f)), 1, 200);
                for (int i = 0; i <= n; i++)
                    for (int j = 0; j <= n - i; j++)
                    {
                        var p = a + (b - a) * (i / (float)n) + (c - a) * (j / (float)n);
                        int gx = Mathf.FloorToInt((p.x + Half) / Cell), gz = Mathf.FloorToInt((p.z + Half) / Cell);
                        if (gx < 0 || gz < 0 || gx >= N || gz >= N) continue;
                        if (p.y > h[gx, gz]) h[gx, gz] = p.y;
                        topH = Mathf.Max(topH, p.y);
                    }
            }
            // 高度取到 0.5 米（合并更多）
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++) h[x, z] = h[x, z] < 0.05f ? 0 : Mathf.Ceil(h[x, z] * 2) / 2;
            var hull = new Hull();
            // 顶面：贪心合并同高度的矩形
            var used = new bool[N, N];
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    if (used[x, z] || h[x, z] <= 0) continue;
                    float H = h[x, z]; int x1 = x;
                    while (x1 + 1 < N && !used[x1 + 1, z] && h[x1 + 1, z] == H) x1++;
                    int z1 = z;
                    while (z1 + 1 < N)
                    {
                        bool ok = true; for (int i = x; i <= x1; i++) if (used[i, z1 + 1] || h[i, z1 + 1] != H) { ok = false; break; }
                        if (!ok) break; z1++;
                    }
                    for (int i = x; i <= x1; i++) for (int j = z; j <= z1; j++) used[i, j] = true;
                    hull.tops.AddRange(new[] { -Half + x * Cell, -Half + z * Cell, -Half + (x1 + 1) * Cell, -Half + (z1 + 1) * Cell, H });
                }
            float Hh(int x, int z) => x < 0 || z < 0 || x >= N || z >= N ? 0 : h[x, z];
            // 侧面：每格比邻格高出来的那段；沿同一条线、同样上下沿的相邻段合并
            void Sides(int axis, int sign)
            {
                for (int line = 0; line < N; line++)
                {
                    int s = 0;
                    while (s < N)
                    {
                        int x = axis == 0 ? line : s, z = axis == 0 ? s : line;
                        float me = h[x, z], nb = axis == 0 ? Hh(x + sign, z) : Hh(x, z + sign);
                        if (me <= nb) { s++; continue; }
                        int e = s;
                        while (e + 1 < N)
                        {
                            int x2 = axis == 0 ? line : e + 1, z2 = axis == 0 ? e + 1 : line;
                            float me2 = h[x2, z2], nb2 = axis == 0 ? Hh(x2 + sign, z2) : Hh(x2, z2 + sign);
                            if (me2 != me || nb2 != nb) break; e++;
                        }
                        float coord = -Half + (line + (sign > 0 ? 1 : 0)) * Cell;
                        hull.sides.AddRange(new[] { axis, sign, coord, -Half + s * Cell, -Half + (e + 1) * Cell, nb, me });
                        s = e + 1;
                    }
                }
            }
            Sides(0, 1); Sides(0, -1); Sides(1, 1); Sides(1, -1);
            return hull;
        }
    }
}
