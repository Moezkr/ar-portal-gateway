using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>
    /// "Unlock the portal" screen: scan the printed QR portal key of the chosen world (image target),
    /// celebrate the unlock, show the 3D key in AR, and when the key is tapped hand over to door placement (+).
    /// </summary>
    public class KeyUnlockUI : MonoBehaviour
    {
        private enum State { Idle, Scanning, Unlocking, KeyShown, Activating }

        public RectTransform Screen2D { get; private set; }
        public bool IsActive => state != State.Idle;

        private State state = State.Idle;
        private CanvasGroup group;
        private Canvas canvas;
        private Action onUnlocked, onBack;
        private Action<string, Color> toast;

        private EnvironmentInfo env;
        private Color accent = Theme.Primary;
        private int targetIndex = -1;
        private PortalKey3D key;

        // UI parts
        private RectTransform frame;
        private readonly RectTransform[] corners = new RectTransform[4];
        private readonly Image[] cornerBars = new Image[8];
        private readonly Vector2[] cornerHome = new Vector2[4];
        private readonly Vector2[] cornerTarget = new Vector2[4];
        private Image scanLine, keyBadge, statusDot, flash;
        private Text title, subtitle, status, hint;
        private RectTransform banner, tapHint;
        private CanvasGroup bannerGroup, tapGroup, frameGroup;
        private Image bannerGlow, bannerRing;
        private RawImage bannerIcon;
        private Text bannerTitle, bannerWorld, bannerCode;
        private float lastSeen = -100f, lastWrong = -100f, scanStart;

        public static KeyUnlockUI Create(RectTransform parent, Action<string, Color> toast)
        {
            var rt = UIKit.Rect(parent, "KeyUnlockScreen");
            UIKit.Stretch(rt);
            var ui = rt.gameObject.AddComponent<KeyUnlockUI>();
            ui.toast = toast;
            ui.Screen2D = rt;
            ui.canvas = parent.GetComponentInParent<Canvas>();
            if (ui.canvas != null) ui.canvas = ui.canvas.rootCanvas;
            ui.Build();
            rt.gameObject.SetActive(false);
            return ui;
        }

        // ------------------------------------------------------------------ public API

        public void Begin(EnvironmentInfo world, Action unlocked, Action back)
        {
            Cancel();
            env = world;
            onUnlocked = unlocked;
            onBack = back;
            targetIndex = PortalKeyCodes.IndexOf(world.id);
            var prof = EnvironmentProfiles.Get(world.id);
            accent = prof != null ? prof.accent : Theme.Primary;
            string code = targetIndex >= 0 ? PortalKeyCodes.KeyLabels[targetIndex] : "KEY";

            title.text = "UNLOCK THE PORTAL";
            subtitle.text = $"Scan <b>{code}</b>  •  {world.name}";
            keyBadge.color = accent;
            status.text = "Searching for the portal key...";
            status.color = Theme.Text;
            statusDot.color = accent;
            hint.text = "Print the key PDF and point the camera at it (40 cm – 1.5 m)";
            foreach (var b in cornerBars) b.color = accent;
            scanLine.color = accent.WithAlpha(0.45f);
            for (int i = 0; i < 4; i++) { cornerTarget[i] = cornerHome[i]; corners[i].anchoredPosition = cornerHome[i]; }
            frameGroup.alpha = 1f;
            bannerGroup.alpha = 0f;
            banner.gameObject.SetActive(false);
            tapGroup.alpha = 0f;
            tapHint.gameObject.SetActive(false);
            flash.color = Color.clear;

            Screen2D.gameObject.SetActive(true);
            Screen2D.SetAsLastSibling();
            group.alpha = 0f;
            UIAnim.Fade(group, 1f, 0.35f);

            if (targetIndex < 0)
            {
                // world without a printed key: unlock straight away
                Debug.LogWarning("[KeyUnlockUI] no portal key for " + world.id);
                Finish();
                return;
            }

            state = State.Scanning;
            scanStart = Time.unscaledTime;
            var scanner = PortalKeyScanner.Ensure();
            scanner.Sighted -= OnSighted;
            scanner.Sighted += OnSighted;
            scanner.StartScanning();
        }

        /// <summary>Stops everything (back to menu, world changed...).</summary>
        public void Cancel()
        {
            if (PortalKeyScanner.Instance != null)
            {
                PortalKeyScanner.Instance.Sighted -= OnSighted;
                PortalKeyScanner.Instance.StopScanning();
            }
            if (key != null) Destroy(key.gameObject);
            key = null;
            state = State.Idle;
            if (Screen2D != null) Screen2D.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ scanning

        private void OnSighted(PortalKeySighting s)
        {
            if (state != State.Scanning) return;
            lastSeen = Time.unscaledTime;
            // brackets sit in the white margin around the code (never on top of it, or the next frame could not read it)
            Vector2 c0 = ToLocal(s.center);
            for (int i = 0; i < 4; i++) cornerTarget[i] = c0 + (ToLocal(s.corners[i]) - c0) * 1.28f;

            if (s.index == targetIndex)
            {
                status.text = "Portal key found - hold still...";
                status.color = accent;
                if (s.confirmed) StartCoroutine(UnlockRoutine(s));
            }
            else if (s.confirmed)
            {
                string other = WorldName(s.worldId);
                status.text = $"Wrong key: this one opens {other}";
                status.color = Theme.Warning;
                if (Time.unscaledTime - lastWrong > 4f)
                {
                    lastWrong = Time.unscaledTime;
                    toast?.Invoke($"That is {PortalKeyCodes.KeyLabels[s.index]} ({other}). Scan {PortalKeyCodes.KeyLabels[targetIndex]} for {env.name}", Theme.Warning);
                }
            }
        }

        private IEnumerator UnlockRoutine(PortalKeySighting s)
        {
            state = State.Unlocking;
            PortalKeyScanner.Instance.StopScanning();
            AmbientAudioManager.Ensure().PlaySfx("sfx_key_unlock", 1f);
#if UNITY_ANDROID && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
            Camera cam = ARModeManager.Instance != null ? ARModeManager.Instance.ActiveCamera : Camera.main;
            if (cam != null) key = PortalKey3D.Spawn(cam, s.center, s.sizePx, accent);

            status.text = "Portal key accepted";
            status.color = Theme.Success;
            statusDot.color = Theme.Success;
            foreach (var b in cornerBars) b.color = Color.white;

            // banner
            banner.gameObject.SetActive(true);
            bannerTitle.color = accent;
            bannerGlow.color = accent.WithAlpha(0.55f);
            bannerRing.color = accent;
            bannerIcon.color = accent;
            bannerWorld.text = env.name;
            bannerCode.text = PortalKeyCodes.KeyLabels[targetIndex] + "  •  ACCESS GRANTED";
            banner.anchoredPosition = new Vector2(0f, 120f);

            float t = 0f;
            while (t < 1.7f)
            {
                t += Time.unscaledDeltaTime;
                float f = Mathf.Clamp01(t / 0.55f);
                flash.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.75f, 0f, Mathf.Clamp01(t / 0.5f)));
                bannerGroup.alpha = UIAnim.EaseOutCubic(f);
                banner.localScale = Vector3.one * Mathf.LerpUnclamped(0.55f, 1f, BackOut(f));
                float rt = Mathf.Clamp01(t / 1.1f);
                bannerRing.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.4f, 2.4f, UIAnim.EaseOutCubic(rt));
                bannerRing.color = accent.WithAlpha(1f - rt);
                bannerGlow.rectTransform.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(t * 8f));
                bannerTitle.color = Color.Lerp(Color.white, accent, 0.5f + 0.5f * Mathf.Sin(t * 6f));
                frameGroup.alpha = 1f - Mathf.Clamp01((t - 0.3f) / 0.8f);
                // corners stay hugging the paper and swell a little
                for (int i = 0; i < 4; i++)
                {
                    Vector2 c = (cornerTarget[0] + cornerTarget[1] + cornerTarget[2] + cornerTarget[3]) * 0.25f;
                    corners[i].anchoredPosition = Vector2.Lerp(corners[i].anchoredPosition, c + (cornerTarget[i] - c) * (1f + 0.15f * f), 0.3f);
                }
                yield return null;
            }

            // banner moves up out of the way, tap hint appears
            Vector2 from = banner.anchoredPosition, to = new Vector2(0f, HalfHeight() - 560f);
            tapHint.gameObject.SetActive(true);
            t = 0f;
            while (t < 0.6f)
            {
                t += Time.unscaledDeltaTime;
                float f = UIAnim.EaseOutCubic(t / 0.6f);
                banner.anchoredPosition = Vector2.Lerp(from, to, f);
                banner.localScale = Vector3.one * Mathf.Lerp(1f, 0.62f, f);
                tapGroup.alpha = f;
                yield return null;
            }
            status.text = "Tap the key to open the portal";
            status.color = Theme.Text;
            hint.text = "The key opens the door: tap it, then place the door on the floor";
            state = State.KeyShown;
        }

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            if (state == State.Idle) return;
            float now = Time.unscaledTime;

            if (state == State.Scanning)
            {
                float y = Mathf.Sin((now - scanStart) * 2.2f) * 330f;
                scanLine.rectTransform.anchoredPosition = new Vector2(0f, y);
                bool tracking = now - lastSeen < 0.6f;
                scanLine.enabled = !tracking;
                for (int i = 0; i < 4; i++)
                {
                    Vector2 target = tracking ? cornerTarget[i] : cornerHome[i] * (1f + 0.025f * Mathf.Sin(now * 3f));
                    corners[i].anchoredPosition = Vector2.Lerp(corners[i].anchoredPosition, target, tracking ? 0.35f : 0.15f);
                }
                if (!tracking && now - scanStart > 1f)
                {
                    status.text = "Searching for the portal key...";
                    status.color = Theme.Text;
                }
            }
            else if (state == State.KeyShown)
            {
                tapHint.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin(now * 5f));
                if (TryGetTap(out Vector2 p))
                {
                    if (key == null)
                    {
                        Activate();
                    }
                    else
                    {
                        float d = Vector2.Distance(p, key.ScreenPosition);
                        if (d < UnityEngine.Screen.width * 0.38f) Activate();
                        else
                        {
                            status.text = "Tap the glowing key";
                            status.color = Theme.Warning;
                        }
                    }
                }
            }
        }

        private void Activate()
        {
            if (state != State.KeyShown) return;
            state = State.Activating;
            AmbientAudioManager.Ensure().PlaySfx("sfx_key_activate", 1f);
            UIAnim.Fade(bannerGroup, 0f, 0.5f);
            UIAnim.Fade(tapGroup, 0f, 0.3f);
            status.text = "Opening the portal...";
            status.color = accent;
            if (key != null)
            {
                key.Activate(() => StartCoroutine(FinishFlash()));
            }
            else
            {
                StartCoroutine(FinishFlash());
            }
        }

        private IEnumerator FinishFlash()
        {
            float t = 0f;
            while (t < 0.35f)
            {
                t += Time.unscaledDeltaTime;
                flash.color = accent.WithAlpha(Mathf.Lerp(0.55f, 0f, t / 0.35f));
                yield return null;
            }
            flash.color = Color.clear;
            Finish();
        }

        private void Finish()
        {
            state = State.Idle;
            key = null;
            if (PortalKeyScanner.Instance != null) PortalKeyScanner.Instance.Sighted -= OnSighted;
            UIAnim.Fade(group, 0f, 0.25f, 0f, () => { if (state == State.Idle) Screen2D.gameObject.SetActive(false); });
            var cb = onUnlocked;
            onUnlocked = null;
            cb?.Invoke();
        }

        private bool TryGetTap(out Vector2 pos)
        {
            pos = Vector2.zero;
#if UNITY_EDITOR
            if (Input.GetMouseButtonDown(0))
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;
                pos = Input.mousePosition;
                return true;
            }
            return false;
