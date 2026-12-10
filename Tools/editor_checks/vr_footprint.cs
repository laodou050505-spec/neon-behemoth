var v = Object.FindAnyObjectByType<Monster.Game.GameView>(); var g = v.game; var z = g.city.zones[0];
var sb = new System.Text.StringBuilder();
for (int ring = 1; ring <= 2; ring++)
{
    var l = new System.Collections.Generic.List<float>(); float fmax = 0;
    foreach (var b in g.city.buildings)
    {
        if (b.kind != Monster.BuildingKind.House || b.h <= 0) continue;
        var d = b.Base - z.Center; int r = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.z)) / 0.6f); if (r != ring) continue;
        l.Add(Mathf.Min(b.fw, b.fd)); fmax = Mathf.Max(fmax, b.Foot);
    }
    l.Sort(); int n = l.Count;
    int one = 0; foreach (var f in l) if (f <= 0.12f) one++;
    sb.Append($"第{ring}圈 {n} 栋 窄边 min={l[0]:F3} 中位={l[n / 2]:F3} max={l[n - 1]:F3} Foot最大={fmax:F3} 窄边≤12cm(单手环得住)={one}\n");
}
var st = g.city.stations[0]; sb.Append($"电站 fw={st.fw:F3} fd={st.fd:F3}  S={g.S:F2}");
result.Log(sb.ToString());
