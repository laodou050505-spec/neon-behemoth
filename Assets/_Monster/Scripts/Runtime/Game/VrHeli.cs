// 12-17 第⑥步 B：开场的直升机（只在完整开场出现，不移动镜头）。
//   从右边远处沿正前方一条路飞进来（两条候选路里挑净空低的那条；飞行高度 = max(眼睛略低一点, 沿途最高的东西 + 8cm)），
//   到玩家正前方悬停、机头转过来对着玩家；探照灯从街面往上扫，扫过玩家的脸那一下视野轻微发白（眼皮遮罩的 _White）；
//   然后在街上左右来回搜；开打后往左转弯、边飞边爬升离开，飞远了自己销毁。纯演出：不是敌人，不参与碰撞和伤害。
using UnityEngine;

namespace Monster.Game
{
    public class VrHeli : MonoBehaviour
    {
        Vector3 C, R, F, U = Vector3.up, head; Transform camT; float y, hh, t0, tEnd; bool leaving; float leaveT0;
        Transform body, rotor, tail, beam; Material beamM; AudioSource src;
        readonly System.Collections.Generic.List<(Material m, int kind, Color c)> lights = new();   // kind：0 防撞灯闪、1 白色频闪双闪、2 常亮、3 探照灯灯头（跟着光束亮）
        Material Dot(Transform parent, Vector3 lp, float size, out Material m)
        {
            m = new Material(CityMaterials.GlowShader) { name = "heli_light" }; m.SetColor("_Color", Color.black);
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(g.GetComponent<Collider>()); g.name = "NavLight";
            g.transform.SetParent(parent, false); g.transform.localPosition = lp; g.transform.localScale = Vector3.one * size;
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return m;
        }
        public float White;   // 探照灯正对着眼睛的程度（0～1），VrEntry 拿去画白
        float yaw, roll, pitch; Vector3 lastP; bool first = true;

