using Linghu.Platform;
using UnityEngine;

namespace Linghu.Input
{
    /// <summary>
    /// Adapts root Canvas panel RectTransform to mobile notch/foldable safe area, 16:10 Steam Deck, or console TV overscan.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class LinghuSafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rt;
        private Rect _lastNormalized;
        private IPlatformService _platform;

        public void BindPlatform(IPlatformService platform)
        {
            _platform = platform;
            Apply();
        }

        private void Awake()
        {
            _rt = GetComponent<RectTransform>();
            Apply();
        }

        private void Update()
        {
            Apply();
        }

        private void Apply()
        {
            if (_rt == null) _rt = GetComponent<RectTransform>();
            Rect norm = _platform != null
                ? _platform.GetSafeAreaNormalized()
                : new Rect(0f, 0f, 1f, 1f);
            if (norm == _lastNormalized) return;
            _lastNormalized = norm;
            _rt.anchorMin = norm.position;
            _rt.anchorMax = norm.position + norm.size;
            _rt.offsetMin = Vector2.zero;
            _rt.offsetMax = Vector2.zero;
        }
    }
}
