// 12-17 用户（12-16 反馈）：所有建筑都能破坏 —— 桥、隧道口、总站这些大件也要，不能有拆不掉的东西。
// 通用“可拆场景件”：一组块（Piece），每块 = 一个或几个渲染器（合批过的先从合批网格里剔出来），各自有血量。
//   · 手快速打到 1 点、扔东西砸到 2 点、大招光束扫到直接打满、震地 / 爆炸 / 别的东西塌下来砸到按 HitArea 给的点数
//   · 凡事有过程：每挨一下 —— 抖一下、迸火星、冒灰、钢响；血量打空 —— 预警（吱呀、越抖越厉害、两头迸火星，0.6 秒）
//     → 塌：绕底边朝挨打的方向歪、往下坐、被压扁 → 碰到地面整块碎成瓦砾堆 + 尘浪 + 砸扁底下的车 → 连锁（见下）
//   · 连锁（12-16 用户：连锁破坏要控性能）：块与块的邻接表在登记时算好一次（包围盒外扩 1cm 相交 = 相邻）；
//     一块塌了，邻块挨 2 点、压到的楼 / 高架 / 码头按 MonsterGame 的连锁队列处理；连锁最多传 3 层（Cfg.ChainMaxDepth），
//     同一帧最多开始塌 2 块（其余排到下一帧），不用刚体
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrBreakable : MonoBehaviour, GameView.IHittable, GameView.IBreakable
    {
        public class Piece
        {
            public string name; public readonly List<Renderer> rs = new(); public Bounds box;
            public int hp, hpMax; public Color tint = new(0.42f, 0.42f, 0.46f); public float solid = 1;   // 实心程度（空心壳 0.2～0.3）
            public Vector3 fallDir;            // 指定倒向（桥塔：朝玩家视线的侧面倒，看得清）；零 = 按挨打的方向
            public float waterY = float.NaN;   // 立在水里的（桥塔）：不碎成瓦砾，歪倒、砸起水花、沉下去
            public int state;   // 0 立着 / 1 预警 / 2 塌落 / 3 没了
            public float t, cd, vy, tilt; public Vector3 hitDir, hitAt; public int depth;
            public Transform pivot; public Vector3 p0; public Quaternion q0; public Vector3 axis;
            public readonly List<int> nb = new();
            public System.Action onBreak;   // 开始塌的那一刻（灯灭、断电之类）
        }
        public readonly List<Piece> pieces = new();
        GameView view; CityBuilder builder; float groundY;
        readonly List<(Piece p, int dmg, Vector3 at, Vector3 dir, int depth)> queue = new();
        MaterialPropertyBlock dmgMpb;
        const float TWarn = 0.6f;

        public static VrBreakable Make(string name, GameView view, CityBuilder builder, float groundY)
        {
            var b = new GameObject(name).AddComponent<VrBreakable>();
            b.view = view; b.builder = builder; b.groundY = groundY;
            if (view) view.hittables.Add(b);
            return b;
        }

        public Piece Add(string name, IEnumerable<Renderer> rs, int hp, Color tint)
        {
            var p = new Piece { name = name, hp = hp, hpMax = hp, tint = tint };
            foreach (var r in rs) if (r) p.rs.Add(r);
            if (p.rs.Count == 0) return null;
            p.box = p.rs[0].bounds; foreach (var r in p.rs) p.box.Encapsulate(r.bounds);
            pieces.Add(p);
            return p;
        }

        /// <summary>全部加完以后调一次：算邻接表</summary>
        public void Done()
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                var a = pieces[i].box; a.Expand(0.02f);
                for (int j = i + 1; j < pieces.Count; j++) if (a.Intersects(pieces[j].box)) { pieces[i].nb.Add(j); pieces[j].nb.Add(i); }
            }
        }

        // ───── 受击 ─────
        static bool In(Bounds b, Vector3 p, float pad) { b.Expand(pad * 2); return b.Contains(p); }
        public int HitHand(HandIn h, float speed)
        {
            int np = 1 + (h.pts != null ? Mathf.Min(h.nPts, 7) : 0);
            foreach (var pc in pieces)
            {
                if (pc.state != 0 || pc.cd > Time.time) continue;
                for (int i = 0; i < np; i++)
                {
                    var p = i == 0 ? h.palm : h.pts[i - 1];
                    if (In(pc.box, p, 0.006f)) { Damage(pc, 1, p, h.vel, 0); return 1; }
                }
            }
            return 0;
        }
        public bool HitFly(Vector3 p, Vector3 v, float r)
        {
            foreach (var pc in pieces) if (pc.state == 0 && In(pc.box, p, r)) { Damage(pc, 2, p, v, 0); return true; }
            return false;
        }
        public void HitArea(Vector3 c, float r, int dmg, int depth)
        {
            if (depth > Cfg.ChainMaxDepth) return;
            foreach (var pc in pieces)
            {
                if (pc.state != 0) continue;
                var q = pc.box.ClosestPoint(c); if ((q - c).sqrMagnitude > r * r) continue;
                var d = pc.box.center - c; d.y = 0;
                queue.Add((pc, dmg, q, d, depth));
            }
        }
        /// <summary>编辑器鼠标点击/桌面测试：射线精确命中真实子渲染器表面并逐级打裂至摧毁（绝不命中空气包围盒）</summary>
        public bool HitRay(Ray ray, float maxDist, Vector3 dir)
        {
            Piece best = null; float bestT = maxDist; Vector3 bestAt = default;
            foreach (var pc in pieces)
            {
                if (pc.state != 0 || pc.cd > Time.time) continue;
                var bx = pc.box; bx.Expand(0.015f);
                if (!bx.IntersectRay(ray, out float tBox) || tBox >= bestT) continue;
                // 进一步对真实子渲染器求交，确保受击点与裂痕严丝合缝贴在实际构件表面上
                bool hitSub = false;
                foreach (var r in pc.rs)
                {
                    if (!r || !r.enabled) continue;
                    if (r.bounds.IntersectRay(ray, out float tr) && tr > 0f && tr < bestT)
                    { bestT = tr; best = pc; bestAt = ray.GetPoint(tr); hitSub = true; }
                }
                if (!hitSub && tBox > 0f && tBox < bestT)
                { bestT = tBox; best = pc; bestAt = ray.GetPoint(tBox); }
            }
            if (best == null) return false;
            Damage(best, 1, bestAt, dir, 0);
            return true;
        }
        public bool HitBeam(Vector3 a, Vector3 b, float r)
        {
            bool any = false;
            foreach (var pc in pieces)
            {
                if (pc.state != 0) continue;
                var bx = pc.box; bx.Expand(r * 2);
                if (!bx.IntersectRay(new Ray(a, b - a), out float t) || t > Vector3.Distance(a, b)) continue;
                var at = a + (b - a).normalized * t;
                Damage(pc, pc.hp, at, b - a, 1); any = true;
            }
            return any;
        }

        void Damage(Piece pc, int dmg, Vector3 at, Vector3 dir, int depth)
        {
            if (pc.state != 0) return;
            pc.cd = Time.time + 0.24f; pc.hp -= dmg; pc.hitAt = at;
            dir.y = 0; if (dir.sqrMagnitude > 1e-6f) pc.hitDir = dir.normalized;
            if (view)
            {
                view.Sparks(at, 9, new Color(1f, 0.8f, 0.45f), 0.28f);
                view.FxSmoke(at, Vector3.up * 0.03f, 0.026f, 0.9f, new Color(0.68f, 0.66f, 0.72f));
            }
            MonsterAudio.Play("sfx_smash", at, 0.55f, 0.85f);
            if (view && view.game != null) view.game.AddRage(Cfg.RageMax * 0.015f);
            if (pc.hp > 0)
            {
                // 12-18 大型物体分层/分阶段破坏反馈：先出可见立体裂痕与压暗焦痕，让玩家一眼看出“打裂了，再打就要塌”
                ShowCrack(pc, at);
                return;
            }
            StartBreak(pc, depth);
        }

        void ShowCrack(Piece pc, Vector3 at)
        {
            // 12-18 彻底杜绝“受击变白模”：绝不把统一的灰白 _BaseColor 覆写到带色/带贴图的材质上！
            // 仅逐渲染器读取原材质颜色后做轻度压暗焦化，完整保留砖红/金框/贴图/指针等原本外观
            float dmgK = 1f - Mathf.Clamp01((float)pc.hp / Mathf.Max(1, pc.hpMax));
            dmgMpb ??= new MaterialPropertyBlock();
            float shade = Mathf.Lerp(1f, 0.72f, dmgK);
            Renderer nearR = null; float nearD = float.MaxValue;
            foreach (var r in pc.rs)
            {
                if (!r || !r.enabled) continue;
                var mat = r.sharedMaterial;
                if (mat != null)
                {
                    r.GetPropertyBlock(dmgMpb);
                    if (mat.HasProperty("_BaseColor"))
                    {
                        var orig = mat.GetColor("_BaseColor");
                        dmgMpb.SetColor("_BaseColor", new Color(orig.r * shade, orig.g * shade * 0.97f, orig.b * shade * 0.95f, orig.a));
                    }
                    if (mat.HasProperty("_Damage")) dmgMpb.SetFloat("_Damage", Mathf.Clamp01(dmgK * 0.85f));
                    r.SetPropertyBlock(dmgMpb);
                }
                if (r.name.StartsWith("Crack") || r.name.StartsWith("Chip")) continue;
                var cp = r.bounds.ClosestPoint(at);
                float d = (cp - at).sqrMagnitude;
                if (d < nearD && r.bounds.size.magnitude > 0.015f) { nearD = d; nearR = r; }
            }
            if (!nearR) return;
            // 把裂纹精确投射到真实子渲染器的外表面（选距离受击点最近的包围盒面），彻底杜绝浮空
            var rb = nearR.bounds;
            var p = rb.ClosestPoint(at);
            float dxP = Mathf.Abs(rb.max.x - p.x), dxN = Mathf.Abs(p.x - rb.min.x);
            float dzP = Mathf.Abs(rb.max.z - p.z), dzN = Mathf.Abs(p.z - rb.min.z);
            float dyP = Mathf.Abs(rb.max.y - p.y);
            Vector3 n; float minF = Mathf.Min(Mathf.Min(dxP, dxN), Mathf.Min(dzP, dzN));
            if (dyP < minF * 0.8f) { n = Vector3.up; p.y = rb.max.y; }
            else if (dxP <= dxN && dxP <= dzP && dxP <= dzN) { n = Vector3.right; p.x = rb.max.x; }
            else if (dxN <= dzP && dxN <= dzN) { n = Vector3.left; p.x = rb.min.x; }
            else if (dzP <= dzN) { n = Vector3.forward; p.z = rb.max.z; }
            else { n = Vector3.back; p.z = rb.min.z; }

            var cr = new GameObject("PieceCrack"); cr.transform.SetParent(transform, true);
            cr.transform.SetPositionAndRotation(p + n * 0.0012f, Quaternion.LookRotation(n, n.y > 0.8f ? Vector3.forward : Vector3.up));
            var box = CityMeshes.Box();
            var cMat = CityMaterials.Solid("#1b1a22");
            var rMat = CityMaterials.Solid("#" + ColorUtility.ToHtmlStringRGB(Color.Lerp(pc.tint, new Color(0.55f, 0.53f, 0.50f), 0.45f)));
            float sz = Mathf.Clamp(Mathf.Min(rb.size.x, Mathf.Max(rb.size.y, rb.size.z)) * 0.22f, 0.010f, 0.028f);
            // 12-18 自然贴墙碎裂崩口（多层错落暗腔 + 细微边缘崩碴，彻底告别生硬交叉大黑棍）
            for (int k = 0; k < 3; k++)
            {
                var core = new GameObject("CrackCore"); core.transform.SetParent(cr.transform, false);
                core.transform.localPosition = new Vector3(Random.Range(-0.14f, 0.14f) * sz, Random.Range(-0.14f, 0.14f) * sz, 0.0004f);
                core.transform.localRotation = Quaternion.Euler(0, 0, k * 56f + Random.Range(-18f, 18f));
                core.transform.localScale = new Vector3(sz * Random.Range(0.46f, 0.68f), sz * Random.Range(0.28f, 0.44f), 0.0011f);
                core.AddComponent<MeshFilter>().sharedMesh = box;
                var cmr = core.AddComponent<MeshRenderer>(); cmr.sharedMaterial = cMat; cmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            for (int k = 0; k < 5; k++)
            {
                var ch = new GameObject("Chip"); ch.transform.SetParent(cr.transform, false);
                float ang = k * 1.26f + Random.Range(-0.3f, 0.3f);
                ch.transform.localPosition = new Vector3(Mathf.Cos(ang) * sz * Random.Range(0.26f, 0.40f), Mathf.Sin(ang) * sz * Random.Range(0.26f, 0.40f), 0.0009f);
                ch.transform.localRotation = Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(-10f, 10f), ang * Mathf.Rad2Deg);
                ch.transform.localScale = new Vector3(sz * Random.Range(0.18f, 0.28f), sz * Random.Range(0.10f, 0.16f), 0.0015f);
                ch.AddComponent<MeshFilter>().sharedMesh = box;
                var mr = ch.AddComponent<MeshRenderer>(); mr.sharedMaterial = rMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            pc.rs.AddRange(cr.GetComponentsInChildren<Renderer>());
        }

        void StartBreak(Piece pc, int depth)
        {
            pc.state = 1; pc.t = 0; pc.depth = depth;
            // 合批过的：从合批网格里剔掉，用它自己的渲染器（才能抖、能塌）
            if (builder != null) foreach (var r in pc.rs) if (r is MeshRenderer mr) builder.DetachPart(mr);
            // 支点放在底面、倒向那一侧的边上（没方向就在底面中心，原地坐下去）
            var c = pc.box.center; var d = pc.fallDir.sqrMagnitude > 1e-6f ? pc.fallDir : pc.hitDir;
            if (d.sqrMagnitude < 1e-6f) { d = c - (view && view.game != null ? view.game.headPos : Vector3.zero); d.y = 0; d = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward; }
            pc.hitDir = d;
            var pv = new GameObject("Breaking_" + pc.name).transform; pv.SetParent(transform, true);
            // 12-20 支点放底面中心而非外缘，配合重力垂直解体坍塌（告别整栋侧翻假动画）
            pv.position = new Vector3(c.x, pc.box.min.y, c.z);
            foreach (var r in pc.rs) if (r) { r.enabled = true; r.transform.SetParent(pv, true); }
            pc.pivot = pv; pc.p0 = pv.position; pc.q0 = pv.rotation; pc.axis = Vector3.Cross(Vector3.up, d);
            MonsterAudio.Play("sfx_creak", c, 0.75f, 0.9f);
            pc.onBreak?.Invoke();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            // 连锁 / 范围伤害排队：每帧最多开始处理 2 块
            int started = 0;
            for (int i = 0; i < queue.Count && started < Cfg.ChainPerFrame; )
            {
                var (p, dmg, at, dir, depth) = queue[i]; queue.RemoveAt(i);
                if (p.state != 0) continue;
                bool brk = p.hp - dmg <= 0;
                p.cd = 0; Damage(p, dmg, at, dir, depth);
                if (brk) started++;
            }
            foreach (var pc in pieces)
            {
                if (pc.state == 0) continue;   // 平时挨打：火星 + 冒灰 + 钢响（合批过的抖不了，不单独抖）
                if (pc.state == 3) continue;
                pc.t += dt;
                var c = pc.box.center;
                if (pc.state == 1)
                {   // 预警：越抖越厉害、迸火星、冒灰
                    float k = pc.t / TWarn, a = Mathf.Sin(Time.time * 60) * 0.0015f * (0.4f + k);
                    pc.pivot.position = pc.p0 + new Vector3(a, a * 0.4f, -a);
                    if (view && Random.value < dt * 10)
                    {
                        var e = pc.box.extents; var sp = c + Vector3.Scale(e, new Vector3(Random.Range(-1f, 1f), Random.Range(-0.6f, 0.4f), Random.Range(-1f, 1f)));
                        view.Sparks(sp, 3, new Color(1f, 0.75f, 0.4f), 0.2f);
                        if (Random.value < 0.4f) view.FxSmoke(sp, Vector3.up * 0.015f, 0.018f, 0.9f, new Color(0.7f, 0.68f, 0.72f));
                    }
                    if (pc.t >= TWarn)
                    {
                        pc.state = 2; pc.t = 0; pc.vy = 0;
                        MonsterAudio.Play("sfx_collapse", c, 0.8f, 1f);
                        if (view) { view.Sparks(pc.hitAt, 12, new Color(1f, 0.85f, 0.5f), 0.35f); view.Shake(0.12f); }
                    }
                }
                else if (pc.state == 2 && !float.IsNaN(pc.waterY))
                {   // 12-20 水中桥塔/桥墩：不再像木棍刚性侧翻 84°，改为结构受压断裂、自然微倾(≤14°)并重力垂直坍缩砸入水中激起大片水花
                    pc.vy += 1.45f * dt;
                    float sink = (pc.p0.y - pc.pivot.position.y) + pc.vy * dt;
                    float prevTilt = pc.tilt;
                    pc.tilt = Mathf.Min(14f, pc.tilt + (12f + 24f * pc.t) * dt);
                    pc.pivot.SetPositionAndRotation(pc.p0 + Vector3.down * sink, Quaternion.AngleAxis(pc.tilt, pc.axis) * pc.q0);
                    var s = pc.pivot.localScale; s.y = Mathf.Max(0.45f, 1f - sink / Mathf.Max(0.05f, pc.box.size.y * 1.4f)); pc.pivot.localScale = s;
                    if (view && Random.value < dt * 14f)
                    {
                        var sp = new Vector3(c.x + Random.Range(-pc.box.extents.x, pc.box.extents.x), pc.waterY, c.z + Random.Range(-pc.box.extents.z, pc.box.extents.z));
                        view.Splash(sp, 0.045f + pc.box.extents.x * 0.35f);
                        if (Random.value < 0.5f) view.Sparks(sp + Vector3.up * 0.04f, 4, new Color(1f, 0.8f, 0.45f), 0.25f);
                    }
                    if (view && prevTilt < 4f && pc.tilt >= 4f)
                    {
                        view.Shake(0.32f); MonsterAudio.Play("sfx_splash", new Vector3(c.x, pc.waterY, c.z), 1f, 0.65f);
                        MonsterAudio.Play("sfx_collapse", c, 0.85f, 0.72f);
                    }
                    if (sink > pc.box.size.y * 0.95f + 0.06f) { pc.state = 3; Destroy(pc.pivot.gameObject); }
                }
                else if (pc.state == 2)
                {   // 12-20 陆地大件（桥头堡/隧道/车站/工地楼/雕塑）：重力垂直压垮坍缩（仅自然微倾 ≤9°，绝不侧翻）
                    pc.vy += 3.0f * dt;
                    float sink = Mathf.Min(pc.box.size.y * 0.75f, (pc.p0.y - pc.pivot.position.y) + pc.vy * dt);
                    pc.tilt = Mathf.Min(9f, pc.tilt + (12f + 35f * pc.t) * dt);
                    pc.pivot.SetPositionAndRotation(pc.p0 + Vector3.down * sink, Quaternion.AngleAxis(pc.tilt, pc.axis) * pc.q0);
                    var s = pc.pivot.localScale; s.y = Mathf.Max(0.28f, 1 - sink / Mathf.Max(0.001f, pc.box.size.y)); pc.pivot.localScale = s;
                    if (pc.t > 0.52f || sink >= pc.box.size.y * 0.74f) Land(pc);
                }
            }
        }

        void Land(Piece pc)
        {
            pc.state = 3;
            var c = pc.box.center; var g = new Vector3(c.x, groundY, c.z);
            if (view)
            {
                int n = Mathf.Clamp(Mathf.RoundToInt(pc.box.size.x * pc.box.size.z * 1400), 14, 60);
                view.ShatterChunk(pc.pivot, pc.tint, pc.hitDir * 0.08f, n, pc.solid);
                // 12-20 任何隧道/桥头堡/车站/工地楼/牌坊/雕塑摧毁后原地留存厚实钢筋混凝土地基残骸，绝不凭空消失
                view.AddGenericRubbleBase(g, Mathf.Clamp(pc.box.size.x * 0.92f, 0.04f, 0.36f), Mathf.Clamp(pc.box.size.z * 0.92f, 0.04f, 0.36f), pc.tint);
                view.AddDust(g, Mathf.Clamp(Mathf.Max(pc.box.extents.x, pc.box.extents.z) * 0.9f, 0.04f, 0.14f));
                view.Shake(0.18f);
                view.PanicAt(g, 0.2f);
                var z = view.game != null && view.game.city.zones.Count > 0 ? view.game.city.zones[0] : null;
                if (z != null) view.FlattenCarsAlong(g - pc.hitDir * pc.box.extents.magnitude * 0.5f, g + pc.hitDir * pc.box.extents.magnitude * 0.5f, Mathf.Max(pc.box.extents.x, pc.box.extents.z) * 0.6f, z);
                view.Pow("crash", c + Vector3.up * 0.05f);
                var game = view.game;
                if (game != null)
                {
                    game.AddRage(Cfg.RageMax * 0.05f); game.Gain("mod", 2);
                    // 连锁：邻块挨 2 点；压到的楼 / 高架 / 码头交给 MonsterGame 的连锁队列（同一套层数上限）
                    if (pc.depth < Cfg.ChainMaxDepth)
                    {
                        foreach (int j in pc.nb) if (pieces[j].state == 0) queue.Add((pieces[j], 2, pieces[j].box.ClosestPoint(c), pieces[j].box.center - c, pc.depth + 1));
                        float r = Mathf.Max(pc.box.extents.x, pc.box.extents.z) * 0.8f;
                        game.ChainArea(g + pc.hitDir * r * 0.3f, r, pc.hitDir, pc.depth + 1, this);
                    }
                }
            }
            else if (pc.pivot) Destroy(pc.pivot.gameObject);
        }
    }
}

