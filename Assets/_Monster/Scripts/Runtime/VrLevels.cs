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
            public Vector2Int[] avenues;     // 12-11：铺成大街路面的街区（和正中街区同一列 = 前后走向，同一行 = 左右走向）
            public Vector2Int[] towers;      // 封印塔所在街区
            public Vector2Int[] stations;    // 电站所在街区（按塔的顺序，每座塔 power 个）
            // 12-11：规则借 MR 的某一关（时限 / 电站护甲 / 重启 / 维修车 / 副目标），下面几项覆盖它
            public int rules;                // Level.All 下标
            public string time;              // 天色（null = 用借来那关的）
            public float seal;               // 核打击时限秒（0 = 用借来那关的）
            public int armor;                // 电站护甲（0 = 用借来那关的）
            public string tip;
            public bool market;              // 12-11：夜市布局（矮而密的老街楼 + 能拔的招牌，见 CityLayout / VrMarket）
            public string voice;             // 12-11 开局广播（Resources/Audio/vo_<zh|en>_<voice>.wav，台词表 Tools/voice_lines.json）；null = 通用的 "start"
            public string opening;           // 专属开场事件：null / "police"（警车四路封街）/ "market"（夜市招牌成片通电）
        }

        public static readonly Def[] All =
        {
            // 1-1 霓虹广场（教学；12-12 用户：场景名跟着霓虹动力集团走，原名苏醒广场）：近圈两座电站（正前、正右）伸手就拆，两座塔在正前方中圈（左前 / 右前），要扔东西 / 能量波
            new Def
            {
                id = "1-1", name = "霓虹广场",
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(3, 6), new Vector2Int(5, 6) },
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(5, 4) },   // 正前方 / 正右方的近圈街区，电站占离玩家最近的半块（约 0.5m）
                rules = 0, voice = "vr1_start",
            },
            // 1-2 霓虹大街（原十字大街）：玩家站在十字路口正中，四座塔在前 / 右 / 后 / 左四条大街尽头的中圈（要转身找），四座电站在近圈四个斜角（各挨着顺时针那座塔）
            new Def
            {
                id = "1-2", name = "霓虹大街",
                holes = new[] { new Vector2Int(4, 4) },
                avenues = new[] { new Vector2Int(4, 5), new Vector2Int(5, 4), new Vector2Int(4, 3), new Vector2Int(3, 4) },   // 近圈正前 / 右 / 后 / 左四块铺成大街：三格宽的十字路口，四条街各通到一座塔
                towers = new[] { new Vector2Int(4, 6), new Vector2Int(6, 4), new Vector2Int(4, 2), new Vector2Int(2, 4) },
                stations = new[] { new Vector2Int(5, 5), new Vector2Int(5, 3), new Vector2Int(3, 3), new Vector2Int(3, 5) },
                rules = 2, seal = 110, tip = "四座塔分在四条大街尽头：转过身去找",
                opening = "police", voice = "vr2_start",
            },
            // 1-3 霓虹夜市：入夜、维修车会来修电站；电站加厚（拳头拆得慢），楼上的招牌 / 灯箱能拔下来当弹药砸
            new Def
            {
                id = "1-3", name = "霓虹夜市",
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(2, 6), new Vector2Int(6, 6), new Vector2Int(6, 2) },
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(5, 4), new Vector2Int(4, 3) },
                rules = 3, time = "night", seal = 105, armor = 4, tip = "招牌和灯箱能拔下来扔：砸电站最快",
                market = true, opening = "market", voice = "vr3_start",
            },
        };

        public static int Current;
        /// <summary>这一关的规则：借来的 MR 关复制一份，再按 Def 改（塔数 / 电站数以手工布局为准）</summary>
        public static Monster.Game.Level MakeLevel()
        {
            var d = Cur; var lv = Monster.Game.Level.All[Mathf.Clamp(d.rules, 0, Monster.Game.Level.All.Length - 1)].Clone();
            lv.name = d.name; if (d.time != null) lv.time = d.time; if (d.seal > 0) lv.seal = d.seal; if (d.armor > 0) lv.armor = d.armor; if (d.tip != null) lv.tip = d.tip;
            lv.towers = d.towers.Length; lv.power = Mathf.Max(1, d.stations.Length / Mathf.Max(1, d.towers.Length));
            return lv;
        }
        // VR 自己的进度（和 MR 的区分开）：解锁到第几关、每关星数、进场演出看没看过（看过的再进走短版）
        static string Key(string k, int i) => "monster.vr." + k + "." + All[Mathf.Clamp(i, 0, All.Length - 1)].id;
        public static int Unlocked { get => PlayerPrefs.GetInt("monster.vr.unlocked", 0); set { PlayerPrefs.SetInt("monster.vr.unlocked", Mathf.Max(Unlocked, value)); PlayerPrefs.Save(); } }
        public static int Stars(int i) => PlayerPrefs.GetInt(Key("stars", i), 0);
        public static void SetStars(int i, int s) { if (s > Stars(i)) { PlayerPrefs.SetInt(Key("stars", i), s); PlayerPrefs.Save(); } }
        public static bool Seen(int i) => PlayerPrefs.GetInt(Key("seen", i), 0) == 1;
        public static void MarkSeen(int i) { PlayerPrefs.SetInt(Key("seen", i), 1); PlayerPrefs.Save(); }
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
            int mid = d.blocks / 2;
            if (d.avenues != null) { z.avenue = new int[d.blocks, d.blocks]; foreach (var a in d.avenues) { mask[a.x, a.y] = false; z.avenue[a.x, a.y] = a.x == mid ? 1 : 2; } }
            z.mask = mask; z.market = d.market;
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
