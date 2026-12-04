using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private enum InspectorAction { None, Power, Water, Garbage, Traffic, Delivery, Road, EditRoad, Output, Focus, Logistics }

        private readonly struct InspectorTarget
        {
            internal readonly Vector2Int Point;
            internal readonly CellType Type;
            internal readonly BuildingModel Model;
            internal readonly bool Upper, Traffic;

            internal InspectorTarget(Vector2Int point, CityCell cell, bool upper, bool traffic)
            {
                Point = point;
                Type = cell.Type;
                Model = cell.Model;
                Upper = upper;
                Traffic = traffic;
            }
        }

        private InspectorTarget? _infoPin;
        private (InspectorTarget Target, CityOverlayMode Overlay, Vector3 Center, float Distance, float Pitch, float Yaw,
            float Height, int TrafficHeading, InspectorGroup Groups, bool Upgrades, float ScrollOffset)? _infoReturn;
        private (Vector2Int Point, bool Upper, bool Traffic)? _infoFooterTarget;
        private (InspectorTarget Target, CityOverlayMode Overlay)? _infoRoadEditReturn;
        private RectTransform _infoDiagnosis, _infoMoreActions;
        private Text _infoDiagnosisText, _infoDiagnosisCaption, _infoPinCaption, _infoPrimaryCaption;
        private Button _infoDiagnosisButton, _infoPinButton, _infoPrimaryButton, _infoMoreButton, _infoMoreFocus;
        private InspectorAction _infoDiagnosisAction, _infoPrimaryAction;

        private void RefreshInspectorDiagnosis(bool inspecting, int x, int z, int anchor, CityCell cell,
            BuildingInspection diagnosis)
        {
            var parent = _trafficRoad >= 0 ? _trafficContent : _infoModularContent;
            if (_infoDiagnosis.parent != parent)
            {
                _infoDiagnosis.SetParent(parent, false);
                _infoDiagnosis.SetAsFirstSibling();
            }
            var (message, action) = inspecting ? DiagnoseInspectorTarget(x, z, anchor, cell, diagnosis) :
                ("", InspectorAction.None);
            _infoDiagnosis.gameObject.SetActive(message.Length > 0);
            _infoDiagnosisText.text = message;
            _infoDiagnosisAction = action;
            bool currentOverlay = action switch
            {
                InspectorAction.Power => _overlays.Mode == CityOverlayMode.Power,
                InspectorAction.Water => _overlays.Mode == CityOverlayMode.Water,
                InspectorAction.Garbage => _overlays.Mode == CityOverlayMode.Garbage,
                _ => false
            };
            _infoDiagnosisButton.gameObject.SetActive(action != InspectorAction.None && !currentOverlay);
            _infoDiagnosisButton.interactable = action switch
            {
                InspectorAction.Road or InspectorAction.EditRoad => CanSwitchInspectorTool,
                _ => true
            };
            _infoDiagnosisCaption.text = InspectorActionCaption(action);
        }

        private (string Message, InspectorAction Action) DiagnoseInspectorTarget(
            int x, int z, int anchor, CityCell cell, BuildingInspection diagnosis)
        {
            if (cell.Type == CellType.Road)
            {
                if (_city.TrafficResultsPending ||
                    (_trafficRoad >= 0 && _shownTrafficStatus == TrafficInspectionStatus.Updating))
                    return (UiText.TrafficUpdating, InspectorAction.None);
                int load = _city.GetTrafficLoad(x, z);
                if (load > CitySimulation.JammedRoadLoad)
                    return (UiText.InspectorRoadJam(load), _overlays.Mode != CityOverlayMode.Traffic || _trafficRoad < 0
                        ? InspectorAction.Traffic :
                        _inspectedOverpassUpper && !cell.IsBridge ? InspectorAction.None : InspectorAction.EditRoad);
                return ("", InspectorAction.None);
            }

            UtilityKind kind = UtilityCatalog.Kind(cell);
            if (kind != UtilityKind.None)
            {
                UtilityIssue issue = _city.GetUtilityReport(x, z).Issue;
                InspectorAction action = issue switch
                {
                    UtilityIssue.Road => InspectorAction.Road,
                    UtilityIssue.Power => InspectorAction.Power,
                    UtilityIssue.Capacity when UtilityCatalog.Output(cell) < UtilityCatalog.MaxOutput => InspectorAction.Output,
                    UtilityIssue.Capacity => kind switch
                    {
                        UtilityKind.Power => InspectorAction.Power,
                        UtilityKind.Garbage => InspectorAction.Garbage,
                        _ => InspectorAction.Water
                    },
                    UtilityIssue.Intake or UtilityIssue.PollutedWater => InspectorAction.Water,
                    _ => InspectorAction.None
                };
                return (UiText.UtilityDiagnosis(issue), action);
            }

            if (diagnosis.Blocker == GrowthBlocker.Road ||
                _city.GetZoneStatus(x, z) is ZoneStatus.NeedsRoad or ZoneStatus.DevelopedWithoutRoad)
                return (UiText.UtilityDiagnosis(UtilityIssue.Road), InspectorAction.Road);

            var demand = _city.GetCellUtilityDemand(x, z);
            if (demand.PowerKw > 0 && !_city.HasPowerSupply(x, z))
                return (UtilityShortageAt(x, z, UtilityKind.Power), InspectorAction.Power);
            if (demand.WaterM3h > 0 && _city.HasDirtyWater(x, z))
                return (UiText.UtilityDiagnosis(UtilityIssue.PollutedWater), InspectorAction.Water);
            if (demand.WaterM3h > 0 && !_city.HasWater(x, z))
                return (UtilityShortageAt(x, z, UtilityKind.Water), InspectorAction.Water);
            if (demand.SewageM3h > 0 && !_city.HasSewage(x, z))
                return (UtilityShortageAt(x, z, UtilityKind.Sewage), InspectorAction.Water);
            if (diagnosis.Blocker == GrowthBlocker.Garbage)
                return (UiText.InspectionMissingGarbage, InspectorAction.Garbage);

            if (_city.TryGetFarmDeliveryEndpoint(anchor, out bool warehouse))
            {
                FarmDeliveryStatus status = _city.ReadFarmDelivery(anchor, warehouse, null, out int units);
                if (status is FarmDeliveryStatus.Updating or FarmDeliveryStatus.NoResult)
                    return (UiText.FarmDeliveryState(status, warehouse), InspectorAction.None);
                if (warehouse && cell.Model == BuildingModel.FarmWarehouse &&
                    _city.GetFarmWarehouseReport(anchor).Stock >= CitySimulation.FarmStockCapacity)
                    return (UiText.FarmWarehouseFull, InspectorAction.Delivery);
                if (!warehouse && status == FarmDeliveryStatus.NoRoute)
                    return (UiText.InspectorMarketNoRoute, InspectorAction.Delivery);
                if (status is FarmDeliveryStatus.WarehouseEmpty or FarmDeliveryStatus.NoRoute or FarmDeliveryStatus.NoDeliveries)
                    return (UiText.FarmDeliveryState(status, warehouse), InspectorAction.Delivery);
                if (!warehouse && units < CitySimulation.FarmMarketDemand)
                    return (UiText.InspectorMarketShortage(units), InspectorAction.Delivery);
            }
            else if (CitySimulation.IsFarm(cell.Model))
            {
                FarmDeliveryIssue issue = _city.GetFarmReport(x, z).Issue;
                if (issue != FarmDeliveryIssue.None)
                    return (UiText.FarmIntakeStatus(issue), issue switch
                    {
                        FarmDeliveryIssue.NoRoad => InspectorAction.Road,
                        FarmDeliveryIssue.NoPower => InspectorAction.Power,
                        _ => InspectorAction.Logistics
                    });
            }

            if (!_city.TrafficResultsPending)
            {
                if (cell.Type == CellType.Commercial && _city.NeedsCargoDelivery(x, z))
                    return (UiText.InspectorCargoShortage, InspectorAction.Logistics);
                if (cell.Type == CellType.Industrial && _city.CannotShipCargo(x, z) && _city.IndustrialGateExports == 0)
                    return (UiText.InspectorCargoBlocked, InspectorAction.Logistics);

                int load = cell.Type is CellType.Residential or CellType.Commercial or CellType.Industrial
                    ? _city.GetTrafficLoad(x, z) : 0;
                if (load > CitySimulation.JammedRoadLoad)
                    return (UiText.InspectorNearbyJam(load), InspectorAction.Traffic);
            }
            return ("", InspectorAction.None);
        }

        private string UtilityShortageAt(int x, int z, UtilityKind kind) =>
            UiText.UtilityNetworkShortage(kind, _city.HasSupplierOnNetwork(x, z, kind));

        private bool CanSwitchInspectorTool => _pendingBuild == PendingBuild.None && !_buildViewOnly;

        private void CloseInspectorMore()
        {
            _infoMoreActions.gameObject.SetActive(false);
            ResetInfoDemolition();
        }

        private InspectorTarget ReadInspectorTarget(Vector2Int point)
        {
            int anchor = _city.BuildingAnchorIndex(point.x, point.y);
            var normalized = new Vector2Int(anchor / GridSize, anchor % GridSize);
            return new InspectorTarget(normalized, _city.GetCell(normalized.x, normalized.y), _inspectedOverpassUpper, _trafficRoad >= 0);
        }

        private bool InspectorTargetExists(InspectorTarget target)
        {
            int x = target.Point.x, z = target.Point.y;
            CityCell cell = _city.GetCell(x, z);
            return cell.Type == target.Type && (cell.Model == target.Model ||
                cell.Type is CellType.Residential or CellType.Commercial or CellType.Industrial) &&
                _city.BuildingAnchorIndex(x, z) == CitySimulation.CellIndex(x, z) &&
                (!target.Upper || cell.IsBridge || cell.OverpassAxis != RoadConnections.None ||
                    _city.TryGetAvenueOverpassProfile(x, z, out _));
        }

        private void ShowInspectorTarget(InspectorTarget target)
        {
            if (target.Traffic && _overlays.Mode == CityOverlayMode.Traffic)
                SelectTrafficRoad(target.Point, target.Upper);
            else
            {
                ClearTrafficRoad();
                _inspectedCell = target.Point;
                _inspectedOverpassUpper = target.Upper;
            }
        }

        private void RememberInspectorTarget(Vector2Int point)
        {
            _infoReturn ??= (ReadInspectorTarget(point), _overlays.Mode, _camTarget, _camDistance, _camPitch, _camYaw,
                _cameraHeightOffset, _trafficHeading, _infoExpandedGroups, _infoUpgradeSection.gameObject.activeSelf,
                _infoScroll.content.anchoredPosition.y);
        }

        private void CloseRoadEditPanel()
        {
            var previous = _infoRoadEditReturn;
            CloseRoadEdit();
            if (!previous.HasValue) return;
            SelectTool(BuildTool.Pan);
            ApplyMapOverlay(previous.Value.Overlay);
            if (InspectorTargetExists(previous.Value.Target)) ShowInspectorTarget(previous.Value.Target);
            RefreshHUD();
        }

        private static string InspectorActionCaption(InspectorAction action) => action switch
        {
            InspectorAction.Power => UiText.InspectorViewPower,
            InspectorAction.Water => UiText.InspectorViewWater,
            InspectorAction.Garbage => UiText.InspectorViewGarbage,
            InspectorAction.Traffic => UiText.InspectorViewTraffic,
            InspectorAction.Delivery => UiText.ViewFarmDelivery,
            InspectorAction.Road => UiText.InspectorBuildRoad,
            InspectorAction.EditRoad => UiText.RoadEdit,
            InspectorAction.Output => UiText.InspectorAdjustOutput,
            InspectorAction.Focus => UiText.FocusInspectedCell,
            InspectorAction.Logistics => UiText.LogisticsTab,
            _ => ""
        };
    }
}
