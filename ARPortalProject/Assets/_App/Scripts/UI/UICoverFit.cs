using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>Crops a RawImage texture to fill its rect without stretching (CSS "object-fit: cover").</summary>
    [RequireComponent(typeof(RawImage))]
    public class UICoverFit : MonoBehaviour
    {
        private RawImage ri;
        private Texture lastTex;
        private Vector2 lastSize;

        private void Awake() { ri = GetComponent<RawImage>(); }

        private void LateUpdate()
        {
            if (ri == null || ri.texture == null) return;
            Vector2 size = ri.rectTransform.rect.size;
            if (ri.texture == lastTex && size == lastSize) return;
            lastTex = ri.texture;
            lastSize = size;
            if (size.x <= 1f || size.y <= 1f) return;
            float texAspect = (float)ri.texture.width / Mathf.Max(1, ri.texture.height);
            float rectAspect = size.x / size.y;
            if (texAspect > rectAspect)
            {
                float w = rectAspect / texAspect;
                ri.uvRect = new UnityEngine.Rect((1f - w) * 0.5f, 0f, w, 1f);
            }
            else
            {
                float h = texAspect / rectAspect;
                ri.uvRect = new UnityEngine.Rect(0f, (1f - h) * 0.5f, 1f, h);
            }
        }
    }
}
