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
        private BuildingEntity _campusPreview;
        private bool _consumedCampusTap;
        private GameObject _annexGhost;
        private Mesh _annexMesh;
        private readonly MeshBuilder _annexBuilder = new MeshBuilder(true);

        private bool InspectPreviewSlotV2(Vector2 screen)
        {
            if (_buildPlacementV2?.Open != true ||
                !CampusCatalog.TryLayout(_campusPreview,out var layout) || !GroundV2(screen,out var ground)) return false;
            foreach (var slot in layout.Slots)
            {
                if (!slot.Footprint(CampusCatalog.Yard(_campusPreview)).ContainsPoint(CityWorldV2.Flat(ground))) continue;
                var issue = _worldV2.City.Buildings.SlotIssue(_campusPreview,slot);
                if (issue == CampusIssue.None) return false;
                _buildPlacementV2.Quote = UiText.CampusIssue(issue);
                return true;
            }
            return false;
        }

        private void ShowAnnexGhostV2(in BuildingEntity annex)
        {
            if (_annexGhost == null)
            {
                _annexGhost = new GameObject("Campus extension preview");
                _annexGhost.transform.SetParent(transform,false);
                _annexMesh = new Mesh { name = "Campus extension preview" };
                _annexGhost.AddComponent<MeshFilter>().sharedMesh = _annexMesh;
                _annexGhost.AddComponent<MeshRenderer>().sharedMaterial = _vertexColorMat;
            }
            _annexBuilder.Clear();
            BuildingRendererV2.BuildLocal(_annexBuilder,annex,true);
            _annexBuilder.ApplyTo(_annexMesh);
            _annexGhost.transform.SetPositionAndRotation(RoadRibbonRenderer.Vector(annex.Position),
                Quaternion.Euler(0,annex.YawRadians * Mathf.Rad2Deg,0));
            _annexGhost.SetActive(true);
        }


        private void HideCampusSlotsV2()
        {
            foreach (var guide in _campusGuides) guide.positionCount = 0;
            if (_annexGhost != null) _annexGhost.SetActive(false);
        }

        private void DrawCampusSlotsV2(in BuildingEntity owner, BuildingExtensionKind filter, string selected = null)
        {
            HideCampusSlotsV2();
            if (!CampusCatalog.TryLayout(owner, out var campus)) return;
            Span<Vec2> corners = stackalloc Vec2[4];
            int index = 0;
            foreach (var slot in campus.Slots)
            {
                if (filter != BuildingExtensionKind.None && !slot.Allows(filter)) continue;
                if (_worldV2.City.Buildings.IsSlotOccupied(owner.Id, slot.Name)) continue;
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
                var box = slot.Footprint(CampusCatalog.Yard(owner));
                box.GetCorners(corners);
                bool clear = _worldV2.City.Buildings.SlotIssue(owner, slot) == CampusIssue.None;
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
            if (!CampusCatalog.TryLayout(owner, out var campus)) return;
            var entries = OpenDemolitionPickerV2(UiText.CampusSlots);
            var buildings = _worldV2.City.Buildings;
            int shown = 0;
            int optionCount = 0;
            foreach (var slot in campus.Slots)
            {
                if (buildings.IsSlotOccupied(owner.Id, slot.Name)) continue;
                AddOption(slot.Kind);
                AddOption(slot.Alternative);
            }
            if (!owner.RoofUpgraded && campus.RoofUpgrade != CampusRoof.None)
            {
                optionCount++;
                AddPickerOption(entries, campus.RoofUpgrade == CampusRoof.Helipad ? UiText.CampusRoofHelipad : UiText.CampusRoofVehicle,
                    () =>
                    {
                        CloseDemolitionPickerV2();
                        if (_worldV2.City.Buildings.TryUpgradeRoof(owner.Id, out var undo, out var redo))
                        {
                            _worldV2.RememberChange(undo,redo);
                            _cityDirty = true;
                            _audio?.PlayUpgrade();
                        }
                        RefreshInspectorV2();
                    });
            }
            if (optionCount == 0)
            {
                var done = XUi.Chip(UiText.CampusComplete, ChipKind.Good);
                done.AddToClassList("x-inspector__done-badge");
                entries.Add(done);
            }

            void AddOption(BuildingExtensionKind kind)
            {
                if (kind == BuildingExtensionKind.None || (shown & (1 << (int)kind)) != 0) return;
                if (owner.HasUtilityModule && kind == BuildingExtensionKind.PumpModule) return;
                shown |= 1 << (int)kind;
                optionCount++;
                string caption = UiText.CampusOption(kind, owner.Model,
                    CampusCatalog.AddsVehicles(kind) ? campus.GarageBonus : 0);
                AddPickerOption(entries, caption, () =>
                {
                    CloseDemolitionPickerV2();
                    CloseInfoView();
                    _activeBuildingModel = BuildingModel.Default;
                    SelectTool(BuildTool.CampusExtensionV2);
                    _gestureToolV2 = _activeTool;
                    _actionOwnerV2 = owner.Id;
                    _campusKind = kind;
                    DrawCampusSlotsV2(owner, kind);
                    ShowToast(UiText.CampusPick, ChipKind.Neutral, UiIcon.Info);
                });
            }
        }

        private void PickCampusSlotV2(Vec2 point)
        {
            var buildings = _worldV2.City.Buildings;
            if (!buildings.TryGet(_actionOwnerV2, out var owner) || !CampusCatalog.TryLayout(owner, out var campus)) return;
            DrawCampusSlotsV2(owner, _campusKind);
            foreach (var slot in campus.Slots)
            {
                if (!slot.Allows(_campusKind) || !slot.Footprint(CampusCatalog.Yard(owner)).ContainsPoint(point)) continue;
                string name = slot.Name;
                bool valid = buildings.TryQuoteExtension(owner.Id, name, _campusKind, out var quote, out var issue);
                DrawCampusSlotsV2(owner, _campusKind, name);
                if (valid) ShowAnnexGhostV2(quote);
                ShowSiteReviewV2(valid ? UiText.CampusKind(_campusKind) : UiText.CampusIssue(issue),
                    valid, () =>
                    {
                        if (!buildings.TryAttachExtension(owner.Id, name, _campusKind, out var placement)) return;
                        _worldV2.RememberChange(placement.Undo, placement.Redo);
                        _cityDirty = true;
                        _audio?.PlayUpgrade();
                        CancelWorldGestureV2();
                        SelectTool(BuildTool.Pan);
                    });
                return;
            }
        }
    }
}
