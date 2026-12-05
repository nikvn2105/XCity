using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static Transform CreateDistrictList(Transform parent, out ScrollRect scroll)
        {
            var list = BuildRect(parent, "DistrictList", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            list.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            list.gameObject.AddComponent<Image>().color = UiTheme.Inset;
            list.gameObject.AddComponent<RectMask2D>();
            scroll = list.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = list;
            var content = BuildRect(list, "DistrictRows", new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1f);
            scroll.content = content;
            var rows = content.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.spacing = 3f;
            rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            return content;
        }

        private static Button DistrictButton(Transform parent, string value, UnityEngine.Events.UnityAction onClick)
        {
            var button = BuildButton(parent, "DistrictControl", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiTheme.Round(button.image, outline: false);
            var element = button.gameObject.AddComponent<LayoutElement>();
            element.minHeight = element.minWidth = UiTheme.MinTouch;
            element.flexibleWidth = 1f;
            BuildLabel(button.transform, value, UiTheme.TinySize, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            button.onClick.AddListener(onClick);
            return button;
        }
    }
}
