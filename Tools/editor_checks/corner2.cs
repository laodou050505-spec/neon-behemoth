// 主城块近右角特写（从峡谷出口方向往里看）
var g = Object.FindAnyObjectByType<Monster.Game.GameView>().game; Monster.Zone z = null; foreach (var q in g.city.zones) if (q.id == "table") z = q;
var p = z.Point(z.w, z.h) + new Vector3(0.0f, -0.03f, -0.0f);
foreach (var ho in Object.FindObjectsByType<Monster.Game.HurtOverlay>()) { ho.enabled = false; foreach (Transform t in ho.transform) t.gameObject.SetActive(false); }
var cam1 = p + new Vector3(0.05f, 0.03f, -0.2f);
Monster.EditorTools.MonsterPreview.Shot("/tmp/monster_game/shots/inv/tcorner_a.png", cam1, Quaternion.LookRotation(p - cam1).eulerAngles, 45, 900, 700);
var cam2 = p + new Vector3(-0.15f, 0.06f, -0.15f);
Monster.EditorTools.MonsterPreview.Shot("/tmp/monster_game/shots/inv/tcorner_b.png", cam2, Quaternion.LookRotation(p - cam2).eulerAngles, 45, 900, 700);
result.Log("ok");
