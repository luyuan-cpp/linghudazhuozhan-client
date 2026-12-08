using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Linghu.Input
{
    /// <summary>
    /// Maintains explicit UGUI EventSystem focus for Gamepad/Keyboard/Console navigation (never mouse-only).
    /// </summary>
    public sealed class LinghuUiFocusNavigator : MonoBehaviour
    {
        [SerializeField] private Selectable firstSelected;

        public void SetInitialFocus(Selectable target)
        {
            firstSelected = target;
            EnsureFocus();
        }

        private void OnEnable()
        {
            EnsureFocus();
        }

        private void Update()
        {
            if (EventSystem.current == null) return;
            if (EventSystem.current.currentSelectedGameObject == null && firstSelected != null && firstSelected.interactable)
            {
                EventSystem.current.SetSelectedGameObject(firstSelected.gameObject);
            }
        }

        public void EnsureFocus()
        {
            if (EventSystem.current != null && firstSelected != null && firstSelected.interactable)
            {
                EventSystem.current.SetSelectedGameObject(firstSelected.gameObject);
            }
        }
    }
}
