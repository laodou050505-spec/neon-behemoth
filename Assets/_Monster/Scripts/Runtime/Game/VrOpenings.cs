// 12-11 VR 每关专属的开场事件（挂在 VrEntry.Open 的时间线上：Begin 在睁眼前搭好，Tick 每帧推进，End 开打时收尾）。
//   · "police"（1-2 霓虹大街）：四辆无人警车从四条大街的城边开进来，各沿右侧那条路线冲向路口，
//     到大街远端的路口甩尾横停、封住街口；开打时原地交给追兵 AI，接着朝玩家开过来 —— 开场的车就是要打的车，有来路有去向
//   · 用的就是正式追兵（Enemies.Spawn "police"）：车模、警灯、警笛都现成；进场期间游戏暂停，位置由这里按剧本写，画面层照常摆车
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public static class VrOpenings
    {
        public static VrEntry.IOpening For(string kind) => kind switch
        {
            "police" => new PoliceBlock(),
            "market" => new MarketOpen(),
            "docks" => new DocksOpen(),
            "bridge" => new BridgeOpen(),
            "interchange" => new InterchangeOpen(),
            "train" => new TrainOpen(),
            "convoy" => new ConvoyOpen(),
            "broadcast" => new BroadcastOpen(),
            "airdrop" => new AirdropOpen(),
            "dome" => new DomeOpen(),
            "summit" => new SummitOpen(),
            _ => null,
        };
    }

    /// <summary>1-2：警车四路封街</summary>
    public class PoliceBlock : VrEntry.IOpening
    {
        class Car { public Enemy e; public Vector3 from, to, dir, side; public int ia, jb; public float delay; }
        readonly List<Car> cars = new();
        MonsterGame game; Zone z; List<float> na, nb;
        readonly List<PoliceGlow> glows = new(); bool said;

        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f)
        {
            game = view ? view.game : null; var d = VrLevels.Cur;
            if (game == null || d.avenues == null || city.zones.Count == 0) return;
            z = city.zones[0]; (na, nb) = CityLayout.Intersections(z);
            int mid = d.blocks / 2, last = d.blocks;   // 路线 0..blocks
            int k = 0;
            foreach (var av in d.avenues)
            {
                int dx = av.x - mid, dy = av.y - mid; if (Mathf.Abs(dx) + Mathf.Abs(dy) != 1) continue;
                // 大街两侧的两条路线（街区 b 夹在路线 b 和 b+1 之间）；车往里开（朝玩家），走它右手边那条
                int ia, ja, ib, jbStart, jbStop; bool alongB = dx == 0;
                int far = alongB ? (dy > 0 ? av.y + 1 : av.y) : (dx > 0 ? av.x + 1 : av.x);   // 大街远端那条横线 = 停车的路口
                int edge = (alongB ? dy : dx) > 0 ? last : 0;                                    // 城边
                Vector3 inward = alongB ? -z.v * dy : -z.u * dx;
                var right = Vector3.Cross(Vector3.up, inward).normalized;
                int l0 = alongB ? av.x : av.y, l1 = l0 + 1;
                var mid0 = alongB ? z.Point(na[l0], nb[far]) : z.Point(na[far], nb[l0]);
                var mid1 = alongB ? z.Point(na[l1], nb[far]) : z.Point(na[far], nb[l1]);
                int lane = Vector3.Dot(mid0 - (mid0 + mid1) * 0.5f, right) > 0 ? l0 : l1;
                if (alongB) { ia = lane; ja = edge; ib = lane; jbStart = edge; jbStop = far; }
                else { ia = edge; ja = lane; ib = far; jbStart = lane; jbStop = lane; }
                var from = alongB ? z.Point(na[ia], nb[jbStart], 0.004f) : z.Point(na[ia], nb[ja], 0.004f);
                var to = alongB ? z.Point(na[ib], nb[jbStop], 0.004f) : z.Point(na[ib], nb[jbStop], 0.004f);
                // 起点再往城外退半格，第一眼不会正好卡在城边路口上
                from -= inward * z.cell;
                var e = Enemies.Spawn(game, "police", z);
                if (e == null) continue;
                e.cd = 1e9f; e.pos = from; e.fwd = inward; e.up = Vector3.up;
                glows.Add(PoliceGlow.Make(e, z.cell * 0.85f, k));
                cars.Add(new Car { e = e, from = from, to = to, dir = inward, side = right, ia = alongB ? lane : far, jb = alongB ? far : lane, delay = k * 0.22f });
                k++;
                // 沿途停着的民用车先悄悄挪走（闭眼期间做，玩家看不到；它们过一会儿会自己从城边重新开进来）
                Object.FindAnyObjectByType<VrTraffic>()?.Clear(from - inward * z.cell * 2.5f, from + inward * z.cell, z.cell * 0.6f);   // 城外起点那段路上的远景车也拿掉
                float len = Vector3.Distance(from, to); var trs = builder.root.GetComponentsInChildren<Traffic>(true);
                for (float s = 0; s <= len + z.cell; s += z.cell * 0.5f)
                {
                    var p = from + inward * s;
                    foreach (var tr in trs) for (int g = 0; g < 4 && tr.TryTake(p, z.cell * 0.75f, out _, out _, out _); g++) { }
                }
            }
            Debug.Log($"[怪兽][VR] 开场·警车封街：{cars.Count} 辆");
        }

        public void Tick(float t, bool quick)
        {
            // 全版：2.8 秒起步（城里灯开始一圈圈亮起来时），3.4 秒冲到路口；最后 0.55 秒甩尾横过来挡住街口
            float t0 = quick ? 0.3f : 2.8f, dur = quick ? 1.2f : 3.4f, swing = 0.55f;
            // 12-11：警车起步前半秒，无线电喊封街（看过的关走短版，不喊：紧接着就是开局广播）
            if (!said && !quick && t > t0 - 0.5f && cars.Count > 0) { said = true; MonsterAudio.Voice("vr2_police", true); }
            foreach (var c in cars)
            {
                if (c.e == null || c.e.dead) continue;
                float u = Mathf.Clamp01((t - t0 - c.delay) / dur);
                // 先加速、到路口前刹车：前 70% 时间匀加速，后 30% 匀减速停住（两段在 u = 0.7 处位置、速度都连续）
                float s = Mathf.Clamp01(u < 0.7f ? u * u / 0.7f : 1 - (1 - u) * (1 - u) / 0.3f);
                c.e.pos = Vector3.Lerp(c.from, c.to, s);
                // 甩尾：车头往右转 80°（车尾往外甩），横在路口
                float w = Mathf.Clamp01((t - t0 - c.delay - (dur - swing)) / swing); w = w * w * (3 - 2 * w);
                c.e.fwd = Quaternion.AngleAxis(80 * w, Vector3.up) * c.dir;
                // 甩尾时车身往外侧滑一点点
                c.e.pos += c.side * (-0.012f * Mathf.Sin(w * Mathf.PI));
            }
        }

        public void End()
        {
            // 开打：原地交给追兵 AI（停在路口节点上），错开着开第一枪
            int k = 0;
            foreach (var c in cars)
            {
                var e = c.e; if (e == null || e.dead) continue;
                e.zone = z; e.netA = na; e.netB = nb;
                e.i = e.ni = c.ia; e.j = e.nj = c.jb; e.pi = e.pj = -1; e.prog = 1;
                e.pos = c.to;
                e.cd = 2.2f + k * 0.7f; k++;
            }
            cars.Clear();
            foreach (var g in glows) if (g) g.FadeOut(1.2f);
            glows.Clear();
        }
    }

    /// <summary>
    /// 警灯打在地上的红蓝光晕（开场专用）：暗城里几厘米大的车也一眼看得见从哪条街冲过来。
    /// 跟着车走、红蓝交替闪；开打后 FadeOut 慢慢淡掉再删（不会一下子没了）。
    /// 进场时全城“熄灯”（全局 _Blackout）会压暗路灯光晕，这里在自己的材质上把 _Blackout 清零 —— 警灯不归城里的电管
    /// </summary>
    public class PoliceGlow : MonoBehaviour
    {
        static Texture2D tex;
        Enemy e; Material m; AudioSource au; float r, phase, fade = -1, fadeDur = 1, a = 1, born = -1;
        public static PoliceGlow Make(Enemy e, float r, int k)
        {
            if (!tex)
            {
                tex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "police_glow" };
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    float d = Mathf.Clamp01(new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(1 - d, 2.4f)));
                }
                tex.Apply();
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = "PoliceGlow"; Object.Destroy(go.GetComponent<Collider>());
            var g = go.AddComponent<PoliceGlow>(); g.e = e; g.r = r; g.phase = k * 0.37f;
            var sh = Shader.Find("Monster/CityGlowAdd");
            g.m = new Material(sh) { name = "police_glow" }; g.m.SetTexture("_BaseMap", tex); g.m.SetVector("_Blackout", Vector4.zero);
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = g.m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            go.transform.localScale = Vector3.one * r * 2;
            // 12-11：每辆警车一个跟着车走的警笛（3D 声，近的响、远的轻），开打后随警灯一起淡掉
            var au = go.AddComponent<AudioSource>(); au.clip = Resources.Load<AudioClip>("Audio/loop_siren"); au.loop = true; au.spatialBlend = 1; au.rolloffMode = AudioRolloffMode.Linear;
            au.minDistance = 0.4f; au.maxDistance = 7; au.dopplerLevel = 0; au.pitch = 0.94f + k * 0.04f; au.volume = 0; g.au = au;
            if (au.clip) { au.time = (k * 0.37f) % au.clip.length; au.Play(); }
            g.Update();
            return g;
        }
        public void FadeOut(float dur) { if (fade < 0) { fade = 0; fadeDur = dur; } }
        void Update()
        {
            if (e == null) return;
            if (fade >= 0) { fade += Time.deltaTime; a = 1 - Mathf.Clamp01(fade / fadeDur); if (a <= 0 || e.dead) { Destroy(gameObject); return; } }
            transform.SetPositionAndRotation(e.pos + Vector3.up * 0.003f, Quaternion.Euler(90, 0, 0));
            // 红蓝交替（每秒 3 轮），切换处留一点重叠，不是硬跳
            float w = Mathf.Sin((Time.time + phase) * Mathf.PI * 6);
            var red = new Color(1f, 0.12f, 0.18f); var blue = new Color(0.18f, 0.38f, 1f);
            var c = Color.Lerp(blue, red, Mathf.SmoothStep(0, 1, w * 0.5f + 0.5f));
            m.SetColor("_Color", c * (0.75f * a));
            if (au) { if (born < 0) born = Time.time; au.volume = MonsterAudio.SfxVol * 0.3f * a * Mathf.Clamp01((Time.time - born) / 0.8f); }
        }
        void OnDestroy() { if (m) Destroy(m); }
    }

    /// <summary>1-3：夜市招牌从脚边往外一条街一条街通电（城里的灯从地平线往里亮完以后，招牌再从近往远亮回去）</summary>
    public class MarketOpen : VrEntry.IOpening
    {
        VrMarket m; bool said;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f) { m = VrMarket.Build(city, builder, view, c, false); }
        public void Tick(float t, bool quick)
        {
            if (!m) return;
            float t0 = quick ? 0.9f : 5.4f, dur = quick ? 1.5f : 2.6f;
            if (t > t0) m.PowerWave(Mathf.Lerp(0.3f, 2.3f, (t - t0) / dur));
            if (!said && !quick && t > t0 - 0.3f) { said = true; MonsterAudio.Voice("vr3_power", true); }   // 12-11：电力调度喊“夜市恢复供电”，招牌跟着一条街一条街亮
        }
        public void End() { if (m) m.PowerAll(); }
    }

    /// <summary>2-1：码头汽笛 —— 睁眼后左边海上一艘货轮长鸣一声（声音从海面那边来、带对岸楼群的回声），
    /// 港务调度喊码头封闭，岸桥顶上的航标灯从近到远一台接一台亮起来；集装箱（VrDocks）这时已经能抓</summary>
    public class DocksOpen : VrEntry.IOpening
    {
        VrDocks d; Vector3 hornAt; bool horn, said; int lit;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f)
        {
            d = VrDocks.Build(builder, view, false);
            hornAt = c - r * (VrLevels.ShoreLeft + 3.5f) + f * 2.5f + Vector3.up * 0.3f;   // 左前方海面上 3 米多远
        }
        public void Tick(float t, bool quick)
        {
            float tHorn = quick ? 0.4f : 2.2f, tLamp = quick ? 0.7f : 3.4f, gap = quick ? 0.12f : 0.4f;
            if (!horn && t > tHorn) { horn = true; MonsterAudio.Play("sfx_horn", hornAt, quick ? 0.5f : 0.85f, 1); }
            if (d) while (lit < d.Beacons && t > tLamp + lit * gap) d.LightBeacon(lit++);
            if (!said && !quick && t > 4.6f) { said = true; MonsterAudio.Voice("vr4_horn", true); }
        }
        public void End() { if (d) d.LightAll(); }
    }

    /// <summary>12-15 2-2：吊桥亮灯 —— 睁眼后桥底下一艘货轮鸣笛，拉索从桥塔边上开始一对一对往两头亮起青光，桥面两侧的灯带跟着亮；
    /// 码头模块（VrDocks）照样建：船能打</summary>
    public class BridgeOpen : VrEntry.IOpening
    {
        VrDocks d; VrBridge b; Vector3 hornAt; bool horn; int lit;
        public void Begin(CityLayout city, CityBuilder builder, GameView view, Vector3 c, Vector3 r, Vector3 f)
        {
            d = VrDocks.Build(builder, view, false);
            b = VrBridge.Build(builder, view, false);
            hornAt = c - r * (VrBridge.PylonL + 0.6f) + f * 0.6f + Vector3.up * 0.2f;   // 桥下航道
        }
        public void Tick(float t, bool quick)
        {
            float tHorn = quick ? 0.3f : 2.0f, tLamp = quick ? 0.6f : 3.2f, gap = quick ? 0.06f : 0.22f;
            if (!horn && t > tHorn) { horn = true; MonsterAudio.Play("sfx_horn", hornAt, quick ? 0.5f : 0.8f, 1); }
            if (b) while (lit < 11 && t > tLamp + lit * gap) b.LightStep(lit++);
        }
        public void End() { if (b) b.LightAll(); if (d) d.LightAll(); }
    }
}
