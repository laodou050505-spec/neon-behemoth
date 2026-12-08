// 岩壁翻面检查（凹形城块也准）：三角形中心沿水平法线往外挪 3mm，离草地轮廓应更“外”；更“里”= 翻面。记下位置
var g = Object.FindAnyObjectByType<Monster.Game.GameView>().game; var sb = new System.Text.StringBuilder(); var pos = new System.Text.StringBuilder();
foreach (var z in g.city.zones)
{
    var w = GameObject.Find("Furniture_" + z.id); if (!w) continue;
    var wall = w.transform.Find("Wall"); var gr = w.transform.Find("Ground"); if (!wall || !gr) { sb.Append(z.id + ":缺  "); continue; }
    var gv = gr.GetComponent<MeshFilter>().sharedMesh.vertices; var poly = new Vector2[gv.Length];
    for (int i = 0; i < gv.Length; i++) { var p = gr.TransformPoint(gv[i]); poly[i] = new Vector2(p.x, p.z); }
    float SD(Vector2 p)
    {
        bool ins = false; float dm = 1e9f; int n = poly.Length;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var a = poly[j]; var b = poly[i];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) ins = !ins;
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-12f, ab.sqrMagnitude)); dm = Mathf.Min(dm, (a + ab * t - p).magnitude);
        }
        return ins ? -dm : dm;
    }
    var m = wall.GetComponent<MeshFilter>().sharedMesh; var v = m.vertices; var t = m.triangles; int inw = 0;
    for (int i = 0; i < t.Length; i += 3)
    {
        var a = wall.TransformPoint(v[t[i]]); var b = wall.TransformPoint(v[t[i + 1]]); var c = wall.TransformPoint(v[t[i + 2]]);
        var n = Vector3.Cross(b - a, c - a); var nh = new Vector2(n.x, n.z); if (nh.sqrMagnitude < 1e-14f) continue; nh.Normalize();
        var o = (a + b + c) / 3; var o2 = new Vector2(o.x, o.z);
        if (SD(o2 + nh * 0.003f) < SD(o2 - nh * 0.003f)) { inw++; if (inw <= 6) pos.Append(z.id + "@" + o.x.ToString("F2") + "," + o.z.ToString("F2") + " "); }
    }
    sb.Append(z.id + ": " + t.Length / 3 + " 片，翻面 " + inw + "  ");
}
result.Log(sb.ToString() + "\n" + pos);
