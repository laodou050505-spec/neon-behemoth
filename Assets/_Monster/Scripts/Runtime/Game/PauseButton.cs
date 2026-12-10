// 暂停钮（11-12 用户：手心朝自己、抱拳两种手势都容易误触 / 难识别 → 不用手势，做成城市近角的一个实物按钮）：
// 主城区近边外、玩家正前方的桌沿上，一块横着的霓虹小控制台（深色底座 + 粉色按键 + 白色“Ⅱ”），位置由城市边界预留（见 Start）。
// 捏它（拇指食指在 6cm 内合上）、手掌按上去、或食指从上面点住 → 都只算“按住”；12-09 用户：要长按才触发，防误碰 ——
// 按住满 0.8 秒才暂停并打开菜单；按住期间按键慢慢沉下去，前沿一排 8 格小灯逐格点亮，中途松手灯很快退回去。手靠近 10cm 时按钮变亮、微微鼓起。
using UnityEngine;

namespace Monster.Game
{
    public class PauseButton : MonoBehaviour
    {
        public MonsterGame game; public GameView view; public PalmMenu menu; public Zone zone;
        Transform root, cap; Material capM; float cd, near, hold, capY; Vector3 topL;
        const float LongPress = 0.8f;
        readonly System.Collections.Generic.List<MeshRenderer> cells = new(); Material cellOff, cellOn; int litN = -1;
        public Vector3 Pos => root ? root.TransformPoint(topL) : Vector3.zero;

