using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ARPortal
{
    /// <summary>
    /// Full-screen mobile app UI, built at runtime (no scene regeneration required):
    /// splash screen -> home (world gallery) -> world loading screen -> floor placement HUD -> in-portal HUD,
    /// plus a settings bottom sheet and toasts.
    /// The component stays on the existing "CarouselMenuUI" object of MainARPortal.unity; the old
    /// editor-generated UI under it is replaced on Awake.
    /// </summary>
    public class CarouselMenuUI : MonoBehaviour
    {
        private const string PrefTracking = "arportal_tracking_pref";
        private const string PrefKeys = "arportal_require_key";
        private KeyUnlockUI keyUi;
        private Image keysTrack;
        private RectTransform keysKnob;
        private static bool RequireKey => PlayerPrefs.GetInt(PrefKeys, 1) == 1;

        // data
        private readonly List<EnvironmentInfo> environments = new List<EnvironmentInfo>();
        private readonly List<WorldCard> cards = new List<WorldCard>();
        private EnvironmentInfo selectedEnvironment;
        private bool cloudOnline;
        private bool manifestDone;
        private bool openingWorld;

        // roots
        private RectTransform root;
        private RectTransform homeScreen, placementHud, experienceHud, loadingScreen, splashScreen, settingsSheet, toastRoot;
        private CanvasGroup homeGroup, placementGroup, experienceGroup, loadingGroup, splashGroup;

        // home widgets
        private RectTransform cardsContent;
        private ScrollRect scroll;
        private Text ctaTitle, ctaSubtitle, modeChipText, cloudChipText, worldsCountText;
        private Image cloudChipDot;
        private Image ctaButtonBg;

        // loading widgets
        private RawImage loadingBg;
        private Text loadingWorldName, loadingStage, loadingPercent, loadingTip;
        private RectTransform loadingFill;
        private Image loadingSpinner;
        private float loadingShown;
        private int tipIndex;

        // splash widgets
        private RectTransform splashFill;
        private Text splashStatus;

        // placement HUD
        private Text placementHint, placementModeText;
        private Image placementDot;
        private Image[] stepDots = new Image[3];
        private Text[] stepLabels = new Text[3];

        // experience HUD
        private Text insideChipText, expHintText, expModeText;
        private Image insideChipDot;
        private RectTransform glideRing;

        // settings
        private Image[] segmentBgs = new Image[3];
        private Text[] segmentTexts = new Text[3];
        private RectTransform soundKnob;
        private Image soundTrack;
        private Text statusLine;
        private Coroutine toastRoutine;

        private static readonly string[] Tips =
        {
            "Tip: put the door 2-3 m in front of you, then walk through it.",
            "Tip: no ARCore? Gyro mode turns your phone into a window - hold the glide button to walk.",
            "Tip: inside the world, turn around - the door back to your room stays open.",
            "Tip: headphones make the nature soundscape fully 3D.",
            "Tip: download a world once from the cloud and it opens instantly next time."
        };

        // ================================================================== lifecycle

        private void Awake()
        {
            root = (RectTransform)transform;

            // Remove the old editor-generated UI under this object
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Destroy(transform.GetChild(i).gameObject);
            }

            var scaler = GetComponentInParent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0f; // width driven: identical layout on every phone, full height used
            }
            var canvas = GetComponentInParent<Canvas>();
            if (canvas != null) canvas.pixelPerfect = false;

            UIKit.Stretch(root);
            BuildHome();
            BuildPlacementHud();
            BuildExperienceHud();
            keyUi = KeyUnlockUI.Create(root, ShowToast);
            BuildLoadingScreen();
            BuildSettingsSheet();
            BuildToasts();
            BuildSplash();
        }

        private float lastWallHint = -100f;

        private void OnWallBumped()
        {
            if (Time.unscaledTime - lastWallHint < 6f) return;
            lastWallHint = Time.unscaledTime;
            ShowToast("Wall ahead - turn and walk through a door", Theme.Warning);
        }

        private void OnDestroy()
        {
            WalkCollision.Bumped -= OnWallBumped;
        }

        private void Start()
        {
            AmbientAudioManager.Ensure();
            WalkCollision.Bumped += OnWallBumped;

            if (ARModeManager.Instance != null)
            {
                int pref = PlayerPrefs.GetInt(PrefTracking, 0);
                ARModeManager.Instance.SetTrackingPreference((TrackingPreference)Mathf.Clamp(pref, 0, 2));
                ARModeManager.Instance.OnPortalPlacedStatusChanged += OnPortalPlacedChanged;
                ARModeManager.Instance.OnModeChanged += (_) => RefreshModeTexts();
                ARModeManager.Instance.OnDiagnosticStatusChanged += OnDiagnostic;
                ARModeManager.Instance.OnPlacementHintChanged += OnPlacementHintUpdated;
            }

            if (EnvironmentDownloadManager.Instance != null)
            {
                environments.AddRange(EnvironmentDownloadManager.Instance.GetBuiltinEnvironmentsList());
            }
            if (environments.Count > 0) selectedEnvironment = environments[0];
            RebuildCards();
            RefreshModeTexts();
            RefreshSettings();

            ShowOnly(homeScreen);
            StartCoroutine(SplashRoutine());

            if (EnvironmentDownloadManager.Instance != null)
            {
                EnvironmentDownloadManager.Instance.FetchManifest(
                    (manifest) =>
                    {
                        cloudOnline = true;
                        if (manifest != null && manifest.environments != null && manifest.environments.Length > 0)
                        {
                            string prevId = selectedEnvironment != null ? selectedEnvironment.id : "";
                            environments.Clear();
                            environments.AddRange(manifest.environments);
                            selectedEnvironment = environments.Find(e => e.id == prevId) ?? environments[0];
                            RebuildCards();
                        }
                        manifestDone = true;
                        RefreshCloudChip();
                    },
                    (warn) =>
                    {
                        cloudOnline = false;
                        manifestDone = true;
                        RefreshCloudChip();
                        Debug.LogWarning($"[StartMenu] {warn}");
                    });
            }
            else
            {
                manifestDone = true;
            }
        }

        private void Update()
        {
            if (experienceHud != null && experienceHud.gameObject.activeSelf)
            {
                bool inside = PortalController.Instance != null && PortalController.Instance.IsPlayerInside;
                string worldName = selectedEnvironment != null ? selectedEnvironment.name : "World";
                insideChipText.text = inside ? "INSIDE  •  " + worldName.ToUpperInvariant() : "REAL WORLD  •  DOOR OPEN";
                insideChipDot.color = inside ? Theme.Success : Theme.Primary;
                bool gyro = ARModeManager.Instance != null && ARModeManager.Instance.CurrentMode == TrackingMode.GyroFallback;
                expHintText.text = inside
                    ? (gyro ? "Take real steps to explore. Turn back to see your room." : "Look around 360°. Turn back to see your room through the door.")
                    : (gyro ? "Take real steps toward the door, or hold the button to glide." : "Walk through the door, or hold the button to glide inside.");
            }

            if (loadingScreen != null && loadingScreen.gameObject.activeSelf)
            {
                if (Time.unscaledTime - loadingShown > 3.2f)
                {
                    loadingShown = Time.unscaledTime;
                    tipIndex = (tipIndex + 1) % Tips.Length;
                    loadingTip.text = Tips[tipIndex];
                }
            }
        }

        // ================================================================== screen management

        private void ShowOnly(RectTransform screen)
        {
            if (screen != null && keyUi != null && keyUi.IsActive) keyUi.Cancel();
            SetScreen(homeScreen, homeGroup, screen == homeScreen);
            SetScreen(placementHud, placementGroup, screen == placementHud);
            SetScreen(experienceHud, experienceGroup, screen == experienceHud);
        }

        private void SetScreen(RectTransform s, CanvasGroup g, bool on)
        {
            if (s == null) return;
            if (on)
            {
                s.gameObject.SetActive(true);
                g.alpha = 0f;
                g.interactable = true;
                g.blocksRaycasts = true;
                UIAnim.Fade(g, 1f, 0.35f);
            }
            else
            {
                s.gameObject.SetActive(false);
            }
        }

        // ================================================================== HOME

        private void BuildHome()
        {
            homeScreen = UIKit.Rect(root, "HomeScreen");
            UIKit.Stretch(homeScreen);
            homeGroup = UIKit.Group(homeScreen.gameObject);

            // Background: deep gradient + ambient colour blobs
            var bg = UIKit.GradientImage(homeScreen, "Bg", Theme.Bg1, Theme.Bg0);
            UIKit.Stretch(bg.rectTransform);
            bg.raycastTarget = true; // block AR taps behind the menu
            AddGlowBlob(homeScreen, new Vector2(0.1f, 0.92f), 900f, Theme.Primary.WithAlpha(0.16f));
            AddGlowBlob(homeScreen, new Vector2(0.95f, 0.55f), 1000f, Theme.Primary2.WithAlpha(0.14f));
            AddGlowBlob(homeScreen, new Vector2(0.2f, 0.1f), 800f, Theme.Success.WithAlpha(0.06f));

            var safe = UIKit.Rect(homeScreen, "Safe");
            UIKit.Stretch(safe);
            safe.gameObject.AddComponent<UISafeArea>();

            // ---------- App bar ----------
            var appBar = UIKit.Rect(safe, "AppBar");
            UIKit.TopRow(appBar, 24f, 132f, 44f, 44f);

            var logo = UIKit.Box(appBar, "Logo", Color.white);
            logo.sprite = UIKit.Logo;
            UIKit.Place(logo.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(104f, 104f));
            var logoDoor = UIKit.IconImage(logo.transform, "door", Color.white.WithAlpha(0.95f), 44f);
            logoDoor.rectTransform.anchoredPosition = Vector2.zero;

            var title = UIKit.Label(appBar, "Dimension Gateway", 46, FontWeight.Bold, Theme.Text);
            UIKit.Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(128f, 20f), new Vector2(700f, 64f));
            var sub = UIKit.Label(appBar, "AR portals to virtual worlds", 26, FontWeight.Regular, Theme.TextMuted);
            UIKit.Place(sub.rectTransform, new Vector2(0f, 0.5f), new Vector2(128f, -28f), new Vector2(700f, 40f));

            var settingsBtn = UIKit.RoundIcon(appBar, "SettingsBtn", "settings", 96f, Theme.Surface2.WithAlpha(0.9f), Theme.Text, OpenSettings);
            UIKit.Place((RectTransform)settingsBtn.transform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(96f, 96f));

            // ---------- Scroll content ----------
            var scrollRt = UIKit.Rect(safe, "Scroll");
            UIKit.Stretch(scrollRt, 0f, 170f, 0f, 0f);
            scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.12f;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 40f;
            var vp = UIKit.Rect(scrollRt, "Viewport");
            UIKit.Stretch(vp);
            vp.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(0, 40);
            var vpImg = vp.gameObject.AddComponent<Image>();
            vpImg.color = new Color(0, 0, 0, 0.001f);
            scroll.viewport = vp;

            cardsContent = UIKit.Rect(vp, "Content");
            cardsContent.anchorMin = new Vector2(0f, 1f);
            cardsContent.anchorMax = new Vector2(1f, 1f);
            cardsContent.pivot = new Vector2(0.5f, 1f);
            cardsContent.anchoredPosition = Vector2.zero;
            cardsContent.sizeDelta = Vector2.zero;
            var vlg = cardsContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(44, 44, 12, 330);
            vlg.spacing = 40f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            cardsContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = cardsContent;

            // Hero headline
            var hero = UIKit.Rect(cardsContent, "Hero");
            hero.gameObject.AddComponent<LayoutElement>().preferredHeight = 250f;
            var h1 = UIKit.Label(hero, "Open a door\nto another world", 64, FontWeight.Bold, Theme.Text, TextAnchor.UpperLeft);
            UIKit.TopRow(h1.rectTransform, 10f, 170f);
            h1.lineSpacing = 0.85f;
            var h2 = UIKit.Label(hero, "Pick a world, place the portal on your floor, then walk through it.", 28, FontWeight.Regular, Theme.TextMuted, TextAnchor.UpperLeft);
            UIKit.TopRow(h2.rectTransform, 182f, 70f);

            // Status chips
            var chips = UIKit.Rect(cardsContent, "Chips");
            chips.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;
            var chipRow = chips.gameObject.AddComponent<HorizontalLayoutGroup>();
            chipRow.spacing = 18f;
            chipRow.childAlignment = TextAnchor.MiddleLeft;
            chipRow.childControlWidth = true;
            chipRow.childControlHeight = true;
            chipRow.childForceExpandWidth = false;
            chipRow.childForceExpandHeight = true;
            Image modeDot;
            modeChipText = MakeChip(chips, "ModeChip", "cube", "Auto tracking", out modeDot, OpenSettings);
            modeDot.color = Theme.Primary;
            cloudChipText = MakeChip(chips, "CloudChip", "cloud", "Connecting...", out cloudChipDot, null);
            cloudChipDot.color = Theme.Warning;

            // Section header
            var section = UIKit.Rect(cardsContent, "SectionHeader");
            section.gameObject.AddComponent<LayoutElement>().preferredHeight = 70f;
            var st = UIKit.Label(section, "Worlds", 40, FontWeight.Bold, Theme.Text);
            UIKit.Stretch(st.rectTransform);
            worldsCountText = UIKit.Label(section, "", 26, FontWeight.Medium, Theme.TextMuted, TextAnchor.MiddleRight);
            UIKit.Stretch(worldsCountText.rectTransform);

            // ---------- Sticky bottom CTA ----------
            var ctaFade = UIKit.GradientImage(safe, "CtaFade", Theme.Bg0.WithAlpha(0f), Theme.Bg0.WithAlpha(0.97f));
            UIKit.BottomRow(ctaFade.rectTransform, -60f, 360f);
            var cta = UIKit.Rect(safe, "Cta");
            UIKit.BottomRow(cta, 40f, 156f, 44f, 44f);
            var ctaGlow = UIKit.Box(cta, "CtaGlow", Theme.Primary.WithAlpha(0.35f));
            ctaGlow.sprite = UIKit.Glow;
            UIKit.Stretch(ctaGlow.rectTransform, -60f, -50f, -60f, -70f);
            ctaGlow.gameObject.AddComponent<UIPulse>().alphaTarget = ctaGlow;
            var ctaPulse = ctaGlow.GetComponent<UIPulse>();
            ctaPulse.alphaMin = 0.18f; ctaPulse.alphaMax = 0.42f; ctaPulse.scaleAmount = 0.02f;

            ctaButtonBg = UIKit.Box(cta, "CtaButton", Color.white, 78f);
            UIKit.Stretch(ctaButtonBg.rectTransform);
            var ctaGrad = UIKit.GradientImage(ctaButtonBg.transform, "Grad", Theme.Primary, Theme.Primary2, true);
            UIKit.Stretch(ctaGrad.rectTransform);
            ctaButtonBg.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var ctaIcon = UIKit.Box(ctaButtonBg.transform, "IconBg", Color.white.WithAlpha(0.18f));
            ctaIcon.sprite = UIKit.Circle;
            UIKit.Place(ctaIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(112f, 112f));
            var ctaDoor = UIKit.IconImage(ctaIcon.transform, "door", Color.white, 56f);
            ctaDoor.rectTransform.anchoredPosition = Vector2.zero;
            ctaTitle = UIKit.Label(ctaButtonBg.transform, "Open Portal", 40, FontWeight.Bold, Color.white);
            UIKit.Stretch(ctaTitle.rectTransform, 160f, 22f, 110f, 66f);
            ctaSubtitle = UIKit.Label(ctaButtonBg.transform, "", 25, FontWeight.Medium, Color.white.WithAlpha(0.85f));
            UIKit.Stretch(ctaSubtitle.rectTransform, 160f, 84f, 110f, 18f);
            ctaSubtitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            var arrow = UIKit.IconImage(ctaButtonBg.transform, "play", Color.white, 40f);
            UIKit.Place(arrow.rectTransform, new Vector2(1f, 0.5f), new Vector2(-50f, 0f), new Vector2(40f, 40f));
            UIKit.MakeButton(ctaButtonBg, () => OpenWorld(selectedEnvironment));
        }

        private void AddGlowBlob(Transform parent, Vector2 anchor, float size, Color color)
        {
            var g = UIKit.Box(parent, "GlowBlob", color);
            g.sprite = UIKit.Glow;
            g.rectTransform.anchorMin = g.rectTransform.anchorMax = anchor;
            g.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            g.rectTransform.anchoredPosition = Vector2.zero;
            g.rectTransform.sizeDelta = new Vector2(size, size);
        }

        private Text MakeChip(Transform parent, string name, string icon, string text, out Image dot, System.Action onClick)
        {
            var chip = UIKit.Box(parent, name, Theme.Surface2.WithAlpha(0.85f), 38f);
            var h = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(26, 30, 0, 0);
            h.spacing = 14f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            dot = UIKit.Box(chip.transform, "Dot", Theme.Primary);
            dot.sprite = UIKit.Circle;
            var dle = dot.gameObject.AddComponent<LayoutElement>();
            dle.preferredWidth = 16f; dle.preferredHeight = 16f;

            var ic = UIKit.IconImage(chip.transform, icon, Theme.TextMuted, 32f);
            var ile = ic.gameObject.AddComponent<LayoutElement>();
            ile.preferredWidth = 32f; ile.preferredHeight = 32f;

            var t = UIKit.Label(chip.transform, text, 26, FontWeight.Medium, Theme.Text);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (onClick != null) UIKit.MakeButton(chip, onClick);
            return t;
        }

        // ---------------------------------------------------------------- world cards

        private class WorldCard
        {
            public EnvironmentInfo env;
            public RectTransform root;
            public Image border;
            public RawImage thumb;
            public Text title, mood, desc, status, sizeChip;
            public Image statusDot;
            public Image downloadBg;
            public RawImage downloadIcon;
            public Text downloadText;
            public RectTransform progressFill;
            public RectTransform progressTrack;
            public bool downloading;
            public CanvasGroup group;
        }

        private void RebuildCards()
        {
            foreach (var c in cards)
            {
                if (c.root != null) Destroy(c.root.gameObject);
            }
            cards.Clear();

            for (int i = 0; i < environments.Count; i++)
            {
                cards.Add(BuildCard(environments[i]));
            }
            if (worldsCountText != null) worldsCountText.text = environments.Count + " available";
            RefreshSelection();
            RefreshAllCardStates();
        }

        private WorldCard BuildCard(EnvironmentInfo env)
        {
            var card = new WorldCard { env = env };
            EnvironmentProfile profile = EnvironmentProfiles.Get(env.id);

            card.root = UIKit.Rect(cardsContent, "Card_" + env.id);
            var le = card.root.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 780f;
            card.group = UIKit.Group(card.root.gameObject);

            // soft shadow + selection border + surface
            var shadow = UIKit.Box(card.root, "Shadow", new Color(0f, 0f, 0f, 0.55f));
            shadow.sprite = UIKit.Shadow;
            shadow.type = Image.Type.Sliced;
            UIKit.Stretch(shadow.rectTransform, -34f, -22f, -34f, -46f);

            card.border = UIKit.Box(card.root, "Border", Theme.Stroke, 50f);
            UIKit.Stretch(card.border.rectTransform, -5f, -5f, -5f, -5f);

            var surface = UIKit.Box(card.root, "Surface", Theme.Surface, 46f);
            UIKit.Stretch(surface.rectTransform);
            surface.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            UIKit.MakeButton(surface, () => SelectEnvironment(env));
            surface.GetComponent<UIPress>().pressedScale = 0.985f;

            // Thumbnail
            card.thumb = UIKit.Rect(surface.transform, "Thumb").gameObject.AddComponent<RawImage>();
            card.thumb.color = Color.white;
            card.thumb.raycastTarget = false;
            UIKit.TopRow(card.thumb.rectTransform, 0f, 560f);
            card.thumb.gameObject.AddComponent<UICoverFit>();
            card.thumb.texture = UIKit.Gradient(profile.skyHorizon, profile.skyZenith);

            var shade = UIKit.GradientImage(surface.transform, "Shade", new Color(0f, 0f, 0f, 0f), Theme.Surface);
            UIKit.TopRow(shade.rectTransform, 250f, 312f);
            var topShade = UIKit.GradientImage(surface.transform, "TopShade", new Color(0f, 0f, 0f, 0.45f), new Color(0f, 0f, 0f, 0f));
            UIKit.TopRow(topShade.rectTransform, 0f, 160f);

            // Biome tag (top-left) + size (top-right)
            var tag = UIKit.Box(surface.transform, "Tag", new Color(0f, 0f, 0f, 0.45f), 30f);
            var tagH = tag.gameObject.AddComponent<HorizontalLayoutGroup>();
            tagH.padding = new RectOffset(24, 24, 10, 10);
            tagH.childControlWidth = true; tagH.childControlHeight = true;
            tagH.childForceExpandWidth = false;
            var tagFit = tag.gameObject.AddComponent<ContentSizeFitter>();
            tagFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            tagFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            tag.rectTransform.anchorMin = tag.rectTransform.anchorMax = tag.rectTransform.pivot = new Vector2(0f, 1f);
            tag.rectTransform.anchoredPosition = new Vector2(30f, -30f);
            var tagText = UIKit.Label(tag.transform, string.IsNullOrEmpty(env.biomeTag) ? "VR WORLD" : env.biomeTag, 22, FontWeight.Bold, profile.accent);
            tagText.horizontalOverflow = HorizontalWrapMode.Overflow;

            var size = UIKit.Box(surface.transform, "Size", new Color(0f, 0f, 0f, 0.45f), 30f);
            var sizeH = size.gameObject.AddComponent<HorizontalLayoutGroup>();
            sizeH.padding = new RectOffset(24, 24, 10, 10);
            sizeH.childControlWidth = true; sizeH.childControlHeight = true;
            var sizeFit = size.gameObject.AddComponent<ContentSizeFitter>();
            sizeFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            sizeFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            size.rectTransform.anchorMin = size.rectTransform.anchorMax = size.rectTransform.pivot = new Vector2(1f, 1f);
            size.rectTransform.anchoredPosition = new Vector2(-30f, -30f);
            card.sizeChip = UIKit.Label(size.transform, env.sizeDisplay, 22, FontWeight.Medium, Color.white);
            card.sizeChip.horizontalOverflow = HorizontalWrapMode.Overflow;

            // Title + mood over the image bottom
            card.title = UIKit.Label(surface.transform, env.name, 48, FontWeight.Bold, Color.white, TextAnchor.LowerLeft);
            UIKit.TopRow(card.title.rectTransform, 430f, 70f, 40f, 40f);
            var moodRow = UIKit.Rect(surface.transform, "Mood");
            UIKit.TopRow(moodRow, 506f, 40f, 40f, 40f);
            var note = UIKit.IconImage(moodRow, "music", profile.accent, 30f);
            UIKit.Place(note.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(30f, 30f));
            card.mood = UIKit.Label(moodRow, profile.displayMood, 25, FontWeight.Medium, Theme.TextMuted);
            UIKit.Stretch(card.mood.rectTransform, 44f, 0f, 0f, 0f);

            card.desc = UIKit.Label(surface.transform, env.description, 26, FontWeight.Regular, Theme.TextMuted, TextAnchor.UpperLeft);
            UIKit.TopRow(card.desc.rectTransform, 566f, 76f, 40f, 40f);
            card.desc.verticalOverflow = VerticalWrapMode.Truncate;

            // Bottom action row
            var actions = UIKit.Rect(surface.transform, "Actions");
            UIKit.BottomRow(actions, 28f, 92f, 40f, 32f);

            card.statusDot = UIKit.Box(actions, "StatusDot", Theme.Success);
            card.statusDot.sprite = UIKit.Circle;
            UIKit.Place(card.statusDot.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
            card.status = UIKit.Label(actions, "", 24, FontWeight.Medium, Theme.TextMuted);
            UIKit.Stretch(card.status.rectTransform, 30f, 0f, 520f, 0f);

            card.progressTrack = UIKit.Box(actions, "ProgressTrack", Theme.Surface2, 6f).rectTransform;
            card.progressTrack.anchorMin = new Vector2(0f, 0f);
            card.progressTrack.anchorMax = new Vector2(1f, 0f);
            card.progressTrack.pivot = new Vector2(0f, 0f);
            card.progressTrack.offsetMin = new Vector2(0f, -14f);
            card.progressTrack.offsetMax = new Vector2(-520f, -4f);
            var fill = UIKit.Box(card.progressTrack, "Fill", Theme.Primary, 6f);
            card.progressFill = fill.rectTransform;
            card.progressFill.anchorMin = Vector2.zero;
            card.progressFill.anchorMax = new Vector2(0f, 1f);
            card.progressFill.pivot = new Vector2(0f, 0.5f);
            card.progressFill.offsetMin = Vector2.zero;
            card.progressFill.offsetMax = Vector2.zero;
            card.progressTrack.gameObject.SetActive(false);

            // Download / sync button
            card.downloadBg = UIKit.Box(actions, "DownloadBtn", Theme.Surface2, 46f);
            UIKit.Place(card.downloadBg.rectTransform, new Vector2(1f, 0.5f), new Vector2(-250f, 0f), new Vector2(240f, 92f));
            card.downloadIcon = UIKit.IconImage(card.downloadBg.transform, "download", Theme.Text, 34f);
            UIKit.Place(card.downloadIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(34f, 34f));
            card.downloadText = UIKit.Label(card.downloadBg.transform, "Cloud", 25, FontWeight.Bold, Theme.Text);
            UIKit.Stretch(card.downloadText.rectTransform, 76f, 0f, 16f, 0f);
            UIKit.MakeButton(card.downloadBg, () => OnCardDownloadClicked(card));

            // Open button
            var open = UIKit.Pill(actions, "OpenBtn", "Open", "play", profile.accent, Theme.Bg0, 28, 46f, () => OpenWorld(env), out _);
            UIKit.Place((RectTransform)open.transform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(230f, 92f));

            // Thumbnail (local resource first, then VPS)
            if (EnvironmentDownloadManager.Instance != null)
            {
                RawImage target = card.thumb;
                EnvironmentDownloadManager.Instance.FetchThumbnail(env.id, env.thumbnailFile, (tex) =>
                {
                    if (target != null && tex != null) target.texture = tex;
                });
            }

            // entrance animation
            card.group.alpha = 0f;
            UIAnim.Fade(card.group, 1f, 0.5f, 0.12f * cards.Count + 0.1f);
            return card;
        }

        private void SelectEnvironment(EnvironmentInfo env)
        {
            selectedEnvironment = env;
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            foreach (var c in cards)
            {
                bool sel = selectedEnvironment != null && c.env.id == selectedEnvironment.id;
                Color accent = EnvironmentProfiles.Get(c.env.id).accent;
                c.border.color = sel ? accent.WithAlpha(0.95f) : Theme.Stroke;
            }
            if (selectedEnvironment != null && ctaSubtitle != null)
            {
                EnvironmentProfile p = EnvironmentProfiles.Get(selectedEnvironment.id);
                ctaTitle.text = "Open Portal";
                ctaSubtitle.text = selectedEnvironment.name + "  •  place the door in your room";
                var grad = ctaButtonBg.transform.Find("Grad");
                if (grad != null)
                {
                    grad.GetComponent<RawImage>().texture = UIKit.Gradient(p.accent, Theme.Primary2, true);
                }
            }
        }

        private void RefreshAllCardStates()
        {
            foreach (var c in cards) RefreshCardState(c);
        }

        private void RefreshCardState(WorldCard c)
        {
            if (c == null || c.downloading) return;
            var dm = EnvironmentDownloadManager.Instance;
            bool synced = dm != null && dm.IsEnvironmentDownloadedFromVPS(c.env.bundleFile);
            bool offline = dm != null && dm.IsEnvironmentAvailableOffline(c.env.bundleFile);
            float partial = (!synced && dm != null) ? dm.GetPartialProgress(c.env) : -1f;

            c.progressTrack.gameObject.SetActive(partial > 0f);
            if (partial > 0f) SetFill(c.progressFill, partial);
            c.status.text = synced ? "Cloud synced  •  ready"
                : (partial > 0f ? $"Paused at {Mathf.RoundToInt(partial * 100f)}%  •  tap Cloud to resume"
                : (offline ? "Offline ready  •  HD" : "Cloud download  •  " + c.env.sizeDisplay));
            c.status.color = Theme.TextMuted;
            c.statusDot.color = synced ? Theme.Success : (offline ? Theme.Primary : Theme.Warning);
            c.downloadText.text = synced ? "Synced" : "Cloud";
            c.downloadIcon.texture = UIKit.Icon(synced ? "check" : "download");
            c.downloadIcon.color = synced ? Theme.Success : Theme.Text;
            c.downloadBg.color = synced ? Theme.Success.WithAlpha(0.14f) : Theme.Surface2;
        }

        private void OnCardDownloadClicked(WorldCard card)
        {
            var dm = EnvironmentDownloadManager.Instance;
            if (dm == null || card.downloading) return;
            card.downloading = true;
            card.progressTrack.gameObject.SetActive(true);
            card.downloadText.text = "0%";
            card.status.text = "Connecting to cloud...";
            SetFill(card.progressFill, 0.02f);

            dm.DownloadEnvironment(card.env,
                (progress, bytes) =>
                {
                    SetFill(card.progressFill, Mathf.Max(0.02f, progress));
                    card.downloadText.text = Mathf.RoundToInt(progress * 100f) + "%";
                    string extra = dm.DescribeDownload(card.env.bundleFile);
                    card.status.text = $"{bytes / (1024f * 1024f):F0} / {card.env.sizeDisplay}" + (string.IsNullOrEmpty(extra) ? "" : "  •  " + extra);
                },
                (path) =>
                {
                    card.downloading = false;
                    RefreshCardState(card);
                    ShowToast(card.env.name + " synced from the cloud", Theme.Success);
                },
                (err) =>
                {
                    card.downloading = false;
                    RefreshCardState(card);
                    card.status.color = Theme.Danger;
                    ShowToast("Download stopped: " + err, Theme.Danger);
                });
        }

        private static void SetFill(RectTransform fill, float k)
        {
            if (fill == null) return;
            fill.anchorMax = new Vector2(Mathf.Clamp01(k), 1f);
            fill.offsetMax = Vector2.zero;
        }

        private void RefreshCloudChip()
        {
            if (cloudChipText == null) return;
            cloudChipText.text = cloudOnline ? "Cloud online" : "Offline mode";
            cloudChipDot.color = cloudOnline ? Theme.Success : Theme.Warning;
            RefreshSettings();
        }

        // ================================================================== SPLASH

        private void BuildSplash()
        {
            splashScreen = UIKit.Rect(root, "Splash");
            UIKit.Stretch(splashScreen);
            splashGroup = UIKit.Group(splashScreen.gameObject);
            var bg = UIKit.GradientImage(splashScreen, "Bg", Theme.Bg1, Theme.Bg0);
            UIKit.Stretch(bg.rectTransform);
            bg.raycastTarget = true;
            AddGlowBlob(splashScreen, new Vector2(0.5f, 0.56f), 1100f, Theme.Primary2.WithAlpha(0.22f));
            AddGlowBlob(splashScreen, new Vector2(0.5f, 0.56f), 700f, Theme.Primary.WithAlpha(0.18f));

            var center = UIKit.Rect(splashScreen, "Center");
            center.anchorMin = center.anchorMax = new Vector2(0.5f, 0.56f);
            center.sizeDelta = new Vector2(900f, 900f);

            var ring = UIKit.Box(center, "Ring", Theme.Primary);
            ring.sprite = UIKit.Ring;
            UIKit.Place(ring.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(380f, 380f));
            ring.gameObject.AddComponent<UISpin>().degreesPerSecond = -160f;
            var ring2 = UIKit.Box(center, "Ring2", Theme.Primary2.WithAlpha(0.8f));
            ring2.sprite = UIKit.Ring;
            UIKit.Place(ring2.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(320f, 320f));
            ring2.gameObject.AddComponent<UISpin>().degreesPerSecond = 110f;

            var logo = UIKit.Box(center, "Logo", Color.white);
            logo.sprite = UIKit.Logo;
            UIKit.Place(logo.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(240f, 240f));
            logo.gameObject.AddComponent<UIPulse>().speed = 2.4f;
            var door = UIKit.IconImage(logo.transform, "door", Color.white, 100f);
            door.rectTransform.anchoredPosition = Vector2.zero;

            var appName = UIKit.Label(center, "Dimension Gateway", 64, FontWeight.Bold, Theme.Text, TextAnchor.MiddleCenter);
            UIKit.Place(appName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -150f), new Vector2(1000f, 90f));
            var tag = UIKit.Label(center, "Step from your room into virtual worlds", 30, FontWeight.Regular, Theme.TextMuted, TextAnchor.MiddleCenter);
            UIKit.Place(tag.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -222f), new Vector2(1000f, 50f));

            var track = UIKit.Box(splashScreen, "Track", Theme.Surface2, 8f);
            track.rectTransform.anchorMin = new Vector2(0.22f, 0.14f);
            track.rectTransform.anchorMax = new Vector2(0.78f, 0.14f);
            track.rectTransform.sizeDelta = new Vector2(0f, 12f);
            var fill = UIKit.Box(track.transform, "Fill", Theme.Primary, 8f);
            splashFill = fill.rectTransform;
            splashFill.anchorMin = Vector2.zero;
            splashFill.anchorMax = new Vector2(0f, 1f);
            splashFill.offsetMin = Vector2.zero;
            splashFill.offsetMax = Vector2.zero;

            splashStatus = UIKit.Label(splashScreen, "Starting...", 26, FontWeight.Medium, Theme.TextMuted, TextAnchor.MiddleCenter);
            splashStatus.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            splashStatus.rectTransform.anchorMax = new Vector2(1f, 0.14f);
            splashStatus.rectTransform.sizeDelta = new Vector2(0f, 60f);
            splashStatus.rectTransform.anchoredPosition = new Vector2(0f, -56f);

            var ver = UIKit.Label(splashScreen, "v" + Application.version + "  •  AR + VR", 22, FontWeight.Regular, Theme.TextDim, TextAnchor.MiddleCenter);
            ver.rectTransform.anchorMin = new Vector2(0f, 0.05f);
            ver.rectTransform.anchorMax = new Vector2(1f, 0.05f);
            ver.rectTransform.sizeDelta = new Vector2(0f, 40f);
        }

        private IEnumerator SplashRoutine()
        {
            splashScreen.gameObject.SetActive(true);
            splashScreen.SetAsLastSibling();
            splashGroup.alpha = 1f;
            float t = 0f;
            const float minTime = 2.4f;
            while (t < minTime || (!manifestDone && t < 7f))
            {
                t += Time.unscaledDeltaTime;
                float target = manifestDone ? Mathf.Clamp01(t / minTime) : Mathf.Min(0.85f, t / minTime);
                SetFill(splashFill, Mathf.Lerp(splashFill.anchorMax.x, target, 0.15f));
                splashStatus.text = t < 0.7f ? "Warming up the portal engine..."
                    : !manifestDone ? "Connecting to world server..."
                    : (cloudOnline ? "Worlds synced from the cloud" : "Offline mode - built-in worlds ready");
                yield return null;
            }
            SetFill(splashFill, 1f);
            yield return new WaitForSecondsRealtime(0.2f);

            if (AmbientAudioManager.Instance != null) AmbientAudioManager.Instance.EnterMenu();
            bool fadeDone = false;
            UIAnim.Fade(splashGroup, 0f, 0.55f, 0f, () => fadeDone = true);
            while (!fadeDone) yield return null;
            splashScreen.gameObject.SetActive(false);
            if (!cloudOnline) ShowToast("Cloud server offline - using worlds stored in the app", Theme.Warning);
        }

        // ================================================================== LOADING (open world)

        private void BuildLoadingScreen()
        {
            loadingScreen = UIKit.Rect(root, "LoadingScreen");
            UIKit.Stretch(loadingScreen);
            loadingGroup = UIKit.Group(loadingScreen.gameObject);

            var solid = UIKit.Box(loadingScreen, "Solid", Theme.Bg0);
            UIKit.Stretch(solid.rectTransform);
            solid.raycastTarget = true;

            loadingBg = UIKit.Rect(loadingScreen, "WorldBg").gameObject.AddComponent<RawImage>();
            UIKit.Stretch(loadingBg.rectTransform);
            loadingBg.color = new Color(0.55f, 0.55f, 0.6f, 1f);
            loadingBg.raycastTarget = false;
            loadingBg.gameObject.AddComponent<UICoverFit>();

            var shade = UIKit.GradientImage(loadingScreen, "Shade", Theme.Bg0.WithAlpha(0.35f), Theme.Bg0.WithAlpha(0.96f));
            UIKit.Stretch(shade.rectTransform);

            var center = UIKit.Rect(loadingScreen, "Center");
            center.anchorMin = center.anchorMax = new Vector2(0.5f, 0.52f);
            center.sizeDelta = new Vector2(1000f, 1000f);

            loadingSpinner = UIKit.Box(center, "Spinner", Theme.Primary);
            loadingSpinner.sprite = UIKit.Ring;
            UIKit.Place(loadingSpinner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 160f), new Vector2(300f, 300f));
            loadingSpinner.gameObject.AddComponent<UISpin>().degreesPerSecond = -260f;
            var inner = UIKit.Box(center, "Inner", Theme.Surface.WithAlpha(0.85f));
            inner.sprite = UIKit.Circle;
            UIKit.Place(inner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 160f), new Vector2(240f, 240f));
            loadingPercent = UIKit.Label(inner.transform, "0%", 56, FontWeight.Bold, Theme.Text, TextAnchor.MiddleCenter);
            UIKit.Stretch(loadingPercent.rectTransform);

            var opening = UIKit.Label(center, "OPENING PORTAL TO", 26, FontWeight.Bold, Theme.TextMuted, TextAnchor.MiddleCenter);
            UIKit.Place(opening.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(1000f, 44f));
            loadingWorldName = UIKit.Label(center, "World", 64, FontWeight.Bold, Theme.Text, TextAnchor.MiddleCenter);
            UIKit.Place(loadingWorldName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -130f), new Vector2(1000f, 90f));

            var track = UIKit.Box(center, "Track", Theme.Surface2, 9f);
            UIKit.Place(track.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -230f), new Vector2(720f, 16f));
            var fill = UIKit.Box(track.transform, "Fill", Theme.Primary, 9f);
            loadingFill = fill.rectTransform;
            loadingFill.anchorMin = Vector2.zero;
            loadingFill.anchorMax = new Vector2(0f, 1f);
            loadingFill.offsetMin = Vector2.zero;
            loadingFill.offsetMax = Vector2.zero;

            loadingStage = UIKit.Label(center, "", 28, FontWeight.Medium, Theme.TextMuted, TextAnchor.MiddleCenter);
            UIKit.Place(loadingStage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -310f), new Vector2(1000f, 96f));

            var tipBox = UIKit.Box(loadingScreen, "TipBox", Theme.Glass, 36f);
            UIKit.BottomRow(tipBox.rectTransform, 140f, 150f, 60f, 60f);
            var tipIcon = UIKit.IconImage(tipBox.transform, "sparkle", Theme.Warning, 44f);
            UIKit.Place(tipIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(44f, 44f));
            loadingTip = UIKit.Label(tipBox.transform, Tips[0], 26, FontWeight.Regular, Theme.Text);
            UIKit.Stretch(loadingTip.rectTransform, 104f, 14f, 36f, 14f);

            loadingScreen.gameObject.SetActive(false);
        }

        private void ShowLoading(EnvironmentInfo env)
        {
            EnvironmentProfile p = EnvironmentProfiles.Get(env.id);
            loadingWorldName.text = env.name;
            loadingStage.text = "Preparing...";
            loadingPercent.text = "0%";
            loadingSpinner.color = p.accent;
            loadingFill.GetComponent<Image>().color = p.accent;
            SetFill(loadingFill, 0f);
            tipIndex = Random.Range(0, Tips.Length);
            loadingTip.text = Tips[tipIndex];
            loadingShown = Time.unscaledTime;

            loadingBg.texture = UIKit.Gradient(p.skyHorizon, p.skyZenith);
            if (EnvironmentDownloadManager.Instance != null)
            {
                EnvironmentDownloadManager.Instance.FetchThumbnail(env.id, env.thumbnailFile, (tex) =>
                {
                    if (tex != null && loadingBg != null) loadingBg.texture = tex;
                });
            }

            loadingScreen.gameObject.SetActive(true);
            loadingScreen.SetAsLastSibling();
            loadingGroup.alpha = 0f;
            loadingGroup.blocksRaycasts = true;
            UIAnim.Fade(loadingGroup, 1f, 0.3f);
        }

        private void UpdateLoading(float progress, string stage)
        {
            if (loadingFill == null) return;
            SetFill(loadingFill, progress);
            loadingPercent.text = Mathf.RoundToInt(progress * 100f) + "%";
            if (!string.IsNullOrEmpty(stage)) loadingStage.text = stage;
        }

        private void HideLoading()
        {
            UIAnim.Fade(loadingGroup, 0f, 0.45f, 0.15f, () =>
            {
                if (loadingScreen != null) loadingScreen.gameObject.SetActive(false);
            });
        }

        // ================================================================== OPEN WORLD FLOW

        private void OpenWorld(EnvironmentInfo env)
        {
            if (env == null || openingWorld) return;
            openingWorld = true;
            selectedEnvironment = env;
            RefreshSelection();
            ShowLoading(env);

            if (EnvironmentDownloadManager.Instance == null)
            {
                FinishOpenWorld(env);
                return;
            }

            EnvironmentDownloadManager.Instance.PrepareEnvironmentWorld(env, true,
                (worldObj) =>
                {
                    if (PortalController.Instance != null && worldObj != null)
                    {
                        PortalController.Instance.AttachWorldToPortal(worldObj);
                    }
                    FinishOpenWorld(env);
                },
                (progress, stage) => UpdateLoading(progress, stage),
                (reason) =>
                {
                    // Cloud world could not be downloaded: back to the menu (no fake placeholder world)
                    openingWorld = false;
                    HideLoading();
                    ShowOnly(homeScreen);
                    RefreshAllCardStates();
                    ShowToast("Download stopped: " + reason, Theme.Danger);
                });
        }

        private void FinishOpenWorld(EnvironmentInfo env)
        {
            openingWorld = false;
            if (AmbientAudioManager.Instance != null) AmbientAudioManager.Instance.EnterWorld(env.id);
            if (ARModeManager.Instance != null)
            {
                ARModeManager.Instance.BeginCameraSession();
                ARModeManager.Instance.PlacementLocked = RequireKey;
            }
            RefreshModeTexts();
            HideLoading();
            if (RequireKey && keyUi != null)
            {
                // Image target first: scan the printed QR portal key -> 3D key -> tap it -> door placement (+)
                ShowOnly(null);
                keyUi.Begin(env, OnPortalKeyUnlocked, ReturnToMenu);
                return;
            }
            SetPlacementStep(0);
            ShowOnly(placementHud);
        }

        private void OnPortalKeyUnlocked()
        {
            if (ARModeManager.Instance != null) ARModeManager.Instance.PlacementLocked = false;
            SetPlacementStep(0);
            ShowOnly(placementHud);
            ShowToast("Portal unlocked! Aim at the floor and place the door", Theme.Success);
        }

        private void ReturnToMenu()
        {
            if (keyUi != null) keyUi.Cancel();
            if (ARModeManager.Instance != null)
            {
                ARModeManager.Instance.PlacementLocked = false;
                ARModeManager.Instance.EnterIdleStartMenuState();
            }
            if (AmbientAudioManager.Instance != null) AmbientAudioManager.Instance.EnterMenu();
            ShowOnly(homeScreen);
            RefreshAllCardStates();
            for (int i = 0; i < cards.Count; i++)
            {
                cards[i].group.alpha = 0f;
                UIAnim.Fade(cards[i].group, 1f, 0.45f, 0.08f * i);
            }
        }

        // ================================================================== PLACEMENT HUD

        private void BuildPlacementHud()
        {
            placementHud = UIKit.Rect(root, "PlacementHUD");
            UIKit.Stretch(placementHud);
            placementGroup = UIKit.Group(placementHud.gameObject);
            var safe = UIKit.Rect(placementHud, "Safe");
            UIKit.Stretch(safe);
            safe.gameObject.AddComponent<UISafeArea>();

            // top glass card
            var card = UIKit.Box(safe, "TopCard", Theme.Glass, 44f);
            UIKit.TopRow(card.rectTransform, 28f, 300f, 36f, 36f);
            card.raycastTarget = true;

            var back = UIKit.RoundIcon(card.transform, "Back", "back", 88f, Color.white.WithAlpha(0.1f), Theme.Text, ReturnToMenu);
            UIKit.Place((RectTransform)back.transform, new Vector2(0f, 1f), new Vector2(26f, -26f), new Vector2(88f, 88f));

            string[] steps = { "Scan floor", "Place door", "Step inside" };
            for (int i = 0; i < 3; i++)
            {
                var stepRt = UIKit.Rect(card.transform, "Step" + i);
                UIKit.Place(stepRt, new Vector2(0f, 1f), new Vector2(140f + i * 260f, -36f), new Vector2(250f, 68f));
                stepDots[i] = UIKit.Box(stepRt, "Num", Theme.Surface2);
                stepDots[i].sprite = UIKit.Circle;
                UIKit.Place(stepDots[i].rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(52f, 52f));
                var num = UIKit.Label(stepDots[i].transform, (i + 1).ToString(), 26, FontWeight.Bold, Theme.Text, TextAnchor.MiddleCenter);
                UIKit.Stretch(num.rectTransform);
                stepLabels[i] = UIKit.Label(stepRt, steps[i], 25, FontWeight.Medium, Theme.TextMuted);
                UIKit.Stretch(stepLabels[i].rectTransform, 64f, 0f, 0f, 0f);
                stepLabels[i].horizontalOverflow = HorizontalWrapMode.Overflow;
            }

            placementDot = UIKit.Box(card.transform, "Dot", Theme.Warning);
            placementDot.sprite = UIKit.Circle;
            UIKit.Place(placementDot.rectTransform, new Vector2(0f, 0f), new Vector2(44f, 92f), new Vector2(22f, 22f));
            placementDot.gameObject.AddComponent<UIPulse>().scaleAmount = 0.35f;
            placementHint = UIKit.Label(card.transform, "Aim the ring at the floor", 30, FontWeight.Medium, Theme.Text);
            placementHint.rectTransform.anchorMin = new Vector2(0f, 0f);
            placementHint.rectTransform.anchorMax = new Vector2(1f, 0f);
            placementHint.rectTransform.pivot = new Vector2(0f, 0f);
            placementHint.rectTransform.offsetMin = new Vector2(86f, 40f);
            placementHint.rectTransform.offsetMax = new Vector2(-36f, 150f);

            // bottom controls
            var bottom = UIKit.Rect(safe, "Bottom");
            UIKit.BottomRow(bottom, 50f, 170f, 36f, 36f);

            var modeBtn = UIKit.Box(bottom, "ModeBtn", Theme.Glass, 50f);
            UIKit.Place(modeBtn.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(300f, 140f));
            var modeIcon = UIKit.IconImage(modeBtn.transform, "gyro", Theme.Primary, 50f);
            UIKit.Place(modeIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(34f, 14f), new Vector2(50f, 50f));
            var modeCap = UIKit.Label(modeBtn.transform, "TRACKING", 20, FontWeight.Bold, Theme.TextMuted);
            UIKit.Place(modeCap.rectTransform, new Vector2(0f, 0.5f), new Vector2(100f, 24f), new Vector2(190f, 34f));
            placementModeText = UIKit.Label(modeBtn.transform, "ARCore", 30, FontWeight.Bold, Theme.Text);
            UIKit.Place(placementModeText.rectTransform, new Vector2(0f, 0.5f), new Vector2(100f, -16f), new Vector2(190f, 44f));
            var modeHint = UIKit.Label(modeBtn.transform, "tap to switch", 19, FontWeight.Regular, Theme.TextDim);
            UIKit.Place(modeHint.rectTransform, new Vector2(0f, 0.5f), new Vector2(34f, -46f), new Vector2(240f, 30f));
            UIKit.MakeButton(modeBtn, ToggleTrackingMode);

            var place = UIKit.Pill(bottom, "PlaceBtn", "Place Door Here", "target", Theme.Primary, Theme.Bg0, 34, 70f, LockDoor, out _);
            var placeRt = (RectTransform)place.transform;
            placeRt.anchorMin = new Vector2(0f, 0.5f);
            placeRt.anchorMax = new Vector2(1f, 0.5f);
            placeRt.pivot = new Vector2(1f, 0.5f);
            placeRt.offsetMin = new Vector2(324f, -70f);
            placeRt.offsetMax = new Vector2(0f, 70f);
            var placeGlow = UIKit.Box(bottom, "PlaceGlow", Theme.Primary.WithAlpha(0.3f));
            placeGlow.sprite = UIKit.Glow;
            placeGlow.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            placeGlow.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            placeGlow.rectTransform.offsetMin = new Vector2(290f, -130f);
            placeGlow.rectTransform.offsetMax = new Vector2(30f, 130f);
            placeGlow.transform.SetSiblingIndex(place.transform.GetSiblingIndex());
            var pg = placeGlow.gameObject.AddComponent<UIPulse>();
            pg.alphaTarget = placeGlow; pg.alphaMin = 0.15f; pg.alphaMax = 0.4f; pg.scaleAmount = 0.03f;

            var tapHint = UIKit.Label(safe, "or tap anywhere on the floor", 24, FontWeight.Medium, Color.white.WithAlpha(0.8f), TextAnchor.MiddleCenter);
            UIKit.BottomRow(tapHint.rectTransform, 230f, 40f);

            placementHud.gameObject.SetActive(false);
        }

        private void SetPlacementStep(int step)
        {
            for (int i = 0; i < 3; i++)
            {
                bool done = i < step, current = i == step;
                stepDots[i].color = done ? Theme.Success : (current ? Theme.Primary : Theme.Surface2);
                stepLabels[i].color = current ? Theme.Text : (done ? Theme.Success : Theme.TextDim);
            }
        }

        private void LockDoor()
        {
            if (ARModeManager.Instance != null) ARModeManager.Instance.LockPortalAtReticle();
        }

        private void ToggleTrackingMode()
        {
            if (ARModeManager.Instance == null) return;
            bool switched = ARModeManager.Instance.ToggleActiveMode();
            if (!switched)
            {
                ShowToast("This phone has no ARCore - Gyro mode stays on (take real steps to walk)", Theme.Warning);
            }
            RefreshModeTexts();
        }

        private void OnPlacementHintUpdated(string hint, bool ready)
        {
            if (placementHint != null) placementHint.text = hint;
            if (placementDot != null) placementDot.color = ready ? Theme.Success : Theme.Warning;
            if (placementHud != null && placementHud.gameObject.activeSelf) SetPlacementStep(ready ? 1 : 0);
        }

        // ================================================================== EXPERIENCE HUD

        private void BuildExperienceHud()
        {
            experienceHud = UIKit.Rect(root, "ExperienceHUD");
            UIKit.Stretch(experienceHud);
            experienceGroup = UIKit.Group(experienceHud.gameObject);
            var safe = UIKit.Rect(experienceHud, "Safe");
            UIKit.Stretch(safe);
            safe.gameObject.AddComponent<UISafeArea>();

            var top = UIKit.Rect(safe, "Top");
            UIKit.TopRow(top, 28f, 110f, 36f, 36f);

            var home = UIKit.RoundIcon(top, "Home", "home", 104f, Theme.Glass, Theme.Text, ReturnToMenu);
            UIKit.Place((RectTransform)home.transform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(104f, 104f));

            var move = UIKit.RoundIcon(top, "Move", "move", 104f, Theme.Glass, Theme.Text, () =>
            {
                if (ARModeManager.Instance != null) ARModeManager.Instance.UnlockAndRepositionPortal();
            });
            UIKit.Place((RectTransform)move.transform, new Vector2(1f, 0.5f), new Vector2(-124f, 0f), new Vector2(104f, 104f));

            var mode = UIKit.Box(top, "Mode", Theme.Glass);
            mode.sprite = UIKit.Circle;
            UIKit.Place(mode.rectTransform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(104f, 104f));
            var modeIc = UIKit.IconImage(mode.transform, "gyro", Theme.Text, 44f);
            modeIc.rectTransform.anchoredPosition = new Vector2(0f, 10f);
            expModeText = UIKit.Label(mode.transform, "AR", 17, FontWeight.Bold, Theme.Primary, TextAnchor.MiddleCenter);
            UIKit.Place(expModeText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(100f, 26f));
            UIKit.MakeButton(mode, ToggleTrackingMode);

            // status chip
            var chip = UIKit.Box(safe, "InsideChip", Theme.Glass, 34f);
            chip.rectTransform.anchorMin = chip.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            chip.rectTransform.pivot = new Vector2(0.5f, 1f);
            chip.rectTransform.anchoredPosition = new Vector2(0f, -170f);
            var chipH = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
            chipH.padding = new RectOffset(28, 32, 14, 14);
            chipH.spacing = 14f;
            chipH.childAlignment = TextAnchor.MiddleCenter;
            chipH.childControlWidth = true; chipH.childControlHeight = true;
            chipH.childForceExpandWidth = false; chipH.childForceExpandHeight = false;
            var chipFit = chip.gameObject.AddComponent<ContentSizeFitter>();
            chipFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            chipFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            insideChipDot = UIKit.Box(chip.transform, "Dot", Theme.Primary);
            insideChipDot.sprite = UIKit.Circle;
            var dle = insideChipDot.gameObject.AddComponent<LayoutElement>();
            dle.preferredWidth = 18f; dle.preferredHeight = 18f;
            insideChipDot.gameObject.AddComponent<UIPulse>().scaleAmount = 0.3f;
            insideChipText = UIKit.Label(chip.transform, "REAL WORLD", 24, FontWeight.Bold, Theme.Text);
            insideChipText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // bottom: hint + glide
            var hintBox = UIKit.Box(safe, "HintBox", Theme.Glass, 34f);
            UIKit.BottomRow(hintBox.rectTransform, 300f, 96f, 70f, 70f);
            expHintText = UIKit.Label(hintBox.transform, "", 26, FontWeight.Medium, Theme.Text, TextAnchor.MiddleCenter);
            UIKit.Stretch(expHintText.rectTransform, 24f, 0f, 24f, 0f);

            var glideRoot = UIKit.Rect(safe, "Glide");
            glideRoot.anchorMin = glideRoot.anchorMax = new Vector2(0.5f, 0f);
            glideRoot.pivot = new Vector2(0.5f, 0f);
            glideRoot.anchoredPosition = new Vector2(0f, 60f);
            glideRoot.sizeDelta = new Vector2(220f, 220f);

            var ring = UIKit.Box(glideRoot, "Ring", Theme.Success.WithAlpha(0.35f));
            ring.sprite = UIKit.Glow;
            UIKit.Stretch(ring.rectTransform, -50f, -50f, -50f, -50f);
            glideRing = ring.rectTransform;
            var rp = ring.gameObject.AddComponent<UIPulse>();
            rp.alphaTarget = ring; rp.alphaMin = 0.2f; rp.alphaMax = 0.5f; rp.scaleAmount = 0.08f;

            var glide = UIKit.Box(glideRoot, "GlideBtn", Theme.Success);
            glide.sprite = UIKit.Circle;
            UIKit.Stretch(glide.rectTransform, 20f, 20f, 20f, 20f);
            glide.raycastTarget = true;
            glide.gameObject.AddComponent<GlideButtonHandler>();
            glide.gameObject.AddComponent<UIPress>().pressedScale = 0.9f;
            var walk = UIKit.IconImage(glide.transform, "walk", Theme.Bg0, 70f);
            walk.rectTransform.anchoredPosition = new Vector2(0f, 14f);
            var glideLbl = UIKit.Label(glide.transform, "HOLD", 22, FontWeight.Bold, Theme.Bg0, TextAnchor.MiddleCenter);
            UIKit.Place(glideLbl.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(160f, 32f));

            experienceHud.gameObject.SetActive(false);
        }

        private void OnPortalPlacedChanged(bool isPlaced)
        {
            if (homeScreen != null && homeScreen.gameObject.activeSelf) return;
            if (isPlaced)
            {
                SetPlacementStep(2);
                ShowOnly(experienceHud);
                ShowToast("Portal open! Walk through the door", Theme.Success);
            }
            else
            {
                SetPlacementStep(0);
                ShowOnly(placementHud);
            }
        }

        private void RefreshModeTexts()
        {
            if (ARModeManager.Instance == null) return;
            bool ar = ARModeManager.Instance.CurrentMode == TrackingMode.ARCore;
            if (placementModeText != null) placementModeText.text = ar ? "ARCore 6DoF" : "Gyro 3DoF";
            if (expModeText != null) expModeText.text = ar ? "ARCORE" : "GYRO";
            if (modeChipText != null) modeChipText.text = ARModeManager.Instance.GetPreferenceLabel();
        }

        private void OnDiagnostic(string status)
        {
            if (statusLine != null) statusLine.text = "Status: " + status;
        }

        // ================================================================== SETTINGS SHEET

        private void BuildSettingsSheet()
        {
            settingsSheet = UIKit.Rect(root, "SettingsSheet");
            UIKit.Stretch(settingsSheet);
            var cg = UIKit.Group(settingsSheet.gameObject);

            var dim = UIKit.Box(settingsSheet, "Dim", new Color(0f, 0f, 0f, 0.6f));
            UIKit.Stretch(dim.rectTransform);
            UIKit.MakeButton(dim, CloseSettings);
            Destroy(dim.GetComponent<UIPress>());

            var sheet = UIKit.Box(settingsSheet, "Sheet", Theme.Surface, 56f);
            sheet.raycastTarget = true;
            var sheetRt = sheet.rectTransform;
            sheetRt.anchorMin = new Vector2(0f, 0f);
            sheetRt.anchorMax = new Vector2(1f, 0f);
            sheetRt.pivot = new Vector2(0.5f, 0f);
            sheetRt.offsetMin = new Vector2(0f, -60f);
            sheetRt.offsetMax = new Vector2(0f, 1300f);

            var handle = UIKit.Box(sheet.transform, "Handle", Theme.TextDim, 6f);
            UIKit.Place(handle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(110f, 10f));

            var title = UIKit.Label(sheet.transform, "Settings", 48, FontWeight.Bold, Theme.Text);
            UIKit.TopRow(title.rectTransform, 60f, 70f, 56f, 56f);
            var close = UIKit.RoundIcon(sheet.transform, "Close", "close", 84f, Theme.Surface2, Theme.Text, CloseSettings);
            UIKit.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-48f, -52f), new Vector2(84f, 84f));

            // Tracking segmented control
            var tl = UIKit.Label(sheet.transform, "Camera tracking", 30, FontWeight.Bold, Theme.Text);
            UIKit.TopRow(tl.rectTransform, 170f, 50f, 56f, 56f);
            var td = UIKit.Label(sheet.transform, "Auto uses ARCore when your phone supports it, otherwise Gyro + camera (works on every phone).", 24, FontWeight.Regular, Theme.TextMuted, TextAnchor.UpperLeft);
            UIKit.TopRow(td.rectTransform, 222f, 76f, 56f, 56f);

            var seg = UIKit.Box(sheet.transform, "Segment", Theme.Bg0.WithAlpha(0.8f), 44f);
            UIKit.TopRow(seg.rectTransform, 314f, 108f, 56f, 56f);
            string[] labels = { "Auto", "ARCore", "Gyro" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var b = UIKit.Box(seg.transform, "Opt" + i, Color.clear, 38f);
                b.rectTransform.anchorMin = new Vector2(i / 3f, 0f);
                b.rectTransform.anchorMax = new Vector2((i + 1) / 3f, 1f);
                b.rectTransform.offsetMin = new Vector2(8f, 8f);
                b.rectTransform.offsetMax = new Vector2(-8f, -8f);
                segmentBgs[i] = b;
                segmentTexts[i] = UIKit.Label(b.transform, labels[i], 28, FontWeight.Bold, Theme.TextMuted, TextAnchor.MiddleCenter);
                UIKit.Stretch(segmentTexts[i].rectTransform);
                UIKit.MakeButton(b, () => SetTrackingPreference(idx));
            }

            // Sound toggle
            var sRow = UIKit.Rect(sheet.transform, "SoundRow");
            UIKit.TopRow(sRow, 470f, 110f, 56f, 56f);
            var sIcon = UIKit.IconImage(sRow, "music", Theme.Primary, 50f);
            UIKit.Place(sIcon.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(50f, 50f));
            var sl = UIKit.Label(sRow, "Nature sounds & music", 30, FontWeight.Bold, Theme.Text);
            UIKit.Place(sl.rectTransform, new Vector2(0f, 0.5f), new Vector2(80f, 18f), new Vector2(700f, 44f));
            var sd = UIKit.Label(sRow, "Unique soundscape for every world", 24, FontWeight.Regular, Theme.TextMuted);
            UIKit.Place(sd.rectTransform, new Vector2(0f, 0.5f), new Vector2(80f, -24f), new Vector2(700f, 36f));
            soundTrack = UIKit.Box(sRow, "Track", Theme.Success, 40f);
            UIKit.Place(soundTrack.rectTransform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(140f, 80f));
            var knob = UIKit.Box(soundTrack.transform, "Knob", Color.white);
            knob.sprite = UIKit.Circle;
            soundKnob = knob.rectTransform;
            soundKnob.anchorMin = soundKnob.anchorMax = new Vector2(0f, 0.5f);
            soundKnob.pivot = new Vector2(0.5f, 0.5f);
            soundKnob.sizeDelta = new Vector2(64f, 64f);
            UIKit.MakeButton(soundTrack, ToggleSound);

            // Portal keys (QR image targets) toggle
            var kRow = UIKit.Rect(sheet.transform, "KeysRow");
            UIKit.TopRow(kRow, 600f, 110f, 56f, 56f);
            var kIcon = UIKit.IconImage(kRow, "key", Theme.Warning, 50f);
            UIKit.Place(kIcon.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(50f, 50f));
            var kl = UIKit.Label(kRow, "Portal keys (QR image targets)", 30, FontWeight.Bold, Theme.Text);
            UIKit.Place(kl.rectTransform, new Vector2(0f, 0.5f), new Vector2(80f, 18f), new Vector2(700f, 44f));
            var kd = UIKit.Label(kRow, "Scan the printed key before the door appears", 24, FontWeight.Regular, Theme.TextMuted);
            UIKit.Place(kd.rectTransform, new Vector2(0f, 0.5f), new Vector2(80f, -24f), new Vector2(700f, 36f));
            keysTrack = UIKit.Box(kRow, "Track", Theme.Success, 40f);
            UIKit.Place(keysTrack.rectTransform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(140f, 80f));
            var kKnob = UIKit.Box(keysTrack.transform, "Knob", Color.white);
            kKnob.sprite = UIKit.Circle;
            keysKnob = kKnob.rectTransform;
            keysKnob.anchorMin = keysKnob.anchorMax = new Vector2(0f, 0.5f);
            keysKnob.pivot = new Vector2(0.5f, 0.5f);
            keysKnob.sizeDelta = new Vector2(64f, 64f);
            UIKit.MakeButton(keysTrack, () =>
            {
                PlayerPrefs.SetInt(PrefKeys, RequireKey ? 0 : 1);
                PlayerPrefs.Save();
                RefreshSettings();
            });

            // Info rows
            var cloud = UIKit.Label(sheet.transform, "", 24, FontWeight.Regular, Theme.TextMuted, TextAnchor.UpperLeft);
            cloud.name = "CloudInfo";
            UIKit.TopRow(cloud.rectTransform, 740f, 80f, 56f, 56f);
            statusLine = UIKit.Label(sheet.transform, "Status: ready", 22, FontWeight.Regular, Theme.TextDim, TextAnchor.UpperLeft);
            UIKit.TopRow(statusLine.rectTransform, 820f, 70f, 56f, 56f);

            var about = UIKit.Box(sheet.transform, "About", Theme.Surface2, 36f);
            UIKit.TopRow(about.rectTransform, 910f, 200f, 56f, 56f);
            var aboutIcon = UIKit.IconImage(about.transform, "info", Theme.Primary, 44f);
            UIKit.Place(aboutIcon.rectTransform, new Vector2(0f, 1f), new Vector2(34f, -34f), new Vector2(44f, 44f));
            var aboutText = UIKit.Label(about.transform,
                "<b>Dimension Gateway</b>  v" + Application.version + "\nAR + VR portal experience. Worlds stream from the cloud and are cached on your phone. Door stays open on the floor so you can always walk back to your room.",
                23, FontWeight.Regular, Theme.TextMuted, TextAnchor.UpperLeft);
            UIKit.Stretch(aboutText.rectTransform, 100f, 26f, 30f, 20f);

            settingsSheet.gameObject.SetActive(false);
            cg.alpha = 0f;
        }

        private static readonly Vector2 SheetRest = new Vector2(0f, -60f);

        private void OpenSettings()
        {
            RefreshSettings();
            settingsSheet.gameObject.SetActive(true);
            settingsSheet.SetAsLastSibling();
            var cg = UIKit.Group(settingsSheet.gameObject);
            cg.alpha = 0f;
            UIAnim.Fade(cg, 1f, 0.25f);
            var sheet = (RectTransform)settingsSheet.Find("Sheet");
            if (sheet != null) UIAnim.Move(sheet, SheetRest + new Vector2(0f, -1420f), SheetRest, 0.42f);
        }

        private void CloseSettings()
        {
            var cg = UIKit.Group(settingsSheet.gameObject);
            var sheet = (RectTransform)settingsSheet.Find("Sheet");
            if (sheet != null) UIAnim.Move(sheet, SheetRest, SheetRest + new Vector2(0f, -1420f), 0.3f);
            UIAnim.Fade(cg, 0f, 0.3f, 0f, () => settingsSheet.gameObject.SetActive(false));
        }

        private void SetTrackingPreference(int idx)
        {
            if (ARModeManager.Instance != null)
            {
                ARModeManager.Instance.SetTrackingPreference((TrackingPreference)idx);
            }
            PlayerPrefs.SetInt(PrefTracking, idx);
            PlayerPrefs.Save();
            RefreshSettings();
            RefreshModeTexts();
        }

        private void ToggleSound()
        {
            var am = AmbientAudioManager.Ensure();
            am.SetSoundOn(!am.SoundOn);
            RefreshSettings();
        }

        private void RefreshSettings()
        {
            int pref = ARModeManager.Instance != null ? (int)ARModeManager.Instance.UserPreference : PlayerPrefs.GetInt(PrefTracking, 0);
            for (int i = 0; i < 3; i++)
            {
                if (segmentBgs[i] == null) continue;
                bool on = i == pref;
                segmentBgs[i].color = on ? Theme.Primary : Color.clear;
                segmentTexts[i].color = on ? Theme.Bg0 : Theme.TextMuted;
            }
            bool sound = AmbientAudioManager.Instance == null || AmbientAudioManager.Instance.SoundOn;
            if (soundTrack != null)
            {
                soundTrack.color = sound ? Theme.Success : Theme.Surface2;
                soundKnob.anchoredPosition = new Vector2(sound ? 100f : 40f, 0f);
            }
            if (keysTrack != null)
            {
                keysTrack.color = RequireKey ? Theme.Success : Theme.Surface2;
                keysKnob.anchoredPosition = new Vector2(RequireKey ? 100f : 40f, 0f);
            }
            if (settingsSheet != null)
            {
                var info = settingsSheet.Find("Sheet/CloudInfo");
                if (info != null)
                {
                    info.GetComponent<Text>().text = (cloudOnline ? "<color=#3DDC97>•</color> Cloud server online" : "<color=#FFC24B>•</color> Cloud server offline - built-in worlds")
                        + "\nWorld server: 207.180.237.3";
                }
            }
        }

        // ================================================================== TOASTS

        private void BuildToasts()
        {
            toastRoot = UIKit.Rect(root, "Toasts");
            UIKit.Stretch(toastRoot);
            toastRoot.gameObject.AddComponent<UISafeArea>();
        }

        public void ShowToast(string message, Color accent)
        {
            if (toastRoot == null) return;
            toastRoot.SetAsLastSibling();
            if (toastRoutine != null) StopCoroutine(toastRoutine);
            for (int i = toastRoot.childCount - 1; i >= 0; i--) Destroy(toastRoot.GetChild(i).gameObject);
            toastRoutine = StartCoroutine(ToastRoutine(message, accent));
        }

        private IEnumerator ToastRoutine(string message, Color accent)
        {
            var box = UIKit.Box(toastRoot, "Toast", Theme.Surface2.WithAlpha(0.96f), 36f);
            box.rectTransform.anchorMin = box.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            box.rectTransform.pivot = new Vector2(0.5f, 1f);
            var h = box.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(30, 36, 22, 22);
            h.spacing = 18f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = false; h.childForceExpandHeight = false;
            var fit = box.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var dot = UIKit.Box(box.transform, "Dot", accent);
            dot.sprite = UIKit.Circle;
            var le = dot.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 18f; le.preferredHeight = 18f;
            var t = UIKit.Label(box.transform, message, 26, FontWeight.Medium, Theme.Text);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var cg = UIKit.Group(box.gameObject);
            cg.alpha = 0f;
            cg.blocksRaycasts = false;

            UIAnim.Move(box.rectTransform, new Vector2(0f, 40f), new Vector2(0f, -150f), 0.45f);
            UIAnim.Fade(cg, 1f, 0.3f);
            yield return new WaitForSecondsRealtime(3.2f);
            bool done = false;
            UIAnim.Fade(cg, 0f, 0.4f, 0f, () => done = true);
            while (!done) yield return null;
            if (box != null) Destroy(box.gameObject);
            toastRoutine = null;
        }
    }
}
