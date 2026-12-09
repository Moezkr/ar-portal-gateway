using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>Continuous rotation (spinners, logo ring).</summary>
    public class UISpin : MonoBehaviour
    {
        public float degreesPerSecond = -220f;
        private void Update() { transform.Rotate(0f, 0f, degreesPerSecond * Time.unscaledDeltaTime); }
    }
}
