// 城市布局（从 Three.js 原型 src/logic/city.js 移植）：城区 → 街区 → 地块 → 楼型 → 层数。
// 城区来自房间扫描：桌面 = 市中心 + 海滨大道，柜顶 = 山顶别墅区，地板空地 = 一整片街区（港口只在靠玩家一侧）。
// 坐标：Unity 世界坐标，米。每个城区是一块水平矩形：origin 角点，u / v 两条边的方向，w / h 边长。
using System.Collections.Generic;
using UnityEngine;

namespace Monster
{
    public static class CityConst
    {
        public const float Cell = 0.1f;      // 每格 10cm：两格一个街区，第三格是路
        public const int RoadEvery = 3;
        public const float Walk = 0.012f;    // 人行道宽
        public const float Fringe = 0.025f;  // 城区离家具边缘留的一小圈（楼直接长在桌面上，不再铺郊野带）
        public const int WaterRows = 4;      // 港口水面占几行
    }

    public enum ZoneKind { Table, Cabinet, Floor }
    public enum Style { Glass, Office, Deco, Apt, Garage, Shop, Gas, Villa, Warehouse, Tower, Station, Condo, Brick, Modern, Spire, Mixed }
    public enum BuildingKind { House, Tower, Station }

    [System.Serializable]
    public class Zone
    {
        public string id;
        public ZoneKind kind;
        public Vector3 origin, u, v;
        public float w, h;
        public bool harbor;   // 靠 v 正方向（玩家一侧）的几行是水面
        public bool furniture;   // 这块家具是游戏生成的（房间里没扫到真家具）：要搭沙盘底座 + 虚拟桌 / 柜
        public bool rock;        // 12-08「现实入侵」：城区悬在房间里，底下是一整块天然岩石（CityRock），不再有桌柜 / 地垫
        public int waterRows = CityConst.WaterRows;   // 港口水面占几行（两翼的小海湾只要 2 行）
        public float cell = CityConst.Cell;   // 每格边长（城市整体缩小后跟着缩）

        public Zone(string id, ZoneKind kind, Vector3 origin, Vector3 u, Vector3 v, float w, float h, bool harbor = false)
        { this.id = id; this.kind = kind; this.origin = origin; this.u = u.normalized; this.v = v.normalized; this.w = w; this.h = h; this.harbor = harbor; }

        public Vector3 Point(float a, float b, float c = 0) => origin + u * a + v * b + Vector3.up * c;
        public Vector3 Center => Point(w / 2, h / 2);
        public int Cols => Mathf.Max(1, Mathf.FloorToInt(w / cell + 1e-4f));
        public int Rows => Mathf.Max(1, Mathf.FloorToInt(h / cell + 1e-4f));
        public int LandRows => harbor ? Rows - waterRows : Rows;
        public bool IsWater(int gy) => harbor && gy >= LandRows;
        public float WaterB => LandRows * cell;
        public Quaternion Rotation => Quaternion.LookRotation(v, Vector3.up);
        /// <summary>按设计尺寸（真实尺寸 ÷ k）复制一份，标记都带上</summary>
        public Zone Resized(float k) => new(id, kind, origin, u, v, w / k, h / k, harbor) { furniture = furniture, rock = rock, waterRows = waterRows, mask = mask, ruins = ruins, avenue = avenue, market = market, board = board, boardView = boardView, signBlock = signBlock, yards = yards, clear = clear, lots = lots, sA0 = sA0, sA1 = sA1, sB0 = sB0, sB1 = sB1 };
        // 12-08 用户：城市边缘别留太空 —— lots[bx, by] = 这个街区位置没有街区，但挨着街区：做成“郊区小地块”（草地上几栋矮楼，不铺马路）
        public bool[,] lots;
        public bool HasLot(int bx, int by) => lots != null && bx >= 0 && by >= 0 && bx < lots.GetLength(0) && by < lots.GetLength(1) && lots[bx, by] && !HasBlock(bx, by);
        /// <summary>(a, b) 落在某个郊区小地块上（地块 = 街区那 2×2 格，四周各外扩半格）</summary>
        public bool LotLand(float a, float b)
        {
            if (lots == null) return false;
            float fx = a / cell - 0.5f, fy = b / cell - 0.5f; if (fx < 0 || fy < 0) return false;
            return HasLot(Mathf.FloorToInt(fx / 3), Mathf.FloorToInt(fy / 3));
        }

        // ───── 12-08 街区开关（现实入侵）：城区不再是整块长方形 ─────
        // mask[bx, by] = 第 (bx, by) 个街区在不在（街区格子 gx = 1 + 3bx、gy = 1 + 3by）；null = 全在。
        // 一格“有地”= 它属于某个在的街区，或者是这个街区四周那圈马路；水面格子看岸边那排街区。
        public bool[,] mask;
        // 每条边、每个街区位置：外面紧挨着别的城区的街区（接缝 / 峡谷对岸）——这一段边路要留着，不然两块城区之间是一道缝
        public bool[] sA0, sA1, sB0, sB1;
        bool Seam(bool[] s, int i) => s != null && i >= 0 && i < s.Length && s[i];
        bool Hb(int x, int y)
        {
            if (x < 0) return Seam(sA0, y) && HasBlock(0, y);
            if (x >= BX) return Seam(sA1, y) && HasBlock(BX - 1, y);
            if (y < 0) return Seam(sB0, x) && HasBlock(x, 0);
            if (y >= BY) return Seam(sB1, x) && HasBlock(x, BY - 1);
            return HasBlock(x, y) || Ruin(x, y) || Avenue(x, y) > 0 || Board(x, y) || Yard(x, y) || Clear(x, y);
        }
        // 12-10 VR：玩家脚下那个街区是塌掉的楼（VrRuin）—— 不盖楼，但它四周那圈路照常是路（路连通、车照常绕着开），不再是一块专门留出来的空地
        public bool[,] ruins;
        public bool Ruin(int bx, int by) => ruins != null && bx >= 0 && by >= 0 && bx < ruins.GetLength(0) && by < ruins.GetLength(1) && ruins[bx, by];
        // 12-11 VR 1-2 霓虹大街：整块街区铺成大街路面（1 = 沿 v 前后走向，2 = 沿 u 左右走向）—— 同废墟一样算进路网、不盖楼，地面画成柏油 + 车道线
        public int[,] avenue;
        // 12-11 VR 1-3 霓虹夜市：近三圈盖矮而密的老街楼（砖楼 / 底商住宅 / 商铺），空地少；楼上挂满能拔的招牌（VrMarket）
        public bool market;
        // 12-12 VR：状态立牌（通缉 / 体力 / 核打击）立在第二圈的一块拆迁空地上（见 VrLevels.BoardBlock）—— 不盖楼，四周的路照常是路，地面画成水泥地坪
        public Vector2Int board = new(-1, -1);
        public bool Board(int bx, int by) => board.x == bx && board.y == by;
        public float boardView = 0.8f;   // 12-13 立牌按“距离 / boardView”放大（VrLevels.BoardBlock 定）
        // 12-12 VR：关名灯箱的“招牌楼”街区（见 VrLevels.SignBlock）—— 整块盖一栋宽写字楼（铺满地块），楼顶封在眼睛下方，正面挂得下整块灯箱
        public Vector2Int signBlock = new(-1, -1);
        public bool SignBlock(int bx, int by) => signBlock.x == bx && signBlock.y == by;
        // 12-12 VR 2-1 霓虹码头：集装箱堆场街区 —— 不盖楼，地面画成码头水泥场地，上面堆集装箱（CityStreets.BuildYards），能抓起来扔（VrDocks）
        public bool[,] yards;
        public bool[,] clear;   // 12-15 VR 场景三：匝道 / 站台 / 总站占的街区（不盖楼，地面铺广场）
        public bool Clear(int bx, int by) => clear != null && bx >= 0 && by >= 0 && bx < clear.GetLength(0) && by < clear.GetLength(1) && clear[bx, by];
        public bool Yard(int bx, int by) => yards != null && bx >= 0 && by >= 0 && bx < yards.GetLength(0) && by < yards.GetLength(1) && yards[bx, by];
        public int Avenue(int bx, int by) => avenue != null && bx >= 0 && by >= 0 && bx < avenue.GetLength(0) && by < avenue.GetLength(1) ? avenue[bx, by] : 0;
        public int BX => Mathf.Max(0, (Cols - 1 + 2) / 3);
        public int BY => Mathf.Max(0, (LandRows - 1 + 2) / 3);
        public bool HasBlock(int bx, int by)
        {
            if (bx < 0 || by < 0 || 1 + 3 * bx >= Cols || 1 + 3 * by >= LandRows) return false;
            return mask == null || (bx < mask.GetLength(0) && by < mask.GetLength(1) && mask[bx, by]);
        }
        public bool CellLand(int gx, int gy)
        {
            if (gx < 0 || gy < 0 || gx >= Cols || gy >= Rows) return false;
            if (mask == null) return true;
            int b0 = Mathf.FloorToInt((gx - 3) / 3f), b1 = Mathf.FloorToInt(gx / 3f);
            if (IsWater(gy))
            {
                // 港口水面：岸边那排有街区的那一段才有水
                for (int bx = b0; bx <= b1; bx++) if (3 * bx <= gx && gx <= 3 * bx + 3 && HasBlock(bx, BY - 1)) return true;
                return LandRows <= 0;
            }
            // 12-08 第五版（用户：边缘还是方方块块）：原来每个街区自带一整圈马路，城市外沿就是一圈沿台阶走的黑色环路。
            // 现在只有两侧都有街区的路段才是路；外沿的楼直接临着人行道和草坡，横穿城市的路一直通到边上（像概念图 15）。
            bool rx = gx % 3 == 0, ry = gy % 3 == 0;
            int qx = gx / 3, qy = gy / 3;
            if (!rx && !ry) return HasBlock(qx, qy);
            bool Vseg(int x, int y) => y >= 0 && y < BY && Hb(x - 1, y) && Hb(x, y);   // 竖路段：第 x 条竖路、第 y 排街区旁
            bool Hseg(int x, int y) => x >= 0 && x < BX && Hb(x, y - 1) && Hb(x, y);   // 横路段
            if (rx && !ry) return Vseg(qx, qy);
            if (!rx && ry) return Hseg(qx, qy);
            return Vseg(qx, qy) || Vseg(qx, qy - 1) || Hseg(qx, qy) || Hseg(qx - 1, qy);
        }
        /// <summary>城区坐标 (a, b) 这一点有没有地（马路 / 街区 / 水面），城区外和缺掉的街区都算没有</summary>
        public bool Land(float a, float b) => a >= 0 && b >= 0 && a < w && b < h && CellLand(Mathf.FloorToInt(a / cell), Mathf.FloorToInt(b / cell));
        /// <summary>世界坐标点（只看水平位置）落在这块城区的地上</summary>
        public bool LandAt(Vector3 p) { var d = p - origin; return Land(Vector3.Dot(d, u), Vector3.Dot(d, v)); }
        /// <summary>m 范围内有地（岩体比城区多出一圈草地，边上落点 / 碰撞要算上）；没有街区开关的城区永远 true</summary>
        public bool LandNear(Vector3 p, float m) => mask == null || LandAt(p) || LandAt(p + u * m) || LandAt(p - u * m) || LandAt(p + v * m) || LandAt(p - v * m);
    }

