// 现实入侵验收截图。arg2.txt：“名字 px py pz tx ty tz fov”（世界坐标）
var a = System.IO.File.ReadAllText("/tmp/monster_game/arg2.txt").Trim().Split(' ');
float P(int i, float d) => a.Length > i ? float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture) : d;
foreach (var ho in Object.FindObjectsByType<Monster.Game.HurtOverlay>()) { ho.enabled = false; foreach (Transform c in ho.transform) c.gameObject.SetActive(false); }
var hurt = GameObject.Find("HurtOverlay"); if (hurt) hurt.SetActive(false);
foreach (var pm in Object.FindObjectsByType<Monster.Game.PalmMenu>()) { pm.Close(); pm.enabled = false; }
var v = Object.FindAnyObjectByType<Monster.Game.GameView>(); if (v) { v.paused = false; v.game.hp = 100; v.game.level.dmg = 0; v.game.sealMax = 99999; }
var p = new Vector3(P(1, 0), P(2, 1.6f), P(3, 0)); var t = new Vector3(P(4, 0), P(5, 1), P(6, 1));
Monster.EditorTools.MonsterPreview.Shot("/tmp/monster_game/shots/inv/" + a[0] + ".png", p, Quaternion.LookRotation(t - p).eulerAngles, P(7, 70), 1600, 1000);
result.Log("shot " + a[0]);