        /// <summary>搭好（闭眼期间调用）。返回 null = 没地方飞（两条路都被很高的东西挡着）</summary>
        public static VrHeli Make(CityBuilder builder, Vector3 c, Vector3 r, Vector3 f, Vector3 head, float carLen)
        {
            var pf = Resources.Load<GameObject>("Modules/military/heli"); if (!pf) return null;
            var go = new GameObject("VrOpenHeli"); var h = go.AddComponent<VrHeli>();
            h.C = c; h.R = r; h.F = f; h.head = head; h.camT = Camera.main ? Camera.main.transform : null;
            var inst = Instantiate(pf, go.transform, false).transform; inst.localRotation = Quaternion.Euler(0, 180, 0);   // 模型机头朝 −Z
            var ev = FindAnyObjectByType<EnemyView>(); var mat = ev ? ev.Mat("heli") : null;
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>()) { if (mat) mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            // 大小：机身长 = 路上轿车的 3.4 倍（真实的警用直升机约 13m、轿车约 4.5m 的三倍左右，放大一点更有压迫感）
            var b = new Bounds(inst.position, Vector3.zero); bool fst = true;
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>()) { if (fst) { b = mr.bounds; fst = false; } else b.Encapsulate(mr.bounds); }
            float len = Mathf.Max(b.size.x, b.size.z); float k = len > 1e-4f ? carLen * 3.4f / len : 1;
            go.transform.localScale = Vector3.one * k;
            inst.localPosition = -(b.center - go.transform.position);   // 根节点放在机身中心
            Transform Find(string n) { foreach (var t in inst.GetComponentsInChildren<Transform>()) if (t.name == n) return t; return null; }
            h.rotor = Find("rotor"); h.tail = Find("tail_rotor"); h.body = inst;
            float half = b.size.y * k * 0.5f, halfL = len * k * 0.5f;
            // 选路：正前方 y = 0.9 / 1.5 两条横路；沿途（x −4～3.6、路两边各 halfL + 4cm）最高的东西
            float eye = head.y - c.y, best = 99, by = 0.9f;
            var rs = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (float ry in new[] { 0.9f, 1.5f })
            {
                float top = 0;
                foreach (var rr in rs)
                {
                    if (!rr.enabled || rr.transform.IsChildOf(go.transform)) continue;
                    var bb = rr.bounds; if (bb.size.x > 2.5f || bb.size.z > 2.5f || bb.max.y < c.y + 0.03f) continue;   // 地面 / 合并的大网格不算
                    var q = bb.center - c; float qx = Vector3.Dot(q, r), qy = Vector3.Dot(q, f);
                    float ex = Mathf.Abs(Vector3.Dot(bb.extents, new Vector3(Mathf.Abs(r.x), Mathf.Abs(r.y), Mathf.Abs(r.z)))), ey = Mathf.Abs(Vector3.Dot(bb.extents, new Vector3(Mathf.Abs(f.x), Mathf.Abs(f.y), Mathf.Abs(f.z))));
                    if (qx + ex < -4f || qx - ex > 3.6f || Mathf.Abs(qy - ry) > ey + halfL + 0.04f) continue;
                    top = Mathf.Max(top, bb.max.y - c.y);
                }
                float need = Mathf.Max(eye - 0.02f, top + 0.08f + half);
                if (need < best - 0.05f) { best = need; by = ry; }
            }
            if (best > eye + 0.9f) { Destroy(go); return null; }
            h.y = by; h.hh = best;
            // 机身包围盒（根节点局部坐标 = 模型单位，原点在整机中心）：灯都按它装（旋翼伸得很宽，整机包围盒的两侧是桨尖、不是机身）
            var bodyR = Find("body") ? Find("body").GetComponent<MeshRenderer>() : null; var bb0 = bodyR ? bodyR.bounds : b;
            Vector3 bmin = bb0.min - b.center, bmax = bb0.max - b.center, bcen = bb0.center - b.center;
            // 探照灯：机头下方一盏，锥形光束（和楼顶探照灯同一个着色器）
            var sh = Shader.Find("Monster/VrBeam");
            var nose = new Vector3(0, bmin.y + 0.25f, bmax.z - 1.6f);
            if (sh)
            {
                h.beamM = new Material(sh) { name = "heli_beam" }; h.beamM.SetFloat("_K", 0);
                var bg = new GameObject("Beam"); h.beam = bg.transform; h.beam.SetParent(go.transform, false); h.beam.localPosition = nose;
                var cone = new GameObject("Cone"); cone.transform.SetParent(h.beam, false); cone.transform.localScale = new Vector3(0.13f, 0.13f, 1.6f) / k;
                cone.AddComponent<MeshFilter>().sharedMesh = VrEntry.ConeMesh();
                var cr = cone.AddComponent<MeshRenderer>(); cr.sharedMaterial = h.beamM; cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; cr.receiveShadows = false;
            }
            // 航行灯（夜里认得出是直升机，不是一团黑影）：尾梁顶红色防撞灯一闪一闪、机腹白色频闪双闪、左红右绿常亮、探照灯灯头一个亮点
            float dot = 0.55f;
            h.lights.Add((h.Dot(go.transform, new Vector3(0, bmax.y - 0.2f, bmin.z + 1.0f), dot, out var m0), 0, new Color(3.2f, 0.25f, 0.18f)));
            h.lights.Add((h.Dot(go.transform, new Vector3(0, bmin.y + 0.1f, bcen.z), dot * 1.1f, out var m1), 1, new Color(3.5f, 3.5f, 3.6f)));
            h.lights.Add((h.Dot(go.transform, new Vector3(bmin.x + 0.15f, bcen.y - 0.3f, bcen.z + 0.8f), dot * 0.8f, out var m2), 2, new Color(2.4f, 0.2f, 0.15f)));
            h.lights.Add((h.Dot(go.transform, new Vector3(bmax.x - 0.15f, bcen.y - 0.3f, bcen.z + 0.8f), dot * 0.8f, out var m3), 2, new Color(0.2f, 2.4f, 0.6f)));
            h.lights.Add((h.Dot(go.transform, nose, dot * 1.3f, out var m4), 3, new Color(2.6f, 2.8f, 3.2f)));
            // 旋翼声：跟着飞机走的 3D 声
            h.src = go.AddComponent<AudioSource>(); h.src.clip = Resources.Load<AudioClip>("Audio/loop_rotor"); h.src.loop = true; h.src.spatialBlend = 0.85f;
            h.src.rolloffMode = AudioRolloffMode.Linear; h.src.minDistance = 0.4f; h.src.maxDistance = 7f; h.src.dopplerLevel = 0; h.src.volume = 0;
            go.transform.position = h.Pos(0); h.yaw = Yaw(-r);
            go.SetActive(false);
            return h;
        }
        static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;

        /// <summary>开始飞（t0 = 睁眼那一刻的 Time.time，tEnd = 开打时刻相对 t0）</summary>
        public void Go(float t0, float tEnd) { this.t0 = t0; this.tEnd = tEnd; gameObject.SetActive(true); if (src.clip) src.Play(); }

        // 飞行路线（相对睁眼的秒数）：1.0～3.8 从右边 3.4m 外减速飞到正前方偏右 0.45m；之后悬停微晃；开打后 0.6 秒离开
        const float In0 = 1.0f, In1 = 3.8f;
        Vector3 W(float x, float yy, float h) => C + R * x + F * yy + U * h;
        Vector3 Pos(float t)
        {
            float u = Mathf.Clamp01((t - In0) / (In1 - In0)); float e = 1 - (1 - u) * (1 - u) * (1 - u);
            float x = Mathf.Lerp(3.4f, 0.45f, e), yy = y, h = hh + 0.25f * (1 - e);   // 从高处斜着压下来
            if (t > In1) { x += 0.03f * Mathf.Sin((t - In1) * 0.9f); h += 0.008f * Mathf.Sin((t - In1) * 1.7f); }
            if (leaving) { float l = t - leaveT0, a = l * l; x -= 0.32f * a; yy += 0.10f * a; h += 0.09f * a; }
            return W(x, yy, h);
        }

