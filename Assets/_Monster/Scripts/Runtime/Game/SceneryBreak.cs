// 12-17 全可破坏（12-16 反馈：所有建筑都能破坏，桥、隧道等大型建筑也要）—— 开局把城里“不是楼”的建筑登记成可拆件（VrBreakable）：
//   · 断头遮挡物（下穿隧道口 / 立体车库 / 洗车房 / 施工围挡 / 货运闸口 / 商场车库入口，CityLaneEnds）：
//     生成时全城合成了几个大网格，这里按三角形离哪个遮挡物最近切开，每个遮挡物一块（3 点血）。
//     拆掉以后：从它里面开出来的车道不再出车（Lane.closedIn）；开进它的车道在瓦砾前放一个推不动的路障，车在前面排队
//   · 2-2 近岸桥头堡 + 桥塔（SetupBridge，VrBridge.Build 建完后调）
// MR、VR 都做（MR 也有断头遮挡物）
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public static class SceneryBreak
    {
        public static void Setup(GameView view, CityBuilder builder)
        {
            if (view == null || builder == null || view.game == null) return;
            var caps = builder.CapsWorld();
            var brs = new Dictionary<Zone, VrBreakable>();
            foreach (var c in caps)
            {
                var root = builder.root.Find(c.z.id)?.Find("LaneEnds"); if (!root) continue;
                var holder = root.Find("Cap" + c.i); if (!holder) continue;
                if (!brs.TryGetValue(c.z, out var br)) { brs[c.z] = br = VrBreakable.Make("LaneEndsBreak_" + c.z.id, view, builder, c.z.origin.y); br.transform.SetParent(root, true); }
                var pc = br.Add("LaneEnd" + c.i, holder.GetComponentsInChildren<MeshRenderer>(), 3, CapTint(c.kind));
                if (pc == null) continue;
                pc.solid = c.kind == 3 ? 0.35f : 0.6f;   // 施工围挡是空棚子；别的是实心房子 / 覆土洞门
                var cc = c;
                pc.onBreak = () => CloseLanes(cc.c, cc.along, cc.hw, cc.hd);
            }
            // 12-20 用户：全城所有正在施工的在建楼房（ConstructionBuilding）统一纳入 VrBreakable 可拆除体系（受击出裂纹+垂直坍塌+留钢筋地基）
            foreach (var z in view.game.city.zones)
            {
                var brk = builder.root.Find(z.id)?.Find("Breakables"); if (!brk) continue;
                int ci = 0;
                for (int i = 0; i < brk.childCount; i++)
                {
                    var ch = brk.GetChild(i);
                    if (ch.name != "ConstructionBuilding") continue;
                    if (!brs.TryGetValue(z, out var br)) { brs[z] = br = VrBreakable.Make("LaneEndsBreak_" + z.id, view, builder, z.origin.y); br.transform.SetParent(brk, true); }
                    var pc = br.Add("Construction_" + (ci++), ch.GetComponentsInChildren<MeshRenderer>(), 4, new Color(0.68f, 0.66f, 0.62f));
                    if (pc != null) pc.solid = 0.55f;
                }
            }
            foreach (var br in brs.Values) br.Done();
        }

        /// <summary>2-2 近岸桥头堡（6 点血）+ 对岸桥头堡 + 桥塔（8 点血）+ 全部水域辅助桥墩（4 点血，落水溅水花）：全桥所有结构均可破坏且联动坍塌不留悬空</summary>
        public static void SetupBridge(VrBridge bridge, GameView view, CityBuilder builder)
        {
            if (!bridge || view == null || view.game == null) return;
            var br = VrBreakable.Make("BridgeBreak", view, builder, view.game.city.zones[0].origin.y);
            br.transform.SetParent(bridge.transform, true);
            var head = bridge.transform.Find("BridgeHeadNear") ?? GameObject.Find("BridgeHeadNear")?.transform;
            if (head)
            {
                var pc = br.Add("BridgeHead", head.GetComponentsInChildren<MeshRenderer>(), 6, new Color(0.55f, 0.52f, 0.5f));
                if (pc != null) { pc.solid = 0.7f; pc.onBreak = bridge.HeadNearDown; }
            }
            var headFar = bridge.transform.Find("BridgeHeadFar") ?? GameObject.Find("BridgeHeadFar")?.transform;
            if (headFar)
            {
                var pcf = br.Add("BridgeHeadFar", headFar.GetComponentsInChildren<MeshRenderer>(), 6, new Color(0.55f, 0.52f, 0.5f));
                if (pcf != null) { pcf.solid = 0.7f; pcf.onBreak = bridge.FarDown; }
            }
            var py = bridge.transform.Find("BridgePylon") ?? GameObject.Find("BridgePylon")?.transform;
            if (py)
            {
                var pp = br.Add("BridgePylon", py.GetComponentsInChildren<MeshRenderer>(), 8, new Color(0.5f, 0.52f, 0.56f));
                if (pp != null) { pp.waterY = bridge.WaterY; pp.onBreak = bridge.PylonDown; pp.fallDir = VrLevels.Front; }
            }
            // 12-20 跨海大桥 3 座水域辅助桥墩：受击出裂纹，打碎落水沉没时同步联动无柱桥跨坠海，绝不留无柱悬空桥面
            for (int pi = 0; pi < 3; pi++)
            {
                var pier = bridge.transform.Find("BridgePier_" + pi);
                if (!pier) continue;
                var ppc = br.Add("BridgePier_" + pi, pier.GetComponentsInChildren<MeshRenderer>(), 4, new Color(0.54f, 0.55f, 0.58f));
                if (ppc != null)
                {
                    ppc.waterY = bridge.WaterY;
                    ppc.solid = 0.6f;
                    int pierId = pi;
                    ppc.onBreak = pierId < 2 ? (System.Action)bridge.HeadNearDown : bridge.FarDown;
                }
            }
            br.Done();
        }

        static Color CapTint(int kind) => kind switch
        {
            0 => new Color(0.55f, 0.55f, 0.52f),   // 混凝土洞门
            1 => new Color(0.5f, 0.5f, 0.55f),
            2 => new Color(0.75f, 0.76f, 0.78f),   // 白色板房
            3 => new Color(0.62f, 0.55f, 0.4f),
            4 => new Color(0.45f, 0.48f, 0.5f),
            _ => new Color(0.6f, 0.58f, 0.6f),
        };

        /// <summary>遮挡物塌了：从里面开出来的车道不再出车；开进来的车道在瓦砾前停（推不动的路障）</summary>
        static void CloseLanes(Vector3 c, Vector3 along, float hw, float hd)
        {
            var side = Vector3.Cross(Vector3.up, along);
            bool In(Vector3 p, float pad) { var d = p - c; return Mathf.Abs(Vector3.Dot(d, along)) < hd + pad && Mathf.Abs(Vector3.Dot(d, side)) < hw + pad; }
            bool blocked = false;
            foreach (var t in Traffic.Live)
            {
                if (!t) continue;
                foreach (var L in t.lanes)
                {
                    Vector3 W(float sl) => t.pivot + (L.p0 + L.dir * sl - t.pivot) * t.scale;   // 车道坐标 → 世界（同 Traffic.OnAnyLane 的反变换）
                    var a = W(L.s0); var b = W(L.s1);
                    if (In(a, 0.03f)) L.closedIn = true;
                    if (In(b, 0.03f)) blocked = true;
                }
            }
            if (!blocked) return;
            var o = new GameObject("LaneEndRubble").transform; o.position = c; o.rotation = Quaternion.LookRotation(along, Vector3.up);
            Traffic.Obstacles.Add(new Traffic.Obstacle { t = o, r = Mathf.Max(hw, hd), foot = new Vector2(hd + 0.01f, hw), fixedObs = true });
        }
    }
}
