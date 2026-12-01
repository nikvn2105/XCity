using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static Button CreateUiPrimaryButton(Transform parent, string text, UnityAction pressed) =>
            CreateUiButton(parent, "Primary", text, pressed, UiTheme.Selected);

        private static Button CreateUiSecondaryButton(Transform parent, string text, UnityAction pressed) =>
            CreateUiButton(parent, "Secondary", text, pressed, UiTheme.Button);

        private static Button CreateUiIconButton(Transform parent, string icon, string text, UnityAction pressed) =>
            CreateUiButton(parent, "IconAction", text, pressed, UiTheme.Button, icon);

        private static Text UiButtonCaption(Button button)
        {
            var content = button.transform.Find("IconAndLabel");
            return content != null ? content.GetChild(1).GetComponent<Text>() : button.GetComponentInChildren<Text>();
        }

        private static Button CreateUiButton(Transform parent, string name, string text, UnityAction pressed,
            Color background, string icon = null)
        {
            var button = BuildButton(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiTheme.Round(button.image, UiTheme.ButtonRadius, outline: false);
            var layout = button.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = layout.minHeight = UiTheme.MinTouch;
            layout.flexibleWidth = 1f;

            if (string.IsNullOrEmpty(icon))
            {
                BuildLabel(button.transform, text, UiTheme.SmallSize, Vector2.zero, Vector2.one,
                    new Vector2(UiTheme.SpaceMedium, 0f), new Vector2(-UiTheme.SpaceMedium, 0f));
            }
            else
            {
                var content = BuildRect(button.transform, "IconAndLabel", Vector2.zero, Vector2.one,
                    new Vector2(UiTheme.SpaceMedium, 0f), new Vector2(-UiTheme.SpaceMedium, 0f));
                var row = content.gameObject.AddComponent<HorizontalLayoutGroup>();
                row.spacing = UiTheme.SpaceSmall;
                row.childAlignment = TextAnchor.MiddleCenter;
                row.childControlWidth = row.childControlHeight = true;
                row.childForceExpandWidth = false;
                var glyph = BuildLabel(content, icon, UiTheme.BodySize, Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero);
                glyph.font = UiTheme.IconFont;
                glyph.gameObject.AddComponent<LayoutElement>().preferredWidth = UiTheme.BodySize;
                BuildLabel(content, text, UiTheme.SmallSize, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            }
            StyleUiButton(button, background);
            button.onClick.AddListener(() =>
            {
                if (button.interactable) pressed?.Invoke();
            });
            return button;
        }

        private static void StyleUiButton(Button button, Color background)
        {
            button.image.color = Color.white;
            button.colors = new ColorBlock
            {
                normalColor = background,
                highlightedColor = Color.Lerp(background, UiTheme.Selected, .24f),
                pressedColor = Color.Lerp(background, UiTheme.Selected, .55f),
                selectedColor = background,
                disabledColor = UiTheme.Locked,
                colorMultiplier = 1f,
                fadeDuration = .08f
            };
            button.transition = Selectable.Transition.ColorTint;
        }

        private static Image CreateUiSelectionMark(Button button)
        {
            var mark = BuildDecoration(button.transform, "Selected", Vector2.zero, Vector2.right,
                new Vector2(UiTheme.SpaceLarge, 3f), new Vector2(-UiTheme.SpaceLarge, 5f), UiTheme.HudAccentText);
            mark.raycastTarget = false;
            mark.enabled = false;
            return mark;
        }

        private static Button CreateUiBuildingCard(Transform parent, Sprite artwork, string fallbackIcon, string title,
            int width, int depth, int price, string unlockCondition, UnityAction pressed)
        {
            var layout = new BuildingCardLayout(UiTheme.BuildingCardWidth, UiTheme.MinTouch, UiTheme.SpaceMedium);
            bool locked = !string.IsNullOrEmpty(unlockCondition);
            var card = BuildButton(parent, "BuildingCard", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -layout.Height), new Vector2(layout.Width, 0f));
            var size = card.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = layout.Width;
            size.minHeight = size.preferredHeight = layout.Height;
            UiTheme.Glass(card.image);
            StyleUiButton(card, UiTheme.Panel);
            card.interactable = !locked;
            card.onClick.AddListener(() =>
            {
                if (card.interactable) pressed?.Invoke();
            });

            var art = BuildRect(card.transform, "Artwork", new Vector2(0f, 1f), Vector2.one,
                new Vector2(layout.Inset, -layout.Inset - layout.ArtHeight), new Vector2(-layout.Inset, -layout.Inset));
            var picture = art.gameObject.AddComponent<Image>();
            picture.raycastTarget = false;
            picture.sprite = artwork;
            picture.preserveAspect = artwork != null;
            picture.color = artwork == null ? UiTheme.Inset : locked ? UiTheme.TextMuted : UiTheme.Text;
            if (artwork == null && !string.IsNullOrEmpty(fallbackIcon))
            {
                UiTheme.Round(picture, UiTheme.ButtonRadius, outline: false);
                var glyph = BuildLabel(art, fallbackIcon, 32, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                glyph.font = UiTheme.IconFont;
                glyph.color = locked ? UiTheme.TextMuted : UiTheme.Text;
            }

            AddCardLabel(title, UiTheme.BodySize, layout.TitleTop, layout.SizeTop).fontStyle = FontStyle.Bold;
            AddCardLabel(UiText.BuildingCardSize(width, depth), UiTheme.SmallSize, layout.SizeTop, layout.PriceTop)
                .color = UiTheme.TextSoft;
            AddCardLabel(UiText.Price(price, false), UiTheme.SmallSize, layout.PriceTop, layout.LockTop);
            if (locked)
                AddCardLabel(unlockCondition, UiTheme.TinySize, layout.LockTop, layout.Height - layout.Inset)
                    .color = UiTheme.Warning;
            return card;

            Text AddCardLabel(string value, int fontSize, float top, float bottom) =>
                BuildLabel(card.transform, value, fontSize, new Vector2(0f, 1f), Vector2.one,
                    new Vector2(layout.Inset, -bottom), new Vector2(-layout.Inset, -top), TextAnchor.MiddleLeft);
        }

        private static Slider CreateUiLabeledSlider(RectTransform row, string title, float minimum, float maximum,
            float value, UnityAction<float> changed, bool wholeNumbers = false)
        {
            const float labelWidth = .22f;
            BuildLabel(row, title, UiTheme.SmallSize, Vector2.zero, new Vector2(labelWidth, 1f),
                new Vector2(UiTheme.SpaceMedium, 0f), Vector2.zero);
            var track = BuildRect(row, "Slider", new Vector2(labelWidth, 0f), Vector2.one,
                new Vector2(6f, 0f), new Vector2(-12f, 0f));
            row.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;
            var slider = CreateSettingsSlider(track);
            slider.minValue = minimum;
            slider.maxValue = maximum;
            slider.wholeNumbers = wholeNumbers;
            slider.SetValueWithoutNotify(value);
            if (changed != null) slider.onValueChanged.AddListener(changed);
            return slider;
        }

        private static GameObject CreateUiConfirmation(RectTransform safeArea, string title, string message,
            string confirmText, UnityAction confirmed, UnityAction cancelled = null)
        {
            var backdrop = CreateUiModal(safeArea, new Vector2(.22f, .29f), new Vector2(.78f, .71f), out Transform panel);
            float inset = UiTheme.SpaceLarge;
            BuildLabel(panel, title, UiTheme.TitleSize, Vector2.up, Vector2.one,
                new Vector2(inset, -inset - UiTheme.MinTouch), new Vector2(-inset, -inset),
                TextAnchor.MiddleLeft).fontStyle = FontStyle.Bold;
            BuildLabel(panel, message, UiTheme.BodySize, Vector2.zero, Vector2.one,
                new Vector2(inset, UiTheme.MinTouch + 2f * inset),
                new Vector2(-inset, -2f * inset - UiTheme.MinTouch), TextAnchor.UpperLeft);
            CreateUiActionButtons(panel, inset, confirmText, () =>
            {
                backdrop.SetActive(false);
                confirmed?.Invoke();
            }, () =>
            {
                backdrop.SetActive(false);
                cancelled?.Invoke();
            });
            return backdrop;
        }

        private static GameObject CreateUiModal(Transform parent, Vector2 min, Vector2 max, out Transform dialog)
        {
            var backdrop = CreatePanel(parent, "Confirmation", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.ModalScrim);
            var panel = CreatePanel(backdrop.transform, "Dialog", min, max, Vector2.zero, Vector2.zero, UiTheme.PanelSolid);
            UiTheme.Glass(panel.GetComponent<Image>());
            dialog = panel.transform;
            return backdrop;
        }

        private bool IsTransitRouteEditor => _activeTool is BuildTool.BusRoute or BuildTool.MetroRoute or
            BuildTool.FerryRoute or BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute;

        private GameObject CreateUiRoutePanel(string name, string title, float height, UnityAction closed,
            BuildTool mode, out Text heading, out Text details)
        {
            const float tabHeight = UiTheme.MinTouch + UiTheme.SpaceMedium;
            const float top = HudSecondaryTop + UiTheme.MinTouch + UiTheme.SpaceMedium;
            var panel = CreatePanel(_safeAreaRoot, name, Vector2.one, Vector2.one,
                new Vector2(-336f, -top - height - tabHeight), new Vector2(-14f, -top), UiTheme.Panel);
            UiTheme.Glass(panel.GetComponent<Image>());
            var root = panel.transform;
            float inset = UiTheme.SpaceMedium;
            heading = BuildLabel(root, title, UiTheme.TitleSize, Vector2.up, Vector2.one,
                new Vector2(2f * inset, -inset - UiTheme.MinTouch), new Vector2(-2f * inset - UiTheme.MinTouch, -inset),
                TextAnchor.MiddleLeft);
            heading.fontStyle = FontStyle.Bold;
            details = BuildLabel(root, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                new Vector2(2f * inset, 2f * UiTheme.MinTouch + 3f * inset), new Vector2(-2f * inset, -UiTheme.MinTouch - 2f * inset - tabHeight),
                TextAnchor.UpperLeft);
            details.color = UiTheme.TextSoft;
            var tabs = BuildRect(root, "TransitModes", Vector2.up, Vector2.one,
                new Vector2(inset, -2f * UiTheme.MinTouch - 2f * inset),
                new Vector2(-inset, -UiTheme.MinTouch - 2f * inset));
            var layout = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = UiTheme.SpaceSmall;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            AddTab(BuildTool.BusRoute, UiText.TransitModeBus);
            var metroTab = AddTab(BuildTool.MetroRoute, UiText.TransitModeMetro);
            var railTab = AddTab(BuildTool.RailPassengerRoute, UiText.TransitModeRail);
            if (mode == BuildTool.MetroRoute) _metroToRail = railTab;
            if (mode == BuildTool.RailPassengerRoute) _railToMetro = metroTab;
            AddTab(BuildTool.FerryRoute, UiText.TransitModeFerry);

            Button AddTab(BuildTool tool, string label)
            {
                bool selected = tool == mode;
                return selected
                    ? CreateUiPrimaryButton(tabs, label, null)
                    : CreateUiSecondaryButton(tabs, label, () =>
                    {
                        if (!IsTransitRouteEditor && _overlays.Mode == CityOverlayMode.PublicTransit &&
                            tool is BuildTool.MetroRoute or BuildTool.RailPassengerRoute)
                            ShowRailOverview(tool == BuildTool.RailPassengerRoute);
                        else SelectTool(tool);
                    });
            }
            Button close = CreateIconButton(root, UiIcon.Close, "Close", UiTheme.BodySize);
            Place((RectTransform)close.transform, Vector2.one, Vector2.one,
                new Vector2(-inset - UiTheme.MinTouch, -inset - UiTheme.MinTouch), new Vector2(-inset, -inset));
            close.onClick.AddListener(closed);
            panel.SetActive(false);
            return panel;
        }

        private static Button AddUiRouteButton(Transform root, string text, float left, float right, bool draft,
            UnityAction pressed, bool primary = false)
        {
            float bottom = draft ? UiTheme.SpaceMedium : UiTheme.MinTouch + 2f * UiTheme.SpaceMedium;
            var button = primary ? CreateUiPrimaryButton(root, text, pressed) : CreateUiSecondaryButton(root, text, pressed);
            Place((RectTransform)button.transform, Vector2.zero, Vector2.zero,
                new Vector2(left, bottom), new Vector2(right, bottom + UiTheme.MinTouch));
            return button;
        }

        private static (GameObject Root, Button Confirm) CreateUiActionArea(RectTransform safeArea,
            string confirmText, UnityAction confirmed,
            UnityAction cancelled, string editText = null, string editIcon = null, UnityAction edited = null)
        {
            var panel = CreatePanel(safeArea, "ActionArea", new Vector2(.15f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, BuildBarTop + UiTheme.SpaceMedium),
                new Vector2(-BuildPanelRightInset, BuildBarTop + UiTheme.MinTouch + 3f * UiTheme.SpaceMedium),
                UiTheme.PanelSolid);
            UiTheme.Glass(panel.GetComponent<Image>());
            var confirm = CreateUiActionButtons(panel.transform, UiTheme.SpaceMedium, confirmText, confirmed,
                cancelled, editText, editIcon, edited);
            confirm.interactable = false;
            return (panel, confirm);
        }

        private static Button CreateUiActionButtons(Transform parent, float inset, string confirmText, UnityAction confirmed,
            UnityAction cancelled, string editText = null, string editIcon = null, UnityAction edited = null)
        {
            var row = BuildRect(parent, "Actions", Vector2.zero, Vector2.right,
                new Vector2(inset, inset), new Vector2(-inset, inset + UiTheme.MinTouch));
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = UiTheme.SpaceMedium;
            layout.childAlignment = TextAnchor.LowerRight;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            CreateUiSecondaryButton(row, UiText.Cancel, cancelled);
            if (edited != null) CreateUiIconButton(row, editIcon, editText, edited);
            return CreateUiPrimaryButton(row, confirmText, confirmed);
        }
    }
}
