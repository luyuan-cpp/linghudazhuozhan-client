using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Linghu.Input
{
    /// <summary>
    /// Maintains explicit UGUI EventSystem focus & modal focus trapping for Gamepad/Keyboard/Console navigation.
    /// </summary>
    public sealed class LinghuUiFocusNavigator : MonoBehaviour
    {
        [SerializeField] private Selectable firstSelected;

        public void SetInitialFocus(Selectable target)
        {
            firstSelected = target;
            EnsureFocus();
        }

        /// <summary>
        /// Traps focus inside an active modal dialog by locking underlying canvas interaction.
        /// </summary>
        public void SetModalOverlay(CanvasGroup underlyingGroup, Selectable modalDefault)
        {
            if (underlyingGroup != null)
            {
                underlyingGroup.interactable = false;
                underlyingGroup.blocksRaycasts = false;
            }
            if (modalDefault != null) SetInitialFocus(modalDefault);
        }

        public void ClearModalOverlay(CanvasGroup underlyingGroup, Selectable restoreDefault)
        {
            if (underlyingGroup != null)
            {
                underlyingGroup.interactable = true;
                underlyingGroup.blocksRaycasts = true;
            }
            if (restoreDefault != null) SetInitialFocus(restoreDefault);
        }

        private void OnEnable()
        {
            EnsureFocus();
        }

        private void Update()
        {
            if (EventSystem.current == null) return;
            var cur = EventSystem.current.currentSelectedGameObject;
            if (cur == null || !cur.activeInHierarchy)
            {
                EnsureFocus();
            }
        }

        public void EnsureFocus()
        {
            if (EventSystem.current != null && firstSelected != null && firstSelected.gameObject.activeInHierarchy && firstSelected.interactable)
            {
                EventSystem.current.SetSelectedGameObject(firstSelected.gameObject);
            }
        }
    }
}
