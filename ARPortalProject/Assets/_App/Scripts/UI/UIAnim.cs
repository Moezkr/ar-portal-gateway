using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>Tiny tween engine (unscaled time) for UI transitions.</summary>
    public class UIAnim : MonoBehaviour
    {
        private static UIAnim runner;

        private static UIAnim Runner
        {
            get
            {
                if (runner == null)
                {
                    var go = new GameObject("UIAnimRunner");
                    DontDestroyOnLoad(go);
                    runner = go.AddComponent<UIAnim>();
                }
                return runner;
            }
        }

        public static float EaseOutCubic(float t) { t = Mathf.Clamp01(t); return 1f - Mathf.Pow(1f - t, 3f); }
        public static float EaseInOut(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        public static Coroutine Fade(CanvasGroup cg, float to, float duration, float delay = 0f, Action done = null)
        {
            if (cg == null) return null;
            return Runner.StartCoroutine(Runner.FadeRoutine(cg, to, duration, delay, done));
        }

        public static Coroutine Move(RectTransform rt, Vector2 from, Vector2 to, float duration, float delay = 0f)
        {
            if (rt == null) return null;
            return Runner.StartCoroutine(Runner.MoveRoutine(rt, from, to, duration, delay));
        }

        public static Coroutine Run(IEnumerator routine)
        {
            return Runner.StartCoroutine(routine);
        }

        private IEnumerator FadeRoutine(CanvasGroup cg, float to, float duration, float delay, Action done)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            if (cg == null) yield break;
            float from = cg.alpha, t = 0f;
            while (t < duration && cg != null)
            {
                t += Time.unscaledDeltaTime;
                cg.alpha = Mathf.Lerp(from, to, EaseOutCubic(t / duration));
                yield return null;
            }
            if (cg != null) cg.alpha = to;
            done?.Invoke();
        }

        private IEnumerator MoveRoutine(RectTransform rt, Vector2 from, Vector2 to, float duration, float delay)
        {
            if (rt == null) yield break;
            rt.anchoredPosition = from;
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            float t = 0f;
            while (t < duration && rt != null)
            {
                t += Time.unscaledDeltaTime;
                rt.anchoredPosition = Vector2.LerpUnclamped(from, to, EaseOutCubic(t / duration));
                yield return null;
            }
            if (rt != null) rt.anchoredPosition = to;
        }
    }
}
