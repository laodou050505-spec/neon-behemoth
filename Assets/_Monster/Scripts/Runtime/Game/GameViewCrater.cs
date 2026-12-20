// 12-18 第 4 步：弹坑（对象池 1 次 DrawCall）、墙面拳坑凹痕、楼塌残桩与弯曲钢筋、井盖弹跳、消防栓喷水、逐级损伤与街道全可破坏反馈、局部停电连锁。
// 所有批量持久效果均采用对象池 + 实例化合批，确保 Pico Space Pro 稳 90 帧。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public partial class GameView
    {
        // ═══════════ 1. 地面弹坑对象池（全局共享材质 + 真实复用对象池零运行时建删 GO + 外圈 3D 翘起碎沥青块走 FxBatch）═══════════
        class CraterRec { public Transform t; public MeshRenderer mr; public float alpha = 1, fade; public readonly List<(Matrix4x4 m, Color c)> rims = new(); }
        readonly List<CraterRec> craters = new();
        readonly Stack<(Transform t, MeshRenderer mr)> craterPool = new();
        const int CraterMax = 36;
        static Texture2D craterTex;
        static Material craterSharedMat, dentSharedMat;
        static Mesh flatQuad;

        static Mesh FlatQuad()
        {
            if (flatQuad) return flatQuad;
            var m = new Mesh { name = "crater_quad" };
            m.SetVertices(new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) });
            m.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            m.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            // ComicCard 着色器会乘顶点色 COLOR，不填在 Metal 下 alpha=0 隐身
            m.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
            m.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            m.RecalculateBounds();
            return flatQuad = m;
        }

        static float SStep(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / Mathf.Max(1e-5f, e1 - e0)); return t * t * (3f - 2f * t); }

        static Texture2D CraterTex()
        {
            if (craterTex) return craterTex;
            const int N = 128; var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "crater_tex", wrapMode = TextureWrapMode.Clamp };
            // 12-18 彻底告别假黑蜘蛛洞贴纸：自然低对比灰黑焦土 + 细碎不规则龟裂纹 + 沥青颗粒渐变融入路面
            float[] mainA = { 0.18f, 1.08f, 2.02f, 3.14f, 4.35f, 5.42f };
            float[] mainL = { 0.86f, 0.72f, 0.82f, 0.68f, 0.88f, 0.76f };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x / (N - 1f)) * 2f - 1f, v = (y / (N - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
                    if (ang < 0) ang += Mathf.PI * 2f;
                    float n1 = Mathf.PerlinNoise(x * 0.08f + 4.2f, y * 0.08f + 9.1f);
                    float n2 = Mathf.PerlinNoise(x * 0.24f + 1.7f, y * 0.24f + 6.3f);
                    float rn = r + (n1 - 0.5f) * 0.26f;
                    // 柔和碎石焦土中心（不再死黑成墨团）
                    float scorch = (1f - SStep(0.10f, 0.56f, rn)) * (0.65f + 0.35f * n2);
                    float dustRing = Mathf.Exp(-Mathf.Pow((rn - 0.52f) / 0.14f, 2f)) * (0.5f + 0.5f * n2);
                    // 细锐不规则龟裂纹（线宽更细、不呈辐射蜘蛛脚）
                    float crack = 0f;
                    float zig = (n1 - 0.5f) * 0.32f + Mathf.Sin(r * 22f) * 0.03f;
                    for (int i = 0; i < mainA.Length; i++)
                    {
                        float d = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, (mainA[i] + zig * ((i & 1) == 0 ? 1f : -1f)) * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                        float arc = d * Mathf.Max(r, 0.16f);
                        float lenFade = (1f - SStep(mainL[i] * 0.45f, mainL[i], r)) * SStep(0.14f, 0.26f, r);
                        float w = Mathf.Lerp(0.014f, 0.0045f, r);
                        crack = Mathf.Max(crack, (1f - SStep(w * 0.35f, w, arc)) * lenFade);
                    }
                    float a = Mathf.Clamp01(scorch * 0.78f + dustRing * 0.48f + crack * 0.85f);
                    a *= 1f - SStep(0.84f, 0.98f, r);
                    Color col = Color.Lerp(new Color(0.16f, 0.15f, 0.17f), new Color(0.42f, 0.40f, 0.39f), Mathf.Clamp01(dustRing * 0.9f + n2 * 0.35f));
                    col = Color.Lerp(col, new Color(0.06f, 0.055f, 0.065f), Mathf.Clamp01(crack * 0.85f + (1f - SStep(0.05f, 0.26f, rn)) * 0.55f));
                    px[y * N + x] = new Color(col.r, col.g, col.b, a);
                }
            tex.SetPixels(px); tex.Apply(true);
            return craterTex = tex;
        }

        static Material SharedCraterMat()
        {
            if (craterSharedMat) return craterSharedMat;
            craterSharedMat = new Material(Shader.Find("Monster/ComicCard")) { name = "crater_shared", renderQueue = 3010 };
            craterSharedMat.mainTexture = CraterTex();
            craterSharedMat.color = Color.white;
            return craterSharedMat;
        }

        static Material SharedDentMat()
        {
            if (dentSharedMat) return dentSharedMat;
            dentSharedMat = new Material(Shader.Find("Monster/ComicCard")) { name = "wall_dent_shared", renderQueue = 3012 };
            dentSharedMat.mainTexture = CraterTex();
            dentSharedMat.color = new Color(0.92f, 0.91f, 0.94f, 0.94f);
            return dentSharedMat;
        }

        /// <summary>12-20 精确判定坐标 p 是否落在海域/河道水域之上（严禁误判岸堤上的桥头堡与码头陆地）</summary>
        public bool IsOverWater(Zone z, Vector3 p)
        {
            if (z == null) return false;
            if (z.harbor)
            {
                float b = Vector3.Dot(p - z.origin, z.v);
                if (b >= z.WaterB + 0.025f) return true;
            }
            if (VrLevels.On && VrLevels.Cur != null && !string.IsNullOrEmpty(VrLevels.Cur.water))
            {
                // 跨海大桥水域在桥头堡外侧海域（离陆地边缘 > 0.14m 才算真正水域，不误伤岸边桥头堡）
                if (!z.LandNear(p, 0.14f)) return true;
            }
            return false;
        }

        /// <summary>在地面 p 处砸出一个永久弹坑（半径 r），附带碎沥青迸飞、偶发井盖弹跳与消防栓喷水；水域仅出水花涟漪</summary>
        public void AddCrater(Vector3 p, float r, bool extras = true)
        {
            if (game == null || game.city == null || game.city.zones.Count == 0) return;
            var z = NearestZone(p);
            if (z == null) return;
            if (IsOverWater(z, p))
            {
                Splash(new Vector3(p.x, z.origin.y - 0.01f, p.z), Mathf.Clamp(r * 0.75f, 0.04f, 0.14f));
                return;
            }
            if (!z.LandNear(p, 0.01f)) return;
            float gy = z.origin.y;
            float rad = Mathf.Clamp(r, 0.035f * game.S, 0.22f * (VrLevels.On ? 1.5f : 1f));
            // 抬高至人行道/广场铺装之上（8.5mm），杜绝被地砖遮挡或 Z-fighting；12-19 走真实对象池复用避免运行时建删 GO
            var pos = new Vector3(p.x, gy + 0.0085f + (craters.Count % 7) * 0.00022f, p.z);
            Transform t; MeshRenderer mr;
            if (craterPool.Count > 0)
            {
                (t, mr) = craterPool.Pop();
                if (!t) { t = null; mr = null; }
            }
            else { t = null; mr = null; }
            if (!t)
            {
                var go = new GameObject("Crater"); go.transform.SetParent(fxRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = FlatQuad();
                mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = SharedCraterMat(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                t = go.transform;
            }
            else
            {
                t.gameObject.SetActive(true);
                if (mr) mr.SetPropertyBlock(null);
            }
            t.SetPositionAndRotation(pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            // 360° 随机旋转打破重复感（严禁负缩放单面片触发背面剔除），共享材质避免运行时 new Material 卡顿
            t.localScale = new Vector3(rad * 2f, 1f, rad * 2f);
            var crec = new CraterRec { t = t, mr = mr };
            // 12-18 弹坑外圈 9 块向上翘起 22°–42° 的 3D 碎沥青/混凝土翻边块环（近看有真实立体坑沿体积感）
            for (int ri = 0; ri < 9; ri++)
            {
                float a = ri * Mathf.PI * 2f / 9f + Random.Range(-0.22f, 0.22f);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float dist = rad * Random.Range(0.42f, 0.56f);
                float bw = rad * Random.Range(0.22f, 0.34f);
                float bh = rad * Random.Range(0.065f, 0.125f);
                float bd = rad * Random.Range(0.16f, 0.26f);
                var rp = new Vector3(p.x + dir.x * dist, gy + bh * 0.32f, p.z + dir.z * dist);
                // 朝外倾斜翘起，露出内侧浅灰混凝土断面、外侧深黑沥青壳
                var rq = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(Random.Range(-42f, -20f), Random.Range(-15f, 15f), Random.Range(-10f, 10f));
                var rc = (ri & 1) == 0 ? new Color(0.22f, 0.21f, 0.24f, 1f) : new Color(0.46f, 0.44f, 0.43f, 1f);
                crec.rims.Add((Matrix4x4.TRS(rp, rq, new Vector3(bw, bh, bd)), rc));
            }
            craters.Add(crec);
            // 超上限：标记最早的淡出
            int active = 0; foreach (var c in craters) if (c.fade <= 0) active++;
            if (active > CraterMax) foreach (var c in craters) if (c.fade <= 0) { c.fade = 0.01f; break; }

            // 翻起的深色柏油碎块迸飞
            for (int i = 0; i < 6; i++)
            {
                float ang = i * Mathf.PI * 2f / 6f + Random.Range(-0.3f, 0.3f);
                var d = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                rubs.Add(new Rub
                {
                    p = pos + d * rad * 0.35f + Vector3.up * 0.005f,
                    s = new Vector3(rad * 0.24f, rad * 0.08f, rad * 0.2f), r = Random.rotation,
                    v = d * Random.Range(0.08f, 0.2f) + Vector3.up * Random.Range(0.12f, 0.26f),
                    spin = Random.insideUnitSphere * 12, z = z, c = new Color(0.18f, 0.18f, 0.2f), floor = gy, check = 0.3f
                });
            }
            if (!extras) return;
            // 35% 概率弹起旋转铁井盖
            if (Random.value < 0.35f)
            {
                rubs.Add(new Rub
                {
                    p = pos + Vector3.up * 0.008f, s = new Vector3(rad * 0.36f, rad * 0.05f, rad * 0.36f), r = Quaternion.identity,
                    v = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(0.32f, 0.52f), Random.Range(-0.08f, 0.08f)),
                    spin = new Vector3(14f, 6f, 11f), z = z, c = new Color(0.28f, 0.3f, 0.34f), floor = gy, check = 0.3f
                });
                MonsterAudio.Play("sfx_clang", pos, 0.32f, 1.35f);
            }
            // 12-18 附近楼塌/砸地触发小范围停稳弃车震动防盗警报（收紧半径避免半城一起闪双闪）
            float alarmR = VrLevels.On ? 0.34f : 0.22f;
            if (Traffic.TriggerCarAlarms(pos, alarmR, out var carPos) > 0 && Time.time > carAlarmAudioCd)
            {
                carAlarmAudioCd = Time.time + 2.2f;
                MonsterAudio.Play("sfx_horn", carPos, 0.24f, 2.15f);
            }
            // 18% 概率在重砸弹坑边缘冒起一处小火 + 持续黑烟（雨天关火苗更小、带雨雾压制）
            if (extras && Random.value < 0.18f) AddSmallFire(pos + new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)).normalized * rad * 0.5f, Random.Range(6f, 10f));
            // 24% 概率触发街边消防栓喷水柱
            if (hydrants.Count < 4 && Random.value < 0.24f)
            {
                var hp = pos + new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)).normalized * rad * 0.85f;
                hp.y = gy + 0.004f;
                hydrants.Add(new Hydrant { p = hp, life = Random.Range(4f, 6.5f), h = rad * 2.2f });
                MonsterAudio.Play("sfx_splash", hp, 0.4f, 1.35f);
            }
        }

        // ═══════════ 2. 消防栓喷水柱 ═══════════
        class Hydrant { public Vector3 p; public float age, life, h, cd; }
        readonly List<Hydrant> hydrants = new();

        // ═══════════ 3. 墙面拳坑凹痕（12-19 稳 90 帧重构：1 张复用对象池贴花 + 3D 暗腔/崩碴/钢筋并入 FxBatch 零 GO 实例化，告别单拳新建 14 个 GO）═══════════
        class WallDentRec
        {
            public Transform t, host; public Vector3 hostP0;
            public readonly List<(Matrix4x4 m, Color c)> parts = new();
            public readonly List<Matrix4x4> rebars = new();
        }
        readonly List<WallDentRec> wallDents = new();
        readonly Stack<Transform> dentPool = new();
        const int DentMax = 36;
        static readonly Dictionary<Mesh, Vector3[]> meshSampleCache = new();
        static Vector3[] SampleMeshVerts(Mesh mesh)
        {
            if (meshSampleCache.TryGetValue(mesh, out var arr)) return arr;
            var vs = mesh.vertices;
            int step = Mathf.Max(1, vs.Length / 140);
            int cnt = (vs.Length + step - 1) / step;
            arr = new Vector3[cnt];
            for (int i = 0, o = 0; i < vs.Length; i += step) arr[o++] = vs[i];
            if (meshSampleCache.Count > 256) meshSampleCache.Clear();
            meshSampleCache[mesh] = arr;
            return arr;
        }
        public void AddWallDent(Building b, int storeyIdx, Vector3 hitPos, Vector3 hitDir, float rad)
        {
            if (b == null || builder == null) return;
            var bv = builder.View(b.id); if (!bv || bv.storeys == null || storeyIdx < 0 || storeyIdx >= bv.storeys.Length) return;
            var host = bv.storeys[storeyIdx]; if (!host || !host.gameObject.activeInHierarchy) return;
            BuildingFoot(b, out var bc, out float hw, out float hd);
            var n = hitDir.sqrMagnitude > 1e-6f ? -new Vector3(hitDir.x, 0, hitDir.z).normalized : (hitPos - bc); n.y = 0;
            if (n.sqrMagnitude < 1e-6f) n = Vector3.forward; else n.Normalize();
            float du = Vector3.Dot(n, b.zone.u), dv = Vector3.Dot(n, b.zone.v);
            Vector3 wallN = Mathf.Abs(du) > Mathf.Abs(dv) ? b.zone.u * Mathf.Sign(du) : b.zone.v * Mathf.Sign(dv);
            Vector3 wallT = Vector3.Cross(Vector3.up, wallN).normalized;

            // 12-18 彻底杜绝高层外墙拳坑浮空：
            //   · 严禁拿宽底层裙房 storeys[0] 或乱乘 1.13f 外扩往窄高层墙上贴！
            //   · 精确测量“当前受击楼层 host 自身”主墙体的外表面法向距离（排除招牌/细天线，只看该层本体网格），
            //     再把拳坑严丝合缝贴在该楼层真实墙面上（略向内嵌 0.001m 让碎边咬住墙体，彻底告别浮空）
            float halfSpan = Mathf.Abs(du) > Mathf.Abs(dv) ? hw : hd;
            float outerSpan = -9f;
            float wy = Mathf.Clamp(hitPos.y, b.Base.y + b.TopH(storeyIdx) + 0.006f, b.Base.y + b.TopH(storeyIdx + 1) - 0.006f);
            float maxOff = (Mathf.Abs(du) > Mathf.Abs(dv) ? hd : hw) * 0.52f;
            float tOff = Mathf.Clamp(Vector3.Dot(hitPos - bc, wallT), -maxOff, maxOff);
            foreach (var mf in host.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || mf.name.Contains("Sign") || mf.name.Contains("Dent") || mf.name.Contains("Crack")) continue;
                var mesh = mf.sharedMesh; var tr = mf.transform;
                if (mesh.isReadable && mesh.vertexCount > 0)
                {
                    var vs = SampleMeshVerts(mesh);
                    float maxInBand = -9f;
                    for (int vi = 0; vi < vs.Length; vi++)
                    {
                        var vp = tr.TransformPoint(vs[vi]);
                        if (Mathf.Abs(vp.y - wy) > Mathf.Max(0.024f, b.modH * 0.35f)) continue;
                        if (Mathf.Abs(Vector3.Dot(vp - bc, wallT) - tOff) > Mathf.Max(0.03f, halfSpan * 0.45f)) continue;
                        float dN = Vector3.Dot(vp - bc, wallN);
                        if (dN > maxInBand) maxInBand = dN;
                    }
                    if (maxInBand > outerSpan) outerSpan = maxInBand;
                }
                else
                {
                    var lb = mesh.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var lp = lb.center + Vector3.Scale(lb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                        outerSpan = Mathf.Max(outerSpan, Vector3.Dot(tr.TransformPoint(lp) - bc, wallN));
                    }
                }
            }
            if (outerSpan < halfSpan * 0.45f || outerSpan > halfSpan * 1.12f) outerSpan = halfSpan;
            var wp = new Vector3(bc.x, wy, bc.z) + wallN * (outerSpan + 0.0008f) + wallT * tOff;

            float sz = Mathf.Clamp(rad * 1.35f, 0.038f, Mathf.Min(hw * 2f, hd * 2f) * 0.46f);
            var faceRot = Quaternion.LookRotation(wallN, Vector3.up);
            // 1) 从对象池复用贴墙碎裂辐射层（0 个新建子 GO）
            Transform decalT = null;
            while (dentPool.Count > 0 && !decalT) decalT = dentPool.Pop();
            if (!decalT)
            {
                var decalGo = new GameObject("WallCrack"); decalGo.transform.SetParent(fxRoot, false);
                decalGo.AddComponent<MeshFilter>().sharedMesh = FlatQuad();
                var mr = decalGo.AddComponent<MeshRenderer>(); mr.sharedMaterial = SharedDentMat(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                decalT = decalGo.transform;
            }
            else decalT.gameObject.SetActive(true);
            decalT.SetPositionAndRotation(wp, faceRot * Quaternion.Euler(90f, 0f, 0f) * Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up));
            decalT.localScale = new Vector3(sz, 1f, sz);

            var rec = new WallDentRec { t = decalT, host = host, hostP0 = host.position };
            var rootMat = Matrix4x4.TRS(wp, faceRot, Vector3.one);
            float holeR = sz * 0.22f;
            // 2) 12-20 升级复杂立体墙面创口：三层嵌套锯齿暗腔 + 5 条两段折线放射细裂纹 + 9 块带碎窗/外墙原色崩边碎碴 + 5 根弯折纤细钢筋
            var cavityCol = new Color(0.07f, 0.075f, 0.10f, 1f);
            var innerWallCol = new Color(0.24f, 0.23f, 0.27f, 1f);
            var glassShardCol = new Color(0.28f, 0.44f, 0.56f, 1f);
            for (int k = 0; k < 4; k++)
            {
                float a = k * 45f + Random.Range(-14f, 14f);
                var lp = new Vector3(Random.Range(-0.14f, 0.14f) * holeR, Random.Range(-0.14f, 0.14f) * holeR, 0.0003f);
                rec.parts.Add((rootMat * Matrix4x4.TRS(lp, Quaternion.Euler(0, 0, a), new Vector3(holeR * Random.Range(1.05f, 1.38f), holeR * Random.Range(0.75f, 1.05f), 0.0009f)), innerWallCol));
                rec.parts.Add((rootMat * Matrix4x4.TRS(lp + Vector3.forward * 0.0004f, Quaternion.Euler(0, 0, a + 20f), new Vector3(holeR * Random.Range(0.68f, 0.96f), holeR * Random.Range(0.48f, 0.72f), 0.0011f)), cavityCol));
            }
            for (int r = 0; r < 5; r++)
            {
                float ang = r * 72f + Random.Range(-18f, 18f);
                float rad1 = ang * Mathf.Deg2Rad;
                var dir1 = new Vector2(Mathf.Cos(rad1), Mathf.Sin(rad1));
                float len1 = holeR * Random.Range(0.85f, 1.35f);
                var p1 = dir1 * (holeR * 0.52f + len1 * 0.5f);
                rec.parts.Add((rootMat * Matrix4x4.TRS(new Vector3(p1.x, p1.y, 0.0006f), Quaternion.Euler(0, 0, ang), new Vector3(len1, holeR * 0.14f, 0.0008f)), cavityCol));
                float ang2 = ang + Random.Range(-36f, 36f);
                float rad2 = ang2 * Mathf.Deg2Rad;
                float len2 = holeR * Random.Range(0.55f, 0.95f);
                var p2 = dir1 * (holeR * 0.52f + len1) + new Vector2(Mathf.Cos(rad2), Mathf.Sin(rad2)) * (len2 * 0.48f);
                rec.parts.Add((rootMat * Matrix4x4.TRS(new Vector3(p2.x, p2.y, 0.0005f), Quaternion.Euler(0, 0, ang2), new Vector3(len2, holeR * 0.09f, 0.0007f)), cavityCol));
            }
            var rimCol = Color.Lerp(BuildingTint(b), new Color(0.55f, 0.53f, 0.51f), 0.52f);
            rimCol.a = 1f;
            const int nRim = 9;
            for (int k = 0; k < nRim; k++)
            {
                float ang = (k + Random.Range(-0.22f, 0.22f)) * (Mathf.PI * 2f / nRim);
                float rr = holeR * Random.Range(0.62f, 0.95f);
                var lp = new Vector3(Mathf.Cos(ang) * rr, Mathf.Sin(ang) * rr, 0.0011f);
                var lq = Quaternion.Euler(Random.Range(-16f, 16f), Random.Range(-16f, 16f), ang * Mathf.Rad2Deg + Random.Range(-22f, 22f));
                var ls = new Vector3(holeR * Random.Range(0.24f, 0.42f), holeR * Random.Range(0.12f, 0.22f), Mathf.Clamp(holeR * 0.14f, 0.0012f, 0.0026f));
                rec.parts.Add((rootMat * Matrix4x4.TRS(lp, lq, ls), k % 4 == 0 ? glassShardCol : (k % 3 == 0 ? innerWallCol : rimCol)));
            }
            // 4) 从破洞内部折弯探出的 5 根纤细暗锈钢筋
            for (int k = 0; k < 5; k++)
            {
                float ang = k * 1.25f + Random.Range(0f, 0.8f);
                var lp = new Vector3(Mathf.Cos(ang) * holeR * 0.30f, Mathf.Sin(ang) * holeR * 0.30f, 0.0026f);
                var lq = Quaternion.Euler(Random.Range(-32f, 32f), Random.Range(-32f, 32f), ang * Mathf.Rad2Deg);
                var ls = new Vector3(0.0011f, holeR * Random.Range(0.60f, 0.96f), 0.0011f);
                rec.rebars.Add(rootMat * Matrix4x4.TRS(lp, lq, ls));
            }

            wallDents.Add(rec);
            while (wallDents.Count > DentMax)
            {
                var old = wallDents[0]; wallDents.RemoveAt(0);
                if (old.t) { old.t.gameObject.SetActive(false); dentPool.Push(old.t); }
            }
        }

        // ═══════════ 4. 倒塌残桩与弯曲钢筋（12-18 升级：高低参差锯齿断墙 + 碎砖斜坡裙边 + 两段 L 形折弯暗锈钢筋，全走共享 FxBatch）═══════════
        class StumpRec
        {
            public int bId = -1;
            public bool isCutCap, isStation;
            public Vector3 emitPos;
            public float smokeCd, sparkCd;
            public readonly List<(Matrix4x4 m, Color c)> blocks = new();
            public readonly List<Matrix4x4> rebars = new();
        }
        readonly List<StumpRec> stumps = new();
        FxBatch stumpBatch, rebarBatch;
        const int StumpMax = 260;

        /// <summary>12-18 大楼被拦腰截断后，在剩余半截楼顶面生成焦灰混凝土断茬与外露短钢筋（告别削平的切豆腐平面）</summary>
        public void AddCutCap(Building b, int toStoreys)
        {
            if (b == null || b.kind == BuildingKind.Tower) return;
            stumps.RemoveAll(s => s.bId == b.id && s.isCutCap);
            if (toStoreys <= 0) return;
            BuildingFoot(b, out var bc, out float hw, out float hd);
            float topY = b.Base.y + b.TopH(toStoreys);
            var rot = Quaternion.LookRotation(b.zone.v, Vector3.up);
            var baseCol = Color.Lerp(BuildingTint(b), new Color(0.32f, 0.30f, 0.32f), 0.72f);
            var darkCol = new Color(0.18f, 0.17f, 0.20f, 1f);
            var rec = new StumpRec { bId = b.id, isCutCap = true, isStation = b.kind == BuildingKind.Station, emitPos = new Vector3(bc.x, topY + 0.01f, bc.z), smokeCd = Random.Range(0.2f, 0.8f), sparkCd = Random.Range(0.6f, 2.2f) };
            var rng = new System.Random(b.id * 131 + toStoreys * 17);
            float Rn(float a, float b2) => a + (float)rng.NextDouble() * (b2 - a);
            // 焦灰断层顶板（严丝合缝略内收 4%，不悬空）
            rec.blocks.Add((Matrix4x4.TRS(new Vector3(bc.x, topY + 0.002f, bc.z), rot, new Vector3(hw * 1.92f, 0.005f, hd * 1.92f)), darkCol));
            // 4 块参差断裂残角水泥块
            for (int i = 0; i < 4; i++)
            {
                float sx = (i % 2 == 0 ? -1f : 1f) * hw * Rn(0.45f, 0.65f);
                float sz = (i < 2 ? -1f : 1f) * hd * Rn(0.45f, 0.65f);
                float bh = Mathf.Clamp(b.modH * Rn(0.16f, 0.34f), 0.006f, 0.024f);
                var pos = new Vector3(bc.x, topY + bh * 0.42f, bc.z) + b.zone.u * sx + b.zone.v * sz;
                var q = rot * Quaternion.Euler(Rn(-12f, 12f), Rn(-10f, 10f), Rn(-12f, 12f));
                rec.blocks.Add((Matrix4x4.TRS(pos, q, new Vector3(hw * Rn(0.45f, 0.72f), bh, hd * Rn(0.45f, 0.72f))), baseCol));
            }
            // 6 根斜探出的折弯暗锈钢筋
            float tk = Mathf.Clamp(Mathf.Min(hw, hd) * 0.05f, 0.0022f, 0.0052f);
            for (int i = 0; i < 6; i++)
            {
                float ang = i * (Mathf.PI * 2f / 6f) + Rn(-0.3f, 0.3f);
                var pos = new Vector3(bc.x, topY + 0.003f, bc.z) + b.zone.u * (Mathf.Cos(ang) * hw * 0.65f) + b.zone.v * (Mathf.Sin(ang) * hd * 0.65f);
                float len = Mathf.Clamp(b.modH * Rn(0.28f, 0.56f), 0.012f, 0.042f);
                var rq = Quaternion.Euler(Rn(-26f, 26f), Rn(0f, 360f), Rn(-26f, 26f));
                rec.rebars.Add(Matrix4x4.TRS(pos + rq * (Vector3.up * len * 0.5f), rq, new Vector3(tk, len, tk)));
            }
            stumps.Add(rec);
            if (stumps.Count > StumpMax) stumps.RemoveAt(0);
        }

        /// <summary>12-20 精细真实建筑残基构造器（告别简单方块+粗木棍：地下基坑暗槽 + 破损外墙残角 + 错层斜塌薄楼板 + 截断钢柱横梁 + 柱位成束纤细钢筋网 + 砖石/玻璃/管道建材杂物）</summary>
        void BuildDetailedFoundation(StumpRec rec, Vector3 bc, float gy, Vector3 u, Vector3 v, float hw, float hd, float sh, Color wallTint, bool isSteel, System.Random rng)
        {
            float Rn(float a, float b2) => a + (float)rng.NextDouble() * (b2 - a);
            var rot = Quaternion.LookRotation(v, Vector3.up);
            var slabCol = Color.Lerp(wallTint, new Color(0.50f, 0.49f, 0.50f), 0.62f); slabCol.a = 1f;
            var concDark = new Color(0.24f, 0.23f, 0.26f, 1f);
            var pitDark = new Color(0.11f, 0.11f, 0.13f, 1f);
            var wallCol = Color.Lerp(wallTint, new Color(0.45f, 0.43f, 0.44f), 0.35f); wallCol.a = 1f;
            var brickCol = new Color(0.56f, 0.31f, 0.25f, 1f);
            var steelCol = new Color(0.26f, 0.28f, 0.33f, 1f);
            var glassCol = new Color(0.32f, 0.52f, 0.64f, 1f);
            var pipeCol = new Color(0.62f, 0.63f, 0.66f, 1f);

            // 1) 外框承台与中央深暗基坑凹槽（展现底层中空结构纵深，彻底告别实心灰块）
            rec.blocks.Add((Matrix4x4.TRS(new Vector3(bc.x, gy + 0.005f, bc.z), rot, new Vector3(hw * 2.04f, 0.009f, hd * 2.04f)), concDark));
            rec.blocks.Add((Matrix4x4.TRS(new Vector3(bc.x, gy + 0.0095f, bc.z), rot, new Vector3(hw * 1.38f, 0.003f, hd * 1.38f)), pitDark));

            // 2) 四周外围残破 L 形墙角与锯齿状砖混矮墙（薄墙体结构，非笨重实心大方块）
            float wallT = Mathf.Clamp(Mathf.Min(hw, hd) * 0.16f, 0.005f, 0.018f);
            for (int ci = 0; ci < 4; ci++)
            {
                float sx = (ci & 1) == 0 ? -1f : 1f;
                float sz = ci < 2 ? -1f : 1f;
                float hCorner = sh * Rn(0.55f, 1.12f);
                // 沿 U 方向半截断墙
                float lu = hw * Rn(0.52f, 0.92f);
                var pu = new Vector3(bc.x, gy + hCorner * 0.46f, bc.z) + u * (sx * (hw * 0.88f - lu * 0.42f)) + v * (sz * hw * 0f + sz * hd * 0.86f);
                var qu = rot * Quaternion.Euler(Rn(-6f, 6f), Rn(-4f, 4f), Rn(-7f, 7f));
                rec.blocks.Add((Matrix4x4.TRS(pu, qu, new Vector3(lu, hCorner, wallT)), (ci & 1) == 0 ? wallCol : slabCol));
                // 沿 V 方向半截断墙（高低错落形成残缺墙角）
                float h2 = hCorner * Rn(0.52f, 0.90f);
                float lv = hd * Rn(0.48f, 0.88f);
                var pv = new Vector3(bc.x, gy + h2 * 0.46f, bc.z) + u * (sx * hw * 0.86f) + v * (sz * (hd * 0.88f - lv * 0.42f));
                var qv = rot * Quaternion.Euler(Rn(-7f, 7f), Rn(-4f, 4f), Rn(-6f, 6f));
                rec.blocks.Add((Matrix4x4.TRS(pv, qv, new Vector3(wallT, h2, lv)), ci % 2 == 1 ? brickCol : wallCol));
            }

            // 3) 4 块斜塌错层折断薄预制楼板（带明显倾斜叠压感，露出建筑层板厚度）
            for (int si = 0; si < 4; si++)
            {
                float su = Rn(-0.48f, 0.48f) * hw, sv = Rn(-0.48f, 0.48f) * hd;
                float slabW = hw * Rn(0.68f, 1.08f), slabD = hd * Rn(0.55f, 0.92f);
                float slabH = Mathf.Clamp(sh * Rn(0.14f, 0.24f), 0.004f, 0.014f);
                var sp = new Vector3(bc.x, gy + sh * Rn(0.20f, 0.48f), bc.z) + u * su + v * sv;
                var sq = rot * Quaternion.Euler(Rn(-26f, 26f), Rn(-32f, 32f), Rn(-24f, 24f));
                rec.blocks.Add((Matrix4x4.TRS(sp, sq, new Vector3(slabW, slabH, slabD)), si % 2 == 0 ? slabCol : wallCol));
            }

            // 4) 截断承重立柱与斜搭工字钢梁（建筑结构骨架核心）
            float colW = Mathf.Clamp(Mathf.Min(hw, hd) * 0.14f, 0.005f, 0.016f);
            Vector2[] colPos = { new(-0.62f, -0.62f), new(0.62f, -0.62f), new(-0.62f, 0.62f), new(0.62f, 0.62f) };
            for (int k = 0; k < 4; k++)
            {
                float ch = sh * Rn(0.65f, 1.25f);
                var cp = new Vector3(bc.x, gy + ch * 0.46f, bc.z) + u * (colPos[k].x * hw) + v * (colPos[k].y * hd);
                var cq = rot * Quaternion.Euler(Rn(-10f, 10f), Rn(-8f, 8f), Rn(-10f, 10f));
                rec.blocks.Add((Matrix4x4.TRS(cp, cq, new Vector3(colW, ch, colW)), isSteel ? steelCol : concDark));
            }
            for (int bi = 0; bi < 3; bi++)
            {
                float blen = Mathf.Max(hw, hd) * Rn(0.85f, 1.35f);
                float bt = colW * 0.65f;
                var bp = new Vector3(bc.x, gy + sh * Rn(0.24f, 0.56f), bc.z) + u * (Rn(-0.45f, 0.45f) * hw) + v * (Rn(-0.45f, 0.45f) * hd);
                var bq = Quaternion.Euler(Rn(-32f, 32f), Rn(0f, 360f), Rn(-22f, 22f));
                rec.blocks.Add((Matrix4x4.TRS(bp, bq, new Vector3(bt, bt * 0.85f, blen)), steelCol));
            }

            // 5) 柱位成束弯折的纤细写实钢筋网（4 处柱脚各伸出 3–4 根极细折弯钢筋 + 横向拉结筋，告别几根粗笨大木棍）
            float tk = Mathf.Clamp(Mathf.Min(hw, hd) * 0.022f, 0.0012f, 0.0028f);
            int perCluster = VrLevels.On ? 4 : 3;
            for (int ci = 0; ci < 4; ci++)
            {
                var baseC = new Vector3(bc.x, gy + sh * Rn(0.55f, 0.85f), bc.z) + u * (colPos[ci].x * hw) + v * (colPos[ci].y * hd);
                for (int ri = 0; ri < perCluster; ri++)
                {
                    var off = u * (Rn(-0.08f, 0.08f) * hw) + v * (Rn(-0.08f, 0.08f) * hd);
                    var rp = baseC + off;
                    float len1 = sh * Rn(0.65f, 1.35f);
                    var rq1 = Quaternion.Euler(Rn(-26f, 26f), Rn(0f, 360f), Rn(-26f, 26f));
                    var tip = rp + rq1 * (Vector3.up * len1);
                    rec.rebars.Add(Matrix4x4.TRS(rp + rq1 * (Vector3.up * len1 * 0.5f), rq1, new Vector3(tk, len1, tk)));
                    float len2 = len1 * Rn(0.32f, 0.58f);
                    var rq2 = rq1 * Quaternion.Euler(Rn(45f, 88f), Rn(0f, 360f), 0);
                    rec.rebars.Add(Matrix4x4.TRS(tip + rq2 * (Vector3.up * len2 * 0.48f), rq2, new Vector3(tk * 0.88f, len2, tk * 0.88f)));
                }
                // 柱顶横向拉结短钢筋
                var hq = rot * Quaternion.Euler(Rn(-15f, 15f), Rn(0f, 180f), 90f);
                rec.rebars.Add(Matrix4x4.TRS(baseC + Vector3.up * (sh * 0.25f), hq, new Vector3(tk * 0.9f, Mathf.Min(hw, hd) * Rn(0.45f, 0.85f), tk * 0.9f)));
            }

            // 6) 散落真实建筑材料碎块（红砖垛、青蓝碎玻璃片、灰白折断管道/空调壳与细碎混凝土碴）
            int nMat = VrLevels.On ? 14 : 9;
            for (int mi = 0; mi < nMat; mi++)
            {
                float ang = mi * (Mathf.PI * 2f / nMat) + Rn(-0.25f, 0.25f);
                float rad = Rn(0.25f, 1.12f);
                var mp = new Vector3(bc.x, gy + 0.008f + Rn(0f, sh * 0.35f), bc.z) + u * (Mathf.Cos(ang) * hw * rad) + v * (Mathf.Sin(ang) * hd * rad);
                var mq = Quaternion.Euler(Rn(-35f, 35f), Rn(0f, 360f), Rn(-35f, 35f));
                int kind = mi % 4;
                if (kind == 0) // 碎红砖/墙块
                    rec.blocks.Add((Matrix4x4.TRS(mp, mq, new Vector3(Rn(0.009f, 0.018f), Rn(0.005f, 0.010f), Rn(0.006f, 0.012f))), brickCol));
                else if (kind == 1) // 青蓝碎玻璃薄片
                    rec.blocks.Add((Matrix4x4.TRS(mp, mq, new Vector3(Rn(0.012f, 0.024f), 0.0022f, Rn(0.010f, 0.020f))), glassCol));
                else if (kind == 2) // 灰白折断管道/机电件
                    rec.blocks.Add((Matrix4x4.TRS(mp, mq, new Vector3(Rn(0.006f, 0.011f), Rn(0.006f, 0.011f), Rn(0.022f, 0.042f))), pipeCol));
                else // 碎水泥棱块
                    rec.blocks.Add((Matrix4x4.TRS(mp, mq, new Vector3(Rn(0.010f, 0.022f), Rn(0.006f, 0.014f), Rn(0.010f, 0.020f))), slabCol));
            }
        }

        public void AddStump(Building b)
        {
            // 12-20 无论普通大楼、高层地标还是封印塔，拆毁或连根拔起后原地均保留精细复杂的多结构钢筋混凝土地基残基，绝不凭空消失
            if (b == null) return;
            stumps.RemoveAll(s => s.bId == b.id);
            BuildingFoot(b, out var bc, out float hw, out float hd);
            float gy = b.zone.origin.y;
            float sh = VrLevels.On ? Mathf.Clamp(b.modH * 0.62f, 0.024f, 0.068f) : Mathf.Clamp(b.modH * 0.48f, 0.018f, 0.052f);
            var rec = new StumpRec { bId = b.id, isCutCap = false, isStation = b.kind == BuildingKind.Station, emitPos = new Vector3(bc.x, gy + sh * 0.7f, bc.z), smokeCd = Random.Range(0.2f, 0.8f), sparkCd = Random.Range(0.4f, 1.8f) };
            bool isSteel = b.style == Style.Glass || b.style == Style.Modern || b.style == Style.Spire || b.style == Style.Warehouse || b.kind == BuildingKind.Tower || b.kind == BuildingKind.Station;
            BuildDetailedFoundation(rec, bc, gy, b.zone.u, b.zone.v, hw, hd, sh, BuildingTint(b), isSteel, new System.Random(b.id * 97 + 13));
            stumps.Add(rec);
            if (stumps.Count > StumpMax) stumps.RemoveAt(0);
        }

        /// <summary>12-20 通用精细钢筋地基废墟（给隧道/桥头堡/高架桥墩/工地楼/塔吊/码头岸桥/车站/雕塑等拆毁后统一留痕；forceLand=true 强制陆地留痕不被岸线误杀）</summary>
        public void AddGenericRubbleBase(Vector3 pos, float w, float d, Color tint, bool isSteel = false, bool forceLand = false)
        {
            if (game == null || game.city == null || game.city.zones.Count == 0) return;
            var z = NearestZone(pos);
            if (z == null || (!forceLand && IsOverWater(z, pos))) return;
            float gy = z.origin.y;
            float hw = Mathf.Clamp(w * 0.5f, 0.022f, 0.22f), hd = Mathf.Clamp(d * 0.5f, 0.022f, 0.22f);
            float sh = Mathf.Clamp(Mathf.Min(hw, hd) * 0.68f, 0.018f, 0.058f);
            var rec = new StumpRec { bId = -1, isCutCap = false, isStation = isSteel, emitPos = new Vector3(pos.x, gy + sh * 0.65f, pos.z), smokeCd = Random.Range(0.2f, 0.8f), sparkCd = Random.Range(0.5f, 2.2f) };
            BuildDetailedFoundation(rec, pos, gy, z.u, z.v, hw, hd, sh, tint, isSteel, new System.Random(Mathf.RoundToInt(pos.x * 913 + pos.z * 577)));
            stumps.Add(rec);
            if (stumps.Count > StumpMax) stumps.RemoveAt(0);
        }

        // ═══════════ 5. 逐级损伤：在受击层及上下邻层涂写 _Damage（碎窗灭灯 + 裂纹爬升）═══════════
        readonly Dictionary<Transform, float> storeyDmg = new();
        public void MarkLayerDamage(Building b, int storeyIdx, float add)
        {
            if (b == null || builder == null) return;
            var bv = builder.View(b.id); if (!bv || bv.storeys == null) return;
            builder.Detach(bv); builder.Unmerge(bv);
            for (int k = Mathf.Max(0, storeyIdx - 1); k <= Mathf.Min(b.h - 1, storeyIdx + 1); k++)
            {
                var st = bv.storeys[k]; if (!st || !st.gameObject.activeSelf) continue;
                float w = k == storeyIdx ? add : add * 0.55f;
                float nv = Mathf.Clamp01(storeyDmg.GetValueOrDefault(st) + w);
                storeyDmg[st] = nv;
                foreach (var r in st.GetComponentsInChildren<MeshRenderer>())
                {
                    r.GetPropertyBlock(mpb);
                    mpb.SetFloat("_Damage", nv);
                    r.SetPropertyBlock(mpb);
                    // 12-18 举一反三：挂在受击楼层上的霓虹招牌/广告牌同步迸火花、短路滋滋作响，重损时歪斜熄灭（VR + MR 通用）
                    if (r.name.Contains("Sign") || (r.sharedMaterial && r.sharedMaterial.name.Contains("sign")))
                    {
                        Sparks(r.bounds.center, 8, new Color(0.55f, 0.95f, 1f), 0.28f);
                        MonsterAudio.Play("sfx_neon", r.bounds.center, 0.3f, 0.6f);
                        if (nv >= 0.6f) r.transform.localRotation *= Quaternion.Euler(0, 0, ((b.seed + k) % 2 == 0 ? 1f : -1f) * 11f);
                    }
                }
            }
            builder.QueueRemerge(bv);
        }

        // ═══════════ 6. 街道全可破坏：按物件类别做专属破坏效果（电火花/碎玻璃/喷水/金属折断/停电）═══════════
        public int BreakStreetProps(Vector3 p, float r, Vector3 dir)
        {
            if (builder == null) return 0;
            int n = 0;
            for (int guard = 0; guard < 6; guard++)
            {
                var prop = builder.TakeStreetProp(p, r, out var kind, false);
                if (!prop) break;
                n++;
                var bb = PropBounds(prop);
                var c = bb.center;
                var z = NearestZone(c);
                float gy = z != null ? z.origin.y : 0;
                Vector3 fly = (dir.sqrMagnitude > 1e-4f ? dir.normalized : (c - p).normalized); fly.y = 0;
                if (fly.sqrMagnitude < 1e-4f) fly = Random.onUnitSphere; fly.y = 0; fly.Normalize();

                if (kind == "Tree" || kind == "Palm" || kind == "Bush")
                {
                    Destroy(prop.gameObject);
                    for (int i = 0; i < 6; i++)
                        rubs.Add(new Rub
                        {
                            p = c + Vector3.Scale(bb.extents, Random.insideUnitSphere), s = Vector3.one * Random.Range(0.003f, 0.006f), r = Random.rotation, chunk = true,
                            v = fly * Random.Range(0.06f, 0.16f) + Vector3.up * Random.Range(0.05f, 0.16f), spin = Random.insideUnitSphere * 9,
                            z = z, c = i < 4 ? new Color(0.28f, 0.62f, 0.32f) : new Color(0.45f, 0.3f, 0.2f), floor = gy, check = 0.3f,
                        });
                    AddDust(new Vector3(c.x, bb.min.y + 0.002f, c.z), 0.014f);
                }
                else if (kind == "Lamp" || kind == "Signal" || kind == "NeonPylon" || kind == "MastPole")
                {
                    // 路灯 / 红绿灯 / 霓虹灯柱：蓝白电火花 + 短路滋滋声 + 杆体翻滚飞出 + 触发小范围停电闪烁
                    Sparks(c + Vector3.up * bb.extents.y * 0.6f, 12, new Color(0.55f, 0.9f, 1f), 0.32f);
                    MonsterAudio.Play("sfx_clang", c, 0.45f, 1.5f);
                    MonsterAudio.Play("sfx_neon", c, 0.35f, 0.55f);
                    AddWreck(prop, fly * Random.Range(0.14f, 0.26f) + Vector3.up * Random.Range(0.1f, 0.22f), 1.4f);
                    if (kind == "Lamp" || kind == "Signal")
                    {
                        AddOutage(c, 0.24f * (VrLevels.On ? 1.5f : 1f), 4.5f);
                        if (Random.value < 0.35f) AddSmallFire(new Vector3(c.x, gy + 0.004f, c.z), Random.Range(5f, 8.5f));
                    }
                }
                else if (kind == "BusShelter")
                {
                    // 公交亭：崩飞青蓝碎玻璃 + 金属支架倒飞
                    Sparks(c, 8, new Color(0.7f, 0.92f, 1f), 0.28f);
                    EmitMaterialDebris(c, Style.Glass, fly, 8);
                    MonsterAudio.Play("sfx_clang", c, 0.5f, 1.3f);
                    AddWreck(prop, fly * 0.18f + Vector3.up * 0.14f, 1.6f);
                }
                else if (kind == "Fountain")
                {
                    // 喷泉：爆起水花 + 持续水柱 + 石块碎飞
                    Splash(c, 0.08f);
                    MonsterAudio.Play("sfx_splash", c, 0.65f, 0.95f);
                    if (hydrants.Count < 4) hydrants.Add(new Hydrant { p = new Vector3(c.x, gy + 0.006f, c.z), life = 5.5f, h = 0.14f * (VrLevels.On ? 1.6f : 1f) });
                    Shatter(prop, null, fly * 0.12f, 12);
                }
                else if (kind == "TowerCrane")
                {
                    // 12-20 工地塔吊折断坍塌：原地爆火花并留下混凝土基座与弯折钢筋钢架废墟（不再侧飞消失）
                    Sparks(c, 16, new Color(1f, 0.8f, 0.35f), 0.38f);
                    MonsterAudio.Play("sfx_creak", c, 0.7f, 0.85f);
                    MonsterAudio.Play("sfx_clang", c, 0.75f, 0.55f);
                    AddGenericRubbleBase(new Vector3(c.x, gy, c.z), Mathf.Max(0.036f, bb.size.x * 0.55f), Mathf.Max(0.036f, bb.size.z * 0.55f), new Color(0.85f, 0.64f, 0.22f), true, true);
                    Shatter(prop, null, Vector3.down * 0.08f + fly * 0.06f, 14);
                    AddDust(new Vector3(c.x, gy + 0.01f, c.z), 0.045f);
                }
                else
                {
                    // 长椅 / 垃圾箱 / 旗杆 / 花池：直接倒飞碎成碎块
                    MonsterAudio.Play("sfx_smash", c, 0.32f, 1.25f);
                    AddWreck(prop, fly * Random.Range(0.12f, 0.22f) + Vector3.up * Random.Range(0.1f, 0.2f), 1.3f);
                }
            }
            return n;
        }

        // ═══════════ 7. 按材质受击反馈（玻璃/混凝土/金属）═══════════
        public void EmitMaterialDebris(Vector3 p, Style style, Vector3 dir, int count)
        {
            var z = NearestZone(p); float gy = z != null ? z.origin.y : 0;
            bool isGlass = style == Style.Glass || style == Style.Modern || style == Style.Spire || style == Style.Condo;
            bool isMetal = style == Style.Warehouse || style == Style.Gas || style == Style.Garage;
            if (isGlass)
            {
                // 12-19 玻璃幕墙霓虹碎雨：沿受击方向高速斜洒多色闪光碎玻璃片（冰青/高光白/霓虹粉/琥珀金），打击爽感拉满
                int nGlass = Mathf.Min(count * 2 + 4, 24);
                Color[] gPal =
                {
                    new(0.82f, 0.96f, 1f), new(0.38f, 0.88f, 1f),
                    new(1f, 0.42f, 0.78f), new(1f, 0.86f, 0.45f)
                };
                for (int i = 0; i < nGlass; i++)
                    shards.Add(new Shard
                    {
                        p = p + Random.insideUnitSphere * 0.024f,
                        v = (dir + Random.insideUnitSphere * 0.85f).normalized * Random.Range(0.14f, 0.42f) + Vector3.up * Random.Range(0.06f, 0.26f),
                        r = Random.rotation, spin = Random.insideUnitSphere * 24f,
                        s = new Vector3(Random.Range(0.005f, 0.011f), 0.0012f, Random.Range(0.004f, 0.009f)) * (VrLevels.On ? 1.45f : 1f),
                        life = Random.Range(0.55f, 1.05f),
                        c = gPal[i % gPal.Length]
                    });
                Sparks(p, Mathf.Min(count + 3, 12), new Color(0.78f, 0.95f, 1f), 0.34f);
                MonsterAudio.Play("sfx_clang", p, 0.38f, 2.15f + Random.value * 0.28f);
            }
            else if (isMetal)
            {
                Sparks(p, count + 2, new Color(1f, 0.82f, 0.38f), 0.32f);
                MonsterAudio.Play("sfx_clang", p, 0.5f, 1.1f + Random.value * 0.25f);
            }
            else
            {
                AddDust(p, 0.025f * (VrLevels.On ? 1.4f : 1f));
                for (int i = 0; i < count; i++)
                    rubs.Add(new Rub
                    {
                        p = p + Random.insideUnitSphere * 0.015f, s = Vector3.one * Random.Range(0.004f, 0.009f), r = Random.rotation, chunk = true,
                        v = (dir + Random.insideUnitSphere * 0.6f).normalized * Random.Range(0.08f, 0.22f) + Vector3.up * Random.Range(0.05f, 0.16f),
                        spin = Random.insideUnitSphere * 10, z = z, c = new Color(0.56f, 0.54f, 0.52f), floor = gy, check = 0.3f
                    });
            }
        }

        // ═══════════ 8. 局部停电连锁（给 CityToon._Outage[8] 传值，零额外 DrawCall）═══════════
        class OutageZone { public Vector3 p; public float r, curR, life, age; }
        readonly List<OutageZone> outages = new();
        readonly Vector4[] outageVec = new Vector4[8];
        public void AddOutage(Vector3 p, float radius, float duration = 999f)
        {
            // 12-18 电站被毁波纹扩散停电：变压器爆出蓝白电弧光 + 全区断电低沉轰鸣 + 停电环由近及远扩散
            Sparks(p + Vector3.up * 0.04f, 22, new Color(0.55f, 0.92f, 1f), 0.45f);
            rings.Add(p + Vector3.up * 0.015f, Quaternion.identity, new Vector3(0.08f, 0.012f, 0.08f), new Color(0.45f, 0.88f, 1f, 0.95f), 1);
            MonsterAudio.Play("sfx_blackout", p, 0.9f, 0.78f);
            // 合并相近的停电区，最多保留 8 个
            foreach (var o in outages)
                if ((o.p - p).sqrMagnitude < radius * radius * 0.5f) { o.r = Mathf.Max(o.r, radius); o.life = Mathf.Max(o.life, duration); o.curR = Mathf.Min(o.curR, 0.05f); return; }
            if (outages.Count >= 8) outages.RemoveAt(0);
            outages.Add(new OutageZone { p = p, r = radius, curR = 0.02f, life = duration });
        }
        public static void ClearGlobalOutages() { Shader.SetGlobalInt("_OutageN", 0); }

        // ═══════════ 9. 断电/撞车/砸地小火与持续冒烟（雨天关火苗缩小为 45% 并以白雾烟为主；复用 cones/puffs 零增 DrawCall）═══════════
        class SmallFire { public Vector3 p; public float age, life, smokeCd; }
        readonly List<SmallFire> smallFires = new();
        float carAlarmAudioCd;
        public void AddSmallFire(Vector3 p, float life = 8f)
        {
            if (game != null && game.city != null && game.city.zones.Count > 0)
            {
                var z = NearestZone(p);
                if (IsOverWater(z, p)) return;
            }
            if (smallFires.Count >= 12) smallFires.RemoveAt(0);
            smallFires.Add(new SmallFire { p = p, life = life });
        }

        // ═══════════ 每帧更新与绘制（由 GameView.Update 调用）═══════════
        void UpdateCratersAndStumps(float dt)
        {
            // 0. 地面小火与持续缕烟（走现有 cones / puffs 实例化合批，零额外 DrawCall）
            bool rain = game != null && game.rain;
            float tNow = Time.time;
            for (int i = smallFires.Count - 1; i >= 0; i--)
            {
                var f = smallFires[i]; f.age += dt;
                if (f.age > f.life) { smallFires.RemoveAt(i); continue; }
                float fade = f.age > f.life - 1.2f ? (f.life - f.age) / 1.2f : 1f;
                float sc = (VrLevels.On ? 0.022f : 0.013f) * (rain ? 0.48f : 1f) * fade;
                float jump = 0.8f + 0.35f * Mathf.Sin(tNow * 13f + i * 2.3f);
                cones.Add(f.p, Quaternion.identity, new Vector3(sc * 0.72f, sc * 1.45f * jump, sc * 0.72f), new Color(1f, 0.42f, 0.1f, 0.92f), 1);
                cones.Add(f.p + Vector3.up * sc * 0.18f, Quaternion.identity, new Vector3(sc * 0.42f, sc * 0.95f * jump, sc * 0.42f), new Color(1f, 0.85f, 0.32f, 0.95f), 1);
                f.smokeCd -= dt;
                if (f.smokeCd <= 0 && puffs.Count < 160)
                {
                    f.smokeCd = rain ? 0.16f : 0.22f;
                    puffs.Add(new Puff
                    {
                        pos = f.p + Vector3.up * (sc * 1.1f),
                        vel = new Vector3(Random.Range(-0.015f, 0.015f) + 0.018f, Random.Range(0.055f, 0.095f), Random.Range(-0.015f, 0.015f)),
                        size = sc * (rain ? 1.15f : 0.9f), grow = 1.9f, life = 1.15f,
                        col = rain ? new Color(0.55f, 0.58f, 0.64f) : new Color(0.18f, 0.16f, 0.2f)
                    });
                }
            }
            // 1. 弹坑淡出回收进对象池（MaterialPropertyBlock 控透明度，零材质实例化、零 Destroy）
            for (int i = craters.Count - 1; i >= 0; i--)
            {
                var c = craters[i];
                if (!c.t) { craters.RemoveAt(i); continue; }
                if (c.fade > 0)
                {
                    c.alpha -= dt * 0.8f;
                    if (c.alpha <= 0)
                    {
                        c.t.gameObject.SetActive(false);
                        craterPool.Push((c.t, c.mr));
                        craters.RemoveAt(i);
                        continue;
                    }
                    if (c.mr) { c.mr.GetPropertyBlock(mpb); mpb.SetColor("_Color", new Color(1, 1, 1, c.alpha)); c.mr.SetPropertyBlock(mpb); }
                }
            }
            // 1.5 墙面拳坑生命周期：宿主楼层坍塌、失活或被拔起搬离（>12cm）即回收进对象池
            for (int i = wallDents.Count - 1; i >= 0; i--)
            {
                var wd = wallDents[i];
                if (!wd.t) { wallDents.RemoveAt(i); continue; }
                if (!wd.host || !wd.host.gameObject.activeInHierarchy || (wd.host.position - wd.hostP0).sqrMagnitude > 0.014f)
                {
                    wd.t.gameObject.SetActive(false);
                    dentPool.Push(wd.t);
                    wallDents.RemoveAt(i);
                }
            }
            // 2. 消防栓喷水柱
            for (int i = hydrants.Count - 1; i >= 0; i--)
            {
                var h = hydrants[i]; h.age += dt;
                if (h.age > h.life) { hydrants.RemoveAt(i); continue; }
                float k = h.age > h.life - 0.8f ? (h.life - h.age) / 0.8f : 1f;
                h.cd -= dt;
                if (h.cd <= 0 && puffs.Count < 160)
                {
                    h.cd = 0.06f;
                    puffs.Add(new Puff
                    {
                        pos = h.p + Vector3.up * 0.004f,
                        vel = new Vector3(Random.Range(-0.025f, 0.025f), h.h * 2.2f * k, Random.Range(-0.025f, 0.025f)),
                        size = 0.009f * (VrLevels.On ? 1.5f : 1f), grow = 1.6f, life = 0.65f, col = new Color(0.78f, 0.93f, 1f)
                    });
                }
            }
            // 3. 倒塌残桩（断墙残块+碎砖裙边）+ 地面弹坑 3D 翻边块环 + 墙面拳坑 3D 暗腔/崩碴/钢筋 + L 形暗锈钢筋（共享 FxBatch 合并批量绘制）
            if (stumps.Count > 0 || craters.Count > 0 || wallDents.Count > 0)
            {
                stumpBatch ??= new FxBatch(FxBatch.Box(), RubMat());
                rebarBatch ??= new FxBatch(FxBatch.Box(), RubMat());
                var rebarCol = new Color(0.30f, 0.22f, 0.19f, 1f);
                foreach (var c in craters)
                    if (c.alpha > 0.25f)
                        foreach (var rm in c.rims) stumpBatch.AddM(rm.m, rm.c);
                foreach (var wd in wallDents)
                {
                    foreach (var pt in wd.parts) stumpBatch.AddM(pt.m, pt.c);
                    foreach (var rb in wd.rebars) rebarBatch.AddM(rb, rebarCol);
                }
                foreach (var s in stumps)
                {
                    foreach (var blk in s.blocks) stumpBatch.AddM(blk.m, blk.c);
                    foreach (var rm in s.rebars) rebarBatch.AddM(rm, rebarCol);
                }
                stumpBatch.Draw();
                rebarBatch.Draw();
                // 12-19 战损余波：最近 10 处断楼残桩/被毁电站持续冒出极轻暗灰细烟 + 偶发蓝色短路电弧（复用合批零 DrawCall 增幅）
                int emitStart = Mathf.Max(0, stumps.Count - 10);
                for (int si = emitStart; si < stumps.Count; si++)
                {
                    var s = stumps[si];
                    s.smokeCd -= dt;
                    if (s.smokeCd <= 0 && puffs.Count < 145)
                    {
                        s.smokeCd = s.isStation ? Random.Range(0.32f, 0.58f) : Random.Range(0.55f, 1.05f);
                        float sc = (VrLevels.On ? 0.020f : 0.011f) * (s.isStation ? 1.15f : 0.9f);
                        puffs.Add(new Puff
                        {
                            pos = s.emitPos + new Vector3(Random.Range(-0.018f, 0.018f), 0.004f, Random.Range(-0.018f, 0.018f)),
                            vel = new Vector3(Random.Range(-0.012f, 0.012f) + 0.014f, Random.Range(0.042f, 0.075f), Random.Range(-0.012f, 0.012f)),
                            size = sc, grow = 2.0f, life = 1.45f,
                            col = rain ? new Color(0.42f, 0.45f, 0.52f) : new Color(0.19f, 0.18f, 0.22f)
                        });
                    }
                    s.sparkCd -= dt;
                    if (s.sparkCd <= 0)
                    {
                        s.sparkCd = s.isStation ? Random.Range(1.2f, 2.6f) : Random.Range(2.8f, 5.8f);
                        if (shards.Count < 180)
                        {
                            Sparks(s.emitPos + Vector3.up * 0.006f, s.isStation ? 5 : 3, new Color(0.45f, 0.92f, 1f), 0.16f);
                        }
                    }
                }
            }
            // 4. 局部停电区波纹扩散（由近及远约 1.1s 扫过街区，前沿伴随蓝白变压器电弧闪光与扩散波环）
            for (int i = outages.Count - 1; i >= 0; i--)
            {
                var o = outages[i]; o.age += dt;
                float prevR = o.curR;
                o.curR = Mathf.MoveTowards(o.curR, o.r, o.r * 0.88f * dt);
                if (o.curR < o.r * 0.98f && o.curR > prevR)
                {
                    float fade = 1f - o.curR / Mathf.Max(0.01f, o.r);
                    rings.Add(o.p + Vector3.up * 0.014f, Quaternion.identity, new Vector3(o.curR, 0.014f, o.curR), new Color(0.4f, 0.85f, 1f, 0.65f * fade), 1);
                    if (Random.value < dt * 16f)
                    {
                        float ang = Random.value * Mathf.PI * 2f;
                        var sp = o.p + new Vector3(Mathf.Cos(ang) * o.curR, 0.025f, Mathf.Sin(ang) * o.curR);
                        Sparks(sp, 4, new Color(0.62f, 0.94f, 1f), 0.24f);
                    }
                }
                if (o.age > o.life) outages.RemoveAt(i);
            }
            int on = Mathf.Min(8, outages.Count);
            for (int i = 0; i < on; i++) outageVec[i] = new Vector4(outages[i].p.x, outages[i].p.y, outages[i].p.z, outages[i].curR);
            Shader.SetGlobalInt("_OutageN", on);
            if (on > 0) Shader.SetGlobalVectorArray("_Outage", outageVec);
        }
    }
}
