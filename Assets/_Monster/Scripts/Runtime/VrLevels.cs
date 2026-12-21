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
            public Vector2Int? board;        // 12-12：状态立牌所在街区（null = 自动挑，见 BoardBlock）
            // 12-12 场景二霓虹港湾：只有一侧是水。"left" = 玩家左手边从第 2 列（bx ≤ 2）起是海，一直铺到地平线。
            //   港口沿用 MR 那套（Zone.harbor：城区 v 正方向的几行是水），所以城区整块转 90°（u = 玩家正前、v = 玩家左边）；
            //   上面这些街区坐标仍按玩家视角写（bx 往右、by 往前），Cur 里统一换算成城区坐标
            public string water;
            public int waterFrom = 2;        // 水从玩家视角的第几列往左（含）开始
            public Vector2Int[] yards;       // 集装箱堆场街区（不盖楼，堆集装箱当弹药）
            // 12-15 2-2 霓虹大桥：斜拉桥从这块街区里的桥头堡开出来，往左跨海到对岸（Game/VrBridge.cs）。一个元素；这块不盖楼、不放塔站 / 立牌。
            //   有桥的关不放岸桥 / 集装箱，海只到对岸（FarShore），船道挪到主跨底下
            public Vector2Int[] bridge;
            // 12-15 场景三～五：场景件（"interchange" 立交 / "rail" 轻轨 / "terminal" 总站 / "hq" 集团总部 / "dome" 穹顶 / "summit" 之巅）
            public string elev;
            public Vector2Int[] clear;       // 空出来不盖楼的街区（匝道 / 站台 / 总站占的地）
            public int mechStars, mechs;     // 机甲：通缉几星空降、一共几台（0 = 用借来那关的）
            public bool chain;               // 4-1 电网：塔按顺序连成一串，前一座没倒，后一座的护盾打不掉
            public bool finale;              // 5-2：最后一关，打赢接结局
            // 12-17 用户：不同区域楼形要不同（画法固定）。楼形档案：城里每个街区盖什么楼型、远景天际线的楼型和高矮分布都跟着它变（CityLayout.PlanBlock / VrBackdrop）
            //   downtown 市中心（混合天际线）/ oldtown 老街（矮而密的砖楼、底商）/ harbor 滨海（细高的公寓塔 + 酒店）/ hub 枢纽（宽胖的写字楼、停车楼，中等高）
            //   uptown 山脚住宅（中低层公寓、砖楼）/ industrial 老厂区（砖楼、仓库、矮厂房）/ corporate 公司城（玻璃摩天楼、尖塔最多最高）
            public string skyline = "downtown";
            public Def Copy() => (Def)MemberwiseClone();
        }

        public static readonly Def[] All =
        {
            // 1-1 霓虹广场（教学；12-12 用户：场景名跟着霓虹动力集团走，原名苏醒广场）：近圈两座电站（正前、正右）伸手就拆，两座塔在正前方中圈（左前 / 右前），要扔东西 / 能量波
            new Def
            {
                id = "1-1", name = "钟楼广场", skyline = "oldtown",
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(3, 6), new Vector2Int(5, 6) },
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(5, 4) },   // 正前方 / 正右方的近圈街区，电站占离玩家最近的半块（约 0.5m）
                rules = 0, voice = "vr1_start",
            },
            // 1-2 霓虹大街（原十字大街）：玩家站在十字路口正中，四座塔在前 / 右 / 后 / 左四条大街尽头的中圈（要转身找），四座电站在近圈四个斜角（各挨着顺时针那座塔）
            new Def
            {
                id = "1-2", name = "海湾大道", skyline = "harbor",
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
                id = "1-3", name = "南门夜市", skyline = "oldtown",
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(2, 6), new Vector2Int(6, 6), new Vector2Int(6, 2) },
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(5, 4), new Vector2Int(4, 3) },
                rules = 3, time = "night", seal = 105, armor = 4, tip = "招牌和灯箱能拔下来扔：砸电站最快",
                market = true, opening = "market", voice = "vr3_start",
            },
            // 2-1 霓虹码头（场景二 霓虹港湾）：左手边是海，近左那排街区是码头 —— 岸桥伸到水面上，集装箱堆场伸手就够得着，集装箱能抓起来当弹药扔；
            //   四座塔：左前（码头那排）、右前、正右、右后（要转身）；电站各挨着自己的塔，在近圈
            new Def
            {
                id = "2-1", name = "七号码头", skyline = "harbor",
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(3, 6), new Vector2Int(5, 6), new Vector2Int(6, 4), new Vector2Int(5, 2) },
                stations = new[] { new Vector2Int(3, 5), new Vector2Int(4, 5), new Vector2Int(5, 4), new Vector2Int(4, 3) },
                yards = new[] { new Vector2Int(3, 4), new Vector2Int(3, 3), new Vector2Int(3, 2) },   // 正左 / 左后两块近圈街区是堆场：伸手就抓到集装箱；12-14 用户要更多集装箱：左后第二圈再一块
                rules = 4, time = "night", seal = 110, armor = 3, tip = "集装箱能整只抓起来扔：砸电站最快",
                water = "left", opening = "docks", voice = "vr4_start",
            },
            // 2-2 霓虹大桥（场景二 霓虹港湾）：左手边仍是海，但海那边 4.4 米处是对岸的城；一座倒 Y 单塔斜拉桥从左前方的桥头堡开出去、跨海落到对岸的桥头堡。
            //   桥头堡伸手就砸得到；桥塔立在离岸 1.4 米的海里，塔顶高过眼睛；货轮从主跨底下过。
            //   四座塔：左前第二圈（挨着桥头）、右前、正右、正后第二圈；电站各挨着自己的塔在近圈。规则借 MR「入夜大桥」（夜里、维修车）
            new Def
            {
                id = "2-2", name = "新港大桥", skyline = "harbor",
                holes = new[] { new Vector2Int(4, 4) },
                bridge = new[] { new Vector2Int(3, 5) },
                towers = new[] { new Vector2Int(3, 6), new Vector2Int(5, 6), new Vector2Int(6, 4), new Vector2Int(4, 2) },
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(5, 5), new Vector2Int(5, 4), new Vector2Int(4, 3) },
                rules = 3, time = "night", seal = 110, armor = 3, tip = "斜拉索能打断：桥面没了拉索就会塌",
                water = "left", opening = "bridge", voice = "vr5_start",
            },
            // ═══ 场景三 霓虹枢纽（多层城市）═══
            // 3-1 霓虹立交：两条高架快速路在右前方立体交叉 —— 低层（离地 0.15）从左到右横过正前方，高层（0.28）从身后到前方纵贯右手边，
            //   右前那块街区空出来放一条弯匝道把两层接起来；两条路都一直伸到地平线的雾里，车流不断。每一跨高架都能打断（3 下），整跨砸到下面马路上当路障
            new Def
            {
                id = "3-1", name = "五岔路口", skyline = "hub",
                holes = new[] { new Vector2Int(4, 4) },
                clear = new[] { new Vector2Int(6, 6), new Vector2Int(7, 6), new Vector2Int(8, 6), new Vector2Int(6, 7), new Vector2Int(2, 6), new Vector2Int(1, 6), new Vector2Int(0, 6), new Vector2Int(2, 7) },   // 12-18 东西双互通大匝道全线弯道街区完整清退（含 (6,7)/(2,7) 彻底杜绝匝道穿楼）
                towers = new[] { new Vector2Int(3, 7), new Vector2Int(7, 4), new Vector2Int(2, 3), new Vector2Int(4, 2) },   // 不挨着高架线（护盾会擦到桥面）
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(5, 4), new Vector2Int(3, 4), new Vector2Int(4, 3) },
                rules = 5, time = "night", seal = 115, armor = 3, tip = "高架一跨一跨都能打断：砸塌了砸到底下的车",
                elev = "interchange", opening = "interchange", voice = "vr6_start",
            },
            new Def
            {
                id = "3-2", name = "北山路", skyline = "uptown",
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(1, 6), new Vector2Int(6, 6), new Vector2Int(6, 3), new Vector2Int(5, 1) },   // 不挨着轻轨线（护盾会擦到桥面）
                stations = new[] { new Vector2Int(5, 4), new Vector2Int(3, 3), new Vector2Int(5, 2), new Vector2Int(4, 6) },
                rules = 6, time = "night", seal = 120, armor = 3, tip = "列车能整节抓下来扔；一巴掌拍上去整列脱轨",
                clear = new[] { new Vector2Int(4, 5) },   // 12-17 正前方那块空出来盖轻轨北山路站（PlaceSign.Station）
                elev = "rail", opening = "train", voice = "vr7_start",
            },
            new Def
            {
                id = "3-3", name = "霓湾东站", skyline = "hub",
                holes = new[] { new Vector2Int(4, 4) },
                clear = new[] { new Vector2Int(3, 6), new Vector2Int(4, 6), new Vector2Int(5, 6), new Vector2Int(3, 7), new Vector2Int(4, 7), new Vector2Int(5, 7), new Vector2Int(6, 5), new Vector2Int(6, 6), new Vector2Int(6, 7) },
                towers = new[] { new Vector2Int(1, 4), new Vector2Int(2, 1), new Vector2Int(6, 2), new Vector2Int(7, 4) },
                stations = new[] { new Vector2Int(4, 5), new Vector2Int(3, 3), new Vector2Int(5, 3), new Vector2Int(2, 5) },
                rules = 7, time = "night", seal = 125, armor = 3, tip = "车队从右前方的高架上下来；穿过总站的列车照样能抓",
                elev = "terminal", opening = "convoy", voice = "vr8_start",
            },
            new Def
            {
                id = "4-1", name = "红砖厂", skyline = "industrial",
                holes = new[] { new Vector2Int(4, 4) }, clear = new[] { new Vector2Int(4, 6), new Vector2Int(4, 7) },
                // 链的顺序：左 → 左后 → 右后 → 右（沿外圈绕到身后再回来，链子都离玩家 1.5m 以上，不从头顶掠过）；电站 k 归塔 k，在它外侧隔壁。
                //   前排留空给状态立牌（总部正前方不能挡）
                towers = new[] { new Vector2Int(1, 5), new Vector2Int(2, 1), new Vector2Int(6, 1), new Vector2Int(7, 5) },
                stations = new[] { new Vector2Int(1, 6), new Vector2Int(1, 1), new Vector2Int(7, 1), new Vector2Int(7, 6) },
                rules = 5, time = "night", seal = 125, armor = 3, chain = true, tip = "电网串成一串：先拆第一座，下一座的护盾才会掉",
                elev = "hq", opening = "broadcast", voice = "vr9_start",
            },
            new Def
            {
                id = "4-2", name = "华辰广场", skyline = "corporate",
                holes = new[] { new Vector2Int(4, 4) }, clear = new[] { new Vector2Int(4, 5), new Vector2Int(4, 6), new Vector2Int(4, 7) },
                towers = new[] { new Vector2Int(1, 6), new Vector2Int(7, 6), new Vector2Int(6, 1), new Vector2Int(2, 1) },
                stations = new[] { new Vector2Int(2, 5), new Vector2Int(6, 5), new Vector2Int(5, 2), new Vector2Int(3, 2) },
                rules = 8, time = "night", seal = 125, armor = 3, mechStars = 1, mechs = 2, tip = "两台机甲守着总部：推它撞楼，撞出破绽再打",
                elev = "hq", opening = "airdrop", voice = "vr10_start",
            },
            // ── 场景五 霓虹天穹 ──
            new Def
            {
                id = "5-1", name = "西门老街", skyline = "oldtown",
                // 穹顶按方位分四片（正前 / 右 / 后 / 左各 90°），四座塔各在一片的正中，拆一座灭一片
                holes = new[] { new Vector2Int(4, 4) },
                towers = new[] { new Vector2Int(4, 7), new Vector2Int(7, 4), new Vector2Int(4, 1), new Vector2Int(1, 4) },
                stations = new[] { new Vector2Int(3, 6), new Vector2Int(6, 5), new Vector2Int(5, 2), new Vector2Int(2, 3) },
                rules = 7, time = "night", seal = 130, armor = 3, tip = "四座塔撑着头顶的穹顶，拆一座，那一片就熄灭",
                elev = "dome", opening = "dome", voice = "vr11_start",
            },
            new Def
            {
                id = "5-2", name = "霓湾中心", skyline = "corporate",
                // 总部楼顶的能量核心：四座塔的光束都汇过去。清空正前方 (4,5) 打造开阔总部中轴广场
                holes = new[] { new Vector2Int(4, 4) }, clear = new[] { new Vector2Int(4, 5), new Vector2Int(4, 6), new Vector2Int(4, 7) },
                towers = new[] { new Vector2Int(1, 6), new Vector2Int(7, 6), new Vector2Int(7, 3), new Vector2Int(1, 3) },
                stations = new[] { new Vector2Int(2, 5), new Vector2Int(6, 5), new Vector2Int(6, 2), new Vector2Int(2, 2) },
                rules = 9, time = "night", seal = 140, armor = 4, mechStars = 1, mechs = 2, tip = "最后一战：拆掉四座塔，掐断总部楼顶核心的能源",
                elev = "summit", opening = "summit", voice = "vr12_start", finale = true,
            },
        };

        public static int Current;
        /// <summary>这一关的规则：借来的 MR 关复制一份，再按 Def 改（塔数 / 电站数以手工布局为准）</summary>
        public static Monster.Game.Level MakeLevel()
        {
            var d = Cur; var lv = Monster.Game.Level.All[Mathf.Clamp(d.rules, 0, Monster.Game.Level.All.Length - 1)].Clone();
            lv.name = d.name; if (d.time != null) lv.time = d.time; if (d.seal > 0) lv.seal = d.seal; if (d.armor > 0) lv.armor = d.armor; if (d.tip != null) lv.tip = d.tip;
            lv.towers = d.towers.Length; lv.power = Mathf.Max(1, d.stations.Length / Mathf.Max(1, d.towers.Length));
            lv.backup = false;   // 12-15 VR 电站按手工表逐个取位：借来的备用电站会多占一个位置，VR 不用
            if (d.mechStars > 0) lv.mechStars = d.mechStars; if (d.mechs > 0) lv.mechs = d.mechs;
            return lv;
        }
        // VR 自己的进度（和 MR 的区分开）：解锁到第几关、每关星数、进场演出看没看过（看过的再进走短版）
        static string Key(string k, int i) => "monster.vr." + k + "." + All[Mathf.Clamp(i, 0, All.Length - 1)].id;
        public static int Unlocked { get => PlayerPrefs.GetInt("monster.vr.unlocked", 0); set { PlayerPrefs.SetInt("monster.vr.unlocked", Mathf.Max(Unlocked, value)); PlayerPrefs.Save(); } }
        public static int Stars(int i) => PlayerPrefs.GetInt(Key("stars", i), 0);
        public static void SetStars(int i, int s) { if (s > Stars(i)) { PlayerPrefs.SetInt(Key("stars", i), s); PlayerPrefs.Save(); } }
        public static bool Seen(int i) => PlayerPrefs.GetInt(Key("seen", i), 0) == 1;
        public static void MarkSeen(int i) { PlayerPrefs.SetInt(Key("seen", i), 1); PlayerPrefs.Save(); }
        /// <summary>12-19 清空全部 VR 关卡解锁、星级与首次进场/教学提示标记</summary>
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey("monster.vr.unlocked");
            for (int i = 0; i < All.Length; i++)
            {
                PlayerPrefs.DeleteKey(Key("stars", i));
                PlayerPrefs.DeleteKey(Key("seen", i));
            }
            foreach (var k in new[] { "monster.vr.tip.pull", "monster.vr.tip.sweep", "monster.vr.tip.rip", "monster.vr.tip.mech", "monster.vr.tip.loco" })
                PlayerPrefs.DeleteKey(k);
            PlayerPrefs.Save();
        }
        /// <summary>当前关（街区坐标已换算成城区坐标：转了 90° 的港湾关和别的关一样用）</summary>
        public static Def Cur { get { int i = Mathf.Clamp(Current, 0, All.Length - 1); if (curI != i || cur == null) { cur = ToZone(All[i]); curI = i; } return cur; } }
        static Def cur; static int curI = -1;
        public static bool Turned(Def d) => d.water == "left";
        // 玩家视角 (bx 右, by 前) → 城区坐标：转向后 u = 前、v = 左 → zx = by，zy = n-1-bx
        static Vector2Int Z(Def d, Vector2Int p) => Turned(d) ? new Vector2Int(p.y, d.blocks - 1 - p.x) : p;
        static Vector2Int[] Z(Def d, Vector2Int[] a) { if (a == null) return null; var r = new Vector2Int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = Z(d, a[i]); return r; }
        static Def ToZone(Def d)
        {
            if (!Turned(d)) return d;
            var c = d.Copy();
            c.holes = Z(d, d.holes); c.yards = Z(d, d.yards); c.bridge = Z(d, d.bridge); c.clear = Z(d, d.clear); c.avenues = Z(d, d.avenues); c.towers = Z(d, d.towers); c.stations = Z(d, d.stations);
            if (d.board.HasValue) c.board = Z(d, d.board.Value);
            return c;
        }
        /// <summary>玩家进关时的正前 / 正右（水平）。城区转过 90° 的关里 zone.v 不是正前方，凡是“摆在玩家正前方”的东西都用这个</summary>
        public static Vector3 Front = Vector3.forward, Right = Vector3.right;
        /// <summary>港湾关：岸线离玩家多远（米，在玩家左边）；没有水 = 0</summary>
        public static float ShoreLeft;
        /// <summary>12-15 有桥的关：对岸岸线离玩家多远（米，玩家左边；落在远景街区网格的一条马路内沿上）；0 = 海一直铺到地平线</summary>
        public static float FarShore;
        /// <summary>12-15 对岸离玩家隔几个远景街区（街区间距 3 格；对岸岸线 = 第 FarBlocks 条马路的内沿）</summary>
        public const int FarBlocks = 7;

        /// <summary>按玩家此刻的位置 / 朝向摆城区（真实尺寸）：一整块方城，玩家在正中</summary>
        public static List<Zone> Zones(Vector3 head, Vector3 fwd, float groundY)
        {
            var d = Cur; int cols = d.blocks * 3 + 1; float W = cols * CityConst.Cell * K;
            fwd.y = 0; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, fwd);
            Front = fwd; Right = right;
            var c = new Vector3(head.x, groundY, head.z);
            bool turned = Turned(d);
            Vector3 zu = turned ? fwd : right, zv = turned ? -right : fwd;   // 港湾关：u = 正前、v = 左（水在 v 正方向）
            var z = new Zone("vr", ZoneKind.Floor, c - zu * (W / 2) - zv * (W / 2), zu, zv, W, W, turned);
            ShoreLeft = 0; FarShore = 0;
            if (turned)
            {
                z.waterRows = cols - (1 + 3 * (d.blocks - 1 - d.waterFrom));   // 例：waterFrom 2 → 城区 zy ≥ 6 是水，最后一行陆地是沿岸那条路
                ShoreLeft = (cols - z.waterRows) * CityConst.Cell * K - W / 2;
                if (d.bridge != null) { float P = 3 * CityConst.Cell * K, road = CityConst.Cell * K; FarShore = (FarBlocks + 0.5f) * P - road / 2; }   // 例：7.5 × 0.6 − 0.1 = 4.4 米
            }
            var mask = new bool[d.blocks, d.blocks];
            for (int x = 0; x < d.blocks; x++) for (int y = 0; y < d.blocks; y++) mask[x, y] = true;
            if (d.holes != null) foreach (var h in d.holes) mask[h.x, h.y] = false;
            int mid = d.blocks / 2;
            if (d.avenues != null) { z.avenue = new int[d.blocks, d.blocks]; foreach (var a in d.avenues) { mask[a.x, a.y] = false; z.avenue[a.x, a.y] = a.x == mid ? 1 : 2; } }
            z.mask = mask; z.market = d.market;
            if (d.holes != null) { z.ruins = new bool[d.blocks, d.blocks]; foreach (var h in d.holes) z.ruins[h.x, h.y] = true; }   // 广场 = 塌楼，四周的路照常连通
            if (d.yards != null) { z.yards = new bool[d.blocks, d.blocks]; foreach (var y in d.yards) { mask[y.x, y.y] = false; z.yards[y.x, y.y] = true; } }
            if (d.bridge != null) foreach (var b in d.bridge) mask[b.x, b.y] = false;   // 12-15 桥头堡那块：VrBridge 自己盖
            if (d.clear != null) { z.clear = new bool[d.blocks, d.blocks]; foreach (var b in d.clear) { mask[b.x, b.y] = false; z.clear[b.x, b.y] = true; } }   // 12-15 匝道 / 站台占的街区
            var bb = BoardBlock(d, out var bv); mask[bb.x, bb.y] = false; z.board = bb; z.boardView = bv;   // 12-12 状态立牌的空地：不盖楼
            z.signBlock = SignBlock(d, bb, bv);   // 12-12 关名灯箱的招牌楼
            if (d.id == "1-1" && z.signBlock.x >= 0) { mask[z.signBlock.x, z.signBlock.y] = false; z.clear ??= new bool[d.blocks, d.blocks]; z.clear[z.signBlock.x, z.signBlock.y] = true; }   // 12-17 钟楼广场：招牌街区不盖楼、铺成广场，PlaceSign 在正中盖钟楼
            return new List<Zone> { z };
        }

        // ───── 12-12 用户：VR 里也要像 MR 一样在场景里立一块牌子显示状态（体力 / 通缉 / 核打击倒计时）─────
        // 以前沿用 MR 的“桌子远边”规则，VR 里落到了玩家身后 2.9m 的城边，看不到。
        // 现在立在第二圈的一块空地上：离玩家 1.2～1.4m（伸手够不到，拍楼抓车不会穿过它），两边隔着马路（牌子不插进别的楼），
        // 牌面中心在视线下约 12°（抬眼就扫到），按距离放大到和 MR 里看起来一样大。
        // 自动挑地块：前方第二圈里，牌子左右张角不和塔（远近都算）/ 更远处的电站在水平方向上重叠（留 0.5° 余量）、不占塔 / 电站 / 大街 / 广场，挑最靠正前方的（平手取右边）
        public const float BoardPitch = 8f;   // 12-13 用户：腿加长、牌子抬高（12° → 8°），牌子底边高过旁边多数楼顶
        // 12-13 用户：VR 进城后状态牌再大一点 → 先改成“距离 / 0.6m”（约 1.35 倍），用户嫌比楼还大 → 定为“距离 / 0.72m”（约 1.1 倍），靠加长柱子抬高来显眼。
        // 教学牌（1-1，教学时状态牌隐藏）本来就宽 0.6m、两边紧挨护盾，保持“距离 / 0.8m”
        public const float BoardView = 0.86f, TutView = 0.8f;   // 12-13 用户：0.6 太大（比楼还大）→ 0.72；12-17 用户：状态牌再小一点 → 0.86（约原来的 84%）
        public static bool TutDef(Def d) => Monster.Game.Level.All[Mathf.Clamp(d.rules, 0, Monster.Game.Level.All.Length - 1)].tutorial;
        /// <summary>牌子从眼睛看的半张角（度）：水平 / 竖直；牌子按距离放大，张角是固定的</summary>
        public static float BoardHalf(bool tut, float view) => Mathf.Atan((tut ? 0.30f : 0.19f) / view) * Mathf.Rad2Deg;
        public static float BoardHalfV(bool tut, float view) => Mathf.Atan((tut ? 0.115f : 0.10f) / view) * Mathf.Rad2Deg;   // 牌面半高 + 顶上射灯
        // 城区街区 → 玩家视角的平面坐标（x 右、y 前，米）；港湾关城区转过 90°（u = 前、v = 左）
        static bool turnedNow;
        static Vector2 BlockRel(int bx, int by, int mid) { float P = 3 * CityConst.Cell * K; return turnedNow ? new((mid - by) * P, (bx - mid) * P) : new((bx - mid) * P, (by - mid) * P); }
        // 12-13 塔 / 电站不在街区正中：塔占街区四块地里离玩家最近的那块（往里偏半格 = 街区间距的 1/6），电站占离玩家最近的半块 —— 按“往玩家这边偏”的最坏位置算遮挡
        static Vector2 SiteRel(int bx, int by, int mid) { var q = BlockRel(bx, by, mid); float o = 3 * CityConst.Cell * K / 6; return new(Mathf.Sign(q.x) * Mathf.Max(0, Mathf.Abs(q.x) - o), Mathf.Sign(q.y) * Mathf.Max(0, Mathf.Abs(q.y) - o)); }
        // 12-13：牌子尽量按 BoardView（教学牌 TutView）放大；某块空地两边紧挨塔（2-1、1-1 正前方）就按“刚好不碰护盾”缩一点，状态牌最小到 TutView（= MR 里看起来的大小）、教学牌最小到 77%。
        // 宁可在正前方小一点也不挤到侧面去：缩到 MR 大小折合偏 15°
        public static Vector2Int BoardBlock(Def d, out float view)
        {
            bool tut = TutDef(d); float wHalf = tut ? 0.30f : 0.19f, baseV = tut ? TutView : BoardView;
            view = baseV;
            if (d.board.HasValue) return d.board.Value;
            int mid = d.blocks / 2; turnedNow = Turned(d);
            var used = new HashSet<Vector2Int>();
            foreach (var a in new[] { d.towers, d.stations, d.avenues, d.holes, d.yards, d.bridge, d.clear }) if (a != null) foreach (var p in a) used.Add(p);
            Vector2Int best = new(mid, mid + 2); float bestS = float.MaxValue;
            for (int bx = mid - 2; bx <= mid + 2; bx++) for (int by = mid - 2; by <= mid + 2; by++)
            {
                if (Mathf.Max(Mathf.Abs(bx - mid), Mathf.Abs(by - mid)) != 2 || used.Contains(new Vector2Int(bx, by))) continue;
                if (turnedNow && by >= d.blocks - 1 - d.waterFrom) continue;   // 港湾关：水里不立牌
                var r = BlockRel(bx, by, mid); float th = Mathf.Atan2(r.x, r.y) * Mathf.Rad2Deg; if (Mathf.Abs(th) > 70) continue;
                float maxHalf = 90;   // 不碰到塔 / 电站的最大半张角
                foreach (var a in new[] { d.towers, d.stations }) if (a != null) foreach (var p in a)
                {
                    // 塔又高又粗：不管远近都要错开（远的会被牌子挡住，近的会挡住牌子）；电站矮，只有比牌子远时才会被挡
                    var q = SiteRel(p.x, p.y, mid); if (a == d.stations && q.magnitude < r.magnitude - 0.1f) continue;
                    float tq = Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg, oh = Mathf.Atan(0.12f / q.magnitude) * Mathf.Rad2Deg;
                    maxHalf = Mathf.Min(maxHalf, Mathf.Abs(Mathf.DeltaAngle(th, tq)) - oh - 2f);   // 余量 2°（12-13 牌子放大后 2-1 的牌边擦到护盾）
                }
                float v = baseV, minV = tut ? TutView * 1.3f : BoardView * 1.12f;   // 教学牌最多缩到 77%（本来就比状态牌宽 1.6 倍）；状态牌两边挤时最多再缩到 89%
                if (maxHalf < BoardHalf(tut, baseV))
                {
                    if (maxHalf < BoardHalf(tut, minV)) continue;
                    v = wHalf / Mathf.Tan(maxHalf * Mathf.Deg2Rad);
                }
                float s = Mathf.Abs(th) + (v - baseV) / (minV - baseV) * 15 - (th > 0 ? 0.01f : 0);
                if (s < bestS) { bestS = s; best = new Vector2Int(bx, by); view = v; }
            }
            return best;
        }
        // ───── 12-12 关名灯箱的招牌楼 ─────
        // 灯箱 4 个字要 0.30m 宽，VR 城里四分地块的楼只有 0.15m 宽、0.25m 高，挂不下；原来碰巧有一栋正前方的大楼能挂，立牌空地占了它之后 1-1 / 1-3 都放不上了。
        // 现在像立牌一样专门挑一块街区整块盖一栋宽楼：前半边第 2～3 圈，朝玩家那面墙的中点偏角 ≤ 38°，
        // 水平方向避开立牌的张角（加上灯箱半宽，不让牌子挡住灯箱），不占塔 / 电站 / 大街 / 广场 / 堆场 / 水面，也不挡住更远的塔和电站；近的、偏角小的优先
        public const float SignRoof = 0.66f;   // 招牌楼楼顶离地多高（真实尺寸 m）：灯箱中心约在眼睛下 0.3m
        public static Vector2Int SignBlock(Def d, Vector2Int board, float view)
        {
            int mid = d.blocks / 2; turnedNow = Turned(d);
            float P = 3 * CityConst.Cell * K;
            bool tut = Monster.Game.Level.All[Mathf.Clamp(d.rules, 0, Monster.Game.Level.All.Length - 1)].tutorial;
            var br = BlockRel(board.x, board.y, mid); float bth = Mathf.Atan2(br.x, br.y) * Mathf.Rad2Deg;
            float bHalf = BoardHalf(tut, view) + 3;   // 和 VrEntry.BuildSign 的遮挡判定一致
            var used = new HashSet<Vector2Int> { board };
            foreach (var a in new[] { d.towers, d.stations, d.avenues, d.holes, d.yards, d.bridge, d.clear }) if (a != null) foreach (var p in a) used.Add(p);
            Vector2Int best = new(-1, -1); float bestS = float.MaxValue;
            for (int bx = mid - 3; bx <= mid + 3; bx++) for (int by = mid - 3; by <= mid + 3; by++)
            {
                int ring = Mathf.Max(Mathf.Abs(bx - mid), Mathf.Abs(by - mid));
                if (ring < 2 || ring > 3 || used.Contains(new Vector2Int(bx, by))) continue;
                if (turnedNow && by >= d.blocks - 1 - d.waterFrom) continue;
                var r = BlockRel(bx, by, mid); if (r.y <= 0) continue;
                // 朝玩家那面墙的中点：从街区中心沿主轴往回收约 0.3 个街区间距（楼的半进深）
                var f = Mathf.Abs(r.x) > Mathf.Abs(r.y) ? new Vector2(r.x - Mathf.Sign(r.x) * 0.3f * P, r.y) : new Vector2(r.x, r.y - Mathf.Sign(r.y) * 0.3f * P);
                float th = Mathf.Atan2(f.x, f.y) * Mathf.Rad2Deg; if (Mathf.Abs(th) > 38) continue;
                if (Mathf.Abs(Mathf.DeltaAngle(th, bth)) < bHalf + Mathf.Atan(0.17f / f.magnitude) * Mathf.Rad2Deg) continue;
                bool ok = true; float rth = Mathf.Atan2(r.x, r.y) * Mathf.Rad2Deg, rh = Mathf.Atan(0.2f / r.magnitude) * Mathf.Rad2Deg;
                foreach (var a in new[] { d.towers, d.stations }) if (a != null) foreach (var p in a)
                {
                    var q = SiteRel(p.x, p.y, mid); if (q.magnitude < r.magnitude + 0.1f) continue;   // 只管更远的（会被这栋楼挡住）
                    float tq = Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg, oh = Mathf.Atan(0.12f / q.magnitude) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(rth, tq)) < rh + oh + 1f) ok = false;
                }
                if (!ok) continue;
                float s = ring + Mathf.Abs(th) / 38f - (th > 0 ? 0.01f : 0);
                if (s < bestS) { bestS = s; best = new Vector2Int(bx, by); }
            }
            return best;
        }
        /// <summary>状态立牌的落地点（空地中心）、按距离的放大倍数、牌面中心该在地面以上多高（视线下 BoardPitch 度）</summary>
        public static bool BoardSpot(Zone z, Vector3 eye, out Vector3 ground, out float scale, out float centerH)
        {
            ground = default; scale = 1; centerH = 0;
            if (z == null || z.board.x < 0) return false;
            float cw = 3 * CityConst.Cell * K;
            ground = z.Point((3 * z.board.x + 2) * CityConst.Cell * K, (3 * z.board.y + 2) * CityConst.Cell * K, 0);
            var flat = ground - eye; flat.y = 0; float dist = flat.magnitude;
            scale = dist / z.boardView;   // 看起来的大小固定（boardView 见 BoardBlock）
            centerH = Mathf.Max(0.3f, (eye.y - ground.y) - dist * Mathf.Tan(BoardPitch * Mathf.Deg2Rad));
            return cw > 0;
        }

        /// <summary>把手工布局写进关卡规格（塔数以布局为准）</summary>
        public static void Apply(LevelSpec s)
        {
            var d = Cur; s.vr = true; s.near = false;
            s.towerBlocks = d.towers; s.stationBlocks = d.stations; s.towers = d.towers.Length; s.chain = d.chain;
        }
    }
}
