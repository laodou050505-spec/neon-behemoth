var cb = Object.FindAnyObjectByType<Monster.Game.GameView>(); var sb = new System.Text.StringBuilder();
var pb = Object.FindAnyObjectByType<Monster.Game.PauseButton>();
var builders = Object.FindObjectsByType<MonoBehaviour>().Where(m => m.GetType().Name == "CityView" || m.GetType().Name.Contains("City")).Select(m => m.GetType().Name).Distinct();
sb.Append("types: " + string.Join(",", builders) + "\n");
int tot = 0; var pgo = GameObject.Find("PauseButton"); if (pgo) { var rr = pgo.GetComponentsInChildren<Renderer>(true); var b = rr[0].bounds; foreach (var r in rr) b.Encapsulate(r.bounds); sb.Append("pause " + b.center.ToString("F3") + " ext " + b.extents.ToString("F3") + "\n");
  foreach (var f in GameObject.FindObjectsByType<MeshFilter>().Where(m => m.name.StartsWith("Fringe_") || m.transform.parent && m.transform.parent.name.StartsWith("Fringe_")))
  { var m = f.sharedMesh; var v = m.vertices; int n = 0; foreach (var p in v) { var w = f.transform.TransformPoint(p); var bb = b; bb.Expand(0.004f); if (bb.Contains(w)) n++; } tot += n; } sb.Append("城边设施落在暂停钮范围内的顶点 " + tot + "\n"); }
else sb.Append("no pause\n");
result.Log(sb.ToString());
