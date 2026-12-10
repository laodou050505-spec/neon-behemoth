// VR 伸手距离巡检（12-10）：头在 (0, 眼高, 0)、左右肩 = 头 ±18cm、往下 25cm。站着伸直手臂约 0.72m。
// 列出电站顶面离肩距离、塔离玩家水平距离（应够不着）、近圈普通楼楼顶离肩 ≤ 0.72m 的比例和最高楼顶
var v = Object.FindAnyObjectByType<Monster.Game.GameView>();
var head = new Vector3(0, 1.6f, 0); var L = head + new Vector3(-0.18f, -0.25f, 0); var R = head + new Vector3(0.18f, -0.25f, 0);
float D(Vector3 p) => Mathf.Min(Vector3.Distance(L, p), Vector3.Distance(R, p));
var sb = new System.Text.StringBuilder(); var z = v.game.city.zones[0];
sb.Append("城区地面 " + z.origin.y.ToString("F2") + "m\n");
foreach (var s in v.game.city.stations) sb.Append("电站 " + s.Base.ToString("F2") + " 顶 " + Monster.Game.MonsterGame.TopOf(s).y.ToString("F2") + " 离肩 " + D(Monster.Game.MonsterGame.TopOf(s)).ToString("F2") + "\n");
foreach (var t in v.game.city.towers) sb.Append("塔 " + t.Base.ToString("F2") + " 顶 " + Monster.Game.MonsterGame.TopOf(t).y.ToString("F2") + " 水平 " + new Vector2(t.Base.x, t.Base.z).magnitude.ToString("F2") + "\n");
int near = 0, ok = 0; float hmax = 0, rNear = 3 * Monster.CityConst.Cell * Monster.VrLevels.K * 1.45f;
foreach (var b in v.game.city.buildings)
{
    if (b.kind != Monster.BuildingKind.House) continue;
    var p = b.Base; if (Mathf.Max(Mathf.Abs(p.x - z.Center.x), Mathf.Abs(p.z - z.Center.z)) > rNear) continue;
    near++; var top = Monster.Game.MonsterGame.TopOf(b); hmax = Mathf.Max(hmax, top.y); if (D(top) < 0.72f) ok++;
}
sb.Append("近圈楼 " + near + " 栋，楼顶离肩 ≤ 0.72m 的 " + ok + " 栋，最高楼顶 " + hmax.ToString("F2") + "m");
result.Log(sb.ToString());
