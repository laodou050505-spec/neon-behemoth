// 12-12 VR 2-1 霓虹码头：集装箱当弹药（设计见 Docs/02_全境沉浸_关卡与进场设计.md，概念图 19_全境沉浸_霓虹港湾）
//   · 能抓的：堆场（CityStreets.BuildContainerYards）和码头边（BuildHarbor）上所有叫 "Container" 的箱子，但只有一摞最上面那只（下面的被压着，抽不出来）
//   · 抓的过程（凡事要有过程）：手伸近、快合上（MonsterGame.grabHint 预选了它）→ 箱子一头被勾起来一点、轻轻晃，套一圈青白描边，响一声钢的吱呀；
//     手一合 → “哐”地脱离箱堆；之后跟手 / 飞出去 / 落地变残骸走民用车那一套（GameView.propSources），扔中电站扣护甲（MonsterGame.ToppleAt 的 "thrown"）
//   · 岸桥顶上的航标灯：开场（VrOpenings "docks"）一台接一台亮起来，之后慢慢闪
//   · 12-14 用户：集装箱、岸桥、船都能打（HitHand：手快速碰到；HitPoint：扔过来的东西砸到 / 双手砸地的震波）——
//       集装箱：一摞最上面那只被打飞下堆，翻滚后变残骸；岸桥：三下打倒（每下晃、火星、钢响、航标灯乱闪），
//       最后一下先吱呀着往海那边歪，再整台倒进海里，溅起一排水花，慢慢沉下去（倒的过程中船道上放推不走的路障，船停下等）；
//       船：被撞开一小段、左右摇晃、溅水，晃完回到航线接着开；靠港的货轮被打只摇晃，被倒下的岸桥砸中就跟着沉
//   · 码头边上的箱子 / 岸桥 / 货轮在静态合批里：动之前先 builder.DetachPart（原来抓箱子没剔，合批网格里还留着一只）
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrDocks : MonoBehaviour, GameView.IPropSource
    {
        class Box
        {
            public Transform t, hint; public Vector3 c0, p0, size; public Quaternion r0; public Renderer[] hintRs;
            public float hintK, wob; public bool gone, creaked;
        }
        class Beacon { public Material m; public Vector3 p; public float litAt = -1, ph, flick = -9; public Transform g; }
        class Crane
        {
            public Transform t; public MeshRenderer r; public Vector3 p0, axis; public Quaternion r0; public Beacon beacon;
            public int hp = 2; public float cd, shakeT = -1, fallT = -1, height, foot, sinkBy; public bool detached, down, gone;
            public readonly List<Traffic.Obstacle> obs = new();
        }
        class Moored { public Transform t; public MeshRenderer r; public Vector3 p0; public Quaternion r0; public int hp = 3; public float rockT = -1, sinkT = -1, smokeCd, dmgTilt; public bool detached; }
        class SinkBoat { public Transform t; public Vector3 p0; public Quaternion r0; public float age, h, smokeCd; }
        class WreckBox { public Transform t; public Vector3 vel, spin, s0; public float floor, gy, worldRad, smokeT; public bool landed; }
        readonly List<Box> boxes = new(); readonly List<Beacon> beacons = new();
        readonly List<Crane> cranes = new(); readonly List<Moored> moored = new(); readonly List<Traffic> boats = new();
        readonly List<SinkBoat> sinkingBoats = new(); readonly List<WreckBox> wreckBoxes = new();
        readonly Dictionary<Traffic.Car, int> boatDmg = new();
        Material sharedHintMat;
        MaterialPropertyBlock wreckMpb, hintMpb;
        const int WreckBoxMax = 48;
        GameView view; MonsterGame game; CityBuilder builder; Vector3 seaDir = Vector3.left; float waterY, cityK = 1;
        const int CraneHp = 2;
        static readonly Color HintC = new(0.55f, 1f, 0.95f), BeaconOn = new(2.4f, 0.25f, 0.2f), BeaconOff = new(0.12f, 0.03f, 0.03f);

        public int Count => boxes.Count;
        public int Grabbable { get { int n = 0; foreach (var b in boxes) if (!b.gone && Top(b)) n++; return n; } }

        public static VrDocks Build(CityBuilder builder, GameView view, bool lit)
        {
            var go = new GameObject("VrDocks"); go.transform.SetParent(builder.root, true);
            var m = go.AddComponent<VrDocks>(); m.view = view; m.game = view ? view.game : null; m.builder = builder;
            var hz = m.game?.city.zones.Find(q => q.harbor);
            if (hz != null) { m.seaDir = hz.v; m.waterY = hz.origin.y; }
            foreach (var tr in builder.root.GetComponentsInChildren<Traffic>(true)) if (tr.name == "Boats") { m.boats.Add(tr); m.cityK = tr.scale; }
            foreach (var mr in builder.root.GetComponentsInChildren<MeshRenderer>(true)) if (mr.name == "River") { m.waterY = mr.bounds.center.y; break; }   // 水面高（平面网格）
            foreach (var mf in builder.root.GetComponentsInChildren<MeshFilter>(true))
            {
                var t = mf.transform;
                if (t.name == "Container" && mf.sharedMesh)
                {
                    var r = mf.GetComponent<MeshRenderer>(); if (!r) continue;
                    var b = new Box { t = t, p0 = t.position, r0 = t.rotation, c0 = r.bounds.center };
                    var ls = mf.sharedMesh.bounds.size; var sc = t.lossyScale; b.size = new Vector3(ls.x * sc.x, ls.y * sc.y, ls.z * sc.z);
                    m.MakeHint(b, mf.sharedMesh.bounds);
                    m.boxes.Add(b);
                }
                else if (t.name == "STSCrane" && mf.sharedMesh)
                {
                    // 航标灯：门架顶正中一颗小红灯（自发光方块，城市比例下约 1.2cm）
                    var r = mf.GetComponent<MeshRenderer>(); if (!r) continue;
                    // 12-14 原来取整台包围盒的中心：吊臂往海里伸得长，中心落在吊臂中段上空，灯悬在半空 —— 改成取网格最高处那些顶点的平均（A 字架顶横梁正中）
                    var vs = mf.sharedMesh.vertices; float my = float.MinValue; foreach (var v in vs) my = Mathf.Max(my, v.y);
                    Vector3 acc = Vector3.zero; int na = 0; foreach (var v in vs) if (v.y > my - 1e-4f) { acc += v; na++; }
                    var top = na > 0 ? t.TransformPoint(acc / na) : r.bounds.center + Vector3.up * r.bounds.extents.y;
                    var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = "CraneBeacon";
                    g.transform.SetParent(go.transform, true); g.transform.position = top + Vector3.up * 0.006f; g.transform.localScale = Vector3.one * 0.012f;
                    var bm = new Material(CityMaterials.GlowShader) { name = "crane_beacon" }; bm.SetColor("_Color", lit ? BeaconOn : BeaconOff);
                    var gr = g.GetComponent<MeshRenderer>(); gr.sharedMaterial = bm; gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var bc = new Beacon { m = bm, p = top, litAt = lit ? -99 : -1, ph = m.beacons.Count * 0.37f, g = g.transform };
                    m.beacons.Add(bc);
                    g.transform.SetParent(t, true);   // 岸桥晃 / 倒的时候航标灯跟着走
                    var cr = new Crane { t = t, r = r, p0 = t.position, r0 = t.rotation, beacon = bc, height = r.bounds.size.y };
                    cr.foot = 0.026f * t.lossyScale.x / 0.75f;   // 门架腿离中心（垂直岸线）：设计 2.6cm，岸桥按 0.75 缩放摆的
                    m.cranes.Add(cr);
                }
                else if (t.name == "MooredShip" && mf.sharedMesh)
                {
                    var r = mf.GetComponent<MeshRenderer>(); if (!r) continue;
                    m.moored.Add(new Moored { t = t, r = r, p0 = t.position, r0 = t.rotation });
                }
            }
            var eye = Camera.main ? Camera.main.transform.position : go.transform.position;   // 航标灯从近到远亮
            m.beacons.Sort((x, y) => Vector3.Distance(x.p, eye).CompareTo(Vector3.Distance(y.p, eye)));
            for (int i = 0; i < m.beacons.Count; i++) m.beacons[i].ph = i * 0.37f;
            if (view) view.propSources.Add(m);
            Debug.Log($"[怪兽][VR] 码头：集装箱 {m.boxes.Count} 只（能抓 {m.Grabbable} 只），岸桥航标灯 {m.beacons.Count} 盏");
            return m;
        }

        /// <summary>第 i 盏航标灯现在亮起来（开场一台接一台）</summary>
        public void LightBeacon(int i) { if (i >= 0 && i < beacons.Count && beacons[i].litAt < 0) { beacons[i].litAt = Time.time; MonsterAudio.Play("sfx_neon", beacons[i].p, 0.3f, 0.6f); } }
        public int Beacons => beacons.Count;
        public void LightAll() { foreach (var b in beacons) if (b.litAt < 0) b.litAt = -99; }

        // 描边：沿箱子十二条棱各一根细亮条（12-18 稳帧优化：全部箱子共用同一份共享材质 + MPB，零重复材质）
        void MakeHint(Box b, Bounds lb)
        {
            var h = new GameObject("Hint").transform; h.SetParent(b.t, false); b.hint = h;
            if (!sharedHintMat) { sharedHintMat = new Material(CityMaterials.GlowShader) { name = "container_hint_shared", enableInstancing = true }; sharedHintMat.SetColor("_Color", HintC); }
            var sc = b.t.lossyScale; float tk = 0.0022f;   // 世界尺寸 2.2mm
            var tl = new Vector3(tk / Mathf.Max(1e-5f, sc.x), tk / Mathf.Max(1e-5f, sc.y), tk / Mathf.Max(1e-5f, sc.z));
            var e = lb.extents + tl * 0.6f; var c = lb.center;
            var list = new List<Renderer>(12);
            for (int ax = 0; ax < 3; ax++)
                for (int s1 = -1; s1 <= 1; s1 += 2)
                    for (int s2 = -1; s2 <= 1; s2 += 2)
                    {
                        var pos = c; var size = tl;
                        if (ax == 0) { pos += new Vector3(0, s1 * e.y, s2 * e.z); size.x = e.x * 2 + tl.x; }
                        if (ax == 1) { pos += new Vector3(s1 * e.x, 0, s2 * e.z); size.y = e.y * 2 + tl.y; }
                        if (ax == 2) { pos += new Vector3(s1 * e.x, s2 * e.y, 0); size.z = e.z * 2 + tl.z; }
                        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = "Edge";
                        g.transform.SetParent(h, false); g.transform.localPosition = pos; g.transform.localScale = size;
                        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = sharedHintMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                        list.Add(r);
                    }
            b.hintRs = list.ToArray();
            h.gameObject.SetActive(false);
        }

        // 这只上面还压着别的箱子吗（水平投影重叠、比它高）
        bool Top(Box b)
        {
            foreach (var o in boxes)
            {
                if (o == b || o.gone || o.c0.y <= b.c0.y + b.size.y * 0.5f) continue;
                var d = o.c0 - b.c0; d.y = 0;
                if (d.magnitude < Mathf.Min(b.size.x, b.size.z) * 0.6f) return false;
            }
            return true;
        }

        Box Nearest(Vector3 p, float r)
        {
            Box best = null; float bd = float.MaxValue;
            foreach (var b in boxes)
            {
                if (b.gone || !b.t) continue;
                // 到箱子表面的距离（按箱子自己的朝向算：长条形的箱子，手放在一头也算碰到）
                var q = Quaternion.Inverse(b.r0) * (p - b.c0); var he = b.size * 0.5f;
                var o = new Vector3(Mathf.Max(0, Mathf.Abs(q.x) - he.x), Mathf.Max(0, Mathf.Abs(q.y) - he.y), Mathf.Max(0, Mathf.Abs(q.z) - he.z));
                float d = o.magnitude;
                if (d < r && d < bd && Top(b)) { bd = d; best = b; }
            }
            return best;
        }

        public bool Peek(Vector3 p, float r, out Vector3 at) { var b = Nearest(p, r); at = b != null ? b.c0 : default; return b != null; }
        public Transform Take(Vector3 p, float r)
        {
            var b = Nearest(p, r); if (b == null) return null;
            b.gone = true; b.hint.gameObject.SetActive(false);
            if (builder != null) builder.DetachPart(b.t.GetComponent<MeshRenderer>());   // 码头边的箱子在合批里：剔出来，不然原地还留一只
            b.t.SetPositionAndRotation(b.p0 + Vector3.up * 0.004f, b.r0);
            MonsterAudio.Play("sfx_clang", b.c0, 0.5f, 0.62f);   // 钢箱脱离箱堆：低沉的“哐”
            if (view) view.Sparks(b.c0 - Vector3.up * b.size.y * 0.5f, 5, new Color(1f, 0.82f, 0.45f), 0.15f);
            return b.t;
        }

        // ═══════════ 12-14 打码头 ═══════════
        static readonly Vector3[] pts = new Vector3[10];
        static int HandPts(HandIn h)
        {
            int n = 0; pts[n++] = h.palm;
            if (h.pts != null) for (int i = 0; i < h.nPts && n < pts.Length; i++) pts[n++] = h.pts[i];
            return n;
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        bool InBox(Box b, Vector3 p, float pad)
        {
            var q = Quaternion.Inverse(b.r0) * (p - b.c0); var he = b.size * 0.5f;
            return Mathf.Abs(q.x) < he.x + pad && Mathf.Abs(q.y) < he.y + pad && Mathf.Abs(q.z) < he.z + pad;
        }
        static bool InMesh(Transform t, Mesh mesh, Vector3 p, float pad)   // p 在模型包围盒里（按模型自己的朝向）
        {
            var q = t.InverseTransformPoint(p); var b = mesh.bounds; var ls = t.lossyScale;
            var e = b.extents + new Vector3(pad / Mathf.Max(1e-5f, ls.x), pad / Mathf.Max(1e-5f, ls.y), pad / Mathf.Max(1e-5f, ls.z));
            var d = q - b.center;
            return Mathf.Abs(d.x) < e.x && Mathf.Abs(d.y) < e.y && Mathf.Abs(d.z) < e.z;
        }

        /// <summary>12-18 集装箱整摞可破坏：打中任意一层箱子，连同压在它正上方的箱子全部轰飞翻滚碎裂</summary>
        int KnockStack(Box hit, Vector3 v, Vector3 at)
        {
            int n = 0;
            var stack = new List<Box> { hit };
            foreach (var o in boxes)
            {
                if (o == hit || o.gone || !o.t || o.c0.y <= hit.c0.y + hit.size.y * 0.35f) continue;
                var d = o.c0 - hit.c0; d.y = 0;
                if (d.magnitude < Mathf.Min(hit.size.x, hit.size.z) * 0.72f) stack.Add(o);
            }
            stack.Sort((a, b) => b.c0.y.CompareTo(a.c0.y));
            foreach (var bx in stack) { KnockBox(bx, v + Random.insideUnitSphere * 0.08f, at); n++; }
            return n;
        }

        /// <summary>手快速碰到码头上的东西（集装箱任意层整摞轰飞、岸桥直接拍倒、货轮/海面船直接击沉）。返回打到几样</summary>
        public int HitHand(HandIn h, float speed)
        {
            int np = HandPts(h), n = 0; var v = h.vel;
            // 集装箱：不再限制只能打最上层，打到任意一只连同上方整摞一起轰飞
            for (int i = 0; i < np && n == 0; i++)
                foreach (var b in boxes) if (!b.gone && b.t && InBox(b, pts[i], 0.018f)) { n += KnockStack(b, v, pts[i]); break; }
            foreach (var c in cranes)
            {
                if (c.gone || c.down || c.fallT >= 0 || c.cd > Time.time) continue;
                var bb = c.r.bounds; bb.Expand(0.045f);
                for (int i = 0; i < np; i++) if (bb.Contains(pts[i])) { HitCrane(c, pts[i], v, 1); n++; break; }
            }
            for (int i = 0; i < np; i++) n += HitBoats(pts[i], v, 0.028f, 2, true);
            foreach (var mo in moored)
            {
                if (mo.sinkT >= 0 || mo.rockT >= 0 && mo.rockT < 0.45f) continue;
                for (int i = 0; i < np; i++) if (InMesh(mo.t, mo.t.GetComponent<MeshFilter>().sharedMesh, pts[i], 0.035f)) { HitMoored(mo, pts[i], 1); n++; break; }
            }
            return n;
        }

        /// <summary>扔过来的东西砸到 / 震波：p 周围 r 内。dmg 是对岸桥/货轮的伤害（扔中 2 格一击倒/沉，震波 1 格）</summary>
        public int HitPoint(Vector3 p, Vector3 v, float r, int dmg, int maxBoxes = 2)
        {
            int n = 0, nb = 0;
            foreach (var b in boxes)
            {
                if (nb >= maxBoxes) break;
                if (b.gone || !b.t) continue;
                var q = Quaternion.Inverse(b.r0) * (p - b.c0); var he = b.size * 0.5f;
                var o = new Vector3(Mathf.Max(0, Mathf.Abs(q.x) - he.x), Mathf.Max(0, Mathf.Abs(q.y) - he.y), Mathf.Max(0, Mathf.Abs(q.z) - he.z));
                if (o.magnitude < r + 0.012f) { n += KnockStack(b, v.sqrMagnitude > 1e-4f ? v : (b.c0 - p).normalized * 0.4f, b.c0); nb++; }
            }
            foreach (var c in cranes)
            {
                if (c.gone || c.down || c.fallT >= 0 || c.cd > Time.time) continue;
                var bb = c.r.bounds; bb.Expand(r + 0.025f);
                if (bb.Contains(p)) { HitCrane(c, bb.ClosestPoint(p), v, dmg); n++; }
            }
            n += HitBoats(p, v, r + 0.02f, 3, true);
            foreach (var mo in moored) if (mo.sinkT < 0 && (mo.rockT < 0 || mo.rockT > 0.45f) && InMesh(mo.t, mo.t.GetComponent<MeshFilter>().sharedMesh, p, r + 0.025f)) { HitMoored(mo, p, dmg); n++; }
            return n;
        }

        /// <summary>12-17 范围伤害（连锁 / 震地 / 爆炸）：c 周围 r 内的岸桥/货轮挨 dmg、集装箱整摞掀飞、海面船击沉</summary>
        public int HitArea(Vector3 c, float r, int dmg)
        {
            int n = 0, nb = 0;
            foreach (var b in boxes)
            {
                if (nb >= 3) break;
                if (b.gone || !b.t) continue;
                var d = b.c0 - c; d.y = 0; if (d.magnitude > r) continue;
                n += KnockStack(b, (d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward) * 0.35f + Vector3.up * 0.2f, b.c0); nb++;
            }
            foreach (var cr in cranes)
            {
                if (cr.gone || cr.down || cr.fallT >= 0) continue;
                var q = cr.r.bounds.ClosestPoint(c); if ((q - c).magnitude > r) continue;
                cr.cd = 0; HitCrane(cr, q, q - c, dmg); n++;
            }
            n += HitBoats(c, Vector3.zero, r, 3, true);
            foreach (var mo in moored)
            {
                if (mo.sinkT >= 0) continue;
                var q = mo.r.bounds.ClosestPoint(c); if ((q - c).magnitude > r) continue;
                HitMoored(mo, q, dmg); n++;
            }
            return n;
        }
        /// <summary>12-17 大招光束扫到：岸桥直接倒、货轮直接击沉、沿线集装箱整摞掀飞</summary>
        public bool HitBeam(Vector3 a, Vector3 b)
        {
            bool any = false; var ray = new Ray(a, b - a); float L = Vector3.Distance(a, b);
            foreach (var cr in cranes)
            {
                if (cr.gone || cr.down || cr.fallT >= 0) continue;
                if (cr.r.bounds.IntersectRay(ray, out float t) && t < L) { cr.cd = 0; HitCrane(cr, ray.GetPoint(t), b - a, 99); any = true; }
            }
            foreach (var mo in moored)
            {
                if (mo.sinkT >= 0) continue;
                if (mo.r.bounds.IntersectRay(ray, out float t) && t < L) { HitMoored(mo, ray.GetPoint(t), 99); any = true; }
            }
            int nb = 0;
            foreach (var bx in boxes)
            {
                if (nb >= 3 || bx.gone || !bx.t) continue;
                var bb = new Bounds(bx.c0, bx.size + Vector3.one * 0.025f);
                if (bb.IntersectRay(ray, out float t) && t < L) { KnockStack(bx, (b - a).normalized * 0.4f, bx.c0); nb++; any = true; }
            }
            return any;
        }

        void KnockBox(Box b, Vector3 v, Vector3 at)
        {
            b.gone = true; if (b.hint) b.hint.gameObject.SetActive(false);
            var r = b.t.GetComponent<MeshRenderer>();
            if (builder != null) builder.DetachPart(r);
            b.t.SetPositionAndRotation(b.p0, b.r0);
            b.t.SetParent(transform, true);
            // 12-18 集装箱受击不再凭空消失：翻滚砸落并保留为歪斜焦黑的废弃集装箱废墟（控上限 18 只稳性能）
            if (r)
            {
                wreckMpb ??= new MaterialPropertyBlock();
                r.GetPropertyBlock(wreckMpb);
                if (r.sharedMaterial && r.sharedMaterial.HasProperty("_BaseColor"))
                {
                    var oc = r.sharedMaterial.GetColor("_BaseColor");
                    wreckMpb.SetColor("_BaseColor", new Color(oc.r * 0.45f, oc.g * 0.43f, oc.b * 0.44f, oc.a));
                }
                r.SetPropertyBlock(wreckMpb);
            }
            var f = Flat(v); if (f.magnitude > 0.35f) f = f.normalized * 0.35f;
            float gy = view && view.game != null && view.game.city.zones.Count > 0 ? view.game.city.zones[0].origin.y : waterY;
            wreckBoxes.Add(new WreckBox
            {
                t = b.t, vel = f * 0.55f + Vector3.up * 0.14f, spin = Random.insideUnitSphere * 6.5f,
                s0 = b.t.localScale, floor = gy + b.size.y * 0.36f, gy = gy,
                worldRad = Mathf.Max(b.size.x, b.size.z) * 0.55f, smokeT = 2.8f
            });
            while (wreckBoxes.Count > WreckBoxMax) { if (wreckBoxes[0].t) Destroy(wreckBoxes[0].t.gameObject); wreckBoxes.RemoveAt(0); }
            if (view) { view.Sparks(at, 7, new Color(1f, 0.8f, 0.45f), 0.22f); view.AddDust(at, 0.028f); }
            MonsterAudio.Play("sfx_clang", at, 0.55f, Random.Range(0.55f, 0.7f));
        }

        /// <summary>12-20 玩家抓起再扔出的集装箱落地绝不消失：落海则溅水花涟漪沉水，落陆地则压缩压扁熏黑并防穿模留存地面</summary>
        public void KeepDroppedContainer(Transform t)
        {
            if (!t) return;
            var z = view && view.game != null && view.game.city.zones.Count > 0 ? view.game.city.zones[0] : null;
            float gy = z != null ? z.origin.y : waterY;
            if (view && z != null && view.IsOverWater(z, t.position))
            {
                view.Splash(new Vector3(t.position.x, waterY, t.position.z), 0.065f * cityK);
                MonsterAudio.Play("sfx_splash", t.position, 0.7f, 0.9f);
                Destroy(t.gameObject);
                return;
            }
            t.SetParent(transform, true);
            var r = t.GetComponentInChildren<MeshRenderer>();
            if (r) r.enabled = true;
            float sy = r ? Mathf.Max(0.014f, r.bounds.size.y) : 0.022f;
            float wr = r ? Mathf.Max(r.bounds.size.x, r.bounds.size.z) * 0.55f : 0.045f * cityK;
            wreckBoxes.Add(new WreckBox
            {
                t = t, vel = Vector3.down * 0.25f, spin = Random.insideUnitSphere * 2f,
                s0 = t.localScale, floor = gy + sy * 0.30f, gy = gy, worldRad = wr, smokeT = 2.4f
            });
            while (wreckBoxes.Count > WreckBoxMax) { if (wreckBoxes[0].t) Destroy(wreckBoxes[0].t.gameObject); wreckBoxes.RemoveAt(0); }
        }

        void HitCrane(Crane c, Vector3 at, Vector3 v, int dmg)
        {
            if (!c.detached && builder != null) { builder.DetachPart(c.r); c.detached = true; }
            c.hp -= dmg; c.cd = Time.time + 0.3f;
            var f = Flat(v); if (f.sqrMagnitude < 1e-6f) f = seaDir;
            c.axis = Vector3.Cross(Vector3.up, f.normalized);
            c.shakeT = 0; c.beacon.flick = Time.time;
            if (view) { view.Sparks(at, 10, new Color(1f, 0.75f, 0.35f), 0.3f); view.Shake(0.25f); view.HitStop(0.05f); }
            MonsterAudio.Play("sfx_clang", at, 0.7f, Random.Range(0.45f, 0.55f));
            if (c.hp <= 0)
            {
                c.fallT = 0; c.shakeT = -1; c.axis = Vector3.Cross(Vector3.up, seaDir);
                MonsterAudio.Play("sfx_creak", at, 0.9f, 0.55f);   // 先吱呀一声往海那边歪
                // 倒的方向（往海里）沿线放推不走的路障：船道上的船停下等，等它沉下去再撤
                var basePt = c.p0 + seaDir * c.foot;
                for (float d = c.foot; d < c.height; d += 0.03f * cityK)
                {
                    var o = new GameObject("CraneWreckBlock").transform; o.SetParent(transform, true); o.position = basePt + seaDir * d;
                    var ob = new Traffic.Obstacle { t = o, r = 0.025f * cityK, fixedObs = true }; c.obs.Add(ob); Traffic.Obstacles.Add(ob);
                }
            }
        }

        int HitBoats(Vector3 p, Vector3 v, float pad, int max, bool sinkable = false)
        {
            int n = 0;
            foreach (var tr in boats)
            {
                if (!tr) continue;
                foreach (var L in tr.lanes) foreach (var c in L.cars)
                {
                    if (n >= max) return n;
                    if (c.hidden || !c.t || c.t.localScale.x < 0.9f || c.kickT >= 0) continue;
                    var mf = c.t.GetComponent<MeshFilter>(); if (!mf || !InMesh(c.t, mf.sharedMesh, p, pad)) continue;
                    // 12-18 巨型海面邮轮/货轮不许一击压扁或秒沉：先承受重击晃动冒黑烟，累计 2 次重击才进水倾斜缓缓沉没
                    int hits = boatDmg.GetValueOrDefault(c) + 1;
                    boatDmg[c] = hits;
                    if (sinkable && hits >= 2 && tr.TryTakeWhere(x => x == c, out var mesh, out var mat, out var mtx))
                    {
                        boatDmg.Remove(c);
                        var sg = new GameObject("SinkingBoat").transform; sg.SetParent(transform, true);
                        sg.SetPositionAndRotation(mtx.GetColumn(3), mtx.rotation); sg.localScale = mtx.lossyScale;
                        sg.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var mr = sg.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        sinkingBoats.Add(new SinkBoat { t = sg, p0 = sg.position, r0 = sg.rotation, h = Mathf.Max(0.03f, mr.bounds.size.y) });
                        if (view) { view.Splash(new Vector3(p.x, waterY, p.z), 0.08f * tr.scale); view.Sparks(p, 12, new Color(1f, 0.72f, 0.32f), 0.30f); view.Shake(0.32f); }
                        MonsterAudio.Play("sfx_splash", p, 0.8f, 0.8f);
                        MonsterAudio.Play("sfx_clang", p, 0.6f, 0.55f);
                        n++;
                        continue;
                    }
                    var side = Vector3.Cross(Vector3.up, c.t.forward).normalized;
                    var f = Flat(v); float sg2 = f.sqrMagnitude > 1e-4f ? Mathf.Sign(Vector3.Dot(f, side)) : Mathf.Sign(Vector3.Dot(seaDir, side));
                    Traffic.Kick(c, side * sg2 * 0.022f * tr.scale, 3.6f);
                    if (view) { view.Splash(new Vector3(p.x, waterY, p.z), 0.045f * tr.scale); view.Sparks(p, 8, new Color(1f, 0.75f, 0.35f), 0.25f); view.AddDust(p + Vector3.up * 0.015f, 0.025f); }
                    MonsterAudio.Play("sfx_splash_s", p, 0.65f, Random.Range(0.85f, 1.05f));
                    MonsterAudio.Play("sfx_clang", p, 0.45f, 0.55f);
                    n++;
                }
            }
            return n;
        }

        void HitMoored(Moored mo, Vector3 at, int dmg)
        {
            if (!mo.detached && builder != null) { builder.DetachPart(mo.r); mo.detached = true; }
            mo.hp -= dmg;
            mo.rockT = 0;
            // 巨型靠港货轮每次受击渐进产生破损倾角并冒黑烟，第 3 击起火缓缓沉没，绝不一下压扁
            mo.dmgTilt = Mathf.Clamp((3 - mo.hp) * 5.5f, 0f, 14f);
            if (view)
            {
                view.Splash(new Vector3(at.x, waterY, at.z), (mo.hp <= 0 ? 0.12f : 0.06f) * cityK);
                view.Sparks(at, mo.hp <= 0 ? 18 : 10, new Color(1f, 0.75f, 0.35f), 0.35f);
                view.AddDust(at + Vector3.up * 0.02f, 0.04f);
                view.Shake(mo.hp <= 0 ? 0.55f : 0.25f);
            }
            MonsterAudio.Play(mo.hp <= 0 ? "sfx_splash" : "sfx_splash_s", at, 0.85f, 0.75f);
            MonsterAudio.Play("sfx_clang", at, 0.65f, 0.45f);
            if (mo.hp <= 0 && mo.sinkT < 0)
            {
                mo.sinkT = 0;
                MonsterAudio.Play("sfx_creak", at, 0.85f, 0.55f);
            }
        }

        void UpdateHits(float dt)
        {
            foreach (var c in cranes)
            {
                if (c.gone) continue;
                if (c.shakeT >= 0)
                {
                    c.shakeT += dt; float ang = Mathf.Sin(c.shakeT * 24) * 2.4f * Mathf.Exp(-c.shakeT * 5);
                    c.t.rotation = Quaternion.AngleAxis(ang, c.axis) * c.r0;
                    if (c.shakeT > 1.2f) { c.shakeT = -1; c.t.rotation = c.r0; }
                }
                if (c.fallT < 0) continue;
                float T = c.fallT += dt, a;
                const float Lean = 0.8f, Fall = 1.3f, Sink = 3.5f;
                if (T < Lean) a = 5 * Mathf.SmoothStep(0, 1, T / Lean) + Mathf.Sin(T * 30) * 0.6f;   // 吱呀着歪过去
                else { float u = Mathf.Clamp01((T - Lean) / Fall); a = 5 + 80 * u * u; }               // 越倒越快
                var pivot = c.p0 + seaDir * c.foot;                                                   // 绕海侧那排腿的底倒
                var R = Quaternion.AngleAxis(a, c.axis);
                var pos = pivot + R * (c.p0 - pivot);
                if (T >= Lean + Fall && !c.down)
                {
                    c.down = true;
                    c.t.SetPositionAndRotation(pos, R * c.r0); c.sinkBy = c.r.bounds.max.y - waterY + 0.01f * cityK;   // 倒下后最高处（翘起来的后伸臂）也要整个沉到水面以下，再藏起来
                    // 砸进海里：沿倒下的那条线一排水花 + 震屏 + 顿帧
                    for (float k = 0.4f; k <= 1.001f; k += 0.3f)
                    {
                        var q = pivot + seaDir * (c.height * k); q.y = waterY;
                        view?.Splash(q, (0.05f + 0.07f * k) * cityK);
                    }
                    view?.Shake(0.7f); view?.HitStop(0.08f);
                    MonsterAudio.Play("sfx_splash", pivot + seaDir * c.height * 0.6f, 1f, 0.8f);
                    MonsterAudio.Play("sfx_clang", pivot, 0.8f, 0.4f);
                    // 12-20 收紧岸桥倒塌爆炸与连锁波及范围（仅精准砸中倒塌正前方的货轮与小范围浪涌，不再夸张炸翻半个码头）
                    var crashCenter = pivot + seaDir * (c.height * 0.55f);
                    foreach (var mo in moored)
                    {
                        if (mo.hp <= 0 || mo.sinkT >= 0 || !mo.t) continue;
                        if (Vector3.Distance(Flat(mo.t.position), Flat(crashCenter)) < 0.36f * cityK)
                            HitMoored(mo, mo.t.position + Vector3.up * 0.04f, 3);
                    }
                    if (view && view.game != null)
                    {
                        view.game.Blast(pivot + Vector3.up * 0.02f, 0.16f * cityK, 0, "crane_wave");
                        view.AddDust(pivot + Vector3.up * 0.02f, 0.065f * cityK);
                    }
                    // 被砸中的：线上的船撞开（多晃一会儿，等岸桥沉下去再回来）、靠港货轮跟着沉
                    for (float k = 0.2f; k <= 1.001f; k += 0.1f) HitBoats(pivot + seaDir * (c.height * k) + Vector3.up * 0.01f * cityK, Vector3.Cross(c.axis, Vector3.up), 0.03f * cityK, 4);
                    foreach (var mo in moored)
                    {
                        var d = mo.t.position - pivot; d.y = 0; float along = Vector3.Dot(d, seaDir), lat = Mathf.Abs(Vector3.Dot(d, c.axis));
                        if (mo.sinkT < 0 && along > 0 && along < c.height && lat < 0.08f * cityK) { if (!mo.detached && builder != null) { builder.DetachPart(mo.r); mo.detached = true; } mo.sinkT = 0; }
                    }
                }
                if (c.down) { float u = Mathf.Clamp01((T - Lean - Fall) / Sink); pos += Vector3.down * (c.sinkBy * u * u * (3 - 2 * u)); }   // 先慢后快再慢，整台沉下去
                c.t.SetPositionAndRotation(pos, R * c.r0);
                if (T > Lean + Fall + Sink)
                {
                    c.gone = true; c.r.enabled = false; if (c.beacon.g) c.beacon.g.gameObject.SetActive(false);
                    foreach (var ob in c.obs) { Traffic.Obstacles.Remove(ob); if (ob.t) Destroy(ob.t.gameObject); }
                    c.obs.Clear();
                    // 12-20 岸桥倒塌后在码头原地留下断裂钢轨底座与扭曲钢筋地基残骸（绝不凭空消失）
                    // 12-20 岸桥轨道底座在陆地岸边，强制留钢筋钢构底座残骸（forceLand=true 防被水岸误判跳过）
                    view?.AddGenericRubbleBase(c.p0, 0.085f * cityK, 0.045f * cityK, new Color(0.55f, 0.22f, 0.18f), true, true);
                }
            }
            foreach (var mo in moored)
            {
                if (mo.sinkT >= 0)
                {
                    float T = mo.sinkT += dt; if (T > 6f) { mo.r.enabled = false; continue; }
                    float k = Mathf.SmoothStep(0, 1, T / 5.5f);
                    var R = Quaternion.AngleAxis(28 * k, mo.r0 * Vector3.forward);
                    mo.t.SetPositionAndRotation(mo.p0 + Vector3.down * (mo.r.bounds.size.y * 1.15f * k), R * mo.r0);
                    mo.smokeCd -= dt;
                    if (mo.smokeCd <= 0 && T < 4.5f && view) { mo.smokeCd = 0.25f; view.AddDust(mo.t.position + Vector3.up * 0.025f, 0.035f); }
                }
                else if (mo.rockT >= 0)
                {
                    mo.rockT += dt; float ang = mo.dmgTilt + Mathf.Sin(mo.rockT * 5) * 6 * Mathf.Exp(-mo.rockT * 0.9f);
                    mo.t.SetPositionAndRotation(mo.p0 + Vector3.down * (mo.dmgTilt * 0.0005f), Quaternion.AngleAxis(ang, mo.r0 * Vector3.forward) * mo.r0);
                    mo.smokeCd -= dt;
                    if (mo.dmgTilt > 0.5f && mo.smokeCd <= 0 && view) { mo.smokeCd = 0.45f; view.FxSmoke(mo.p0 + Vector3.up * 0.03f, Vector3.up * 0.035f, 0.028f, 1.4f, new Color(0.24f, 0.23f, 0.26f)); }
                    if (mo.rockT > 5) { mo.rockT = -1; mo.t.SetPositionAndRotation(mo.p0 + Vector3.down * (mo.dmgTilt * 0.0005f), Quaternion.AngleAxis(mo.dmgTilt, mo.r0 * Vector3.forward) * mo.r0); }
                }
            }
            // 更新被打飞落地留存的废弃集装箱残骸
            for (int i = wreckBoxes.Count - 1; i >= 0; i--)
            {
                var wb = wreckBoxes[i];
                if (!wb.t) { wreckBoxes.RemoveAt(i); continue; }
                if (!wb.landed)
                {
                    wb.vel.y -= 1.6f * dt;
                    wb.t.position += wb.vel * dt;
                    wb.t.Rotate(wb.spin * dt * Mathf.Rad2Deg, Space.World);
                    if (wb.t.position.y <= wb.floor)
                    {
                        wb.landed = true;
                        // 12-20 落地防穿模分离：使用真实世界半径对已有压缩集装箱和存活堆箱做 3 轮水平推离，避免互相插进彼此体内
                        var p = wb.t.position;
                        float myR = Mathf.Max(0.028f, wb.worldRad);
                        for (int pass = 0; pass < 3; pass++)
                        {
                            foreach (var other in wreckBoxes)
                            {
                                if (other == wb || !other.landed || !other.t) continue;
                                var d = p - other.t.position; d.y = 0f;
                                float minSep = myR + Mathf.Max(0.028f, other.worldRad) + 0.008f;
                                float dist = d.magnitude;
                                if (dist < minSep)
                                {
                                    var push = dist > 1e-4f ? d / dist : new Vector3(Mathf.Cos(i * 1.7f), 0f, Mathf.Sin(i * 1.7f));
                                    p += push * (minSep - dist + 0.006f);
                                }
                            }
                            foreach (var bx in boxes)
                            {
                                if (bx.gone || !bx.t) continue;
                                var d = p - bx.t.position; d.y = 0f;
                                float minSep = myR + Mathf.Max(bx.size.x, bx.size.z) * 0.52f + 0.006f;
                                float dist = d.magnitude;
                                if (dist < minSep)
                                {
                                    var push = dist > 1e-4f ? d / dist : Vector3.right;
                                    p += push * (minSep - dist + 0.006f);
                                }
                            }
                        }
                        // 明显压扁/压缩报废形变（高度压到 44%、横纵略挤胀），先放平再用真实世界 bounds.min.y 精准贴合路面绝不埋入地底
                        wb.t.localScale = new Vector3(wb.s0.x * 1.12f, wb.s0.y * 0.44f, wb.s0.z * 1.06f);
                        var eul = wb.t.eulerAngles;
                        wb.t.rotation = Quaternion.Euler(Random.Range(-2.5f, 2.5f), eul.y, Random.Range(-3.0f, 3.0f));
                        p.y = wb.gy + 0.004f;
                        wb.t.position = p;
                        var mr = wb.t.GetComponentInChildren<MeshRenderer>();
                        if (mr)
                        {
                            mr.enabled = true;
                            float dy = (wb.gy + 0.002f) - mr.bounds.min.y;
                            p.y += dy;
                            wb.t.position = p;
                            var mp = new MaterialPropertyBlock();
                            mr.GetPropertyBlock(mp);
                            mp.SetColor("_BaseColor", new Color(0.32f, 0.31f, 0.34f, 1f));
                            mr.SetPropertyBlock(mp);
                        }
                        if (view) { view.AddDust(p, 0.032f); view.Sparks(p, 5, new Color(1f, 0.8f, 0.4f), 0.16f); }
                        MonsterAudio.Play("sfx_clang", p, 0.42f, 0.55f);
                    }
                }
                else if (wb.smokeT > 0)
                {
                    wb.smokeT -= dt;
                    if (view && Random.value < dt * 1.8f)
                        view.FxSmoke(wb.t.position + Vector3.up * 0.01f, Vector3.up * 0.03f, 0.016f, 1.0f, new Color(0.28f, 0.27f, 0.30f));
                }
            }
            for (int i = sinkingBoats.Count - 1; i >= 0; i--)
            {
                var sb = sinkingBoats[i];
                sb.age += dt;
                if (!sb.t || sb.age > 3.8f) { if (sb.t) Destroy(sb.t.gameObject); sinkingBoats.RemoveAt(i); continue; }
                float k = Mathf.SmoothStep(0, 1, sb.age / 3.6f);
                var R = Quaternion.AngleAxis(34 * k, sb.r0 * Vector3.forward) * Quaternion.AngleAxis(14 * k, sb.r0 * Vector3.right);
                sb.t.SetPositionAndRotation(sb.p0 + Vector3.down * (sb.h * 1.3f * k), R * sb.r0);
                sb.smokeCd -= dt;
                if (sb.smokeCd <= 0 && sb.age < 2.8f && view) { sb.smokeCd = 0.28f; view.AddDust(sb.t.position + Vector3.up * 0.012f, 0.022f); }
            }
        }

        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            UpdateHits(dt);
            foreach (var b in boxes)
            {
                if (b.gone || !b.t) continue;
                bool hinted = false;
                if (game != null) foreach (var gh in game.grabHint.Values) if (gh.hasProp && (gh.prop - b.c0).sqrMagnitude < 1e-6f) { hinted = true; break; }
                b.hintK = Mathf.MoveTowards(b.hintK, hinted ? 1 : 0, dt / 0.15f);
                if (b.hintK > 0)
                {
                    if (!b.hint.gameObject.activeSelf) b.hint.gameObject.SetActive(true);
                    if (!b.creaked && hinted) { b.creaked = true; MonsterAudio.Play("sfx_creak", b.c0, 0.45f, Random.Range(0.9f, 1.1f)); }
                    // 一头被勾起来一点（绕另一头的底边转），再轻轻晃
                    b.wob += dt;
                    var fwd = b.r0 * Vector3.forward; var side = b.r0 * Vector3.right;
                    var pivot = b.p0 - fwd * b.size.z * 0.5f;
                    float ang = b.hintK * (2.2f + Mathf.Sin(b.wob * 9) * 0.8f);
                    var rot = Quaternion.AngleAxis(-ang, side);
                    b.t.SetPositionAndRotation(pivot + rot * (b.p0 - pivot) + Vector3.up * 0.002f * b.hintK, rot * b.r0);
                    if (b.hintRs != null)
                    {
                        hintMpb ??= new MaterialPropertyBlock();
                        hintMpb.SetColor("_Color", HintC * (b.hintK * (0.75f + 0.25f * Mathf.Sin(now * 18))));
                        for (int ri = 0; ri < b.hintRs.Length; ri++) if (b.hintRs[ri]) b.hintRs[ri].SetPropertyBlock(hintMpb);
                    }
                }
                else if (b.hint.gameObject.activeSelf) { b.hint.gameObject.SetActive(false); b.t.SetPositionAndRotation(b.p0, b.r0); b.creaked = false; }
            }
            // 航标灯：刚亮时跳两下，之后每 1.6 秒慢闪一次（每台错开）
            foreach (var bc in beacons)
            {
                if (!bc.m) continue;
                if (bc.litAt < 0 && bc.litAt > -50) { bc.m.SetColor("_Color", BeaconOff); continue; }
                float x = now - bc.litAt;
                float k = bc.litAt > -50 && x < 0.4f ? ((x < 0.08f || x > 0.2f) ? 1 : 0.1f) : Mathf.Lerp(0.35f, 1, Mathf.Pow(0.5f + 0.5f * Mathf.Cos((now + bc.ph) * Mathf.PI * 2 / 1.6f), 6));
                if (now - bc.flick < 0.7f) k = Mathf.Repeat((now - bc.flick) * 14, 1) < 0.5f ? 1 : 0.05f;   // 被打的那下：航标灯乱闪
                bc.m.SetColor("_Color", Color.Lerp(BeaconOff, BeaconOn, k));
            }
        }

        void OnDestroy()
        {
            if (view) view.propSources.Remove(this);
            if (sharedHintMat) Destroy(sharedHintMat);
            foreach (var bc in beacons) if (bc.m) Destroy(bc.m);
            foreach (var c in cranes) foreach (var ob in c.obs) Traffic.Obstacles.Remove(ob);
        }
    }
}
