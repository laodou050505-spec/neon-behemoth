// 12-12 VR 2-1 霓虹码头：集装箱当弹药（设计见 Docs/02_全境沉浸_关卡与进场设计.md，概念图 19_全境沉浸_霓虹港湾）
//   · 能抓的：堆场（CityStreets.BuildContainerYards）和码头边（BuildHarbor）上所有叫 "Container" 的箱子，但只有一摞最上面那只（下面的被压着，抽不出来）
//   · 抓的过程（凡事要有过程）：手伸近、快合上（MonsterGame.grabHint 预选了它）→ 箱子一头被勾起来一点、轻轻晃，套一圈青白描边，响一声钢的吱呀；
//     手一合 → “哐”地脱离箱堆；之后跟手 / 飞出去 / 落地变残骸走民用车那一套（GameView.propSources），扔中电站扣护甲（MonsterGame.ToppleAt 的 "thrown"）
//   · 岸桥顶上的航标灯：开场（VrOpenings "docks"）一台接一台亮起来，之后慢慢闪
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrDocks : MonoBehaviour, GameView.IPropSource
    {
        class Box
        {
            public Transform t, hint; public Vector3 c0, p0, size; public Quaternion r0; public Material hintMat;
            public float hintK, wob; public bool gone, creaked;
        }
        class Beacon { public Material m; public Vector3 p; public float litAt = -1, ph; }
        readonly List<Box> boxes = new(); readonly List<Beacon> beacons = new();
        GameView view; MonsterGame game;
        static readonly Color HintC = new(0.55f, 1f, 0.95f), BeaconOn = new(2.4f, 0.25f, 0.2f), BeaconOff = new(0.12f, 0.03f, 0.03f);

        public int Count => boxes.Count;
        public int Grabbable { get { int n = 0; foreach (var b in boxes) if (!b.gone && Top(b)) n++; return n; } }

        public static VrDocks Build(CityBuilder builder, GameView view, bool lit)
        {
            var go = new GameObject("VrDocks"); go.transform.SetParent(builder.root, true);
            var m = go.AddComponent<VrDocks>(); m.view = view; m.game = view ? view.game : null;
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
                    var top = r.bounds.center + Vector3.up * r.bounds.extents.y;
                    var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = "CraneBeacon";
                    g.transform.SetParent(go.transform, true); g.transform.position = top + Vector3.up * 0.006f; g.transform.localScale = Vector3.one * 0.012f;
                    var bm = new Material(CityMaterials.GlowShader) { name = "crane_beacon" }; bm.SetColor("_Color", lit ? BeaconOn : BeaconOff);
                    var gr = g.GetComponent<MeshRenderer>(); gr.sharedMaterial = bm; gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    m.beacons.Add(new Beacon { m = bm, p = top, litAt = lit ? -99 : -1, ph = m.beacons.Count * 0.37f });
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

        // 描边：沿箱子十二条棱各一根细亮条（局部坐标，跟着箱子晃）
        void MakeHint(Box b, Bounds lb)
        {
            var h = new GameObject("Hint").transform; h.SetParent(b.t, false); b.hint = h;
            var mat = new Material(CityMaterials.GlowShader) { name = "container_hint" }; mat.SetColor("_Color", HintC); b.hintMat = mat;
            var sc = b.t.lossyScale; float tk = 0.0022f;   // 世界尺寸 2.2mm
            var tl = new Vector3(tk / Mathf.Max(1e-5f, sc.x), tk / Mathf.Max(1e-5f, sc.y), tk / Mathf.Max(1e-5f, sc.z));
            var e = lb.extents + tl * 0.6f; var c = lb.center;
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
                        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    }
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
            b.t.SetPositionAndRotation(b.p0 + Vector3.up * 0.004f, b.r0);
            MonsterAudio.Play("sfx_clang", b.c0, 0.5f, 0.62f);   // 钢箱脱离箱堆：低沉的“哐”
            if (view) view.Sparks(b.c0 - Vector3.up * b.size.y * 0.5f, 5, new Color(1f, 0.82f, 0.45f), 0.15f);
            return b.t;
        }

        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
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
                    b.hintMat.SetColor("_Color", HintC * (b.hintK * (0.75f + 0.25f * Mathf.Sin(now * 18))));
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
                bc.m.SetColor("_Color", Color.Lerp(BeaconOff, BeaconOn, k));
            }
        }

        void OnDestroy()
        {
            if (view) view.propSources.Remove(this);
            foreach (var b in boxes) if (b.hintMat) Destroy(b.hintMat);
            foreach (var bc in beacons) if (bc.m) Destroy(bc.m);
        }
    }
}
