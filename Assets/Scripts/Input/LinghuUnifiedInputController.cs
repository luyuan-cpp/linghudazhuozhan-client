using System;
using System.Collections.Generic;
using UnityEngine;

namespace Linghu.Input
{
    /// <summary>
    /// Last-pressed 4-way movement stack unifying Keyboard (WASD/Arrows), Gamepad D-Pad/Left Stick
    /// (with radial deadzone), and Mobile/MiniGame virtual touch buttons, plus discrete action buffering.
    /// </summary>
    public sealed class LinghuUnifiedInputController : MonoBehaviour
    {
        public const float ActionBufferWindowSec = 0.14f;
        private const float StickRadialDeadzone = 0.28f;

        private readonly List<string> _dirStack = new List<string>(4);
        private string _virtualDir = "";

        public event Action<string> OnMoveDirectionChanged;
        public event Action OnPlaceBubblePressed;
        public event Action OnUseNeedlePressed;
        public event Action OnKickBubblePressed;
        public event Action OnPushBoxPressed;
        public event Action<string> OnEmotePressed;

        private string _lastEmittedDir = "";
        private float _bufferedPlaceUntil = -1f;
        private float _bufferedNeedleUntil = -1f;
        private float _bufferedKickUntil = -1f;

        public string CurrentDirection
        {
            get
            {
                if (!string.IsNullOrEmpty(_virtualDir)) return _virtualDir;
                if (_dirStack.Count > 0) return _dirStack[_dirStack.Count - 1];
                return "";
            }
        }

        public void ClearAll()
        {
            _dirStack.Clear();
            _virtualDir = "";
            _bufferedPlaceUntil = -1f;
            _bufferedNeedleUntil = -1f;
            _bufferedKickUntil = -1f;
            EmitIfChanged();
        }

        public void SetVirtualDirection(string dir)
        {
            _virtualDir = dir ?? "";
            EmitIfChanged();
        }

        public void TriggerVirtualBubble()
        {
            _bufferedPlaceUntil = Time.time + ActionBufferWindowSec;
            OnPlaceBubblePressed?.Invoke();
        }

        public void TriggerVirtualNeedle()
        {
            _bufferedNeedleUntil = Time.time + ActionBufferWindowSec;
            OnUseNeedlePressed?.Invoke();
        }

        public void TriggerVirtualKick()
        {
            _bufferedKickUntil = Time.time + ActionBufferWindowSec;
            OnKickBubblePressed?.Invoke();
        }

        public void TriggerVirtualPush() => OnPushBoxPressed?.Invoke();

        public bool ConsumeBufferedPlaceBubble()
        {
            if (Time.time <= _bufferedPlaceUntil)
            {
                _bufferedPlaceUntil = -1f;
                return true;
            }
            return false;
        }

        public bool ConsumeBufferedUseNeedle()
        {
            if (Time.time <= _bufferedNeedleUntil)
            {
                _bufferedNeedleUntil = -1f;
                return true;
            }
            return false;
        }

        public bool ConsumeBufferedKickBubble()
        {
            if (Time.time <= _bufferedKickUntil)
            {
                _bufferedKickUntil = -1f;
                return true;
            }
            return false;
        }

        private void Update()
        {
            SyncKeyDir("N", KeyCode.W, KeyCode.UpArrow);
            SyncKeyDir("S", KeyCode.S, KeyCode.DownArrow);
            SyncKeyDir("W", KeyCode.A, KeyCode.LeftArrow);
            SyncKeyDir("E", KeyCode.D, KeyCode.RightArrow);

            // Radial analog stick deadzone fallback when no keyboard or virtual touch direction is active.
            if (_dirStack.Count == 0 && string.IsNullOrEmpty(_virtualDir))
            {
                float h = UnityEngine.Input.GetAxisRaw("Horizontal");
                float v = UnityEngine.Input.GetAxisRaw("Vertical");
                float mag = Mathf.Sqrt(h * h + v * v);
                string padDir = "";
                if (mag > StickRadialDeadzone)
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
                TriggerVirtualBubble();
            if (UnityEngine.Input.GetKeyDown(KeyCode.E) || UnityEngine.Input.GetKeyDown(KeyCode.K) || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton1))
                TriggerVirtualNeedle();
            if (UnityEngine.Input.GetKeyDown(KeyCode.F) || UnityEngine.Input.GetKeyDown(KeyCode.L) || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton2))
                TriggerVirtualKick();
            if (UnityEngine.Input.GetKeyDown(KeyCode.G) || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton3))
                TriggerVirtualPush();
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
