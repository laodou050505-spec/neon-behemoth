// 检查所有城块的岩壁：法线朝里（相对本城块中心）的三角形数
var g = Object.FindAnyObjectByType<Monster.Game.GameView>().game; var sb = new System.Text.StringBuilder();
foreach (var z in g.city.zones)
{
    var w = GameObject.Find("Furniture_" + z.id); if (!w) { sb.Append(z.id + ":无  "); continue; }
    var wall = w.transform.Find("Wall"); if (!wall) { sb.Append(z.id + ":无墙  "); continue; }
    var m = wall.GetComponent<MeshFilter>().sharedMesh; var v = m.vertices; var t = m.triangles; int inw = 0;
    var C = z.Center;
    for (int i = 0; i < t.Length; i += 3)
    {
        var a = wall.TransformPoint(v[t[i]]); var b = wall.TransformPoint(v[t[i + 1]]); var c = wall.TransformPoint(v[t[i + 2]]);
        var n = Vector3.Cross(b - a, c - a); var o = (a + b + c) / 3 - C; o.y = 0;
        if (Vector3.Dot(n, o) < 0 && n.sqrMagnitude > 1e-12f) inw++;
    }
    sb.Append(z.id + ": " + t.Length / 3 + " 片，朝里 " + inw + "  ");
}
result.Log(sb.ToString());
