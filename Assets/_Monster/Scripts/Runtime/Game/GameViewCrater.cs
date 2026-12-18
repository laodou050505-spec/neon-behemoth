// 12-18 第 4 步：弹坑（对象池 1 次 DrawCall）、墙面拳坑凹痕、楼塌残桩与弯曲钢筋、井盖弹跳、消防栓喷水、逐级损伤与街道全可破坏反馈、局部停电连锁。
// 所有批量持久效果均采用对象池 + 实例化合批，确保 Pico Space Pro 稳 90 帧。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public partial class GameView
    {
        // ═══════════ 1. 地面弹坑对象池（最多 48 个，超限时淡出最早的）═══════════
        class CraterRec { public Transform t; public Material m; public float alpha = 1, fade; }
        readonly List<CraterRec> craters = new();
        const int CraterMax = 48;
        static Texture2D craterTex, dentTex;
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
            // 7 条非对称主裂纹 + 4 条短次裂纹（绝不呈规则花瓣状）
            float[] mainA = { 0.12f, 0.95f, 1.88f, 2.61f, 3.55f, 4.42f, 5.48f };
            float[] mainL = { 0.92f, 0.78f, 0.88f, 0.72f, 0.95f, 0.81f, 0.85f };
            float[] subA  = { 0.54f, 2.24f, 4.02f, 5.05f };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x / (N - 1f)) * 2f - 1f, v = (y / (N - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
                    if (ang < 0) ang += Mathf.PI * 2f;
                    // 非周期多频凹凸轮廓，彻底打破圆整感
                    float jag = 0.09f * Mathf.Sin(ang * 3f + 0.7f) + 0.06f * Mathf.Cos(ang * 5f - 1.3f) + 0.035f * Mathf.Sin(ang * 11f + 2.1f);
                    float rn = r + jag;
                    float core = 1f - SStep(0.18f, 0.42f, rn);
                    float rim = Mathf.Exp(-Mathf.Pow((rn - 0.44f) / 0.085f, 2f));
                    // 计算到最近锯齿裂纹线的角距（细锐折线而非宽瓣）
                    float crack = 0f, crackEdge = 0f;
                    float zig = Mathf.Sin(r * 26f + 0.4f) * 0.045f + Mathf.Cos(r * 41f) * 0.025f;
                    for (int i = 0; i < mainA.Length; i++)
                    {
                        float d = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, (mainA[i] + zig * (i % 2 == 0 ? 1f : -1f)) * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                        float arc = d * Mathf.Max(r, 0.15f);
                        float lenFade = (1f - SStep(mainL[i] * 0.55f, mainL[i], r)) * SStep(0.18f, 0.30f, r);
                        float w = Mathf.Lerp(0.024f, 0.007f, r);
                        crack = Mathf.Max(crack, (1f - SStep(w * 0.4f, w, arc)) * lenFade);
                        crackEdge = Mathf.Max(crackEdge, (1f - SStep(w, w * 2.2f, arc)) * lenFade * 0.75f);
                    }
                    for (int i = 0; i < subA.Length; i++)
                    {
                        float d = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, (subA[i] - zig) * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                        float arc = d * Mathf.Max(r, 0.15f);
                        float lenFade = (1f - SStep(0.45f, 0.68f, r)) * SStep(0.28f, 0.38f, r);
                        crack = Mathf.Max(crack, (1f - SStep(0.006f, 0.015f, arc)) * lenFade * 0.85f);
                    }
                    // 碎粒噪点让翻边有混凝土粗糙颗粒感
                    float grain = Mathf.PerlinNoise(x * 0.25f + 3.1f, y * 0.25f + 7.4f);
                    rim *= 0.68f + 0.48f * grain;
                    float a = Mathf.Clamp01(core * 0.98f + rim * 0.88f + crack * 0.95f + crackEdge * 0.55f);
                    a *= 1f - SStep(0.88f, 0.99f, r);
                    Color col = new Color(0.05f, 0.045f, 0.055f);
                    col = Color.Lerp(col, new Color(0.56f, 0.53f, 0.50f) * (0.85f + 0.3f * grain), Mathf.Clamp01(rim * 0.85f + crackEdge * 0.55f));
                    col = Color.Lerp(col, new Color(0.025f, 0.025f, 0.03f), Mathf.Clamp01(crack * 0.94f + core * 0.85f));
                    px[y * N + x] = new Color(col.r, col.g, col.b, a);
                }
            tex.SetPixels(px); tex.Apply(true);
            return craterTex = tex;
        }

        /// <summary>在地面 p 处砸出一个永久弹坑（半径 r），附带碎沥青迸飞、偶发井盖弹跳与消防栓喷水</summary>
        public void AddCrater(Vector3 p, float r, bool extras = true)
        {
            if (game == null || game.city == null || game.city.zones.Count == 0) return;
            var z = NearestZone(p); if (z == null || !z.LandNear(p, 0.01f)) return;
            float gy = z.origin.y;
            float rad = Mathf.Clamp(r, 0.035f * game.S, 0.22f * (VrLevels.On ? 1.5f : 1f));
            // 抬高至人行道/广场铺装之上（8.5mm），杜绝被地砖遮挡或 Z-fighting
            var pos = new Vector3(p.x, gy + 0.0085f + (craters.Count % 7) * 0.00022f, p.z);
            var go = new GameObject("Crater"); go.transform.SetParent(fxRoot, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            go.transform.localScale = new Vector3(rad * 2f, 1f, rad * 2f);
            go.AddComponent<MeshFilter>().sharedMesh = FlatQuad();
            var m = new Material(Shader.Find("Monster/ComicCard")) { name = "crater", renderQueue = 3010 };
            m.mainTexture = CraterTex(); m.color = Color.white;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            craters.Add(new CraterRec { t = go.transform, m = m });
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
            // 12-18 附近楼塌/砸地/重物落点触发周边停稳弃车震动防盗警报（急促双闪 + 报警短鸣，VR + MR 通用）
            float alarmR = VrLevels.On ? 0.65f : 0.35f;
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

        // ═══════════ 3. 墙面拳坑凹痕（挥拳砸楼留坑，贴在对应楼层上随层倒而消失）═══════════
        readonly List<(Transform t, Material m)> wallDents = new();
        const int DentMax = 36;
        public void AddWallDent(Building b, int storeyIdx, Vector3 hitPos, Vector3 hitDir, float rad)
        {
            if (b == null || builder == null) return;
            var bv = builder.View(b.id); if (!bv || bv.storeys == null || storeyIdx < 0 || storeyIdx >= bv.storeys.Length) return;
            var host = bv.storeys[storeyIdx]; if (!host || !host.gameObject.activeInHierarchy) return;
            BuildingFoot(b, out var bc, out float hw, out float hd);
            var n = hitDir.sqrMagnitude > 1e-6f ? -new Vector3(hitDir.x, 0, hitDir.z).normalized : (hitPos - bc); n.y = 0;
            if (n.sqrMagnitude < 1e-6f) n = Vector3.forward; else n.Normalize();
            // 贴到最接近受击方向的墙面最外沿（含阳台/凸窗），绝不浮空也不被阳台板遮挡
            float du = Vector3.Dot(n, b.zone.u), dv = Vector3.Dot(n, b.zone.v);
            Vector3 wallN = Mathf.Abs(du) > Mathf.Abs(dv) ? b.zone.u * Mathf.Sign(du) : b.zone.v * Mathf.Sign(dv);
            float faceDist = Mathf.Abs(du) > Mathf.Abs(dv) ? hw : hd;
            float wy = Mathf.Clamp(hitPos.y, b.Base.y + b.TopH(storeyIdx) + 0.006f, b.Base.y + b.TopH(storeyIdx + 1) - 0.006f);
            var bodyMr = host.Find("Body")?.GetComponent<MeshRenderer>();
            if (bodyMr != null)
            {
                var eb = bodyMr.bounds;
                float proj = Mathf.Abs(Vector3.Dot(eb.extents, new Vector3(Mathf.Abs(wallN.x), Mathf.Abs(wallN.y), Mathf.Abs(wallN.z))));
                float centerProj = Vector3.Dot(eb.center - bc, wallN);
                faceDist = Mathf.Max(faceDist, centerProj + proj);
                wy = eb.center.y;
            }
            var wp = new Vector3(bc.x, wy, bc.z) + wallN * (faceDist + 0.008f);
            float sz = Mathf.Clamp(rad * 1.65f, 0.045f, Mathf.Min(hw, hd) * 0.95f);
            var go = new GameObject("WallDent"); go.transform.SetParent(host, true);
            // 先让平面法线 +Y 对齐墙面外法线 wallN，再绕法线自旋，确保严格贴墙不翻斜
            var rot = Quaternion.LookRotation(wallN, Vector3.up) * Quaternion.Euler(90f, 0f, 0f) * Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up);
            go.transform.SetPositionAndRotation(wp, rot);
            go.transform.localScale = new Vector3(sz, 1f, sz);
            go.AddComponent<MeshFilter>().sharedMesh = FlatQuad();
            var m = new Material(Shader.Find("Monster/ComicCard")) { name = "wall_dent", renderQueue = 3012 };
            m.mainTexture = CraterTex(); m.color = new Color(0.95f, 0.94f, 0.96f, 0.96f);
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            wallDents.Add((go.transform, m));
            while (wallDents.Count > DentMax) { var old = wallDents[0]; wallDents.RemoveAt(0); if (old.t) Destroy(old.t.gameObject); if (old.m) Destroy(old.m); }
        }

        // ═══════════ 4. 倒塌残桩与弯曲钢筋（共享 FxBatch，1～2 次 DrawCall 画完全城残桩）═══════════
        class StumpRec { public Matrix4x4 baseM; public Color baseC; public readonly List<Matrix4x4> rebars = new(); }
        readonly List<StumpRec> stumps = new();
        FxBatch stumpBatch, rebarBatch;
        const int StumpMax = 160;
        public void AddStump(Building b)
        {
            if (b == null || b.kind != BuildingKind.House) return;
            BuildingFoot(b, out var bc, out float hw, out float hd);
            float gy = b.zone.origin.y;
            float sh = Mathf.Clamp(b.modH * 0.42f, 0.014f, 0.045f);
            var rot = Quaternion.LookRotation(b.zone.v, Vector3.up);
            var rec = new StumpRec
            {
                baseM = Matrix4x4.TRS(new Vector3(bc.x, gy + sh * 0.48f, bc.z), rot, new Vector3(hw * 1.94f, sh, hd * 1.94f)),
                baseC = Color.Lerp(BuildingTint(b), new Color(0.36f, 0.34f, 0.36f), 0.70f),
            };
            // 8 根参差外弯的暴露钢筋，倒塌后依然清晰辨识建筑遗骸
            var rng = new System.Random(b.id * 97 + 13);
            for (int i = 0; i < 8; i++)
            {
                float u = ((float)rng.NextDouble() - 0.5f) * hw * 1.5f;
                float v = ((float)rng.NextDouble() - 0.5f) * hd * 1.5f;
                float len = sh * (1.1f + (float)rng.NextDouble() * 1.3f);
                float tk = Mathf.Clamp(Mathf.Min(hw, hd) * 0.055f, 0.0022f, 0.0055f);
                var rp = new Vector3(bc.x, gy + sh * 0.85f, bc.z) + b.zone.u * u + b.zone.v * v;
                var rq = Quaternion.Euler(Random.Range(-34f, 34f), Random.Range(0f, 360f), Random.Range(-34f, 34f));
                rec.rebars.Add(Matrix4x4.TRS(rp + rq * (Vector3.up * len * 0.45f), rq, new Vector3(tk, len, tk)));
            }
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
                else if (kind == "Lamp" || kind == "Signal" || kind == "NeonPylon")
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
                    // 塔吊：吱嘎声 + 大钢架翻滚砸地 + 火星
                    Sparks(c, 14, new Color(1f, 0.8f, 0.35f), 0.38f);
                    MonsterAudio.Play("sfx_creak", c, 0.7f, 0.85f);
                    MonsterAudio.Play("sfx_clang", c, 0.65f, 0.7f);
                    AddWreck(prop, fly * 0.22f + Vector3.up * 0.1f, 2.2f);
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
                // 青白反光碎玻璃片 + 轻脆高音
                for (int i = 0; i < count; i++)
                    shards.Add(new Shard
                    {
                        p = p + Random.insideUnitSphere * 0.015f,
                        v = (dir + Random.insideUnitSphere * 0.7f).normalized * Random.Range(0.12f, 0.32f) + Vector3.up * Random.Range(0.05f, 0.2f),
                        r = Random.rotation, spin = Random.insideUnitSphere * 18,
                        s = new Vector3(0.008f, 0.0012f, 0.006f) * (VrLevels.On ? 1.4f : 1f),
                        life = Random.Range(0.45f, 0.85f),
                        c = i % 2 == 0 ? new Color(0.75f, 0.94f, 1f) : new Color(0.42f, 0.78f, 0.96f)
                    });
                MonsterAudio.Play("sfx_clang", p, 0.35f, 2.15f + Random.value * 0.25f);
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
            // 合并相近的停电区，最多保留 8 个
            foreach (var o in outages)
                if ((o.p - p).sqrMagnitude < radius * radius * 0.5f) { o.r = Mathf.Max(o.r, radius); o.life = Mathf.Max(o.life, duration); return; }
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
            // 1. 弹坑淡出回收
            for (int i = craters.Count - 1; i >= 0; i--)
            {
                var c = craters[i];
                if (!c.t) { if (c.m) Destroy(c.m); craters.RemoveAt(i); continue; }
                if (c.fade > 0)
                {
                    c.alpha -= dt * 0.8f;
                    if (c.alpha <= 0) { Destroy(c.t.gameObject); if (c.m) Destroy(c.m); craters.RemoveAt(i); continue; }
                    if (c.m) c.m.color = new Color(1, 1, 1, c.alpha);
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
            // 3. 倒塌残桩与暴露钢筋（合并批量绘制）
            if (stumps.Count > 0)
            {
                stumpBatch ??= new FxBatch(FxBatch.Box(), RubMat());
                rebarBatch ??= new FxBatch(FxBatch.Box(), RubMat());
                var rebarCol = new Color(0.24f, 0.22f, 0.23f, 1f);
                foreach (var s in stumps)
                {
                    stumpBatch.AddM(s.baseM, s.baseC);
                    foreach (var rm in s.rebars) rebarBatch.AddM(rm, rebarCol);
                }
                stumpBatch.Draw();
                rebarBatch.Draw();
            }
            // 4. 局部停电区扩散与传递着色器
            for (int i = outages.Count - 1; i >= 0; i--)
            {
                var o = outages[i]; o.age += dt;
                o.curR = Mathf.MoveTowards(o.curR, o.r, o.r * 2.6f * dt);
                if (o.age > o.life) outages.RemoveAt(i);
            }
            int on = Mathf.Min(8, outages.Count);
            for (int i = 0; i < on; i++) outageVec[i] = new Vector4(outages[i].p.x, outages[i].p.y, outages[i].p.z, outages[i].curR);
            Shader.SetGlobalInt("_OutageN", on);
            if (on > 0) Shader.SetGlobalVectorArray("_Outage", outageVec);
        }
    }
}
