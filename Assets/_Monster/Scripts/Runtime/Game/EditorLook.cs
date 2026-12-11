// 12-11 用户：编辑器里的视角不完整 —— 要能左右转头、抬头低头看，而且不影响头显。
// 只在编辑器里、没连头显时生效：按住 Option（Alt）拖鼠标 = 转头 / 抬头低头，0 键 = 回正（对着开局时的方向、平视）。
// 只改相机的朝向，不改位置；封面、进场、游戏中全程都能用。和鼠标模拟手（DeskSim：左键拍、右键抓）不冲突：按着 Option 时左右键照样是手。
// 整个类只编进编辑器（#if UNITY_EDITOR），打出来的包里没有它；MonsterMR 加组件那一行也在同一个宏里。
#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Monster.Game
{
    public class EditorLook : MonoBehaviour
    {
        public Camera cam;
        public float sens = 0.18f;   // 每像素转多少度
        Quaternion home; bool hasHome;

        void LateUpdate()
        {
            if (XRSettings.isDeviceActive) return;   // 连着头显：头显说了算
            if (!cam) cam = Camera.main; if (!cam) return;
            var t = cam.transform;
            if (!hasHome) { home = Quaternion.Euler(0, t.eulerAngles.y, 0); hasHome = true; }
            var kb = Keyboard.current; var ms = Mouse.current;
            if (kb != null && (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame)) { t.rotation = home; return; }
            if (kb == null || ms == null || !(kb.leftAltKey.isPressed || kb.rightAltKey.isPressed)) return;
            var d = ms.delta.ReadValue();
            if (d.sqrMagnitude < 0.01f) return;
            var e = t.eulerAngles;
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, e.x) - d.y * sens, -85, 85);   // 鼠标往上 = 抬头
            t.rotation = Quaternion.Euler(pitch, e.y + d.x * sens, 0);
        }
    }
}
#endif