    public struct StyleInfo
    {
        public float modH; public int hMin, hMax; public float fill; public string label;
        public StyleInfo(float m, int a, int b, float f, string l) { modH = m; hMin = a; hMax = b; fill = f; label = l; }
    }

    public class Building
    {
        public int id; public Zone zone; public float a, b;
        public float capH;   // 12-10 VR：整栋楼最高多高（设计尺寸，0 = 不限）；搭模块时减少标准层数来满足
        public BuildingKind kind; public Style style;
        public int h, maxH; public float modH, fw, fd; public int seed;
        public float lotW, lotD;   // 整块地块尺寸（楼等比缩放后剩下的地做院子）
        public float bodyW, bodyD, bodyOff;   // 模型真实占地（等比缩放后可能比 fw × fd 窄 / 浅）和它沿 zone.v 的偏移（变浅的楼贴临街一侧）；0 = 没填，按 fw / fd。弹药打墙按它算（11-17）
        public float dmg;          // 被扔的东西砸中后累计的伤害（层数当量，11-11）
        public Color color;                 // 塔 / 电站的配对颜色
        public int towerId = -1;            // 电站属于哪座塔
        public bool backup;                 // 备用电站
        public List<int> powerIds = new();  // 塔连着的电站
        public int chainPrev = -1;          // 12-15 电网：链上的前一座塔（它没倒，这座的护盾就一直在）
        public int backupId = -1;
        public bool hqShield;               // 12-18 总部大楼专属护盾：场上还有防御塔立着时无法破坏
        // ── 玩法状态（MonsterGame 读写）──
        public float fire, burn, hitCd, scanUntil = -1, repair, countdown, bounceCd;   // 着火时长 / 烧到塌一层的计时 / 受击冷却 / 被盯住显示到何时 / 维修进度 / 备用电站倒计时 / 护盾弹手冷却
        public bool shieldBroken, shielded, online = true;
        public int armor;            // 电站护甲（剩几格；0 = 再挨一下就毁）
        public float restart = -1;   // 电站被毁后的重启倒计时（秒；<0 = 不会重启）
        public Vector3 Base => zone.Point(a, b);
        // 11-11 用户：楼顶一层被拍掉后，瓦砾悬在半空、没落在剩下的楼上 —— 原因：模块真实高度不一样（底座高、标准层矮、楼顶带设备最高），
        // 逻辑层却按“平均层高 × 层数”算剩余楼高（写字楼拍掉顶层差 4cm，尖顶摩天楼差 12cm）。
        // tops[n] = 剩 n 层时的真实楼高（CityBuilder 按模块累加写进来）；自建方块楼 / 塔每层等高，不填
        public float[] tops;
        public float TopH(int n) => tops != null && n >= 0 && n < tops.Length ? tops[n] : n * modH;
        /// <summary>离楼底 y 高的位置在第几层（0 起；超出楼顶算顶层）</summary>
        public int StoreyAt(float y)
        {
            if (h <= 0) return 0;
            if (tops == null) return Mathf.Clamp(Mathf.FloorToInt(y / Mathf.Max(1e-5f, modH)), 0, h - 1);
            for (int i = 1; i <= h && i < tops.Length; i++) if (y < tops[i]) return i - 1;
            return h - 1;
        }
        public float Height => TopH(h) + (kind == BuildingKind.Tower && h > 0 ? 0.04f : 0);
        public float Foot => Mathf.Max(fw, fd);
    }

    // 不盖楼的地块：分区坐标中心 (a, b)、尺寸 (w, d)；kind = park / parking / plaza / court / construction
    public class OpenLot { public Zone zone; public float a, b, w, d; public string kind; public int seed; }

    public class LevelSpec
    {
        public int towers = 2, power = 1; public bool backup, near;
        // 12-10 VR「全境沉浸」手工布局：塔 / 电站放在第一块城区的哪个街区（街区坐标 bx, by）；null = 照旧随机。
        // vr = 城市围着玩家一圈（玩家在城区正中）：塔 / 电站在街区里取离玩家最近的那块地
        public Vector2Int[] towerBlocks, stationBlocks; public bool vr; public bool chain;   // chain：12-15 VR 4-1 电网，塔按 towerBlocks 顺序连成一串
        public static LevelSpec Tutorial => new() { towers = 2, power = 1, near = true };
    }

    public class CityLayout
    {
        public static readonly Dictionary<Style, StyleInfo> Styles = new()
        {
            [Style.Glass] = new(0.03f, 11, 17, 0.78f, "玻璃摩天楼"),
            [Style.Office] = new(0.03f, 7, 12, 0.88f, "写字楼"),
            [Style.Deco] = new(0.03f, 6, 10, 0.9f, "海滨酒店"),
            [Style.Apt] = new(0.028f, 6, 10, 0.88f, "公寓"),
            [Style.Garage] = new(0.028f, 4, 6, 0.92f, "停车楼"),
            // 12-18 头显舒适度优化：适当增高极矮商铺、加油站、别墅与仓库，站姿自然垂手即可触碰无需深弯腰
            [Style.Shop] = new(0.044f, 2, 2, 0.92f, "商铺"),
            [Style.Gas] = new(0.044f, 1, 2, 0.55f, "加油站"),
            [Style.Villa] = new(0.038f, 2, 3, 0.76f, "别墅"),
            [Style.Warehouse] = new(0.048f, 2, 3, 0.92f, "仓库"),
            [Style.Condo] = new(0.03f, 13, 19, 0.8f, "滨海公寓塔楼"),
            [Style.Brick] = new(0.03f, 5, 8, 0.92f, "老砖楼"),
            [Style.Modern] = new(0.03f, 9, 15, 0.84f, "现代格栅写字楼"),
            [Style.Spire] = new(0.03f, 12, 17, 0.78f, "装饰艺术摩天楼"),
            [Style.Mixed] = new(0.03f, 6, 10, 0.9f, "底商住宅楼"),
        };
        public static readonly string[] TowerColors = { "#c44dff", "#ff4f8b", "#3ec5ff", "#ffb23a", "#5cff9a" };
        static readonly ZoneKind[] TowerOrder = { ZoneKind.Table, ZoneKind.Cabinet, ZoneKind.Floor, ZoneKind.Table, ZoneKind.Floor, ZoneKind.Cabinet };

        public List<Zone> zones;
        public List<Building> buildings = new();
        public List<OpenLot> opens = new();   // 不盖楼的地块（纯装饰，不参与玩法）
        public List<Building> towers = new();
        public List<Building> stations = new();
        public Dictionary<int, Building> byId = new();

        public static bool IsRoad(int gx, int gy) => gx % CityConst.RoadEvery == 0 || gy % CityConst.RoadEvery == 0;

        public class Block { public Zone zone; public int gx, gy, wc, hc; public float a, b; }

        public static List<Block> Blocks(Zone z)
        {
            var list = new List<Block>();
            int cols = z.Cols, land = z.LandRows;
            for (int gy = 1; gy < land; gy += CityConst.RoadEvery)
                for (int gx = 1; gx < cols; gx += CityConst.RoadEvery)
                {
                    int wc = Mathf.Min(2, cols - gx), hc = Mathf.Min(2, land - gy);
                    if (wc <= 0 || hc <= 0) continue;
                    if (!z.HasBlock((gx - 1) / 3, (gy - 1) / 3)) continue;   // 12-08：缺掉的街区
                    list.Add(new Block { zone = z, gx = gx, gy = gy, wc = wc, hc = hc, a = (gx + wc / 2f) * CityConst.Cell, b = (gy + hc / 2f) * CityConst.Cell });
                }
            return list;
        }

        // 所有路口（分区坐标），追兵沿路网走
        public static (List<float> a, List<float> b) Intersections(Zone z)
        {
            var a = new List<float>(); var b = new List<float>();
            for (int gx = 0; gx < z.Cols; gx += CityConst.RoadEvery) a.Add((gx + 0.5f) * z.cell);
            for (int gy = 0; gy < z.Rows; gy += CityConst.RoadEvery) b.Add((gy + 0.5f) * z.cell);
            return (a, b);
        }

        struct Lot { public float da, db, w, d; }

        static List<Lot> Lots(Block blk, string plan)
        {
            float C = CityConst.Cell, Wk = CityConst.Walk;
            float W = blk.wc * C - Wk * 2, H = blk.hc * C - Wk * 2;
            float Half(int n) => n == 2 ? C - Wk - 0.004f : n * C - Wk * 2;
            float[] Offs(int n) => n == 2 ? new[] { -C / 2, C / 2 } : new[] { 0f };
            var r = new List<Lot>();
            if (plan == "one") r.Add(new Lot { w = W, d = H });
            else if (plan == "twoU") foreach (var da in Offs(blk.wc)) r.Add(new Lot { da = da, w = Half(blk.wc), d = H });
            else if (plan == "twoV") foreach (var db in Offs(blk.hc)) r.Add(new Lot { db = db, w = W, d = Half(blk.hc) });
            else foreach (var da in Offs(blk.wc)) foreach (var db in Offs(blk.hc)) r.Add(new Lot { da = da, db = db, w = Half(blk.wc), d = Half(blk.hc) });
            return r;
        }

        /// <summary>12-17 VR 楼形档案（VrLevels.Def.skyline）：Build 开头设，MR = null（照旧）</summary>
        public static string Skyline;

