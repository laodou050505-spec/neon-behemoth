// 巨兽之手 v3（11-10 用户：原来用圆管 + 圆球每帧搭的手粗糙、难看、没有力量感 → 换成一只完整的带骨骼的怪兽手；
// 第二轮：不要手臂只要手；手指弯曲像被挤压、指甲跑到指腹 → 骨头朝向改成沿指链逐节传递）。
// 模型：Resources/Hand/monster_hand_R|L（Tools/blender_hand.py），着色器 Monster/MonsterHand。
// 驱动：骨骼 J{k} 和 PICO / OpenXR 的 26 个关节一一对应，每帧把每根骨头摆到真手关节上：
//   位置 = 关节；朝前 = 指向下一节关节；“朝上（指背）”= 从掌骨开始沿指链逐节传递（每节只在上一节的基础上转“弯曲”那一下）。
//   原来每节都直接用手背法线当“朝上”，手指弯到快 90° 时骨头方向和它几乎平行 → 朝向算不准、骨头突然拧转，指甲翻到指腹、指节像被挤扁。
// 绑定姿势下每根骨头的朝向偏差启动时按同样的算法算一次（和导入时坐标轴怎么转无关）。
// 着色器参数：_Rage（点亮手腕环 → 手背沟 → 爪环）、_Hp（手背四条甲片 = 四格体力，掉一格烧黑一条）、_Hurt（受伤闪红）。
using UnityEngine;

namespace Monster.Game
{
    public class HandView : MonoBehaviour
    {
        public MonsterInput input; public MonsterGame game;
        /// <summary>编辑器 / 截图：直接给关节（世界坐标）</summary>
        public Vector3[] debugL, debugR; public float[] debugRadL, debugRadR;
        public float debugRage = 0.4f, debugHp = 1;
        /// <summary>12-09 示范手：换半透明全息着色器（Monster/HandGhost），ghostAlpha 控制淡入淡出</summary>
        public bool ghost; public float ghostAlpha = 1;

        class Rig
        {
            public GameObject go; public SkinnedMeshRenderer smr;
            public readonly Transform[] bone = new Transform[26];
            public readonly Quaternion[] off = new Quaternion[26];
            public bool right;
        }
        readonly Rig[] rigs = new Rig[2];   // 0 = 左手, 1 = 右手
        Material mat; MaterialPropertyBlock mpb;
        float lastHp = -1, hurt;
        readonly float[] flash = new float[2];
        readonly float[] strain = new float[2];
        /// <summary>12-09 认出手势：这只手（both = 两只）的霓虹纹亮一下</summary>
        public void Flash(string side) { if (side != "right") flash[0] = 1; if (side != "left") flash[1] = 1; }
        /// <summary>12-18 视听代偿触觉：拔楼蓄力/连拆升温/徒手拍弹灼烧时，推动双爪能量纹路剧烈脉动</summary>
        public void Surge(string side, float power)
        {
            power = Mathf.Clamp01(power);
            if (side != "right") { strain[0] = Mathf.Max(strain[0], power); flash[0] = Mathf.Max(flash[0], power * 0.85f); }
            if (side != "left") { strain[1] = Mathf.Max(strain[1], power); flash[1] = Mathf.Max(flash[1], power * 0.85f); }
        }
        /// <summary>返回指定手掌中心的世界坐标（供粒子/等离子电弧附着）</summary>
        public bool TryPalmWorld(bool right, out Vector3 p)
        {
            var r = rigs[right ? 1 : 0];
            if (r != null && r.go && r.go.activeInHierarchy && r.bone[12]) { p = r.bone[12].position; return true; }
            p = default; return false;
        }
        bool ready;
        readonly Quaternion[] frame = new Quaternion[26]; readonly bool[] has = new bool[26];
        readonly Vector3[] Q = new Vector3[26]; const float FingerStretch = 1.12f;

        // 指链：拇指 掌骨根→近→远→尖；四指 掌骨根→掌指→中→远→尖
        static readonly int[][] Chains =
        {
            new[] { 2, 3, 4, 5 },
            new[] { 6, 7, 8, 9, 10 }, new[] { 11, 12, 13, 14, 15 }, new[] { 16, 17, 18, 19, 20 }, new[] { 21, 22, 23, 24, 25 },
        };

