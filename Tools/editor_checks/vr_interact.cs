// 12-10 VR 交互实测：拍近圈楼 → 侧面握拳拿楼 → 双手夹宽楼 → 捏车甩出去。结果写 /tmp/monster_game/vrint.txt
var v = Object.FindAnyObjectByType<Monster.Game.GameView>(); var g = v.game; v.paused = false; Time.timeScale = 1f; g.level.dmg = 0; g.spawnCd = 999;
var z = g.city.zones[0]; var C = z.Center; var head = new Vector3(C.x, C.y + Monster.VrLevels.EyeAbove, C.z);
System.IO.File.WriteAllText("/tmp/monster_game/vrint.txt", "眼 " + head.ToString("F2") + "\n");
void Out(string s) => System.IO.File.AppendAllText("/tmp/monster_game/vrint.txt", s + "\n");
float Ring(Monster.Building b) { var d = b.Base - C; return Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.z)); }
Monster.Building A = null, B = null, Cw = null;
foreach (var b in g.city.buildings)
{
    if (b.kind != Monster.BuildingKind.House || b.h < 3 || b.h != b.maxH || Ring(b) > 0.95f) continue;
    float dA = Vector3.Distance(b.Base, C + Vector3.forward * 0.5f);
    if (A == null || dA < Vector3.Distance(A.Base, C + Vector3.forward * 0.5f)) A = b;
}
foreach (var b in g.city.buildings)
{
    if (b == A || b.kind != Monster.BuildingKind.House || b.h < 2 || b.h != b.maxH || Ring(b) > 0.95f) continue;
    if (B == null || Vector3.Distance(b.Base, C) < Vector3.Distance(B.Base, C)) B = b;
}
foreach (var b in g.city.buildings)
{
    if (b == A || b == B || b.kind != Monster.BuildingKind.House || b.h < 2 || b.h != b.maxH || Ring(b) > 0.95f) continue;
    if (Cw == null || Mathf.Min(b.fw, b.fd) > Mathf.Min(Cw.fw, Cw.fd)) Cw = b;
}
Out($"A #{A.id} {A.style} h{A.h} 离中心{Ring(A):F2} 顶{Monster.Game.MonsterGame.TopOf(A).y:F2}");
Out($"B #{B.id} {B.style} h{B.h} foot {B.fw:F3}x{B.fd:F3}");
Out($"C #{Cw.id} {Cw.style} h{Cw.h} foot {Cw.fw:F3}x{Cw.fd:F3}");
Monster.Game.HandIn MkHand(string side) => new Monster.Game.HandIn { side = side, present = true, pts = new Vector3[12], nPts = 7, palmN = Vector3.down, fwd = Vector3.forward, open = true, opened = true, pinchD = 0.12f };
var R = MkHand("right"); var L = MkHand("left");
var gi = new Monster.Game.GameInput { hasHead = true, headPos = head, headFwd = Vector3.forward, hands = new System.Collections.Generic.List<Monster.Game.HandIn> { R } };
void Put(Monster.Game.HandIn h, Vector3 p, Vector3 vel) { h.pos = h.palm = p; h.wrist = p - Vector3.forward * 0.08f; h.vel = vel; for (int i = 0; i < 12; i++) h.pts[i] = p + new Vector3((i % 3 - 1) * 0.01f, 0, (i / 3 - 1) * 0.01f); }
Vector3 away = head + new Vector3(0.3f, -0.4f, 0.05f);
float t0 = Time.time; var done = new System.Collections.Generic.HashSet<string>(); Vector3 last = Vector3.zero; Vector3? carP = null; int fly0 = 0;
var topA = Monster.Game.MonsterGame.TopOf(A);
// B 朝玩家那一面的外侧（楼的 u / v 轴里最朝玩家的方向）
var toP = head - B.Base; toP.y = 0; var ax = Mathf.Abs(Vector3.Dot(toP, z.u)) > Mathf.Abs(Vector3.Dot(toP, z.v)) ? z.u * Mathf.Sign(Vector3.Dot(toP, z.u)) : z.v * Mathf.Sign(Vector3.Dot(toP, z.v));
float halfB = Mathf.Abs(Vector3.Dot(ax, z.u)) > 0.5f ? B.fw * 0.5f : B.fd * 0.5f;
var sideB = B.Base + Vector3.up * (Monster.Game.MonsterGame.HeightOf(B) * 0.45f) + ax * (halfB + 0.01f);
var cC = Cw.Base + Vector3.up * (Monster.Game.MonsterGame.HeightOf(Cw) * 0.4f);
v.simInput = () => {
    float t = Time.time - t0; Vector3 p;
    if (t < 1.5f)
    {   // 拍：楼顶上方 15cm，0.5～0.62 秒以 1.6m/s 拍到楼顶下 4cm
        float k = Mathf.Clamp01((t - 0.5f) / 0.12f); p = topA + Vector3.up * Mathf.Lerp(0.15f, -0.04f, k);
        Put(R, p, t > 0.5f && t < 0.62f ? Vector3.down * 1.6f : Vector3.zero);
        if (t > 1.4f && done.Add("slap")) Out($"拍：A 层数 {A.maxH} → {A.h}  {(A.h < A.maxH ? "OK" : "失败")}");
    }
    else if (t < 3.5f)
    {   // 侧面握拳：先张开 0.4 秒，再握拳
        Put(R, t < 1.7f ? away : sideB, Vector3.zero); bool grip = t > 2.2f && t < 3.3f; R.grip = grip; R.opened = !grip; R.open = !grip; R.pinchD = grip ? 0.05f : 0.12f;
        if (t > 3.0f && done.Add("fist")) Out($"侧面握拳拿楼：held={(g.held.TryGetValue("right", out var hd) ? hd.kind + (hd.chunk != null ? " 楼块" + hd.chunk.mods + "层" : "") : "无")}  {(g.held.ContainsKey("right") ? "OK" : "失败")}");
        if (t > 3.3f) { R.grip = false; R.opened = R.open = true; Put(R, away, Vector3.zero); }
    }
    else if (t < 5.6f)
    {   // 双手夹：两掌在楼两侧外 2cm，4.2 秒起往里夹 1.5cm
        if (gi.hands.Count == 1) gi.hands.Add(L);
        float half = Cw.fw * 0.5f + 0.02f - Mathf.Clamp01((t - 4.2f) / 0.15f) * 0.015f;
        Put(L, cC - z.u * half, Vector3.zero); Put(R, cC + z.u * half, Vector3.zero); L.nPts = R.nPts = 1; L.palmN = z.u; R.palmN = -z.u;
        if (t > 5.0f && done.Add("hug")) Out($"双手夹楼：held={(g.held.TryGetValue("both", out var hd) ? hd.kind + (hd.chunk != null ? " 楼块" + hd.chunk.mods + "层" : "") : "无")}  {(g.held.ContainsKey("both") ? "OK" : "失败")}");
        if (t > 5.1f) { Put(L, cC - z.u * 0.25f, Vector3.zero); Put(R, cC + z.u * 0.25f, Vector3.zero); }
    }
    else
    {   // 捏车甩出去
        if (gi.hands.Count == 2) { gi.hands.Remove(L); R.nPts = 7; R.palmN = Vector3.down; }
        if (carP == null) { carP = g.PeekProp?.Invoke(C + Vector3.forward * 0.45f, 0.35f); Out("最近的车 " + (carP.HasValue ? carP.Value.ToString("F2") + " 离肩 " + Vector3.Distance(carP.Value, head + new Vector3(0.18f, -0.25f, 0)).ToString("F2") : "没找到")); }
        if (!carP.HasValue) return gi;
        var cp = carP.Value + Vector3.up * 0.01f;
        if (t < 6.4f) { Put(R, cp, Vector3.zero); bool pin = t > 6.0f; R.pinch = pin; R.pinchD = pin ? 0.01f : 0.07f; R.opened = !pin; }
        else if (t < 6.6f) { if (done.Add("pinch")) { Out($"捏车：held={(g.held.TryGetValue("right", out var hd) ? hd.kind : "无")}  {(g.held.ContainsKey("right") ? "OK" : "失败")}"); fly0 = g.flying.Count; } Put(R, cp + new Vector3(0, 0.1f, 0.05f) * ((t - 6.4f) / 0.2f), new Vector3(0, 0.5f, 0.25f)); }
        else if (t < 6.75f) { float k = (t - 6.6f) / 0.15f; Put(R, cp + new Vector3(0, 0.1f, 0.05f) + new Vector3(0, 0.1f, 0.35f) * k, new Vector3(0, 0.7f, 2.4f)); }
        else { R.pinch = false; R.pinchD = 0.12f; R.opened = true; Put(R, cp + new Vector3(0, 0.2f, 0.4f), new Vector3(0, 0.7f, 2.4f));
               if (t > 6.9f && done.Add("throw")) { int nv = 0; foreach (var f in g.flying) if (f.thrown) nv++; Out($"甩出去：手里={(g.held.ContainsKey("right") ? "还拿着" : "空")} 飞行中被扔的={nv}  {(!g.held.ContainsKey("right") && nv > 0 ? "OK" : "失败")}"); }
               if (t > 7.0f) v.simInput = null; }
    }
    return gi; };
result.Log("started");