        // 每个街区怎么分、盖什么：返回 (分法, 楼型…)，楼型按地块轮流取
        static (string plan, Style[] styles) PlanBlock(Zone z, Block blk, Rng rng, ref bool gas)
        {
            // 都市布局：中心是摩天楼 / 现代写字楼 / 公寓塔楼，往外是写字楼、底商住宅、砖楼、公寓，最外圈才有零星商铺、停车楼、加油站。
            // 别墅只在柜顶偶尔出现；同一个街区尽量混不同楼型，避免一排长一样。
            (int w, string p, Style[] s)[] opts;
            float cx = Mathf.Abs(blk.a / z.w - 0.5f) * 2, cy = Mathf.Abs(blk.b / z.h - 0.5f) * 2;
            float rad = Mathf.Max(cx, cy);   // 0 = 正中，1 = 边缘
            bool front = blk.gy + blk.hc >= z.LandRows - 1;   // 靠玩家（或靠水）的一排
            var G = Style.Glass; var O = Style.Office; var D = Style.Deco; var A = Style.Apt; var P = Style.Garage; var S = Style.Shop;
            var V = Style.Villa; var W = Style.Warehouse; var C = Style.Condo; var B = Style.Brick; var M = Style.Modern; var X = Style.Spire; var Q = Style.Mixed;
            if (z.market && rad < 0.8f)
                // 夜市：一个街区切成四块（或两块）的老街楼，砖楼 / 底商住宅 / 公寓 / 一层商铺混着，楼挨楼
                opts = new[] { (4, "four", new[] { B, Q, S, A }), (3, "four", new[] { Q, B, Q, S }), (2, "twoU", new[] { Q, B }), (2, "twoV", new[] { B, Q }), (1, "four", new[] { S, Q, B, Q }) };
            else if (z.kind == ZoneKind.Cabinet)
                opts = new[] { (3, "twoU", new[] { B, Q }), (2, "four", new[] { B, A, Q, S }), (2, "one", new[] { Q }), (1, "twoU", new[] { V, B }), (1, "one", new[] { D }) };
            else if (z.harbor && front)
                opts = new[] { (4, "twoU", new[] { W, W }), (2, "one", new[] { W }), (1, "twoU", new[] { W, P }) };
            else if (z.id == "larm" || z.id == "rarm")
            {
                // 两侧城市臂紧挨着玩家：靠玩家那一半只盖矮楼（不挡视线、不贴脸），远端最高到中层写字楼，摩天楼留给前排
                float t = blk.a / z.w; bool near = z.id == "larm" ? t < 0.5f : t > 0.5f;
                opts = near
                    ? new[] { (3, "four", new[] { B, Q, S, A }), (3, "twoU", new[] { Q, B }), (2, "twoU", new[] { A, S }), (1, "one", new[] { P }) }
                    : new[] { (3, "one", new[] { O }), (3, "twoU", new[] { Q, B }), (2, "twoU", new[] { C, A }), (2, "twoV", new[] { O, Q }), (2, "four", new[] { B, Q, A, B }) };
            }
            else if (front && z.kind == ZoneKind.Table)
                opts = new[] { (3, "twoU", new[] { D, C }), (2, "one", new[] { C }), (2, "twoU", new[] { Q, D }), (1, "twoU", new[] { B, Q }) };
            else if (Skyline != null && Skyline != "downtown" && !(z.harbor && front))
            {
                // 12-17 区域楼形（VR）：同一套模块楼，按片区换楼型配比 —— rad：0 = 城区正中（玩家脚下），1 = 城区边缘（最远一圈）
                bool inner = rad < 0.45f, mid = rad < 0.75f;
                switch (Skyline)
                {
                    case "oldtown":     // 老街：一块切四块，砖楼 / 底商 / 商铺挨着，偶尔一栋老酒店
                        opts = inner ? new[] { (4, "four", new[] { B, Q, S, Q }), (3, "four", new[] { Q, B, A, B }), (2, "twoU", new[] { Q, B }), (1, "one", new[] { D }) }
                                     : new[] { (4, "four", new[] { B, Q, A, B }), (3, "twoU", new[] { Q, B }), (2, "twoV", new[] { A, Q }), (1, "one", new[] { D }), (1, "one", new[] { O }) };
                        break;
                    case "harbor":      // 滨海 / 港区：2-1 七号码头偏向工业仓库与港务写字楼，1-2/2-2 偏海滨公寓与酒店
                        if (VrLevels.On && VrLevels.Cur.id == "2-1")
                            opts = inner ? new[] { (4, "twoU", new[] { W, O }), (3, "one", new[] { W }), (2, "twoU", new[] { B, P }), (1, "one", new[] { M }) }
                                 : mid ? new[] { (4, "twoU", new[] { W, B }), (3, "one", new[] { O }), (2, "twoU", new[] { P, W }), (2, "four", new[] { B, Q, W, S }) }
                                       : new[] { (3, "twoU", new[] { W, P }), (3, "twoU", new[] { O, B }), (2, "four", new[] { B, Q, A, S }) };
                        else
                            opts = inner ? new[] { (4, "one", new[] { C }), (3, "twoU", new[] { C, D }), (2, "twoU", new[] { D, Q }), (1, "one", new[] { G }) }
                                 : mid ? new[] { (3, "twoU", new[] { C, A }), (3, "one", new[] { C }), (2, "twoU", new[] { D, Q }), (2, "four", new[] { A, Q, B, S }) }
                                       : new[] { (3, "twoU", new[] { A, Q }), (2, "one", new[] { C }), (2, "four", new[] { B, Q, A, S }), (2, "twoU", new[] { W, P }) };
                        break;
                    case "hub":         // 枢纽：整块一栋的宽胖写字楼 / 格栅楼，夹着停车楼；少高塔
                        opts = inner ? new[] { (4, "one", new[] { O }), (3, "one", new[] { M }), (2, "twoU", new[] { O, P }), (1, "one", new[] { G }) }
                             : mid ? new[] { (4, "one", new[] { O }), (3, "one", new[] { M }), (2, "twoU", new[] { P, O }), (2, "twoV", new[] { Q, O }) }
                                   : new[] { (3, "one", new[] { O }), (3, "twoU", new[] { P, Q }), (2, "one", new[] { M }), (2, "twoU", new[] { W, O }) };
                        break;
                    case "uptown":      // 山脚住宅：中低层公寓、砖楼、底商，偶尔一栋写字楼
                        opts = inner ? new[] { (4, "twoU", new[] { A, Q }), (3, "twoV", new[] { A, B }), (2, "one", new[] { A }), (1, "one", new[] { O }) }
                                     : new[] { (4, "twoU", new[] { A, B }), (3, "four", new[] { A, Q, B, S }), (2, "one", new[] { C }), (1, "twoU", new[] { V, A }) };
                        break;
                    case "industrial":  // 老厂区：仓库、砖楼厂房、停车楼成片，零星底商
                        opts = inner ? new[] { (4, "twoU", new[] { W, B }), (3, "one", new[] { W }), (3, "twoV", new[] { B, B }), (2, "twoU", new[] { P, B }) }
                                     : new[] { (4, "one", new[] { W }), (3, "twoU", new[] { W, B }), (2, "four", new[] { B, Q, B, S }), (2, "twoU", new[] { P, W }) };
                        break;
                    default:            // corporate 公司城：玻璃摩天楼 / 尖塔 / 格栅楼，砖楼和商铺很少
                        opts = inner ? new[] { (4, "one", new[] { G }), (4, "one", new[] { X }), (3, "one", new[] { M }), (1, "twoU", new[] { G, O }) }
                             : mid ? new[] { (4, "one", new[] { G }), (3, "one", new[] { M }), (3, "one", new[] { X }), (2, "one", new[] { O }) }
                                   : new[] { (3, "one", new[] { O }), (3, "one", new[] { G }), (2, "one", new[] { M }), (1, "twoU", new[] { Q, O }) };
                        break;
                }
            }
            else if (rad < 0.45f)
                opts = new[] { (4, "one", new[] { G }), (3, "one", new[] { X }), (3, "one", new[] { M }), (2, "one", new[] { C }), (2, "twoU", new[] { G, M }), (1, "twoV", new[] { C, O }) };
            else if (rad < 0.75f)
                opts = new[] { (3, "one", new[] { O }), (3, "twoU", new[] { Q, B }), (2, "one", new[] { M }), (2, "twoU", new[] { C, A }), (2, "twoV", new[] { O, Q }), (2, "four", new[] { B, Q, A, B }), (1, "one", new[] { G }) };
            else
            {
                if (!gas && rng.Chance(0.25f)) { gas = true; return ("one", new[] { Style.Gas }); }
                opts = new[] { (3, "four", new[] { B, Q, S, A }), (3, "twoU", new[] { Q, B }), (2, "twoU", new[] { A, B }), (1, "one", new[] { P }), (1, "four", new[] { S, B, A, Q }), (1, "one", new[] { O }) };
            }
            int sum = 0; foreach (var o in opts) sum += o.w;
            float r = rng.Next() * sum;
            foreach (var o in opts) { r -= o.w; if (r <= 0) return (o.p, o.s); }
            return (opts[^1].p, opts[^1].s);
        }

        int nextId = 1;
        /// <summary>12-10 VR：普通楼按“离玩家第几圈”限高（设计坐标 → 最多几层）；null = 不限</summary>
        System.Func<Zone, float, float, float> floorCap;
        Building Make(Zone z, float a, float b, BuildingKind kind, Style style, int h, float modH, float fw, float fd, Rng rng)
        {
            var bd = new Building { id = nextId++, zone = z, a = a, b = b, kind = kind, style = style, h = h, maxH = h, modH = modH, fw = fw, fd = fd, seed = rng.Int(0, 99999) };
            if (floorCap != null && kind == BuildingKind.House) bd.capH = floorCap(z, a, b);
            buildings.Add(bd); byId[bd.id] = bd;
            return bd;
        }

        public static CityLayout Build(List<Zone> zones, LevelSpec level, int seed = 7)
        {
            var c = new CityLayout { zones = zones };
            var rng = new Rng((uint)seed);
            Skyline = level.vr && VrLevels.On ? VrLevels.Cur.skyline : null;
            if (level.vr)
            {
                // 12-10 VR：楼到腰到胸（城区地面约在眼高 − 0.95m）—— 近圈（第 1 圈）楼高不超过 0.45m、中圈 0.6m（塔要比它们高出一截）、外两圈 0.85 / 1.15m（往外渐高，衬出纵深）。
                // 圈数 = 到玩家所在街区的切比雪夫距离（街区间距设计尺寸 0.3m）；高度按真实尺寸（× VrLevels.K）算
                // 12-10 用户：整座城都是市中心，要有高楼、不能一样高 → 近圈不动（伸手拆），往外三圈放宽到 0.75 / 1.0 / 1.35m
                // 12-17 用户：能打的楼再高一点，别让玩家低头玩。实测眼睛离地 0.85m、攻击区楼中位数只有 0.21m → 近圈上限提到 0.62m（到胸口），往外 0.85 / 1.1 / 1.45m
                float[] capH = { 0.62f, 0.62f, 0.85f, 1.1f, 1.45f };
                if (zones.Count > 0 && zones[0].market) capH = new[] { 0.48f, 0.48f, 0.62f, 0.8f, 1.2f };   // 夜市：老街矮楼，越往外才慢慢高起来
                // 12-17 区域楼形：老街 / 老厂区整体矮，枢纽外圈不冲高（宽胖的中层楼），公司城外圈最高（近圈都不动：伸手拆的高度不变）
                switch (Skyline)
                {
                    case "oldtown": capH = new[] { 0.48f, 0.48f, 0.62f, 0.8f, 1.1f }; break;
                    case "industrial": capH = new[] { 0.55f, 0.55f, 0.7f, 0.85f, 1.05f }; break;
                    case "hub": capH = new[] { 0.62f, 0.62f, 0.85f, 1.0f, 1.2f }; break;
                    case "uptown": capH = new[] { 0.62f, 0.62f, 0.8f, 0.95f, 1.25f }; break;
                    case "corporate": capH = new[] { 0.62f, 0.62f, 0.95f, 1.3f, 1.7f }; break;
                }
                // 真实层高要等搭模块时才知道（还随占地缩放），这里只记“最高多高”（设计尺寸），CityBuilder.BuildFromModules 按它减标准层
                c.floorCap = (z, a, b) =>
                {
                    int ring = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(a - z.w / 2), Mathf.Abs(b - z.h / 2)) / (3 * CityConst.Cell));
                    return capH[Mathf.Clamp(ring, 0, capH.Length - 1)] / VrLevels.K;
                };
            }
            var free = new Dictionary<Zone, List<Block>>();
            foreach (var z in zones) free[z] = rng.Shuffle(Blocks(z));
            var ground = zones.FindAll(z => free[z].Count > 0);
            bool HasFree(Zone z) => free[z].Count > 0;
            Zone PickZone(ZoneKind k) => ground.Find(z => z.kind == k && HasFree(z)) ?? ground.Find(HasFree);
            bool IsFront(Zone z, Block b) => b.gy + b.hc >= z.LandRows - 1;
            Block Take(Zone z, System.Predicate<Block> prefer)
            {
                var l = free[z]; if (l.Count == 0) return null;
                int i = prefer != null ? l.FindIndex(prefer) : 0; if (i < 0) i = 0;
                var b = l[i]; l.RemoveAt(i); return b;
            }
            // 手工布局：按街区坐标取（街区格子 gx = 1 + 3bx、gy = 1 + 3by）
            Block TakeAt(Zone z, Vector2Int at)
            {
                var l = free[z]; int i = l.FindIndex(b => (b.gx - 1) / 3 == at.x && (b.gy - 1) / 3 == at.y);
                if (i < 0) { Debug.LogWarning($"[怪兽] 手工布局：街区 {at} 不存在或已被占用"); return null; }
                var bk = l[i]; l.RemoveAt(i); return bk;
            }
            // VR：离玩家（城区正中）的距离
            float ToCenter(Zone z, float a, float b) => new Vector2(a - z.w / 2, b - z.h / 2).sqrMagnitude;
            int stationAt = 0;

