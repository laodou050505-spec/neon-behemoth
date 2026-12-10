// 12-10 伸手巡检 v2：量“楼身 / 电站 / 车包围盒上离肩最近的点”（拍和抓只要碰到外壳就算）。肩 = 头 ±18cm、下 25cm；站直伸手 ≈ 0.72m，微微前倾 ≈ 0.85m
var v = Object.FindAnyObjectByType<Monster.Game.GameView>();
var cam = Camera.main; var head = cam ? cam.transform.position : new Vector3(0, 1.6f, 0); head = new Vector3(0, head.y, 0);
var L = head + new Vector3(-0.18f, -0.25f, 0); var R = head + new Vector3(0.18f, -0.25f, 0);
float D(Bounds b) => Mathf.Min(Vector3.Distance(L, b.ClosestPoint(L)), Vector3.Distance(R, b.ClosestPoint(R)));
var sb = new System.Text.StringBuilder(); var z = v.game.city.zones[0];
sb.Append("眼高 " + head.y.ToString("F2") + " 地面 " + z.origin.y.ToString("F2") + "\n");
var hist = new int[6]; string[] lab = { "≤0.6", "0.6-0.72", "0.72-0.85", "0.85-1.0", "1.0-1.2", ">1.2" };
int Bin(float d) => d <= 0.6f ? 0 : d <= 0.72f ? 1 : d <= 0.85f ? 2 : d <= 1.0f ? 3 : d <= 1.2f ? 4 : 5;
int nearN = 0;
foreach (var bv in Object.FindObjectsByType<Monster.BuildingView>())
{
    var rs = bv.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
    if (Mathf.Max(Mathf.Abs(b.center.x), Mathf.Abs(b.center.z)) > 0.95f) continue;   // 近圈（街区间距 0.6m，近圈中心 ≤ 0.6 + 半个街区）
    nearN++; hist[Bin(D(b))]++;
}
sb.Append("近圈楼 " + nearN + "："); for (int i = 0; i < 6; i++) sb.Append(lab[i] + "=" + hist[i] + " "); sb.Append("\n");
var ch = new int[6]; int cn = 0;
foreach (var r in Object.FindObjectsByType<Renderer>())
{
    if (!r.name.StartsWith("Car") && !(r.transform.parent && r.transform.parent.name.StartsWith("Car"))) continue;
    var b = r.bounds; if (Mathf.Max(Mathf.Abs(b.center.x), Mathf.Abs(b.center.z)) > 0.75f) continue;
    cn++; ch[Bin(D(b))]++;
}
sb.Append("近处车 " + cn + "："); for (int i = 0; i < 6; i++) sb.Append(lab[i] + "=" + ch[i] + " ");
result.Log(sb.ToString());
