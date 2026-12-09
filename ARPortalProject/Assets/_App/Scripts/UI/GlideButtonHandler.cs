using UnityEngine;
using UnityEngine.EventSystems;

namespace ARPortal
{
    public class GlideButtonHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public void OnPointerDown(PointerEventData eventData)
        {
            if (LocomotionController.Instance != null)
            {
                LocomotionController.Instance.StartGliding();
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (LocomotionController.Instance != null)
            {
                LocomotionController.Instance.StopGliding();
            }
        }
    }
}
