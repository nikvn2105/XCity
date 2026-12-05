using System;
using System.Collections.Generic;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<LineRenderer> _campusGuides = new List<LineRenderer>();
        private BuildingExtensionKind _campusKind;
        private Material _campusGuideMaterial;

        private void HideCampusSlotsV2()
        {
            foreach (var guide in _campusGuides) guide.positionCount = 0;
        }

        private void DrawCampusSlotsV2(in BuildingEntity owner, BuildingExtensionKind filter, string selected = null)
        {
            HideCampusSlotsV2();
            if (!CampusCatalog.TryLayout(owner.Model, out var campus)) return;
            Span<Vec2> corners = stackalloc Vec2[4];
            int index = 0;
            foreach (var slot in campus.Slots)
            {
                if (filter != BuildingExtensionKind.None && !slot.Allows(filter)) continue;
                if (index == _campusGuides.Count)
                {
                    var root = new GameObject("Campus slot");
                    root.transform.SetParent(transform, false);
                    var guide = root.AddComponent<LineRenderer>();
                    if (_campusGuideMaterial == null) _campusGuideMaterial = new Material(Resources.Load<Shader>("XCityOverlay"));
                    guide.sharedMaterial = _campusGuideMaterial;
                    guide.loop = true;
                    guide.widthMultiplier = .25f;
                    _campusGuides.Add(guide);
                }
                var line = _campusGuides[index++];
                var box = slot.Footprint(owner.Footprint);
                box.GetCorners(corners);
                bool clear = _worldV2.City.Buildings.SlotIsClear(owner, slot);
                var color = !clear ? Color.red : slot.Name == selected ? Color.green : Color.gray;
                line.startColor = line.endColor = color;
                line.positionCount = 4;
                for (int i = 0; i < 4; i++)
                {
                    var p = corners[i];
                    line.SetPosition(i,new Vector3(p.X,_worldV2.City.Terrain.SampleHeight(p.X,p.Z)+.25f,p.Z));
                }
            }
        }

        private void OpenCampusSlotsV2(BuildingEntity owner)
        {
            if (!CampusCatalog.TryLayout(owner.Model, out var campus)) return;
            var panel = OpenDemolitionPickerV2(UiText.CampusSlots);
            var entries = CreateDistrictList(panel, out _);
            int shown = 0;
            foreach (var slot in campus.Slots)
            {
                AddOption(slot.Kind);
                AddOption(slot.Alternative);
            }
            if (!owner.RoofUpgraded && campus.RoofUpgrade != CampusRoof.None)
                AddMenuButton(entries, campus.RoofUpgrade == CampusRoof.Helipad ? UiText.CampusRoofHelipad : UiText.CampusRoofVehicle,
                    UiIcon.Info, () =>
                    {
                        CloseDemolitionPickerV2();
                        if (_worldV2.City.Buildings.TryUpgradeRoof(owner.Id, out var undo, out var redo))
                        {
                            _worldV2.RememberChange(undo,redo);
                            _cityDirty = true;
                        }
                        RefreshInspectorV2();
                    },UiTheme.Button);

            void AddOption(BuildingExtensionKind kind)
            {
                if (kind == BuildingExtensionKind.None || (shown & (1 << (int)kind)) != 0) return;
                shown |= 1 << (int)kind;
                string caption = UiText.CampusOption(kind, CampusCatalog.ExtensionCost(kind, owner.Model),
                    CampusCatalog.AddsVehicles(kind) ? campus.GarageBonus : 0);
                AddMenuButton(entries, caption, UiIcon.Info, () =>
                {
                    CloseDemolitionPickerV2();
                    CloseInfoView();
                    SelectTool(BuildTool.CampusExtensionV2);
                    _gestureToolV2 = _activeTool;
                    _actionOwnerV2 = owner.Id;
                    _campusKind = kind;
                    DrawCampusSlotsV2(owner, kind);
                    ShowToast(UiText.CampusPick, UiTheme.Sky, UiIcon.Info);
                }, UiTheme.Button);
            }
        }

        private void PickCampusSlotV2(Vec2 point)
        {
            var buildings = _worldV2.City.Buildings;
            if (!buildings.TryGet(_actionOwnerV2, out var owner) || !CampusCatalog.TryLayout(owner.Model, out var campus)) return;
            DrawCampusSlotsV2(owner, _campusKind);
            foreach (var slot in campus.Slots)
            {
                if (!slot.Allows(_campusKind) || !slot.Footprint(owner.Footprint).ContainsPoint(point)) continue;
                string name = slot.Name;
                bool valid = buildings.TryQuoteExtension(owner.Id, name, _campusKind, out _, out var issue);
                DrawCampusSlotsV2(owner, _campusKind, name);
                ShowSiteReviewV2(valid ? UiText.CampusKind(_campusKind) : issue == CampusIssue.Funds ? UiText.CampusFunds : UiText.CampusBlocked,
                    valid, () =>
                    {
                        if (!buildings.TryAttachExtension(owner.Id, name, _campusKind, out var placement)) return;
                        _worldV2.RememberChange(placement.Undo, placement.Redo);
                        _cityDirty = true;
                        CancelWorldGestureV2();
                        SelectTool(BuildTool.Pan);
                    });
                return;
            }
        }
    }
}
