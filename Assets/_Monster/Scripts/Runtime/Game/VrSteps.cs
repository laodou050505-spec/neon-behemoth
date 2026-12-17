// 12-17 第⑥步 B：VR 里玩家走一步，城里就“咚”一下（玩家就是巨兽）。
//   头在水平面上挪了约 0.28m、且离上一步至少 0.45 秒 → 算一步：脚下低沉的落地声（随机音高）、一小圈扬尘、附近的车受惊；
//   不晃镜头（VR 里晃镜头会晕）。只在城市显示、没暂停的时候算；站着转头 / 弯腰不算（只看水平位移）。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class VrSteps : MonoBehaviour
    {
        public GameView view; public Camera cam; public float groundY; public bool opening;   // opening：开场时 view 还在暂停，也照样咚
        Vector3 last; float lastT = -9; bool has; int n;
        readonly List<Traffic.Car> tmp = new();
        Traffic[] trs;

        public void Init(GameView v, Camera c, float gy) { view = v; cam = c; groundY = gy; has = false; trs = null; opening = true; }

        void Update()
        {
            if (!cam || !view || !VrLevels.On || !MonsterMR.CityShown) { has = false; return; }
            if (view.paused && !opening) { has = false; return; }
            var p = cam.transform.position; p.y = 0;
            if (!has) { last = p; has = true; return; }
            float d = (p - last).magnitude;
            if (d > 1.2f) { last = p; return; }   // 回中 / 传送：不算步
            if (d < 0.28f || Time.time - lastT < 0.45f) return;
            var dir = (p - last) / d; last = p; lastT = Time.time; n++;
            var foot = new Vector3(p.x, groundY, p.z) + dir * 0.12f;
            MonsterAudio.Play("sfx_land", foot, 0.32f, Random.Range(0.42f, 0.52f));
            view.AddDust(foot, 0.035f);
            if (!view.paused) view.PanicAt(foot, 0.04f);
            // 每两步：脚边 0.45m 内一辆车慌了，按着喇叭冲出去
            if (n % 2 == 0)
            {
                trs ??= view.builder != null && view.builder.root ? view.builder.root.GetComponentsInChildren<Traffic>(true) : null;
                if (trs == null) return;
                tmp.Clear();
                foreach (var tr in trs) { if (!tr || tr.hold || !tr.isActiveAndEnabled || tr.name == "Boats") continue; if (tr.TryRush(foot, 0.45f, 1, null, tmp) > 0) break; }
                foreach (var c in tmp) if (c.t) MonsterAudio.Play(Random.value < 0.5f ? "sfx_carhorn" : "sfx_carhorn_l", c.t.position, 0.4f, Random.Range(0.9f, 1.1f));
            }
        }
    }
}