namespace Monster.Game
{
    /// <summary>12-17 把一块大网格按三角形重心分到几段（key 函数给段号），每段一个新物体（同材质），原物体删掉。返回各段的渲染器（段号 → 渲染器）</summary>
    public static class MeshSplit
    {
        public static Dictionary<int, MeshRenderer> Split(MeshRenderer src, System.Func<Vector3, int> key)
        {
            var res = new Dictionary<int, MeshRenderer>();
            if (!src) return res;
            var mf = src.GetComponent<MeshFilter>(); var m = mf ? mf.sharedMesh : null; if (!m) return res;
            var tr = src.transform;
            var V = m.vertices; var N = m.normals; var U = m.uv; var U2 = m.uv2; var C = m.colors; var T = m.triangles;
            bool hasN = N.Length == V.Length, hasU = U.Length == V.Length, hasU2 = U2.Length == V.Length, hasC = C.Length == V.Length;
            var parts = new Dictionary<int, (List<int> tri, Dictionary<int, int> map)>();
            for (int i = 0; i < T.Length; i += 3)
            {
                var c = tr.TransformPoint((V[T[i]] + V[T[i + 1]] + V[T[i + 2]]) / 3f);
                int k = key(c);
                if (!parts.TryGetValue(k, out var pt)) parts[k] = pt = (new List<int>(), new Dictionary<int, int>());
                for (int j = 0; j < 3; j++) { int vi = T[i + j]; if (!pt.map.TryGetValue(vi, out int ni)) pt.map[vi] = ni = pt.map.Count; pt.tri.Add(ni); }
            }
            foreach (var kv in parts)
            {
                var map = kv.Value.map; int n = map.Count;
                var v = new Vector3[n]; var nn = hasN ? new Vector3[n] : null; var uu = hasU ? new Vector2[n] : null; var u2 = hasU2 ? new Vector2[n] : null; var cc = hasC ? new Color[n] : null;
                foreach (var e in map) { v[e.Value] = V[e.Key]; if (hasN) nn[e.Value] = N[e.Key]; if (hasU) uu[e.Value] = U[e.Key]; if (hasU2) u2[e.Value] = U2[e.Key]; if (hasC) cc[e.Value] = C[e.Key]; }
                var mesh = new Mesh { name = m.name + "_" + kv.Key, indexFormat = n > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                mesh.vertices = v; if (hasN) mesh.normals = nn; if (hasU) mesh.uv = uu; if (hasU2) mesh.uv2 = u2; if (hasC) mesh.colors = cc;
                mesh.triangles = kv.Value.tri.ToArray(); mesh.RecalculateBounds();
                var go = new GameObject(src.name + "_" + kv.Key); go.transform.SetParent(tr.parent, false);
                go.transform.SetLocalPositionAndRotation(tr.localPosition, tr.localRotation); go.transform.localScale = tr.localScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = src.sharedMaterials; r.shadowCastingMode = src.shadowCastingMode;
                res[kv.Key] = r;
            }
            Object.Destroy(src.gameObject);
            return res;
        }
    }
}
