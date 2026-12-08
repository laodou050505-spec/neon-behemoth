// 翻面三角的大小（面积，mm²）和最高点高度
var g = Object.FindAnyObjectByType<Monster.Game.GameView>().game; var sb = new System.Text.StringBuilder();
foreach (var id in new[] { "table", "west", "east", "larm", "rarm" })
{
    var w = GameObject.Find("Furniture_" + id); if (!w) continue; var wall = w.transform.Find("Wall"); var gr = w.transform.Find("Ground");
    var gv = gr.GetComponent<MeshFilter>().sharedMesh.vertices; var poly = new Vector2[gv.Length];
    for (int i = 0; i < gv.Length; i++) { var p = gr.TransformPoint(gv[i]); poly[i] = new Vector2(p.x, p.z); }
    float SD(Vector2 p) { bool ins = false; float dm = 1e9f; int n = poly.Length; for (int i = 0, j = n - 1; i < n; j = i++) { var a = poly[j]; var b = poly[i]; if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) ins = !ins; var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-12f, ab.sqrMagnitude)); dm = Mathf.Min(dm, (a + ab * t - p).magnitude); } return ins ? -dm : dm; }
    var m = wall.GetComponent<MeshFilter>().sharedMesh; var v = m.vertices; var t = m.triangles;
    for (int i = 0; i < t.Length; i += 3)
    {
        var a = wall.TransformPoint(v[t[i]]); var b = wall.TransformPoint(v[t[i + 1]]); var c = wall.TransformPoint(v[t[i + 2]]);
        var n = Vector3.Cross(b - a, c - a); var nh = new Vector2(n.x, n.z); if (nh.sqrMagnitude < 1e-14f) continue; float area = n.magnitude * 0.5f * 1e6f; nh.Normalize();
        var o = (a + b + c) / 3; var o2 = new Vector2(o.x, o.z);
        if (SD(o2 + nh * 0.003f) < SD(o2 - nh * 0.003f)) sb.Append(id + " 面积" + area.ToString("F1") + "mm² y" + Mathf.Max(a.y, b.y, c.y).ToString("F3") + "~" + Mathf.Min(a.y, b.y, c.y).ToString("F3") + " SD" + (SD(o2) * 1000).ToString("F1") + "mm  ");
    }
}
result.Log(sb.ToString());
