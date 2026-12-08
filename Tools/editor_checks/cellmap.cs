var g = Object.FindAnyObjectByType<Monster.Game.GameView>().game; var sb = new System.Text.StringBuilder();
foreach (var z in g.city.zones)
{
    if (z.id != "larm" && z.id != "west" && z.id != "table") continue;
    float c = z.cell; sb.Append("\n" + z.id + " cols" + z.Cols + " rows" + z.LandRows + " w" + z.w.ToString("F3") + " h" + z.h.ToString("F3") + " cell" + c + " lots=" + (z.lots != null ? z.lots.GetLength(0) + "x" + z.lots.GetLength(1) : "null") + "\n");
    for (int y = z.LandRows - 1; y >= 0; y--)
    {
        for (int x = 0; x < z.Cols; x++)
        {
            float a = (x + 0.5f) * c, b = (y + 0.5f) * c; char ch = ' ';
            if (z.Land(a, b))
            {
                ch = Monster.CityLayout.IsRoad(x, y) ? '=' : '.';
                foreach (var bd in g.city.buildings) if (bd.zone == z && Mathf.Abs(bd.a - a) < Mathf.Max(bd.lotW, bd.fw) / 2 && Mathf.Abs(bd.b - b) < Mathf.Max(bd.lotD, bd.fd) / 2) { ch = 'B'; break; }
                if (ch == '.') foreach (var o in g.city.opens) if (o.zone == z && Mathf.Abs(o.a - a) < o.w / 2 && Mathf.Abs(o.b - b) < o.d / 2) { ch = 'o'; break; }
            }
            sb.Append(ch);
        }
        sb.Append("\n");
    }
}
result.Log(sb.ToString());
