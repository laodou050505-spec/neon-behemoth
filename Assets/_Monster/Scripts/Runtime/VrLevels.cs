// 12-10 VR「全境沉浸」手工关卡（设计见 Docs/02_全境沉浸_关卡与进场设计.md）：
//   · 城市整圈围着玩家，玩家站在正中的广场（挖掉中间那个街区）；楼用同一套模块，但按 K 倍放大 —— 楼到腰到胸、和巨兽的手差不多宽
//   · 城区地面离真实地板 Ground 米（接近 MR 的桌面高度，站着伸手够得到街面）
//   · 街区网格：每个街区 2 格 + 1 格路，K = 2.0 时一个街区约 40cm、路 20cm，街区间距 60cm。
//     以玩家所在街区 (c, c) 为中心：切比雪夫距离 1 = 近圈（0.4～0.8m，伸手拆）、2 = 中圈（1.0～1.4m，放塔，靠扔 / 能量波）、3～4 = 外圈；
//     再往外是 VrBackdrop 的远景楼群，一直铺到地平线
//   · 街区坐标 (bx, by)：bx 往玩家右边增大，by 往玩家前方增大
using System.Collections.Generic;
using UnityEngine;

namespace Monster
{
    public static class VrLevels
    {
        /// <summary>当前是 VR 模式（标题选「全境沉浸」）；场景重新加载时静态量保留</summary>
        public static bool On;
        /// <summary>城市放大倍数（MR 是 0.5～0.7）</summary>
        public const float K = 2.0f;   // 12-10：2.4 时街区太大、广场半径近半米，近圈伸手够不到（离肩 0.8～0.95m）；2.0 → 近圈前沿离玩家 0.4m
        /// <summary>城区地面离真实地板的高度（米）：跟着玩家眼高走（眼高 − 0.95m）—— 站着约 0.65m，和 MR 的桌面高度相近（PICO 实测舒服）；
        /// 坐着玩自动变低。近圈楼顶在腰到胸，街上的电站站着伸手就能拍到</summary>
        // 12-10 伸手巡检：街面在眼下 0.95m 时近处的车全要弯腰才够得到（离肩 0.72～1.2m）→ 抬到眼下 0.85m（1.6m 眼高 = 0.75m，和 MR 桌面一样高）
        public const float EyeAbove = 0.85f;
        public static float Ground(float eyeY) => Mathf.Clamp(eyeY - EyeAbove, 0.2f, 0.9f);

        public class Def
        {
            public string id, name;
            public int blocks = 9;           // 每边几个街区（奇数：玩家在正中那个）
            public Vector2Int[] holes;       // 挖掉的街区（广场）
            public Vector2Int[] towers;      // 封印塔所在街区
            public Vector2Int[] stations;    // 电站所在街区（按塔的顺序，每座塔 power 个）
        }

        public static readonly Def[] All =
        {
            // 1-1 苏醒广场（教学）：近圈两座电站（正前、正右）伸手就拆，两座塔在正前方中圈（左前 / 右前），要扔东西 / 能量波
            new Def
            {
                id = "1-1", name = "苏醒广场",
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(3, 6), new Vector2Int(5, 6) },
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(5, 4) },   // 正前方 / 正右方的近圈街区，电站占离玩家最近的半块（约 0.5m）
            },
        };

        public static int Current;
        public static Def Cur => All[Mathf.Clamp(Current, 0, All.Length - 1)];

        /// <summary>按玩家此刻的位置 / 朝向摆城区（真实尺寸）：一整块方城，玩家在正中</summary>
        public static List<Zone> Zones(Vector3 head, Vector3 fwd, float groundY)
        {
            var d = Cur; int cols = d.blocks * 3 + 1; float W = cols * CityConst.Cell * K;
            fwd.y = 0; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, fwd);
            var c = new Vector3(head.x, groundY, head.z);
            var z = new Zone("vr", ZoneKind.Floor, c - right * (W / 2) - fwd * (W / 2), right, fwd, W, W);
            var mask = new bool[d.blocks, d.blocks];
            for (int x = 0; x < d.blocks; x++) for (int y = 0; y < d.blocks; y++) mask[x, y] = true;
            if (d.holes != null) foreach (var h in d.holes) mask[h.x, h.y] = false;
            z.mask = mask;
            if (d.holes != null) { z.ruins = new bool[d.blocks, d.blocks]; foreach (var h in d.holes) z.ruins[h.x, h.y] = true; }   // 广场 = 塌楼，四周的路照常连通
            return new List<Zone> { z };
        }

        /// <summary>把手工布局写进关卡规格（塔数以布局为准）</summary>
        public static void Apply(LevelSpec s)
        {
            var d = Cur; s.vr = true; s.near = false;
            s.towerBlocks = d.towers; s.stationBlocks = d.stations; s.towers = d.towers.Length;
        }
    }
}
