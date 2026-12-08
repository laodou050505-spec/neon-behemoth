var a = System.IO.File.ReadAllText("/tmp/monster_game/arg3.txt").Trim().Split(' ');
float X = float.Parse(a[1]), Z = float.Parse(a[2]);
var w = GameObject.Find("Furniture_" + a[0]).transform.Find("Wall"); var m = w.GetComponent<MeshFilter>().sharedMesh; var v = m.vertices; var t = m.triangles; var sb = new System.Text.StringBuilder();
int seg = -1; for (int i = 0; i < t.Length; i += 3) { var o = w.TransformPoint((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3); if (new Vector2(o.x - X, o.z - Z).magnitude < 0.006f) { seg = t[i] / 14; break; } }
for (int s = seg - 3; s <= seg + 3; s++) { if (s < 0) continue; sb.Append("seg" + s + ": "); for (int r = 0; r <= 6; r += 2) { var p = w.TransformPoint(v[s * 14 + r * 2]); sb.Append("r" + r + "(" + p.x.ToString("F3") + "," + p.y.ToString("F3") + "," + p.z.ToString("F3") + ") "); } var q = w.TransformPoint(v[s * 14 + 1]); sb.Append(" end(" + q.x.ToString("F3") + "," + q.z.ToString("F3") + ")\n"); }
result.Log(sb.ToString());
