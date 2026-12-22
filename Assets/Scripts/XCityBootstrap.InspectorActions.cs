using XCity.V2;
using EntityId = XCity.V2.EntityId;
using System;
using UnityEngine;
using UnityEngine.UIElements;
using XButton = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {

        private (V2.EntityId Building, V2.EntityId Road, V2.EntityId Zone, V2.EntityId SignalNode) _pinnedV2;
        private (V2.EntityId Building, V2.EntityId Road, V2.EntityId Zone, V2.EntityId SignalNode) SelectedTargetV2
        {
            get => (_inspectBuildingV2, _inspectRoadV2, _inspectZoneV2, _inspectSignalNodeV2);
            set => (_inspectBuildingV2, _inspectRoadV2, _inspectZoneV2, _inspectSignalNodeV2) = value;
        }
        private XButton _focusControlV2, _pinControlV2, _diagnosisControlV2;
        private VisualElement _outputControlV2;
        private Slider _outputSliderV2;
        private Label _outputValueV2;
        private int _lastOutputLabelV2 = -1;
        private V2.EntityId _inspectDistrictV2, _inspectSignalNodeV2;
        private XButton _signalControlV2;
        private XButton _bridgeChangeControlV2;
        private ToolReview _bridgeChangeReviewV2;
        private EntityId _bridgeChangeEdgeV2;
        private RoadBridgeStyle _bridgeChangeStyleV2;
        private BridgeStylePickerV2 _bridgeChangePickerV2;
        private RoadBridgeStyle _bridgeCurrentStyleV2;
        private readonly string[] _bridgeChangeDetailsV2 = new string[4];
        private static readonly RoadBridgeStyle[] BridgeChangeStyles =
        {
            RoadBridgeStyle.ConcreteGirder, RoadBridgeStyle.SteelArch,
            RoadBridgeStyle.SteelTruss, RoadBridgeStyle.TwinTowerCableStayed
        };
        private SavedId _inspectBusStopV2;
        private XButton _showRoutesV2, _trafficRoutesControlV2;
        private static readonly CityPolicy[] InspectorDistrictPolicies =
        {
            CityPolicy.TaxIncentive,
            CityPolicy.Recycling,
            CityPolicy.NoHeavyTraffic,
            CityPolicy.FreePublicTransit,
            CityPolicy.HighTechFocus,
            CityPolicy.GreenConservation,
            CityPolicy.HighRiseBan,
            CityPolicy.SmallBusinessBoost
        };
        private static readonly string[] InspectorDistrictPolicyLabels =
        {
            UiText.TaxIncentive,
            UiText.RecyclingPolicy,
            UiText.DistrictPolicyBanHeavyTrucksChip,
            UiText.DistrictPolicyFreeTransitChip,
            UiText.HighTechFocusPolicy,
            UiText.DistrictPolicyGreenChip,
            UiText.DistrictPolicyHighRiseBanChip,
            UiText.DistrictPolicySmallBizChip
        };
        private static readonly DistrictSpecialization[] DistrictSpecializations =
        {
            DistrictSpecialization.None,
            DistrictSpecialization.Agriculture,
            DistrictSpecialization.HighTechIndustry,
            DistrictSpecialization.TourismLeisure,
            DistrictSpecialization.EcoUrban
        };
        private static readonly string[] DistrictSpecializationLabels =
        {
            "Mặc định",
            "Nông nghiệp",
            "Công nghệ cao",
            "Du lịch & Giải trí",
            "Đô thị sinh thái"
        };
        private const int DistrictSwatchCount = 8;
        private VisualElement _districtPoliciesControlV2;
        private readonly XButton[] _districtPolicyChipsV2 = new XButton[InspectorDistrictPolicies.Length];
        private readonly XButton[] _districtSpecChipsV2 = new XButton[DistrictSpecializations.Length];
        private readonly VisualElement[] _districtColorSwatchesV2 = new VisualElement[DistrictSwatchCount];
        private XButton _districtBrushToggleV2, _districtEraseToggleV2;
        private Glass _demolitionPickerV2;
        private CityOverlayMode _diagnosisOverlayV2;
        private static readonly Color32 DemolitionOutlineV2 = new Color32(245, 66, 55, 255);

        private void SetupEntityControlsV2(VisualElement content)
        {
            _diagnosisControlV2 = AddAction("", () =>
            {
                if (_worldV2 == null || _diagnosisOverlayV2 == CityOverlayMode.None) return;
                _pinnedV2 = SelectedTargetV2;
                ApplyMapOverlay(_diagnosisOverlayV2);
                FocusEntityV2();
                RefreshInspectorV2();
            });
            _outputControlV2 = HudBox("x-inspector__output");
            var outputHead = HudBox("x-inspector__output-head");
            outputHead.Add(HudText(UiText.UtilityOutput, XUi.Caption, "x-inspector__output-title"));
            _outputValueV2 = HudText(UiText.UtilityOutputValue(UtilityCatalog.DefaultOutput), XUi.Caption, "x-inspector__output-value");
            outputHead.Add(_outputValueV2);
            _outputControlV2.Add(outputHead);
            _outputSliderV2 = new Slider(UtilityCatalog.MinOutput, UtilityCatalog.MaxOutput)
            {
                value = UtilityCatalog.DefaultOutput
            };
            _outputSliderV2.AddToClassList("x-inspector__output-slider");
            _outputSliderV2.RegisterValueChangedCallback(OnOutputSliderChangedV2);
            _outputControlV2.Add(_outputSliderV2);
            var outputScale = HudBox("x-inspector__output-scale");
            outputScale.Add(HudText(UiText.UtilityOutputValue(UtilityCatalog.MinOutput), XUi.Secondary, "x-inspector__output-tick"));
            outputScale.Add(HudText(UiText.UtilityOutputValue(UtilityCatalog.DefaultOutput), XUi.Secondary, "x-inspector__output-tick", "x-inspector__output-tick--center"));
            outputScale.Add(HudText(UiText.UtilityOutputValue(UtilityCatalog.MaxOutput), XUi.Secondary, "x-inspector__output-tick"));
            _outputControlV2.Add(outputScale);
            content.Add(_outputControlV2);
            _focusControlV2 = AddAction(UiText.FocusInspectedCell, FocusEntityV2);
            _buildingResidentsButton = AddAction(UiText.ResidentBuildingProfiles, () => OpenBuildingResidents(_inspectBuildingV2));
            _bridgeChangeControlV2 = AddAction(UiText.BridgeChangeAction, OpenBridgeChangeV2);
            _signalControlV2 = AddAction(UiText.TrafficLight, () => ReviewSignalNodeV2(_inspectSignalNodeV2));
            SetupInspectorUpgradesV2(content);
            _districtPoliciesControlV2 = HudBox("x-inspector__district-policies");
            var districtToolsRow = new VisualElement { pickingMode = PickingMode.Ignore };
            districtToolsRow.style.flexDirection = FlexDirection.Row;
            districtToolsRow.style.flexWrap = Wrap.Wrap;
            districtToolsRow.style.marginBottom = 6f;
            var renameBtn = XUi.Button("Đổi tên", OpenRenameDistrictDialogV2, ButtonKind.Secondary);
            renameBtn.style.marginRight = 4f;
            districtToolsRow.Add(renameBtn);
            _districtBrushToggleV2 = XUi.Button("Vẽ ranh giới", ToggleDistrictPaintBrushV2, ButtonKind.Secondary);
            _districtBrushToggleV2.style.marginRight = 4f;
            districtToolsRow.Add(_districtBrushToggleV2);
            _districtEraseToggleV2 = XUi.Button("Tẩy ranh giới", ToggleDistrictEraseBrushV2, ButtonKind.Secondary);
            districtToolsRow.Add(_districtEraseToggleV2);
            _districtPoliciesControlV2.Add(districtToolsRow);

            var swatchRow = new VisualElement { pickingMode = PickingMode.Ignore };
            swatchRow.style.flexDirection = FlexDirection.Row;
            swatchRow.style.flexWrap = Wrap.Wrap;
            swatchRow.style.marginBottom = 6f;
            for (int c = 0; c < DistrictSwatchCount; c++)
            {
                byte colorIndex = (byte)c;
                var button = XUi.Styled(new XButton(() => SetInspectedDistrictColorV2(colorIndex)), "x-inspector__icon-button");
                var swatch = HudBox("x-inspector__swatch");
                swatch.style.backgroundColor = (Color)DistrictPalette.DistrictColor(colorIndex);
                button.Add(swatch);
                swatchRow.Add(button);
                _districtColorSwatchesV2[c] = swatch;
            }
            _districtPoliciesControlV2.Add(swatchRow);

            _districtPoliciesControlV2.Add(HudText("Chuyên hóa quận", XUi.Caption, "x-inspector__output-title"));
            for (int i = 0; i < DistrictSpecializations.Length; i++)
            {
                int specIndex = i;
                var specChip = XUi.Button(DistrictSpecializationLabels[i], () => SetInspectedDistrictSpecializationV2(specIndex), ButtonKind.Secondary);
                _districtPoliciesControlV2.Add(specChip);
                _districtSpecChipsV2[i] = specChip;
            }

            _districtPoliciesControlV2.Add(HudText(UiText.DistrictPoliciesHeader, XUi.Caption, "x-inspector__output-title"));
            for (int i = 0; i < InspectorDistrictPolicies.Length; i++)
            {
                int policyIndex = i;
                var chip = XUi.Button(InspectorDistrictPolicyLabels[i], () => ToggleInspectedDistrictPolicyV2(policyIndex), ButtonKind.Secondary);
                _districtPoliciesControlV2.Add(chip);
                _districtPolicyChipsV2[i] = chip;
            }
            content.Add(_districtPoliciesControlV2);
            _showRoutesV2 = AddAction(UiText.TransitRoutesAtStop, ShowInspectedRoutesV2);
            _trafficRoutesControlV2 = AddAction("Tuyến lưu thông", ToggleInspectedTrafficRoutesV2);
            _pinControlV2 = AddAction(UiText.InspectorPin, TogglePinV2);

            XButton AddAction(string label, Action clicked)
            {
                var button = XUi.Button(label, clicked, ButtonKind.Secondary);
                content.Add(button);
                return button;
            }
        }

        private void ToggleInspectedTrafficRoutesV2()
        {
            if (_worldV2 == null) return;
            V2.EntityId targetEdge = _inspectRoadV2.IsValid
                ? _inspectRoadV2
                : (_worldV2.City.Buildings.TryGet(_inspectBuildingV2, out var b) ? b.Access.EdgeId : default);
            if (!targetEdge.IsValid) return;
            bool alreadyShowing = _trafficRoutesActiveV2 &&
                _trafficRoutesEdgeV2 == targetEdge &&
                _worldV2.Overlay == CityOverlayMode.TrafficRoutes;
            if (alreadyShowing)
            {
                ClearTrafficRoutesV2();
                ApplyMapOverlay(CityOverlayMode.None);
            }
            else
            {
                ApplyMapOverlay(CityOverlayMode.TrafficRoutes);
                ShowTrafficRoutesForEdgeV2(targetEdge);
            }
            _audio?.PlayBuild();
            RefreshInspectorV2();
        }

        private void ToggleInspectedDistrictPolicyV2(int index)
        {
            if (_worldV2 == null || !_inspectDistrictV2.IsValid) return;
            var districts = _worldV2.City.Districts;
            if (!districts.TryGetSummary(_inspectDistrictV2, out var district)) return;
            uint updatedFlags = district.PolicyFlags ^ (uint)InspectorDistrictPolicies[index];
            if (!districts.UpdateMetadata(district.Id, district.Name, district.ColorIndex, updatedFlags)) return;
            _policyDistrictRevision = -1;
            _audio?.PlayBuild();
            RefreshInspectorV2();
            RefreshHUD();
        }

        private void SetInspectedDistrictSpecializationV2(int index)
        {
            if (_worldV2 == null || !_inspectDistrictV2.IsValid || (uint)index >= (uint)DistrictSpecializations.Length) return;
            var districts = _worldV2.City.Districts;
            if (!districts.SetSpecialization(_inspectDistrictV2, DistrictSpecializations[index])) return;
            _policyDistrictRevision = -1;
            _audio?.PlayBuild();
            RefreshInspectorV2();
            RefreshHUD();
        }

        private void SetInspectedDistrictColorV2(byte colorIndex)
        {
            if (_worldV2 == null || !_inspectDistrictV2.IsValid) return;
            var districts = _worldV2.City.Districts;
            if (!districts.TryGetSummary(_inspectDistrictV2, out var district)) return;
            if (!districts.UpdateMetadata(district.Id, district.Name, colorIndex, district.PolicyFlags)) return;
            _policyDistrictRevision = -1;
            _audio?.PlayBuild();
            RefreshInspectorV2();
            RefreshHUD();
        }

        private void OpenRenameDistrictDialogV2()
        {
            if (_worldV2 == null || !_inspectDistrictV2.IsValid) return;
            var districts = _worldV2.City.Districts;
            if (!districts.TryGetSummary(_inspectDistrictV2, out var district)) return;
            var targetId = district.Id;
            VisualElement dialog = OpenMenuDialog("Đổi tên quận");
            TextField field = _menuCityName = AddCityNameField(dialog, district.Name);
            AddDialogActions(dialog, UiText.ZoneConfirm, ButtonKind.Primary, () =>
            {
                string nextName = field.value?.Trim();
                if (!string.IsNullOrEmpty(nextName) &&
                    districts.TryGetSummary(targetId, out var latest) &&
                    districts.UpdateMetadata(latest.Id, nextName, latest.ColorIndex, latest.PolicyFlags))
                {
                    _policyDistrictRevision = -1;
                    _audio?.PlayBuild();
                    RefreshInspectorV2();
                    RefreshHUD();
                }
                CloseMenuDialog();
            });
        }

        private bool _eraseDistrictV2;

        private void ToggleDistrictPaintBrushV2()
        {
            if (_activeTool == BuildTool.District && !_eraseDistrictV2)
            {
                SelectTool(BuildTool.Pan);
            }
            else
            {
                SelectTool(BuildTool.District);
                ApplyMapOverlay(CityOverlayMode.District);
            }
            _audio?.PlayBuild();
            RefreshInspectorV2();
        }

        private void ToggleDistrictEraseBrushV2()
        {
            if (_activeTool == BuildTool.District && _eraseDistrictV2)
            {
                SelectTool(BuildTool.Pan);
            }
            else
            {
                SelectTool(BuildTool.District);
                _eraseDistrictV2 = true;
                ApplyMapOverlay(CityOverlayMode.District);
            }
            _audio?.PlayBuild();
            RefreshInspectorV2();
        }

        private void TogglePinV2()
        {
            if (_inspectDistrictV2.IsValid || _inspectBusStopV2.Value.IsValid) return;
            if (_pinnedV2 == default) _pinnedV2 = SelectedTargetV2;
            else if (_pinnedV2 != SelectedTargetV2 || _worldV2.Overlay != CityOverlayMode.None)
            {
                SelectedTargetV2 = _pinnedV2;
                ClearTrafficRoutesV2();
                ApplyMapOverlay(CityOverlayMode.None);
                FocusEntityV2();
            }
            else _pinnedV2 = default;
            RefreshInspectorV2();
        }

        private void FocusEntityV2()
        {
            var city = _worldV2.City;
            Vector3 position;
            if (city.Buildings.TryGet(_inspectBuildingV2, out var b)) position = V2.RoadRibbonRenderer.Vector(b.Position);
            else if (city.Roads.TryGetEdge(_inspectRoadV2, out var e)) position = V2.RoadRibbonRenderer.Vector(e.Curve.Evaluate(.5f));
            else if (city.Zones.TryGetSlot(_inspectZoneV2, out var z))
            {
                var p = z.Footprint.Center;
                position = new Vector3(p.X, city.Terrain.SampleHeight(p.X,p.Z), p.Z);
            }
            else return;
            _camDistance = InfoFocusDistance;
            FocusCamera(position);
        }

        private enum InspectorDemolitionKind { None, District, Building, Stop, Road }

        private VisualElement _inspectorDemolitionV2;
        private Label _inspectorDemolitionLabelV2;
        private (InspectorDemolitionKind Kind, EntityId Id) _confirmedDemolitionTargetV2;
        private int _inspectorDemolitionRefundV2, _inspectorDemolitionChildrenV2;

        private void SetupInspectorDemolitionV2(VisualElement parent)
        {
            _inspectorDemolitionV2 = HudBox("x-inspector__confirm");
            _inspectorDemolitionV2.name = "inspector-demolition-confirm";
            _inspectorDemolitionLabelV2 = HudText("", "x-inspector__confirm-label");
            _inspectorDemolitionV2.Add(_inspectorDemolitionLabelV2);
            var actions = HudBox("x-inspector__confirm-actions");
            var cancel = XUi.Button(UiText.Cancel, CloseInspectorDemolitionV2, ButtonKind.Secondary);
            cancel.name = "inspector-demolition-cancel";
            var confirm = XUi.Button(UiText.Bulldoze, ConfirmInspectorDemolitionV2, ButtonKind.Danger);
            confirm.name = "inspector-demolition-apply";
            actions.Add(cancel);
            actions.Add(confirm);
            _inspectorDemolitionV2.Add(actions);
            parent.Add(_inspectorDemolitionV2);
            CloseInspectorDemolitionV2();
        }

        private bool CanRemoveInspectedV2() => InspectorDemolitionTargetV2().Kind != InspectorDemolitionKind.None;

        private (InspectorDemolitionKind Kind, EntityId Id) InspectorDemolitionTargetV2()
        {
            if (_worldV2 == null) return default;
            var city = _worldV2.City;
            if (city.Districts.TryGetSummary(_inspectDistrictV2, out _))
                return (InspectorDemolitionKind.District, _inspectDistrictV2);
            if (city.Buildings.TryGet(_inspectBuildingV2, out _))
                return (InspectorDemolitionKind.Building, _inspectBuildingV2);
            if (city.Transit.TryGetStop(_inspectBusStopV2, out _))
                return (InspectorDemolitionKind.Stop, _inspectBusStopV2.Value);
            if (city.Roads.TryGetEdge(_inspectRoadV2, out _) && !RoadBuilderV2.IsMapGateEdge(city.Roads, _inspectRoadV2))
                return (InspectorDemolitionKind.Road, _inspectRoadV2);
            return default;
        }

        private void RemoveInspectedV2()
        {
            if (_inspectorDemolitionV2 == null) return;
            var target = InspectorDemolitionTargetV2();
            if (target.Kind == InspectorDemolitionKind.None) return;

            var city = _worldV2.City;
            string name;
            int children = 0;
            switch (target.Kind)
            {
                case InspectorDemolitionKind.District:
                    city.Districts.TryGetSummary(target.Id, out var district);
                    name = district.Name;
                    break;
                case InspectorDemolitionKind.Building:
                    city.Buildings.TryGet(target.Id, out var building);
                    name = building.IsSmallIndustrialWorkshop ? UiText.SmallIndustrialWorkshopName(building.Model, building.Style) :
                        BuildingRemovalName(building);
                    children = city.Buildings.CountExtensions(target.Id);
                    break;
                case InspectorDemolitionKind.Stop:
                    name = UiText.BusStop;
                    break;
                default:
                    city.Roads.TryGetEdge(target.Id, out var road);
                    name = UiText.InspectorRoadTitle(road);
                    break;
            }
            _confirmedDemolitionTargetV2 = target;
            _inspectorDemolitionRefundV2 = InspectorDemolitionRefundV2(target);
            _inspectorDemolitionChildrenV2 = children;
            _inspectorDemolitionLabelV2.text = UiText.InspectorDemolitionConfirmation(name, _inspectorDemolitionRefundV2, children);
            SetShown(_inspectorDemolitionV2, true);
        }

        private int InspectorDemolitionRefundV2((InspectorDemolitionKind Kind, EntityId Id) target)
        {
            var city = _worldV2.City;
            return target.Kind switch
            {
                InspectorDemolitionKind.Building => city.Buildings.QuoteDemolitionRefund(target.Id),
                InspectorDemolitionKind.Stop => city.Economy.QuoteBusStopDemolitionRefund(),
                InspectorDemolitionKind.Road when city.Roads.TryGetEdge(target.Id, out var edge) =>
                    city.Economy.QuoteRoadDemolitionRefund(edge),
                _ => 0
            };
        }

        private void CloseInspectorDemolitionV2()
        {
            _confirmedDemolitionTargetV2 = default;
            SetShown(_inspectorDemolitionV2, false);
        }

        private void RefreshInspectorDemolitionV2()
        {
            if (_confirmedDemolitionTargetV2.Kind != InspectorDemolitionKind.None &&
                _confirmedDemolitionTargetV2 != InspectorDemolitionTargetV2())
                CloseInspectorDemolitionV2();
        }

        private void ConfirmInspectorDemolitionV2()
        {
            RefreshInspectorDemolitionV2();
            var target = _confirmedDemolitionTargetV2;
            if (target.Kind == InspectorDemolitionKind.None) return;
            if (InspectorDemolitionRefundV2(target) != _inspectorDemolitionRefundV2 ||
                target.Kind == InspectorDemolitionKind.Building &&
                _worldV2.City.Buildings.CountExtensions(target.Id) != _inspectorDemolitionChildrenV2)
            {
                RemoveInspectedV2();
                return;
            }
            ConfirmDemolitionV2(() => target.Kind switch
            {
                InspectorDemolitionKind.District => _worldV2.RemoveDistrict(target.Id),
                InspectorDemolitionKind.Building => _worldV2.RemoveBuilding(target.Id, refundConstruction: true),
                InspectorDemolitionKind.Stop => _worldV2.RemoveBusStop(new SavedId(target.Id), refundConstruction: true),
                InspectorDemolitionKind.Road => _worldV2.RemoveRoad(target.Id, refundConstruction: true),
                _ => false
            });
        }

        private enum BulldozeFilterMode { All, Roads, Buildings, UtilitiesAndUnderground, PropsAndTrees }

        private BulldozeFilterMode _bulldozeFilterV2;
        private CityOverlayMode? _overlayBeforeBulldozeV2;

        private bool BulldozeAllows(BulldozeFilterMode kind) =>
            _bulldozeFilterV2 == BulldozeFilterMode.All || _bulldozeFilterV2 == kind;

        private void ApplyBulldozeOverlayV2()
        {
            if (_bulldozeFilterV2 != BulldozeFilterMode.UtilitiesAndUnderground ||
                SelectedOverlay == CityOverlayMode.Underground) return;
            _overlayBeforeBulldozeV2 = SelectedOverlay;
            ApplyMapOverlay(CityOverlayMode.Underground);
        }

        private void RestoreBulldozeOverlayV2()
        {
            if (!_overlayBeforeBulldozeV2.HasValue) return;
            if (SelectedOverlay == CityOverlayMode.Underground)
                ApplyMapOverlay(_overlayBeforeBulldozeV2.Value);
            _overlayBeforeBulldozeV2 = null;
        }

        private void SelectBulldozeFilterV2(BulldozeFilterMode mode)
        {
            ClearToolPlacement();
            _bulldozeFilterV2 = mode;
            if (mode == BulldozeFilterMode.UtilitiesAndUnderground) ApplyBulldozeOverlayV2();
            else RestoreBulldozeOverlayV2();
            RefreshToolChipRowV2();
            RefreshHUD();
        }

        private void EraseNaturePropsV2(Vec2 point)
        {
            _worldV2.BeginPropBrushStroke();
            int changed = 0;
            for (int category = 0; category < 3; category++)
                changed += _worldV2.StampPropBrush(point, 8f, category, CurrentPropBrushDensity, true);
            _worldV2.EndPropBrushStroke();
            if (changed <= 0) return;
            _audio?.PlayBulldoze();
            XCityHaptics.Bulldoze();
        }

        private void PickDemolitionV2(Vec2 point)
        {
            if (_bulldozeFilterV2 == BulldozeFilterMode.PropsAndTrees) { EraseNaturePropsV2(point); return; }
            var city = _worldV2.City;
            var items = new System.Collections.Generic.List<(int Priority, float Distance, string Label, Action Select)>(4);
            var hits = new System.Collections.Generic.List<V2.EntityId>();
            if (BulldozeAllows(BulldozeFilterMode.Buildings) && _worldV2.FindBuilding(point, out var building))
            {
                if (city.Buildings.IsRuined(in building))
                {
                    var id = building.Collapsed ? building.Id : building.ParentBuildingId;
                    if (_worldV2.RemoveBuilding(id))
                    {
                        _audio?.PlayBuild();
                        RefreshInspectorV2();
                    }
                    return;
                }
                items.Add((0, 0, BuildingRemovalName(building), () => ReviewBuildingRemovalV2(building)));
            }
            if (BulldozeAllows(BulldozeFilterMode.Buildings))
            foreach (var stop in city.Transit.Stops)
            {
                if (!BusStopPositionV2(stop, out var position)) continue;
                float distance = Vec2.DistanceSq(point, CityWorldV2.Flat(position));
                if (distance <= 16) items.Add((1, distance, UiText.DemolitionTarget(UiText.BusStop, stop.Id.Value),
                    () => ReviewStopRemovalV2(stop)));
            }
            const float railRadius = 2.4f;
            city.Rails.QueryRails(new Bounds2D(point.X - railRadius, point.Z - railRadius, point.X + railRadius, point.Z + railRadius), hits);
            bool undergroundView = _worldV2.Overlay == CityOverlayMode.Underground;
            foreach (var id in hits)
            {
                if (!city.Rails.TryGetEdge(id, out var rail)) continue;
                if (rail.IsUnderground && !undergroundView) continue;
                if (!BulldozeAllows(rail.IsUnderground ? BulldozeFilterMode.UtilitiesAndUnderground : BulldozeFilterMode.Roads)) continue;
                rail.Curve.ClosestPoint(point, out _, out float distance);
                if (distance > railRadius * railRadius) continue;
                string label = rail.IsUnderground ? UiText.MetroTunnel : UiText.BuildRail;
                items.Add((2, distance, UiText.DemolitionTarget(label, rail.Id), () =>
                {
                    ShowRemovalCurveV2(rail.Curve);
                    ReviewDemolitionV2(label, () => _worldV2.RemoveRail(rail.Id));
                }));
            }
            city.Roads.QueryEdgesInRadius(point, 10, hits);
            foreach (var id in hits)
            {
                if (!city.Roads.TryGetEdge(id, out var road) || road.Elevation == RoadElevationMode.Tunnel) continue;
                if (!BulldozeAllows(BulldozeFilterMode.Roads)) continue;
                road.Curve.ClosestPoint(point, out _, out float distance);
                float width = RoadProfile.Get(road.Kind).HalfWidth;
                if (distance <= width * width)
                    items.Add((3, distance, UiText.DemolitionTarget(UiText.RoadKind(road.Kind), road.Id), () => ReviewRoadRemovalV2(road)));
            }
            int existingTargets = items.Count;
            var utilities = city.Economy.Utilities;
            for (int i = 0; BulldozeAllows(BulldozeFilterMode.UtilitiesAndUnderground) && i < utilities.LineCount; i++)
            {
                var line = utilities.LineAt(i);
                float distance = line.DistanceSquared(point);
                if (distance <= 16)
                    items.Add((3, distance, UiText.UtilityLineTarget(line), () => ReviewUtilityLineRemovalV2(line)));
            }
            if (items.Count == 0) return;
            items.Sort(static (a, b) => a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : a.Distance.CompareTo(b.Distance));
            if (items.Count == 1 || (_quickBuildV2 && items.Count == existingTargets)) items[0].Select();
            else
            {
                var entries = OpenDemolitionPickerV2(UiText.DemolitionChooseTarget);
                foreach (var option in items)
                    AddPickerOption(entries, option.Label, () =>
                    {
                        CloseDemolitionPickerV2();
                        option.Select();
                    });
            }
        }

        private VisualElement _bulldozePanelV2;
        private Label _bulldozeSubtitleV2;
        private XButton _bulldozeExpandHandleV2;
        private bool _bulldozePanelCollapsedV2, _wasBulldozeToolActiveV2;
        private XButton[] _bulldozeChipsV2;

        private XButton _toolExitChipV2;

        private void ExitActiveToolV2()
        {
            CloseBuildPicker();
            SelectTool(BuildTool.Pan);
            RefreshHUD();
        }

        private void RefreshToolExitChipV2()
        {
            bool show = _hud != null && !ViewingMap && !_buildViewOnly && (_activeTool != BuildTool.Pan || _extraBuildTool != ExtraBuildBarTool.None);
            if (_toolExitChipV2 == null)
            {
                if (!show) return;
                _toolExitChipV2 = XUi.Button(UiText.ExitToolChip, ExitActiveToolV2, ButtonKind.Secondary);
                _toolExitChipV2.AddToClassList("x-tool-exit");
            }
            bool inZonePanel = show && Shown(_buildingStylePicker);
            VisualElement parent = inZonePanel ? _buildingStyleHeader :
                RoadQuickToolbarVisibleV2 && Shown(_roadQuickToolbarV2) ? _roadQuickToolbarRowV2 : _toolExitHostV2;
            if (parent != null && _toolExitChipV2.parent != parent) parent.Add(_toolExitChipV2);
            SetShown(_toolExitChipV2, show);
        }

        private void RefreshToolChipRowV2()
        {
            RefreshToolExitChipV2();
            bool selected = _activeTool == BuildTool.Bulldoze;
            if (selected && !_wasBulldozeToolActiveV2) _bulldozePanelCollapsedV2 = false;
            _wasBulldozeToolActiveV2 = selected;
            bool show = _hud != null && selected && !ViewingMap && !MainMenuOpen && _openBuildCategory == null;
            if (_bulldozePanelV2 == null)
            {
                if (!show) return;
                _bulldozePanelV2 = XUi.Panel();
                _bulldozePanelV2.name = "bulldoze-panel";
                _bulldozePanelV2.AddToClassList("x-inspector");
                _bulldozePanelV2.AddToClassList("x-inspector--bulldoze");
                var header = HudBox("x-inspector__header");
                var artwork = HudBox("x-inspector__art");
                artwork.Add(HudIcon(UiIcon.Delete, "x-inspector__glyph"));
                header.Add(artwork);
                var heading = HudBox("x-inspector__heading");
                heading.Add(HudText(UiText.Bulldoze, XUi.Title, "x-inspector__wrap"));
                heading.Add(_bulldozeSubtitleV2 = HudText("", XUi.Secondary));
                header.Add(heading);
                header.Add(InspectorIconButton(UiIcon.ChevronRight, UiText.OverviewCloseTooltip,
                    "bulldoze-collapse", () => SetBulldozePanelCollapsedV2(true)));
                _bulldozePanelV2.Add(header);
                var list = HudBox("x-bulldoze-panel__list");
                string[] labels = { UiText.BulldozeFilterAll, UiText.BulldozeFilterRoads, UiText.BulldozeFilterBuildings,
                    UiText.BulldozeFilterUtilities, UiText.BulldozeFilterProps };
                _bulldozeChipsV2 = new XButton[labels.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    var mode = (BulldozeFilterMode)i;
                    _bulldozeChipsV2[i] = XUi.Button(labels[i], () => SelectBulldozeFilterV2(mode), ButtonKind.Secondary);
                    list.Add(_bulldozeChipsV2[i]);
                }
                _bulldozePanelV2.Add(list);
                _hud.Add(_bulldozePanelV2);
                _bulldozeExpandHandleV2 = XUi.IconButton(UiIcon.ChevronLeft, () => SetBulldozePanelCollapsedV2(false));
                _bulldozeExpandHandleV2.name = "bulldoze-expand";
                _bulldozeExpandHandleV2.tooltip = UiText.Bulldoze;
                _bulldozeExpandHandleV2.AddToClassList("x-inspector-tab");
                _bulldozeExpandHandleV2.AddToClassList("x-inspector-tab--open");
                _hud.Add(_bulldozeExpandHandleV2);
            }
            bool expanded = show && !_bulldozePanelCollapsedV2;
            SetShown(_bulldozePanelV2, expanded);
            SetShown(_bulldozeExpandHandleV2, show && _bulldozePanelCollapsedV2);
            _hud.EnableInClassList("x-hud--bulldoze-panel", expanded);
            if (!show) return;
            _bulldozeSubtitleV2.text = _bulldozeChipsV2[(int)_bulldozeFilterV2].text;
            for (int i = 0; i < _bulldozeChipsV2.Length; i++)
                _bulldozeChipsV2[i].EnableInClassList("x-button--active", i == (int)_bulldozeFilterV2);
        }

        private void SetBulldozePanelCollapsedV2(bool collapsed)
        {
            _bulldozePanelCollapsedV2 = collapsed;
            RefreshToolChipRowV2();
        }

        private bool FindBusStopV2(Vec2 point, out SavedBusStop picked)
        {
            picked = default;
            float best = 16;
            foreach (var stop in _worldV2.City.Transit.Stops)
            {
                if (!BusStopPositionV2(stop, out var position)) continue;
                float distance = Vec2.DistanceSq(point, CityWorldV2.Flat(position));
                if (distance > best) continue;
                best = distance;
                picked = stop;
            }
            return picked.Id.Value.IsValid;
        }

        private bool BusStopPositionV2(SavedBusStop stop, out Vec3 position)
        {
            position = default;
            if (!_worldV2.City.Roads.TryGetEdge(stop.EdgeId.Value, out var road)) return false;
            road.Curve.SampleAtDistance(stop.Distance, out var along, out var tangent);
            var normal = CityWorldV2.Flat(tangent).Normalized.PerpRight;
            var offset = normal * (RoadProfile.Get(road.Kind).HalfWidth * stop.Side);
            position = along + new Vec3(offset.X, .35f, offset.Z);
            return true;
        }

        private void ReviewStopRemovalV2(SavedBusStop stop)
        {
            if (BusStopPositionV2(stop, out var position))
            {
                var line = ReviewGuideV2(DemolitionOutlineV2);
                line.loop = true;
                line.positionCount = 4;
                var p = RoadRibbonRenderer.Vector(position);
                line.SetPosition(0, p + new Vector3(-2, 0, -2));
                line.SetPosition(1, p + new Vector3(2, 0, -2));
                line.SetPosition(2, p + new Vector3(2, 0, 2));
                line.SetPosition(3, p + new Vector3(-2, 0, 2));
            }
            ReviewDemolitionV2(UiText.BusStop, () => _worldV2.RemoveBusStop(stop.Id));
        }

        private bool InspectedRouteV2(SavedTransitRoute route)
        {
            var target = TransitSystemV2.IsRoadTransit((TransitModeV2)route.Mode) ? _inspectBusStopV2.Value : _inspectBuildingV2;
            if (!target.IsValid || route.Stops == null) return false;
            foreach (var stop in route.Stops) if (stop.Value == target) return true;
            return false;
        }

        private void ShowInspectedRoutesV2()
        {
            var entries = OpenDemolitionPickerV2(UiText.TransitRoutesAtStop);
            foreach (var route in _worldV2.City.Transit.Routes)
            {
                if (!InspectedRouteV2(route)) continue;
                string name = string.IsNullOrEmpty(route.Name) ? UiText.RouteName((TransitModeV2)route.Mode, 1) : route.Name;
                AddPickerOption(entries, name, () => ShowRouteInfoV2(route, name));
            }
        }

        private void ShowRouteInfoV2(SavedTransitRoute route, string name)
        {
            var panel = OpenDemolitionPickerV2(name);
            panel.Add(HudText(UiText.TransitRouteRemovalInfo(route.Stops?.Length ?? 0), XUi.Body, "x-inspector__wrap"));
            var mode = (TransitModeV2)route.Mode;
            if (mode == TransitModeV2.Bus)
            {
                string notice = UiText.RouteDepotNotice(_worldV2.TransitOperations.DepotStatus(route));
                if (notice.Length > 0) panel.Add(HudText(notice, XUi.Body, "x-inspector__wrap"));
            }
            if (IsRailRouteMode(mode))
            {
                bool freight = mode == TransitModeV2.RailFreight;
                _worldV2.City.Transit.GetConsistsForRoute(route.Id.Value, _routeConsistsScratch);
                panel.Add(HudText(UiText.RailRouteTrainsHeader(_routeConsistsScratch.Count), XUi.Caption, "x-section"));
                if (_routeConsistsScratch.Count == 0)
                {
                    panel.Add(HudText(UiText.RailNoTrainsOnRoute, XUi.Secondary, "x-inspector__wrap"));
                }
                else
                {
                    for (int i = 0; i < _routeConsistsScratch.Count; i++)
                    {
                        var consist = _routeConsistsScratch[i];
                        var consistId = consist.Id;
                        string breakdown = FormatConsistCarBreakdown(consist.Cars);
                        float lengthM = RailStockCatalog.ComputeTrainLength(in consist);
                        int capacity = freight
                            ? RailStockCatalog.ComputeCargoCapacity(consist.Cars)
                            : RailStockCatalog.ComputePassengerCapacity(consist.Cars);
                        int upkeep = RailStockCatalog.ComputeTrainUpkeep(in consist);
                        int refund = RailStockCatalog.ComputeTrainSellRefund(in consist);

                        var card = PanelKit.Box("x-inspector-train");
                        card.Add(HudText(UiText.RailConsistRowTitle(consist.Locomotive, breakdown), XUi.Body, "x-inspector__wrap"));
                        card.Add(HudText(UiText.RailConsistStats(lengthM, capacity, freight, upkeep), XUi.Secondary, "x-inspector__wrap"));
                        card.Add(XUi.Button(UiText.RailSellTrainButton(refund), () =>
                        {
                            SellRailTrainConsist(consistId);
                            if (_worldV2 != null && _worldV2.City.Transit.TryGetRoute(route.Id.Value, out var latest))
                                ShowRouteInfoV2(latest, name);
                        }, ButtonKind.Danger));
                        panel.Add(card);
                    }
                }
                AddPickerOption(panel, UiText.RailAddTrain, () =>
                {
                    CloseDemolitionPickerV2();
                    OpenTrainBuilder(route.Id.Value, returnToInspectorRoute: true);
                }, ButtonKind.Primary);
            }
            AddPickerOption(panel, UiText.Bulldoze, () =>
            {
                CloseDemolitionPickerV2();
                ReviewDemolitionV2(name, () => _worldV2.RemoveRoute(route.Id), forceConfirm: true);
            }, ButtonKind.Danger);
        }

        private ScrollView OpenDemolitionPickerV2(string title)
        {
            CloseDemolitionPickerV2();
            _demolitionPickerV2 = XUi.Panel();
            _demolitionPickerV2.AddToClassList("x-inspector-picker");
            _demolitionPickerV2.Add(PanelKit.Header(XUi.Text(title, XUi.Title), CloseDemolitionPickerV2));
            var entries = PanelKit.Scroll("x-inspector-picker__scroll");
            _demolitionPickerV2.Add(entries);
            _hud.Add(_demolitionPickerV2);
            RefreshBuildingStylePicker();
            return entries;
        }

        private static void AddPickerOption(VisualElement list, string label, Action action, ButtonKind kind = ButtonKind.Secondary)
        {
            list.Add(XUi.Button(label, action, kind));
        }

        private void CloseDemolitionPickerV2()
        {
            if (_demolitionPickerV2 == null) return;
            _demolitionPickerV2.RemoveFromHierarchy();
            _demolitionPickerV2 = null;
            RefreshBuildingStylePicker();
        }

        private static string BuildingRemovalName(in BuildingEntity building) =>
            building.ExtensionKind == BuildingExtensionKind.None && building.Type == CellType.FarmField ? UiText.FarmField : UiText.InspectorBuildingName(building);

        private void ReviewBuildingRemovalV2(in BuildingEntity building)
        {
            var line = ReviewGuideV2(DemolitionOutlineV2);
            line.loop = true;
            Span<Vec2> corners = stackalloc Vec2[4];
            building.Footprint.GetCorners(corners);
            ReadOnlySpan<Vec2> outline = building.CustomPolygon == null ? corners : building.CustomPolygon;
            line.positionCount = outline.Length;
            for (int i = 0; i < outline.Length; i++)
            {
                var p = outline[i];
                line.SetPosition(i, new Vector3(p.X, _worldV2.City.Terrain.SampleHeight(p.X, p.Z) + .45f, p.Z));
            }
            var id = building.Id;
            string name = BuildingRemovalName(building);
            int count = _worldV2.City.Buildings.CountExtensions(id);
            ReviewDemolitionV2(count == 0 ? name : UiText.CampusRemove(name, count), () => _worldV2.RemoveBuilding(id), forceConfirm: count > 0);
        }

        private void ReviewRoadRemovalV2(in RoadEdge edge)
        {
            if (RoadBuilderV2.IsMapGateEdge(_worldV2.City.Roads, edge.Id))
            {
                ShowToast(UiText.MapGateProtected, ChipKind.Warning, UiIcon.Info);
                return;
            }
            ShowRemovalCurveV2(edge.Curve, Mathf.Max(0.8f, RoadProfile.Get(edge).RoadwayHalfWidth * 0.55f));
            var id = edge.Id;
            ReviewDemolitionV2(UiText.RoadKind(edge.Kind), () => TryBulldozeRoadV2(id), forceConfirm: true);
        }

        private void ReviewPartialRoadRemovalV2(in RoadEdge edge, float distA, float distB)
        {
            if (RoadBuilderV2.IsMapGateEdge(_worldV2.City.Roads, edge.Id))
            {
                ShowToast(UiText.MapGateProtected, ChipKind.Warning, UiIcon.Info);
                return;
            }
            RoadBuilderV2.ResolvePartialBulldozeSpan(edge.Length, distA, distB, out float startDist, out float endDist);
            bool fullEdge = startDist <= 1e-4f && endDist >= edge.Length - 1e-4f;
            if (fullEdge)
            {
                ReviewRoadRemovalV2(edge);
                return;
            }
            if (endDist - startDist < 1f)
            {
                CancelWorldGestureV2();
                return;
            }
            var sub = RoadBuilderV2.ExtractSubCurve(edge.Curve, edge.Length, startDist, endDist);
            ShowRemovalCurveV2(sub, Mathf.Max(0.8f, RoadProfile.Get(edge).RoadwayHalfWidth * 0.55f));
            var id = edge.Id;
            string label = UiText.DemolitionRoadSegmentReview(UiText.RoadKind(edge.Kind), endDist - startDist);
            ReviewDemolitionV2(label, () => TryBulldozeRoadSegmentV2(id, startDist, endDist), forceConfirm: true);
        }

        private void ShowRemovalCurveV2(in CubicBezier3D curve, float width = 0.45f)
        {
            var line = ReviewGuideV2(DemolitionOutlineV2);
            line.loop = false;
            line.widthMultiplier = width;
            line.positionCount = 24;
            for (int i = 0; i < line.positionCount; i++)
                line.SetPosition(i, RoadRibbonRenderer.Vector(curve.Evaluate(i / (float)(line.positionCount - 1))) + Vector3.up * .45f);
        }

        private void ReviewDemolitionV2(string name, Func<bool> remove, int refund = 0, bool forceConfirm = false)
        {
            _gestureToolV2 = _activeTool;
            if (_quickBuildV2 && !forceConfirm) { ConfirmDemolitionV2(remove); return; }
            ShowSiteReviewV2(UiText.DemolitionReview(name, refund), true, () => ConfirmDemolitionV2(remove), UiText.Bulldoze);
        }

        private void ConfirmDemolitionV2(Func<bool> remove)
        {
            if (!remove()) { ShowToast(UiText.InvalidDemolition, ChipKind.Warning, UiIcon.Info); return; }
            _audio?.PlayBulldoze();
            XCityHaptics.Bulldoze();
            CloseInspectorDemolitionV2();
            CloseInfoView();
            CancelWorldGestureV2();
            RefreshTopBarV2();
        }

        private void OnOutputSliderChangedV2(ChangeEvent<float> evt)
        {
            int snapped = UtilityCatalog.ClampOutput(Mathf.RoundToInt(evt.newValue / UtilityCatalog.OutputStep) * UtilityCatalog.OutputStep);
            if (!Mathf.Approximately(evt.newValue, snapped))
                _outputSliderV2.SetValueWithoutNotify(snapped);
            if (_worldV2 == null) return;
            var buildings = _worldV2.City.Buildings;
            if (buildings.TryGet(_inspectBuildingV2, out var b) && buildings.SetUtilityOutput(b.Id, snapped))
            {
                RefreshInspectorV2();
            }
        }

        private sealed class BridgeStylePickerV2
        {
            internal readonly XButton Header;
            private readonly XCityBootstrap _owner;
            private readonly Glass _popover;
            private readonly ScrollView _list;
            private readonly XButton[] _options;
            private readonly bool _allowAuto;
            private readonly Func<RoadBridgeStyle, string> _describe;
            private RoadBridgeStyle _selected;
            internal BridgeStylePickerV2(XCityBootstrap owner, ToolReview review, bool allowAuto,
                Action<RoadBridgeStyle> select, Func<RoadBridgeStyle, string> describe)
            {
                _owner = owner;
                _allowAuto = allowAuto;
                _describe = describe;
                Header = XUi.Button("", Toggle, ButtonKind.Secondary);
                Header.AddToClassList("x-bridge-picker__button");
                review.AddOptionRow().Add(Header);
                _popover = XUi.Panel();
                _popover.AddToClassList("x-bridge-picker__menu");
                _list = CreateHudVerticalScroll("x-bridge-picker__list");
                _popover.Add(_list);
                _popover.RegisterCallback<DetachFromPanelEvent>(_ =>
                    Header.text = UiText.BridgePickerHeading(_selected, false));
                Header.RegisterCallback<GeometryChangedEvent>(_ => LayoutMenu());
                owner._hud.RegisterCallback<GeometryChangedEvent>(_ => LayoutMenu());
                _options = new XButton[BridgeChangeStyles.Length + (allowAuto ? 1 : 0)];
                for (int i = 0; i < _options.Length; i++)
                {
                    var style = StyleAt(i);
                    var option = XUi.Button("", () =>
                    {
                        Close();
                        select(style);
                    }, ButtonKind.Secondary);
                    option.AddToClassList("x-bridge-picker__button");
                    _options[i] = option;
                    _list.Add(option);
                }
                Close();
            }

            internal void Update(RoadBridgeStyle selected, bool visible)
            {
                _selected = selected;
                SetShown(Header, visible);
                if (!visible) Close();
                else
                {
                    bool expanded = _owner.PopoverOpen(_popover);
                    Header.text = UiText.BridgePickerHeading(selected, expanded);
                    if (expanded) UpdateOptions();
                }
            }

            internal void Close()
            {
                if (_owner.PopoverOpen(_popover)) _owner.ClosePopover();
                Header.text = UiText.BridgePickerHeading(_selected, false);
            }

            private RoadBridgeStyle StyleAt(int index) => _allowAuto && index == 0
                ? RoadBridgeStyle.Automatic : BridgeChangeStyles[index - (_allowAuto ? 1 : 0)];

            private void Toggle()
            {
                if (_owner.PopoverOpen(_popover))
                {
                    Close();
                    return;
                }
                UpdateOptions();
                _owner.OpenPopover(_popover);
                Header.text = UiText.BridgePickerHeading(_selected, true);
                LayoutMenu();
                _list.scrollOffset = Vector2.zero;
            }

            private void LayoutMenu()
            {
                if (!_owner.PopoverOpen(_popover)) return;
                var hud = _owner._hud.worldBound;
                var anchor = Header.worldBound;
                var box = BuildPickerLayout.AnchoredMenuBounds(hud.width, hud.height,
                    anchor.x - hud.x, anchor.y - hud.y, anchor.width, anchor.height, _allowAuto ? 324f : 280f);
                _popover.style.left = box.Left;
                _popover.style.top = box.Top;
                _popover.style.width = box.Width;
                _popover.style.height = box.Height;
            }

            private void UpdateOptions()
            {
                for (int i = 0; i < _options.Length; i++)
                {
                    var style = StyleAt(i);
                    string rules = UiText.BridgeStyleSpanHint(style);
                    string detail = _describe(style);
                    if (rules.Length > 0) detail = detail.Length > 0 ? rules + " · " + detail : rules;
                    _options[i].text = UiText.BridgePickerOption(style, style == _selected, detail);
                    _options[i].EnableInClassList("x-button--active", style == _selected);
                }
            }
        }

        private void OpenBridgeChangeV2()
        {
            if (!_worldV2.City.Roads.TryGetEdge(_inspectRoadV2, out var edge) ||
                edge.Elevation != RoadElevationMode.Bridge) return;
            CancelWorldGestureV2();
            _bridgeChangeEdgeV2 = edge.Id;
            _bridgeChangeStyleV2 = edge.Bridge.Style;
            if (_bridgeChangeReviewV2 == null)
            {
                _bridgeChangeReviewV2 = new ToolReview(_hud, UiText.BridgeChangeConfirm, ConfirmBridgeChangeV2, CancelWorldGestureV2);
                _bridgeChangePickerV2 = new BridgeStylePickerV2(this, _bridgeChangeReviewV2, false, SelectBridgeChangeV2,
                    style => _bridgeChangeDetailsV2[Array.IndexOf(BridgeChangeStyles, style)]);
            }
            _bridgeCurrentStyleV2 = edge.Bridge.Style;
            for (int i = 0; i < BridgeChangeStyles.Length; i++)
            {
                var style = BridgeChangeStyles[i];
                var issue = style == _bridgeCurrentStyleV2 ? RoadBuildFailure.None :
                    _worldV2.City.Economy.QuoteBridgeChange(edge.Id, style, RoadBuildingObstacleV2, out _);
                _bridgeChangeDetailsV2[i] = style == _bridgeCurrentStyleV2 ? UiText.BridgeCurrentStyle :
                    issue == RoadBuildFailure.None ? "" : UiText.RoadFailure(issue, 0);
            }
            _bridgeChangePickerV2.Update(_bridgeChangeStyleV2, true);
            _bridgeChangeReviewV2.Show(UiText.BridgeChangePick, false);
        }

        private void SelectBridgeChangeV2(RoadBridgeStyle style)
        {
            ClearRoadGhostV2();
            _bridgeChangeStyleV2 = style;
            _bridgeChangePickerV2.Update(style, true);
            if (style == _bridgeCurrentStyleV2)
            {
                _bridgeChangeReviewV2.UpdateContent(UiText.BridgeCurrentStyle, false);
                return;
            }
            var issue = _worldV2.City.Economy.PreviewBridgeChange(_bridgeChangeEdgeV2, style, RoadBuildingObstacleV2,
                out int price, out var preview, out var replaced);
            string label = UiText.BridgeStyleName(style);
            if (preview != null)
            {
                ShowRoadGhostV2(preview, new Color(.62f, .84f, 1f), underground: false);
                _worldV2.SetBridgePreview(replaced);
                label += "\n" + UiText.BridgeChangePreview + " · " + UiText.BridgeChangeCost(price);
            }
            if (issue != RoadBuildFailure.None) label += "\n" + UiText.RoadFailure(issue, 0);
            _bridgeChangeReviewV2.UpdateContent(label, issue == RoadBuildFailure.None);
        }

        private void ConfirmBridgeChangeV2()
        {
            if (!_worldV2.City.Economy.TryChangeBridge(_bridgeChangeEdgeV2, _bridgeChangeStyleV2, RoadBuildingObstacleV2,
                out var undo, out var redo, out var issue))
            {
                ClearRoadGhostV2();
                _bridgeChangeReviewV2.UpdateContent(UiText.RoadFailure(issue, 0), false);
                return;
            }
            _worldV2.RememberChange(undo, redo);
            CancelWorldGestureV2();
            RefreshInspectorV2();
        }

        private void RefreshEntityControlsV2(V2.BuildingEntity b)
        {
            bool hasBuilding = b.Id.IsValid;
            var facts = V2.UtilitiesV2.Facts(b);
            var kind = UtilityCatalog.Kind(facts);
            bool utility = hasBuilding && !b.ParentBuildingId.IsValid && (kind != UtilityKind.None || CampusCatalog.TryGet(b.Model, out _));
            SetShown(_outputControlV2, utility);
            if (utility)
            {
                int output = UtilityCatalog.ClampOutput(UtilityCatalog.Output(facts));
                _outputSliderV2.SetValueWithoutNotify(output);
                if (_lastOutputLabelV2 != output)
                {
                    _lastOutputLabelV2 = output;
                    _outputValueV2.text = UiText.UtilityOutputValue(output);
                }
                _outputValueV2.EnableInClassList("x-inspector__output-value--high", output > UtilityCatalog.DefaultOutput);
                _outputValueV2.EnableInClassList("x-inspector__output-value--low", output < UtilityCatalog.DefaultOutput);
            }
            DistrictPolygon inspectedDistrict = default;
            bool hasDistrict = _inspectDistrictV2.IsValid &&
                _worldV2.City.Districts.TryGetSummary(_inspectDistrictV2, out inspectedDistrict);
            SetShown(_districtPoliciesControlV2, hasDistrict);
            if (hasDistrict)
            {
                _districtBrushToggleV2?.EnableInClassList("x-button--active", _activeTool == BuildTool.District && !_eraseDistrictV2);
                _districtEraseToggleV2?.EnableInClassList("x-button--active", _activeTool == BuildTool.District && _eraseDistrictV2);
                for (int c = 0; c < DistrictSwatchCount; c++)
                {
                    bool selectedColor = inspectedDistrict.ColorIndex == c;
                    Color border = selectedColor ? Color.white : new Color(1f, 1f, 1f, 0.2f);
                    var sw = _districtColorSwatchesV2[c];
                    sw.style.borderTopColor = sw.style.borderBottomColor = sw.style.borderLeftColor = sw.style.borderRightColor = border;
                }
                for (int i = 0; i < DistrictSpecializations.Length; i++)
                {
                    bool activeSpec = inspectedDistrict.Specialization == DistrictSpecializations[i];
                    _districtSpecChipsV2[i].EnableInClassList("x-button--active", activeSpec);
                }
                for (int i = 0; i < InspectorDistrictPolicies.Length; i++)
                {
                    bool active = (inspectedDistrict.PolicyFlags & (uint)InspectorDistrictPolicies[i]) != 0;
                    _districtPolicyChipsV2[i].EnableInClassList("x-button--active", active);
                }
            }
            SyncRoadEditWithInspectorV2();
            bool hasBridge = _worldV2.City.Roads.TryGetEdge(_inspectRoadV2, out var selectedRoad) &&
                selectedRoad.Elevation == RoadElevationMode.Bridge;
            SetShown(_bridgeChangeControlV2, hasBridge);
            if (_bridgeChangeEdgeV2.IsValid && (_bridgeChangeEdgeV2 != _inspectRoadV2 || !hasBridge))
            {
                ClearRoadGhostV2();
                _bridgeChangeReviewV2?.Hide();
                _bridgeChangePickerV2?.Close();
                _bridgeChangeEdgeV2 = default;
            }
            SetShown(_signalControlV2, _inspectRoadV2.IsValid &&
                _worldV2.City.Economy.QuoteTrafficLight(_inspectSignalNodeV2, out _));
            bool hasTarget = hasBuilding || _inspectRoadV2.IsValid || _inspectZoneV2.IsValid ||
                _inspectDistrictV2.IsValid || _inspectBusStopV2.Value.IsValid;
            SetShown(_focusControlV2, hasBuilding || _inspectRoadV2.IsValid || _inspectZoneV2.IsValid);
            SetShown(_buildingResidentsButton, hasBuilding && (b.Type == CellType.Residential ||
                _worldV2.City.Economy.Assignments.TryGetCapacity(b.Id, out _, out _, out _)));
            SetShown(_pinControlV2, hasTarget && !_inspectDistrictV2.IsValid && !_inspectBusStopV2.Value.IsValid);

            RefreshInspectorUpgradesV2(hasBuilding, b);

            bool hasRoute = false;
            if (hasBuilding || _inspectBusStopV2.Value.IsValid)
                foreach (var route in _worldV2.City.Transit.Routes)
                    if (InspectedRouteV2(route)) { hasRoute = true; break; }
            SetShown(_showRoutesV2, hasRoute);

            V2.EntityId trafficRouteEdge = _inspectRoadV2.IsValid
                ? _inspectRoadV2
                : (hasBuilding ? b.Access.EdgeId : default);
            SetShown(_trafficRoutesControlV2, trafficRouteEdge.IsValid);
            if (_trafficRoutesActiveV2 && _worldV2.Overlay != CityOverlayMode.TrafficRoutes)
                ClearTrafficRoutesV2();
            if (trafficRouteEdge.IsValid)
            {
                bool trafficRoutesOn = _trafficRoutesActiveV2 &&
                    _trafficRoutesEdgeV2 == trafficRouteEdge &&
                    _worldV2.Overlay == CityOverlayMode.TrafficRoutes;
                _trafficRoutesControlV2.EnableInClassList("x-button--active", trafficRoutesOn);
                if (trafficRoutesOn) ShowTrafficRoutesForEdgeV2(trafficRouteEdge);
            }
            if (hasTarget)
                _pinControlV2.text = _pinnedV2 == default ? UiText.InspectorPin :
                    _pinnedV2 != SelectedTargetV2 || _worldV2.Overlay != CityOverlayMode.None ? UiText.InspectorBack : UiText.InspectorUnpin;
            string diagnosis = "";
            _diagnosisOverlayV2 = CityOverlayMode.None;
            int hour = _worldV2.City.Economy.Hour;
            int water = UtilityCatalog.WaterDemandM3h(facts, hour);
            if (hasBuilding && b.NetworkId == 0 &&
                _worldV2.City.Roads.TryGetEdge(b.Access.EdgeId, out var accessRoad) &&
                (accessRoad.EditFlags & RoadEditFlags.DetachedAccess) != 0)
                (diagnosis, _diagnosisOverlayV2) = (UiText.DetachedAccessWaiting, CityOverlayMode.Traffic);
            else if (hasBuilding && V2.BuildingManagerV2.NeedsRoad(b.Model) && !b.ParentBuildingId.IsValid && b.NetworkId == 0)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingRoad, CityOverlayMode.Traffic);
            else if (hasBuilding && UtilityCatalog.PowerDemandKw(facts, hour) > 0 && !b.Powered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingPower, CityOverlayMode.Power);
            else if (hasBuilding && b.DirtyWater)
                (diagnosis, _diagnosisOverlayV2) = (UiText.UtilityDiagnosis(UtilityIssue.PollutedWater), CityOverlayMode.Water);
            else if (hasBuilding && water > 0 && !b.Watered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingWater, CityOverlayMode.Water);
            else if (hasBuilding && UtilityCatalog.SewageDemandM3h(facts, water) > 0 && !b.Sewered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingSewage, CityOverlayMode.Water);
            else if (_worldV2.City.Economy.Traffic.IsEdgeJammed(_inspectRoadV2))
                (diagnosis, _diagnosisOverlayV2) = (UiText.StatsMetrics[3], CityOverlayMode.Traffic);
            SetShown(_diagnosisControlV2, diagnosis.Length != 0);
            if (diagnosis.Length != 0) _diagnosisControlV2.text = diagnosis;
        }

        private void ReviewResidentialUpgradeV2()
        {
            var economy = _worldV2.City.Economy;
            var id = _inspectBuildingV2;
            var issue = economy.QuoteResidentialUpgrade(id, out byte level, out int cost, out int residents);
            ShowSiteReviewV2(UiText.ResidentialUpgradeQuote(level, cost, residents, issue), issue == ResidentialUpgradeIssue.None,
                () =>
                {
                    if (!economy.TryUpgradeResidential(id, level, out var undo, out var redo))
                    {
                        ReviewResidentialUpgradeV2();
                        return;
                    }
                    _worldV2.RememberChange(undo, redo);
                    CancelWorldGestureV2();
                    _audio?.PlayUpgrade();
                    XCityHaptics.Build();
                    RefreshInspectorV2();
                }, UiText.ResidentialUpgradeAction);
        }

        private void ApplyInspectorUpgradeV2(V2.EntityId id, V2.BuildingUpgradeFlags flag, int cost)
        {
            if (_worldV2.City.Economy.TryApplyInPlaceUpgrade(id, flag, cost, out var undo, out var redo))
            {
                _worldV2.RememberChange(undo, redo);
                _audio?.PlayUpgrade();
                XCityHaptics.Build();
            }
            else
            {
                ShowToast(UiText.CampusFunds, ChipKind.Warning, UiIcon.Info);
            }
            RefreshInspectorV2();
            RefreshTopBarV2();
        }

        private void UpgradeInspectedRailStationV2()
        {
            if (_worldV2 == null || !_inspectBuildingV2.IsValid) return;
            if (_worldV2.City.Economy.TryUpgradeRailStation(_inspectBuildingV2, out var undo, out var redo, out var issue))
            {
                _worldV2.RememberChange(undo, redo);
                _audio?.PlayUpgrade();
                XCityHaptics.Build();
                ShowToast(UiText.RailStationUpgraded, ChipKind.Good, UiIcon.Info);
                RefreshInspectorV2();
                RefreshTopBarV2();
                RefreshHUD();
            }
            else
            {
                ShowToast(UiText.RailStationUpgradeIssueReason(issue), ChipKind.Warning, UiIcon.Info);
                RefreshInspectorV2();
            }
        }
    }
}
