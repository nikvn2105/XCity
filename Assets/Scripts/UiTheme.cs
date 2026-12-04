using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    // One dark, translucent look for every HUD element. New UI uses these names, never raw colors.
    public static class UiTheme
    {
        // Surfaces: translucent so the city stays visible behind the HUD.
        public static readonly Color Panel = new Color32(25, 34, 46, 210);
        public static readonly Color PanelSolid = new Color32(22, 29, 40, 235);
        public static readonly Color Inset = new Color32(17, 27, 40, 255);
        internal static readonly Color HudInset = new Color32(34, 45, 57, 255);
        internal static readonly Color MenuScrim = new Color32(11, 17, 27, 14);
        internal static readonly Color IntroBackdrop = new Color32(13, 21, 32, 255);
        internal static readonly Color HudAccentText = new Color32(156, 201, 220, 255);
        internal static readonly Color AlertText = new Color32(255, 174, 151, 255);
        internal const float HudPanelRadius = 14f;
        internal const float MenuItemRadius = 6f;
        internal const float HudButtonRadius = 8f;

        // Controls.
        public static readonly Color Button = new Color(1f, 1f, 1f, 0.07f);
        public static readonly Color ButtonLocked = new Color(0.13f, 0.15f, 0.19f, 0.65f);
        public static readonly Color Active = new Color32(36, 82, 106, 255);
        public static readonly Color Danger = new Color(0.58f, 0.24f, 0.24f, 1f);

        // Text.
        public static readonly Color Text = new Color32(237, 243, 246, 255);
        public static readonly Color TextMuted = new Color(0.62f, 0.66f, 0.72f, 0.75f);
        public static readonly Color TextSoft = new Color(0.82f, 0.86f, 0.92f);
        public static readonly Color Warning = new Color(1f, 0.82f, 0.25f);

        // Zone demand colors (R, C, I).
        public static readonly Color Residential = new Color(0.29f, 0.83f, 0.46f);
        public static readonly Color Commercial = new Color(0.27f, 0.64f, 0.96f);
        public static readonly Color Industrial = new Color(0.94f, 0.68f, 0.20f);

        // Build bar category accents.
        public static readonly Color RoadGray = new Color(0.66f, 0.72f, 0.80f);
        internal static readonly Color EducationNone = new Color32(236, 138, 48, 255);
        internal static readonly Color EducationSecondary = new Color32(72, 208, 122, 255);
        internal static readonly Color EducationUniversity = new Color32(151, 119, 242, 255);
        public static readonly Color Education = new Color(0.66f, 0.55f, 0.96f);
        public static readonly Color Services = new Color(0.95f, 0.48f, 0.48f);
        public static readonly Color Utilities = new Color(0.96f, 0.84f, 0.28f);
        public static readonly Color MapTeal = new Color(0.24f, 0.81f, 0.81f);
        public static readonly Color Demolish = new Color(1f, 0.54f, 0.36f);

        // Type scale.
        public const int TitleSize = 22;
        public const int BodySize = 20;
        public const int SmallSize = 15;
        public const int TinySize = 13;

        public const int SpaceSmall = 4;
        public const int SpaceMedium = 8;
        public const int SpaceLarge = 16;
        public const float ButtonRadius = HudButtonRadius;
        public const float PanelRadius = HudPanelRadius;
        public const float BuildingCardWidth = 176f;

        // Apple's minimum comfortable touch target, in canvas units.
        public const float MinTouch = 44f;

        public static readonly Color Outline = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color Divider = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color Positive = new Color(0.37f, 0.88f, 0.60f);
        public static readonly Color Gold = new Color(0.96f, 0.77f, 0.32f);
        public static readonly Color Sky = new Color(0.50f, 0.85f, 1f);
        public static readonly Color ModalScrim = new Color(0f, 0f, 0f, 0.55f);

        public static Color Valid => Positive;
        public static Color Error => Danger;
        public static Color Selected => Active;
        public static Color Locked => ButtonLocked;
        internal static Color HudSurface => Panel;
        internal static Color HudAccent => Selected;

        private static Font _font;
        public static Font Font => _font != null ? _font : _font = Resources.Load<Font>("NotoSans-Regular");

        // Material Icons subset (Assets/Resources/XCityIcons.ttf); glyphs are listed in UiIcon.
        private static Font _iconFont;
        public static Font IconFont => _iconFont != null ? _iconFont : _iconFont = Resources.Load<Font>("XCityIcons");

        // Rounded corners: one baked 9-slice sprite, scaled per use with pixelsPerUnitMultiplier.
        private const int SpriteSize = 64;
        private const float BakedRadius = 16f;
        private static Sprite _fill;
        private static Sprite _ring;
        private static Sprite _glass;
        private static Sprite _circleFill;
        private static Sprite _circleRing;

        private static Sprite Fill => _fill != null ? _fill : _fill = BakeRounded(false);
        private static Sprite Ring => _ring != null ? _ring : _ring = BakeRounded(true);
        private static Sprite CircleFill => _circleFill != null ? _circleFill : _circleFill = BakeCircle(false);
        private static Sprite CircleRing => _circleRing != null ? _circleRing : _circleRing = BakeCircle(true);

        // Gives an Image rounded corners and, optionally, a thin light outline. Colors set later still apply.
        public static void Round(Image image, float radius = 14f, bool outline = true)
        {
            image.sprite = Fill;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = BakedRadius / Mathf.Max(1f, radius);
            if (outline) AddOutline(image, Ring, Image.Type.Sliced, image.pixelsPerUnitMultiplier, Color.white);
        }

        // Gives an Image an anti-aliased circular silhouette and, optionally, a thin light ring outline.
        public static void Circle(Image image, bool outline = true)
        {
            image.sprite = CircleFill;
            image.type = Image.Type.Simple;
            if (outline) AddOutline(image, CircleRing, Image.Type.Simple, 1f, Outline);
        }

        // A floating panel: rounded, outlined, with a soft drop shadow under it.
        public static void Float(Image image, float radius = 14f)
        {
            Glass(image, radius);
            AddShadow(image);
        }

        internal static void Glass(Image image, float radius = HudPanelRadius)
        {
            Round(image, radius);
            image.sprite = _glass != null ? _glass : _glass = BakeRounded(false, glass: true);
        }

        // A floating circular control: circular pad, thin outline, and soft drop shadow.
        public static void FloatCircle(Image image)
        {
            Circle(image);
            AddShadow(image);
        }

        private static void AddOutline(Image image, Sprite ringSprite, Image.Type type, float ppu, Color color)
        {
            var ring = new GameObject("Outline", typeof(RectTransform));
            var rect = (RectTransform)ring.transform;
            rect.SetParent(image.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            ring.AddComponent<LayoutElement>().ignoreLayout = true;
            var ringImage = ring.AddComponent<Image>();
            ringImage.sprite = ringSprite;
            ringImage.type = type;
            ringImage.pixelsPerUnitMultiplier = ppu;
            ringImage.color = color;
            ringImage.raycastTarget = false;
        }

        private static void AddShadow(Image image)
        {
            var shadow = image.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.30f);
            shadow.effectDistance = new Vector2(0f, -3f);
        }

        private static Sprite BakeRounded(bool ringOnly, bool glass = false)
        {
            var texture = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[SpriteSize * SpriteSize];
            float half = SpriteSize * 0.5f;
            for (int y = 0; y < SpriteSize; y++)
            for (int x = 0; x < SpriteSize; x++)
            {
                // Signed distance to a rounded square filling the texture.
                float qx = Mathf.Abs(x + 0.5f - half) - (half - BakedRadius);
                float qy = Mathf.Abs(y + 0.5f - half) - (half - BakedRadius);
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - BakedRadius;
                float cover = Mathf.Clamp01(0.5f - d);
                float height = y / (float)(SpriteSize - 1);
                if (ringOnly)
                {
                    cover -= Mathf.Clamp01(0.5f - (d + 1.2f));
                    cover *= Mathf.Lerp(.07f, .24f, height * height);
                }
                byte value = glass ? (byte)Mathf.RoundToInt(Mathf.Lerp(238f, 255f, height)) : (byte)255;
                pixels[y * SpriteSize + x] = new Color32(value, value, value, (byte)(Mathf.Clamp01(cover) * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            float border = BakedRadius + 4f;
            return Sprite.Create(texture, new Rect(0, 0, SpriteSize, SpriteSize), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        private static Sprite BakeCircle(bool ringOnly)
        {
            var texture = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[SpriteSize * SpriteSize];
            float half = SpriteSize * 0.5f;
            float radius = half - 1.5f;
            for (int y = 0; y < SpriteSize; y++)
            for (int x = 0; x < SpriteSize; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                float cover = Mathf.Clamp01(0.5f - d);
                if (ringOnly) cover -= Mathf.Clamp01(0.5f - (d + 1.3f));
                pixels[y * SpriteSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(cover) * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, SpriteSize, SpriteSize), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
