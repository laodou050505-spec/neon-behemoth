// 现实入侵布局体检（非播放模式）：几种安全区下调 CityLayout.Invasion，把每块城区的四个角（含岩石外沿）写到 /tmp/monster_game/layout.txt
var sb = new System.Text.StringBuilder(); var log = new System.Text.StringBuilder();
var cases = new (string name, System.Func<Vector2, bool> inside, bool stat, float head, int sides, float r)[] {
    ("走动 2.6m 见方", p => Mathf.Abs(p.x) < 1.3f && p.y > -1.3f && p.y < 1.3f, false, 1.6f, 2, 0),
    ("原地 半径0.88", Monster.CityLayout.Circle(Vector2.zero, 0.88f), true, 1.6f, 2, 0.88f),
    ("原地 半径1.0", Monster.CityLayout.Circle(Vector2.zero, 1.0f), true, 1.6f, 2, 1.0f),
    ("坐着 半径0.88", Monster.CityLayout.Circle(Vector2.zero, 0.88f), true, 1.2f, 2, 0.88f),
    ("原地 半径0.88 第1区", Monster.CityLayout.Circle(Vector2.zero, 0.88f), true, 1.6f, 0, 0.88f),
};
foreach (var c in cases)
{
    var zs = Monster.CityLayout.Invasion(c.inside, Vector2.zero, c.head, c.stat, c.sides, 0, out float kk);
    sb.Append("CASE|" + c.name + "|" + c.r + "\n");
    foreach (var z in zs)
    {
        sb.Append("Z|" + z.id + "|" + (z.harbor ? 1 : 0));
        foreach (var ab in new[] { new Vector2(0, 0), new Vector2(z.w, 0), new Vector2(z.w, z.h), new Vector2(0, z.h) }) { var p = z.Point(ab.x, ab.y); sb.Append("|" + p.x.ToString("F3") + "," + p.z.ToString("F3")); }
        sb.Append("\n");
        float near = 9; foreach (var ab in new[] { new Vector2(0, 0), new Vector2(z.w, 0), new Vector2(z.w, z.h), new Vector2(0, z.h), new Vector2(z.w / 2, z.h) }) { var p = z.Point(ab.x, ab.y); near = Mathf.Min(near, new Vector2(p.x, p.z).magnitude); }
        float far = 0; foreach (var ab in new[] { new Vector2(0, 0), new Vector2(z.w, 0), new Vector2(z.w, z.h), new Vector2(0, z.h) }) { var p = z.Point(ab.x, ab.y); far = Mathf.Max(far, new Vector2(p.x, p.z).magnitude); }
        log.Append(c.name + " k" + kk + " " + z.id + " " + z.w.ToString("F2") + "x" + z.h.ToString("F2") + " 最近" + near.ToString("F2") + " 最远" + far.ToString("F2") + " 高" + z.origin.y.ToString("F2") + (z.harbor ? " 海湾" : "") + " | ");
    }
    log.Append("\n");
}
System.IO.File.WriteAllText("/tmp/monster_game/layout.txt", sb.ToString());
result.Log(log.ToString());
