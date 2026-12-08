var sb = new System.Text.StringBuilder();
foreach (var (id, x, zq) in new[] { ("west", -1.07f, 0.51f), ("larm", -1.09f, 0.43f), ("east", 1.15f, 0.65f) })
{
    var gr = GameObject.Find("Furniture_" + id).transform.Find("Ground"); var v = gr.GetComponent<MeshFilter>().sharedMesh.vertices;
    int best = 0; float bd = 9;
    for (int i = 0; i < v.Length; i++) { var p = gr.TransformPoint(v[i]); float d = new Vector2(p.x - x, p.z - zq).magnitude; if (d < bd) { bd = d; best = i; } }
    sb.Append(id + " n=" + v.Length + ": ");
    for (int k = -6; k <= 6; k++) { var p = gr.TransformPoint(v[(best + k + v.Length) % v.Length]); sb.Append("(" + p.x.ToString("F3") + "," + p.z.ToString("F3") + ") "); }
    sb.Append("\n");
}
result.Log(sb.ToString());
