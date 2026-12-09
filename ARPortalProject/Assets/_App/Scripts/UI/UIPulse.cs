using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>Gentle breathing scale / alpha pulse.</summary>
    public class UIPulse : MonoBehaviour
    {
        public float speed = 2f;
        public float scaleAmount = 0.04f;
        public Graphic alphaTarget;
        public float alphaMin = 0.5f, alphaMax = 1f;
        private Vector3 baseScale;
        private void Awake() { baseScale = transform.localScale; }
        private void Update()
        {
            float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed);
            transform.localScale = baseScale * (1f + scaleAmount * k);
            if (alphaTarget != null)
            {
                var c = alphaTarget.color;
                c.a = Mathf.Lerp(alphaMin, alphaMax, k);
                alphaTarget.color = c;
            }
        }
    }
}
