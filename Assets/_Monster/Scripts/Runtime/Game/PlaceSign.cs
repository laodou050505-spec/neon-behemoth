// 12-17 第⑥步 A（12-16 用户：关名不要再是楼上挂一块霓虹灯箱，要“长在这个地方”的实物）：每关一块专门做的关名牌 ——
//   1-1 钟楼底座的铜牌 / 1-2 横跨大道的路名龙门架 / 1-3 夜市牌坊（灯笼 + 柱上一串小招牌）/ 2-1 仓库墙上手刷的大“7”/
//   2-2 桥塔上竖排的桥名 / 3-1 立交桥侧的绿色指路牌 / 3-2 新盖的轻轨站（站名灯箱）/ 3-3 总站屋檐上的立体字 /
//   4-1 老厂房墙上生锈的铁皮厂名 / 4-2 总部大楼的石材楼名 / 5-1 老街牌坊（毛笔匾）/ 5-2 路口的路名杆。
//   · 开场时间线照旧（VrEntry.Open）：亮灯波之后灯具通电（TubeK），主名逐字亮起（Lit），最后一个字亮时另一种语言的小字一起亮；开打后一直亮着
//   · 双语：当前语言大、另一种语言小
//   · 都能打碎（VrBreakable：挨几下 → 抖 → 塌）；挂在楼 / 高架 / 桥塔 / 站棚上的，宿主塌了它跟着掉、灯跟着灭
//   · 只在 VR 建（MR 不放关名牌）
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Monster.Game
{
    /// <summary>开场里“通电 → 逐字点亮”的那块牌子（VrEntry.Open 用）</summary>
    public interface IOpenSign { Transform SignRoot { get; } int Letters { get; } float LetterK { get; } void TubeK(float k); void Lit(int n); void StartPlay(GameView v); }

    public partial class PlaceSign : MonoBehaviour, IOpenSign
    {
        /// <summary>关名牌用到的全部字（编辑器预烘 Serif / Brush 字体图集用）</summary>
        public static string AllText()
        {
            var sb = new StringBuilder();
            foreach (var d in VrLevels.All) { var e = Loc.EnOf(d.name); sb.Append(d.name).Append(e).Append(e.ToUpperInvariant()); }
            foreach (var s in Extra) sb.Append(s);
            return sb.ToString();
        }
        static readonly string[] Extra = { "陈记", "阿婆", "福兴", "旺角", "阿强", "春和", "0123456789" };

        // ───── 开场接口 ─────
        public Transform SignRoot => transform;
        public int Letters => vis.Count - 1;
        public float LetterK => Mathf.Min(1, 4.5f / Mathf.Max(1, Letters));   // 英文关名字母多：整句也在 1.6 秒左右亮完
        readonly List<TextMeshPro> mainOn = new(), subOn = new();
        readonly List<int> vis = new() { 0 };   // 第 n 个字亮起时 maxVisibleCharacters 该设多少（跳过空格 / 换行）
        readonly List<(Material m, Color off, Color on)> pow = new();
        float k0; int lit; bool dead;
        public void TubeK(float k) { k0 = k; foreach (var (m, a, b) in pow) if (m) m.SetColor("_Color", Color.Lerp(a, b, dead ? 0 : Mathf.Clamp01(k))); }
        public void Lit(int n)
        {
            lit = Mathf.Clamp(n, 0, Letters);
            foreach (var t in mainOn) if (t) t.maxVisibleCharacters = dead ? 0 : vis[lit];
            foreach (var t in subOn) if (t) t.maxVisibleCharacters = !dead && lit >= Letters ? 99999 : 0;
        }
        public void StartPlay(GameView v) { TubeK(1); Lit(Letters); }

        // ───── 可破坏 + 宿主 ─────
        VrBreakable br; readonly List<VrBreakable.Piece> pcs = new(); Func<bool> hostGone; float checkT;
        void Breakable(GameView view, CityBuilder builder, float groundY, params (Transform t, int hp, Color tint, float solid)[] parts)
        {
            if (view == null) return;
            br = VrBreakable.Make("PlaceSignBreak", view, builder, groundY); br.transform.SetParent(transform, true);
            foreach (var (t, hp, tint, solid) in parts)
            {
                if (!t) continue;
                var pc = br.Add(t.name, t.GetComponentsInChildren<Renderer>(), hp, tint); if (pc == null) continue;
                pc.solid = solid; pc.onBreak = Broken; pcs.Add(pc);
            }
            br.Done();
        }
        void Broken() { if (dead) return; dead = true; TubeK(k0); Lit(lit); MonsterAudio.Play("sfx_neon", transform.position, 0.35f, 0.6f); }
        void Update()
        {
            if (dead || hostGone == null || Time.time < checkT) return;
            checkT = Time.time + 0.1f;
            if (!hostGone()) return;
            hostGone = null;   // 宿主塌了：整块牌子当场挨一记重的（预警抖一下 → 塌下去）
            if (br) foreach (var pc in pcs) if (pc.state == 0) br.HitArea(pc.box.center, 0.01f, 99, 0);
            Broken();
        }
        /// <summary>p 点所在的可破坏件 / 高架一跨：塌了返回 true</summary>
        Func<bool> HostAt(Vector3 p, float pad = 0.012f)
        {
            foreach (var b in Object.FindObjectsByType<VrBreakable>(FindObjectsSortMode.None))
            {
                if (b == br) continue;
                foreach (var pc in b.pieces) { var bb = pc.box; bb.Expand(pad * 2); if (pc.state == 0 && bb.Contains(p)) { var q = pc; return () => q.state != 0; } }
            }
            foreach (var e in Object.FindObjectsByType<VrElevated>(FindObjectsSortMode.None))
                foreach (var s in e.spans) { if (!s.r) continue; var bb = s.r.bounds; bb.Expand(pad * 2); if (bb.Contains(p)) { var q = s; return () => q.state != 0; } }
            return null;
        }
        static Func<bool> HostBuilding(Building b, float y) => () => b.h <= 0 || MonsterGame.TopOf(b).y < y;

        // ───── 玩家视角坐标（x 右、y 前、h 高；原点 = 玩家脚下那片城的中心地面）─────
        static Vector3 C, R, F, Head; static Quaternion Q;
        static Vector3 W(float x, float y, float h) => C + R * x + F * y + Vector3.up * h;
        // 状态立牌的张角（关名牌不能落在它后面被挡住）：和 VrEntry 原灯箱的判定一样
        static bool hasBoard; static float bYaw, bPitch, bHalf, bHalfV;
        static void BoardCone(CityLayout city)
        {
            hasBoard = false; Vector3 bg = default; float bch = 0;
            if (!VrLevels.On || city.zones.Count == 0 || !VrLevels.BoardSpot(city.zones[0], Head, out bg, out _, out bch)) return;
            hasBoard = true;
            var bc = bg + Vector3.up * bch - Head; float bd = new Vector2(bc.x, bc.z).magnitude;
            bYaw = Mathf.Atan2(Vector3.Dot(bc, R), Vector3.Dot(bc, F)) * Mathf.Rad2Deg; bPitch = Mathf.Atan2(bc.y, bd) * Mathf.Rad2Deg;
            bool tut = VrLevels.TutDef(VrLevels.Cur); float bv = city.zones[0].boardView; bHalf = VrLevels.BoardHalf(tut, bv) + 3; bHalfV = VrLevels.BoardHalfV(tut, bv) + 2;
        }
        static bool BehindBoard(Vector3 p, float w, float h)
        {
            if (!hasBoard) return false;
            var q = p - Head; float qd = Mathf.Max(0.05f, new Vector2(q.x, q.z).magnitude);
            float qy = Mathf.Atan2(Vector3.Dot(q, R), Vector3.Dot(q, F)) * Mathf.Rad2Deg, qp = Mathf.Atan2(q.y, qd) * Mathf.Rad2Deg;
            return Mathf.Abs(Mathf.DeltaAngle(qy, bYaw)) < bHalf + Mathf.Atan(w * 0.5f / qd) * Mathf.Rad2Deg && Mathf.Abs(qp - bPitch) < bHalfV + Mathf.Atan(h * 0.5f / qd) * Mathf.Rad2Deg;
        }
        static bool Seen(CityLayout city, Vector3 p, float w, float h) => !BehindBoard(p, w, h) && !VrEntry.Blocked(city, null, Head, p);

        // ───── 造型小工具（全部在 parent 的本地坐标里；Box / 圆柱 / 棱锥的轴心都在底面）─────
        static Material M(string hex) => CityMaterials.Solid(hex);
        Material Pow(string offHex, string onHex, float onK)
        {
            var m = new Material(CityMaterials.GlowShader) { name = "placesign_pow" };
            var a = CityMaterials.Hex(offHex); var b = CityMaterials.Hex(onHex) * onK; b.a = 1;
            m.SetColor("_Color", a); pow.Add((m, a, b)); return m;
        }
        static Transform Part(Transform p, string name, Mesh mesh, Material m)
        {
            var go = new GameObject(name); go.transform.SetParent(p, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
        /// <summary>长方块：c = 中心，s = 尺寸，rz / ry / rx = 绕本地轴转（度）</summary>
        static Transform Bx(Transform p, Vector3 c, Vector3 s, Material m, float rz = 0, float ry = 0, float rx = 0)
        {
            var t = Part(p, "Box", CityMeshes.Box(), m); var q = Quaternion.Euler(rx, ry, rz);
            t.localRotation = q; t.localPosition = c - q * new Vector3(0, s.y * 0.5f, 0); t.localScale = s; return t;
        }
        /// <summary>圆柱：b = 底面中心，q = 朝向（默认竖直），d = 直径，h = 高</summary>
        static Transform Cy(Transform p, Vector3 b, float d, float h, Material m, Quaternion q = default, int seg = 12, float top = 1)
        {
            var t = Part(p, "Cyl", CityMeshes.Cylinder(seg, top), m);
            t.localRotation = q == default ? Quaternion.identity : q; t.localPosition = b; t.localScale = new Vector3(d, h, d); return t;
        }
        /// <summary>朝前（本地 −z）的圆片：c = 背面中心</summary>
        static Transform Disc(Transform p, Vector3 c, float d, float th, Material m, int seg = 24) => Cy(p, c, d, th, m, Quaternion.Euler(-90, 0, 0), seg);
        static Transform Group(Transform p, string name) { var g = new GameObject(name).transform; g.SetParent(p, false); return g; }

        // ───── 字 ─────
        static TMP_FontAsset FontZh(Ink.Face f) => Resources.Load<TMP_FontAsset>(f switch { Ink.Face.Serif => "Fonts/Serif SDF", Ink.Face.Brush => "Fonts/Brush SDF", Ink.Face.Graffiti => "Fonts/GraffitiZH SDF", _ => "Fonts/Corp SDF" });
        static TMP_FontAsset FontEn(Ink.Face f) => Resources.Load<TMP_FontAsset>(f switch { Ink.Face.Serif or Ink.Face.Brush => "Fonts/Serif SDF", Ink.Face.Graffiti => "Fonts/MarkerEN SDF", _ => "Fonts/Corp SDF" });
        /// <summary>字面朝本地 −z（从前面看是正的）；ch = 字高（米）</summary>
        static TextMeshPro Tx(Transform p, string s, TMP_FontAsset f, float ch, Vector3 pos, Color c, int q)
        {
            var go = new GameObject("Text"); go.transform.SetParent(p, false); go.transform.localPosition = pos; go.transform.localScale = Vector3.one * 0.01f;
            var t = go.AddComponent<TextMeshPro>(); if (f) t.font = f;
            t.alignment = TextAlignmentOptions.Center; t.enableWordWrapping = false; t.fontSize = ch * 1250; t.color = c; t.text = s;
            t.fontMaterial.renderQueue = q;   // 排在雾（3005）和光柱（3006）之后画，不被远处的雾盖住
            t.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }
        /// <summary>一行字：暗字常驻（没通电 / 没照亮时也认得出）+ 亮字叠在前面 0.6mm。main = 逐字亮的那一行，否则整行跟最后一个字一起亮</summary>
        TextMeshPro Line(Transform p, string s, Ink.Face face, bool zh, float ch, Vector3 pos, Color off, Color on, bool main, float maxW, float maxH = 9, Color glow = default, float lineSp = 0)
        {
            var f = zh ? FontZh(face) : FontEn(face);
            var a = Tx(p, s, f, ch, pos, off, 3010); if (lineSp != 0) a.lineSpacing = lineSp;
            NeonKit.Fit(a, maxW, maxH);
            var b = Tx(p, s, f, a.fontSize / 1250f, pos + new Vector3(0, 0, -0.0006f), on, 3011); b.lineSpacing = a.lineSpacing;
            if (glow.a > 0)
            {
                var fm = b.fontMaterial;
                if (fm.HasProperty("_GlowColor")) { fm.EnableKeyword("GLOW_ON"); fm.SetColor("_GlowColor", glow); fm.SetFloat("_GlowOuter", 0.45f); fm.SetFloat("_GlowPower", 0.6f); fm.SetFloat("_GlowOffset", 0.05f); }
            }
            b.maxVisibleCharacters = 0;
            if (main) { mainOn.Add(b); vis.Clear(); vis.Add(0); for (int i = 0; i < s.Length; i++) if (!char.IsWhiteSpace(s[i])) vis.Add(i + 1); }
            else subOn.Add(b);
            return b;
        }
        string zh, en;
        /// <summary>两行关名：当前语言在上、大；另一种在下、小。c = 两行整体中心</summary>
        void Names(Transform p, Ink.Face face, Vector3 c, float chBig, float chSmall, float gap, Color off, Color on, float maxW, Color glow = default)
        {
            bool en0 = Loc.En; string big = en0 ? en : zh, small = en0 ? zh : en;
            float cb = en0 ? chBig * 0.72f : chBig, cs = en0 ? chSmall * 1.15f : chSmall;   // 英文同字号看起来大：主行收一点；中文做副行时放一点
            float total = cb + gap + cs;
            Line(p, big, face, !en0, cb, c + Vector3.up * (total * 0.5f - cb * 0.5f), off, on, true, maxW, cb * 1.6f, glow);
            Line(p, small, face, en0, cs, c + Vector3.up * (-total * 0.5f + cs * 0.5f), off, on, false, maxW, cs * 1.8f);
        }

        // ───── 建 ─────
        /// <summary>pickWall(需要的宽, 牌子高) → 正前方挂牌子的那栋楼（招牌楼优先）</summary>
        public static PlaceSign Build(CityLayout city, CityBuilder builder, GameView view, Vector3 head, Func<float, float, Building> pickWall)
        {
            if (city == null || city.zones.Count == 0 || !VrLevels.On) return null;
            var d = VrLevels.Cur; var z = city.zones[0];
            C = z.Center; R = VrLevels.Right; F = VrLevels.Front; Head = head; Q = Quaternion.LookRotation(F, Vector3.up);
            BoardCone(city);
            var go = new GameObject("PlaceSign_" + d.id); var s = go.AddComponent<PlaceSign>();
            s.zh = d.name; s.en = Loc.EnOf(d.name);
            bool ok = false;
            try
            {
                // 12-18 保留建筑地标本体及“该有站名的地方”（3-3 霓湾东站正门主檐立体站名），继续杜绝其余无谓违和地名牌
                ok = d.id switch
                {
                    "1-1" => s.Clock(z, builder, view),
                    "1-3" => s.Arch(city, builder, view, false),
                    "3-2" => s.Station(builder, view),
                    "3-3" => s.Letters3D(city, builder, view),
                    "5-1" => s.Arch(city, builder, view, true),
                    _ => false,
                };
            }
            catch (Exception e) { Debug.LogException(e); ok = false; }
            if (!ok) { Debug.Log($"[怪兽][VR] 关名牌/地标 {d.id}：未建"); Destroy(go); return null; }
            s.TubeK(0); s.Lit(0);
            Debug.Log($"[怪兽][VR] 场景地标 {d.id}：玩家视角 ({Vector3.Dot(go.transform.position - C, R):F2}, {Vector3.Dot(go.transform.position - C, F):F2}, {go.transform.position.y - C.y:F2})");
            return s;
        }
        void OnDestroy() { foreach (var (m, _, _) in pow) if (m) Destroy(m); }

        // ════════ 1-1 钟楼广场（12-18 精细升级：三阶石台基 + 四角复古路灯 + 砖石隅石壁柱 + 拱券暖窗 + 精雕浮雕钟盘 + 拱门实体铜钟 + 铜绿棱脊尖顶老虎窗与风向标）════════
        bool Clock(Zone z, CityBuilder builder, GameView view)
        {
            if (z.signBlock.x < 0) return false;
            float k = CityConst.Cell * VrLevels.K;
            var c = z.Point((3 * z.signBlock.x + 2) * k, (3 * z.signBlock.y + 2) * k, 0);
            var d = c - Head; d.y = 0;
            var n = Mathf.Abs(Vector3.Dot(d, R)) > Mathf.Abs(Vector3.Dot(d, F)) ? R * Mathf.Sign(Vector3.Dot(d, R)) : F * Mathf.Sign(Vector3.Dot(d, F));
            transform.SetPositionAndRotation(c, Quaternion.LookRotation(n, Vector3.up));
            var t = transform;
            var lo = Group(t, "ClockLower"); var up = Group(t, "ClockUpper");
            Material stone = M("#a89d8b"), stoneL = M("#bfb5a2"), stoneD = M("#6c6257"), brick = M("#844133"), brickD = M("#632f24");
            Material copper = M("#478772"), copperD = M("#306152"), bronze = M("#765a34"), gold = M("#b69249"), dark = M("#252028");
            var win = Pow("#241b24", "#ffd27a", 1.35f); var dial = Pow("#3b342e", "#fff2cc", 1.45f); var lamp = Pow("#2b2318", "#ffdc8a", 1.75f);

            // 1) 三阶广场石台基 + 粗面石砌基座 + 四面拱形大门洞 + 四角欧式复古街灯
            Bx(lo, new Vector3(0, 0.005f, 0), new Vector3(0.35f, 0.01f, 0.35f), stoneD);
            Bx(lo, new Vector3(0, 0.015f, 0), new Vector3(0.305f, 0.01f, 0.305f), stone);
            Bx(lo, new Vector3(0, 0.024f, 0), new Vector3(0.268f, 0.008f, 0.268f), stoneD);
            Bx(lo, new Vector3(0, 0.094f, 0), new Vector3(0.238f, 0.132f, 0.238f), stone);
            // 基座水平石砌线脚与转角粗石护柱
            foreach (float hy in new[] { 0.055f, 0.095f, 0.132f }) Bx(lo, new Vector3(0, hy, 0), new Vector3(0.244f, 0.006f, 0.244f), stoneD);
            foreach (float sx in new[] { -0.114f, 0.114f }) foreach (float sz in new[] { -0.114f, 0.114f })
            {
                Bx(lo, new Vector3(sx, 0.094f, sz), new Vector3(0.026f, 0.134f, 0.026f), stoneL);
                // 广场台基四角复古铁艺宫灯
                float lx = sx * 1.42f, lz = sz * 1.42f;
                Bx(lo, new Vector3(lx, 0.018f, lz), new Vector3(0.018f, 0.016f, 0.018f), stoneD);
                Cy(lo, new Vector3(lx, 0.026f, lz), 0.005f, 0.068f, dark, default, 8);
                Bx(lo, new Vector3(lx, 0.102f, lz), new Vector3(0.014f, 0.018f, 0.014f), lamp);
                var cap = Part(lo, "LampCap", CityMeshes.Pyramid(), dark); cap.localPosition = new Vector3(lx, 0.111f, lz); cap.localScale = new Vector3(0.019f, 0.012f, 0.019f);
            }
            // 基座四面拱形门廊 + 飞檐底座
            for (int f = 0; f < 4; f++)
            {
                var fg = Group(lo, "BaseArch" + f); fg.localRotation = Quaternion.Euler(0, f * 90, 0);
                Bx(fg, new Vector3(0, 0.072f, -0.120f), new Vector3(0.068f, 0.088f, 0.006f), dark);
                Bx(fg, new Vector3(0, 0.118f, -0.123f), new Vector3(0.084f, 0.012f, 0.010f), stoneL);
                Bx(fg, new Vector3(0, 0.128f, -0.124f), new Vector3(0.018f, 0.018f, 0.012f), stoneL);   // 拱心石
                foreach (float sx in new[] { -0.040f, 0.040f }) Bx(fg, new Vector3(sx, 0.072f, -0.122f), new Vector3(0.012f, 0.092f, 0.009f), stoneL);
            }
            Bx(lo, new Vector3(0, 0.165f, 0), new Vector3(0.264f, 0.012f, 0.264f), stoneD);
            Bx(lo, new Vector3(0, 0.176f, 0), new Vector3(0.248f, 0.010f, 0.248f), stoneL);

            // 2) 红砖塔身 + 四角凹凸隅石壁柱（Quoins）+ 拱券双层暖光窗 + 齿饰腰线檐口
            Bx(lo, new Vector3(0, 0.356f, 0), new Vector3(0.162f, 0.350f, 0.162f), brick);
            Bx(lo, new Vector3(0, 0.356f, 0), new Vector3(0.166f, 0.012f, 0.166f), brickD);
            // 隅石交错堆叠（比单根长条有真实石造结构感）
            for (int qi = 0; qi < 10; qi++)
            {
                float qy = 0.198f + qi * 0.034f;
                float qw = qi % 2 == 0 ? 0.032f : 0.024f;
                foreach (float sx in new[] { -0.074f, 0.074f }) foreach (float sz in new[] { -0.074f, 0.074f })
                    Bx(lo, new Vector3(sx, qy, sz), new Vector3(qw, 0.026f, qw), qi % 2 == 0 ? stoneL : stone);
            }
            for (int f = 0; f < 4; f++)
            {
                var fg = Group(lo, "Face" + f); fg.localRotation = Quaternion.Euler(0, f * 90, 0);
                foreach (float x in new[] { -0.032f, 0.032f })
                {
                    Bx(fg, new Vector3(x, 0.430f, -0.082f), new Vector3(0.018f, 0.088f, 0.004f), win);
                    Bx(fg, new Vector3(x, 0.478f, -0.084f), new Vector3(0.026f, 0.010f, 0.007f), stoneL);   // 窗楣
                    Bx(fg, new Vector3(x, 0.383f, -0.084f), new Vector3(0.024f, 0.007f, 0.007f), stoneD);   // 窗台
                    Bx(fg, new Vector3(x, 0.285f, -0.082f), new Vector3(0.018f, 0.076f, 0.004f), win);
                    Bx(fg, new Vector3(x, 0.326f, -0.084f), new Vector3(0.026f, 0.009f, 0.007f), stoneL);
                    Bx(fg, new Vector3(x, 0.244f, -0.084f), new Vector3(0.024f, 0.007f, 0.007f), stoneD);
                }
                // 塔身腰线饰条
                Bx(fg, new Vector3(0, 0.356f, -0.083f), new Vector3(0.118f, 0.008f, 0.006f), stoneL);
            }
            // 钟层下方出挑挑檐 + 一圈齿饰托块（Dentils）
            Bx(lo, new Vector3(0, 0.538f, 0), new Vector3(0.186f, 0.012f, 0.186f), stoneD);
            Bx(lo, new Vector3(0, 0.550f, 0), new Vector3(0.200f, 0.012f, 0.200f), stoneL);
            for (int f = 0; f < 4; f++)
            {
                var fg = Group(lo, "Dentil" + f); fg.localRotation = Quaternion.Euler(0, f * 90, 0);
                for (int di = -3; di <= 3; di++) Bx(fg, new Vector3(di * 0.024f, 0.526f, -0.088f), new Vector3(0.010f, 0.014f, 0.012f), stoneD);
            }

            // 3) 钟层：石砌方座 + 四角装饰柱 + 四面精致古铜大钟盘（双圈框 + 12 道刻度 + 棱形指针 + 中心铜帽）
            Bx(up, new Vector3(0, 0.635f, 0), new Vector3(0.172f, 0.162f, 0.172f), stone);
            foreach (float sx in new[] { -0.082f, 0.082f }) foreach (float sz in new[] { -0.082f, 0.082f })
                Bx(up, new Vector3(sx, 0.635f, sz), new Vector3(0.022f, 0.166f, 0.022f), stoneL);
            for (int f = 0; f < 4; f++)
            {
                var fg = Group(up, "Dial" + f); fg.localRotation = Quaternion.Euler(0, f * 90, 0);
                // 12-18 严格拉开表盘每一层的 Z 间距（≥2.5mm），杜绝圆盘共面 Z-fighting 放射穿模
                var o = new Vector3(0, 0.635f, -0.086f);
                Disc(fg, o, 0.146f, 0.005f, bronze, 24);
                Disc(fg, o + new Vector3(0, 0, -0.0055f), 0.134f, 0.0022f, gold, 24);
                Disc(fg, o + new Vector3(0, 0, -0.0082f), 0.122f, 0.0022f, dial, 24);
                Disc(fg, o + new Vector3(0, 0, -0.0110f), 0.076f, 0.0014f, M("#e6d8b3"), 20);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * 30 * Mathf.Deg2Rad; var p = o + new Vector3(Mathf.Sin(a) * 0.050f, Mathf.Cos(a) * 0.050f, -0.0138f);
                    Bx(fg, p, new Vector3(i % 3 == 0 ? 0.006f : 0.0032f, i % 3 == 0 ? 0.015f : 0.009f, 0.0016f), dark, -i * 30);
                }
                Bx(fg, o + new Vector3(-0.0024f, 0.017f, -0.0162f), new Vector3(0.0065f, 0.036f, 0.0018f), dark, 7.5f);   // 时针
                Bx(fg, o + new Vector3(-0.025f, 0, -0.0188f), new Vector3(0.0045f, 0.050f, 0.0018f), dark, 90);          // 分针
                Disc(fg, o + new Vector3(0, 0, -0.0205f), 0.012f, 0.0030f, gold, 10);
            }
            Bx(up, new Vector3(0, 0.722f, 0), new Vector3(0.204f, 0.014f, 0.204f), stoneD);
            Bx(up, new Vector3(0, 0.734f, 0), new Vector3(0.194f, 0.010f, 0.194f), stoneL);

            // 4) 开敞拱门钟亭 + 实体分层铸铜大钟 + 暖光内照
            foreach (float sx in new[] { -0.072f, 0.072f }) foreach (float sz in new[] { -0.072f, 0.072f })
            {
                Bx(up, new Vector3(sx, 0.788f, sz), new Vector3(0.028f, 0.098f, 0.028f), stone);
                Bx(up, new Vector3(sx, 0.834f, sz), new Vector3(0.034f, 0.010f, 0.034f), stoneL);
            }
            // 四面拱门顶梁 + 暖光吊灯映出铜钟剪影
            for (int f = 0; f < 4; f++)
            {
                var fg = Group(up, "Belfry" + f); fg.localRotation = Quaternion.Euler(0, f * 90, 0);
                Bx(fg, new Vector3(0, 0.830f, -0.072f), new Vector3(0.122f, 0.014f, 0.018f), stoneL);
                Bx(fg, new Vector3(0, 0.746f, -0.074f), new Vector3(0.122f, 0.016f, 0.010f), stoneD);   // 钟室护栏石条
            }
            // 实体铸铜大钟（钟梁 + 钟纽 + 钟身 + 钟裙 + 钟锤）
            Bx(up, new Vector3(0, 0.822f, 0), new Vector3(0.12f, 0.009f, 0.012f), dark);
            Cy(up, new Vector3(0, 0.752f, 0), 0.074f, 0.016f, bronze, default, 16, 0.84f);
            Cy(up, new Vector3(0, 0.768f, 0), 0.062f, 0.044f, bronze, default, 16, 0.52f);
            var clapper = Part(up, "Clapper", CityMeshes.Sphere(8, 6), gold); clapper.localPosition = new Vector3(0, 0.748f, 0); clapper.localScale = Vector3.one * 0.016f;
            Bx(up, new Vector3(0, 0.844f, 0), new Vector3(0.208f, 0.012f, 0.208f), stoneD);

            // 5) 铜绿四坡棱脊尖顶 + 四面老虎窗 + 避雷针与风向标
            var roof = Part(up, "Roof", CityMeshes.Pyramid(), copper); roof.localPosition = new Vector3(0, 0.850f, 0); roof.localScale = new Vector3(0.206f, 0.165f, 0.206f);
            // 四面老虎窗（欧式阁楼小窗）
            for (int f = 0; f < 4; f++)
            {
                var fg = Group(up, "Dormer" + f); fg.localRotation = Quaternion.Euler(0, f * 90, 0);
                Bx(fg, new Vector3(0, 0.888f, -0.074f), new Vector3(0.032f, 0.036f, 0.024f), copperD);
                Bx(fg, new Vector3(0, 0.886f, -0.087f), new Vector3(0.018f, 0.022f, 0.003f), win);
                var dcap = Part(fg, "DormerCap", CityMeshes.Pyramid(), copperD); dcap.localPosition = new Vector3(0, 0.906f, -0.074f); dcap.localScale = new Vector3(0.038f, 0.022f, 0.030f);
            }
            Cy(up, new Vector3(0, 1.005f, 0), 0.007f, 0.075f, gold, default, 8);
            var ball = Part(up, "Ball", CityMeshes.Sphere(8, 6), gold); ball.localPosition = new Vector3(0, 1.022f, 0); ball.localScale = Vector3.one * 0.018f;
            Bx(up, new Vector3(0.014f, 1.058f, 0), new Vector3(0.044f, 0.005f, 0.003f), gold);       // 铜风向标箭杆
            Bx(up, new Vector3(-0.010f, 1.058f, 0), new Vector3(0.012f, 0.014f, 0.003f), gold);      // 风向标尾翼

            // 12-18 取消刻意挂载在钟楼正面的大字铜牌，四面保持完整欧式红砖拱窗与精雕钟盘
            // 性能守门：将钟楼上下两段 200+ 精雕小零件按材质原地合批为 ~10 个 Mesh，大幅降低 1-1 SetPass
            CombineByMaterial(lo);
            CombineByMaterial(up);
            // 12-18 同步美化 1-1 正中状态牌下方的光秃灰水泥广场 (4,6)（欧式石砖拼花 + 四角绿篱花坛 + 中央小石钵喷泉 + 复古木铁长椅，避开立牌两柱）
            BuildClockCenterPlaza(t, stone, stoneL, stoneD, M("#366b3c"), M("#5c422c"), M("#3b88a8"));
            Breakable(view, builder, c.y, (lo, 6, new Color(0.55f, 0.42f, 0.36f), 0.9f), (up, 4, new Color(0.6f, 0.57f, 0.5f), 0.7f));
            return true;
        }

        static void BuildClockCenterPlaza(Transform parent, Material stone, Material stoneL, Material stoneD, Material hedge, Material wood, Material water)
        {
            var pz = Group(parent, "ClockCenterPlaza");
            pz.SetPositionAndRotation(W(0, 1.20f, 0), Q);
            // 石砖拼花台座 + 十字浅色步道
            Bx(pz, new Vector3(0, 0.0025f, 0), new Vector3(0.35f, 0.005f, 0.35f), stoneD);
            Bx(pz, new Vector3(0, 0.0055f, 0), new Vector3(0.32f, 0.003f, 0.072f), stoneL);
            Bx(pz, new Vector3(0, 0.0055f, 0), new Vector3(0.072f, 0.003f, 0.32f), stoneL);
            // 中央小石钵喷泉（避开左右立牌铁柱）
            Cy(pz, new Vector3(0, 0.005f, 0), 0.082f, 0.014f, stone, default, 12);
            Cy(pz, new Vector3(0, 0.017f, 0), 0.068f, 0.003f, water, default, 12);
            Cy(pz, new Vector3(0, 0.018f, 0), 0.016f, 0.026f, stoneL, default, 8);
            Cy(pz, new Vector3(0, 0.042f, 0), 0.036f, 0.007f, stone, default, 10, 0.65f);
            // 四块角落规整绿篱花坛 + 木长椅（避开 x = ±0.095, z = 0 附近的立牌铁柱）
            foreach (float sx in new[] { -0.115f, 0.115f })
                foreach (float sz in new[] { -0.115f, 0.115f })
                {
                    Bx(pz, new Vector3(sx, 0.009f, sz), new Vector3(0.090f, 0.010f, 0.090f), stone);
                    Bx(pz, new Vector3(sx, 0.019f, sz), new Vector3(0.072f, 0.014f, 0.072f), hedge);
                }
            foreach (float sz in new[] { -0.065f, 0.065f })
                Bx(pz, new Vector3(0, 0.012f, sz), new Vector3(0.042f, 0.007f, 0.011f), wood);
            CombineByMaterial(pz);
        }

        static void CombineByMaterial(Transform root)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var kill = new List<GameObject>();
            var inv = root.worldToLocalMatrix;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.sharedMesh || mf.GetComponent<TextMeshPro>()) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (!mr || !mr.sharedMaterial) continue;
                if (!groups.TryGetValue(mr.sharedMaterial, out var list)) groups[mr.sharedMaterial] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = inv * mf.transform.localToWorldMatrix });
                kill.Add(mf.gameObject);
            }
            foreach (var kv in groups)
            {
                if (kv.Value.Count <= 1) continue;
                var mesh = new Mesh { name = root.name + "_merged" };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject("Merged_" + kv.Key.name); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (var kv in groups)
            {
                if (kv.Value.Count <= 1) continue;
                foreach (var g in kill)
                {
                    if (!g) continue;
                    var mr = g.GetComponent<MeshRenderer>();
                    if (mr && mr.sharedMaterial == kv.Key) Object.DestroyImmediate(g);
                }
            }
        }

        // ════════ 1-2 海湾大道：横跨正前方大道的路名龙门架（两根立柱 + 桁架横梁 + 绿底白字反光牌 + 三盏照牌灯）════════
        bool Gantry(CityBuilder builder, GameView view)
        {
            const float y0 = 0.72f, span = 0.405f;
            transform.SetPositionAndRotation(W(0, y0, 0), Q); var t = Group(transform, "Gantry");
            Material steel = M("#8b9098"), conc = M("#7d7b78"), dark = M("#2b2e33"), white = M("#e8ecef");
            var lamp = Pow("#22262c", "#eaf4ff", 1.5f);
            foreach (var x in new[] { -span, span })
            {
                Bx(t, new Vector3(x, 0.004f, 0), new Vector3(0.024f, 0.008f, 0.024f), conc);
                Cy(t, new Vector3(x, 0.008f, 0), 0.012f, 0.205f, steel);
                Bx(t, new Vector3(x, 0.2135f, 0), new Vector3(0.016f, 0.004f, 0.026f), steel);
            }
            // 桁架：前后两片，每片上下弦 + 斜腹杆
            foreach (var zz in new[] { -0.009f, 0.009f })
            {
                Bx(t, new Vector3(0, 0.172f, zz), new Vector3(span * 2, 0.005f, 0.005f), steel);
                Bx(t, new Vector3(0, 0.2f, zz), new Vector3(span * 2, 0.005f, 0.005f), steel);
                int nseg = 12; float sw = span * 2 / nseg;
                for (int i = 0; i < nseg; i++)
                {
                    float xa = -span + sw * i, ang = Mathf.Atan2(0.028f, sw) * Mathf.Rad2Deg, len = Mathf.Sqrt(sw * sw + 0.028f * 0.028f);
                    Bx(t, new Vector3(xa + sw * 0.5f, 0.186f, zz), new Vector3(0.003f, len, 0.003f), steel, (i % 2 == 0 ? 1 : -1) * (90 - ang));
                }
            }
            // 牌子：白边绿底，挂在桁架正面
            Bx(t, new Vector3(0, 0.158f, -0.0135f), new Vector3(0.31f, 0.092f, 0.004f), white);
            Bx(t, new Vector3(0, 0.158f, -0.016f), new Vector3(0.3f, 0.082f, 0.002f), M("#1d6a3e"));
            Names(t, Ink.Face.Corp, new Vector3(-0.012f, 0.158f, -0.0172f), 0.034f, 0.012f, 0.007f, new Color(0.5f, 0.56f, 0.53f), Color.white, 0.2f);
            Arrow(t, new Vector3(0.122f, 0.128f, -0.0172f), 0, white);
            Arrow(t, new Vector3(-0.118f, 0.158f, -0.0172f), 90, white, 0.75f);
            foreach (var x in new[] { -0.09f, 0f, 0.09f })
            {
                Bx(t, new Vector3(x, 0.203f, -0.017f), new Vector3(0.003f, 0.003f, 0.014f), dark);
                Bx(t, new Vector3(x, 0.203f, -0.027f), new Vector3(0.024f, 0.006f, 0.009f), dark);
                Bx(t, new Vector3(x, 0.1995f, -0.027f), new Vector3(0.02f, 0.0015f, 0.007f), lamp);
            }
            Breakable(view, builder, C.y, (t, 4, new Color(0.55f, 0.58f, 0.6f), 0.3f));
            return true;
        }
        /// <summary>白色箭头（杆 + 三角头），b = 杆底，rot = 从正面看逆时针转几度（0 = 朝上，90 = 朝左，−90 = 朝右）</summary>
        static void Arrow(Transform p, Vector3 b, float rot, Material m, float s = 1)
        {
            var g = Group(p, "Arrow"); g.localPosition = b; g.localRotation = Quaternion.Euler(0, 0, rot); g.localScale = Vector3.one * s;
            Bx(g, new Vector3(0, 0.014f, 0), new Vector3(0.008f, 0.028f, 0.0012f), m);
            var hd = Part(g, "Head", CityMeshes.Wedge(), m); hd.localPosition = new Vector3(0, 0.026f, 0); hd.localScale = new Vector3(0.026f, 0.022f, 0.0012f);
        }

        // ════════ 1-3 南门夜市（红柱牌坊、霓虹金字匾、四盏红灯笼、柱上一串小灯箱招牌）/ 5-1 西门老街（石鼓木柱牌坊、黑底金字毛笔匾）════════
        // ════════ 1-3 南门夜市（12-18 精致重做：四柱三间重檐斗拱主牌坊 + 沿街多座中式街口门楼彩坊）/ 5-1 西门老街（古朴石鼓四柱大牌坊）════════
        void BuildChineseGate(Transform t, bool old, bool grand)
        {
            Material red = M(old ? "#6e2420" : "#a82a26"), redD = M(old ? "#4d1a17" : "#781e1c"), stone = M("#8e8678"), stoneL = M("#aba395"), gold = M("#d29e34"), dark = M("#261a16"), teal = M("#2a5a52");
            var tile = M(old ? "#3b4844" : "#343b52"); var tileD = M(old ? "#242a38" : "#222636");
            var lan = Pow("#3a1210", "#ff5e32", 1.75f);
            float mainPx = grand ? 0.098f : 0.088f;
            float sidePx = grand ? 0.168f : 0f;

            // 1) 四柱（主门双柱 + 左右次间双柱）+ 石阶须弥座 + 前后抱鼓石 + 金漆柱箍
            float[] cols = grand ? new[] { -sidePx, -mainPx, mainPx, sidePx } : new[] { -mainPx, mainPx };
            foreach (float x in cols)
            {
                bool isMain = Mathf.Abs(x) <= mainPx + 0.005f;
                float hCol = isMain ? (grand ? 0.235f : 0.195f) : 0.175f;
                float rCol = isMain ? 0.014f : 0.011f;
                // 青石台座 + 前后抱鼓石
                Bx(t, new Vector3(x, 0.008f, 0), new Vector3(0.032f, 0.016f, 0.036f), stone);
                Bx(t, new Vector3(x, 0.020f, 0), new Vector3(0.024f, 0.014f, 0.030f), stoneL);
                foreach (float dz in new[] { -0.018f, 0.018f })
                    Cy(t, new Vector3(x, 0.020f, dz), 0.014f, 0.008f, stoneL, Quaternion.Euler(90, 0, 0), 10);
                // 朱漆圆柱 + 底座金箍 + 顶部柱头斗拱底座
                Cy(t, new Vector3(x, 0.018f, 0), rCol, hCol, red, default, 10);
                Cy(t, new Vector3(x, 0.028f, 0), rCol * 1.24f, 0.006f, gold, default, 10);
                Cy(t, new Vector3(x, 0.018f + hCol - 0.006f, 0), rCol * 1.28f, 0.007f, gold, default, 10);
            }

            // 2) 中央主门额枋、雕花雀替斜撑、双排斗拱托架与暗漆描金云纹主匾
            float hLo = grand ? 0.158f : 0.142f, hHi = grand ? 0.232f : 0.200f;
            float spanM = mainPx * 2f + 0.028f;
            Bx(t, new Vector3(0, hLo, 0), new Vector3(spanM, 0.013f, 0.016f), red);
            Bx(t, new Vector3(0, hLo + 0.009f, 0), new Vector3(spanM - 0.01f, 0.006f, 0.019f), teal);   // 彩画垫板
            Bx(t, new Vector3(0, hHi, 0), new Vector3(spanM + 0.02f, 0.013f, 0.018f), redD);
            // 雕花雀替（柱梁交角处的金色雕花托角）
            foreach (float sx in new[] { -1f, 1f })
            {
                Bx(t, new Vector3(sx * (mainPx - 0.018f), hLo - 0.014f, 0), new Vector3(0.024f, 0.014f, 0.009f), gold);
                Bx(t, new Vector3(sx * (mainPx - 0.028f), hLo - 0.009f, 0), new Vector3(0.016f, 0.008f, 0.007f), redD);
            }
            // 一排精致斗拱托木（承托主飞檐）
            int nDougong = grand ? 7 : 5;
            for (int i = 0; i < nDougong; i++)
            {
                float dx = Mathf.Lerp(-mainPx - 0.004f, mainPx + 0.004f, i / (float)(nDougong - 1));
                Bx(t, new Vector3(dx, hHi + 0.011f, 0), new Vector3(0.010f, 0.009f, 0.028f), gold);
                Bx(t, new Vector3(dx, hHi + 0.017f, 0), new Vector3(0.014f, 0.006f, 0.036f), redD);
            }
            // 主匾（仰角 20° 描金装饰纹木匾 + 12-19 补齐烫金楷书题匾文字，杜绝 5-1 西门老街牌坊空白黑框）
            var plq = Group(t, "Plaque"); plq.localPosition = new Vector3(0, (hLo + hHi) * 0.5f, -0.012f); plq.localRotation = Quaternion.Euler(20, 0, 0);
            float pw = grand ? 0.148f : 0.128f, ph = grand ? 0.052f : 0.044f;
            Bx(plq, new Vector3(0, 0, 0.003f), new Vector3(pw, ph, 0.005f), gold);
            Bx(plq, new Vector3(0, 0, 0.0005f), new Vector3(pw - 0.012f, ph - 0.011f, 0.003f), M(old ? "#221612" : "#2a1412"));
            Bx(plq, new Vector3(0, 0, -0.0014f), new Vector3(pw - 0.034f, ph - 0.026f, 0.0015f), gold);
            Bx(plq, new Vector3(0, 0, -0.0022f), new Vector3(pw - 0.044f, ph - 0.033f, 0.0015f), M(old ? "#221612" : "#2a1412"));
            string plaqueText = old ? (Loc.En ? "OLD WEST ST" : "西门老街") : (grand ? (Loc.En ? "SOUTH MARKET" : "南门夜市") : (Loc.En ? "NEON LANE" : "霓虹坊"));
            var pTx = Tx(plq, plaqueText, Loc.En ? FontEn(Ink.Face.Corp) : FontZh(Ink.Face.Brush), grand ? 0.022f : 0.018f, new Vector3(0, 0, -0.0042f), new Color(1.0f, 0.86f, 0.42f), 3015);
            NeonKit.Fit(pTx, pw - 0.050f, ph - 0.030f);
            if (pTx && pTx.fontMaterial && pTx.fontMaterial.HasProperty("_GlowColor"))
            {
                pTx.fontMaterial.EnableKeyword("GLOW_ON");
                pTx.fontMaterial.SetColor("_GlowColor", old ? new Color(1f, 0.72f, 0.25f, 0.65f) : new Color(1f, 0.55f, 0.2f, 0.85f));
                pTx.fontMaterial.SetFloat("_GlowOuter", 0.35f);
                pTx.fontMaterial.SetFloat("_GlowPower", 0.5f);
            }

            // 3) 中央重檐歇山飞翘主屋顶（双层屋檐 + 细密瓦垄 + 正脊宝瓶 + 翘角吻兽）
            void BuildEave(float cx, float baseY, float wRoof, float dRoof, float hRoof)
            {
                var rf = Part(t, "Roof", CityMeshes.Wedge(), tile);
                rf.localRotation = Quaternion.Euler(0, 90, 0);
                rf.localPosition = new Vector3(cx, baseY, 0.002f);
                rf.localScale = new Vector3(dRoof, hRoof, wRoof);
                float slope = Mathf.Atan2(hRoof, dRoof * 0.5f) * Mathf.Rad2Deg;
                float sl = Mathf.Sqrt(hRoof * hRoof + (dRoof * 0.5f) * (dRoof * 0.5f));
                int ribs = Mathf.Max(5, Mathf.RoundToInt(wRoof / 0.019f));
                for (int i = 0; i < ribs; i++)
                {
                    float rx = cx + Mathf.Lerp(-wRoof * 0.46f, wRoof * 0.46f, i / (float)(ribs - 1));
                    foreach (var sd in new[] { -1, 1 })
                        Bx(t, new Vector3(rx, baseY + hRoof * 0.5f, 0.002f + sd * dRoof * 0.25f), new Vector3(0.0035f, sl, 0.003f), tileD, 0, 0, sd * (90 - slope));
                }
                Bx(t, new Vector3(cx, baseY + hRoof, 0.002f), new Vector3(wRoof - 0.008f, 0.006f, 0.008f), gold);
                // 飞檐翘角与吻兽
                foreach (float sd in new[] { -1f, 1f })
                {
                    Bx(t, new Vector3(cx + sd * (wRoof * 0.5f + 0.006f), baseY + 0.008f, 0.002f), new Vector3(0.018f, 0.006f, dRoof * 0.92f), tileD, 0, 0, sd * 24f);
                    Bx(t, new Vector3(cx + sd * (wRoof * 0.49f), baseY + hRoof + 0.008f, 0.002f), new Vector3(0.008f, 0.016f, 0.008f), gold, sd * 18f);
                }
            }
            // 主顶（大主楼下檐 + 上层重檐 + 正脊金色宝瓶）
            BuildEave(0, hHi + 0.020f, spanM + 0.056f, 0.058f, 0.028f);
            if (grand)
            {
                Bx(t, new Vector3(0, hHi + 0.048f, 0.002f), new Vector3(spanM * 0.68f, 0.022f, 0.022f), red);
                Bx(t, new Vector3(0, hHi + 0.048f, -0.010f), new Vector3(spanM * 0.56f, 0.014f, 0.004f), teal);
                BuildEave(0, hHi + 0.058f, spanM * 0.86f, 0.046f, 0.024f);
                Cy(t, new Vector3(0, hHi + 0.084f, 0.002f), 0.007f, 0.018f, gold, default, 8);   // 正脊宝瓶
            }

            // 4) 四柱三间左右翼门（次间梁枋 + 镂空花格 + 翼檐屋顶 + 翼门红灯笼）
            if (grand)
            {
                foreach (float sd in new[] { -1f, 1f })
                {
                    float cx = sd * (mainPx + sidePx) * 0.5f, wWing = sidePx - mainPx;
                    Bx(t, new Vector3(cx, 0.132f, 0), new Vector3(wWing, 0.010f, 0.013f), red);
                    Bx(t, new Vector3(cx, 0.178f, 0), new Vector3(wWing + 0.01f, 0.010f, 0.014f), redD);
                    Bx(t, new Vector3(cx, 0.155f, 0), new Vector3(wWing * 0.72f, 0.028f, 0.005f), teal);
                    Bx(t, new Vector3(cx, 0.155f, -0.003f), new Vector3(wWing * 0.58f, 0.018f, 0.002f), gold);
                    BuildEave(cx + sd * 0.008f, 0.184f, wWing + 0.046f, 0.044f, 0.022f);
                    // 翼门吊灯笼
                    Bx(t, new Vector3(cx, 0.120f, -0.002f), new Vector3(0.0014f, 0.014f, 0.0014f), dark);
                    var lb = Part(t, "LanternW", CityMeshes.Sphere(8, 6), lan); lb.localPosition = new Vector3(cx, 0.098f, -0.002f); lb.localScale = new Vector3(0.018f, 0.022f, 0.018f);
                    Bx(t, new Vector3(cx, 0.109f, -0.002f), new Vector3(0.008f, 0.003f, 0.008f), gold);
                    Bx(t, new Vector3(cx, 0.086f, -0.002f), new Vector3(0.008f, 0.003f, 0.008f), gold);
                }
            }

            // 5) 中央主门灯笼串（4 盏带金顶底盖的雕花红灯笼）
            float[] lx = old ? new[] { -0.062f, 0.062f } : new[] { -0.072f, -0.024f, 0.024f, 0.072f };
            foreach (float x in lx)
            {
                Bx(t, new Vector3(x, hLo - 0.012f, -0.002f), new Vector3(0.0014f, 0.015f, 0.0014f), dark);
                Bx(t, new Vector3(x, hLo - 0.019f, -0.002f), new Vector3(0.009f, 0.003f, 0.009f), gold);
                var b = Part(t, "Lantern", CityMeshes.Sphere(8, 6), lan); b.localPosition = new Vector3(x, hLo - 0.032f, -0.002f); b.localScale = new Vector3(0.019f, 0.024f, 0.019f);
                Bx(t, new Vector3(x, hLo - 0.044f, -0.002f), new Vector3(0.009f, 0.003f, 0.009f), gold);
            }
        }

        bool Arch(CityLayout city, CityBuilder builder, GameView view, bool old)
        {
            float xr = -0.3f;
            foreach (var x in new[] { -0.3f, 0.3f }) if (Seen(city, W(x, 0.6f, 0.19f), 0.27f, 0.22f)) { xr = x; break; }
            transform.SetPositionAndRotation(W(xr, 0.6f, 0), Q);
            var mainGate = Group(transform, old ? "Paifang" : "MarketArch");
            BuildChineseGate(mainGate, old, true);
            CombineByMaterial(mainGate);

            var breakList = new List<(Transform t, int hp, Color tint, float solid)>
            {
                (mainGate, 5, old ? new Color(0.45f, 0.22f, 0.2f) : new Color(0.65f, 0.22f, 0.18f), 0.45f)
            };

            // 12-18 1-3 南门夜市增建 2 座沿街中式彩楼街门，形成层叠古韵夜市牌楼群（全部独立可破坏）
            if (!old)
            {
                float otherX = xr < 0 ? 0.3f : -0.3f;
                foreach (var (gx, gy, gName) in new[] { (otherX, 0.6f, "MarketGateEast"), (xr, 1.2f, "MarketGateFar") })
                {
                    var g = Group(transform, gName);
                    g.position = W(gx, gy, 0); g.rotation = Q;
                    BuildChineseGate(g, false, false);
                    CombineByMaterial(g);
                    breakList.Add((g, 4, new Color(0.62f, 0.20f, 0.18f), 0.40f));
                }
            }
            Breakable(view, builder, C.y, breakList.ToArray());
            return true;
        }

        // ════════ 2-1 七号码头：招牌楼朝玩家那面墙上手刷的大字 —— 黄圈黑“7”+ 白漆“七号码头”，墙顶两盏投光灯照着 ════════
        bool Painted(CityBuilder builder, GameView view, Func<float, float, Building> pickWall)
        {
            const float h = 0.16f;
            var b = pickWall(0.44f, h); if (b == null) return false;
            var bv = builder.View(b.id); if (!VrSign.Spot(bv, Head, h, out var p, out var n, out float faceW)) return false;
            float w = Mathf.Min(0.44f, faceW - 0.02f), dd = 0.14f;   // 手刷大字：离得远（约 2m），字要大
            transform.SetPositionAndRotation(p + n * VrSign.Gap, Quaternion.LookRotation(n, Vector3.up)); var t = Group(transform, "Paint");
            float x7 = -w * 0.5f + dd * 0.5f + 0.004f;
            Disc(t, new Vector3(x7, 0, -0.0003f), dd, 0.0012f, Pow("#6b5418", "#f7c53a", 0.85f), 28);   // 被楼顶泛光灯照亮的黄漆
            Tx(t, "7", FontEn(Ink.Face.Corp), 0.105f, new Vector3(x7, -0.002f, -0.0018f), new Color(0.07f, 0.06f, 0.06f), 3010);
            Names(t, Ink.Face.Graffiti, new Vector3(x7 + dd * 0.5f + (w - dd - 0.004f) * 0.5f, 0, -0.0006f), 0.062f, 0.02f, 0.01f, new Color(0.36f, 0.35f, 0.33f), new Color(0.98f, 0.96f, 0.9f), w - dd - 0.02f);
            var dark = M("#2a2d33"); var lamp = Pow("#22262c", "#fff4d6", 1.6f);
            foreach (var x in new[] { -w * 0.28f, w * 0.28f })
            {
                Bx(t, new Vector3(x, h * 0.5f + 0.006f, -0.011f), new Vector3(0.003f, 0.003f, 0.022f), dark);
                Bx(t, new Vector3(x, h * 0.5f + 0.004f, -0.025f), new Vector3(0.022f, 0.012f, 0.01f), dark, 0, 0, -25);
                Bx(t, new Vector3(x, h * 0.5f - 0.0015f, -0.028f), new Vector3(0.018f, 0.0015f, 0.007f), lamp, 0, 0, -25);
            }
            hostGone = HostBuilding(b, p.y + h * 0.5f);
            Breakable(view, builder, C.y, (t, 3, new Color(0.5f, 0.48f, 0.44f), 0.3f));
            return true;
        }

        // ════════ 4-1 红砖厂：招牌楼外墙上一块生锈的铁皮厂名（铆钉、锈迹、白漆宋体字），上面三盏鹅颈灯 ════════
        bool Tin(CityBuilder builder, GameView view, Func<float, float, Building> pickWall)
        {
            const float h = 0.1f;
            var b = pickWall(0.32f, h); if (b == null) return false;
            var bv = builder.View(b.id); if (!VrSign.Spot(bv, Head, h, out var p, out var n, out float faceW)) return false;
            float w = Mathf.Min(0.32f, faceW - 0.02f);
            transform.SetPositionAndRotation(p + n * VrSign.Gap, Quaternion.LookRotation(n, Vector3.up)); var t = Group(transform, "Tin");
            Material rust = M("#7b4a2c"), rustD = M("#56301d"), rim = M("#43281a"), rivet = M("#2f1d14"), dark = M("#2b3a32");
            var lamp = Pow("#262019", "#ffe2a0", 1.6f);
            Bx(t, new Vector3(0, 0, -0.003f), new Vector3(w, h, 0.004f), rust);
            foreach (var (x, y, sx, sy) in new[] { (0f, h * 0.5f - 0.004f, w, 0.008f), (0f, -h * 0.5f + 0.004f, w, 0.008f), (-w * 0.5f + 0.004f, 0f, 0.008f, h), (w * 0.5f - 0.004f, 0f, 0.008f, h) })
                Bx(t, new Vector3(x, y, -0.0055f), new Vector3(sx, sy, 0.002f), rim);
            foreach (var (x, len) in new[] { (-w * 0.31f, 0.05f), (w * 0.12f, 0.034f), (w * 0.38f, 0.06f) })   // 锈水往下淌的印子
                Bx(t, new Vector3(x, -h * 0.5f + 0.01f + len * 0.5f, -0.0052f), new Vector3(0.006f, len, 0.0008f), rustD);
            for (int i = 0; i <= 8; i++)
            {
                float x = -w * 0.5f + 0.012f + (w - 0.024f) * i / 8;
                foreach (var y in new[] { -h * 0.5f + 0.004f, h * 0.5f - 0.004f }) Disc(t, new Vector3(x, y, -0.0065f), 0.004f, 0.0014f, rivet, 6);
            }
            Names(t, Ink.Face.Serif, new Vector3(0, -0.002f, -0.0058f), 0.044f, 0.013f, 0.007f, new Color(0.4f, 0.33f, 0.25f), new Color(0.98f, 0.92f, 0.76f), w - 0.04f);
            foreach (var x in new[] { -w * 0.3f, 0, w * 0.3f })
            {
                Bx(t, new Vector3(x, h * 0.5f + 0.012f, -0.002f), new Vector3(0.003f, 0.024f, 0.003f), dark);
                Bx(t, new Vector3(x, h * 0.5f + 0.0225f, -0.011f), new Vector3(0.003f, 0.003f, 0.018f), dark);
                Cy(t, new Vector3(x, h * 0.5f + 0.008f, -0.02f), 0.02f, 0.012f, dark, default, 10, 0.4f);
                Bx(t, new Vector3(x, h * 0.5f + 0.0085f, -0.02f), new Vector3(0.012f, 0.0012f, 0.012f), lamp);
            }
            hostGone = HostBuilding(b, p.y + h * 0.5f);
            Breakable(view, builder, C.y, (t, 3, new Color(0.48f, 0.3f, 0.2f), 0.3f));
            return true;
        }

        // ════════ 2-2 新港大桥：桥塔朝玩家那面、比眼睛低一点的地方，一块竖排的黑石金字桥名（下面一条英文小牌，底下两盏投光灯往上照）════════
        //   桥塔在开场里才建：VrEntry 先 opening.Begin 再建关名牌。牌子挂成桥塔网格的子物体 —— 桥塔歪倒沉海时跟着一起倒
        bool Pylon()
        {
            var py = GameObject.Find("BridgePylon"); if (!py) return false;
            var mf = py.GetComponentInChildren<MeshFilter>(); if (!mf || !mf.sharedMesh) return false;
            var tr = mf.transform; var verts = mf.sharedMesh.vertices;
            var pc = py.GetComponentInChildren<Renderer>().bounds.center; var u = Head - pc; u.y = 0; u.Normalize();
            var side = Vector3.Cross(Vector3.up, u);
            // 在挂牌高度带里找桥塔朝玩家最外的那层面、和它左右的中线
            float hc = Head.y - 0.12f, best = float.MinValue, sMin = float.MaxValue, sMax = float.MinValue;
            var ws = new List<Vector3>();
            foreach (var v in verts) { var wv = tr.TransformPoint(v); if (Mathf.Abs(wv.y - hc) < 0.14f) ws.Add(wv); }
            if (ws.Count < 4) return false;
            foreach (var wv in ws) best = Mathf.Max(best, Vector3.Dot(wv - pc, u));
            foreach (var wv in ws) if (Vector3.Dot(wv - pc, u) > best - 0.02f) { float s = Vector3.Dot(wv - pc, side); sMin = Mathf.Min(sMin, s); sMax = Mathf.Max(sMax, s); }
            var at = pc + u * (best + 0.002f) + side * ((sMin + sMax) * 0.5f); at.y = hc;
            transform.SetPositionAndRotation(at, Quaternion.LookRotation(-u, Vector3.up));
            var t = Group(transform, "PylonName");
            Material stone = M("#24272d"), gold = M("#b8913a"), dark = M("#2b2e33");
            var lamp = Pow("#22262c", "#fff1d0", 1.7f);
            bool en0 = Loc.En; const float pw = 0.078f, ph = 0.27f;
            Bx(t, new Vector3(0, 0, -0.003f), new Vector3(pw + 0.008f, ph + 0.008f, 0.005f), gold);
            Bx(t, new Vector3(0, 0, -0.006f), new Vector3(pw, ph, 0.003f), stone);
            var goldOff = new Color(0.36f, 0.28f, 0.13f); var goldOn = new Color(1f, 0.86f, 0.5f);
            Line(t, "新\n港\n大\n桥", Ink.Face.Serif, true, en0 ? 0.042f : 0.052f, new Vector3(0, 0.004f, -0.0078f), goldOff, goldOn, !en0, pw - 0.012f, ph - 0.02f, default, -24);
            // 英文：竖牌正下方一块同宽的小牌，两行（桥塔两条腿之间窄，横着放会被腿挡住）
            Bx(t, new Vector3(0, -ph * 0.5f - 0.03f, -0.003f), new Vector3(pw + 0.008f, 0.046f, 0.005f), gold);
            Bx(t, new Vector3(0, -ph * 0.5f - 0.03f, -0.006f), new Vector3(pw, 0.04f, 0.003f), stone);
            Line(t, en.ToUpperInvariant().Replace(" ", "\n"), Ink.Face.Serif, false, en0 ? 0.016f : 0.013f, new Vector3(0, -ph * 0.5f - 0.03f, -0.0078f), goldOff, goldOn, en0, pw - 0.01f, 0.036f, default, -20);
            foreach (var x in new[] { -0.03f, 0.03f })
            {
                Bx(t, new Vector3(x, -ph * 0.5f - 0.054f, -0.014f), new Vector3(0.016f, 0.01f, 0.014f), dark, 0, 0, 30);
                Bx(t, new Vector3(x, -ph * 0.5f - 0.048f, -0.019f), new Vector3(0.013f, 0.0015f, 0.009f), lamp, 0, 0, 30);
            }
            hostGone = HostAt(pc);   // 伸手够不到，不单独做可破坏；挂在桥塔网格下面，桥塔倒它跟着倒、灯跟着灭
            transform.SetParent(tr, true);
            return true;
        }

        // ════════ 3-1 五岔路口：低层高架靠玩家这一侧的桥沿上、正对底下那条往前的马路，一块绿底白字指路牌 ════════
        bool Direction(CityLayout city, CityBuilder builder, GameView view)
        {
            const float yE = 0.9f - 0.105f, hD = 0.15f;
            float xs = -0.3f;
            foreach (var x in new[] { -0.3f, 0.3f, -0.9f }) if (Seen(city, W(x, yE, 0.18f), 0.28f, 0.1f)) { xs = x; break; }
            transform.SetPositionAndRotation(W(xs, yE, 0), Q); var t = Group(transform, "DirSign");
            Material steel = M("#8b9098"), white = M("#e8ecef"), dark = M("#2b2e33");
            var lamp = Pow("#22262c", "#eaf4ff", 1.5f);
            foreach (var x in new[] { -0.085f, 0.085f }) Bx(t, new Vector3(x, hD + 0.01f, -0.002f), new Vector3(0.006f, 0.07f, 0.006f), steel);
            Bx(t, new Vector3(0, hD + 0.024f, -0.0065f), new Vector3(0.28f, 0.09f, 0.004f), white);
            Bx(t, new Vector3(0, hD + 0.024f, -0.009f), new Vector3(0.27f, 0.08f, 0.002f), M("#1d6a3e"));
            Names(t, Ink.Face.Corp, new Vector3(-0.03f, hD + 0.024f, -0.0102f), 0.03f, 0.011f, 0.007f, new Color(0.5f, 0.56f, 0.53f), Color.white, 0.18f);
            Arrow(t, new Vector3(0.088f, hD - 0.006f, -0.0102f), 0, white, 0.9f);
            Arrow(t, new Vector3(0.105f, hD + 0.04f, -0.0102f), -90, white, 0.7f);
            foreach (var x in new[] { -0.07f, 0.07f })
            {
                Bx(t, new Vector3(x, hD + 0.071f, -0.01f), new Vector3(0.003f, 0.003f, 0.012f), dark);
                Bx(t, new Vector3(x, hD + 0.071f, -0.019f), new Vector3(0.024f, 0.006f, 0.009f), dark);
                Bx(t, new Vector3(x, hD + 0.0675f, -0.019f), new Vector3(0.02f, 0.0015f, 0.007f), lamp);
            }
            hostGone = HostAt(W(xs, 0.9f, hD - 0.012f), 0.02f);
            Breakable(view, builder, C.y, (t, 3, new Color(0.3f, 0.45f, 0.36f), 0.3f));
            return true;
        }

        // ════════ 3-2 北山路（12-18 彻底重做精致跨轨轻轨站：右移避开暂停柱彻底零穿模 + 弧形玻璃钢构拱棚 + 站台玻璃屏蔽门 + 分段 3 块可破坏）════════
        bool Station(CityBuilder builder, GameView view)
        {
            // 右偏 +0.42m 彻底远离左前方 (-0.15, 0.15) 暂停柱与脚下废墟边角，零穿模零擦边！
            transform.SetPositionAndRotation(W(0.42f, 0, 0), Q);
            var gHall = Group(transform, "RailHall");
            var gNear = Group(transform, "RailNearPlat");
            var gRoof = Group(transform, "RailArchRoof");
            Material conc = M("#929398"), concD = M("#52555e"), roofM = M("#2a313e"), steel = M("#7f8794"), glass = M("#29455e"), yellow = M("#e5c33a"), dark = M("#1d212a");
            var win = Pow("#242028", "#ffe4ad", 1.45f); var led = Pow("#14343c", "#52f5ff", 1.95f);
            // 轨道主线在 z = 0.30（半宽 0.105 → 近沿 0.195，远沿 0.405），轨面高 0.142
            const float yF0 = 0.410f, yF1 = 0.486f, yN0 = 0.126f, yN1 = 0.190f, hP = 0.150f, WSt = 0.38f;
            // 1) 远侧站厅主体（多层立面线条 + 玻璃幕墙 + 出入口雨棚 + 候车站台 + 安全屏蔽门）
            Bx(gHall, new Vector3(0, 0.072f, 0.56f), new Vector3(0.34f, 0.144f, 0.16f), conc);
            Bx(gHall, new Vector3(0, 0.010f, 0.56f), new Vector3(0.356f, 0.020f, 0.172f), concD);
            Bx(gHall, new Vector3(0, 0.092f, 0.478f), new Vector3(0.30f, 0.056f, 0.005f), win);
            foreach (float fx in new[] { -0.10f, 0f, 0.10f }) Bx(gHall, new Vector3(fx, 0.092f, 0.476f), new Vector3(0.006f, 0.060f, 0.008f), steel);
            Bx(gHall, new Vector3(0, 0.032f, 0.478f), new Vector3(0.092f, 0.056f, 0.005f), win);
            Bx(gHall, new Vector3(0, 0.062f, 0.470f), new Vector3(0.125f, 0.008f, 0.018f), concD);
            Bx(gHall, new Vector3(0, hP - 0.005f, (yF0 + yF1) * 0.5f), new Vector3(WSt, 0.012f, yF1 - yF0), conc);
            Bx(gHall, new Vector3(0, hP + 0.0012f, yF0 + 0.006f), new Vector3(WSt, 0.0016f, 0.005f), yellow);
            // 远侧玻璃屏蔽门
            Bx(gHall, new Vector3(0, hP + 0.018f, yF0 + 0.012f), new Vector3(WSt - 0.02f, 0.034f, 0.003f), glass);
            for (int k = -3; k <= 3; k++) Bx(gHall, new Vector3(k * 0.055f, hP + 0.018f, yF0 + 0.012f), new Vector3(0.005f, 0.036f, 0.006f), steel);

            // 2) 近侧高架站台（带斜撑钢柱 + 玻璃屏蔽门 + 候车座椅，彻底避开路中与暂停柱）
            Bx(gNear, new Vector3(0, hP - 0.005f, (yN0 + yN1) * 0.5f), new Vector3(WSt, 0.012f, yN1 - yN0), conc);
            Bx(gNear, new Vector3(0, hP + 0.0012f, yN1 - 0.006f), new Vector3(WSt, 0.0016f, 0.005f), yellow);
            Bx(gNear, new Vector3(0, hP + 0.018f, yN1 - 0.012f), new Vector3(WSt - 0.02f, 0.034f, 0.003f), glass);
            for (int k = -3; k <= 3; k++) Bx(gNear, new Vector3(k * 0.055f, hP + 0.018f, yN1 - 0.012f), new Vector3(0.005f, 0.036f, 0.006f), steel);
            foreach (float sx in new[] { -0.15f, 0.15f })
            {
                Bx(gNear, new Vector3(sx, hP * 0.5f, yN0 + 0.014f), new Vector3(0.018f, hP, 0.018f), concD);
                Bx(gNear, new Vector3(sx, 0.010f, yN0 + 0.014f), new Vector3(0.028f, 0.020f, 0.028f), conc);
            }
            // 站台背面护栏与长椅
            Bx(gNear, new Vector3(0, hP + 0.015f, yN0 + 0.004f), new Vector3(WSt, 0.026f, 0.004f), glass);
            Bx(gNear, new Vector3(0, hP + 0.028f, yN0 + 0.004f), new Vector3(WSt, 0.004f, 0.007f), steel);

            // 3) 精致弧形钢结构玻璃拱棚（5 榀弧形拱肋 + 3 段曲面折面屋顶 + 玻璃天窗 + 两侧悬浮 LED 灯带）
            float roofY = hP + 0.105f, spanZ = yF1 - yN0 + 0.024f, midZ = (yN0 + yF1) * 0.5f;
            foreach (float x in new[] { -0.175f, -0.088f, 0f, 0.088f, 0.175f })
            {
                Bx(gRoof, new Vector3(x, hP + 0.052f, yF1 - 0.006f), new Vector3(0.009f, 0.104f, 0.009f), steel);
                Bx(gRoof, new Vector3(x, hP + 0.052f, yN0 + 0.006f), new Vector3(0.009f, 0.104f, 0.009f), steel);
                // 三段弧形拱梁（两侧斜拱 + 中央拱顶）
                Bx(gRoof, new Vector3(x, roofY + 0.004f, yN0 + spanZ * 0.18f), new Vector3(0.011f, 0.010f, spanZ * 0.36f), steel, 0, 0, -16f);
                Bx(gRoof, new Vector3(x, roofY + 0.004f, yF1 - spanZ * 0.18f), new Vector3(0.011f, 0.010f, spanZ * 0.36f), steel, 0, 0, 16f);
                Bx(gRoof, new Vector3(x, roofY + 0.020f, midZ), new Vector3(0.011f, 0.010f, spanZ * 0.38f), steel);
            }
            // 三段曲面拱棚顶板（两侧金属翼板 + 中央透亮玻璃穹顶）
            Bx(gRoof, new Vector3(0, roofY + 0.009f, yN0 + spanZ * 0.17f), new Vector3(WSt + 0.03f, 0.007f, spanZ * 0.35f), roofM, 0, 0, -16f);
            Bx(gRoof, new Vector3(0, roofY + 0.009f, yF1 - spanZ * 0.17f), new Vector3(WSt + 0.03f, 0.007f, spanZ * 0.35f), roofM, 0, 0, 16f);
            Bx(gRoof, new Vector3(0, roofY + 0.024f, midZ), new Vector3(WSt + 0.02f, 0.006f, spanZ * 0.36f), glass);
            Bx(gRoof, new Vector3(0, roofY + 0.029f, midZ), new Vector3(WSt + 0.03f, 0.005f, 0.014f), steel);
            Bx(gRoof, new Vector3(0, roofY - 0.004f, yN0 - 0.010f), new Vector3(WSt + 0.03f, 0.005f, 0.004f), led);
            Bx(gRoof, new Vector3(0, roofY - 0.004f, yF1 + 0.010f), new Vector3(WSt + 0.03f, 0.005f, 0.004f), led);

            CombineByMaterial(gHall); CombineByMaterial(gNear); CombineByMaterial(gRoof);
            // 分段可破坏：拱棚、远侧站厅、近侧站台各自先裂痕再分段崩塌！
            Breakable(view, builder, C.y,
                (gRoof, 3, new Color(0.42f, 0.50f, 0.58f), 0.35f),
                (gNear, 3, new Color(0.55f, 0.56f, 0.58f), 0.55f),
                (gHall, 4, new Color(0.56f, 0.56f, 0.58f), 0.65f));
            return true;
        }

        // ════════ 3-3 霓湾东站：总站大厅正门主檐口正中，一排大气金属发光立体站名“霓湾东站”，下面精排英文 ════════
        bool Letters3D(CityLayout city, CityBuilder builder, GameView view)
        {
            // 居中挂在东站主拱正门正上方，堂堂正正像真实大型高铁枢纽站名
            float xl = 0f;
            transform.SetPositionAndRotation(W(xl, VrTerminal.Y0 - 0.014f, 0), Q); var t = Group(transform, "RoofLetters");
            Material steel = M("#5d6470"), side = M("#22262e");
            float hb = VrTerminal.HS + 0.008f;
            Bx(t, new Vector3(0, hb + 0.012f, 0.006f), new Vector3(0.32f, 0.004f, 0.004f), steel);
            Bx(t, new Vector3(0, hb + 0.056f, 0.006f), new Vector3(0.32f, 0.004f, 0.004f), steel);
            for (int i = 0; i <= 6; i++) Bx(t, new Vector3(-0.15f + i * 0.05f, hb + 0.034f, 0.006f), new Vector3(0.0035f, 0.072f, 0.0035f), steel);
            bool en0 = Loc.En; string big = en0 ? "NIWAN EAST" : "霓湾东站", small = en0 ? "霓湾东站" : "NIWAN EAST STATION";
            float ch = en0 ? 0.044f : 0.056f; var c = new Vector3(0, hb + 0.042f, -0.002f);
            float fit = ch;
            // 12-19 强化 3-3 霓湾东站正门立体站名可读性：加暗蓝背衬槽 + 高亮白金发光字，夜里一眼醒目不融进拱顶阴影
            Bx(t, new Vector3(0, hb + 0.042f, 0.004f), new Vector3(0.32f, 0.064f, 0.004f), M("#141926"));
            for (int i = 5; i >= 1; i--)
            {
                var s = Tx(t, big, en0 ? FontEn(Ink.Face.Corp) : FontZh(Ink.Face.Corp), ch, c + new Vector3(0, 0, i * 0.0014f), new Color(0.18f, 0.22f, 0.28f), 3009);
                NeonKit.Fit(s, 0.30f, 0.068f); fit = s.fontSize / 1250f;
            }
            Line(t, big, Ink.Face.Corp, !en0, fit, c, new Color(0.55f, 0.52f, 0.45f), new Color(1f, 0.98f, 0.90f), true, 0.30f, 0.068f, new Color(0.85f, 0.96f, 1f, 0.85f));
            Bx(t, new Vector3(0, hb - 0.009f, -0.001f), new Vector3(0.22f, 0.016f, 0.004f), side);
            Line(t, small, Ink.Face.Corp, en0, 0.011f, new Vector3(0, hb - 0.009f, -0.0035f), new Color(0.4f, 0.4f, 0.42f), new Color(0.95f, 0.97f, 1f), false, 0.20f);
            hostGone = HostAt(W(xl, VrTerminal.Y0 + 0.02f, VrTerminal.HS - 0.01f), 0.03f);
            Breakable(view, builder, C.y, (t, 3, new Color(0.4f, 0.42f, 0.46f), 0.3f));
            return true;
        }

        // ════════ 4-2 华辰广场：总部大楼朝玩家那面、高过前排楼顶的位置，一道石材腰线上刻金字楼名，底下两盏洗墙灯 ════════
        bool HqStone(CityLayout city, CityBuilder builder, GameView view)
        {
            var hq = VrHq.Hq; if (hq == null) return false;
            var hv = builder.View(hq.id); if (!hv) return false;
            Bounds bb = default; bool any = false;
            foreach (var r in hv.GetComponentsInChildren<Renderer>()) if (r.name.StartsWith("Body")) { if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
            if (!any) return false;
            var d = bb.center - Head; d.y = 0;
            var n = Mathf.Abs(Vector3.Dot(d, R)) > Mathf.Abs(Vector3.Dot(d, F)) ? R * Mathf.Sign(Vector3.Dot(d, R)) : F * Mathf.Sign(Vector3.Dot(d, F));
            float e = Mathf.Abs(n.x) * bb.extents.x + Mathf.Abs(n.z) * bb.extents.z;
            float faceW = 2 * (Mathf.Abs(n.z) * bb.extents.x + Mathf.Abs(n.x) * bb.extents.z);
            var side = Vector3.Cross(Vector3.up, n);
            // 总部正面中间挂着霓虹动力的竖屏：楼名放在它旁边，高度从低往高找第一个不被前排楼挡住的
            Bounds sb = default; bool hasScr = false;
            var scr = Object.FindAnyObjectByType<HqScreen>(); if (scr) foreach (var r in scr.GetComponentsInChildren<Renderer>()) { if (!hasScr) { sb = r.bounds; hasScr = true; } else sb.Encapsulate(r.bounds); }
            const float pw = 0.27f, ph = 0.08f;
            float scrHalf = hasScr ? Mathf.Abs(Vector3.Dot(sb.center - bb.center, side)) + Mathf.Abs(side.x) * sb.extents.x + Mathf.Abs(side.z) * sb.extents.z : 0;
            Vector3 best = default; bool found = false;
            foreach (float off in new[] { 0f, -1f, 1f })
            {
                float lat = off == 0 ? 0 : off * Mathf.Min(faceW * 0.5f - pw * 0.5f - 0.01f, scrHalf + pw * 0.5f + 0.015f);
                for (float y = 0.32f; y < Mathf.Min(0.7f, bb.max.y - C.y - 0.1f) && !found; y += 0.02f)
                {
                    var p = new Vector3(bb.center.x, C.y + y, bb.center.z) - n * e + side * lat;
                    var pb = new Bounds(p, new Vector3(Mathf.Abs(side.x) * pw, ph, Mathf.Abs(side.z) * pw) + new Vector3(Mathf.Abs(n.x), 0, Mathf.Abs(n.z)) * 0.06f);
                    if (hasScr && pb.Intersects(sb)) continue;
                    if (BehindBoard(p, pw, ph) || VrEntry.Blocked(city, hq, Head, p + Vector3.down * ph * 0.45f)) continue;
                    best = p; found = true;
                }
                if (found) break;
            }
            if (!found) return false;
            transform.SetPositionAndRotation(best, Quaternion.LookRotation(n, Vector3.up)); var t = Group(transform, "HqName");
            Material granite = M("#34353b"), graniteL = M("#55565d"), bronze = M("#8a6a32"), dark = M("#24262b");
            var lamp = Pow("#22201c", "#ffe7b4", 1.5f);
            Bx(t, new Vector3(0, 0, -0.006f), new Vector3(pw + 0.02f, ph + 0.016f, 0.012f), graniteL);
            Bx(t, new Vector3(0, 0, -0.012f), new Vector3(pw, ph, 0.004f), granite);
            Bx(t, new Vector3(0, ph * 0.5f - 0.004f, -0.0145f), new Vector3(pw - 0.01f, 0.0015f, 0.001f), bronze);
            Bx(t, new Vector3(0, -ph * 0.5f + 0.004f, -0.0145f), new Vector3(pw - 0.01f, 0.0015f, 0.001f), bronze);
            Names(t, Ink.Face.Serif, new Vector3(0, 0.001f, -0.0146f), 0.04f, 0.012f, 0.007f, new Color(0.38f, 0.3f, 0.15f), new Color(1f, 0.85f, 0.48f), pw - 0.03f);
            foreach (var x in new[] { -pw * 0.3f, pw * 0.3f })
            {
                Bx(t, new Vector3(x, -ph * 0.5f - 0.01f, -0.014f), new Vector3(0.003f, 0.003f, 0.016f), dark);
                Bx(t, new Vector3(x, -ph * 0.5f - 0.011f, -0.024f), new Vector3(0.026f, 0.007f, 0.01f), dark, 0, 0, 20);
                Bx(t, new Vector3(x, -ph * 0.5f - 0.0065f, -0.026f), new Vector3(0.022f, 0.0015f, 0.007f), lamp, 0, 0, 20);
            }
            hostGone = HostBuilding(hq, best.y + ph * 0.5f);
            Breakable(view, builder, C.y, (t, 3, new Color(0.4f, 0.4f, 0.44f), 0.6f));
            return true;
        }

        // ════════ 5-2 霓湾中心：总部广场靠玩家那个路口的转角，一根路名杆 —— 横臂伸到马路上空，挂一块蓝底白字路名牌，杆顶一盏路灯 ════════
        bool Pole(CityLayout city, CityBuilder builder, GameView view)
        {
            float sx = -1; const float y = 1.008f;
            foreach (var s in new[] { -1f, 1f }) if (Seen(city, W(s * 0.31f, y, 0.245f), 0.22f, 0.07f)) { sx = s; break; }
            transform.SetPositionAndRotation(W(sx * 0.192f, y, 0), Q); var t = Group(transform, "StreetPole");
            Material pole = M("#3a3f47"), white = M("#f2f2f2"), dark = M("#24272d"), blue = M("#1f4e9e");
            var lamp = Pow("#262019", "#fff0cc", 1.6f);
            float ax = sx * 0.118f;   // 牌子中心离杆子多远（往马路那边）
            Cy(t, Vector3.zero, 0.018f, 0.008f, M("#5b5f66"));
            Cy(t, new Vector3(0, 0.008f, 0), 0.009f, 0.31f, pole);
            Bx(t, new Vector3(sx * (Mathf.Abs(ax) + 0.1f) * 0.5f, 0.288f, 0), new Vector3(Mathf.Abs(ax) + 0.1f, 0.006f, 0.006f), pole);
            Bx(t, new Vector3(0, 0.322f, -0.004f), new Vector3(0.012f, 0.006f, 0.02f), pole);
            Bx(t, new Vector3(0, 0.322f, -0.016f), new Vector3(0.022f, 0.008f, 0.014f), dark);
            Bx(t, new Vector3(0, 0.3175f, -0.016f), new Vector3(0.018f, 0.0015f, 0.01f), lamp);
            foreach (var dx in new[] { -0.07f, 0.07f }) Bx(t, new Vector3(ax + dx, 0.279f, 0), new Vector3(0.002f, 0.012f, 0.002f), dark);
            Bx(t, new Vector3(ax, 0.245f, 0), new Vector3(0.21f, 0.058f, 0.004f), white);
            Bx(t, new Vector3(ax, 0.245f, -0.0025f), new Vector3(0.2f, 0.05f, 0.001f), blue);
            Bx(t, new Vector3(ax, 0.245f, 0.0025f), new Vector3(0.2f, 0.05f, 0.001f), blue);
            Names(t, Ink.Face.Corp, new Vector3(ax, 0.245f, -0.0032f), 0.026f, 0.009f, 0.004f, new Color(0.55f, 0.6f, 0.68f), Color.white, 0.18f);
            Breakable(view, builder, C.y, (t, 3, new Color(0.3f, 0.36f, 0.5f), 0.3f));
            return true;
        }
    }
}
