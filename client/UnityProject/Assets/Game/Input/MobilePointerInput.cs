using UnityEngine;
using UnityEngine.InputSystem;

namespace Duelverse.Input
{
    /// <summary>
    /// One touch abstraction shared by presentation and UI. Touchscreen wins;
    /// Mouse remains for Editor and desktop without mouse-only early returns.
    /// </summary>
    public static class MobilePointerInput
    {
#if DUELVERSE_ANDROID_VALIDATION
        // Validation builds can feed the same gesture routes with synthetic
        // two-touch deltas so the DEV-EMU probe can exercise pinch and pan
        // without a physical multi-touch injection device.
        public static bool ProbeTouches;
        public static int ProbeTouchCount;
        public static float ProbePinchDelta;
        public static Vector2 ProbePanDelta;
        public static Vector2 ProbeCenter;
#endif
        public static int TouchCount
        {
            get
            {
#if DUELVERSE_ANDROID_VALIDATION
                if (ProbeTouches) return ProbeTouchCount;
#endif
                return Touchscreen.current == null ? 0 : Touchscreen.current.touches.Count;
            }
        }
        public static bool BackPressed =>
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
            (KeyEscapePressedThisFrame());

        private static bool KeyEscapePressedThisFrame()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Unity maps the Android system back key to Key.Escape in the
            // Input System; sample it once per frame so overlays and the
            // lobby quit confirmation react to the hardware back button.
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return false;
#endif
        }

        public static bool PrimaryPressed
        {
            get
            {
                if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed) return true;
                return Mouse.current != null && Mouse.current.leftButton.isPressed;
            }
        }

        public static Vector2 Position
        {
            get
            {
                if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
                    return Touchscreen.current.primaryTouch.position.ReadValue();
                return Mouse.current == null ? Vector2.zero : Mouse.current.position.ReadValue();
            }
        }

        public static Vector2 Delta
        {
            get
            {
                if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
                    return Touchscreen.current.primaryTouch.delta.ReadValue();
                return Mouse.current == null ? Vector2.zero : Mouse.current.delta.ReadValue();
            }
        }

        public static bool TryTap(out Vector2 position)
        {
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                position = Touchscreen.current.primaryTouch.position.ReadValue();
                return true;
            }
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                position = Mouse.current.position.ReadValue();
                return true;
            }
            position = Vector2.zero;
            return false;
        }

        public static bool TryPrimaryPress(out Vector2 position)
        {
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                position = Touchscreen.current.primaryTouch.position.ReadValue();
                return true;
            }
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                position = Mouse.current.position.ReadValue();
                return true;
            }
            position = Vector2.zero;
            return false;
        }

        public static bool TryPrimaryRelease(out Vector2 position)
        {
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasReleasedThisFrame)
            {
                position = Touchscreen.current.primaryTouch.position.ReadValue();
                return true;
            }
            if (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame)
            {
                position = Mouse.current.position.ReadValue();
                return true;
            }
            position = Vector2.zero;
            return false;
        }

        public static bool TryPinch(out float delta, out Vector2 center)
        {
            delta = 0;
            center = Vector2.zero;
#if DUELVERSE_ANDROID_VALIDATION
            if (ProbeTouches)
            {
                if (ProbeTouchCount < 2) return false;
                delta = ProbePinchDelta;
                center = ProbeCenter;
                return true;
            }
#endif
            if (TouchCount < 2) return false;
            var first = Touchscreen.current.touches[0];
            var second = Touchscreen.current.touches[1];
            if (!first.press.isPressed || !second.press.isPressed) return false;
            Vector2 a = first.position.ReadValue();
            Vector2 b = second.position.ReadValue();
            center = (a + b) * .5f;
            float current = Vector2.Distance(a, b);
            float previous = Vector2.Distance(a - first.delta.ReadValue(), b - second.delta.ReadValue());
            delta = current - previous;
            return true;
        }

        public static bool TryTwoFingerPan(out Vector2 delta)
        {
            delta = Vector2.zero;
#if DUELVERSE_ANDROID_VALIDATION
            if (ProbeTouches)
            {
                if (ProbeTouchCount < 2) return false;
                delta = ProbePanDelta;
                return true;
            }
#endif
            if (TouchCount < 2) return false;
            var first = Touchscreen.current.touches[0];
            var second = Touchscreen.current.touches[1];
            if (!first.press.isPressed || !second.press.isPressed) return false;
            delta = (first.delta.ReadValue() + second.delta.ReadValue()) * .5f;
            return true;
        }
    }
}
