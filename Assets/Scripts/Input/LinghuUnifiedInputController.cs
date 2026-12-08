using System;
using System.Collections.Generic;
using UnityEngine;

namespace Linghu.Input
{
    /// <summary>
    /// Last-pressed 4-way movement stack unifying Keyboard (WASD/Arrows), Gamepad D-Pad/Left Stick,
    /// and Mobile/MiniGame virtual touch buttons without platform coupling.
    /// </summary>
    public sealed class LinghuUnifiedInputController : MonoBehaviour
    {
        private readonly List<string> _dirStack = new List<string>(4);
        private string _virtualDir = "";

        public event Action<string> OnMoveDirectionChanged;
        public event Action OnPlaceBubblePressed;
        public event Action OnUseNeedlePressed;
        public event Action OnKickBubblePressed;
        public event Action OnPushBoxPressed;
        public event Action<string> OnEmotePressed;

        private string _lastEmittedDir = "";

        public string CurrentDirection
        {
            get
            {
                if (!string.IsNullOrEmpty(_virtualDir)) return _virtualDir;
                if (_dirStack.Count > 0) return _dirStack[_dirStack.Count - 1];
                return "";
            }
        }

        public void SetVirtualDirection(string dir)
        {
            _virtualDir = dir ?? "";
            EmitIfChanged();
        }

        public void TriggerVirtualBubble() => OnPlaceBubblePressed?.Invoke();
        public void TriggerVirtualNeedle() => OnUseNeedlePressed?.Invoke();
        public void TriggerVirtualKick() => OnKickBubblePressed?.Invoke();
        public void TriggerVirtualPush() => OnPushBoxPressed?.Invoke();

        private void Update()
        {
            SyncKeyDir("N", KeyCode.W, KeyCode.UpArrow);
            SyncKeyDir("S", KeyCode.S, KeyCode.DownArrow);
            SyncKeyDir("W", KeyCode.A, KeyCode.LeftArrow);
            SyncKeyDir("E", KeyCode.D, KeyCode.RightArrow);

            // Gamepad fallback axis when no keyboard key is pressed
            if (_dirStack.Count == 0 && string.IsNullOrEmpty(_virtualDir))
            {
                float h = UnityEngine.Input.GetAxisRaw("Horizontal");
                float v = UnityEngine.Input.GetAxisRaw("Vertical");
                string padDir = "";
                if (Mathf.Abs(h) > 0.45f || Mathf.Abs(v) > 0.45f)
                {
                    padDir = Mathf.Abs(h) >= Mathf.Abs(v) ? (h > 0f ? "E" : "W") : (v > 0f ? "N" : "S");
                }
                if (padDir != _lastEmittedDir)
                {
                    _lastEmittedDir = padDir;
                    OnMoveDirectionChanged?.Invoke(padDir);
                }
            }
            else
            {
                EmitIfChanged();
            }

            if (UnityEngine.Input.GetKeyDown(KeyCode.Space) || UnityEngine.Input.GetKeyDown(KeyCode.J) || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton0))
                OnPlaceBubblePressed?.Invoke();
            if (UnityEngine.Input.GetKeyDown(KeyCode.E) || UnityEngine.Input.GetKeyDown(KeyCode.K) || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton1))
                OnUseNeedlePressed?.Invoke();
            if (UnityEngine.Input.GetKeyDown(KeyCode.F) || UnityEngine.Input.GetKeyDown(KeyCode.L) || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton2))
                OnKickBubblePressed?.Invoke();
            if (UnityEngine.Input.GetKeyDown(KeyCode.G) || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton3))
                OnPushBoxPressed?.Invoke();
            if (UnityEngine.Input.GetKeyDown(KeyCode.Q))
                OnEmotePressed?.Invoke("wealth_lantern");
        }

        private void SyncKeyDir(string dir, KeyCode primary, KeyCode alt)
        {
            bool down = UnityEngine.Input.GetKeyDown(primary) || UnityEngine.Input.GetKeyDown(alt);
            bool held = UnityEngine.Input.GetKey(primary) || UnityEngine.Input.GetKey(alt);
            if (down)
            {
                _dirStack.Remove(dir);
                _dirStack.Add(dir);
            }
            else if (!held)
            {
                _dirStack.Remove(dir);
            }
        }

        private void EmitIfChanged()
        {
            string cur = CurrentDirection;
            if (cur != _lastEmittedDir)
            {
                _lastEmittedDir = cur;
                OnMoveDirectionChanged?.Invoke(cur);
            }
        }
    }
}
