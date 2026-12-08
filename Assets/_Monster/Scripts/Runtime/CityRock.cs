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
        const float SlabIn = 0.045f;  // 立面从上沿到底一共往里收多少
        const float SkirtH = 0.04f;   // 立面下面再往下渐隐的那一截
        const float PadY = -0.0028f;  // 顶面（草地）高度：比城区地面低，马路透明处露出草地
        static Texture2D rockTex, skirtTex, streakTex, puffTex;

        enum SideKind { Free, Attached, Canyon }

        void BuildRocks()
        {
            foreach (var z in city.zones) if (z.rock) BuildSlab(z);
            var main = city.zones.Find(z => z.rock && z.id == "table"); var east = city.zones.Find(z => z.rock && z.id == "east");
            if (main != null && east != null) BuildCanyon(main, east);
        }

        // 这块城区四条边（0 远 b=0、1 右 a=w、2 近 b=h、3 左 a=0）各自挨着什么
        SideKind[] Sides(Zone z, out bool[] lowerAttached)
        {
            var k = new SideKind[4]; lowerAttached = new bool[4];
            for (int s = 0; s < 4; s++)
            {
                // 沿这条边取 9 个点（12-08：臂只挂在前排那块靠玩家的边的一段上，只看中点会漏），任何一个点挨着别的城区就算
                Vector3 o = s switch { 0 => -z.v, 1 => z.u, 2 => z.v, _ => -z.u };
                for (int si = 1; si <= 9 && k[s] == SideKind.Free; si++)
                {
                    float f = si / 10f;
                    Vector3 mid = s switch { 0 => z.Point(z.w * f, 0), 1 => z.Point(z.w, z.h * f), 2 => z.Point(z.w * f, z.h), _ => z.Point(0, z.h * f) };
                    foreach (var other in city.zones)
                    {
                        if (other == z || !other.rock) continue;
                        // 沿朝外方向走 d 米，落进另一块城区就算挨着（d 很小 = 贴着；在峡谷宽度附近 = 隔着峡谷）
                        foreach (float d in new[] { 0.01f, CityLayout.CanyonW + 0.01f })
                        {
                            var p = mid + o * d; var q = p - other.origin;
                            float a = Vector3.Dot(q, other.u), b = Vector3.Dot(q, other.v);
                            if (a < -0.002f || a > other.w + 0.002f || b < -0.002f || b > other.h + 0.002f) continue;
                            if (d > 0.02f && other.id != "east" && z.id != "east") continue;   // 只有主城和右边之间是峡谷；其它隔着一段的不算
                            k[s] = d < 0.02f ? SideKind.Attached : SideKind.Canyon;
                            if (k[s] == SideKind.Attached && other.origin.y > z.origin.y + 0.005f) lowerAttached[s] = true;
                            break;
                        }
                        if (k[s] != SideKind.Free) break;
                    }
                }
            }
            return k;
        }

        // ───────── 有厚度的地块 ─────────
        void BuildSlab(Zone z)
        {
            var root = FurnitureRoot(z);
            root.SetPositionAndRotation(z.origin, Quaternion.identity); root.localScale = Vector3.one;
            var rng = new Rng((uint)(Mathf.Abs(z.id.GetHashCode()) % 100000) + 17u);
            var sides = Sides(z, out var lowerAtt);
            float M(int s) => sides[s] == SideKind.Free ? PadM : sides[s] == SideKind.Canyon ? 0.004f : 0;
            float a0 = -M(3), a1 = z.w + M(1), b0 = -M(0), b1 = z.h + M(2);
            // 轮廓：沿四条边每 1cm 一个点；自由边带一点起伏（±7mm，不是直线），两条自由边相交的角做圆角
            var pts = new List<Vector2>(); var side = new List<int>();
            float ox = rng.Range(0, 100);
            void Edge(Vector2 p, Vector2 q, int s, Vector2 n)
            {
                int k = Mathf.Max(1, Mathf.CeilToInt((q - p).magnitude / 0.01f));
                for (int i = 0; i < k; i++)
                {
                    var c = Vector2.Lerp(p, q, i / (float)k);
                    if (sides[s] == SideKind.Free) c += n * ((Mathf.PerlinNoise(ox + (c.x + c.y) * 9f, s * 3.1f) - 0.5f) * 0.014f);
                    pts.Add(c); side.Add(s);
                }
            }
            float rc = 0.025f;
            bool Round(int s1, int s2) => sides[s1] == SideKind.Free && sides[s2] == SideKind.Free;
            void Corner(Vector2 c, float start, int s1, int s2, Vector2 corner)
            {
                if (!Round(s1, s2)) { pts.Add(corner); side.Add(s1); return; }
                for (int i = 1; i < 4; i++) { float t = (start + i * 22.5f) * Mathf.Deg2Rad; pts.Add(c + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * rc); side.Add(s1); }   // 只放弧中间三个点：两端点就是前后两条边的端点，重复放会出现零长度的边（法线乱掉，扭成深色尖刺）
            }
            float r0 = Round(3, 0) ? rc : 0, r1 = Round(0, 1) ? rc : 0, r2 = Round(1, 2) ? rc : 0, r3 = Round(2, 3) ? rc : 0;
            // 城区坐标 (a, b)：b = 0 远边、b = h 近边。按 远 → 右 → 近 → 左 顺时针走一圈
            Edge(new(a0 + r0, b0), new(a1 - r1, b0), 0, Vector2.down); Corner(new(a1 - rc, b0 + rc), 270, 0, 1, new(a1, b0));
            Edge(new(a1, b0 + r1), new(a1, b1 - r2), 1, Vector2.right); Corner(new(a1 - rc, b1 - rc), 0, 1, 2, new(a1, b1));
            Edge(new(a1 - r2, b1), new(a0 + r3, b1), 2, Vector2.up); Corner(new(a0 + rc, b1 - rc), 90, 2, 3, new(a0, b1));
            Edge(new(a0, b1 - r3), new(a0, b0 + r0), 3, Vector2.left); Corner(new(a0 + rc, b0 + rc), 180, 3, 0, new(a0, b0));
            // 峡谷出口（主城和东城之间的瀑布）附近：别的城块的自由边不许往外铺土坡伸到瀑布底下（12-08 右臂草地接住了瀑布），
            // 离出口 4cm 内收回到边线以内 5mm，12cm 外不动，中间平滑过渡
            var mainZ = city.zones.Find(q => q.rock && q.id == "table"); var eastZ = city.zones.Find(q => q.rock && q.id == "east");
            if (mainZ != null && eastZ != null && z != mainZ && z != eastZ)
            {
                var outlet = (mainZ.Point(mainZ.w, mainZ.h) + eastZ.Point(0, eastZ.h)) * 0.5f;
                // 按“这个点超出城块边线多少”来收，不管它属于哪条边（只收自由边上的点时，挂在别的城块下面那条边的端点没收，折出一道竖褶）
                for (int i = 0; i < pts.Count; i++)
                {
                    var wp = z.origin + z.u * pts[i].x + z.v * pts[i].y; var d = wp - outlet; d.y = 0;
                    float pull = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.04f, 0.12f, d.magnitude));
                    if (pull <= 0) continue;
                    float maxOut = PadM - (PadM + 0.005f) * pull;
                    for (int s = 0; s < 4; s++)
                    {
                        if (sides[s] != SideKind.Free) continue;
                        var n = s switch { 0 => Vector2.down, 1 => Vector2.right, 2 => Vector2.up, _ => Vector2.left };
                        float e = s switch { 0 => -pts[i].y, 1 => pts[i].x - z.w, 2 => pts[i].y - z.h, _ => -pts[i].x };
                        if (e > maxOut) pts[i] -= n * (e - maxOut);
                    }
                }
            }
            // 去掉挨得太近的重复点（< 2mm），避免零长度边
            for (int i = pts.Count - 1; i > 0; i--) if ((pts[i] - pts[i - 1]).magnitude < 0.002f) { pts.RemoveAt(i); side.RemoveAt(i); }
            if (pts.Count > 2 && (pts[0] - pts[^1]).magnitude < 0.002f) { pts.RemoveAt(pts.Count - 1); side.RemoveAt(side.Count - 1); }
            int N = pts.Count;
            var C = new Vector2(z.w / 2, z.h / 2);
            { float hw = Mathf.Max(0, z.w / 2 - z.h / 2), hh = Mathf.Max(0, z.h / 2 - z.w / 2); insetA0 = C - new Vector2(hw, hh); insetA1 = C + new Vector2(hw, hh); }   // 中心线：长方形长边方向、两头各缩进半个短边
            Vector3 P(Vector2 ab, float y) => z.u * ab.x + z.v * ab.y + Vector3.up * y;
            // 顶面草地（扇形三角化：轮廓对中心是星形的）
            var tv = new List<Vector3> { P(C, PadY) }; var tu = new List<Vector2>(); var tt = new List<int>();
            Vector2 TU(Vector2 ab) => new((ab.x + PlinthM) / (z.w + PlinthM * 2), (ab.y + PlinthM) / (z.h + PlinthM * 2));
            tu.Add(TU(C));
            for (int i = 0; i < N; i++) { tv.Add(P(pts[i], PadY)); tu.Add(TU(pts[i])); }
            for (int i = 0; i < N; i++) tt.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % N });
            MeshPart(root, "Ground", tv, tu, tt, Mat(TerrainTex(z), "terrain", 0), true).receiveShadows = true;
            // 立面 + 渐隐下沿：一段一段（每两个轮廓点之间一个竖条），贴着低一层城区的那条边（被主城台阶挡住）不做
            var wv = new List<Vector3>(); var wu = new List<Vector2>(); var wt = new List<int>();
            var sv = new List<Vector3>(); var su = new List<Vector2>(); var st = new List<int>();
            float per = 0;
            const int Rings = 6;
            // 斜坡只在自由边上；靠近峡谷 / 台阶那几段（直立的岩壁）时，斜坡在 7cm 内慢慢收回成直壁 ——
            // 上一版在两种边的交界处突然从“收进 4.5cm”跳到“收进 0.4cm”，扭出一片片灰色的三角翅
            var cum = new float[N]; for (int i = 1; i < N; i++) cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).magnitude;
            float perim = cum[N - 1] + (pts[0] - pts[N - 1]).magnitude;
            var fk = new float[N]; var pinned = new bool[N];
            for (int i = 0; i < N; i++) pinned[i] = NextToOther(z, z.origin + P(pts[i], 0), Outward(pts, i, C));
            for (int i = 0; i < N; i++)
            {
                if (pinned[i]) { fk[i] = 0; continue; }
                float dmin = 1e9f;
                for (int j = 0; j < N; j++) if (pinned[j]) { float d = Mathf.Abs(cum[i] - cum[j]); dmin = Mathf.Min(dmin, Mathf.Min(d, perim - d)); }
                fk[i] = Mathf.SmoothStep(0, 1, Mathf.Clamp01(dmin / 0.07f));
            }
            // 剖面：t = 0 上沿 → 1 底。往下的深度 Ty(t)、往里收的距离 Tin(t)：上沿那段平缓（圆角），往下逐渐变陡
            static float Ty(float t) => Mathf.Pow(t, 1.35f);
            static float Tin(float t) => SlabIn * (1 - Mathf.Pow(1 - t, 1.8f)) * 0.55f + SlabIn * t * 0.45f;
            for (int i = 0; i < N; i++)
            {
                int j = (i + 1) % N;
                float len = (pts[j] - pts[i]).magnitude;
                if (lowerAtt[side[i]] && lowerAtt[side[j]]) { per += len; continue; }
                var nI = Inward(pts[i]); var nJ = Inward(pts[j]);   // 根因：逐段按各自法线往里收，拐角处相邻两段在往下收 4.5cm 时交叉、三角形翻面（从外面看是深色尖刺）。改成统一朝城区中心线收，不会交叉
                int baseW = wv.Count;
                for (int r = 0; r <= Rings; r++)
                {
                    float t = r / (float)Rings;
                    // 往下略往里收，自由边再加一点不规则的进出（岩壁不是一刀切的平面）
                    // 自由边做斜坡（fk = 1），贴着别的城区 / 峡谷那侧是直壁（fk = 0），中间平滑过渡
                    float inI = Mathf.Lerp(t * 0.004f, Tin(t), fk[i]) + fk[i] * (Mathf.PerlinNoise(ox + per * 11f, r * 2.3f) - 0.5f) * 0.012f * t;
                    float inJ = Mathf.Lerp(t * 0.004f, Tin(t), fk[j]) + fk[j] * (Mathf.PerlinNoise(ox + (per + len) * 11f, r * 2.3f) - 0.5f) * 0.012f * t;
                    float y = PadY - SlabT * Ty(t);
                    wv.Add(P(pts[i] - nI * inI, y)); wu.Add(new Vector2(per / 0.12f, t));
                    wv.Add(P(pts[j] - nJ * inJ, y)); wu.Add(new Vector2((per + len) / 0.12f, t));
                    if (r < Rings) { int k = baseW + r * 2; wt.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
                }
                // 渐隐下沿：从立面底往下 SkirtH，再往里收 2cm，透明度 1 → 0
                if (sides[side[i]] != SideKind.Attached || !lowerAtt[side[i]])
                {
                    int baseS = sv.Count;
                    float yb = PadY - SlabT;
                    float bI = Mathf.Lerp(0.004f, SlabIn, fk[i]), bJ = Mathf.Lerp(0.004f, SlabIn, fk[j]);
                    sv.Add(P(pts[i] - nI * bI, yb)); su.Add(new Vector2(per / 0.12f, 0));
                    sv.Add(P(pts[j] - nJ * bJ, yb)); su.Add(new Vector2((per + len) / 0.12f, 0));
                    sv.Add(P(pts[i] - nI * (bI + 0.03f), yb - SkirtH)); su.Add(new Vector2(per / 0.12f, 1));
                    sv.Add(P(pts[j] - nJ * (bJ + 0.03f), yb - SkirtH)); su.Add(new Vector2((per + len) / 0.12f, 1));
                    st.AddRange(new[] { baseS, baseS + 2, baseS + 1, baseS + 1, baseS + 2, baseS + 3 });
                }
                per += len;
            }
            var rockMat = new Material(CityMaterials.Toon) { name = "rockwall", enableInstancing = true };
            rockMat.SetTexture("_BaseMap", RockTex()); rockMat.SetFloat("_OutlineWidth", 0.0012f);
            FaceOut(MeshPart(root, "Wall", wv, wu, wt, rockMat, false), z.origin + P(C, 0));
            var skirtMat = new Material(CityMaterials.FadeShader) { name = "slabskirt" }; skirtMat.SetTexture("_BaseMap", SkirtTex());
            FaceOut(MeshPart(root, "Skirt", sv, su, st, skirtMat, false), z.origin + P(C, 0));
            // 自由边外沿：零星几颗小光点（概念图里城市边缘飘着的光），不再一圈一圈铺
            var dots = new List<CombineInstance>(); var cube = CityMeshes.Box();
            for (int i = 0; i < N; i += 1)
            {
                if (sides[side[i]] != SideKind.Free || !rng.Chance(0.12f)) continue;
                var n = Outward(pts, i, C);
                float sz = rng.Range(0.0012f, 0.0024f);
                var wp = P(pts[i] + n * rng.Range(0.004f, 0.04f), PadY - rng.Range(0.0f, SlabT + SkirtH * 0.8f));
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

        // 这个点往外走一小段（贴着）或一条峡谷宽，会不会落进另一块城区（那这里就是直壁，不做斜坡）
        bool NextToOther(Zone z, Vector3 w, Vector2 outAB)
        {
            var o3 = (z.u * outAB.x + z.v * outAB.y).normalized;
            foreach (var other in city.zones)
            {
                if (other == z || !other.rock) continue;
                foreach (float d in new[] { 0.012f, CityLayout.CanyonW + 0.012f })
                {
                    var q = w + o3 * d - other.origin;
                    float a = Vector3.Dot(q, other.u), b = Vector3.Dot(q, other.v);
                    if (a >= -PadM && a <= other.w + PadM && b >= -PadM && b <= other.h + PadM) return true;
                }
            }
            return false;
        }

        // 往下收的方向：从这个点指向“城区中心线”（沿长边的一条线段）的反方向（单位向量，调用处减掉它 = 往里）。
        // 所有点朝同一条线收，相邻两点之间不会交叉
        Vector2 insetA0, insetA1;
        Vector2 Inward(Vector2 p)
        {
            var ab = insetA1 - insetA0; float t = ab.sqrMagnitude < 1e-8f ? 0 : Mathf.Clamp01(Vector2.Dot(p - insetA0, ab) / ab.sqrMagnitude);
            var d = p - (insetA0 + ab * t);
            return d.sqrMagnitude < 1e-8f ? Vector2.zero : d.normalized;
        }

        static Vector2 Outward(List<Vector2> pts, int i, Vector2 c)
        {
            int n = pts.Count; var e = pts[(i + 1) % n] - pts[(i - 1 + n) % n];
            var o = new Vector2(e.y, -e.x).normalized;
            return Vector2.Dot(o, pts[i] - c) < 0 ? -o : o;
        }

        // 立面网格朝外：随便取一个三角形，法线要背着城区中心；反了就整体翻面
        static void FaceOut(MeshRenderer r, Vector3 center)
        {
            var mf = r.GetComponent<MeshFilter>(); var m = mf.sharedMesh; if (m.vertexCount < 3) return;
            var v = m.vertices; var t = m.triangles; var wpos = r.transform.TransformPoint(v[t[0]]);
            var n = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]);
            var o = wpos - center; o.y = 0;
            if (Vector3.Dot(r.transform.TransformDirection(n), o) < 0) { for (int i = 0; i < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]); m.triangles = t; m.RecalculateNormals(); }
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
        void BuildCanyon(Zone main, Zone east)
        {
            var root = new GameObject("Canyon").transform; root.SetParent(this.root, false);
            var rng = new Rng(4242);
            float topY = Mathf.Min(main.origin.y, east.origin.y) + PadY;
            float floorY = topY - 0.035f;                      // 谷底：比两边地面低 3.5cm
            float xa = main.Point(main.w, 0).x + 0.004f, xb = east.Point(0, 0).x - 0.004f;   // 两边岩壁
            float zFar = main.origin.z + PadM;                 // 峡谷远头（和地块远边齐）
            float zNear = Mathf.Max(main.Point(0, main.h).z, east.Point(0, east.h).z);   // 近头：两块里离玩家更远的那条近边
            zNear -= PadM - 0.002f;   // 出口在地块外沿（地块比城区多出 PadM）：上一版停在城区边上，两侧岩壁比谷底多伸出 3cm，从正面看像两片灰色的翅膀
            // 谷底 + 河面
            var floorMat = new Material(CityMaterials.Toon) { name = "canyonfloor" }; floorMat.SetTexture("_BaseMap", RockTex()); floorMat.SetFloat("_OutlineWidth", 0);
            var fv = new List<Vector3> { new(xa, floorY, zFar), new(xb, floorY, zFar), new(xa, floorY, zNear), new(xb, floorY, zNear) };
            MeshPart(root, "Floor", fv, new List<Vector2> { new(0, 0), new(1, 0), new(0, 4), new(1, 4) }, new List<int> { 0, 2, 1, 1, 2, 3 }, floorMat, true);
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
                float yb = topY - SlabT;
                var ov = new List<Vector3> { new(xa - 0.004f, floorY, zNear), new(xb + 0.004f, floorY, zNear), new(xa - 0.004f, yb, zNear + 0.004f), new(xb + 0.004f, yb, zNear + 0.004f) };
                var ou = new List<Vector2> { new(0, 0.35f), new(W / 0.12f, 0.35f), new(0, 1), new(W / 0.12f, 1) };
                var wall = MeshPart(root, "OutletWall", ov, ou, new List<int> { 0, 1, 2, 1, 3, 2 }, rockMat, false);
                FaceOut(wall, new Vector3((xa + xb) * 0.5f, floorY, zNear + 0.2f));
                var skirtMat = new Material(CityMaterials.FadeShader) { name = "outletskirt" }; skirtMat.SetTexture("_BaseMap", SkirtTex());
                var sv = new List<Vector3> { new(xa - 0.004f, yb, zNear + 0.004f), new(xb + 0.004f, yb, zNear + 0.004f), new(xa - 0.004f, yb - SkirtH, zNear + 0.03f), new(xb + 0.004f, yb - SkirtH, zNear + 0.03f) };
                var sk = MeshPart(root, "OutletSkirt", sv, new List<Vector2> { new(0, 0), new(W / 0.12f, 0), new(0, 1), new(W / 0.12f, 1) }, new List<int> { 0, 1, 2, 1, 3, 2 }, skirtMat, false);
                FaceOut(sk, new Vector3((xa + xb) * 0.5f, yb, zNear + 0.2f));
            }
            // 谷底两边的石块（岩壁脚下）
            var parts = new List<CombineInstance>();
            void Chunk(Vector3 p, float sz) => parts.Add(new CombineInstance { mesh = RockChunk(rng.Int(0, 3)), transform = Matrix4x4.TRS(p, Quaternion.Euler(rng.Range(-20, 20), rng.Range(0, 360), rng.Range(-20, 20)), new Vector3(sz * rng.Range(0.85f, 1.25f), sz * rng.Range(0.6f, 0.95f), sz * rng.Range(0.85f, 1.25f))) });
            foreach (var (x, dir) in new[] { (xa, 1f), (xb, -1f) })
                for (float zz = zFar - 0.01f; zz > zNear + 0.01f; zz -= rng.Range(0.012f, 0.02f))
                    Chunk(new Vector3(x + dir * rng.Range(0.004f, 0.012f), floorY + 0.002f, zz), rng.Range(0.012f, 0.02f));
            // 瀑布：峡谷近头的出口，河水冲出来往下落（一片往外弯的水帘，往下渐隐），落到地块下沿以下，下面一团雾
            const float Fall = 0.11f;
            var wv = new List<Vector3>(); var wu = new List<Vector2>(); var wt = new List<int>();
            const int ws = 8, wr = 8;
            for (int r = 0; r <= wr; r++)
            {
                float t = r / (float)wr;
                for (int i = 0; i <= ws; i++)
                {
                    float f = i / (float)ws;
                    var p = new Vector3(Mathf.Lerp(xa + 0.008f, xb - 0.008f, f), floorY + 0.004f - Fall * t, zNear - 0.006f - SlabIn * 0.2f * t - 0.014f * Mathf.Sqrt(t));
                    wv.Add(p); wu.Add(new Vector2(f * 1.5f, t));
                    if (r < wr && i < ws) { int k = r * (ws + 1) + i; wt.AddRange(new[] { k, k + 1, k + ws + 1, k + 1, k + ws + 2, k + ws + 1 }); }
                }
            }
            var fallMat = new Material(CityMaterials.FadeShader) { name = "waterfall" }; fallMat.SetTexture("_BaseMap", StreakTex()); fallMat.SetColor("_BaseColor", new Color(0.82f, 0.97f, 1f, 1f));
            var wf = MeshPart(root, "Waterfall", wv, wu, wt, fallMat, false);
            wf.gameObject.AddComponent<UvScroll>().speed = new Vector2(0.08f, 0);
            // 瀑布两侧：两堆大石头，从谷底一直往下垒到地块下沿（瀑布是从石头中间冲出来的）
            foreach (var (x, dir) in new[] { (xa, 1f), (xb, -1f) })
                for (int k = 0; k < 3; k++)
                    Chunk(new Vector3(x + dir * rng.Range(-0.002f, 0.008f), floorY + 0.002f - k * 0.004f, zNear + 0.012f - k * 0.012f), rng.Range(0.02f, 0.03f));
            // 雾：瀑布脚下几片交叉的软雾
            var puffMat = new Material(CityMaterials.FadeShader) { name = "fallmist" }; puffMat.SetTexture("_BaseMap", PuffTex()); puffMat.SetColor("_BaseColor", new Color(0.88f, 0.92f, 1f, 0.6f));
            var bottom = new Vector3((xa + xb) * 0.5f, floorY - Fall + 0.01f, zNear - 0.03f);
            for (int k = 0; k < 5; k++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(q.GetComponent<Collider>()); q.name = "Mist"; q.transform.SetParent(root, false);
                q.transform.position = bottom + new Vector3(rng.Range(-0.025f, 0.025f), k * 0.014f, rng.Range(-0.02f, 0.02f));
                q.transform.rotation = Quaternion.Euler(0, k * 36f, 0); q.transform.localScale = Vector3.one * rng.Range(0.08f, 0.13f);
                var qr = q.GetComponent<MeshRenderer>(); qr.sharedMaterial = puffMat; qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (parts.Count > 0)
            {
                var m = new Mesh { name = "canyonRocks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.CombineMeshes(parts.ToArray(), true, true); m.RecalculateBounds();
                var go = new GameObject("Rocks"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = rockMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // 桥：落在两边共有的一条马路上（两块城区远边齐平、按格对齐，马路行是同一组 b）。选右翼马路行里居中的那条
            int rows = Mathf.RoundToInt(east.h / east.cell);
            var roadRows = new List<int>(); for (int gy = 0; gy < rows; gy += CityConst.RoadEvery) roadRows.Add(gy);
            int gyB = roadRows[roadRows.Count / 2];
            float bz = east.Point(0, (gyB + 0.5f) * east.cell).z;
            float xA = main.Point(main.w - 0.5f * main.cell, 0).x, xB = east.Point(0.5f * east.cell, 0).x;
            BuildBridge(root, new Vector3(xA, topY - PadY, bz), new Vector3(xB, topY - PadY, bz), main.cell * 0.72f);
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

        // 岩壁贴图（u 沿周长可平铺，v = 0 顶 → 1 底）：顶上一圈草皮垂边，往下一层深褐土，再往下是暖粉 / 桃色岩石带紫色暗缝
        // （配霓虹夜色；层次的分界歪歪扭扭，不是规整的地层剖面）
        static Texture2D RockTex()
        {
            if (rockTex) return rockTex;
            int Wt = 256, Ht = 128; var px = new Color32[Wt * Ht]; var rng = new Rng(77);
            var grass = C("#5f8f4c"); var grassD = C("#4b7640"); var soil = C("#6e4a3c"); var soilD = C("#5a3a32");
            var r0 = C("#d99a8a"); var r1 = C("#b9788a"); var r2 = C("#8a5a7e"); var r3 = C("#5c3f66"); var crack = C("#3a2747");
            float Tile(float x, float y, float f) => Mathf.Lerp(Mathf.PerlinNoise(x * f, y * f), Mathf.PerlinNoise((x - Wt) * f, y * f), x / Wt);
            for (int y = 0; y < Ht; y++)
                for (int x = 0; x < Wt; x++)
                {
                    float v = y / (float)Ht;   // 0 = 上沿（uv.y = 0 采样第 0 行）
                    float n = Tile(x, y, 0.045f), n2 = Tile(x + 31, y + 7, 0.12f);
                    float g = 0.16f + Tile(x, 3, 0.07f) * 0.08f, s = g + 0.1f + (n - 0.5f) * 0.06f;
                    Color32 c;
                    if (v < g) c = n2 > 0.55f ? grassD : grass;
                    else if (v < s) c = n2 > 0.6f ? soilD : soil;
                    else
                    {
                        float b = v + (n - 0.5f) * 0.3f + (n2 - 0.5f) * 0.1f;
                        c = b < 0.45f ? r0 : b < 0.65f ? r1 : b < 0.85f ? r2 : r3;
                    }
                    px[y * Wt + x] = c;
                }
            // 岩块之间的暗缝：短的斜折线
            for (int i = 0; i < 40; i++)
            {
                float x = rng.Range(0, Wt), y = rng.Range(Ht * 0.3f, Ht), dx = rng.Range(-1.1f, 1.1f);
                int len = rng.Int(8, 28);
                for (int s = 0; s < len; s++) { x += dx + rng.Range(-0.5f, 0.5f); y += 1; if (y >= Ht) break; px[(int)y * Wt + ((int)x + Wt * 4) % Wt] = crack; }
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
