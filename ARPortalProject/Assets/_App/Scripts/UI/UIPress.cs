using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>Scale-down on press, spring back on release.</summary>
    public class UIPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public float pressedScale = 0.95f;
        private float target = 1f;
        private Vector3 baseScale = Vector3.one;
        private bool captured;

        private void Awake() { baseScale = transform.localScale; captured = true; }
        public void OnPointerDown(PointerEventData e) { target = pressedScale; }
        public void OnPointerUp(PointerEventData e) { target = 1f; }
        public void OnPointerExit(PointerEventData e) { target = 1f; }

        private void Update()
        {
            if (!captured) return;
            float s = Mathf.Lerp(transform.localScale.x / Mathf.Max(0.0001f, baseScale.x), target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 22f));
            transform.localScale = baseScale * s;
        }

        private void OnDisable()
        {
            target = 1f;
            if (captured) transform.localScale = baseScale;
        }
    }
}
