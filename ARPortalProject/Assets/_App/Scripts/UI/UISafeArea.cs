using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>Keeps content inside the phone's safe area (notch / punch-hole / gesture bar).</summary>
    public class UISafeArea : MonoBehaviour
    {
        private UnityEngine.Rect last;
        private RectTransform rt;

        private void Awake() { rt = GetComponent<RectTransform>(); Apply(); }
        private void Update() { if (Screen.safeArea != last) Apply(); }

        private void Apply()
        {
            last = Screen.safeArea;
            if (rt == null || Screen.width <= 0 || Screen.height <= 0) return;
            Vector2 min = last.position;
            Vector2 max = last.position + last.size;
            min.x /= Screen.width; min.y /= Screen.height;
            max.x /= Screen.width; max.y /= Screen.height;
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
