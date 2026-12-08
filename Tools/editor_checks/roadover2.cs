// 马路格悬空检查（考虑相邻城块草地）：采样点取所有岩石城块中最大的有符号距离
var v = Object.FindAnyObjectByType<Monster.Game.GameView>(); var g = v.game; var bd = v.builder; var sb = new System.Text.StringBuilder(); int tot = 0;
var rz = new System.Collections.Generic.List<Monster.Zone>(); foreach (var z in g.city.zones) if (bd.IsRock(z)) rz.Add(z);
foreach (var z in rz)
{
    int nx = Mathf.RoundToInt(z.w / z.cell), ny = Mathf.RoundToInt(z.h / z.cell), bad = 0; var ex = new System.Text.StringBuilder();
    for (int gx = 0; gx < nx; gx++) for (int gy = 0; gy < ny; gy++)
    {
        if (!z.CellLand(gx, gy)) continue; bool road = gx % 3 == 0 || gy % 3 == 0; float mn = 9;
        for (int i = 0; i <= 4; i++) for (int j = 0; j <= 4; j++) { var p = z.Point((gx + i * 0.25f) * z.cell, (gy + j * 0.25f) * z.cell); float d = -9; foreach (var z2 in rz) d = Mathf.Max(d, bd.GroundDist(z2, p)); mn = Mathf.Min(mn, d); }
        if (mn < -0.0005f) { bad++; if (ex.Length < 200) ex.Append((road ? "R" : "B") + gx + "," + gy + "(" + (mn * 1000).ToString("F1") + "mm) "); }
    }
    tot += bad; sb.Append(z.id + ": " + bad + " " + ex + "\n");
}
result.Log("总悬空 " + tot + "\n" + sb);