        void Start() { Init(); if (input) input.LateHands += OnLateHands; }
        void OnDestroy() { if (input) input.LateHands -= OnLateHands; }
        /// <summary>12-09：渲染前输入层又读了一次关节 → 按新关节再摆一次手（画面上的手少落后一帧）</summary>
        void OnLateHands()
        {
            if (!ready || hidden || !input || !input.Active) return;
            float rage = game != null ? Mathf.Clamp01(game.rage / Cfg.RageMax) : debugRage;
            float hp = game != null ? game.hp / Cfg.HpMax : debugHp;
            Pose(rigs[0], input.left.present ? input.jointsL : null, rage, hp);
            Pose(rigs[1], input.right.present ? input.jointsR : null, rage, hp);
        }

        void Init()
        {
            if (ready) return;
            mat = new Material(Shader.Find(ghost ? "Monster/HandGhost" : "Monster/MonsterHand")) { name = ghost ? "demoHand" : "monsterHand" };
            mpb = new MaterialPropertyBlock();
            foreach (var n in new[] { "L", "R" })
            {
                var pf = Resources.Load<GameObject>("Hand/monster_hand_" + n);
                if (!pf) { Debug.LogWarning("[怪兽] 没找到巨兽之手模型 Hand/monster_hand_" + n); continue; }
                var r = Bind(Instantiate(pf));
                if (r != null) rigs[r.right ? 1 : 0] = r;   // 按模型实际的左右
            }
            ready = true;
        }

        Rig Bind(GameObject go)
        {
            go.name = "MonsterHand"; go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            var r = new Rig { go = go, smr = go.GetComponentInChildren<SkinnedMeshRenderer>() };
            if (!r.smr) { Destroy(go); return null; }
            r.smr.sharedMaterial = mat; r.smr.updateWhenOffscreen = true;
            r.smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.smr.receiveShadows = false;
            foreach (var b in r.smr.bones)
                if (b && b.name.Length > 1 && b.name[0] == 'J' && int.TryParse(b.name.Substring(1), out var k) && k >= 0 && k < 26) r.bone[k] = b;
            var P = new Vector3[26];
            for (int k = 0; k < 26; k++) if (r.bone[k]) P[k] = r.bone[k].position;
            if (!r.bone[1] || !r.bone[7] || !r.bone[22] || !r.bone[12]) { Destroy(go); return null; }
            // 模型是哪只手：绑定姿势里手背朝上（+Y），右手的“小指 − 食指 × 中指 − 腕”指向掌心
            r.right = Vector3.Dot(Vector3.Cross(P[22] - P[7], P[12] - P[1]), Vector3.up) < 0;
            Frames(P, r.right);
            for (int k = 0; k < 26; k++) r.off[k] = r.bone[k] && has[k] ? Quaternion.Inverse(frame[k]) * r.bone[k].rotation : Quaternion.identity;
            go.SetActive(false);
            return r;
        }

        static Vector3 Back(Vector3[] P, bool right)
        {
            var c = Vector3.Cross(P[22] - P[7], P[12] - P[1]);
            return (right ? -c : c).normalized;
        }

        /// <summary>算每根骨头的朝向：腕 = 指向中指掌指关节、手背朝上；每条指链从掌骨开始用手背当“朝上”，往下每节按“上一节方向 → 这一节方向”的最小旋转传递</summary>
        void Frames(Vector3[] P, bool right)
        {
            for (int k = 0; k < 26; k++) has[k] = false;
            var back = Back(P, right);
            var d1 = P[12] - P[1];
            if (d1.sqrMagnitude > 1e-10f) { frame[1] = Quaternion.LookRotation(d1.normalized, back); has[1] = true; }
            foreach (var ch in Chains)
            {
                Vector3 prev = Vector3.zero, up = back;
                for (int i = 0; i < ch.Length; i++)
                {
                    int k = ch[i];
                    var d = i < ch.Length - 1 ? P[ch[i + 1]] - P[k] : P[k] - P[ch[i - 1]];
                    if (d.sqrMagnitude < 1e-10f) { if (i > 0 && has[ch[i - 1]]) { frame[k] = frame[ch[i - 1]]; has[k] = true; } continue; }
                    d.Normalize();
                    if (i == 0) up = Vector3.ProjectOnPlane(back, d);
                    else up = Quaternion.FromToRotation(prev, d) * up;
                    up = Vector3.ProjectOnPlane(up, d);
                    if (up.sqrMagnitude < 1e-8f) up = Vector3.ProjectOnPlane(back, d);
                    frame[k] = Quaternion.LookRotation(d, up.normalized); has[k] = true;
                    prev = d;
                }
            }
        }

