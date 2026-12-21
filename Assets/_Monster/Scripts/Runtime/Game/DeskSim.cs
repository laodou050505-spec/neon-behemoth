// 编辑器 / 电脑试玩（没有头显时）：鼠标当眼睛和手，照原型 src/input/desktop.js。
//   左键 = 往下拍；Shift + 左键 = 横推（上半截朝远离你的方向倒）；右键按住 = 抓追兵，松开 = 朝鼠标指的地方扔
//   E 按住 = 拔起鼠标下的楼，松开 = 扔出去；空格 = 吐息（怒气满时）；WASD 走动、QE 升降、方向键转头
using UnityEngine;
using UnityEngine.InputSystem;

namespace Monster.Game
{
    public class DeskSim : MonoBehaviour
    {
        public MonsterGame game; public Camera cam; public GameView view;
        public float moveSpeed = 0.8f, turnSpeed = 70f;
        readonly GameInput gi = new() { hands = new System.Collections.Generic.List<HandIn>() };
        Ray mouseRay;
        GameView View => view ? view : (view = FindAnyObjectByType<GameView>());

        bool locoHintLogged;
        public GameInput Read()
        {
            if (!cam) cam = Camera.main;
            var kb = Keyboard.current; var ms = Mouse.current;
            float dt = Time.deltaTime;
            if (VrLevels.On && !locoHintLogged)
            {
                locoHintLogged = true;
                Debug.Log("[怪兽][编辑器模拟穿越] 按住 T（或点按 G 开关）模拟「食指指路」扫视落点；按住 F（或 T+左键）满 0.6 秒模拟「捏合瞬移」；WASD 走动，方向键转头");
            }
            if (kb != null)
            {
                var t = cam.transform;
                var fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                var mv = Vector3.zero;
                if (kb.wKey.isPressed) mv += fwd; if (kb.sKey.isPressed) mv -= fwd;
                if (kb.dKey.isPressed) mv += right; if (kb.aKey.isPressed) mv -= right;
                if (kb.qKey.isPressed) mv -= Vector3.up * 0.5f; if (kb.rKey.isPressed) mv += Vector3.up * 0.5f;
                t.position += mv * (moveSpeed * dt);
                float yaw = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0);
                float pitch = (kb.downArrowKey.isPressed ? 1 : 0) - (kb.upArrowKey.isPressed ? 1 : 0);
                var e = t.eulerAngles; t.rotation = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, e.x) + pitch * turnSpeed * dt, -80, 80), e.y + yaw * turnSpeed * dt, 0);
            }
            mouseRay = ms != null ? cam.ScreenPointToRay(ms.position.ReadValue()) : new Ray(cam.transform.position, cam.transform.forward);
            gi.hasHead = true; gi.headPos = cam.transform.position; gi.headFwd = cam.transform.forward;
            gi.hasGaze = true; gi.gaze = mouseRay;
            if (game == null || game.result != null) return gi;
            bool shift = kb != null && kb.leftShiftKey.isPressed;
            bool locoPointing = VrLevels.On && kb != null && kb.tKey.isPressed;
            if (ms != null && ms.leftButton.wasPressedThisFrame && !locoPointing) Click(shift);
            if (ms != null && ms.rightButton.wasPressedThisFrame)
            {
                var h = game.Raycast(mouseRay, 14f);
                if (h.HasValue && h.Value.e != null) game.GrabEnemy("right", h.Value.e);
                else if (TryRayTakeProp(0.14f, out var prop, out var gp)) game.GrabProp("right", prop, gp);
            }
            if (ms != null && ms.rightButton.isPressed) game.HoldAt("right", HoldPoint());
            if (ms != null && ms.rightButton.wasReleasedThisFrame) game.Release("right", mouseRay.direction * 2.5f, game.AimPoint(mouseRay));
            if (kb != null && kb.eKey.wasPressedThisFrame)
            {
                var h = game.Raycast(mouseRay, 14f, false);
                if (h.HasValue && h.Value.b != null && h.Value.b.kind != BuildingKind.Station) game.Uproot("both", h.Value.b);
                else if (TryRayTakeProp(0.16f, out var prop, out var gp)) game.GrabProp("both", prop, gp);
            }
            if (kb != null && kb.eKey.isPressed) game.HoldAt("both", HoldPoint());
            if (kb != null && kb.eKey.wasReleasedThisFrame) game.Release("both", mouseRay.direction * 2.5f, game.AimPoint(mouseRay));
            if (kb != null && kb.spaceKey.wasPressedThisFrame) game.StartBreath();
            // 12-21 编辑器桌面模拟穿越（仅编辑器桌面生效，不带进头显）：
            //   · T 键按住 / G 键切换：模拟「伸食指指路」实时扫视落点、0.75m 距离上限、楼前截停、可玩区边界网格
            //   · F 键按住（或 T + 鼠标左键按住）满 0.6s：模拟「食指拇指捏合 0.6 秒」完成穿越
            if (kb != null && VrLevels.On)
            {
                var loco = GetComponent<VrLocomotion>();
                if (loco)
                {
                    bool holdPinch = kb.fKey.isPressed || (kb.tKey.isPressed && ms != null && ms.leftButton.isPressed);
                    loco.DebugDesktopControl(kb.tKey.isPressed, kb.gKey.wasPressedThisFrame, holdPinch, mouseRay, dt);
                }
            }
            return gi;
        }

        /// <summary>12-20 沿视线射线步进抓取空中可抓道具（高架桥段、轻轨列车），未命中时兜底地面点抓汽车/集装箱</summary>
        bool TryRayTakeProp(float r, out object prop, out Vector3 at)
        {
            prop = null; at = default;
            if (game == null || game.TakeProp == null) return false;
            for (float d = 0.25f; d <= 3.6f; d += 0.14f)
            {
                var pt = mouseRay.GetPoint(d);
                var got = game.TakeProp(pt, r);
                if (got != null) { prop = got; at = pt; return true; }
            }
            if (RayGroundPoint(out var gp))
            {
                var got = game.TakeProp(gp, r);
                if (got != null) { prop = got; at = gp; return true; }
            }
            return false;
        }

        Vector3 HoldPoint() => cam.transform.position + cam.transform.forward * 0.35f - Vector3.up * 0.12f;
        bool RayGroundPoint(out Vector3 pt)
        {
            pt = default;
            float gy = game != null && game.city != null && game.city.zones.Count > 0 ? game.city.zones[0].origin.y : 0.75f;
            var plane = new Plane(Vector3.up, new Vector3(0, gy, 0));
            if (!plane.Raycast(mouseRay, out float enter) || enter <= 0f || enter > 12f) return false;
            pt = mouseRay.GetPoint(enter);
            return true;
        }

        void Click(bool shift)
        {
            // 先看鼠标附近有没有飞来的炮弹（拍开）
            for (int i = game.projectiles.Count - 1; i >= 0; i--)
            {
                var p = game.projectiles[i];
                float along = Vector3.Dot(p.pos - mouseRay.origin, mouseRay.direction);
                if (along > 0 && Vector3.Distance(p.pos, mouseRay.GetPoint(along)) < 0.04f) { game.Parry(i, mouseRay.direction * 2); return; }
            }
            var flat = Vector3.ProjectOnPlane(mouseRay.direction, Vector3.up);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
            var hitVel = shift ? flat * 2.2f + Vector3.down * 0.15f : Vector3.down * 2.2f + flat * 0.5f;

            // 12-20 游玩区全建筑可破坏：先算建筑/追兵真实命中距离（扩至 14m 覆盖全游玩区），场景件探测严格限制在建筑前方（不让背后远处的桥/码头截胡眼前高楼！）
            var v = View;
            var h = game.Raycast(mouseRay, 14f);
            float maxSceneryDist = (h.HasValue && (h.Value.b != null || h.Value.e != null)) ? Mathf.Max(0.25f, h.Value.t - 0.04f) : 12f;
            if (v != null && v.HitSceneryRay(mouseRay, maxSceneryDist, hitVel)) return;

            if (h.HasValue)
            {
                var hit = h.Value;
                if (hit.e != null) { game.HitEnemy(hit.e, Enemies.Types[hit.e.type].fly ? mouseRay.direction * 2 : Vector3.down * 2, Enemies.Types[hit.e.type].fly ? "swat" : "smash"); return; }
                if (hit.b != null)
                {
                    if (game.HasShield(hit.b)) { game.Hurt(Cfg.ShieldBounceDmg, hit.point, "shield"); game.Emit(new Ev { type = "shield_hit", id = hit.b.id, pos = hit.point, cause = hit.b.hqShield ? "hq_shield" : "shield" }); return; }
                    game.SmashBuilding(hit.b, hit.point, shift ? flat * 1.8f + Vector3.down * 0.1f : Vector3.down * 2f);
                    return;
                }
            }

            // 3) 落到码头/海面/街道地面：直接打集装箱、岸桥、货轮、海面船、路灯/树、民用车（Shift 横扫撞飞，普通点击拍扁）
            if (v != null && RayGroundPoint(out var gp))
                v.DesktopClickGround(mouseRay, gp, hitVel, shift);
        }
    }
}
