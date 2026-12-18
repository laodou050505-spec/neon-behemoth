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
            var tower = builder.ModuleTower(Style, null, W(X, Y, 0), -F, Sw, TowerH, 9017, out float frontZ, out float topY, "HqTower");
            if (!tower) return null;
            Top = W(X, Y, 0) + Vector3.up * topY;
            // 大屏的铁框（屏幕本身是单独一块，见 HqScreen）
            const float SW = 0.27f, SH = 0.3f, S0 = 0.42f; float face = Y - frontZ - 0.004f;
            mb.Box(W(X, face - 0.012f, S0 - 0.012f), q, new Vector3(SW + 0.024f, SH + 0.024f, 0.022f), VrElevated.CConcD);
            mb.Box(W(X, face - 0.024f, S0 - 0.03f), q, new Vector3(0.05f, 0.018f, 0.02f), VrElevated.CSteel);   // 底下的检修托架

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
            if (hs) { hs.host = storeys[k]; hs.frame = frame; hs.view = g; }
            Hq = bd;
            // 12-18 总部大型能量护盾 + 所有防御塔能量连线（全部塔倒下前保护总部，单塔倒断线削弱，末塔倒 0.65s 预警碎裂）
            if (city.towers.Count > 0)
                Shield = VrHqShield.Make(tower.parent, g, bd, hs, tower.position, Sw, tops[^1]);
        }
    }

    /// <summary>总部正面的大屏：深色底 + 霓虹字。Show 切内容（带一下花屏换台）；Glitch 花屏一下；Alarm 红色呼吸</summary>
    public class HqScreen : MonoBehaviour
    {
        Material bg; TextMeshPro big, small; float w, h, glitchT = -1, onT = -1; bool on, alarm, dying; string nextBig, nextSmall; Color nextCol;
        static readonly Color Off = new(0.02f, 0.02f, 0.04f), Base = new(0.05f, 0.05f, 0.14f);
        public void Make(Vector3 center, Quaternion faceAway, float w, float h)
        {
            this.w = w; this.h = h;
            // 本地 −Z 朝玩家（和 NeonKit 的牌子一样）：faceAway = 朝楼里
            transform.SetPositionAndRotation(center, faceAway);
            bg = NeonKit.Mat(Off, 3000);
            NeonKit.Shape(transform, "Panel", NeonKit.RoundRect(w, h, 0.004f), Vector3.zero, bg);
            big = NeonKit.Text(transform, new Vector3(0, h * 0.08f, -0.002f), 110, NeonKit.Pink, 3002);
            small = NeonKit.Text(transform, new Vector3(0, -h * 0.26f, -0.002f), 48, NeonKit.Cyan, 3002);
            foreach (var t in new[] { big, small }) { t.transform.localScale = Vector3.one * 0.01f; t.text = ""; }
        }
        /// <summary>开机 / 换台：先花屏 0.35 秒再出新内容</summary>
        public void Show(string zh, string sub, Color c, bool alarmOn = false)
        {
            nextBig = zh; nextSmall = sub; nextCol = c; alarm = alarmOn; glitchT = 0;
            if (!on) { on = true; onT = 0; MonsterAudio.Play("sfx_neon", transform.position, 0.45f, 0.7f); }
        }
        /// <summary>结局熄灯扫到这里：花屏一下，然后黑屏（集团的霓虹不再亮）</summary>
        public void PowerOff() { if (!on || dying) return; dying = true; nextBig = ""; nextSmall = ""; nextCol = Color.clear; alarm = false; glitchT = 0; MonsterAudio.Play("sfx_blackout", transform.position, 0.35f, 1.3f); }
        public void Glitch() { if (on) { nextBig ??= big.text; glitchT = 0; nextBig = big.text; nextSmall = small.text; nextCol = big.color; } }
        public Transform host, frame; public GameView view; bool hostGone;
        void Update()
        {
            if (!bg) return;
            float dt = Time.deltaTime;
            // 12-17 所在的那层塌了：大屏迸一把火花、黑掉，屏和铁框一起往下掉、碎成瓦砾
            if (host && !hostGone && !host.gameObject.activeInHierarchy)
            {
                hostGone = true; on = false; big.text = small.text = ""; bg.color = Off;
                MonsterAudio.Play("sfx_blackout", transform.position, 0.6f, 0.9f);
                if (view)
                {
                    view.Sparks(transform.position, 24, new Color(0.6f, 0.9f, 1f), 0.45f);
                    var grp = new GameObject("HqScreenFall").transform; grp.position = transform.position;
                    transform.SetParent(grp, true); if (frame) frame.SetParent(grp, true);
                    view.AddWreck(grp, Vector3.down * 0.05f - transform.forward * 0.12f, 2.5f);
                }
                return;
            }
            if (!on) { bg.color = Off; return; }
            var col = Base;
            if (glitchT >= 0)
            {
                glitchT += dt;
                // 花屏：底色乱跳、字抖开、一半时间黑掉
                float n = Mathf.PerlinNoise(Time.time * 40, 3.1f);
                col = n > 0.5f ? Color.Lerp(Base, new Color(0.5f, 0.2f, 0.6f), n) : Off;
                big.transform.localPosition = new Vector3((n - 0.5f) * w * 0.2f, h * 0.08f, -0.002f);
                big.alpha = small.alpha = n > 0.35f ? 0.8f : 0;
                if (glitchT > 0.35f)
                {
                    glitchT = -1; big.transform.localPosition = new Vector3(0, h * 0.08f, -0.002f);
                    NeonKit.SetText(big, nextBig ?? "", 3002); NeonKit.SetText(small, nextSmall ?? "", 3002);
                    big.color = nextCol; small.color = Color.Lerp(nextCol, Color.white, 0.4f);
                    NeonKit.Fit(big, w * 0.86f, h * 0.45f); NeonKit.Fit(small, w * 0.86f, h * 0.2f);
                    big.alpha = small.alpha = 1;
                    if (dying) { on = false; big.text = small.text = ""; }
                }
            }
            else if (alarm)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 1.6f);   // 红色慢呼吸（0.8Hz，不是频闪）
                col = Color.Lerp(new Color(0.12f, 0.02f, 0.04f), new Color(0.4f, 0.04f, 0.08f), k);
            }
            if (onT >= 0) { onT += dt; col = Color.Lerp(Off, col, Mathf.Clamp01(onT / 0.5f)); if (onT > 0.5f) onT = -1; }
            bg.color = col;
        }
        void OnDestroy() { if (bg) Destroy(bg); }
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
            // 大型六边形能量罩（复用 SealShield，底部贴地不悬空）
            s.dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            DestroyImmediate(s.dome.GetComponent<Collider>());
            s.dome.name = "HqDome"; s.dome.transform.SetParent(go.transform, false);
            s.dome.transform.position = basePos + Vector3.up * (h * 0.48f);
            s.dome.transform.localScale = new Vector3(sw * 1.56f, h * 1.15f, sw * 1.56f);
            s.domeMat = new Material(Shader.Find("Monster/SealShield")) { name = "hq_shield" };
            s.domeMat.SetColor("_Color", new Color(0.28f, 0.92f, 1f, 1f) * 1.5f);
            s.domeMat.SetFloat("_GroundY", basePos.y);
            var mr = s.dome.GetComponent<MeshRenderer>(); mr.sharedMaterial = s.domeMat;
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

            // 常态护盾随剩余防御塔数量平滑变弱，直观反馈“还差几座塔”
            if (hitFlash > 0) hitFlash = Mathf.Max(0, hitFlash - dt * 2.6f);
            float ratio = Mathf.Clamp01((float)alive / totalTowers);
            float strength = Mathf.Lerp(0.75f, 1.55f, ratio) + hitFlash * 0.8f;
            var baseCol = Color.Lerp(new Color(1f, 0.42f, 0.85f), new Color(0.28f, 0.92f, 1f), ratio);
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