        /// <summary>加载期间不画手（11-12 用户：手一出来就定住 —— 加载卡顿时手跟不上真手）</summary>
        public bool hidden;
        void LateUpdate()
        {
            if (!ready) Init();
            if (hidden) { foreach (var r0 in rigs) if (r0 != null && r0.go.activeSelf) r0.go.SetActive(false); return; }
            float rage = game != null ? Mathf.Clamp01(game.rage / Cfg.RageMax) : debugRage;
            float hp = game != null ? game.hp / Cfg.HpMax : debugHp;
            if (game != null && lastHp >= 0 && hp < lastHp - 0.001f) hurt = 1;
            lastHp = hp; hurt = Mathf.Max(0, hurt - Time.deltaTime * 4);
            for (int k = 0; k < 2; k++)
            {
                flash[k] = Mathf.Max(0, flash[k] - Time.deltaTime * 4f);
                strain[k] = Mathf.Max(0, strain[k] - Time.deltaTime * 2.2f);
            }
            Vector3[] jl = debugL, jr = debugR;
            if (input && input.Active) { jl = input.left.present ? input.jointsL : null; jr = input.right.present ? input.jointsR : null; }
            Pose(rigs[0], jl, rage, hp);
            Pose(rigs[1], jr, rage, hp);
        }

