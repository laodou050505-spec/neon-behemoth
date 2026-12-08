var p = new Vector3(-1.45f, 1.08f, 0.15f); var go = new GameObject("tmpcam"); var cam = go.AddComponent<Camera>();
cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(new Vector3(-1.07f, 0.9f, 0.48f) - p)); cam.fieldOfView = 50; cam.aspect = 1.6f;
var ray = cam.ViewportPointToRay(new Vector3(615 / 1600f, 1 - 435 / 1000f, 0));
var sb = new System.Text.StringBuilder();
foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
{
    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
    if (r.bounds.IntersectRay(ray, out float d) && d < 2) sb.Append(r.name + "<" + (r.transform.parent ? r.transform.parent.name : "") + "> d=" + d.ToString("F2") + " mat=" + (r.sharedMaterial ? r.sharedMaterial.name : "") + "\n");
}
Object.DestroyImmediate(go);
result.Log(sb.ToString());
