// 12-14 用户：攻击区边缘做不规则的隐形屏障 —— 平时看不见、只在碰到的地方出效果；扔出去的东西落在边界上；大招打到屏障和物体时有水花溅开、流到地面。
// 表现层（几何在 VrBarrier，飞行物 / 光束被拦在 MonsterGame 里）：
//   · 屏障网格：沿 VrBarrier 的轮廓搭一张穹顶网格（Monster/VrBarrier 叠加着色器），没有碰撞点时整个关掉不画
//   · 碰撞点：一次性（扔的东西、碎块撞上）→ 闪一下 + 扩散波纹 + 网格；持续（光束顶着）→ 常亮涟漪，光束移开 0.4 秒淡掉
//   · 大招水花：光束终点每秒溅出约 70 颗水珠 ——
//       打在屏障上：六成贴着屏障往下流（沿曲面的重力分量 + 黏滞阻尼，拉长成水痕），流到墙脚汇成一滩；四成往回溅、落地成水渍
//       打在楼 / 地面 / 水面上：往回溅，落到地面、楼顶或水面（落点高度生成时预测一次，不逐帧查楼）
//   · 水渍：同一处 5cm 内的水滴汇成一滩、慢慢变大（最大 9cm），没有新水 2.5 秒后淡掉
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public partial class GameView
    {
        VrBarrier barrierGeo; MeshRenderer barrierR; Material barrierMat; float waterY = float.NaN;
        class WallHit { public Vector3 p; public float age, life, str; public bool sus, near; }   // near：12-17 手 / 头靠近边界时浮出的一片网格（不闪、不响，越近越清楚）   // sus：持续点（光束顶着）—— 顶着期间 life 跟着 age 走，移开后 life 停住，着色器按 age − life 淡 0.4 秒
        readonly List<WallHit> wallHits = new();
        readonly Vector4[] whP = new Vector4[8], whK = new Vector4[8];
        WallHit beamHit; readonly WallHit[] nearHits = new WallHit[3]; internal GameInput barrierIn;   // 头、左手、右手各一个靠近提示点
        class Rill { public Vector3 p, v; public float s, floor, age; public bool wall, water; }
        readonly List<Rill> rills = new();
        class Puddle { public Vector3 p; public float r, rMax, fresh, fade = 1, yaw; public Vector3 o1; public int shape; public bool water; }   // shape：用哪一种轮廓；o1：倒影高光的位置（× r）和长短（z）
        FxBatch dropFx; FxBatch[] splatFx;   // 12-14 水珠用圆润的球、水渍用一整片不规则轮廓（原来硬边多面体拉长像碎冰；三片半透明叠在一起深一块浅一块、浅色人行道上发白像玻璃）
        readonly List<Puddle> puddles = new();
        float sprayAcc, wallSndCd, beamSndCd;
        static readonly Color RillC = new(0.62f, 0.88f, 1f, 0.42f), PuddleC = new(0.015f, 0.035f, 0.05f, 0.42f), GlintC = new(0.4f, 0.85f, 1f, 0.22f), GlintC2 = new(1f, 0.4f, 0.8f, 0.16f);   // 12-14 水渍 = 把地面压暗（湿了的地面就是变深，不是盖一层浅色）+ 一两道很淡的霓虹倒影
        const float RillG = 1.6f;

        void SetupBarrier()
        {
            game.barrier = null; barrierGeo = null; Enemies.InBounds = null;
            if (!VrLevels.On || game.city.zones.Count == 0) return;
            var z = game.city.zones[0];
            barrierGeo = new VrBarrier(z, 7919 + VrLevels.Current * 131);
            game.barrier = barrierGeo;
            if (dropFx == null) { dropFx = new FxBatch(FxBatch.Drop(), fxMat); splatFx = new FxBatch[4]; for (int i = 0; i < 4; i++) splatFx[i] = new FxBatch(FxBatch.Splat(17 + i * 31), fxMat); }
            var bg = barrierGeo; Enemies.InBounds = p => bg.F(p) < 0.95f;   // 地面敌人 / 船只走屏障里面的路（留 5% 余量：车身不贴着屏障）
            foreach (var mr in builder.root.GetComponentsInChildren<MeshRenderer>(true)) if (mr.name == "River") { waterY = mr.bounds.center.y; break; }
            var sh = Shader.Find("Monster/VrBarrier"); if (!sh) { Debug.LogWarning("[怪兽] 找不到 Monster/VrBarrier"); return; }
            barrierMat = new Material(sh) { name = "VrBarrier" };
            barrierMat.SetVectorArray("_HitP", whP); barrierMat.SetVectorArray("_HitK", whK); barrierMat.SetInt("_HitN", 0);
            var go = new GameObject("VrBarrier"); go.transform.SetParent(fxRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = BarrierMesh(barrierGeo);
            barrierR = go.AddComponent<MeshRenderer>(); barrierR.sharedMaterial = barrierMat;
            barrierR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; barrierR.receiveShadows = false; barrierR.enabled = false;
        }

        /// <summary>屏障网格：方位 240 段 × 经线 28 段（直墙 8 + 顶盖 20）；UV = 米（底边弧长、经线弧长），给六边形网格用</summary>
        static Mesh BarrierMesh(VrBarrier g)
        {
            const int NT = 240, NP = 28, NW = 8;   // 直墙 8 段（平的，不用多），顶盖 20 段
            static float Q(int j) => j <= NW ? 0.5f * j / NW : 0.5f + 0.5f * (j - NW) / (NP - NW);
            var vs = new Vector3[(NT + 1) * (NP + 1)]; var uv = new Vector2[vs.Length]; var tri = new int[NT * NP * 6];
            float arc = 0;
            for (int i = 0; i <= NT; i++)
            {
                float th = -Mathf.PI + i * 2 * Mathf.PI / NT;
                if (i > 0) arc += Vector3.Distance(g.Point(th, 0), g.Point(th - 2 * Mathf.PI / NT, 0));
                float mer = 0;
                for (int j = 0; j <= NP; j++)
                {
                    float q = Q(j);
                    var p = g.Point(th, q);
                    if (j > 0) mer += Vector3.Distance(p, g.Point(th, Q(j - 1)));
                    int k = i * (NP + 1) + j; vs[k] = p; uv[k] = new Vector2(arc * Mathf.Cos(Mathf.Max(0, q - 0.5f) * Mathf.PI * 0.9f), mer);   // 顶盖上横向格子跟着收拢，顶上不至于拉成细条
                }
            }
            int t = 0;
            for (int i = 0; i < NT; i++)
                for (int j = 0; j < NP; j++)
                {
                    int a = i * (NP + 1) + j, b = a + NP + 1;
                    tri[t++] = a; tri[t++] = a + 1; tri[t++] = b; tri[t++] = b; tri[t++] = a + 1; tri[t++] = b + 1;
                }
            var m = new Mesh { name = "VrBarrier", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.vertices = vs; m.uv = uv; m.triangles = tri; m.RecalculateBounds();
            m.bounds = new Bounds(m.bounds.center, m.bounds.size + Vector3.one * 0.2f);
            return m;
        }

        /// <summary>屏障被碰了一下（str 0～1）。0.15 秒内 8cm 以内的碰撞并成一次（碎块成片撞上时不刷屏）</summary>
        public void BarrierTouch(Vector3 p, float str, bool sound)
        {
            if (barrierGeo == null) return;
            foreach (var h in wallHits) if (!h.sus && h.age < 0.15f && (h.p - p).sqrMagnitude < 0.0064f) { h.str = Mathf.Max(h.str, str); return; }
            if (wallHits.Count >= 8) { int old = -1; float oa = -1; for (int i = 0; i < wallHits.Count; i++) if (!wallHits[i].sus && wallHits[i].age > oa) { oa = wallHits[i].age; old = i; } if (old < 0) return; wallHits.RemoveAt(old); }
            wallHits.Add(new WallHit { p = p, str = Mathf.Clamp01(str), life = 0.9f + 0.6f * str });
            if (sound && Time.time > wallSndCd) { wallSndCd = Time.time + 0.12f; MonsterAudio.Play("sfx_shield", p, 0.25f + 0.35f * str, Random.Range(0.55f, 0.7f)); }
        }

        /// <summary>
        /// 12-17 用户：Unity 里看不到隐形边界的效果。原来只在被打中的地方亮一个 30cm 左右的小圈，站着看过去几乎发现不了；走过去贴着边界也毫无提示。
        /// 现在：头或手离屏障不到 45cm，最近的那块墙面浮出一片安静的六边形网格（半径约 0.6m），越近越清楚；离开就慢慢淡掉。不闪、不出声（不吓人、不打断）
        /// </summary>
        void UpdateNearHits(float dt)
        {
            var gi = barrierIn;
            for (int k = 0; k < 3; k++)
            {
                Vector3? src = null;
                if (gi != null)
                {
                    if (k == 0 && gi.hasHead) src = gi.headPos;
                    else if (k > 0 && gi.hands != null) foreach (var hd in gi.hands) if (hd != null && hd.present && hd.side == (k == 1 ? "left" : "right")) src = hd.palm;
                }
                float want = 0; Vector3 wp = Vector3.zero;
                if (src.HasValue)
                {
                    var o = src.Value;
                    float fv = barrierGeo.F(o);
                    if (fv >= 0.96f)
                    {
                        // 12-18 严格安全边界：玩家头显或手部走近/越出可玩安全边界即拉满防护光墙并提示退回边界内
                        want = 1f;
                        wp = barrierGeo.Foot(o); wp.y = o.y;
                        if (k == 0 && Time.time > wallSndCd)
                        {
                            wallSndCd = Time.time + 2.2f;
                            MonsterAudio.Play("sfx_shield", wp, 0.35f, 0.7f);
                            pow?.ShowText(Loc.T("已达安全边界，请退回可玩区"), wp + (barrierGeo.c - wp).normalized * 0.25f, new Color(0.45f, 0.95f, 1f), 1.1f, 12, 1.5f, true);
                        }
                    }
                    else
                    {
                        var n = barrierGeo.Normal(o); float d = barrierGeo.Ray(o, n, 0.6f);
                        if (d >= 0 && d < 0.45f) { want = Mathf.Pow(1 - d / 0.45f, 1.5f); wp = o + n * d; }
                    }
                }
                var h = nearHits[k];
                if (want > 0.01f && h == null)
                {
                    if (wallHits.Count >= 8) { int old = -1; float oa = -1; for (int i = 0; i < wallHits.Count; i++) if (!wallHits[i].sus && !wallHits[i].near && wallHits[i].age > oa) { oa = wallHits[i].age; old = i; } if (old < 0) continue; wallHits.RemoveAt(old); }
                    h = nearHits[k] = new WallHit { near = true, p = wp, life = 1 }; wallHits.Add(h);
                }
                if (h == null) continue;
                h.age += dt;
                if (want > 0.01f) h.p = Vector3.Lerp(h.p, wp, 1 - Mathf.Exp(-dt * 12));
                h.str = Mathf.MoveTowards(h.str, want, dt * (want > h.str ? 3f : 1.5f));   // 出现快一点、消失慢一点
                if (h.str <= 0.005f && want <= 0.01f) { wallHits.Remove(h); nearHits[k] = null; }
            }
        }

        void UpdateBarrier(float dt)
        {
            if (barrierGeo == null) return;
            // 光束顶在屏障上 = 一个持续的碰撞点
            bool beamOn = game.breathing > 0 && game.breathEnd.HasValue;
            if (beamOn && game.breathWall)
            {
                if (beamHit == null || !wallHits.Contains(beamHit))
                {
                    if (wallHits.Count >= 8) { int ri = wallHits.FindIndex(w => !w.near); wallHits.RemoveAt(ri < 0 ? 0 : ri); }   // 先挤掉普通碰撞点，靠近提示点留着
                    beamHit = new WallHit { sus = true, str = 1 }; wallHits.Add(beamHit);
                }
                beamHit.p = game.breathEnd.Value;
            }
            else beamHit = null;
            UpdateNearHits(dt);
            for (int i = wallHits.Count - 1; i >= 0; i--)
            {
                var h = wallHits[i]; h.age += dt;
                if (h.near) continue;   // 靠近提示点由 UpdateNearHits 管
                if (h == beamHit) h.life = h.age;
                if (h.age > h.life + (h.sus ? 0.45f : 0)) wallHits.RemoveAt(i);
            }
            int n = Mathf.Min(8, wallHits.Count);
            for (int i = 0; i < n; i++)
            {
                var h = wallHits[i];
                whP[i] = new Vector4(h.p.x, h.p.y, h.p.z, h.age);
                whK[i] = new Vector4(h.str, h.near ? 2 : h.sus ? 1 : 0, h.life, 0);
            }
            if (barrierR) { barrierR.enabled = n > 0; if (n > 0) { barrierMat.SetVectorArray("_HitP", whP); barrierMat.SetVectorArray("_HitK", whK); barrierMat.SetInt("_HitN", n); } }

            // 大招水花
            if (beamOn)
            {
                var e = game.breathEnd.Value; var bd = game.beam.HasValue ? game.beam.Value.direction : (e - game.headPos).normalized;   // 没有手（视线放大招）时按“头 → 终点”
                sprayAcc += dt * 70;
                while (sprayAcc >= 1 && rills.Count < 300) { sprayAcc -= 1; Spray(e, bd); }
                if (Time.time > beamSndCd) { beamSndCd = Time.time + 0.22f; MonsterAudio.Play("sfx_splash_s", e, 0.3f, Random.Range(0.9f, 1.25f)); }
            }
            else sprayAcc = 0;
            UpdateRills(dt);
            UpdatePuddles(dt);
            dropFx.Draw(); foreach (var b in splatFx) b.Draw();
        }

        void Spray(Vector3 e, Vector3 bd)
        {
            var z = barrierGeo.zone;
            if (game.breathWall)
            {
                var n = game.breathWallN;
                if (Random.value < 0.6f)
                {
                    // 贴上屏障往下流：落在命中点周围 6cm 内，初速度沿屏障随机散开一点
                    var t1 = Vector3.Cross(n, Vector3.up); if (t1.sqrMagnitude < 1e-4f) t1 = Vector3.Cross(n, Vector3.right); t1.Normalize(); var t2 = Vector3.Cross(n, t1);
                    var o = Random.insideUnitCircle * 0.06f; var p = e + t1 * o.x + t2 * o.y;
                    var r = new Rill { p = p, v = (t1 * Random.Range(-1f, 1f) + t2 * Random.Range(-1f, 0.6f)) * 0.12f, s = Random.Range(0.0045f, 0.0075f), wall = true };
                    SnapToWall(r); r.floor = FloorFor(barrierGeo.Foot(r.p), z, out r.water);
                    rills.Add(r); return;
                }
                var v = -n * Random.Range(0.25f, 0.6f) + Random.insideUnitSphere * 0.25f + Vector3.up * Random.Range(0.15f, 0.45f);
                AddFlyingDrop(e - n * 0.01f, v, z);
                return;
            }
            // 打在楼 / 地面 / 水面上：往回溅
            var back = -bd; back.y = Mathf.Abs(back.y) * 0.3f;
            AddFlyingDrop(e - bd * 0.01f, back * Random.Range(0.2f, 0.5f) + Random.insideUnitSphere * 0.3f + Vector3.up * Random.Range(0.3f, 0.65f), z);
        }

        /// <summary>飞出去的水珠：按抛物线预测落点，在那里查一次落点高度（楼顶 / 地面 / 水面）</summary>
        void AddFlyingDrop(Vector3 p, Vector3 v, Zone z)
        {
            float y0 = z.origin.y, dy = p.y - y0;
            float tl = (v.y + Mathf.Sqrt(Mathf.Max(0, v.y * v.y + 2 * RillG * Mathf.Max(dy, 0)))) / RillG;
            var land = p + new Vector3(v.x, 0, v.z) * tl; land.y = y0;
            float fl = FloorFor(land, z, out bool water);
            rills.Add(new Rill { p = p, v = v, s = Random.Range(0.004f, 0.0075f), floor = Mathf.Min(fl, p.y - 0.001f), water = water });
        }

        float FloorFor(Vector3 p, Zone z, out bool water)
        {
            float g = z.origin.y, s = Support(z, p, g); water = false;
            if (s < g - 0.01f) { water = !float.IsNaN(waterY); return water ? waterY : g; }   // 不是陆地（港湾的水面）
            return s;
        }

        void SnapToWall(Rill r)
        {
            float f = barrierGeo.F(r.p); if (f < 1e-3f) return;
            var c = barrierGeo.c; var d = r.p - c; var hz = new Vector3(d.x, 0, d.z) * (0.996f / f);
            r.p = new Vector3(c.x + hz.x, r.p.y, c.z + hz.z);
        }

        void UpdateRills(float dt)
        {
            for (int i = rills.Count - 1; i >= 0; i--)
            {
                var r = rills[i]; r.age += dt;
                if (r.wall)
                {
                    // 沿屏障曲面往下流：重力去掉法向分量，速度贴着曲面，黏滞阻尼（越快拖得越重，水痕不会一下子冲下去）
                    var n = barrierGeo.Normal(r.p); var g = Vector3.down * RillG; g -= n * Vector3.Dot(g, n);
                    r.v += g * dt; r.v -= n * Vector3.Dot(r.v, n); r.v *= 1 - Mathf.Min(0.9f, (2.2f + r.v.magnitude * 6f) * dt);
                    r.v.x += Mathf.Sin(r.age * 11 + i) * 0.02f * dt; r.v.z += Mathf.Cos(r.age * 9 + i) * 0.02f * dt;   // 一点点蜿蜒
                    r.p += r.v * dt; SnapToWall(r);
                }
                else
                {
                    var p0 = r.p; r.v += Vector3.down * (RillG * dt); r.p += r.v * dt;
                    if (barrierGeo.Cross(p0, r.p, out var wp)) { r.p = wp; r.wall = true; r.v *= 0.2f; SnapToWall(r); r.floor = FloorFor(barrierGeo.Foot(r.p), barrierGeo.zone, out r.water); }   // 溅到屏障上：贴上去往下流
                }
                if (r.p.y <= r.floor + 0.001f || r.age > 6)
                {
                    if (r.age <= 6) AddPuddle(new Vector3(r.p.x, r.floor, r.p.z), r.water);
                    rills.RemoveAt(i); continue;
                }
                float sp = r.v.magnitude;
                var rot = sp > 0.02f ? Quaternion.LookRotation(r.v / sp) : Quaternion.identity;
                dropFx.Add(r.p, rot, new Vector3(r.s * 0.8f, r.s * 0.8f, r.s * (1 + Mathf.Min(sp * (r.wall ? 8 : 2.5f), 1.5f))), RillC, 0.45f);
            }
        }

        void AddPuddle(Vector3 p, bool water)
        {
            if (water)
            {
                if (Random.value < 0.35f) wrings.Add(new WaterRing { p = p + Vector3.up * 0.0005f, r0 = 0.006f, r1 = 0.035f, life = 0.6f });   // 落进水里：只泛一圈水纹
                return;
            }
            foreach (var q in puddles)
                if ((q.p - p).sqrMagnitude < (q.r + 0.04f) * (q.r + 0.04f) && Mathf.Abs(q.p.y - p.y) < 0.01f)
                {
                    q.r = Mathf.Min(q.rMax, q.r + 0.004f); q.fresh = 0; q.fade = 1;
                    q.p += (new Vector3(p.x, q.p.y, p.z) - q.p) * 0.04f;   // 往新水落下的那边慢慢挪一点（流淌的样子）
                    if (Random.value < 0.25f) wrings.Add(new WaterRing { p = p + Vector3.up * 0.0012f, r0 = 0.004f, r1 = 0.02f, life = 0.45f });
                    return;
                }
            if (puddles.Count >= 60) puddles.RemoveAt(0);
            puddles.Add(new Puddle { p = p, r = 0.014f, rMax = Random.Range(0.06f, 0.09f), yaw = Random.Range(0, 360f), shape = Random.Range(0, 4),
                o1 = new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.3f, 0.3f), Random.Range(0.35f, 0.6f)) });
            wrings.Add(new WaterRing { p = p + Vector3.up * 0.0012f, r0 = 0.004f, r1 = 0.025f, life = 0.5f });
        }

        void UpdatePuddles(float dt)
        {
            for (int i = puddles.Count - 1; i >= 0; i--)
            {
                var q = puddles[i]; q.fresh += dt;
                if (q.fresh > 2.5f) { q.fade -= dt / 1.6f; if (q.fade <= 0) { puddles.RemoveAt(i); continue; } }
                var c = PuddleC; c.a *= q.fade; float d = q.r * 2; var rot = Quaternion.Euler(0, q.yaw, 0);
                var ax = rot * Vector3.right; var az = rot * Vector3.forward; var y = Vector3.up * 0.0009f;
                splatFx[q.shape].Add(q.p + y, rot, new Vector3(d, 1, d * 0.85f), c, 0);   // 一整片不规则的水（不叠片：半透明叠在一起会深一块浅一块）
                // 倒影：远处霓虹在水面上拉出的一两道细长高光（朝玩家方向拉长，像真的倒影），很淡
                var toHead = game.headPos - q.p; toHead.y = 0; var gr = toHead.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(toHead.normalized) : rot;
                var g1 = GlintC; g1.a *= q.fade; var g2 = GlintC2; g2.a *= q.fade;
                var gp = q.p + y * 1.3f + (ax * q.o1.x + az * q.o1.y) * q.r;
                splatFx[(q.shape + 1) % 4].Add(gp, gr, new Vector3(d * 0.09f, 1, d * q.o1.z), g1, 0.6f);
                splatFx[(q.shape + 2) % 4].Add(gp + (ax * 0.3f - az * 0.2f) * q.r, gr, new Vector3(d * 0.06f, 1, d * q.o1.z * 0.6f), g2, 0.6f);
            }
        }

        /// <summary>自检用：最大那一滩水渍的中心和半径（没有 = null）</summary>
        public Vector4? DebugPuddle() { Puddle b = null; foreach (var q in puddles) if (b == null || q.r > b.r) b = q; return b == null ? null : new Vector4(b.p.x, b.p.y, b.p.z, b.r); }

        /// <summary>自检用：屏障最小 / 最大半径、离城边的内缩范围、当前碰撞点 / 水珠 / 水渍数</summary>
        public string DebugBarrier()
        {
            if (barrierGeo == null) return "无屏障";
            var z = barrierGeo.zone; float mn = 9, mx = 0, inMin = 9, inMax = 0;
            for (int i = 0; i < 360; i++)
            {
                float th = -Mathf.PI + i * Mathf.Deg2Rad; float r = barrierGeo.RAt(th);
                float cs = Mathf.Abs(Mathf.Cos(th)), sn = Mathf.Abs(Mathf.Sin(th));
                float edge = Mathf.Min(cs > 1e-4f ? z.w * 0.5f / cs : 1e9f, sn > 1e-4f ? z.h * 0.5f / sn : 1e9f);
                mn = Mathf.Min(mn, r); mx = Mathf.Max(mx, r); inMin = Mathf.Min(inMin, edge - r); inMax = Mathf.Max(inMax, edge - r);
            }
            return $"半径 {mn:F2}～{mx:F2}，离城边 {inMin:F2}～{inMax:F2}，直墙 {barrierGeo.Hw:F2} 顶 {barrierGeo.H:F2}；碰撞点 {wallHits.Count} 水珠 {rills.Count} 水渍 {puddles.Count} 画={(barrierR && barrierR.enabled)}";
        }
    }
}
