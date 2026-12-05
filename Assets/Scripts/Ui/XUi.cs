using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    internal enum ButtonKind { Primary, Secondary, Danger }
    internal enum ChipKind { Neutral, Good, Warning, Danger }

    // Builds UI Toolkit parts with XCity classes only, so the default theme never restyles them.
    internal static class XUi
    {
        internal const string Body = "x-body", Caption = "x-label", Secondary = "x-secondary", Number = "x-number",
            Title = "x-title", DialogTitle = "x-dialog-title", ScreenTitle = "x-screen-title";

        internal static T Styled<T>(T element, params string[] classes) where T : VisualElement
        {
            element.ClearClassList();
            foreach (string name in classes) element.AddToClassList(name);
            return element;
        }

        internal static Label Text(string text, string style) => Styled(new Label(text), style);

        internal static Label Icon(string glyph) => Styled(new Label(glyph), "x-icon");

        internal static Button Button(string text, Action onClick, ButtonKind kind) =>
            Styled(new Button(onClick) { text = text }, "x-button", kind switch
            {
                ButtonKind.Primary => "x-button--primary",
                ButtonKind.Danger => "x-button--danger",
                _ => "x-button--secondary"
            });

        internal static Button IconButton(string glyph, Action onClick) =>
            Styled(new Button(onClick) { text = glyph }, "x-icon-button");

        internal static Label Chip(string text, ChipKind kind) =>
            Styled(new Label(text), "x-chip", kind switch
            {
                ChipKind.Good => "x-chip--good",
                ChipKind.Warning => "x-chip--warning",
                ChipKind.Danger => "x-chip--danger",
                _ => "x-chip--neutral"
            });

        internal static Glass Island() => new Glass("x-glass--island");

        internal static Glass Panel() => new Glass("x-glass--panel");

        // Returns the full-screen scrim; the caller adds it to XCityUiRoot.Root and removes it when closing.
        internal static VisualElement Dialog(string title, string message, string confirm, Action onConfirm,
            string cancel, Action onCancel)
        {
            var scrim = Styled(new VisualElement(), "x-scrim", "x-scrim--hidden");
            var panel = Panel();
            panel.AddToClassList("x-dialog");
            panel.Add(Text(title, DialogTitle));
            var body = Text(message, Body);
            body.AddToClassList("x-dialog__message");
            panel.Add(body);
            var actions = Styled(new VisualElement(), "x-dialog__actions");
            actions.Add(Button(cancel, onCancel, ButtonKind.Secondary));
            actions.Add(Button(confirm, onConfirm, ButtonKind.Primary));
            panel.Add(actions);
            scrim.Add(panel);
            // Fade in once the scrim is on a panel.
            scrim.RegisterCallback<AttachToPanelEvent>(_ =>
                scrim.schedule.Execute(() => scrim.RemoveFromClassList("x-scrim--hidden")));
            return scrim;
        }
    }

    internal sealed class Segmented : VisualElement
    {
        private int _selected = -1;

        internal Segmented(string[] glyphs, Action<int> onSelect)
        {
            AddToClassList("x-segmented");
            for (int i = 0; i < glyphs.Length; i++)
            {
                int index = i;
                var item = XUi.Styled(new Button(() =>
                {
                    Selected = index;
                    onSelect?.Invoke(index);
                }) { text = glyphs[i] }, "x-segmented__item");
                // Symbols live in the private use area; anything else is text in the body font.
                if (glyphs[i].Length != 1 || glyphs[i][0] < '\ue000' || glyphs[i][0] > '\uf8ff')
                    item.AddToClassList("x-segmented__item--text");
                Add(item);
            }
        }

        internal int Selected
        {
            get => _selected;
            set
            {
                _selected = value;
                for (int i = 0; i < childCount; i++)
                    this[i].EnableInClassList("x-segmented__item--selected", i == value);
            }
        }
    }

    internal sealed class Progress : VisualElement
    {
        private readonly VisualElement _fill;
        private float _value;

        internal Progress(float value)
        {
            AddToClassList("x-progress");
            _fill = XUi.Styled(new VisualElement(), "x-progress__fill");
            Add(_fill);
            Value = value;
        }

        internal float Value
        {
            get => _value;
            set
            {
                _value = Mathf.Clamp01(value);
                _fill.style.width = Length.Percent(_value * 100f);
            }
        }
    }
}
