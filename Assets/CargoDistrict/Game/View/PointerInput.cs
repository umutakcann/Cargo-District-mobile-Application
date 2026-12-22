using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CargoDistrict.Game
{
    /// <summary>
    /// Dokunma + fare, eski (Input Manager) ve yeni (Input System paketi) giriş için tek yüzey.
    /// Proje ayarı hangisi etkinse o kullanılır (Player → Active Input Handling).
    /// </summary>
    public static class PointerInput
    {
        public struct P { public int Id; public Vector2 Pos; public bool Began, Ended; }
        static readonly List<P> list = new List<P>();
        static readonly HashSet<int> prev = new HashSet<int>();

        /// <summary>Bu karedeki etkin işaretçiler (fare sol tuşu = id 0, dokunmalar = parmak kimliği + 10).</summary>
        public static List<P> Read()
        {
            list.Clear();
            var now = new HashSet<int>();
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
            var ts = Touchscreen.current;
            if (ts != null)
                foreach (var t in ts.touches)
                {
                    if (!t.press.isPressed && !t.press.wasReleasedThisFrame) continue;
                    var id = t.touchId.ReadValue() + 10; now.Add(id);
                    list.Add(new P { Id = id, Pos = t.position.ReadValue(), Began = t.press.wasPressedThisFrame, Ended = t.press.wasReleasedThisFrame });
                }
            var m = Mouse.current;
            if (list.Count == 0 && m != null && (m.leftButton.isPressed || m.leftButton.wasReleasedThisFrame))
            { now.Add(0); list.Add(new P { Id = 0, Pos = m.position.ReadValue(), Began = m.leftButton.wasPressedThisFrame, Ended = m.leftButton.wasReleasedThisFrame }); }
#elif ENABLE_LEGACY_INPUT_MANAGER
            for (var i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i); var id = t.fingerId + 10; now.Add(id);
                list.Add(new P { Id = id, Pos = t.position, Began = t.phase == TouchPhase.Began, Ended = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled });
            }
            if (Input.touchCount == 0 && (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)))
            { now.Add(0); list.Add(new P { Id = 0, Pos = Input.mousePosition, Began = Input.GetMouseButtonDown(0), Ended = Input.GetMouseButtonUp(0) }); }
#endif
            prev.Clear(); foreach (var i in now) prev.Add(i);
            return list;
        }

        public static Vector2 MousePos
        {
            get
            {
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
                return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.mousePosition;
#else
                return Vector2.zero;
#endif
            }
        }

        /// <summary>Fare tekerleği (yakınlaştırma, + = yaklaş).</summary>
        public static float Scroll
        {
            get
            {
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
                return Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.mouseScrollDelta.y;
#else
                return 0;
#endif
            }
        }

        /// <summary>Sağ tuş (döndürme) basılı mı.</summary>
        public static bool RightHeld
        {
            get
            {
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
                return Mouse.current != null && Mouse.current.rightButton.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetMouseButton(1);
#else
                return false;
#endif
            }
        }

        public static bool KeyDown(string key)
        {
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
            var k = Keyboard.current; if (k == null) return false;
            return key switch { "escape" => k.escapeKey.wasPressedThisFrame, "space" => k.spaceKey.wasPressedThisFrame, "r" => k.rKey.wasPressedThisFrame, _ => false };
#elif ENABLE_LEGACY_INPUT_MANAGER
            return key switch { "escape" => Input.GetKeyDown(KeyCode.Escape), "space" => Input.GetKeyDown(KeyCode.Space), "r" => Input.GetKeyDown(KeyCode.R), _ => false };
#else
            return false;
#endif
        }

        static readonly List<RaycastResult> hits = new List<RaycastResult>();
        /// <summary>Ekran noktasında arayüz öğesi var mı (giriş sisteminden bağımsız: EventSystem ışın testi).</summary>
        public static bool OverUI(Vector2 pos)
        {
            var es = EventSystem.current; if (es == null) return false;
            hits.Clear(); es.RaycastAll(new PointerEventData(es) { position = pos }, hits);
            return hits.Count > 0;
        }
    }
}