        void Start()
        {
            root = new GameObject("PauseButton").transform;
            // 11-13 用户：暂停钮的位置不要和模型穿插 —— 上一版 5.6cm 的圆钮直接摆在城区近边上，压着路沿、步行道、路灯和串灯。
            // 现在城市边界生成时就在近边上留出一段（CityBuilder.pausePad：那一段没有串灯、没有立牌，离两头路灯至少 9cm），
            // 按钮做成一块横着的小控制台：深色底座骑在路沿上（比路沿高，路沿从底座里穿过去），整块在城区边线之外、不伸出桌沿 / 地垫
            var pad = view && view.builder != null ? view.builder.pausePad : null;
            bool fur = zone.furniture;
            float D = fur ? 0.052f : 0.035f, WX = fur ? 0.078f : 0.07f, H0 = CityBuilder.PadTop;
            float vrTop = 0;
            if (VrLevels.On)
            {
                // 12-10 VR：城市围着玩家一圈，城区的边在 3 米外 —— 暂停台立在玩家脚边广场的左前方，
                // 一根柱子把它托到腰的高度（不用弯腰去按），离身体 0.3m 左右，伸手就到
                var hd = Camera.main ? Camera.main.transform.position : zone.Center;
                // 12-10：脚下街区成了塌楼、四周的路照常通车 —— 暂停台挪进废墟街区里面（城区中心左前方各 0.15m，VrRuin 在这里让出位置），不再立在路口上
                var foot = zone.Center + zone.v * VrRuin.PostV - zone.u * VrRuin.PostU;
                vrTop = Mathf.Clamp(hd.y - 0.72f - zone.origin.y, 0.35f, 0.75f);
                root.position = foot + Vector3.up * vrTop;
            }
            else if (pad.HasValue) root.position = pad.Value;
            else if (view && view.builder != null && view.builder.IsRock(zone))
            {
                // 12-08 现实入侵（岩石城区，没有路沿预留位）：用户说暂停钮别悬空 —— 放在玩家正前方、主城近边草地上的一块空地上
                // （整块在草地里、离草地边 ≥ 2.2cm、离马路 / 街区 ≥ 6mm、不碰树和灯），找不到再往两边、往里找
                var hd = Camera.main ? Camera.main.transform.position : zone.Center;
                float a0 = Mathf.Clamp(Vector3.Dot(hd - zone.origin, zone.u), 0.06f, zone.w - 0.06f);
                var rot = Quaternion.LookRotation(-zone.v, Vector3.up);
                var near0 = zone.Point(a0, zone.h);
                // 从近边往里，第一块能放下的空草地
                Vector3? spot = view.builder.pauseRock;   // 建城时已经预留好（城边设施让开了这块）
                for (float b = 0.08f; b > -0.25f && spot == null; b -= 0.01f)
                {
                    var c = near0 + zone.v * b; c.y = view.builder.GrassY(zone);
                    if (view.builder.GrassFree(zone, c, new Vector2(WX / 2, D / 2), rot, 0.022f, 0.006f)) spot = c;
                }
                spot ??= view.builder.GrassSpot(zone, near0 - zone.v * 0.04f, 0.3f, new Vector2(WX / 2, D / 2), rot, 0.022f, 0.006f);
                var cpos = spot ?? zone.Point(a0, zone.h - 0.04f, view.builder.GrassY(zone) - zone.origin.y);
                root.position = cpos - rot * new Vector3(0, 0, -(0.0005f + D * 0.5f));   // 底座中心落在找到的空地上
            }
            else
            {
                // 兜底（近边是水面等没留位置的情况）：城区近边外、正对玩家
                var hd = Camera.main ? Camera.main.transform.position : zone.Center;
                float a0 = Mathf.Clamp(Vector3.Dot(hd - zone.origin, zone.u), 0.06f, zone.w - 0.06f);
                root.position = zone.Point(a0, zone.h + 0.036f, 0);
            }
            root.rotation = Quaternion.LookRotation(-zone.v, Vector3.up);   // 本地 −z 朝玩家
            if (VrLevels.On) root.rotation = Quaternion.LookRotation(zone.v, Vector3.up);   // VR 的城区 v 朝玩家前方（MR 是朝玩家）
            float zc = -(0.0005f + D * 0.5f);
            var dark = CityMaterials.Solid("#231f30"); var rim = CityMaterials.Solid("#6a6f88");
            if (vrTop > 0)
            {
                Part(CityMeshes.Box(), dark, new Vector3(0, -vrTop, zc), new Vector3(0.03f, vrTop, 0.03f));   // 立柱
                Part(CityMeshes.Box(), rim, new Vector3(0, -vrTop, zc), new Vector3(0.07f, 0.006f, 0.07f));   // 柱脚
            }
            Part(CityMeshes.Box(), dark, new Vector3(0, 0, zc), new Vector3(WX, H0, D));
            Part(CityMeshes.Box(), rim, new Vector3(0, H0, zc), new Vector3(WX - 0.008f, 0.002f, D - 0.007f));
            capM = new Material(CityMaterials.Glow("#ff4fb8", 1.2f)) { name = "pauseCap" };
            capY = H0 + 0.002f;
            cap = Part(CityMeshes.Box(), capM, new Vector3(0, capY, zc), new Vector3(WX - 0.016f, 0.007f, D - 0.013f));
            var white = CityMaterials.Glow("#ffffff", 1.6f);
            foreach (float sx in new[] { -1f, 1f }) Part(CityMeshes.Box(), white, new Vector3(sx * 0.0055f, capY + 0.007f, zc), new Vector3(0.005f, 0.0012f, (D - 0.013f) * 0.6f)).SetParent(cap, true);
            topL = new Vector3(0, capY + 0.008f, zc);
            // 长按进度：底座顶面朝玩家那条边上一排 8 格小灯
            cellOff = CityMaterials.Solid("#3b3552"); cellOn = CityMaterials.Glow("#ffffff", 1.8f);
            float cw = (WX - 0.016f) / 8;
            for (int k = 0; k < 8; k++)
            {
                var c = Part(CityMeshes.Box(), cellOff, new Vector3(-(WX - 0.016f) * 0.5f + cw * (k + 0.5f), H0 + 0.0011f, zc - D * 0.5f + 0.0019f), new Vector3(cw - 0.0016f, 0.0012f, 0.0022f));
                cells.Add(c.GetComponent<MeshRenderer>());
            }
        }
        Transform Part(Mesh m, Material mat, Vector3 pos, Vector3 size)
        {
            var go = new GameObject("p"); go.transform.SetParent(root, false); go.transform.localPosition = pos; go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
        void OnDestroy() { if (root) Destroy(root.gameObject); }

        void Update()
        {
            if (!root || game == null || view == null) return;
            bool live = !view.paused && game.result == null && MonsterMR.CityShown;
            if (root.gameObject.activeSelf != MonsterMR.CityShown) root.gameObject.SetActive(MonsterMR.CityShown);
            cd -= Time.deltaTime;
            float best = 9; bool touching = false; var top = root.TransformPoint(topL);
            if (game.tut != null) game.tut.PausePos = top;
            if (live && game.lastHands != null)
                foreach (var h in game.lastHands)
                {
                    if (h == null || !h.present) continue;
                    float d = Mathf.Min(Vector3.Distance(h.pos, top), Vector3.Distance(h.palm, top));
                    best = Mathf.Min(best, d);
                    // 三种都只算“按住”：捏住它 / 手掌按在上面不动 / 食指从上面点住
                    if (h.pinch && Vector3.Distance(h.pos, top) < 0.055f) touching = true;
                    if (Vector3.Distance(h.palm, top) < 0.045f && h.vel.magnitude < 0.25f) touching = true;
                    // 11-14 用户：手指点一下就行 —— 食指尖从上面点到按钮（指尖在按键上方 2.5cm 内、水平 3.2cm 内，而且指尖比掌心低 = 手指是朝下点的），
                    // 伸手进城里拍楼时手是平着从上面过去的（指尖不比掌心低）、速度也快，不算按住
                    if (h.nPts > 2 && !h.grip)
                    {
                        var tip = h.pts[2]; var dd = tip - top; float flat = new Vector2(dd.x, dd.z).magnitude;
                        if (flat < 0.032f && dd.y > -0.012f && dd.y < 0.025f && tip.y < h.palm.y - 0.012f && h.vel.magnitude < 0.7f) { touching = true; best = Mathf.Min(best, 0.02f); }
                    }
                }
            // 按住累计；松手按 3 倍速退回（追踪抖一两帧不会清零）
            float was = hold;
            hold = touching && cd <= 0 && game.held.Count == 0 ? hold + Time.deltaTime : Mathf.Max(0, hold - Time.deltaTime * 3);
            if (was <= 0 && hold > 0) MonsterAudio.Play("ui_hover", top, 0.6f);
            bool press = hold >= LongPress;
            int lit = Mathf.Clamp(Mathf.FloorToInt(hold / LongPress * 8 + 0.0001f), 0, 8);
            if (lit != litN) { if (lit > litN && litN >= 0) MonsterAudio.Play("ui_page", top, 0.25f, 0.9f + lit * 0.06f); litN = lit; for (int k = 0; k < cells.Count; k++) cells[k].sharedMaterial = k < lit ? cellOn : cellOff; }
            near = Mathf.MoveTowards(near, best < 0.1f ? 1 : 0, Time.deltaTime * 6);
            capM.SetColor("_Color", Color.Lerp(new Color(1f, 0.31f, 0.72f) * 1.2f, new Color(1f, 0.42f, 0.78f) * 1.6f, near));
            cap.localPosition = new Vector3(cap.localPosition.x, capY + 0.0015f * near - 0.0045f * Mathf.Clamp01(hold / LongPress), cap.localPosition.z);
            if (press && cd <= 0 && game.held.Count == 0) { cd = 1.2f; hold = 0; MonsterAudio.Play("ui_press", top, 0.9f); menu?.OpenFromButton(); game.tut?.PauseLearned(); }
        }
    }
}
