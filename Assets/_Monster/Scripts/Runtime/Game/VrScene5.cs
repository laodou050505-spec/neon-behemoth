// 12-16 VR 场景五「霓虹天穹」的场景件：
//   · VrDome（5-1 霓虹穹顶）：罩住整座城的六边形能量穹顶 —— 几乎透明，只有发光的细棱线（概念图 22/5-1）。
//     做法：二十面体细分成测地球（三角网），取它的对偶（每个三角面的中心相连）= 六边形 + 十二个五边形的网格；只留地平线以上的半球，
//     每条棱展开成一条朝球心外的细带子（宽度随距离放大，远处也看得见一条线）。四座塔各管一片（按方位分四块），塔倒了那片熄灭。
//     开场：棱线从地平线一格一格往上长，最后在天顶合拢，合拢的一圈迸火花（DomeOpen）
//   · 半径 8m：在可玩城区（±2.7m）外、远景楼群的雾里（雾 42m 收满），抬头看是一张罩在头顶的网，平视在远处楼顶上合拢
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrDome : MonoBehaviour
    {
        public const float Radius = 8f;
        /// <summary>12-18 5-1 穹顶实装玩法作用：穹顶现存有效扇区数（0..4），开启时压制玩家怒气回复，每拆 1 座封印塔碎裂一片解除 1/4 压制</summary>
        public static int ActiveSlices;
        Material mat, shellMat; GameView view; readonly List<Building> towers = new(); readonly float[] slice = { 1, 1, 1, 1 }; readonly bool[] down = new bool[4];
        public float grow = 1.05f, dim = 1;
        Vector3 center;

        public static VrDome Build(GameView view, Vector3 center, Vector3 front)
        {
            var sh = Shader.Find("Monster/VrDome"); if (!sh || view == null) return null;
            var go = new GameObject("VrDome"); var d = go.AddComponent<VrDome>(); d.view = view; d.center = center;
            go.transform.position = center; go.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(front, Vector3.up).normalized, Vector3.up);
            d.mat = new Material(sh) { name = "vr_dome" };
            go.AddComponent<MeshFilter>().sharedMesh = Mesh(6);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = d.mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            // 12-18 增加一层半透明能量防护膜半球壳，让穹顶真正像高能防护罩而非几根干瘪细线（因球内看 Back pass 有 0.24 衰减，需抬高强度才显出清晰光膜与扫描带）
            var shShell = Shader.Find("Monster/SealShield");
            if (shShell)
            {
                var sg = new GameObject("VrDomeMembrane"); sg.transform.SetParent(go.transform, false);
                sg.transform.localScale = Vector3.one * (Radius * 2.02f);
                sg.AddComponent<MeshFilter>().sharedMesh = CityMeshes.Sphere(24, 14);
                d.shellMat = new Material(shShell) { name = "vr_dome_membrane" };
                d.shellMat.SetColor("_Color", new Color(0.32f, 0.82f, 1.0f, 1f) * 1.55f);
                d.shellMat.SetFloat("_GroundY", center.y);
                d.shellMat.SetFloat("_HexScale", 16f);
                d.shellMat.SetFloat("_Alpha", 0.96f);
                var smr = sg.AddComponent<MeshRenderer>(); smr.sharedMaterial = d.shellMat;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; smr.receiveShadows = false;
            }
            // 每座塔按它相对玩家的方位归到四片里的哪一片（片 = 以正前方为 0、顺时针每 90° 一片）
            foreach (var t in view.game.city.towers) d.towers.Add(t);
            ActiveSlices = 4;
            return d;
        }

        /// <summary>方位角（相对穹顶正前方，度，顺时针）→ 片号</summary>
        static int SliceOf(float yaw) => Mathf.FloorToInt(Mathf.Repeat(yaw + 45, 360) / 90) & 3;
        int SliceOfTower(Building t)
        {
            var d = transform.InverseTransformPoint(t.Base); return SliceOf(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
        }

        // ── 网格 ──
        static Mesh Mesh(int sub)
        {
            // 二十面体
            float p = (1 + Mathf.Sqrt(5)) / 2;
            var v = new List<Vector3> { new(-1, p, 0), new(1, p, 0), new(-1, -p, 0), new(1, -p, 0), new(0, -1, p), new(0, 1, p), new(0, -1, -p), new(0, 1, -p), new(p, 0, -1), new(p, 0, 1), new(-p, 0, -1), new(-p, 0, 1) };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int[]> {
                new[]{0,11,5}, new[]{0,5,1}, new[]{0,1,7}, new[]{0,7,10}, new[]{0,10,11}, new[]{1,5,9}, new[]{5,11,4}, new[]{11,10,2}, new[]{10,7,6}, new[]{7,1,8},
                new[]{3,9,4}, new[]{3,4,2}, new[]{3,2,6}, new[]{3,6,8}, new[]{3,8,9}, new[]{4,9,5}, new[]{2,4,11}, new[]{6,2,10}, new[]{8,6,7}, new[]{9,8,1} };
            // 每个三角面细分成 sub² 个小三角（顶点按面内重心坐标生成，再投到球面；共用边上的点按坐标去重）
            var verts = new List<Vector3>(); var key = new Dictionary<Vector3Int, int>();
            int Get(Vector3 q) { q = q.normalized; var k = Vector3Int.RoundToInt(q * 10000); if (!key.TryGetValue(k, out int id)) { id = verts.Count; verts.Add(q); key[k] = id; } return id; }
            var tris = new List<int[]>();
            foreach (var t in f)
            {
                Vector3 a = v[t[0]], b = v[t[1]], c = v[t[2]];
                Vector3 P(int i, int j) => a + (b - a) * i / sub + (c - a) * j / sub;
                for (int i = 0; i < sub; i++)
                    for (int j = 0; i + j < sub; j++)
                    {
                        tris.Add(new[] { Get(P(i, j)), Get(P(i + 1, j)), Get(P(i, j + 1)) });
                        if (i + j < sub - 1) tris.Add(new[] { Get(P(i + 1, j)), Get(P(i + 1, j + 1)), Get(P(i, j + 1)) });
                    }
            }
            // 对偶：每个三角面一个点（中心投到球面）；两个三角面共用一条边 → 对偶网格里它们的中心之间连一条棱
            var cen = new Vector3[tris.Count];
            for (int i = 0; i < tris.Count; i++) cen[i] = (verts[tris[i][0]] + verts[tris[i][1]] + verts[tris[i][2]]).normalized;
            var edgeFace = new Dictionary<long, int>(); var edges = new List<(int, int)>();
            for (int i = 0; i < tris.Count; i++)
                for (int e = 0; e < 3; e++)
                {
                    int x = tris[i][e], y = tris[i][(e + 1) % 3]; long k = x < y ? (long)x * 100000 + y : (long)y * 100000 + x;
                    if (edgeFace.TryGetValue(k, out int other)) edges.Add((other, i)); else edgeFace[k] = i;
                }
            // 带子：只要两端都在地平线以上（略低一点也留，底边埋进远景雾里），宽度按半径给（8m 外约 2.4cm 宽）
            var V = new List<Vector3>(); var UV = new List<Vector2>(); var UV2 = new List<Vector2>(); var T = new List<int>();
            const float W = 0.0026f;   // 单位球上的半宽
            foreach (var (i, j) in edges)
            {
                Vector3 a = cen[i], b = cen[j]; if (a.y < -0.02f && b.y < -0.02f) continue;
                if (a.y < -0.02f) a = Vector3.Lerp(a, b, Mathf.InverseLerp(a.y, b.y, -0.02f)).normalized;
                if (b.y < -0.02f) b = Vector3.Lerp(b, a, Mathf.InverseLerp(b.y, a.y, -0.02f)).normalized;
                var side = Vector3.Cross(b - a, (a + b) * 0.5f).normalized * W;
                int n = V.Count;
                foreach (var (q, u) in new[] { (a, 0f), (b, 0f), (b, 1f), (a, 1f) })
                {
                    var pos = q + side * (u * 2 - 1);
                    V.Add(pos * Radius); UV.Add(new Vector2(u, 0));
                    float h = Mathf.Clamp01(Mathf.Asin(Mathf.Clamp(q.y, -1, 1)) / (Mathf.PI / 2));
                    float mid = Mathf.Atan2((a + b).x, (a + b).z) * Mathf.Rad2Deg;   // 同一条棱两端同一片（不在棱中间断色）
                    UV2.Add(new Vector2(h, SliceOf(mid)));
                }
                T.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            var m = new UnityEngine.Mesh { name = "vr_dome", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(V); m.SetUVs(0, UV); m.SetUVs(1, UV2); m.SetTriangles(T, 0);
            m.bounds = new Bounds(Vector3.up * Radius * 0.5f, new Vector3(Radius * 2.2f, Radius * 1.2f, Radius * 2.2f));
            return m;
        }

        void Update()
        {
            if (!mat || view == null || view.game == null) return;
            float dt = Time.deltaTime;
            foreach (var t in towers)
            {
                int s = SliceOfTower(t); if (t.h > 0 || down[s]) continue;
                down[s] = true;
                // 塔倒了：这一片的棱线熄掉（先闪两下）；倒塔那一侧的地平线迸一串火花
                var p = center + (t.Base - center).normalized * Radius * 0.96f; p.y = center.y + Radius * 0.12f;
                view.Sparks(p, 18, new Color(0.7f, 0.5f, 1f), 0.6f);
                MonsterAudio.Play("sfx_shield", t.Base, 0.6f, 0.55f);
            }
            int aliveS = 0;
            for (int s = 0; s < 4; s++)
            {
                if (!down[s]) { aliveS++; continue; }
                slice[s] = Mathf.MoveTowards(slice[s], 0, dt / 1.2f);
            }
            if (aliveS < ActiveSlices && view.game != null)
            {
                // 每瓦解一片穹顶扇区，立刻奖励怒气并弹窗提示
                view.game.AddRage(Cfg.RageMax * (aliveS == 0 ? 0.35f : 0.14f));
                if (aliveS == 0)
                {
                    MonsterAudio.Play("sfx_shield", center + Vector3.up * 2f, 0.95f, 0.65f);
                    view.Shake(0.28f);
                }
            }
            ActiveSlices = aliveS;
            float fl(int s) => slice[s] > 0 && slice[s] < 1 ? slice[s] * (Mathf.Sin(Time.time * 30) > 0 ? 1 : 0.3f) : slice[s];
            mat.SetVector("_Slice", new Vector4(fl(0), fl(1), fl(2), fl(3)));
            mat.SetFloat("_Grow", grow); mat.SetFloat("_K", dim);
            if (shellMat)
            {
                float avg = (slice[0] + slice[1] + slice[2] + slice[3]) * 0.25f * Mathf.Clamp01(grow);
                shellMat.SetFloat("_Alpha", 0.96f * avg * dim);
                shellMat.SetColor("_Color", Color.Lerp(new Color(0.75f, 0.35f, 1f), new Color(0.32f, 0.85f, 1f), avg) * (1.55f * avg));
            }
        }
        void OnDestroy() { ActiveSlices = 0; if (mat) Destroy(mat); if (shellMat) Destroy(shellMat); }
    }

    /// <summary>5-1 开场：穹顶从四面的地平线往上长，在天顶合拢（合拢那一刻顶上一圈火花 + 一声闷响）</summary>
    public class DomeOpen : VrEntry.IOpening
    {
        VrDome dome; GameView view; Vector3 c; bool closed, said;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f)
        {
            this.view = view; this.c = c;
            dome = VrDome.Build(view, c, f); if (dome) dome.grow = 0;
        }
        public void Tick(float t, bool quick)
        {
            if (!dome) return;
            float t0 = quick ? 0.4f : 3.4f, dur = quick ? 1.2f : 5.2f;
            float k = Mathf.Clamp01((t - t0) / dur);
            dome.grow = Mathf.Lerp(0, 1.05f, 1 - (1 - k) * (1 - k) * (1 - k * 0.4f));
            if (!said && t > t0) { said = true; MonsterAudio.Play("sfx_mech_charge", c + Vector3.up * 3, 0.5f, 0.45f); if (!quick) MonsterAudio.Voice("vr11_dome", true); }
            if (!closed && dome.grow > 0.98f)
            {
                closed = true;
                var top = c + Vector3.up * VrDome.Radius;
                for (int i = 0; i < 6; i++) view.Sparks(top + Random.insideUnitSphere * 0.6f, 14, i % 2 == 0 ? new Color(0.6f, 1f, 1f) : new Color(0.8f, 0.5f, 1f), 0.8f);
                MonsterAudio.Play("sfx_shield", c + Vector3.up * 2, 0.8f, 0.4f);
            }
        }
        public void End() { if (dome) dome.grow = 1.05f; }
    }

    /// <summary>
    /// 5-2 霓虹之巅：总部楼顶的能量核心（概念图 22/5-2）。一颗白紫色的能量球卡在一圈机械夹爪里，四座封印塔各射一道细光束汇进来。
    ///   · 一座塔倒了 → 它那道光束从塔那头断开、往核心缩回去（火花），一只夹爪崩飞掉到楼下，核心多一道裂光、抖得更厉害
    ///   · 最后一座倒了 → 核心先往里一缩，然后炸开（一圈光环 + 闪一下），剩下的夹爪全飞出去 —— 胜利过程接着走（之后是结局）
    ///   · 核心、光束、裂光都用 GameView 的即时特效（FxBlob / FxTube / FxRingQ）每帧画；夹爪是城里同一套贴图材质的实体零件
    /// </summary>
    public class VrCore : MonoBehaviour
    {
        GameView view; Vector3 core; readonly List<Building> towers = new();
        readonly List<(Transform t, Vector3 v, Vector3 w, bool off)> clamps = new();
        readonly Dictionary<Building, float> cut = new();   // 塔倒下后光束收回的进度（0 → 1）
        LineRenderer skyBeamOut, skyBeamIn; Material skyBeamMatOut, skyBeamMatIn;
        public float power;      // 开场：光束接通的进度（0 → 1）
        float boom = -1, cracks;
        static readonly Color Cy = new(0.35f, 0.9f, 1f), Vi = new(0.75f, 0.45f, 1f);
        const int NClamp = 6;

        public static VrCore Build(GameView view, CityBuilder builder)
        {
            if (view == null || view.game == null || VrHq.Top == Vector3.zero) return null;
            var c = new GameObject("VrCore").AddComponent<VrCore>(); c.view = view;
            // 楼顶高度按实际网格量（ModuleTower 给的 topY 含楼冠尖顶，偏高）：楼顶设备都摆在主屋面上，取它们的最低点；
            //   这些小设备（空调 / 水箱 / 天线锅）在之巅关拿掉，屋面让给核心
            var hq = GameObject.Find("HqTower"); float roof = VrHq.Top.y - 0.17f;
            if (hq)
            {
                float m = float.MaxValue;
                foreach (var r in hq.GetComponentsInChildren<Renderer>()) if (r.name.StartsWith("Prop_")) { m = Mathf.Min(m, r.bounds.min.y); r.gameObject.SetActive(false); }
                if (m < float.MaxValue) roof = m;
            }
            var foot = new Vector3(VrHq.Top.x, roof, VrHq.Top.z);
            c.core = foot + Vector3.up * 0.2f;
            c.hq = VrHq.Hq;
            c.towers.AddRange(view.game.city.towers);
            // 夹爪：六根斜撑从屋面上的一圈底座环斜着伸上去，顶端一块弧形爪片抱住核心；钢灰 / 深灰，城里同一套贴图材质（VrElevated.LitMat）
            VrElevated.EnsureMats();
            var ring = new VrElevated.MB();
            for (int i = 0; i < NClamp; i++)
            {
                float a0 = i * Mathf.PI * 2 / NClamp, a1 = (i + 1) * Mathf.PI * 2 / NClamp;
                Vector3 A = foot + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * 0.13f, B = foot + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * 0.13f;
                ring.Beam(A + Vector3.up * 0.008f, B + Vector3.up * 0.008f, 0.02f, 0.016f, VrElevated.CConcD);   // 底座环（六边形）
                ring.Box(A, Quaternion.LookRotation(A - foot, Vector3.up), new Vector3(0.03f, 0.022f, 0.03f), VrElevated.CSteel);   // 每根斜撑的脚座
            }
            ring.Beam(foot + Vector3.up * 0.002f, c.core - Vector3.up * 0.09f, 0.03f, 0.03f, VrElevated.CDark);   // 中间一根立柱托着
            var rgo = new GameObject("CoreBase"); rgo.transform.SetParent(c.transform, false);
            rgo.AddComponent<MeshFilter>().sharedMesh = ring.Make("core_base"); rgo.AddComponent<MeshRenderer>().sharedMaterial = VrElevated.LitMat;
            for (int i = 0; i < NClamp; i++)
            {
                float a = i * Mathf.PI * 2 / NClamp;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var mb = new VrElevated.MB();
                var root = new GameObject("Clamp" + i).transform; root.SetParent(c.transform, false);
                root.position = c.core; root.rotation = Quaternion.LookRotation(dir, Vector3.up);
                // 局部坐标：z = 朝外、y = 上，原点 = 核心球心。斜撑从脚座（外 0.13、下 0.2）伸到爪根（外 0.115、下 0.035）
                Vector3 p0 = new(0, -0.19f, 0.13f), p1 = new(0, -0.035f, 0.112f);
                mb.Beam(p0, p1, 0.02f, 0.02f, VrElevated.CSteel);
                // 爪片：三块拼成一段竖弧，包住球的侧面
                for (int k = -1; k <= 1; k++)
                {
                    float ang = k * 0.5f; var pp = new Vector3(0, Mathf.Sin(ang) * 0.11f - 0.022f, Mathf.Cos(ang) * 0.11f);
                    mb.Box(pp, Quaternion.Euler(-ang * Mathf.Rad2Deg, 0, 0), new Vector3(0.045f, 0.05f, 0.012f), k == 0 ? VrElevated.CConcD : VrElevated.CSteel);
                }
                var go = new GameObject("Mesh"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mb.Make("core_clamp");   // 顶点是 root 的局部坐标
                go.AddComponent<MeshRenderer>().sharedMaterial = VrElevated.LitMat;
                c.clamps.Add((root, Vector3.zero, Vector3.zero, false));
            }
            // 12-19 5-2 终极决战专属常驻能量天柱（双层 LineRenderer，直冲风暴夜穹，一眼区别于 4-2）
            var shAdd = Shader.Find("Monster/CityGlowAdd");
            if (shAdd)
            {
                LineRenderer MakeBeam(string nm, Color col, float w0, float w1, out Material matOut)
                {
                    var bgo = new GameObject(nm); bgo.transform.SetParent(c.transform, false);
                    matOut = new Material(shAdd) { name = nm };
                    matOut.SetColor("_Color", col);
                    var lr = bgo.AddComponent<LineRenderer>();
                    lr.sharedMaterial = matOut; lr.positionCount = 2; lr.useWorldSpace = true;
                    lr.startWidth = w0; lr.endWidth = w1; lr.numCapVertices = 2;
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                    lr.SetPosition(0, c.core); lr.SetPosition(1, c.core + Vector3.up * 4.8f);
                    return lr;
                }
                c.skyBeamOut = MakeBeam("CoreSkyBeamOut", new Color(1f, 0.22f, 0.65f, 0.55f), 0.14f, 0.34f, out c.skyBeamMatOut);
                c.skyBeamIn = MakeBeam("CoreSkyBeamIn", new Color(0.85f, 0.96f, 1f, 0.90f), 0.042f, 0.075f, out c.skyBeamMatIn);
            }
            return c;
        }
        void OnDestroy() { if (skyBeamMatOut) Destroy(skyBeamMatOut); if (skyBeamMatIn) Destroy(skyBeamMatIn); }

        void PopClamp(float speed)
        {
            for (int i = 0; i < clamps.Count; i++)
            {
                if (clamps[i].off) continue;
                var (t, _, _, _) = clamps[i];
                var outDir = t.forward; var v = outDir * speed * Random.Range(0.8f, 1.2f) + Vector3.up * speed * 0.8f;
                clamps[i] = (t, v, Random.onUnitSphere * 400, true);
                view.Sparks(t.position + outDir * 0.07f, 12, new Color(1f, 0.8f, 0.5f), 0.4f);
                MonsterAudio.Play("sfx_twang", t.position, 0.6f, 0.8f);
                return;
            }
        }

        // 12-17 总部能拆了：楼顶被拆低，核心连底座、夹爪一起往下掉到剩下的楼顶上（越掉越快，落定震一下），不悬空
        Building hq; float drop, dropV;
        void FollowRoof(float dt)
        {
            if (hq == null) return;
            float want = Mathf.Min(0, hq.TopH(hq.h) - hq.TopH(hq.maxH - 1)); // 最后一“层”是楼冠，底座原本坐在楼冠下那层楼板上
            if (want >= drop - 1e-4f) return;
            dropV += 2.6f * dt; float nd = Mathf.Max(want, drop - dropV * dt), d = nd - drop; drop = nd;
            transform.position += Vector3.up * d; core += Vector3.up * d;
            if (drop <= want + 1e-4f) { dropV = 0; if (view) { view.Shake(0.2f); view.AddDust(core + Vector3.down * 0.2f, 0.08f); view.Sparks(core, 16, Cy, 0.4f); } MonsterAudio.Play("sfx_clang", core, 0.7f, 0.6f); }
        }
        void Update()
        {
            if (view == null || view.game == null) return;
            float dt = Time.deltaTime, tm = Time.time;
            FollowRoof(dt);
            int alive = 0;
            foreach (var tw in towers)
            {
                if (tw.h > 0) { alive++; continue; }
                if (!cut.ContainsKey(tw))
                {
                    cut[tw] = 0; cracks += 1;
                    var top = MonsterGame.TopOf(tw) + Vector3.up * 0.05f;
                    view.Sparks(top, 16, Cy, 0.45f); view.Sparks(core, 10, Vi, 0.35f);
                    MonsterAudio.Play("sfx_shield", core, 0.7f, 0.5f + cracks * 0.08f);
                    view.Shake(0.08f);
                    PopClamp(0.6f);
                }
            }
            // 最后一座倒了：核心先缩、再炸开
            if (alive == 0 && towers.Count > 0 && boom < 0) boom = 0;
            if (boom >= 0) boom += dt;

            // 夹爪：掉下去的那几只按抛物线飞、翻滚，落到楼顶以下 1.5m 就收掉
            for (int i = 0; i < clamps.Count; i++)
            {
                var (t, v, w, off) = clamps[i]; if (!off || !t) continue;
                v += Vector3.down * 2.2f * dt; t.position += v * dt; t.Rotate(w * dt, Space.World);
                clamps[i] = (t, v, w, off);
                if (t.position.y < core.y - 1.6f) { Destroy(t.gameObject); clamps[i] = (null, v, w, off); }
            }
            if (boom > 0.55f) for (int i = 0; i < NClamp; i++) PopClamp(1.1f);
            if (boom > 0.55f && boom - dt <= 0.55f)
            {
                for (int i = 0; i < 3; i++) view.FxRingQ(core, Quaternion.Euler(i * 60, i * 40, 0), Vector3.one * 0.3f, i % 2 == 0 ? Cy : Vi);
                view.Sparks(core, 40, Color.white, 1.2f); view.OverlayPulse(0.35f); view.Shake(0.25f);
                MonsterAudio.Play("sfx_mech_charge", core, 0.9f, 0.4f);
            }

            // 核心
            float shrink = boom < 0 ? 1 : boom < 0.55f ? Mathf.Lerp(1, 0.35f, boom / 0.55f) : Mathf.Max(0, 1 - (boom - 0.55f) / 0.25f) * 0.35f;
            float wob = 1 + 0.04f * Mathf.Sin(tm * 5) + cracks * 0.025f * Mathf.Sin(tm * 23 + Mathf.Sin(tm * 7));
            float r = 0.085f * shrink * wob * Mathf.Lerp(0.4f, 1, power);
            if (r > 0.001f)
            {
                var halo = Vi; halo.a = 0.16f; view.FxBlob(core, r * 3.4f, halo);
                var body = Cy; body.a = 0.85f; view.FxBlob(core, r * 1.7f, body);
                view.FxBlob(core, r * 0.9f, Color.white);
                var r1 = Cy; r1.a = 0.8f; var r2 = Vi; r2.a = 0.8f;
                view.FxRingQ(core, Quaternion.Euler(tm * 70, tm * 30, 20), Vector3.one * r * 1.8f, r1);
                view.FxRingQ(core, Quaternion.Euler(-tm * 50, tm * 25 + 90, 70), new Vector3(r * 2.1f, r * 1.5f, r * 2.1f), r2);
                // 12-19 5-2 终极决战独有奇观：核心向天穹直冲而上的紫红能量天柱 + 空中脉冲扩环（一眼与 4-2 拉开最终战氛围）
                if (boom < 0 && power > 0.2f)
                {
                    float skyH = 4.5f * power;
                    float bp = 0.88f + 0.12f * Mathf.Sin(tm * 7f);
                    if (skyBeamOut) { skyBeamOut.enabled = true; skyBeamOut.SetPosition(0, core); skyBeamOut.SetPosition(1, core + Vector3.up * skyH); skyBeamOut.startWidth = 0.14f * bp; skyBeamOut.endWidth = 0.34f * bp; }
                    if (skyBeamIn) { skyBeamIn.enabled = true; skyBeamIn.SetPosition(0, core); skyBeamIn.SetPosition(1, core + Vector3.up * skyH); skyBeamIn.startWidth = 0.042f * bp; skyBeamIn.endWidth = 0.075f * bp; }
                    float ringY = Mathf.Repeat(tm * 0.85f, 1f);
                    var rcSky = new Color(1f, 0.35f, 0.78f, (1f - ringY) * 0.65f * power);
                    view.FxRingQ(core + Vector3.up * (0.25f + ringY * 2.6f), Quaternion.identity, Vector3.one * (r * (2.0f + ringY * 2.5f)), rcSky);
                }
                else
                {
                    if (skyBeamOut) skyBeamOut.enabled = false;
                    if (skyBeamIn) skyBeamIn.enabled = false;
                }
                // 裂光：每倒一座塔多一道，从球心往外刺出去、来回闪
                for (int k = 0; k < Mathf.Min(8, Mathf.CeilToInt(cracks * 2)); k++)
                {
                    var d = Quaternion.Euler(k * 67 + tm * 9, k * 113, 0) * Vector3.forward;
                    float fl = 0.5f + 0.5f * Mathf.Sin(tm * 17 + k * 2.1f);
                    var cc = Color.white; cc.a = 0.6f * fl; view.FxTube(core, core + d * r * (1.8f + fl), 0.004f, cc, 0);
                }
            }
            // 光束：每座塔顶一道细光束进核心（开场按 power 从塔顶往核心长；塔倒了从塔那头收回去）
            foreach (var tw in towers)
            {
                var top = MonsterGame.TopOf(tw) + Vector3.up * 0.05f;
                float c0 = cut.TryGetValue(tw, out float cv) ? cv : -1;
                if (c0 >= 0) { cut[tw] = c0 = Mathf.Min(1, c0 + dt / 0.5f); if (c0 >= 1) continue; }
                float u0 = c0 < 0 ? 0 : c0, u1 = Mathf.Clamp01(power);
                if (u1 <= u0) continue;
                var a = Vector3.Lerp(top, core, u0); var b = Vector3.Lerp(top, core, u1);
                float pulse = 0.8f + 0.2f * Mathf.Sin(tm * 9 - Vector3.Distance(top, core) * 6);
                var co = Vi; co.a = 0.45f; view.FxTube(a, b, 0.018f * pulse, co, 2);
                var cm = Cy; cm.a = 0.85f; view.FxTube(a, b, 0.008f * pulse, cm, 1);
                view.FxTube(a, b, 0.003f, Color.white, 0);
                if (c0 < 0) { var fc = Cy; fc.a = 0.5f; view.FxBlob(top, 0.02f, fc); }   // 塔顶发射口一团光
            }
        }
    }

    /// <summary>5-2 开场：总部大屏“最终防线” → 楼顶打开、核心亮起 → 四座塔的光束一道道接进核心</summary>
    public class SummitOpen : VrEntry.IOpening
    {
        HqScreen scr; VrCore core; int step;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f)
        {
            scr = VrHq.Build(builder);
            core = VrCore.Build(view, builder);
        }
        public void Tick(float t, bool quick)
        {
            float k = quick ? 0.25f : 1f;
            if (step == 0 && t > 3.4f * k) { step = 1; scr?.Show("霓虹动力", "最终防线", new Color(1f, 0.3f, 0.3f), true); if (!quick) MonsterAudio.Voice("vr12_core", true); }
            if (core) core.power = Mathf.Clamp01((t - 4.4f * k) / (2.0f * k));
        }
        public void End() { if (core) core.power = 1; }
    }
}
