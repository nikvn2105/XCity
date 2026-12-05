using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // A screen over the whole game: a dim scrim across the screen (XCityUiRoot.Top) that closes it when tapped, and a
    // glass panel centred in the safe area (TopSafe). A closed screen leaves the tree, so it costs nothing and takes
    // no taps.
    internal sealed class ModalScreen
    {
        private readonly XCityUiRoot _ui;
        private readonly VisualElement _scrim, _frame;

        internal ModalScreen(XCityUiRoot ui, string panelClass, Action close)
        {
            _ui = ui;
            _scrim = XUi.Styled(new VisualElement(), "x-scrim");
            _scrim.RegisterCallback<ClickEvent>(_ => close());
            _frame = XUi.Styled(new VisualElement { pickingMode = PickingMode.Ignore }, "x-modal");
            Panel = XUi.Panel();
            Panel.AddToClassList("x-sheet");
            Panel.AddToClassList(panelClass);
            _frame.Add(Panel);
        }

        internal Glass Panel { get; }
        internal bool Shown => _frame.parent != null;

        internal void Show()
        {
            if (Shown) return;
            _scrim.AddToClassList("x-scrim--hidden");
            _frame.AddToClassList("x-modal--hidden");
            _ui.Top.Insert(0, _scrim);
            _ui.TopSafe.Add(_frame);
            // A frame later, so the transitions start from the hidden styles.
            _frame.schedule.Execute(() =>
            {
                _scrim.RemoveFromClassList("x-scrim--hidden");
                _frame.RemoveFromClassList("x-modal--hidden");
            }).ExecuteLater(30);
        }

        internal void Hide()
        {
            _scrim.RemoveFromHierarchy();
            _frame.RemoveFromHierarchy();
        }
    }

    // Horizontal slider: a track, an accent fill and a round knob. Dragging or tapping anywhere on it sets the value.
    internal sealed class XSlider : VisualElement
    {
        private readonly VisualElement _rail, _fill, _knob;
        private readonly float _min, _max;
        private readonly bool _whole;
        private readonly Action<float> _changed;
        private float _value;

        internal XSlider(float min, float max, float value, bool whole, Action<float> changed)
        {
            (_min, _max, _whole, _changed) = (min, max, whole, changed);
            AddToClassList("x-settings-slider");
            _rail = XUi.Styled(new VisualElement { pickingMode = PickingMode.Ignore }, "x-settings-slider__rail");
            _fill = XUi.Styled(new VisualElement { pickingMode = PickingMode.Ignore }, "x-settings-slider__fill");
            _knob = XUi.Styled(new VisualElement { pickingMode = PickingMode.Ignore }, "x-settings-slider__knob");
            _rail.Add(_fill);
            _rail.Add(_knob);
            Add(_rail);
            Value = value;
            RegisterCallback<PointerDownEvent>(evt =>
            {
                this.CapturePointer(evt.pointerId);
                Drag(evt.position);
                evt.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (this.HasPointerCapture(evt.pointerId)) Drag(evt.position);
            });
            RegisterCallback<PointerUpEvent>(evt =>
            {
                if (this.HasPointerCapture(evt.pointerId)) this.ReleasePointer(evt.pointerId);
            });
        }

        internal float Value
        {
            get => _value;
            set
            {
                _value = Mathf.Clamp(value, _min, _max);
                var at = Length.Percent((_value - _min) / (_max - _min) * 100f);
                _fill.style.width = at;
                _knob.style.left = at;
            }
        }

        private void Drag(Vector2 position)
        {
            float width = _rail.layout.width;
            if (!(width > 0f)) return;
            float value = Mathf.Lerp(_min, _max, Mathf.Clamp01(_rail.WorldToLocal(position).x / width));
            if (_whole) value = Mathf.Round(value);
            if (value == _value) return;
            Value = value;
            _changed(_value);
        }
    }

    // Small builders shared by the settings and budget screens.
    internal static class PanelKit
    {
        internal static VisualElement Box(params string[] classes) => XUi.Styled(new VisualElement(), classes);

        internal static void Show(VisualElement element, bool shown) =>
            element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;

        // Title, any extra parts, then a close button.
        internal static VisualElement Header(VisualElement title, Action close, params VisualElement[] parts)
        {
            var header = Box("x-sheet__header");
            title.AddToClassList("x-sheet__title");
            header.Add(title);
            foreach (var part in parts) header.Add(part);
            var closeButton = XUi.IconButton(UiIcon.Close, close);
            closeButton.AddToClassList("x-close");
            header.Add(closeButton);
            return header;
        }

        // Text choices on the segmented control: tabs, levels, off/on.
        internal static Segmented Choices(string[] options, Action<int> select, params string[] classes)
        {
            var choices = new Segmented(options, select);
            choices.AddToClassList("x-choices");
            foreach (string name in classes) choices.AddToClassList(name);
            return choices;
        }

        internal static ScrollView Scroll(string name)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden
            };
            scroll.AddToClassList("x-scroll");
            scroll.AddToClassList(name);
            return scroll;
        }

        // Name on the left, a fixed-width value on the right.
        internal static Label ValueRow(VisualElement parent, string name)
        {
            var row = Box("x-row");
            var label = XUi.Text(name, XUi.Body);
            label.AddToClassList("x-row__name");
            row.Add(label);
            var value = XUi.Text("", XUi.Body);
            value.AddToClassList("x-amount");
            row.Add(value);
            parent.Add(row);
            return value;
        }

        internal static Label Line(VisualElement parent, string text, string style)
        {
            var line = XUi.Text(text, style);
            line.AddToClassList("x-line");
            parent.Add(line);
            return line;
        }

        internal static Label Section(VisualElement parent, string text)
        {
            var section = XUi.Text(text, XUi.Caption);
            section.AddToClassList("x-section");
            parent.Add(section);
            return section;
        }
    }
}
