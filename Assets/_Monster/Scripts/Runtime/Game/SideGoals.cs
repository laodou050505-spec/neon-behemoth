// 每关的小目标（12-09 改版方案，PICO 反馈“目标单一”）：主线还是“断电 → 拆塔 → 解除封印”，旁边挂 2～3 个小目标，
// 做到了当场给局内奖励（回血或加怒气，不做局外的解锁 / 货币）。每关挑和这一关新东西有关的，顺带“玩中学”：
//   chain  连环倒塌：一口气推倒 N 栋（连击数到 N）        smash  拆楼：彻底拆平 N 栋
//   thrown 砸军车：扔东西砸毁 N 辆追兵                    swat   拍飞机：打下 N 架飞的
//   parry  拍回导弹：把导弹 / 炮弹拍回去或接住 N 次        repair 维修车：拍掉 N 辆黄色维修车
//   nohurt 无伤拆塔：从上一座塔倒下（或开局）到拆掉下一座，中间一下都没挨打
//   mech   倒机甲：打倒 N 台机甲
// 纯逻辑（不碰 Unity 场景），MonsterGame.Emit 里把每个事件喂进来；表现在 CityHud（记分牌下挂的小铁牌）。
using System.Collections.Generic;

namespace Monster.Game
{
    public class SideGoal
    {
        public string kind, reward; public int need, have; public float amount; public bool done;
        public float bump;   // 表现层用：进度刚涨 / 刚完成时置 1，表现层自己衰减
    }

    public class SideGoals
    {
        public readonly List<SideGoal> list = new();
        readonly MonsterGame game;
        bool hurtSinceTower;
        public const float HealReward = 20, RageReward = 35;

        /// <summary>spec：“种类:数量:奖励”用逗号隔开，奖励 hp = 回血、rage = 加怒气。例：“chain:4:hp,swat:2:rage”</summary>
        public SideGoals(MonsterGame g, string spec)
        {
            game = g;
            foreach (var part in spec.Split(','))
            {
                var f = part.Trim().Split(':'); if (f.Length < 3) continue;
                list.Add(new SideGoal { kind = f[0], need = int.Parse(f[1]), reward = f[2], amount = f[2] == "rage" ? RageReward : HealReward });
            }
        }

        /// <summary>小铁牌上的短字：名字（最多 4 个字）+ 进度（只要 1 次的不写进度）</summary>
        public static string Label(SideGoal s)
        {
            string name = s.kind switch
            {
                "chain" => "连环", "smash" => "拆楼", "thrown" => "砸军车", "swat" => "拍飞机", "parry" => "拍回导弹",
                "repair" => "维修车", "nohurt" => "无伤拆塔", "mech" => "倒机甲", _ => s.kind,
            };
            name = Loc.T(name);
            return s.need > 1 ? name + " " + System.Math.Min(s.have, s.need) + "/" + s.need : name;
        }

        public void OnEvent(Ev e)
        {
            if (game.result != null || game.Winning) return;
            switch (e.type)
            {
                case "hurt": hurtSinceTower = true; return;
                case "tower_down": Progress("nohurt", hurtSinceTower ? 0 : 1); hurtSinceTower = false; return;
                case "collapse":
                    if (e.cause == "shot") return;
                    Set("chain", e.chain);
                    if (e.to == 0) Progress("smash", 1);
                    return;
                case "parry": if (e.kind != "bullet") Progress("parry", 1); return;
                case "enemy_dead":
                    if (e.cause == "self" || e.cause == "shot") return;
                    bool fly = e.etype != null && Enemies.Types.TryGetValue(e.etype, out var t) && t.fly;
                    if (fly) Progress("swat", 1);
                    if (e.cause == "thrown") Progress("thrown", 1);
                    if (e.etype == "repair") Progress("repair", 1);
                    if (e.etype == "mech") Progress("mech", 1);
                    return;
            }
        }

        void Progress(string kind, int n) { if (n <= 0) return; foreach (var s in list) if (s.kind == kind && !s.done) Step(s, s.have + n); }
        void Set(string kind, int v) { foreach (var s in list) if (s.kind == kind && !s.done && v > s.have) Step(s, v); }

        void Step(SideGoal s, int v)
        {
            s.have = v; s.bump = 1;
            if (s.have < s.need) { game.Emit(new Ev { type = "goal_step", i = list.IndexOf(s) }); return; }
            s.done = true;
            // 奖励当场给：回血走 Heal（满血也算完成，只是不涨）；怒气直接加、不超上限
            if (s.reward == "rage") game.AddRage(s.amount);
            else game.Heal(s.amount);
            game.Emit(new Ev { type = "goal_done", i = list.IndexOf(s), kind = s.reward, n = s.amount });
        }
    }
}