#else
            if (Input.touchCount == 0) return false;
            var tch = Input.GetTouch(0);
            if (tch.phase != TouchPhase.Began) return false;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(tch.fingerId)) return false;
            pos = tch.position;
            return true;
#endif
        }

        // ------------------------------------------------------------------ helpers

        private Vector2 ToLocal(Vector2 screen)
        {
            Camera uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(frame, screen, uiCam, out Vector2 local);
            return local;
        }

        private float HalfHeight() => Screen2D.rect.height * 0.5f;

        private static string WorldName(string id)
        {
            int i = PortalKeyCodes.IndexOf(id);
            return i >= 0 ? PortalKeyCodes.WorldNames[i] : id.Replace('_', ' ');
        }

        private static float BackOut(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            t = Mathf.Clamp01(t);
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        // ------------------------------------------------------------------ build

        private void Build()
        {
            group = UIKit.Group(gameObject);
            var safe = UIKit.Rect(Screen2D, "Safe");
            UIKit.Stretch(safe);
            safe.gameObject.AddComponent<UISafeArea>();

            // scan frame (centre of the screen, corners move onto the paper when it is seen)
            frame = UIKit.Rect(Screen2D, "Frame");
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.sizeDelta = new Vector2(10f, 10f);
            frame.anchoredPosition = Vector2.zero;
            frameGroup = UIKit.Group(frame.gameObject);
            frameGroup.blocksRaycasts = false;
            const float half = 360f, len = 140f, thick = 14f;
            int[] sx = { -1, 1, 1, -1 }, sy = { 1, 1, -1, -1 }; // TL, TR, BR, BL
            for (int i = 0; i < 4; i++)
            {
                var c = UIKit.Rect(frame, "Corner" + i);
                c.anchorMin = c.anchorMax = new Vector2(0.5f, 0.5f);
                c.sizeDelta = Vector2.zero;
                cornerHome[i] = new Vector2(sx[i] * half, sy[i] * half + 40f);
                c.anchoredPosition = cornerHome[i];
                var hBar = UIKit.Box(c, "H", Theme.Primary, thick * 0.5f);
                hBar.rectTransform.anchorMin = hBar.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                hBar.rectTransform.pivot = new Vector2(sx[i] > 0 ? 1f : 0f, 0.5f);
                hBar.rectTransform.sizeDelta = new Vector2(len, thick);
                hBar.rectTransform.anchoredPosition = new Vector2(sx[i] * thick * 0.5f, 0f);
                var vBar = UIKit.Box(c, "V", Theme.Primary, thick * 0.5f);
                vBar.rectTransform.anchorMin = vBar.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                vBar.rectTransform.pivot = new Vector2(0.5f, sy[i] > 0 ? 1f : 0f);
                vBar.rectTransform.sizeDelta = new Vector2(thick, len);
                vBar.rectTransform.anchoredPosition = new Vector2(0f, sy[i] * thick * 0.5f);
                corners[i] = c;
                cornerBars[i * 2] = hBar;
                cornerBars[i * 2 + 1] = vBar;
            }
            scanLine = UIKit.Box(frame, "ScanLine", Theme.Primary);
            scanLine.sprite = UIKit.Glow;
            scanLine.rectTransform.anchorMin = scanLine.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            scanLine.rectTransform.sizeDelta = new Vector2(700f, 46f);

            // top card
            var card = UIKit.Box(safe, "TopCard", Theme.Glass, 44f);
            UIKit.TopRow(card.rectTransform, 28f, 200f, 36f, 36f);
            card.raycastTarget = true;
            var back = UIKit.RoundIcon(card.transform, "Back", "back", 88f, Color.white.WithAlpha(0.1f), Theme.Text, () =>
            {
                var cb = onBack;
                Cancel();
                cb?.Invoke();
            });
            UIKit.Place((RectTransform)back.transform, new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(88f, 88f));
            keyBadge = UIKit.Box(card.transform, "KeyBadge", Theme.Primary);
            keyBadge.sprite = UIKit.Circle;
            UIKit.Place(keyBadge.rectTransform, new Vector2(0f, 0.5f), new Vector2(134f, 0f), new Vector2(92f, 92f));
            keyBadge.gameObject.AddComponent<UIPulse>().scaleAmount = 0.08f;
            var kIcon = UIKit.IconImage(keyBadge.transform, "key", Theme.Bg0, 58f);
            kIcon.rectTransform.anchoredPosition = Vector2.zero;
            title = UIKit.Label(card.transform, "UNLOCK THE PORTAL", 38, FontWeight.Bold, Theme.Text);
            UIKit.Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(250f, 28f), new Vector2(720f, 54f));
            title.rectTransform.pivot = new Vector2(0f, 0.5f);
            subtitle = UIKit.Label(card.transform, "", 27, FontWeight.Medium, Theme.TextMuted);
            UIKit.Place(subtitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(250f, -30f), new Vector2(720f, 44f));
            subtitle.rectTransform.pivot = new Vector2(0f, 0.5f);

            // bottom status
            var bottom = UIKit.Box(safe, "Status", Theme.Glass, 40f);
            UIKit.BottomRow(bottom.rectTransform, 60f, 200f, 50f, 50f);
            statusDot = UIKit.Box(bottom.transform, "Dot", Theme.Primary);
            statusDot.sprite = UIKit.Circle;
            UIKit.Place(statusDot.rectTransform, new Vector2(0f, 0.5f), new Vector2(54f, 34f), new Vector2(24f, 24f));
            statusDot.gameObject.AddComponent<UIPulse>().scaleAmount = 0.35f;
            status = UIKit.Label(bottom.transform, "", 31, FontWeight.Bold, Theme.Text);
            status.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            status.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            status.rectTransform.offsetMin = new Vector2(96f, 6f);
            status.rectTransform.offsetMax = new Vector2(-40f, 70f);
            hint = UIKit.Label(bottom.transform, "", 24, FontWeight.Regular, Theme.TextMuted, TextAnchor.UpperLeft);
            hint.rectTransform.anchorMin = new Vector2(0f, 0f);
            hint.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            hint.rectTransform.offsetMin = new Vector2(96f, 18f);
            hint.rectTransform.offsetMax = new Vector2(-40f, -2f);

            // tap hint pill (above the status card)
            var pill = UIKit.Box(safe, "TapHint", Theme.Glass, 50f);
            tapHint = pill.rectTransform;
            tapHint.anchorMin = tapHint.anchorMax = new Vector2(0.5f, 0f);
            tapHint.pivot = new Vector2(0.5f, 0f);
            tapHint.anchoredPosition = new Vector2(0f, 300f);
            tapHint.sizeDelta = new Vector2(700f, 100f);
            tapGroup = UIKit.Group(pill.gameObject);
            tapGroup.blocksRaycasts = false;
            var tIcon = UIKit.IconImage(pill.transform, "sparkle", Theme.Warning, 46f);
            UIKit.Place(tIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(46f, 0f), new Vector2(46f, 46f));
            var tText = UIKit.Label(pill.transform, "Tap the key to open the portal", 30, FontWeight.Bold, Theme.Text, TextAnchor.MiddleCenter);
            UIKit.Stretch(tText.rectTransform, 80f, 0f, 30f, 0f);

            // unlock banner
            banner = UIKit.Rect(Screen2D, "Banner");
            banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 0.5f);
            banner.sizeDelta = new Vector2(900f, 520f);
            bannerGroup = UIKit.Group(banner.gameObject);
            bannerGroup.blocksRaycasts = false;
            bannerGlow = UIKit.Box(banner, "Glow", Theme.Primary);
            bannerGlow.sprite = UIKit.Glow;
            UIKit.Place(bannerGlow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(520f, 520f));
            bannerRing = UIKit.Box(banner, "Ring", Theme.Primary);
            bannerRing.sprite = UIKit.Ring;
            UIKit.Place(bannerRing.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(260f, 260f));
            var disc = UIKit.Box(banner, "Disc", Theme.Bg0.WithAlpha(0.85f));
            disc.sprite = UIKit.Circle;
            UIKit.Place(disc.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(210f, 210f));
            bannerIcon = UIKit.IconImage(banner, "key", Theme.Primary, 140f);
            bannerIcon.rectTransform.anchoredPosition = new Vector2(0f, 120f);
            var plate = UIKit.Box(banner, "Plate", Theme.Glass, 44f);
            UIKit.Place(plate.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -110f), new Vector2(860f, 250f));
            bannerTitle = UIKit.Label(plate.transform, "KEY UNLOCKED", 70, FontWeight.Bold, Theme.Primary, TextAnchor.MiddleCenter);
            UIKit.Place(bannerTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(840f, 90f));
            bannerWorld = UIKit.Label(plate.transform, "", 40, FontWeight.Bold, Theme.Text, TextAnchor.MiddleCenter);
            UIKit.Place(bannerWorld.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(840f, 56f));
            bannerCode = UIKit.Label(plate.transform, "", 25, FontWeight.Medium, Theme.TextMuted, TextAnchor.MiddleCenter);
            UIKit.Place(bannerCode.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -196f), new Vector2(840f, 40f));
            banner.gameObject.SetActive(false);

            // full-screen flash
            flash = UIKit.Box(Screen2D, "Flash", Color.clear);
            UIKit.Stretch(flash.rectTransform);
            flash.raycastTarget = false;
        }

        private void OnDisable()
        {
            if (state == State.Idle) return;
            if (PortalKeyScanner.Instance != null)
            {
                PortalKeyScanner.Instance.Sighted -= OnSighted;
                PortalKeyScanner.Instance.StopScanning();
            }
            if (key != null) Destroy(key.gameObject);
            key = null;
            state = State.Idle;
        }
    }
}
