using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Duelverse.UI
{
    /// <summary>Runtime presentation speed and skip controls.</summary>
    public sealed class PresentationControlOverlay : MonoBehaviour
    {
        private DuelPresentationBridge bridge;
        public void Bind(DuelPresentationBridge value)
        {
            bridge = value ?? throw new System.ArgumentNullException(nameof(value));
        }
        private void Update()
        {
            if (bridge == null || Keyboard.current == null) return;
            if (Keyboard.current.digit1Key.wasPressedThisFrame) bridge.SetSpeedMode(PresentationSpeedMode.Normal);
            if (Keyboard.current.digit2Key.wasPressedThisFrame) bridge.SetSpeedMode(PresentationSpeedMode.Double);
            if (Keyboard.current.digit3Key.wasPressedThisFrame) bridge.SetSpeedMode(PresentationSpeedMode.Instant);
            if (Keyboard.current.spaceKey.wasPressedThisFrame) bridge.RequestSkipCurrent();
        }
        private void OnGUI()
        {
            if (bridge == null) return;
            GUILayout.BeginArea(new Rect(Screen.width - 245, Screen.height - 96, 230, 76), GUI.skin.box);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("1x", GUILayout.Height(28))) bridge.SetSpeedMode(PresentationSpeedMode.Normal);
            if (GUILayout.Button("2x", GUILayout.Height(28))) bridge.SetSpeedMode(PresentationSpeedMode.Double);
            if (GUILayout.Button("极速", GUILayout.Height(28))) bridge.SetSpeedMode(PresentationSpeedMode.Instant);
            if (GUILayout.Button("跳过 Space", GUILayout.Height(28))) bridge.RequestSkipCurrent();
            GUILayout.EndHorizontal();
            GUILayout.Label("演出速度：" + bridge.SpeedMode);
            GUILayout.EndArea();
        }
    }
}
