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
                // 12-19 实物化街角工业配电箱/控制台：告别突兀的路口紫色细棍，改为贴近废墟街角的低矮带散热百叶工业机柜，平时暗雅融入街景、靠近或注视时亮起柔光
                var hd = Camera.main ? Camera.main.transform.position : zone.Center;
                var foot = zone.Center + zone.v * VrRuin.PostV - zone.u * VrRuin.PostU;
                vrTop = Mathf.Clamp(hd.y - 0.82f - zone.origin.y, 0.28f, 0.56f);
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
            var dark = CityMaterials.Solid("#262a34"); var rim = CityMaterials.Solid("#586073"); var louver = CityMaterials.Solid("#1a1d24"); var warn = CityMaterials.Solid("#c48a28");
            if (vrTop > 0)
            {
                // 街角实体变电配电箱结构：底座水泥基台 + 机柜主体 + 正面三道散热百叶 + 角钢护条 + 底部极克制工业警示线
                float cw0 = WX * 0.94f, cd0 = D * 1.12f;
                Part(CityMeshes.Box(), rim, new Vector3(0, -vrTop, zc), new Vector3(cw0 + 0.018f, 0.014f, cd0 + 0.018f));
                Part(CityMeshes.Box(), dark, new Vector3(0, -vrTop + 0.014f, zc), new Vector3(cw0, vrTop - 0.014f, cd0));
                Part(CityMeshes.Box(), warn, new Vector3(0, -vrTop + 0.024f, zc), new Vector3(cw0 + 0.002f, 0.008f, cd0 + 0.002f));
                for (int lv = 0; lv < 3; lv++)
                {
                    float ly = -vrTop * (0.28f + lv * 0.14f);
                    Part(CityMeshes.Box(), louver, new Vector3(0, ly, zc - cd0 * 0.505f), new Vector3(cw0 * 0.68f, 0.007f, 0.003f));
                    Part(CityMeshes.Box(), louver, new Vector3(0, ly, zc + cd0 * 0.505f), new Vector3(cw0 * 0.68f, 0.007f, 0.003f));
                }
                foreach (float sx in new[] { -1f, 1f })
                    Part(CityMeshes.Box(), rim, new Vector3(sx * cw0 * 0.5f, -vrTop + 0.014f, zc), new Vector3(0.004f, vrTop - 0.014f, cd0 + 0.004f));
            }
            Part(CityMeshes.Box(), dark, new Vector3(0, 0, zc), new Vector3(WX, H0, D));
            Part(CityMeshes.Box(), rim, new Vector3(0, H0, zc), new Vector3(WX - 0.008f, 0.002f, D - 0.007f));
            capM = new Material(CityMaterials.Glow("#647896", 0.55f)) { name = "pauseCap" };
            capY = H0 + 0.002f;
            cap = Part(CityMeshes.Box(), capM, new Vector3(0, capY, zc), new Vector3(WX - 0.016f, 0.007f, D - 0.013f));
            var white = CityMaterials.Glow("#dce8ff", 0.85f);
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
            // 平时低饱和融入街景，手靠近（<22cm）或注视落在暂停台附近时平滑点亮柔和青粉提示光
            bool gazing = false;
            if (live && Camera.main)
            {
                var ct = Camera.main.transform;
                var toBtn = top - ct.position;
                if (toBtn.sqrMagnitude < 1.5f * 1.5f && Vector3.Dot(ct.forward, toBtn.normalized) > 0.96f) gazing = true;
            }
            near = Mathf.MoveTowards(near, (best < 0.22f || gazing || hold > 0.01f) ? 1 : 0, Time.deltaTime * 6);
            capM.SetColor("_Color", Color.Lerp(new Color(0.24f, 0.28f, 0.36f) * 0.55f, new Color(0.42f, 0.92f, 1.0f) * 1.35f, near));
            cap.localPosition = new Vector3(cap.localPosition.x, capY + 0.0018f * near - 0.0045f * Mathf.Clamp01(hold / LongPress), cap.localPosition.z);
            if (press && cd <= 0 && game.held.Count == 0) { cd = 1.2f; hold = 0; MonsterAudio.Play("ui_press", top, 0.9f); menu?.OpenFromButton(); game.tut?.PauseLearned(); }
        }
    }
}