            var partial = new List<(Zone z, Block blk, List<Lot> rest)>();   // 塔 / 电站所在街区里剩下的地块
            // 空间小的时候（安全区小）塔 + 电站最多占全部街区的四成，剩下的留给普通楼：塔数自动减少
            int blocks = 0; foreach (var z in zones) blocks += free[z].Count;
            int per = 1 + level.power + (level.backup ? 1 : 0);
            int towers = Mathf.Clamp(Mathf.Min(level.towers, Mathf.FloorToInt(blocks * 0.4f / per)), 1, level.towers);
            if (towers < level.towers) Debug.Log($"[怪兽] 空间较小（{blocks} 个街区）：封印塔 {level.towers} → {towers}");
            var rockOrder = zones.FindAll(z0 => z0.rock);
            { var east = rockOrder.Find(z0 => z0.id == "east"); if (east != null && rockOrder.Count > 2) { rockOrder.Remove(east); rockOrder.Insert(1, east); } }
            for (int i = 0; i < towers; i++)
            {
                Zone z = null; Block blk;
                if (level.towerBlocks != null)
                {
                    if (i >= level.towerBlocks.Length) break;
                    z = zones[0]; blk = TakeAt(z, level.towerBlocks[i]);
                }
                else
                {
                    // 12-08：现实入侵的几块城区轮着放塔（主城 → 右翼 → 左翼），放满了就顺延到下一块
                    for (int kk = 0; kk < rockOrder.Count && z == null; kk++) { var cz = rockOrder[(i + kk) % rockOrder.Count]; if (HasFree(cz)) z = cz; }
                    if (rockOrder.Count == 0) z = PickZone(TowerOrder[i % TowerOrder.Length]);
                    blk = z != null ? Take(z, z.kind == ZoneKind.Table ? b => !IsFront(z, b) : null) : null;
                }
                if (blk == null) break;
                // 11-11 用户：塔 / 电站的地基范围太大、周围太空 —— 原来各占一整个街区（20×20cm，塔才 8.5cm 宽，四周全是空广场）。
                // 现在塔只占街区四块地里的一块（靠玩家那排、左右随机），其余三块照常盖矮楼（见下面 partial）
                var tl = Lots(blk, "four"); int ti = 0;
                if (level.vr) { for (int k = 1; k < tl.Count; k++) if (ToCenter(z, blk.a + tl[k].da, blk.b + tl[k].db) < ToCenter(z, blk.a + tl[ti].da, blk.b + tl[ti].db)) ti = k; }
                else
                for (int k = 1; k < tl.Count; k++) if (tl[k].db > tl[ti].db + 1e-4f || (Mathf.Abs(tl[k].db - tl[ti].db) < 1e-4f && rng.Chance(0.5f))) ti = k;
                var tlot = tl[ti]; tl.RemoveAt(ti); partial.Add((z, blk, tl));
                float tfw = Mathf.Min(0.078f, Mathf.Min(tlot.w, tlot.d) - 0.006f);
                var t = c.Make(z, blk.a + tlot.da, blk.b + tlot.db, BuildingKind.Tower, Style.Tower, level.vr ? 9 : 6, 0.05f, tfw, tfw, rng);   // VR：塔加高，比中圈的楼高出一截
                t.lotW = tlot.w; t.lotD = tlot.d;
                ColorUtility.TryParseHtmlString(TowerColors[i % TowerColors.Length], out t.color);
                c.towers.Add(t);
            }
            Building AddStation(Building tower, bool backup)
            {
                Zone z; Block blk;
                if (level.stationBlocks != null)
                {
                    if (stationAt >= level.stationBlocks.Length) return null;
                    z = zones[0]; blk = TakeAt(z, level.stationBlocks[stationAt++]);
                }
                else
                {
                    var table = ground.Find(x => x.kind == ZoneKind.Table && HasFree(x));
                    if (level.near && table != null) z = table;
                    else
                    {
                        var others = ground.FindAll(x => x != tower.zone && HasFree(x));
                        z = others.Count > 0 && (rng.Chance(0.7f) || !HasFree(tower.zone)) ? rng.Pick(others) : (HasFree(tower.zone) ? tower.zone : ground.Find(HasFree));
                    }
                    blk = z != null ? Take(z, level.near && z.kind == ZoneKind.Table ? b => IsFront(z, b) : null) : null;
                }
                if (blk == null) return null;
                // 电站：2×2 的街区只占靠玩家的半边（两格宽一格深），另外半边两块地盖矮楼；本来就只有一格深 / 宽的街区占整块。
                // 电站等比缩到地块里（原来固定 12×9cm，最前排一格深的街区只有 7.6cm 深，电站和广场都铺到了人行道和马路上）
                Lot sl; var rest = new List<Lot>();
                if (blk.wc >= 2 && blk.hc >= 2)
                {
                    var halves = Lots(blk, "twoV"); int hi = halves[0].db > halves[1].db ? 0 : 1;
                    bool alongU = false;
                    if (level.vr)
                    {
                        // 12-10 VR：前后分半、左右分半的四个半块里，取离玩家最近的那块（街区在玩家正侧方时就按左右分半），站着伸手就能拍到
                        var cand = new List<(Lot l, bool u)>(); foreach (var q in halves) cand.Add((q, false)); foreach (var q in Lots(blk, "twoU")) cand.Add((q, true));
                        int bi = 0; for (int k = 1; k < cand.Count; k++) if (ToCenter(z, blk.a + cand[k].l.da, blk.b + cand[k].l.db) < ToCenter(z, blk.a + cand[bi].l.da, blk.b + cand[bi].l.db)) bi = k;
                        sl = cand[bi].l; alongU = cand[bi].u;
                    }
                    else sl = halves[hi];
                    foreach (var q in Lots(blk, "four")) if (alongU ? Mathf.Sign(q.da) != Mathf.Sign(sl.da) : Mathf.Sign(q.db) != Mathf.Sign(sl.db)) rest.Add(q);
                }
                else sl = Lots(blk, "one")[0];
                partial.Add((z, blk, rest));
                float sfw = Mathf.Min(0.11f, sl.w - 0.02f, (sl.d - 0.008f) * 16f / 12f), sfd = sfw * 12f / 16f;
                var s = c.Make(z, blk.a + sl.da, blk.b + sl.db, BuildingKind.Station, Style.Station, 1, 0.036f, sfw, sfd, rng);
                s.lotW = sl.w; s.lotD = sl.d;
                s.towerId = tower.id; s.color = tower.color; s.backup = backup;
                c.stations.Add(s);
                return s;
            }
            foreach (var t in c.towers)
            {
                for (int k = 0; k < level.power; k++) { var s = AddStation(t, false); if (s != null) t.powerIds.Add(s.id); }
                if (level.backup) { var s = AddStation(t, true); if (s != null) t.backupId = s.id; }
            }
            if (level.chain) for (int k = 1; k < c.towers.Count; k++) c.towers[k].chainPrev = c.towers[k - 1].id;

            // 塔 / 电站街区里剩下的地块：12-18 强制错开风格与层高，彻底消除全城正前方“双胞胎复制楼”
            foreach (var (pz, pblk, rest) in partial)
            {
                Style prevSt = (Style)(-1); int prevH = -1;
                foreach (var lot in rest)
                {
                    var pool = pz.kind == ZoneKind.Cabinet ? new[] { Style.Brick, Style.Mixed } : new[] { Style.Brick, Style.Mixed, Style.Apt, Style.Shop };
                    var st = pool[rng.Int(0, pool.Length - 1)];
                    if (st == prevSt && pool.Length > 1) st = pool[(System.Array.IndexOf(pool, st) + 1 + rng.Int(0, pool.Length - 2)) % pool.Length];
                    var PS = Styles[st];
                    int ph = st == Style.Shop ? 1 : Mathf.Clamp(rng.Int(PS.hMin, Mathf.Min(PS.hMax, 5)), PS.hMin, 5);
                    if (ph == prevH && st != Style.Shop) ph = ph >= 4 ? ph - 1 : ph + 1;
                    prevSt = st; prevH = ph;
                    float pf = PS.fill * rng.Range(0.86f, 0.96f);
                    var pb = c.Make(pz, pblk.a + lot.da, pblk.b + lot.db, BuildingKind.House, st, ph, PS.modH, lot.w * pf, lot.d * pf, rng);
                    pb.lotW = lot.w; pb.lotD = lot.d;
                }
            }