        void Update()
        {
            float t = Time.time - t0; if (camT) head = camT.position;   // 玩家走动 / 转头：光照向现在的眼睛
            if (!leaving && t > tEnd + 0.6f) { leaving = true; leaveT0 = t; }
            var p = Pos(t); transform.position = p;
            var v = first ? Vector3.zero : (p - lastP) / Mathf.Max(Time.deltaTime, 1e-4f); first = false; lastP = p;
            // 朝向：飞的时候机头朝前进方向、低头；悬停时慢慢转过来对着玩家
            var hv = v; hv.y = 0; float spd = hv.magnitude;
            float want = spd > 0.05f ? Yaw(hv) : Yaw(head - p);
            float ny = Mathf.MoveTowardsAngle(yaw, want, 55 * Time.deltaTime); float turn = Mathf.DeltaAngle(yaw, ny) / Mathf.Max(Time.deltaTime, 1e-4f); yaw = ny;
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(spd * 9f, 0, 14), 3 * Time.deltaTime);
            roll = Mathf.Lerp(roll, Mathf.Clamp(-turn * 0.35f, -18, 18), 3 * Time.deltaTime);
            transform.rotation = Quaternion.Euler(pitch, yaw, roll);
            if (rotor) rotor.Rotate(Vector3.up, 1400 * Time.deltaTime, Space.Self);
            if (tail) tail.Rotate(Vector3.right, 2400 * Time.deltaTime, Space.Self);
            float onK = beamM ? beamM.GetFloat("_K") : 0;
            foreach (var (m, kind, col) in lights)
            {
                float ph = Mathf.Repeat(t, 1.3f);
                float kk = kind == 0 ? (Mathf.Repeat(t, 1.1f) < 0.12f ? 1 : 0) : kind == 1 ? (ph < 0.05f || (ph > 0.16f && ph < 0.21f) ? 1 : 0) : kind == 2 ? 1 : Mathf.Clamp01(onK * 1.3f);
                m.SetColor("_Color", col * kk);
            }
            // 探照灯指向：飞进来时照前方街面 → 3.9～4.8 秒从脚下的街面往上扫过玩家的脸 → 之后在街上左右搜 → 离开时熄掉
            if (beam)
            {
                Vector3 aim; float s = t - In1;
                if (t < In1 + 0.1f) aim = p + (transform.forward * 0.9f - U * 0.85f);
                else if (s < 1.4f)
                {
                    // 脚下街面 → 慢慢横扫过脸（这 0.35 秒发白）→ 往玩家右侧低处带过去（原来一路往上抬，扫完在天上变成一个倒扣的大光锥）
                    var A = W(0, 0.25f, 0); var H0 = head - U * 0.1f - R * 0.06f; var H1 = head + U * 0.1f + R * 0.06f; var B = head + R * 0.7f - U * 0.3f;   // H0→H1 的中点正穿过眼睛
                    aim = s < 0.6f ? Vector3.Lerp(A, H0, Mathf.SmoothStep(0, 1, (s - 0.1f) / 0.5f))
                        : s < 0.95f ? Vector3.Lerp(H0, H1, (s - 0.6f) / 0.35f)
                        : Vector3.Lerp(H1, B, Mathf.SmoothStep(0, 1, (s - 0.95f) / 0.45f));
                }
                else
                {
                    float a = (s - 1.4f) * 0.55f; aim = W(Mathf.Sin(a) * 1.3f, 0.55f + 0.35f * Mathf.Sin(a * 0.7f + 1), 0);
                    aim = Vector3.Lerp(head + R * 0.7f - U * 0.3f, aim, Mathf.SmoothStep(0, 1, (s - 1.4f) / 0.8f));   // 从扫完的地方接上，不跳
                }
                var d = aim - beam.position; if (d.sqrMagnitude > 1e-6f) beam.rotation = Quaternion.LookRotation(d.normalized, U);
                float on = Mathf.Clamp01((t - In0 - 0.3f) / 0.4f) * (leaving ? 1 - Mathf.Clamp01((t - leaveT0 - 0.8f) / 0.8f) : 1);
                beamM.SetFloat("_K", on * 0.85f);
                // 对着眼睛：光轴和“灯 → 眼睛”夹角在光锥半角（约 4.6°）的 1.3 倍以内开始发白，正对时 0.45
                var toEye = head - beam.position; float ang = Vector3.Angle(beam.forward, toEye), halfA = Mathf.Atan(0.13f / 1.6f) * Mathf.Rad2Deg;
                White = on * 0.45f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(halfA * 1.3f, halfA * 0.35f, ang));
            }
            if (src) src.volume = MonsterAudio.SfxVol * 0.55f * Mathf.Clamp01((t + 0.5f) / 1.5f) * (leaving ? 1 - Mathf.Clamp01((t - leaveT0 - 3.5f) / 2.5f) : 1);
            if (leaving && t - leaveT0 > 6.5f) Destroy(gameObject);
        }
        void OnDestroy() { if (beamM) Destroy(beamM); foreach (var l in lights) if (l.m) Destroy(l.m); White = 0; }
    }
}