        void Pose(Rig r, Vector3[] P, float rage, float hp)
        {
            if (r == null) return;
            bool on = P != null && P.Length >= 26;
            if (r.go.activeSelf != on) r.go.SetActive(on);
            if (!on) return;
            // 11-11 用户：手指再长一点 —— 每根手指从掌指关节（拇指从近节根）往外按 1.12 倍拉长（只拉显示，抓取判定仍按真手）
            for (int k = 0; k < 26; k++) Q[k] = P[k];
            foreach (var ch in Chains)
            {
                int root = ch[1];
                for (int i = 2; i < ch.Length; i++) Q[ch[i]] = P[root] + (P[ch[i]] - P[root]) * FingerStretch;
            }
            Grip(r);
            Frames(Q, r.right);
            for (int k = 0; k < 26; k++)
            {
                var b = r.bone[k]; if (!b || !has[k]) continue;
                b.SetPositionAndRotation(Q[k], frame[k] * r.off[k]);
            }
            r.smr.GetPropertyBlock(mpb);
            int idx = r.right ? 1 : 0;
            // 满怒时双掌随节拍自然脉动发光；连拆花式高热（styleHeat）或拔楼蓄力时爪纹升温，实物化反馈不弹塑料 UI
            float heatBoost = game != null ? Mathf.Clamp01((game.stars - 1) * 0.08f + game.styleHeat * 0.58f) : 0f;
            float fullPulse = rage >= 0.99f ? (0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.time * 9f))) : 0f;
            float f = Mathf.Clamp01(flash[idx] * flash[idx] + strain[idx] * 0.65f + fullPulse * 0.55f + heatBoost * 0.42f);
            // 12-19 巨兽之手沉浸质感：拆楼沾染混凝土粉灰（随挥手高速自然抖落）+ 连招炽金沟槽 + 高速挥爪漫画速度线残影
            if (!ghost)
            {
                if (game != null)
                {
                    if (game.destroyed > lastDestroyed) { ash[0] = Mathf.Min(1f, ash[0] + 0.28f); ash[1] = Mathf.Min(1f, ash[1] + 0.28f); lastDestroyed = game.destroyed; }
                    else if (game.destroyed < lastDestroyed) lastDestroyed = game.destroyed;
                }
                Vector3 wp = Q[12]; // 中指指根代表掌心高速挥动点
                float dt = Mathf.Max(Time.deltaTime, 0.004f);
                if (hasPrevPos[idx])
                {
                    float spd = (wp - prevHandPos[idx]).magnitude / dt;
                    ash[idx] = Mathf.Max(0f, ash[idx] - dt * (0.14f + Mathf.Max(0f, spd - 0.5f) * 0.55f));
                    if (spd > 1.35f && Time.time > trailCd[idx] && game != null)
                    {
                        if (!gv) gv = FindAnyObjectByType<GameView>();
                        if (gv)
                        {
                            trailCd[idx] = Time.time + 0.055f;
                            var cTrail = game.styleHeat > 0.35f ? new Color(1f, 0.72f, 0.25f, 0.52f) : new Color(0.42f, 0.95f, 1f, 0.46f);
                            gv.FxStreak((wp + prevHandPos[idx]) * 0.5f, 0.011f, Mathf.Clamp((wp - prevHandPos[idx]).magnitude * 1.8f, 0.04f, 0.18f), cTrail);
                        }
                    }
                }
                prevHandPos[idx] = wp; hasPrevPos[idx] = true;
            }
            mpb.SetFloat("_Rage", rage); mpb.SetFloat("_Hp", hp); mpb.SetFloat("_Hurt", hurt);
            mpb.SetFloat("_Flash", f);
            mpb.SetFloat("_Ash", ash[idx]);
            mpb.SetFloat("_Heat", game != null ? Mathf.Clamp01(game.styleHeat) : 0f);
            mpb.SetVector("_WristPos", new Vector4(Q[1].x, Q[1].y, Q[1].z, 1f));
            if (ghost) mpb.SetFloat("_Alpha", ghostAlpha);
            r.smr.SetPropertyBlock(mpb);
        }
        readonly float[] ash = new float[2], trailCd = new float[2];
        readonly Vector3[] prevHandPos = new Vector3[2];
        readonly bool[] hasPrevPos = new bool[2];
        int lastDestroyed;

        // ── 12-09 拿楼时虚拟手贴着楼握住 ──
        // 手里拿着楼 / 车（或双手抱着）时，按它的外形盒子修手指：插进去的指节推回表面外 4mm；离表面 2.5cm 以内的指尖吸到表面上，
        // 前一节跟着挪一半、再前一节挪两成 —— 看起来是真的扣在楼上，而不是穿进楼里或者悬在旁边。只改画出来的手，判定仍按真手。
        GameView gv; const float Skin = 0.004f, SnapR = 0.025f;
        public static bool GripFix = true;   // 截图对比用
        void Grip(Rig r)
        {
            if (!GripFix || ghost || game == null || game.held.Count == 0) return;
            if (!gv) gv = FindAnyObjectByType<GameView>(); if (!gv) return;
            string side = r.right ? "right" : "left";
            Matrix4x4 m; Bounds box;
            if (!gv.HeldShape(side, out m, out box) && !gv.HeldShape("both", out m, out box)) return;
            var inv = m.inverse;
            foreach (var ch in Chains)
            {
                for (int i = 1; i < ch.Length; i++)
                {
                    int k = ch[i]; bool tip = i == ch.Length - 1;
                    var l = inv.MultiplyPoint3x4(Q[k]);
                    bool inside = box.Contains(l);
                    var surf = Surface(m, box, l, inside, out var n);
                    var target = surf + n * Skin;
                    float gap = Vector3.Dot(Q[k] - surf, n);   // 表面外为正
                    Vector3 d;
                    if (inside || gap < Skin) d = target - Q[k];
                    else if (tip && (Q[k] - surf).magnitude < SnapR) d = target - Q[k];
                    else continue;
                    Q[k] += d;
                    if (tip && !inside) { if (i >= 2) Q[ch[i - 1]] += d * 0.5f; if (i >= 3) Q[ch[i - 2]] += d * 0.2f; }
                }
            }
        }
        /// <summary>盒子表面上离局部点 l 最近的点（世界坐标）和那一面的朝外法线</summary>
        static Vector3 Surface(Matrix4x4 m, Bounds box, Vector3 l, bool inside, out Vector3 n)
        {
            Vector3 mn = box.min, mx = box.max, s;
            if (inside)
            {
                // 推到最近的面（按世界距离比较，局部轴可能有缩放）
                float best = float.MaxValue; s = l; n = Vector3.up; Vector3 ln = Vector3.up;
                for (int a = 0; a < 3; a++)
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        var q = l; q[a] = sg < 0 ? mn[a] : mx[a];
                        float d = (m.MultiplyPoint3x4(q) - m.MultiplyPoint3x4(l)).magnitude;
                        if (d < best) { best = d; s = q; ln = Vector3.zero; ln[a] = sg; }
                    }
                n = m.MultiplyVector(ln).normalized;
                return m.MultiplyPoint3x4(s);
            }
            s = new Vector3(Mathf.Clamp(l.x, mn.x, mx.x), Mathf.Clamp(l.y, mn.y, mx.y), Mathf.Clamp(l.z, mn.z, mx.z));
            var ws = m.MultiplyPoint3x4(s); var wl = m.MultiplyPoint3x4(l);
            n = (wl - ws).sqrMagnitude > 1e-10f ? (wl - ws).normalized : Vector3.up;
            return ws;
        }

        /// <summary>兼容旧的截图验收接口：蒙皮网格本身就是普通物体，截图相机能直接拍到</summary>
        public Transform Snapshot() { if (!ready) Init(); LateUpdate(); return transform; }
    }
}