            foreach (var z in zones)
            {
                bool gas = false;
                foreach (var blk in free[z])
                {
                    // 12-12 VR 招牌楼：整块一栋写字楼（关名灯箱挂它正面，见 VrLevels.SignBlock）
                    bool signB = level.vr && z.SignBlock((blk.gx - 1) / 3, (blk.gy - 1) / 3);
                    var (plan, styles) = signB ? ("one", new[] { VrLevels.On && VrLevels.Cur.id is "2-1" or "4-1" ? Style.Brick : Style.Office }) : PlanBlock(z, blk, rng, ref gas);   // 12-17 码头 / 老厂区的招牌楼是红砖老楼（墙上刷大字 / 挂铁皮厂名）
                    var lots = Lots(blk, plan);
                    for (int k = 0; k < lots.Count; k++)
                    {
                        var lot = lots[k];
                        // 边缘渐稀：离城区边缘 D 以内，越靠外越容易空地（露出真实桌面），最外圈只剩两成左右；港口靠水那排码头不稀
                        float la = blk.a + lot.da, lb = blk.b + lot.db;
                        float edge = Mathf.Min(Mathf.Min(la, z.w - la), Mathf.Min(lb, z.h - lb));
                        float D = Mathf.Min(0.26f, 0.22f * Mathf.Min(z.w, z.h)) * (Mathf.Min(z.w, z.h) < 1.0f ? 0.35f : 1f);   // 小城区（原地模式）边缘只稀薄一点点，不然楼太少
                        float e = Mathf.Clamp01(edge / D);
                        bool dock = z.harbor && IsFront(z, blk);
                        // 11-09：边缘不再“渐稀”成空地（用户：边缘一排红绿灯、空着不合理，应该摆楼）——边缘照样盖楼，只是更矮（见下面 ek）
                        // 不是每块地都盖楼：一部分做成停车场 / 街心公园 / 广场 / 球场 / 工地（中心少、往外多；柜顶和码头不做）
                        float rad0 = Mathf.Max(Mathf.Abs(la / z.w - 0.5f), Mathf.Abs(lb / z.h - 0.5f)) * 2;
                        if (!dock && !signB && z.kind != ZoneKind.Cabinet && rng.Next() < Mathf.Lerp(0.07f, 0.2f, rad0) * (Mathf.Min(z.w, z.h) < 1.0f ? 0.3f : 1f) * (z.rock ? 0.45f : 1f) * (z.market && rad0 < 0.8f ? 0.25f : 1f))   // 12-08 现实入侵：用户要多放楼，空地少一半
                        {
                            bool big = lot.w > 0.12f && lot.d > 0.12f;
                            string[] kinds = big ? new[] { "park", "parking", "construction", "plaza", "park", "parking" } : new[] { "parking", "park", "plaza", "court", "parking" };
                            c.opens.Add(new OpenLot { zone = z, a = la, b = lb, w = lot.w - 0.004f, d = lot.d - 0.004f, kind = kinds[rng.Int(0, kinds.Length - 1)], seed = rng.Int(0, 99999) });
                            continue;
                        }
                        var style = styles[k % styles.Length];
                        var S = Styles[style];
                        int h = rng.Int(S.hMin, S.hMax);
                        // 摩天楼越靠中心越高，形成天际线
                        // （12-10 VR：玩家就站在中心、城市一直铺到地平线 —— 不按中心 / 边缘排高矮，摩天楼在自己的层数范围里随机，只受分圈限高）
                        if (!level.vr && (style == Style.Glass || style == Style.Spire || style == Style.Modern || style == Style.Condo))
                        {
                            float cc = 1 - Mathf.Min(1, Mathf.Max(Mathf.Abs(blk.a / z.w - 0.5f), Mathf.Abs(blk.b / z.h - 0.5f)) * 2.0f);
                            h = Mathf.RoundToInt(S.hMin + (S.hMax - S.hMin) * (0.35f + 0.65f * cc) * rng.Range(0.85f, 1.05f));
                        }
                        // 边缘过渡：离城区边缘越近越矮，天际线从中间往外落下来
                        float ek = level.vr ? 1f : Mathf.Lerp(0.3f, 1f, e);
                        if (ek < 1) h = Mathf.Max(S.hMin, Mathf.RoundToInt(h * ek));
                        // 12-17 VR：楼整体加高（玩家不用一直低头），但约两成保持原高 —— 高低错落、不全是高楼；矮楼类加得少一点（老街 / 商铺还是矮的）
                        if (level.vr && !signB && rng.Next() > 0.2f)
                        {
                            bool low = style == Style.Brick || style == Style.Shop || style == Style.Garage;
                            h = Mathf.Max(S.hMin, Mathf.RoundToInt(h * (low ? rng.Range(1.3f, 1.7f) : rng.Range(1.6f, 2.2f))));
                        }
                        float f = S.fill * rng.Range(0.9f, 1f);
                        // 12-17 区域楼形的体量：枢纽的楼占满地块（宽胖的块）、公司城 / 滨海的高楼收窄（细高）、老街 / 老厂区挨得更紧
                        if (level.vr && !signB)
                        {
                            bool tallS = style == Style.Glass || style == Style.Spire || style == Style.Modern || style == Style.Condo;
                            switch (Skyline)
                            {
                                case "hub": f = Mathf.Min(0.97f, f * 1.1f); break;
                                case "corporate": case "harbor": if (tallS) f *= 0.86f; break;
                                case "oldtown": case "industrial": f = Mathf.Min(0.97f, f * 1.06f); break;
                            }
                        }
                        float fd = lot.d * (style == Style.Glass || style == Style.Spire ? S.fill * rng.Range(0.85f, 1f) * f / S.fill : f);   // 12-17 尖塔 / 玻璃楼的进深也跟着体量系数走
                        // 码头那排：靠水留出 6cm 的码头作业带（岸桥、集装箱堆场在这），楼往里收
                        float lotD = lot.d, lotB = blk.b + lot.db;
                        if (dock) { float cut = Mathf.Min(0.06f, lotD * 0.45f); lotD -= cut; lotB -= cut * 0.5f; fd = Mathf.Min(fd, lotD * f); }
                        if (signB) { h = S.hMax; f = 0.96f; fd = lotD * 0.94f; }   // 长宽都铺满地块（港湾关城区转了 90°，朝玩家的可能是进深那面），层数给足，再按 SignRoof 封顶
                        var hb = c.Make(z, blk.a + lot.da, lotB, BuildingKind.House, style, h, S.modH, lot.w * f, fd, rng);
                        hb.lotW = lot.w; hb.lotD = lotD;
                        if (signB) hb.capH = VrLevels.SignRoof / VrLevels.K;
                    }
                }
            }
            // 12-08 郊区小地块：草地上 1～4 栋矮楼（独栋、车库、小仓库、小商铺），偶尔一角是小树林 / 小停车场
            foreach (var z in zones)
            {
                if (z.lots == null) continue;
                for (int bx = 0; bx < z.lots.GetLength(0); bx++)
                    for (int by = 0; by < z.lots.GetLength(1); by++)
                    {
                        if (!z.HasLot(bx, by)) continue;
                        int gx = 1 + 3 * bx, gy = 1 + 3 * by, wc = Mathf.Min(2, z.Cols - gx), hc = Mathf.Min(2, z.LandRows - gy);
                        if (wc <= 0 || hc <= 0) continue;
                        var blk = new Block { zone = z, gx = gx, gy = gy, wc = wc, hc = hc, a = (gx + wc / 2f) * CityConst.Cell, b = (gy + hc / 2f) * CityConst.Cell };
                        string plan = rng.Chance(0.55f) ? "four" : rng.Chance(0.6f) ? "twoU" : "twoV";
                        var pool = new[] { Style.Villa, Style.Villa, Style.Villa, Style.Shop, Style.Warehouse, Style.Garage, Style.Brick };
                        foreach (var lot in Lots(blk, plan))
                        {
                            float la = blk.a + lot.da, lb = blk.b + lot.db;
                            if (rng.Chance(0.16f)) { c.opens.Add(new OpenLot { zone = z, a = la, b = lb, w = lot.w - 0.004f, d = lot.d - 0.004f, kind = rng.Chance(0.6f) ? "park" : "parking", seed = rng.Int(0, 99999) }); continue; }
                            var st = pool[rng.Int(0, pool.Length - 1)]; var S = Styles[st];
                            int h = st == Style.Garage ? 2 : st == Style.Brick ? rng.Int(2, 3) : rng.Int(S.hMin, S.hMax);
                            float f = S.fill * rng.Range(0.72f, 0.86f);   // 院子大一点：郊区的楼不顶满地块
                            var hb = c.Make(z, la, lb, BuildingKind.House, st, h, S.modH, lot.w * f, lot.d * f, rng);
                            hb.lotW = lot.w; hb.lotD = lot.d;
                        }
                    }
            }
            return c;
        }

        /// <summary>
        /// 12-08「现实入侵」布局（第二版，照概念图 15）。PICO 反馈：游玩区生成在身上、要退到守护区后缘才看得清；三块区有两块够不着。
        /// 用户定：不要桌子；一座连成一片的城；地面有厚度、有高低（可以带一点沙盘感）；城市不拉伸；桥要好看。
        /// 第一版把两翼斜着摆、各自留出很宽的缝 → 像三块分开的板，中间的缝是楔形、桥只能斜着悬空搭。现在：
        ///   · 三块朝向一致、排成一排：主城在中间（高一层的台地），港口区（左翼，低一层，靠玩家那几行是水）直接贴着主城左边，
        ///     右翼和主城一样高，隔一道笔直的峡谷（CanyonW），桥垂直跨过去、两头落在马路上；
        ///   · 尺寸按“格”取（设计尺寸 3n+1 格）：两条外边都是马路，主城和右翼的马路行对齐，桥正好接上；
        ///   · 硬规则：城区（含 2cm 余量）全部在安全区里、最远一排伸手够得到、不伸到身体两侧；放不下就缩小，再放不下就不放。
        /// 返回：[0] 主城，其后是左翼（id "west"）、右翼（id "east"）。
        /// </summary>
        public const float CanyonW = 0.08f;   // 主城和右翼之间的峡谷宽（真实尺寸）
        public const float TerraceH = 0.03f;  // 主城台地比港口区高多少
        /// <summary>k 返回城市比例（0.7 或 0.5）：MonsterMR 生成时用同一个比例，按格对齐的尺寸才是整数格</summary>
        public static List<Zone> Invasion(System.Func<Vector2, bool> inside, Vector2 player, float headY, bool stationary, int sides, float heightOffset, out float k)
        {
            // 12-08 第四版：城市比例固定 0.6（用户：在安全范围内尽量多放城市、多放楼 —— 楼比以前小一点，同样的地方放得更多）
            // 安全区小（原地 / 坐着，内切半径 0.9m 左右）时 0.6 倍只摆得下一两排：再试 0.5 倍，街区明显多（≥ 1.35 倍）就用小一档的
            k = 0.6f;
            var zones = InvasionK(inside, player, headY, stationary, sides, heightOffset, k, 7 + sides * 31);
            var z5 = InvasionK(inside, player, headY, stationary, sides, heightOffset, 0.5f, 7 + sides * 31);
            if (Count(z5) >= Count(zones) * 1.35f) { zones = z5; k = 0.5f; }
            Log(zones, k);
            return zones;
        }
        static string ZoneName(string id) => id switch { "table" => "主城", "west" => "前排左", "east" => "前排右", "larm" => "左臂", "rarm" => "右臂", "river_w" => "左河（前）", "river_l" => "左河（臂）", _ => id };
        static int Count(List<Zone> zs) { int n = 0; foreach (var z in zs) for (int bx = 0; bx < z.BX; bx++) for (int by = 0; by < z.BY; by++) if (z.HasBlock(bx, by)) n++; return n; }
        static void Log(List<Zone> zones, float k)
        {
            var log = new System.Text.StringBuilder($"[怪兽] 布局（现实入侵，比例 {k}）：");
            foreach (var z in zones)
            {
                int n = 0; for (int bx = 0; bx < z.BX; bx++) for (int by = 0; by < z.BY; by++) if (z.HasBlock(bx, by)) n++;
                log.Append($"{ZoneName(z.id)} {z.w:0.00}×{z.h:0.00}m {(z.LandRows <= 0 ? "水面" : n + " 个街区")}；");
            }
            Debug.Log(log.ToString());
        }

        // 12-08 第四版（用户：边缘别全是方方正正的块、城市边缘规划别这么死板；注意河的位置，现在很不舒服；
        // 在安全范围内尽量多放城市、多放楼）。
        // 还是一座连片的城（前排主城 + 左边低一层 + 右边隔峡谷，关卡往后再加左臂 / 右臂），但每块城区不再是整块长方形：
        //   · 先把每块城区的外框放大到够大，再一个街区一个街区地取舍：街区连同四周马路都在安全区里、伸手够得到、
        //     不贴身（离身体中线 ≥ 32cm）、不在身后的才留下 —— 城市轮廓自然顺着安全区的弧线错落，安全区里能用的地方都铺上；
        //   · 再在自由边上随机缺掉一些街区（不断开城市、不缺接缝处的），轮廓有进有出，不是一圈整齐的环路；
        //   · 河不再贴着玩家身边走：只留峡谷里那条（见函数末尾）。
        // 关卡越往后越多：sides 0 = 主城 + 前排左；1 = 再加前排右（峡谷、桥、瀑布）；2 = 再加左臂；3 = 再加右臂。
        static List<Zone> InvasionK(System.Func<Vector2, bool> inside, Vector2 player, float headY, bool stationary, int sides, float heightOffset, float K, int seed)
        {
            bool seated = headY < 1.32f;
            float topY = (seated ? Mathf.Clamp(headY - 0.5f, 0.6f, 0.78f) : Mathf.Clamp(headY - 0.62f, 0.85f, 1.05f)) + heightOffset;
            float near = seated ? 0.36f : stationary ? 0.42f : 0.48f;
            float reach = seated ? 0.86f : stationary ? 0.92f : 1.25f;
            float far = reach + 0.12f;
            float SafeM = stationary || seated ? 0 : 0.02f;
            const float Body = 0.32f;   // 离玩家身体中线至少这么远
            float Cl = CityConst.Cell * K, P3 = 3 * Cl;
            float zN = player.y + near;
            int mb = Mathf.Clamp(Mathf.FloorToInt((far - near - Cl) / P3), 1, 5);
            float D = (3 * mb + 1) * Cl, zF = zN + D;
            // 主城宽 19 格、两侧外框 16 格（放大了，靠街区取舍收回来）。19 = 3×6+1：左臂内沿正好落在主城第二条竖路上（离身体 ≥ 32cm、
            // 和主城重叠一整个街区，安全区很小、前排左放不下时左臂也连着主城），外沿正好和前排左的外沿齐（河是一条直线）
            float W = (3 * 6 + 1) * Cl, SW = (3 * 5 + 1) * Cl;
            float mx0 = player.x - W / 2, mx1 = mx0 + W;
            Zone Z(string id, Vector3 o, Vector3 u, Vector3 v, float w, float h) => new(id, ZoneKind.Table, o, u, v, w, h) { rock = true, cell = Cl };
            var zones = new List<Zone>();
            var main = Z("table", new Vector3(mx0, topY, zF), Vector3.right, Vector3.back, W, D); zones.Add(main);
            var west = Z("west", new Vector3(mx0 - SW, topY - TerraceH, zF), Vector3.right, Vector3.back, SW, D); zones.Add(west);
            Zone east = null, larm = null, rarm = null;
            if (sides >= 1) zones.Add(east = Z("east", new Vector3(mx1 + CanyonW, topY, zF), Vector3.right, Vector3.back, SW, D));
            int na = Mathf.Clamp(Mathf.FloorToInt((zN - (player.y - 0.15f) - Cl) / P3), 1, 4); float L = (3 * na + 1) * Cl;
            if (sides >= 2)
            {
                // 左臂：v 指向玩家（+x），u = +z。内沿 = 主城第二条竖路（mx0 + 3 格），宽 19 格 → 外沿和前排左的外沿齐
                float inner = Mathf.Min(mx0 + P3, player.x - Body), H = SW + P3;
                zones.Add(larm = Z("larm", new Vector3(inner - H, west.origin.y - TerraceH, zN - L), Vector3.forward, Vector3.right, L, H));
            }
            if (sides >= 3 && east != null)
            {
                // 右臂：v 指向玩家（−x），u = −z。内沿 = 主城倒数第二条竖路
                float inner = Mathf.Max(mx1 - P3, player.x + Body), H = SW + P3;
                zones.Add(rarm = Z("rarm", new Vector3(inner + H, east.origin.y - TerraceH, zN), Vector3.back, Vector3.left, L, H));
            }

            // ── 逐个街区取舍 ──
            Vector2 W2(Zone z, float a, float b) { var p = z.Point(a, b); return new Vector2(p.x, p.z); }
            Rect BlockRect(Zone z, int bx, int by)
            {
                var c0 = W2(z, 3 * bx * Cl, 3 * by * Cl); var c1 = W2(z, Mathf.Min(z.w, (3 * bx + 4) * Cl), Mathf.Min(z.h, (3 * by + 4) * Cl));
                return Rect.MinMaxRect(Mathf.Min(c0.x, c1.x), Mathf.Min(c0.y, c1.y), Mathf.Max(c0.x, c1.x), Mathf.Max(c0.y, c1.y));
            }
            bool Valid(Rect r)
            {
                // 街区连同四周马路：马路中线以内要在安全区里（最外一圈马路的外侧半格可以压到安全区的余量上）
                float hc = Cl * 0.5f; var rs = Rect.MinMaxRect(r.xMin + hc, r.yMin + hc, r.xMax - hc, r.yMax - hc);
                foreach (var c in new[] { new Vector2(rs.xMin, rs.yMin), new Vector2(rs.xMax, rs.yMin), new Vector2(rs.xMax, rs.yMax), new Vector2(rs.xMin, rs.yMax) })
                {
                    if ((c - player).magnitude > far || c.y < player.y - 0.15f) return false;
                    foreach (var d in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) }) if (!inside(c + d * SafeM)) return false;
                }
                var q = new Vector2(Mathf.Clamp(player.x, r.xMin, r.xMax), Mathf.Clamp(player.y, r.yMin, r.yMax));
                return (q - player).magnitude >= Body;
            }
            foreach (var z in zones) { z.mask = new bool[z.BX, z.BY]; for (int bx = 0; bx < z.BX; bx++) for (int by = 0; by < z.BY; by++) z.mask[bx, by] = Valid(BlockRect(z, bx, by)); }
            // 有峡谷时（前排右靠主城那列有街区），右臂正对峡谷出口的那几块不要：瀑布要落得下去
            if (rarm != null && east != null)
            {
                bool canyon = false; for (int by = 0; by < east.BY; by++) canyon |= east.mask[0, by];
                if (canyon)
                    for (int bx = 0; bx < rarm.BX; bx++) for (int by = 0; by < rarm.BY; by++)
                    {
                        var r = BlockRect(rarm, bx, by);
                        if (r.xMin < mx1 + CanyonW + 0.03f && r.xMax > mx1 - 0.03f && r.yMax > zN - 0.1f) rarm.mask[bx, by] = false;
                    }
            }

            // 街区图：同一块城区里上下左右相邻；不同城区之间外框贴着（或隔着峡谷）也算相邻
            var nodes = new List<(Zone z, int bx, int by, Rect r)>();
            foreach (var z in zones) for (int bx = 0; bx < z.BX; bx++) for (int by = 0; by < z.BY; by++) if (z.mask[bx, by]) nodes.Add((z, bx, by, BlockRect(z, bx, by)));
            int N = nodes.Count;
            var adj = new List<int>[N]; var cross = new bool[N];
            for (int i = 0; i < N; i++) adj[i] = new List<int>();
            for (int i = 0; i < N; i++)
                for (int j = i + 1; j < N; j++)
                {
                    var (zi, bxi, byi, ri) = nodes[i]; var (zj, bxj, byj, rj) = nodes[j];
                    bool nb;
                    if (zi == zj) nb = Mathf.Abs(bxi - bxj) + Mathf.Abs(byi - byj) == 1;
                    else
                    {
                        float ox = Mathf.Min(ri.xMax, rj.xMax) - Mathf.Max(ri.xMin, rj.xMin), oz = Mathf.Min(ri.yMax, rj.yMax) - Mathf.Max(ri.yMin, rj.yMin);
                        nb = (ox > Cl && oz > -0.1f) || (oz > Cl && ox > -0.1f);
                        if (nb) { cross[i] = true; cross[j] = true; }
                    }
                    if (nb) { adj[i].Add(j); adj[j].Add(i); }
                }
            var alive = new bool[N]; for (int i = 0; i < N; i++) alive[i] = true;
            int root = -1; float rd = 1e9f;
            for (int i = 0; i < N; i++) if (nodes[i].z == main) { float d = (nodes[i].r.center - new Vector2(player.x, zN)).magnitude; if (d < rd) { rd = d; root = i; } }
            int Reach()
            {
                if (root < 0) return 0;
                var seen = new bool[N]; var st = new Stack<int>(); st.Push(root); seen[root] = true; int c = 0;
                while (st.Count > 0) { int i = st.Pop(); c++; foreach (int j in adj[i]) if (alive[j] && !seen[j]) { seen[j] = true; st.Push(j); } }
                for (int i = 0; i < N; i++) if (!seen[i]) alive[i] = false;   // 连不上主城的街区不要
                return c;
            }
            Reach();
            // 自由边上随机缺几块（有进有出）：只缺城区自己边上的街区，接缝 / 峡谷两边的不缺；缺完城市还得连成一片
            var rng = new Rng((uint)seed);
            var cand = new List<int>();
            for (int i = 0; i < N; i++)
            {
                if (!alive[i] || cross[i] || i == root) continue;
                int inZone = 0; foreach (int j in adj[i]) if (nodes[j].z == nodes[i].z) inZone++;
                if (inZone <= 3) cand.Add(i);
            }
            cand = rng.Shuffle(cand);
            int alive0 = 0; for (int i = 0; i < N; i++) if (alive[i]) alive0++;
            int cut = 0, cap = Mathf.RoundToInt(alive0 * 0.16f);
            foreach (int i in cand)
            {
                if (cut >= cap || !rng.Chance(0.4f)) continue;
                int left = 0; for (int j = 0; j < N; j++) if (alive[j] && j != i && nodes[j].z == nodes[i].z) left++;
                if (left < 2) continue;
                alive[i] = false;
                var keep = (bool[])alive.Clone(); int want = 0; for (int j = 0; j < N; j++) if (alive[j]) want++;
                if (Reach() != want) { System.Array.Copy(keep, alive, N); alive[i] = true; continue; }
                cut++;
            }
            foreach (var z in zones) z.mask = new bool[z.BX, z.BY];
            for (int i = 0; i < N; i++) if (alive[i]) nodes[i].z.mask[nodes[i].bx, nodes[i].by] = true;
            // 12-08 用户：城市边缘别留太空 —— 缺掉的街区（随机缺的、连不上主城的；都在安全区里、够得着）只要挨着留下的街区，
            // 就做成“郊区小地块”：草地上盖几栋独栋 / 车库 / 小仓库 / 小商铺（和别的楼一样能拆），不铺马路
            foreach (var z in zones) z.lots = new bool[z.BX, z.BY];
            for (int i = 0; i < N; i++)
            {
                if (alive[i]) continue; var (lz, lbx, lby, _) = nodes[i];
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (lz.HasBlock(lbx + dx, lby + dy)) { lz.lots[lbx, lby] = true; break; }
            }

            // 外框收到刚好包住留下的街区（整列 / 整排都缺了就把框缩进去，格子对齐不变）
            foreach (var z in zones) Trim(z, P3);
            zones.RemoveAll(z => z != main && z.BX * z.BY > 0 && !AnyBlock(z));
            if (!zones.Contains(west)) west = null;
            if (!zones.Contains(east)) east = null;
            if (!zones.Contains(larm)) larm = null;

            // 河：只留主城和前排右之间那道峡谷里的河（从城中间穿过，靠玩家那头泻成瀑布）。
            // 原来左边那条港口水道（前排左靠玩家的两行 / 左臂靠玩家那侧）贴着玩家身边走，用户觉得很不舒服，去掉；
            // 城市外沿现在是错落的，直的水道也贴不上去。没有港口时巡逻艇自动换成警车（MonsterGame.Spawn）。
            Seams(zones, Cl);
            return zones;
        }

        // 标出每块城区哪些边外面紧挨着别的城区的街区（含隔着峡谷的对岸）
        static void Seams(List<Zone> zones, float Cl)
        {
            bool Other(Zone z, Vector3 p)
            {
                foreach (var o in zones)
                {
                    if (o == z) continue;
                    var d = p - o.origin; float a = Vector3.Dot(d, o.u), b = Vector3.Dot(d, o.v);
                    if (a < 0 || b < 0 || a > o.w || b > o.h) continue;
                    if (o.HasBlock(Mathf.FloorToInt(a / (3 * Cl)), Mathf.FloorToInt(b / (3 * Cl)))) return true;
                    // 落在对方的路上：看两边最近的街区
                    int bx = Mathf.FloorToInt((a - Cl) / (3 * Cl)), by = Mathf.FloorToInt((b - Cl) / (3 * Cl));
                    if (o.HasBlock(bx, by) || o.HasBlock(bx + 1, by) || o.HasBlock(bx, by + 1) || o.HasBlock(bx + 1, by + 1)) return true;
                }
                return false;
            }
            bool Out(Zone z, float a, float b, Vector2 dir)
            {
                foreach (float off in new[] { 0.5f * Cl, 1.5f * Cl, CanyonW + 0.5f * Cl, CanyonW + 1.5f * Cl })
                    if (Other(z, z.Point(a + dir.x * off, b + dir.y * off))) return true;
                return false;
            }
            foreach (var z in zones)
            {
                if (z.mask == null) continue;
                z.sA0 = new bool[z.BY]; z.sA1 = new bool[z.BY]; z.sB0 = new bool[z.BX]; z.sB1 = new bool[z.BX];
                for (int by = 0; by < z.BY; by++)
                {
                    float b = (3 * by + 2) * Cl;
                    z.sA0[by] = Out(z, 0, b, Vector2.left); z.sA1[by] = Out(z, z.w, b, Vector2.right);
                }
                for (int bx = 0; bx < z.BX; bx++)
                {
                    float a = (3 * bx + 2) * Cl;
                    z.sB0[bx] = Out(z, a, 0, Vector2.down); z.sB1[bx] = Out(z, a, z.h, Vector2.up);
                }
            }
        }

        static bool AnyBlock(Zone z) { for (int bx = 0; bx < z.BX; bx++) for (int by = 0; by < z.BY; by++) if (z.HasBlock(bx, by)) return true; return false; }

        // 去掉外框里整列 / 整排都没有街区的那几条（每条 = 一个街区 + 一条路，3 格），原点跟着挪，格子对齐不变
        static void Trim(Zone z, float P3)
        {
            if (z.mask == null || !AnyBlock(z)) return;
            bool Col(int bx) { for (int by = 0; by < z.BY; by++) if (z.HasBlock(bx, by)) return true; return false; }
            bool Row(int by) { for (int bx = 0; bx < z.BX; bx++) if (z.HasBlock(bx, by)) return true; return false; }
            void Remap(int dx, int dy, int nbx, int nby)
            {
                var m = new bool[nbx, nby];
                for (int bx = 0; bx < nbx; bx++) for (int by = 0; by < nby; by++) { int sx = bx + dx, sy = by + dy; m[bx, by] = sx < z.mask.GetLength(0) && sy < z.mask.GetLength(1) && z.mask[sx, sy]; }
                if (z.lots != null)
                {
                    var l = new bool[nbx, nby];
                    for (int bx = 0; bx < nbx; bx++) for (int by = 0; by < nby; by++) { int sx = bx + dx, sy = by + dy; l[bx, by] = sx < z.lots.GetLength(0) && sy < z.lots.GetLength(1) && z.lots[sx, sy]; }
                    z.lots = l;
                }
                z.mask = m;
            }
            while (z.BX > 1 && !Col(0)) { z.origin += z.u * P3; z.w -= P3; Remap(1, 0, z.BX, z.BY); }
            while (z.BX > 1 && !Col(z.BX - 1)) { z.w -= P3; Remap(0, 0, z.BX, z.BY); }
            while (z.BY > 1 && !Row(0)) { z.origin += z.v * P3; z.h -= P3; Remap(0, 1, z.BX, z.BY); }
            while (z.BY > 1 && !Row(z.BY - 1)) { z.h -= P3; Remap(0, 0, z.BX, z.BY); }
        }


        /// <summary>
        /// 按系统安全区排布（11-08 用户第三轮：场景必须在安全区内；站着玩要舒服）。
        /// inside(p) 判断水平面上的点是否在安全区里（已留余量）；player 是玩家站的位置，玩家面朝 +Z。
        ///   · 主桌在正前方，近边离玩家 0.30m；在“家具外轮廓四角都在安全区内、最远处伸手够得到”的前提下尽量大；
        ///   · 空间够才加：左边一个高柜（比桌高 0.25m）；桌子侧面的真实地板上铺一条长河道（11-09 用户要求河放地上、长一点）；
        ///   · 桌面高度 = 头高 − 0.62m（0.85～1.05m）：站着看城市约低头 40°，不用一直弯腰。
        /// </summary>
        public static List<Zone> FitRoom(System.Func<Vector2, bool> inside, Vector2 player, float headY, bool stationary, float heightOffset = 0)
        {
            // 11-13 用户：不强制站着玩，站着坐着都行 —— 头低于 1.32m 当作坐着：虚拟桌按书桌高度（头下方 0.5m，0.6～0.78m），
            // 桌子更浅（最深 0.6m）、离身体更近（0.24m），坐着不用起身就够得到最远一排
            bool seated = headY < 1.32f;
            float topY = (seated ? Mathf.Clamp(headY - 0.5f, 0.6f, 0.78f) : Mathf.Clamp(headY - 0.62f, 0.85f, 1.05f)) + heightOffset;   // heightOffset：设置里的“城市高度”
            float reach = seated ? 0.86f : stationary ? 0.88f : 1.3f;      // 最远处离玩家（坐着 / 站着不走 / 能走动）
            const float Over = 0.08f;                      // 家具（底座 + 木框 + 桌面）比城区每边多出来的
            bool Fits(float x0, float z0, float x1, float z1)
            {
                x0 -= Over; z0 -= Over; x1 += Over; z1 += Over;
                return inside(new Vector2(x0, z0)) && inside(new Vector2(x1, z0)) && inside(new Vector2(x1, z1)) && inside(new Vector2(x0, z1));
            }
            static float Snap(float v) => Mathf.Floor(v / 0.05f + 1e-4f) * 0.05f;
            float near = player.y + (seated ? 0.24f : 0.30f);
            // 柜（左）贴着主桌放；主桌尺寸、柜和地板河一起算，取总分最高的组合
            float cx = player.x;   // 主桌中心 x（为了给地板河让地方，主桌可以略往左挪）
            (float x0, float z0, float w, float d)? Side(float mainW, bool left, float w0, float w1, float d)
            {
                for (float w = w0; w >= w1 - 1e-4f; w -= 0.05f)
                {
                    float x0 = left ? cx - mainW / 2 - Over * 2 - 0.08f - w : cx + mainW / 2 + Over * 2 + 0.08f;
                    float z0 = near + (left ? 0.05f : 0);
                    if (z0 + d <= player.y + reach + 0.05f && Fits(x0, z0, x0 + w, z0 + d)) return (x0, z0, Snap(w), Snap(d));
                }
                return null;
            }
            // 地板上的河：返回 (靠桌一侧的 x, 起点 z, 终点 z, 在哪一侧 +1 右 / -1 左, 长度)
            (float xin, float zs, float ze, int side, float len)? River(float mainW, bool leftFree)
            {
                // 河道四周 CityEdge 还有一圈步行道 + 路沿（约 Over），连这一圈一起算：不压桌子、不出安全区
                const float RW = 0.25f, Gap = 0.05f, EIn = 0.09f, EOut = 0.07f, EEnd = 0.13f;   // 河岸外轮廓（实测：靠桌侧路 + 步行道、外侧海堤、两端）
                (float, float, float, int, float)? bestR = null;
                foreach (int side in leftFree ? new[] { 1, -1 } : new[] { 1 })
                {
                    float xin = cx + side * (mainW / 2 + Over + Gap + EIn), xout = xin + side * RW;
                    float ein = xin - side * EIn, eout = xout + side * EOut;   // 含河岸的外轮廓
                    float lo = player.y - 0.7f, hi = player.y + reach + 0.1f;
                    // 两端各自往里收，直到外轮廓四个角都在安全区里
                    bool In(float z) => inside(new Vector2(ein, z)) && inside(new Vector2(eout, z));
                    float zs = -9, ze = -9;
                    for (float z = player.y + 0.4f; z >= lo; z -= 0.02f) { if (!In(z)) break; zs = z; }
                    for (float z = player.y + 0.4f; z <= hi; z += 0.02f) { if (!In(z)) break; ze = z; }
                    if (zs < -8 || ze < -8) continue;
                    zs += EEnd; ze -= EEnd;   // 两端河岸
                    float len = Mathf.Min(1.4f, ze - zs);
                    if (len < 0.45f) continue;
                    zs = Mathf.Max(zs, ze - len);
                    if (!bestR.HasValue || len > bestR.Value.Item5 + 0.05f) bestR = (xin, zs, ze, side, len);
                }
                return bestR;
            }
            float bw = 0, bd = 0, best = 0;
            (float x0, float z0, float w, float d)? bc = null;
            float bx = player.x;
            foreach (float dx in new[] { 0f })   // 11-09 用户：城市要正对玩家 —— 不再为了给河让地方把桌子挪偏
            for (float w = 1.6f; w >= 0.6f - 1e-4f; w -= 0.05f)
                for (float d = seated ? 0.6f : 0.8f; d >= 0.3f - 1e-4f; d -= 0.05f)
                {
                    cx = player.x + dx;
                    if (near + d > player.y + reach || !Fits(cx - w / 2, near, cx + w / 2, near + d)) continue;
                    var c = Side(w, true, 0.55f, 0.35f, 0.35f);
                    var r = River(w, !c.HasValue);
                    // 河的分量：长 0.6m 的河约等于 0.1㎡ 桌面；挪桌子略扣分（正对玩家最舒服）
                    float score = w * d + (c.HasValue ? c.Value.w * c.Value.d * 0.8f : 0) + (r.HasValue ? r.Value.len * 0.17f : 0) - Mathf.Abs(dx) * 0.15f;
                    if (score > best) { best = score; bw = w; bd = d; bc = c; bx = cx; }
                }
            cx = bx;
            if (bw <= 0) { bw = 0.6f; bd = 0.3f; Debug.LogWarning("[怪兽] 安全区太小，按最小桌面摆放"); }
            bw = Snap(bw); bd = Snap(bd);
            // Zone 的 origin 是 (x 最小, 高度, z 最大) 那个角：u 向右、v 向玩家（−Z）
            // 主桌不做港口：水面会在靠玩家一侧，楼被挤到远处够不着（11-08 试过，否掉）。没有河时巡逻艇自动换成警车
            var zones = new List<Zone> { new("table", ZoneKind.Table, new Vector3(cx - bw / 2, topY, near + bd), Vector3.right, Vector3.back, bw, bd) { furniture = true } };
            if (bc.HasValue) { var c = bc.Value; zones.Add(new Zone("cabinet", ZoneKind.Cabinet, new Vector3(c.x0, topY + 0.25f, c.z0 + c.d), Vector3.right, Vector3.back, c.w, c.d) { furniture = true }); }
            // 河（11-09 用户：河放到地上、长一点；场景不能和虚拟桌子重叠）：直接铺在真实地板上的一条长河道，
            // 在桌子侧面（离桌子含底座再空 7cm，碰不到桌腿），沿安全区能放多长放多长（最长 1.4m）；靠桌子一侧一条沿河路，外侧是水
            var rv = River(bw, !bc.HasValue);
            if (rv.HasValue)
            {
                var (xin, zs, ze, side, len) = rv.Value;
                const float RW = 0.25f;
                var zr = side > 0
                    ? new Zone("floor", ZoneKind.Floor, new Vector3(xin, 0.002f, zs), Vector3.forward, Vector3.right, len, RW, true)
                    : new Zone("floor", ZoneKind.Floor, new Vector3(xin, 0.002f, ze), Vector3.back, Vector3.left, len, RW, true);
                zones.Add(zr);
            }
            Debug.Log($"[怪兽] 布局：主桌 {bw:0.00}×{bd:0.00}m 高 {topY:0.00}m，柜 {(zones.Exists(z => z.kind == ZoneKind.Cabinet) ? "有" : "无")}，地板河 {(zones.Exists(z => z.harbor) ? zones.Find(z => z.harbor).w.ToString("0.00") + "m" : "无")}");
            return zones;
        }

        /// <summary>
        /// 11-11 用户：每一关城市都一样；检测到有桌子的话，后面的关可以在玩家左右两边再加虚拟的桌子 / 柜子。
        /// sides ≥ 1：玩家左手边加一个柜子（比桌面高 20cm）；sides ≥ 2：右手边再加一张小桌（比桌面低 4cm）。
        /// 位置：紧挨着玩家的左 / 右侧（离玩家 30～40cm，略靠后，转身 90° 正好面对它、伸手够得到），
        /// 不和主桌 / 已有的柜子 / 地板河重叠，四个角都在安全区里；放不下就不放（返回里说明）。真桌子和虚拟桌都适用。
        /// </summary>
        public static string AddSides(List<Zone> zones, System.Func<Vector2, bool> inside, Vector3 player, int sides)
        {
            if (sides <= 0 || zones.Count == 0) return "";
            var main = zones[0]; Vector3 r = main.u, f = -main.v; player.y = 0;
            const float Over = 0.08f;
            (float r0, float r1, float f0, float f1) Box(Zone z)
            {
                float a0 = 1e9f, a1 = -1e9f, b0 = 1e9f, b1 = -1e9f;
                foreach (var c in new[] { z.Point(0, 0), z.Point(z.w, 0), z.Point(0, z.h), z.Point(z.w, z.h) })
                {
                    var d = c - player; float a = Vector3.Dot(d, r), b = Vector3.Dot(d, f);
                    a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); b0 = Mathf.Min(b0, b); b1 = Mathf.Max(b1, b);
                }
                return (a0, a1, b0, b1);
            }
            Zone Try(bool left, ZoneKind kind, string id, float y, int pass = 0)
            {
                // 所有放得下的摆法里挑分最高的：面积大、中心尽量在玩家正侧面略靠后（fc ≈ −0.12；太靠后要转身超过 90°）
                Zone best = null; float bs = -1;
                // 11-12 用户：左右两边离人有点近 → 离玩家 46cm（原来 34cm；放不下再退到 40cm）。最远处 86cm，站着伸手还够得到
                // 11-17 用户：有时两边都有城区、有时只有一边（之前两边都有，才有被包围的感觉）—— 原来一边放不下（出了安全区，或者和桌子挨得太近）就直接不放。
                // 现在分三轮找：pass 0 原来的标准摆法；pass 1 放宽（可以更近、更窄、更短、更靠后）；pass 2 不再要求在安全区里（虚拟家具，玩家不用走过去，只是伸手够）。
                // 调用方一轮一轮试，保证两边一定都有
                var gaps = pass == 0 ? new[] { 0.46f, 0.4f } : new[] { 0.46f, 0.4f, 0.34f };
                var ws = pass == 0 ? new[] { 0.4f, 0.35f, 0.3f } : new[] { 0.4f, 0.35f, 0.3f, 0.25f };
                var ds = pass == 0 ? new[] { 0.7f, 0.6f, 0.5f, 0.4f } : new[] { 0.7f, 0.6f, 0.5f, 0.4f, 0.32f };
                var fcs = pass == 0 ? new[] { -0.05f, -0.12f, -0.2f, -0.3f } : new[] { 0.05f, -0.05f, -0.12f, -0.2f, -0.3f, -0.4f, -0.5f };
                foreach (float gap in gaps)
                    foreach (float w in ws)
                        foreach (float d in ds)
                            foreach (float fc in fcs)
                            {
                                float ra = left ? -(gap + w) : gap, rb = left ? -gap : gap + w, fa = fc - d / 2, fb = fc + d / 2;
                                float score = w * d - Mathf.Abs(fc + 0.12f) * 0.5f - (gap < 0.44f ? 0.03f : 0);
                                if (score <= bs) continue;
                                bool ok = true;
                                foreach (var (cr, cf) in new[] { (ra - Over, fa - Over), (rb + Over, fa - Over), (ra - Over, fb + Over), (rb + Over, fb + Over) })
                                { var p = player + r * cr + f * cf; if (pass < 2 && !inside(new Vector2(p.x, p.z))) { ok = false; break; } }
                                if (!ok) continue;
                                foreach (var z in zones)
                                {
                                    var b = Box(z); float M = (z.furniture ? 0.2f : 0.13f) * (pass == 2 ? 0.75f : 1);   // 两件家具的台面外沿（虚拟家具每边多 8cm）+ 中间留一条缝（最后一轮缝收窄）
                                    if (ra < b.r1 + M && rb > b.r0 - M && fa < b.f1 + M && fb > b.f0 - M) { ok = false; break; }
                                }
                                if (!ok) continue;
                                // v 指向玩家；u = v × 上；origin = 远离玩家那条边上 u 最小的角
                                var v = left ? r : -r; var u = Vector3.Cross(v, Vector3.up).normalized;
                                var far = player + r * (left ? ra : rb);
                                float ua = Vector3.Dot(f * fa, u), ub = Vector3.Dot(f * fb, u);
                                var origin = far + u * Mathf.Min(ua, ub); origin.y = y;
                                best = new Zone(id, kind, origin, u, v, d, w) { furniture = true }; bs = score;
                            }
                return best;
            }
            var log = new List<string>();
            if (!zones.Exists(z => z.kind == ZoneKind.Cabinet))
            {
                Zone c = null; int pc = 0; for (; pc < 3 && c == null; pc++) c = Try(true, ZoneKind.Cabinet, "cabinet", main.origin.y + 0.2f, pc);
                if (c == null && zones.RemoveAll(z => z.harbor && z.kind == ZoneKind.Floor) > 0) { for (pc = 0; pc < 3 && c == null; pc++) c = Try(true, ZoneKind.Cabinet, "cabinet", main.origin.y + 0.2f, pc); if (c != null) log.Add("去掉地板河给左边的柜子让位"); }
                if (c != null) { zones.Add(c); log.Add($"左手边加柜子 {c.w:0.00}×{c.h:0.00}m" + (pc > 1 ? $"（第 {pc} 轮才放下）" : "")); } else log.Add("左手边放不下柜子");
            }
            if (sides >= 2)
            {
                var t = Try(false, ZoneKind.Table, "side", main.origin.y - 0.04f);
                if (t == null && zones.RemoveAll(z => z.harbor && z.kind == ZoneKind.Floor) > 0) { t = Try(false, ZoneKind.Table, "side", main.origin.y - 0.04f); if (t != null) log.Add("去掉地板河给右边的小桌让位"); }
                for (int pt = 1; pt < 3 && t == null; pt++) { t = Try(false, ZoneKind.Table, "side", main.origin.y - 0.04f, pt); if (t != null) log.Add($"右手边第 {pt + 1} 轮才放下"); }
                if (t != null) { zones.Add(t); log.Add($"右手边加小桌 {t.w:0.00}×{t.h:0.00}m"); } else log.Add("右手边放不下小桌");
            }
            return string.Join("，", log);
        }

        /// <summary>安全区：圆（原地模式）</summary>
        public static System.Func<Vector2, bool> Circle(Vector2 c, float r, float margin = 0.04f) => p => (p - c).magnitude <= r - margin;
        /// <summary>安全区：任意凸多边形 / 矩形（逆时针或顺时针都行）</summary>
        public static System.Func<Vector2, bool> Polygon(List<Vector2> poly, float margin = 0.06f) => p =>
        {
            int n = poly.Count; float sign = 0;
            for (int i = 0; i < n; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % n]; var e = b - a;
                float cr = e.x * (p.y - a.y) - e.y * (p.x - a.x);
                float dist = cr / Mathf.Max(e.magnitude, 1e-5f);
                if (sign == 0) sign = Mathf.Sign(cr);
                if (dist * sign < margin) return false;
            }
            return true;
        };

        // 桌面预览用的默认房间：玩家站在原点面朝 +Z；v 指向玩家（城区的“前排”靠玩家）
        public static List<Zone> DefaultRoom() => new()
        {
            new Zone("table", ZoneKind.Table, new Vector3(-1.1f, 0.76f, 1.5f), Vector3.right, Vector3.back, 2.2f, 1.2f) { furniture = true },
            new Zone("cabinet", ZoneKind.Cabinet, new Vector3(-2.35f, 1.0f, 1.45f), Vector3.right, Vector3.back, 0.8f, 0.6f) { furniture = true },
            new Zone("floor", ZoneKind.Floor, new Vector3(1.25f, 0.0f, 2.4f), Vector3.right, Vector3.back, 2.2f, 2.2f, true),
        };
    }

    // 可复现的随机数（mulberry32，与原型一致）
    public class Rng
    {
        uint a;
        public Rng(uint seed) { a = seed; }
        public float Next()
        {
            unchecked
            {
                a += 0x6d2b79f5u;
                uint t = a;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (float)((t ^ (t >> 14)) / 4294967296.0);
            }
        }
        public float Range(float lo, float hi) => lo + (hi - lo) * Next();
        public int Int(int lo, int hi) => lo + Mathf.FloorToInt(Next() * (hi - lo + 1));
        public bool Chance(float p) => Next() < p;
        public T Pick<T>(List<T> l) => l[Mathf.Min(l.Count - 1, Mathf.FloorToInt(Next() * l.Count))];
        public List<T> Shuffle<T>(List<T> l)
        {
            for (int i = l.Count - 1; i > 0; i--) { int j = Mathf.FloorToInt(Next() * (i + 1)); (l[i], l[j]) = (l[j], l[i]); }
            return l;
        }
    }
}
