using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // Unity's ScrollView drag-scrolls only touch, and most HUD scrolls hide their scrollbars, so a mouse could not
    // reach hidden rows. One handler on the UI root lets a left-button drag scroll the nearest ScrollView along the
    // drag, and the wheel scroll a sideways-only one.
    internal static class MouseDragScroll
    {
        private const float DragThreshold = 8f, WheelStep = 40f;

        internal static void Attach(VisualElement root)
        {
            int pointer = -1;
            VisualElement pressed = null;
            ScrollView scroll = null;
            VisualElement capturedTarget = null;
            Vector2 start = default, startOffset = default;
            EventCallback<PointerMoveEvent> move = null;
            EventCallback<PointerUpEvent> up = null;
            EventCallback<PointerCancelEvent> cancel = null;
            move = Move;
            up = Up;
            cancel = Cancel;

            root.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.pointerType != UnityEngine.UIElements.PointerType.mouse || evt.button != 0) return;
                End();
                pressed = evt.target as VisualElement;
                pointer = evt.pointerId;
                start = evt.position;
                // Button.Clickable captures the pointer. UI Toolkit may dispatch a captured event
                // directly to the button, so use the same handlers there as on the panel root.
                for (var element = pressed; element != null && element != root; element = element.parent)
                    if (element is Button)
                    {
                        Watch(element);
                        break;
                    }
            }, TrickleDown.TrickleDown);
            root.RegisterCallback(move, TrickleDown.TrickleDown);
            root.RegisterCallback(up, TrickleDown.TrickleDown);
            root.RegisterCallback(cancel, TrickleDown.TrickleDown);

            void Move(PointerMoveEvent evt)
            {
                if (evt.pointerId != pointer) return;
                if ((evt.pressedButtons & 1) == 0) { End(); return; }
                Vector2 delta = (Vector2)evt.position - start;
                if (scroll == null)
                {
                    if (delta.magnitude < DragThreshold) return;
                    bool horizontalDrag = Mathf.Abs(delta.x) > Mathf.Abs(delta.y);
                    scroll = Nearest(pressed, horizontalDrag);
                    if (scroll == null && horizontalDrag) scroll = FindHorizontalScrollAt(root, start);
                    if (scroll == null) { End(); return; }
                    startOffset = scroll.scrollOffset;
                    // Stealing capture sends PointerCaptureOut to Clickable and cancels the card click.
                    Watch(scroll);
                    scroll.CapturePointer(pointer);
                }
                bool sideways = scroll.mode != ScrollViewMode.Vertical, upright = scroll.mode != ScrollViewMode.Horizontal;
                scroll.scrollOffset = new Vector2(sideways ? startOffset.x - delta.x : startOffset.x,
                    upright ? startOffset.y - delta.y : startOffset.y);
                evt.StopImmediatePropagation();
            }

            void Up(PointerUpEvent evt)
            {
                if (evt.pointerId != pointer) return;
                bool dragged = scroll != null;
                End();
                if (dragged) evt.StopImmediatePropagation();
            }

            void Cancel(PointerCancelEvent evt)
            {
                if (evt.pointerId == pointer) End();
            }

            root.RegisterCallback<WheelEvent>(evt =>
            {
                var target = Nearest(evt.target as VisualElement, sideways: true)
                    ?? FindHorizontalScrollAt(root, evt.mousePosition);
                if (target == null || target.mode != ScrollViewMode.Horizontal) return;
                float step = Mathf.Abs(evt.delta.x) > Mathf.Abs(evt.delta.y) ? evt.delta.x : evt.delta.y;
                target.scrollOffset = new Vector2(target.scrollOffset.x + step * WheelStep, target.scrollOffset.y);
#if !UNITY_6000_0_OR_NEWER
                evt.PreventDefault();
#endif
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);

            void Watch(VisualElement element)
            {
                if (capturedTarget != null)
                {
                    capturedTarget.UnregisterCallback(move, TrickleDown.TrickleDown);
                    capturedTarget.UnregisterCallback(up, TrickleDown.TrickleDown);
                    capturedTarget.UnregisterCallback(cancel, TrickleDown.TrickleDown);
                }
                capturedTarget = element;
                if (capturedTarget == null) return;
                capturedTarget.RegisterCallback(move, TrickleDown.TrickleDown);
                capturedTarget.RegisterCallback(up, TrickleDown.TrickleDown);
                capturedTarget.RegisterCallback(cancel, TrickleDown.TrickleDown);
            }

            void End()
            {
                Watch(null);
                if (scroll != null && scroll.HasPointerCapture(pointer)) scroll.ReleasePointer(pointer);
                pointer = -1;
                pressed = null;
                scroll = null;
            }
        }

        // The closest ScrollView above the element that scrolls along the drag; a card's text scroll inside the
        // sideways picker answers an upright drag, the picker a sideways one.
        private static ScrollView Nearest(VisualElement element, bool sideways)
        {
            for (var e = element; e != null; e = e.parent)
                if (e is ScrollView view && (sideways ? view.mode != ScrollViewMode.Vertical : view.mode != ScrollViewMode.Horizontal))
                    return view;
            return null;
        }

        // Fallback for WheelEvent when hovering over gaps/margins inside a visible horizontal ScrollView.
        private static ScrollView FindHorizontalScrollAt(VisualElement node, Vector2 panelPosition)
        {
            if (node == null || node.resolvedStyle.display == DisplayStyle.None || node.resolvedStyle.visibility == Visibility.Hidden)
                return null;
            if (node is ScrollView view && view.mode == ScrollViewMode.Horizontal && view.worldBound.Contains(panelPosition))
                return view;
            int count = node.hierarchy.childCount;
            for (int i = count - 1; i >= 0; i--)
            {
                var hit = FindHorizontalScrollAt(node.hierarchy[i], panelPosition);
                if (hit != null) return hit;
            }
            return null;
        }
    }
}
