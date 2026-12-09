using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // The build bar: View, the six build groups and Demolish in one glass island at the bottom centre.
    public partial class XCityBootstrap
    {
        private Button _buildViewButton, _buildDemolishButton;
        private VisualElement _dockSpotlight;

        private void SetupDock()
        {
            _dockRow = HudBox("x-dock-row");
            var dock = XUi.Island();
            dock.AddToClassList("x-dock");
            _dockRow.Add(dock);

            _buildViewButton = CreateDockItem(UiIcon.Pointer, UiText.View, ToggleBuildView, out _);
            dock.Add(_buildViewButton);
            foreach (BuildGroup group in _buildGroups)
            {
                string caption = group.Name == UiText.BuildingZones ? UiText.DockZones : group.Name;
                group.DockItem = CreateDockItem(group.Icon, caption, () => ToggleBuildGroup(group), out _);
                dock.Add(group.DockItem);
            }
            dock.Add(HudBox("x-dock__divider"));
            _buildDemolishButton = CreateDockItem(UiIcon.Delete, UiText.Bulldoze, () =>
            {
                _activeBuildingModel = BuildingModel.Default;
                SelectTool(BuildTool.Bulldoze);
            }, out _);
            _buildDemolishButton.AddToClassList("x-dock__item--danger");
            dock.Add(_buildDemolishButton);
            _hud.Add(_dockRow);
        }

        private static Button CreateDockItem(string icon, string caption, System.Action action, out Label label)
        {
            var item = XUi.Styled(new Button(action), "x-dock__item");
            item.Add(HudIcon(icon, "x-dock__icon"));
            label = HudText(caption, "x-dock__label");
            item.Add(label);
            return item;
        }

        private void RefreshBuildDockState()
        {
            if (_buildGroups == null || _buildViewButton == null) return;
            // "View" keeps its name while a tool is paused; tapping it again resumes, and it stays unlit
            // while a picker is open so only one dock item is ever highlighted.
            _buildViewButton.EnableInClassList("x-dock__item--selected", ViewingMap && _openBuildCategory == null);
            _buildDemolishButton.EnableInClassList("x-dock__item--selected",
                !ViewingMap && _activeTool == BuildTool.Bulldoze);
            var activeGroup = _openBuildCategory?.Group ?? ActiveToolBuildGroup();
            foreach (BuildGroup group in _buildGroups)
                group.DockItem.EnableInClassList("x-dock__item--selected", group == activeGroup);
            RefreshToolChipRowV2();
            SyncInfoHandleVisibility();
            RefreshHudOverlayButton();
            if (_spotlightCategory != null) SetSpotlight(_spotlightCategory);
        }

        // The tutorial's gold outline on a dock item; null removes it.
        private void SetDockSpotlight(Button item)
        {
            if (_dockSpotlight?.parent == item && item != null) return;
            _dockSpotlight?.RemoveFromHierarchy();
            if (item == null) return;
            _dockSpotlight ??= HudBox("x-dock__spotlight");
            item.Add(_dockSpotlight);
        }

        private void PulseDockSpotlight(float alpha)
        {
            if (_dockSpotlight?.parent != null) _dockSpotlight.style.opacity = alpha;
        }

        // Screen pixels the dock covers, for the device evidence metrics; 0 while it gives way to a review bar.
        private float DockScreenArea()
        {
            if (_dockRow == null || !Shown(_dockRow)) return 0f;
            Rect bounds = _dockRow[0].worldBound;
            float scale = _ui.PixelsPerUnit;
            return bounds.width * bounds.height * scale * scale;
        }
    }
}
