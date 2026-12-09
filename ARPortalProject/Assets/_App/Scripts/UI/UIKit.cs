using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARPortal
{
    public enum FontWeight { Regular, Medium, Bold }

    /// <summary>Design tokens of the app (dark "space" theme).</summary>
    public static class Theme
    {
        public static readonly Color Bg0 = Hex(0x060912);
        public static readonly Color Bg1 = Hex(0x0C1328);
        public static readonly Color Surface = Hex(0x121A30);
        public static readonly Color Surface2 = Hex(0x1A2440);
        public static readonly Color Stroke = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color Text = Hex(0xF3F6FF);
        public static readonly Color TextMuted = Hex(0x9AA6C6);
        public static readonly Color TextDim = Hex(0x66728F);
        public static readonly Color Primary = Hex(0x39C8FF);
        public static readonly Color Primary2 = Hex(0x7B5CFF);
        public static readonly Color Success = Hex(0x3DDC97);
        public static readonly Color Warning = Hex(0xFFC24B);
        public static readonly Color Danger = Hex(0xFF5D73);
        public static readonly Color Glass = new Color(0.04f, 0.06f, 0.12f, 0.72f);

        public static Color Hex(int rgb, float a = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);
        }

        public static Color WithAlpha(this Color c, float a)
        {
            c.a = a;
            return c;
        }
    }

    /// <summary>Procedural sprites, fonts, icons and small widget builders for the runtime-built UI.</summary>
    public static class UIKit
    {
        private static Font regular, medium, bold;
        private static Sprite roundedSprite, shadowSprite, circleSprite, ringSprite, glowSprite, logoSprite;
        private static readonly Dictionary<string, Texture2D> gradients = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();

        private const int RoundTex = 128;      // texture size of the rounded-rect sprite
        private const float RoundRadiusPx = 64f;

        // ------------------------------------------------------------------ fonts
        public static Font GetFont(FontWeight w)
        {
            if (regular == null)
            {
                Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                regular = Resources.Load<Font>("Fonts/Poppins-Regular") ?? fallback;
                medium = Resources.Load<Font>("Fonts/Poppins-Medium") ?? regular;
                bold = Resources.Load<Font>("Fonts/Poppins-Bold") ?? medium;
            }
            switch (w)
            {
                case FontWeight.Bold: return bold;
                case FontWeight.Medium: return medium;
                default: return regular;
            }
        }

        // ------------------------------------------------------------------ sprites
        public static Sprite Rounded
        {
            get
            {
                if (roundedSprite == null)
                {
                    var tex = MakeSdfTexture(RoundTex, (x, y) => RoundedBoxSdf(x, y, RoundTex * 0.5f - 0.5f, RoundTex * 0.5f - 0.5f, RoundRadiusPx - 0.5f), 1.0f);
                    roundedSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, RoundTex, RoundTex), new Vector2(0.5f, 0.5f), 100f, 0,
                        SpriteMeshType.FullRect, new Vector4(RoundRadiusPx, RoundRadiusPx, RoundRadiusPx, RoundRadiusPx));
                    roundedSprite.name = "RoundedRect";
                }
                return roundedSprite;
            }
        }

        public static Sprite Shadow
        {
            get
            {
                if (shadowSprite == null)
                {
                    const int s = 128;
                    var tex = MakeSdfTexture(s, (x, y) => RoundedBoxSdf(x, y, 32f, 32f, 24f), 0f, 26f);
                    shadowSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0,
                        SpriteMeshType.FullRect, new Vector4(60, 60, 60, 60));
                }
                return shadowSprite;
            }
        }

        public static Sprite Circle
        {
            get
            {
                if (circleSprite == null)
                {
                    const int s = 128;
                    var tex = MakeSdfTexture(s, (x, y) => Mathf.Sqrt(x * x + y * y) - (s * 0.5f - 1f), 1.0f);
                    circleSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
                }
                return circleSprite;
            }
        }

        /// <summary>Soft radial glow used for background ambience blobs.</summary>
        public static Sprite Glow
        {
            get
            {
                if (glowSprite == null)
                {
                    const int s = 128;
                    var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                    tex.wrapMode = TextureWrapMode.Clamp;
                    var px = new Color32[s * s];
                    for (int y = 0; y < s; y++)
                        for (int x = 0; x < s; x++)
                        {
                            float dx = (x + 0.5f) / s * 2f - 1f, dy = (y + 0.5f) / s * 2f - 1f;
                            float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                            float a = Mathf.Pow(1f - d, 2.2f);
                            px[y * s + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                        }
                    tex.SetPixels32(px);
                    tex.Apply(false, true);
                    glowSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
                }
                return glowSprite;
            }
        }

        /// <summary>Comet-tail ring used by spinners.</summary>
        public static Sprite Ring
        {
            get
            {
                if (ringSprite == null)
                {
                    const int s = 256;
                    var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                    tex.wrapMode = TextureWrapMode.Clamp;
                    var px = new Color32[s * s];
                    float rOut = s * 0.5f - 2f, thick = s * 0.07f;
                    for (int y = 0; y < s; y++)
                        for (int x = 0; x < s; x++)
                        {
                            float dx = x + 0.5f - s * 0.5f, dy = y + 0.5f - s * 0.5f;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);
                            float edge = Mathf.Clamp01(Mathf.Min(rOut - r, r - (rOut - thick)) + 0.5f);
                            float ang = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 1f) % 1f;
                            float tail = Mathf.Pow(ang, 1.6f);
                            px[y * s + x] = new Color32(255, 255, 255, (byte)(edge * tail * 255f));
                        }
                    tex.SetPixels32(px);
                    tex.Apply(false, true);
                    ringSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
                }
                return ringSprite;
            }
        }

        /// <summary>App logo: glowing gradient portal ring.</summary>
        public static Sprite Logo
        {
            get
            {
                if (logoSprite == null)
                {
                    const int s = 256;
                    var tex = new Texture2D(s, s, TextureFormat.RGBA32, true);
                    tex.wrapMode = TextureWrapMode.Clamp;
                    var px = new Color32[s * s];
                    for (int y = 0; y < s; y++)
                        for (int x = 0; x < s; x++)
                        {
                            float dx = x + 0.5f - s * 0.5f, dy = y + 0.5f - s * 0.5f;
                            float r = Mathf.Sqrt(dx * dx + dy * dy) / (s * 0.5f);
                            float ang = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 1f) % 1f;
                            Color c = Color.Lerp(Theme.Primary, Theme.Primary2, 0.5f + 0.5f * Mathf.Sin(ang * Mathf.PI * 2f));
                            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.78f) / 0.11f);
                            ring = ring * ring * (3f - 2f * ring);
                            float glow = Mathf.Clamp01(1f - Mathf.Abs(r - 0.78f) / 0.35f) * 0.35f;
                            float inner = Mathf.Clamp01((0.62f - r) / 0.62f);
                            Color fill = Color.Lerp(new Color(0.05f, 0.08f, 0.18f), Color.Lerp(Theme.Primary, Theme.Primary2, 0.3f), inner * inner * 0.55f);
                            float a = Mathf.Max(ring, Mathf.Max(glow, r < 0.69f ? 1f : 0f));
                            Color outC = r < 0.69f ? Color.Lerp(fill, c, ring) : c;
                            outC.a = Mathf.Clamp01(a) * Mathf.Clamp01((1f - r) * 12f);
                            px[y * s + x] = outC;
                        }
                    tex.SetPixels32(px);
                    tex.Apply(true, true);
                    logoSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
                }
                return logoSprite;
            }
        }

        private static float RoundedBoxSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(px) - hx + r;
            float qy = Mathf.Abs(py) - hy + r;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        /// <summary>Builds an alpha texture from a signed distance function (centered coordinates).</summary>
        private static Texture2D MakeSdfTexture(int size, Func<float, float, float> sdf, float aa, float blur = 0f)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float cx = x + 0.5f - size * 0.5f;
                    float cy = y + 0.5f - size * 0.5f;
                    float d = sdf(cx, cy);
                    float a;
                    if (blur > 0f)
                    {
                        float k = Mathf.Clamp01(1f - (d + blur * 0.2f) / blur);
                        a = k * k * (3f - 2f * k);
                    }
                    else
                    {
                        a = Mathf.Clamp01(0.5f - d / Mathf.Max(aa, 0.001f));
                    }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        public static Texture2D Gradient(Color a, Color b, bool horizontal = false)
        {
            string key = (horizontal ? "h" : "v") + ColorUtility.ToHtmlStringRGBA(a) + ColorUtility.ToHtmlStringRGBA(b);
            if (gradients.TryGetValue(key, out var t) && t != null) return t;
            const int n = 128;
            t = new Texture2D(horizontal ? n : 2, horizontal ? 2 : n, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < n; i++)
            {
                float k = i / (n - 1f);
                k = k * k * (3f - 2f * k);
                Color c = Color.Lerp(b, a, k); // a = top/right, b = bottom/left
                if (horizontal) { t.SetPixel(i, 0, c); t.SetPixel(i, 1, c); }
                else { t.SetPixel(0, i, c); t.SetPixel(1, i, c); }
            }
            t.Apply(false, true);
            gradients[key] = t;
            return t;
        }

        public static Texture2D Icon(string iconName)
        {
            if (icons.TryGetValue(iconName, out var t) && t != null) return t;
            t = Resources.Load<Texture2D>("Icons/" + iconName);
            icons[iconName] = t;
            return t;
        }

        // ------------------------------------------------------------------ builders
        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = parent != null ? parent.gameObject.layer : 5;
            return (RectTransform)go.transform;
        }

        public static RectTransform Stretch(RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Anchor to a side/corner with a fixed size. anchor = (0..1, 0..1) is used for min, max and pivot.</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Stretch horizontally, fixed height, pinned to top (y measured down from top).</summary>
        public static RectTransform TopRow(RectTransform rt, float y, float height, float left = 0, float right = 0)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -y - height);
            rt.offsetMax = new Vector2(-right, -y);
            return rt;
        }

        /// <summary>Stretch horizontally, fixed height, pinned to bottom.</summary>
        public static RectTransform BottomRow(RectTransform rt, float y, float height, float left = 0, float right = 0)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(left, y);
            rt.offsetMax = new Vector2(-right, y + height);
            return rt;
        }

        public static Image Box(Transform parent, string name, Color color, float radius = 0f)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            if (radius > 0f) SetRadius(img, radius);
            return img;
        }

        public static void SetRadius(Image img, float radius)
        {
            img.sprite = Rounded;
            img.type = Image.Type.Sliced;
            img.fillCenter = true;
            img.pixelsPerUnitMultiplier = Mathf.Max(0.01f, RoundRadiusPx / Mathf.Max(1f, radius));
        }

        public static Image ShadowFor(RectTransform target, float spread = 26f, float alpha = 0.45f, float yOffset = -10f)
        {
            var img = Box(target.parent, target.name + "_Shadow", new Color(0f, 0f, 0f, alpha));
            img.sprite = Shadow;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            var rt = img.rectTransform;
            rt.anchorMin = target.anchorMin;
            rt.anchorMax = target.anchorMax;
            rt.pivot = target.pivot;
            rt.anchoredPosition = target.anchoredPosition + new Vector2(0f, yOffset);
            rt.sizeDelta = target.sizeDelta + new Vector2(spread * 2f, spread * 2f);
            rt.SetSiblingIndex(target.GetSiblingIndex());
            return img;
        }

        public static Text Label(Transform parent, string content, int size, FontWeight weight, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, string name = "Label")
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = GetFont(weight);
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.text = content;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 0.92f;
            t.raycastTarget = false;
            return t;
        }

        public static RawImage IconImage(Transform parent, string icon, Color color, float size, string name = "Icon")
        {
            var rt = Rect(parent, name);
            var ri = rt.gameObject.AddComponent<RawImage>();
            ri.texture = Icon(icon);
            ri.color = color;
            ri.raycastTarget = false;
            rt.sizeDelta = new Vector2(size, size);
            return ri;
        }

        public static RawImage GradientImage(Transform parent, string name, Color top, Color bottom, bool horizontal = false)
        {
            var rt = Rect(parent, name);
            var ri = rt.gameObject.AddComponent<RawImage>();
            ri.texture = Gradient(top, bottom, horizontal);
            ri.raycastTarget = false;
            return ri;
        }

        /// <summary>Makes any graphic a pressable button with scale feedback + click sound.</summary>
        public static Button MakeButton(Graphic target, Action onClick)
        {
            target.raycastTarget = true;
            var btn = target.gameObject.GetComponent<Button>();
            if (btn == null) btn = target.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            btn.targetGraphic = target;
            if (target.gameObject.GetComponent<UIPress>() == null) target.gameObject.AddComponent<UIPress>();
            if (onClick != null)
            {
                btn.onClick.AddListener(() =>
                {
                    if (AmbientAudioManager.Instance != null) AmbientAudioManager.Instance.PlayClick();
                    onClick();
                });
            }
            return btn;
        }

        /// <summary>Rounded pill button with optional icon and label (centered).</summary>
        public static Button Pill(Transform parent, string name, string label, string icon, Color bg, Color fg, int fontSize, float radius, Action onClick, out Text labelText)
        {
            var img = Box(parent, name, bg, radius);
            var row = Rect(img.transform, "Row");
            Stretch(row);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter;
            h.spacing = 16f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.padding = new RectOffset(28, 28, 0, 0);
            if (!string.IsNullOrEmpty(icon))
            {
                var ic = IconImage(row, icon, fg, fontSize * 1.25f);
                var le = ic.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = fontSize * 1.25f;
                le.preferredHeight = fontSize * 1.25f;
            }
            labelText = null;
            if (!string.IsNullOrEmpty(label))
            {
                labelText = Label(row, label, fontSize, FontWeight.Bold, fg, TextAnchor.MiddleCenter);
                labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            MakeButton(img, onClick);
            return img.GetComponent<Button>();
        }

        /// <summary>Round icon button (glass).</summary>
        public static Button RoundIcon(Transform parent, string name, string icon, float size, Color bg, Color fg, Action onClick)
        {
            var img = Box(parent, name, bg);
            img.sprite = Circle;
            img.type = Image.Type.Simple;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            var ic = IconImage(img.transform, icon, fg, size * 0.46f);
            ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            ic.rectTransform.anchoredPosition = Vector2.zero;
            return MakeButton(img, onClick);
        }

        public static CanvasGroup Group(GameObject go)
        {
            var cg = go.GetComponent<CanvasGroup>();
            if (cg == null) cg = go.AddComponent<CanvasGroup>();
            return cg;
        }
    }

}
