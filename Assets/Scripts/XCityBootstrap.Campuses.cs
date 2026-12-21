using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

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
            if (annex.ExtensionKind == BuildingExtensionKind.FreightPlatformWing)
                BuildingRendererV2.BuildAtSite(_annexBuilder, annex, true, _worldV2.City.Buildings, null);
            else BuildingRendererV2.BuildLocal(_annexBuilder, annex, true);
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

        private LineRenderer CampusGuideV2(int index)
        {
            if (index < _campusGuides.Count) return _campusGuides[index];
            var root = new GameObject("Campus slot");
            root.transform.SetParent(transform, false);
            var guide = root.AddComponent<LineRenderer>();
            if (_campusGuideMaterial == null) _campusGuideMaterial = new Material(Resources.Load<Shader>("XCityOverlay"));
            guide.sharedMaterial = _campusGuideMaterial;
            guide.loop = true;
            guide.widthMultiplier = .25f;
            _campusGuides.Add(guide);
            return guide;
        }

        private void DrawCampusSlotsV2(in BuildingEntity owner, BuildingExtensionKind filter, string selected = null)
        {
            HideCampusSlotsV2();
            if (!CampusCatalog.TryLayout(owner, out var campus)) return;
            Span<Vec2> corners = stackalloc Vec2[4];
            int index = 0;
            if (BuildingRules.IsRailStation(owner.Model))
            {
                var city = _worldV2.City;
                city.Buildings.PlatformFrame(owner, out var center, out var axis);
                float half = BuildingRules.RailPlatformLength(owner.Model) * .5f;
                var guide = CampusGuideV2(index++);
                guide.startColor = guide.endColor = Color.cyan;
                guide.positionCount = 4;
                for (int i = 0; i < 4; i++)
                {
                    var point = center + axis * (owner.RailPlatformOffset + (i < 2 ? -half : half)) +
                        axis.PerpLeft * (i == 0 || i == 3 ? -1.55f : 1.55f);
                    guide.SetPosition(i, new Vector3(point.X, city.Terrain.SampleHeight(point.X, point.Z) + .55f, point.Z));
                }
            }
            foreach (var slot in campus.Slots)
            {
                if (filter != BuildingExtensionKind.None && !slot.Allows(filter)) continue;
                if (_worldV2.City.Buildings.IsSlotOccupied(owner.Id, slot.Name)) continue;
                var line = CampusGuideV2(index++);
                var box = slot.Footprint(CampusCatalog.Yard(owner));
                box.GetCorners(corners);
                bool clear = _worldV2.City.Buildings.SlotIssue(owner, slot, filter) == CampusIssue.None;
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

        private VisualElement _inspectorUpgradesV2;
        private RestoredCityV2 _inspectorUpgradeCityV2;
        private (EntityId Owner, int Buildings, int Roads, int Terrain, int Tracks, RailStationUpgradeIssue Rail,
            ResidentialUpgradeIssue Home, byte Level, int Cost, int Residents, CampusIssue Civic) _inspectorUpgradeStateV2;
        private long _upgradeFundsFloorV2, _upgradeFundsCeilingV2;

        private void SetupInspectorUpgradesV2(VisualElement parent)
        {
            _inspectorUpgradesV2 = HudBox("x-inspector__upgrades");
            _inspectorUpgradeCityV2 = null;
            parent.Add(_inspectorUpgradesV2);
        }

        private static bool HasInspectorUpgradesV2(in BuildingEntity owner) =>
            !owner.ParentBuildingId.IsValid &&
            (CampusCatalog.TryLayout(owner, out _) || BuildingManagerV2.SupportsInPlaceUpgrades(owner.Model) ||
             owner.Type == CellType.Residential && owner.Level >= 1 || BuildingRules.IsRailStation(owner.Model));

        private void RefreshInspectorUpgradesV2(bool hasBuilding, in BuildingEntity owner)
        {
            bool show = hasBuilding && HasInspectorUpgradesV2(owner);
            SetShown(_inspectorUpgradesV2, show);
            if (!show)
            {
                if (_inspectorUpgradesV2.childCount > 0) _inspectorUpgradesV2.Clear();
                _inspectorUpgradeCityV2 = null;
                return;
            }

            var city = _worldV2.City;
            var buildings = city.Buildings;
            var economy = city.Economy;
            int funds = economy.AvailableFunds;
            var railIssue = RailStationUpgradeIssue.None;
            if (owner.Model == BuildingModel.RailStation)
                economy.TryDryRunUpgradeRailStation(owner.Id, out _, out railIssue);
            byte next = 0;
            int cost = 0, residents = 0;
            var homeIssue = owner.Type == CellType.Residential
                ? economy.QuoteResidentialUpgrade(owner.Id, out next, out cost, out residents)
                : ResidentialUpgradeIssue.NotHome;
            var civicModel = BuildingManagerV2.NextCivicTier(owner.Model);
            int civicCost = 0;
            var civicIssue = civicModel == BuildingModel.Default ? CampusIssue.InvalidSlot :
                buildings.QuoteCivicUpgrade(owner.Id, economy.UnlockPopulation, out _, out civicCost);
            var state = (owner.Id, buildings.Version, city.Roads.Version, city.Terrain.Version, city.Rails.Version, railIssue, homeIssue,
                next, cost, residents, civicIssue);
            if (_inspectorUpgradeCityV2 == city && _inspectorUpgradeStateV2 == state &&
                funds >= _upgradeFundsFloorV2 && funds < _upgradeFundsCeilingV2)
                return;

            _inspectorUpgradeStateV2 = state;
            _inspectorUpgradeCityV2 = city;
            _upgradeFundsFloorV2 = long.MinValue;
            _upgradeFundsCeilingV2 = long.MaxValue;
            _inspectorUpgradesV2.Clear();

            if (CampusCatalog.TryLayout(owner, out var campus))
                AddCampusUpgradeRowsV2(owner, campus, buildings, funds);
            if (BuildingManagerV2.SupportsInPlaceUpgrades(owner.Model))
            {
                AddInPlaceUpgradeRowV2(owner, BuildingUpgradeFlags.SolarRoof, funds);
                AddInPlaceUpgradeRowV2(owner, BuildingUpgradeFlags.ParkingOrDockBoost, funds);
                AddInPlaceUpgradeRowV2(owner, BuildingUpgradeFlags.EfficiencyOrGlow, funds);
            }
            if (homeIssue != ResidentialUpgradeIssue.NotHome)
                AddInspectorUpgradeRowV2(UiText.InspectorHomeUpgrade, UiText.InspectorHomeUpgradeEffect(next, residents),
                    cost, funds, ReviewResidentialUpgradeV2, homeIssue == ResidentialUpgradeIssue.MaxLevel,
                    homeIssue is ResidentialUpgradeIssue.None or ResidentialUpgradeIssue.MaxLevel
                        ? null : UiText.ResidentialUpgradeReason(homeIssue));
            if (civicModel != BuildingModel.Default)
                AddInspectorUpgradeRowV2(UiText.CivicUpgradeName(civicModel), UiText.CivicUpgradeEffect, civicCost,
                    funds, UpgradeInspectedCivicV2, reason: civicIssue switch
                    {
                        CampusIssue.None => null,
                        CampusIssue.Locked => UiText.CivicUpgradeUnlock(BuildingCatalog.UnlockPopulation(civicModel)),
                        _ => UiText.CampusIssue(civicIssue)
                    });
            if (BuildingRules.IsRailStation(owner.Model))
                AddInspectorUpgradeRowV2(UiText.InspectorRailUpgrade, UiText.InspectorRailUpgradeEffect,
                    BuildingManagerV2.RailStationUpgradeCost, funds, UpgradeInspectedRailStationV2,
                    owner.Model == BuildingModel.LargeRailStation,
                    railIssue == RailStationUpgradeIssue.None ? null : UiText.RailStationUpgradeIssueReason(railIssue));
        }

        private void UpgradeInspectedCivicV2()
        {
            var city = _worldV2?.City;
            if (city == null || !_inspectBuildingV2.IsValid) return;
            if (!city.Buildings.TryUpgradeCivic(_inspectBuildingV2, city.Economy.UnlockPopulation,
                out var undo, out var redo, out var issue))
            {
                ShowToast(UiText.CampusIssue(issue), ChipKind.Warning, UiIcon.Info);
                return;
            }
            _worldV2.RememberChange(undo, redo);
            _audio?.PlayUpgrade();
            XCityHaptics.Build();
            ShowToast(UiText.CivicUpgradeDone, ChipKind.Good, UiIcon.Info);
            RefreshInspectorV2();
            RefreshTopBarV2();
            RefreshHUD();
        }

        private void AddInspectorUpgradeRowV2(string title, string effect, int cost, int funds, Action apply,
            bool installed = false, string reason = null)
        {
            bool affordable = funds >= cost;
            if (!installed && reason == null)
            {
                if (affordable) _upgradeFundsFloorV2 = Math.Max(_upgradeFundsFloorV2, cost);
                else _upgradeFundsCeilingV2 = Math.Min(_upgradeFundsCeilingV2, cost);
            }

            bool enabled = !installed && reason == null && affordable;
            var row = HudBox("x-inspector__upgrade-row");
            var copy = HudBox("x-inspector__upgrade-copy");
            copy.Add(HudText(title, XUi.Body, "x-inspector__upgrade-name"));
            string note = reason ?? (!installed && !affordable ? UiText.CampusFunds : null);
            copy.Add(HudText(UiText.InspectorUpgradeDetail(effect, cost, note), XUi.Secondary, "x-inspector__upgrade-detail"));
            row.Add(copy);
            var button = XUi.Button(installed ? UiText.InspectorUpgradeInstalled : enabled ? UiText.InspectorUpgradeAdd : UiText.Locked,
                apply, enabled ? ButtonKind.Primary : ButtonKind.Secondary);
            button.AddToClassList("x-inspector__upgrade-button");
            button.SetEnabled(enabled);
            row.Add(button);
            _inspectorUpgradesV2.Add(row);
        }

        private void AddInPlaceUpgradeRowV2(in BuildingEntity owner, BuildingUpgradeFlags flag, int funds)
        {
            var id = owner.Id;
            int cost = BuildingManagerV2.InPlaceUpgradeCost(owner.Model, flag);
            AddInspectorUpgradeRowV2(UiText.InPlaceUpgradeName(flag), UiText.InPlaceUpgradeEffect(flag), cost, funds,
                () => ApplyInspectorUpgradeV2(id, flag, cost), (owner.UpgradeFlags & flag) != 0);
        }

        private void AddCampusUpgradeRowsV2(BuildingEntity owner, CampusDefinition campus, BuildingManagerV2 buildings, int funds)
        {
            int shown = 0;
            foreach (var slot in campus.Slots)
            {
                AddOption(slot.Kind);
                AddOption(slot.Alternative);
            }
            if (campus.RoofUpgrade != CampusRoof.None)
            {
                bool helipad = campus.RoofUpgrade == CampusRoof.Helipad;
                string effect = helipad ? UiText.InspectorHelipadUpgradeEffect :
                    ServiceCatalog.CivicTier(owner.Model) == 1 ? UiText.InspectorRoofServiceCapacityEffect :
                    UiText.InspectorRoofVehicleUpgradeEffect;
                AddInspectorUpgradeRowV2(helipad ? UiText.InspectorHelipadUpgrade : UiText.InspectorRoofVehicleUpgrade,
                    effect,
                    campus.RoofUpgradeCost, funds, () => ApplyRoofUpgradeV2(owner.Id), owner.RoofUpgraded);
            }

            void AddOption(BuildingExtensionKind kind)
            {
                int bit = 1 << (int)kind;
                if (kind == BuildingExtensionKind.None || (shown & bit) != 0) return;
                shown |= bit;

                bool ready = false;
                var siteIssue = CampusIssue.InvalidSlot;
                foreach (var slot in campus.Slots)
                {
                    if (!slot.Allows(kind) || buildings.IsSlotOccupied(owner.Id, slot.Name)) continue;
                    bool valid = buildings.TryQuoteExtension(owner.Id, slot.Name, kind, out _, out siteIssue);
                    if (!valid && siteIssue != CampusIssue.Funds) continue;
                    ready = true;
                    break;
                }

                int count = buildings.CountExtensions(owner.Id, kind);
                bool installed = !ready && count > 0;
                if (kind == BuildingExtensionKind.PumpModule && owner.HasUtilityModule)
                    installed = true;
                int price = CampusCatalog.ExtensionCost(kind, owner.Model);
                string effect = UiText.CampusUpgradeEffect(kind, owner.Model,
                    CampusCatalog.AddsVehicles(kind) ? campus.GarageBonus : 0);
                if (count > 0) effect = UiText.InspectorCampusInstalledCount(effect, count);
                string reason = ready || installed ? null : siteIssue == CampusIssue.InvalidSlot
                    ? UiText.InspectorCampusNoSlot : UiText.CampusIssue(siteIssue);
                AddInspectorUpgradeRowV2(UiText.CampusKind(kind), effect, price, funds,
                    () => BeginCampusUpgradeV2(owner, kind), installed, reason);
            }
        }

        private void ApplyRoofUpgradeV2(EntityId id)
        {
            if (_worldV2.City.Buildings.TryUpgradeRoof(id, out var undo, out var redo))
            {
                _worldV2.RememberChange(undo, redo);
                _audio?.PlayUpgrade();
            }
            RefreshInspectorV2();
            RefreshTopBarV2();
        }

        private void BeginCampusUpgradeV2(in BuildingEntity owner, BuildingExtensionKind kind)
        {
            CloseInfoView();
            _activeBuildingModel = BuildingModel.Default;
            SelectTool(BuildTool.CampusExtensionV2);
            _gestureToolV2 = _activeTool;
            _actionOwnerV2 = owner.Id;
            _campusKind = kind;
            DrawCampusSlotsV2(owner, kind);
            ShowToast(UiText.CampusPick, ChipKind.Neutral, UiIcon.Info);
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
                        _audio?.PlayUpgrade();
                        CancelWorldGestureV2();
                        SelectTool(BuildTool.Pan);
                    });
                return;
            }
        }
    }
}
