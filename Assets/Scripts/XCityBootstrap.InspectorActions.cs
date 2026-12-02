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

        private void SetupInspectorDiagnosis()
        {
            _infoDiagnosis = CreateInspectorContent(_infoModularContent, "InspectorDiagnosis");
            CreateUiSectionHeader(_infoDiagnosis, UiText.InspectorMainIssue);
            _infoDiagnosisText = AddInspectorText(_infoDiagnosis);
            _infoDiagnosisText.color = UiTheme.Warning;
            _infoDiagnosisButton = CreateUiSecondaryButton(_infoDiagnosis, "", () => RunInspectorAction(_infoDiagnosisAction));
            _infoDiagnosisCaption = UiButtonCaption(_infoDiagnosisButton);
            _infoDiagnosis.gameObject.SetActive(false);
        }

        private void SetupInspectorFooter(RectTransform row)
        {
            _infoPinButton = CreateUiSecondaryButton(row, "", ToggleInspectorPinOrBack);
            _infoPinCaption = UiButtonCaption(_infoPinButton);
            _infoMoreButton = CreateUiSecondaryButton(row, UiText.InspectorMore, ToggleInspectorMore);
            _infoPrimaryButton = CreateUiPrimaryButton(row, "", () => RunInspectorAction(_infoPrimaryAction));
            _infoPrimaryCaption = UiButtonCaption(_infoPrimaryButton);
            _infoPrimaryButton.GetComponent<LayoutElement>().flexibleWidth = 2f;

            float bottom = InfoActionMargin + UiTheme.MinTouch + UiTheme.SpaceSmall;
            _infoMoreActions = BuildRect(_infoPanel, "InspectorMoreActions", Vector2.zero, Vector2.right,
                new Vector2(InfoActionMargin, bottom),
                new Vector2(-InfoActionMargin, bottom + 2 * UiTheme.MinTouch + UiTheme.SpaceSmall));
            var layout = _infoMoreActions.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = UiTheme.SpaceSmall;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            _infoMoreFocus = AddInfoAction(_infoMoreActions, "FocusCell", UiIcon.Eye, UiText.FocusInspectedCell, UiTheme.HudInset, out _, out _);
            _infoMoreFocus.onClick.AddListener(() =>
            {
                CloseInspectorMore();
                FocusInspectedCell();
            });
            _infoDemolish = AddInfoAction(_infoMoreActions, "DemolishCell", UiIcon.Delete, UiText.Bulldoze, InfoDemolitionTint,
                out _infoDemolishLabel, out _infoDemolishIcon);
            _infoDemolishIcon.color = UiTheme.AlertText;
            _infoDemolish.onClick.AddListener(DemolishInspectedCell);
            _infoMoreActions.gameObject.SetActive(false);
        }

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

        private void RefreshInspectorFooter(bool show, Vector2Int point, CityCell cell, bool utility, bool delivery, bool demolish)
        {
            var target = show ? (point, _inspectedOverpassUpper, _trafficRoad >= 0) : ((Vector2Int, bool, bool)?)null;
            if (_infoFooterTarget != target)
            {
                CloseInspectorMore();
                _infoFooterTarget = target;
            }

            bool back = _infoReturn.HasValue && ViewingMap;
            _infoActions.SetActive(show || back);
            _infoPinButton.gameObject.SetActive(show || back);
            _infoPinCaption.text = back ? UiText.InspectorBack : _infoPin.HasValue ? UiText.InspectorUnpin : UiText.InspectorPin;
            _infoPrimaryButton.gameObject.SetActive(show);
            _infoDemolish.gameObject.SetActive(demolish);
            if (!show)
            {
                _infoMoreButton.gameObject.SetActive(false);
                return;
            }

            bool canEditRoad = cell.Type == CellType.Road && (!_inspectedOverpassUpper || cell.IsBridge);
            _infoPrimaryAction = delivery ? InspectorAction.Delivery : utility ? InspectorAction.Output :
                canEditRoad ? InspectorAction.EditRoad : InspectorAction.Focus;
            _infoPrimaryCaption.text = InspectorActionCaption(_infoPrimaryAction);
            _infoPrimaryButton.interactable = _infoPrimaryAction != InspectorAction.EditRoad || CanSwitchInspectorTool;
            bool moreFocus = _infoPrimaryAction != InspectorAction.Focus;
            _infoMoreFocus.gameObject.SetActive(moreFocus);
            _infoMoreButton.gameObject.SetActive(moreFocus || demolish);
            if (_infoMoreActions.gameObject.activeSelf && !moreFocus && !demolish) CloseInspectorMore();
            float top = _infoMoreActions.offsetMin.y + UiTheme.MinTouch +
                (moreFocus && demolish ? UiTheme.MinTouch + UiTheme.SpaceSmall : 0f);
            if (_infoMoreActions.offsetMax.y != top)
                _infoMoreActions.offsetMax = new Vector2(-InfoActionMargin, top);
        }

        private void ToggleInspectorMore()
        {
            if (_infoMoreActions.gameObject.activeSelf) CloseInspectorMore();
            else _infoMoreActions.gameObject.SetActive(true);
        }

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

        private void ToggleInspectorPinOrBack()
        {
            if (_farmDeliveryInspection.IsOpen)
            {
                CloseInfoView();
                return;
            }
            if (_infoReturn.HasValue)
            {
                ReturnToInspectorTarget();
                return;
            }
            if (!TryGetInfoActionCell(out var point)) return;
            _infoPin = _infoPin.HasValue ? null : ReadInspectorTarget(point);
            RefreshHUD();
        }

        private void RestorePinnedInspectorTarget()
        {
            if (!_infoPin.HasValue) return;
            var pin = _infoPin.Value;
            if (!InspectorTargetExists(pin))
            {
                _infoPin = null;
                if (_inspectedCell == pin.Point) _inspectedCell = null;
                if (_trafficRoad == CitySimulation.CellIndex(pin.Point.x, pin.Point.y)) ClearTrafficRoad();
                ShowToast(UiText.InspectorPinRemoved, UiTheme.Warning, UiIcon.Info);
            }
            else if (ViewingMap && !_infoReturn.HasValue)
                ShowInspectorTarget(pin);
        }

        private void OpenOverlayFromInspector(CityOverlayMode mode)
        {
            if (!TryGetInfoActionCell(out var point)) return;
            RememberInspectorTarget(point);
            CloseInspectorMore();
            ApplyMapOverlay(mode);
            if (mode == CityOverlayMode.Traffic && _city.GetCell(point.x, point.y).Type == CellType.Road)
                SelectTrafficRoad(point, _inspectedOverpassUpper);
            RefreshHUD();
        }

        private void RememberInspectorTarget(Vector2Int point)
        {
            _infoReturn ??= (ReadInspectorTarget(point), _overlays.Mode, _camTarget, _camDistance, _camPitch, _camYaw,
                _cameraHeightOffset, _trafficHeading, _infoExpandedGroups, _infoUpgradeSection.gameObject.activeSelf,
                _infoScroll.content.anchoredPosition.y);
        }

        private void ReturnToInspectorTarget()
        {
            if (!_infoReturn.HasValue) return;
            var previous = _infoReturn.Value;
            _infoReturn = null;
            CloseInspectorMore();
            ClearTrafficRoad();
            _inspectedCell = null;
            ApplyMapOverlay(previous.Overlay);
            bool restoreTarget = InspectorTargetExists(previous.Target);
            if (restoreTarget)
            {
                ShowInspectorTarget(previous.Target);
                if (_trafficRoad >= 0) _trafficHeading = previous.TrafficHeading;
                else
                {
                    _infoCell = previous.Target.Point;
                    _infoExpandedGroups = previous.Groups;
                    _infoModularSignature = null;
                    if (_infoUpgradeSection.gameObject.activeSelf != previous.Upgrades) _infoUpgradeToggle.onClick.Invoke();
                }
                if (_infoFocus != null)
                {
                    StopCoroutine(_infoFocus);
                    _infoFocus = null;
                }
                ClearFollow();
                StopCameraInertia();
                _camTarget = previous.Center;
                _camDistance = previous.Distance;
                _camPitch = previous.Pitch;
                _camYaw = previous.Yaw;
                _cameraHeightOffset = previous.Height;
                UpdateCameraTransform();
            }
            else if (!_infoPin.HasValue)
                ShowToast(UiText.InspectorPinRemoved, UiTheme.Warning, UiIcon.Info);
            RefreshHUD();
            if (restoreTarget)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_infoScroll.content);
                RestoreInspectorScrollOffset(previous.ScrollOffset);
            }
        }

        private void RunInspectorAction(InspectorAction action)
        {
            if (!TryGetInfoActionCell(out var point)) return;
            CloseInspectorMore();
            switch (action)
            {
                case InspectorAction.Power: OpenOverlayFromInspector(CityOverlayMode.Power); break;
                case InspectorAction.Water: OpenOverlayFromInspector(CityOverlayMode.Water); break;
                case InspectorAction.Garbage: OpenOverlayFromInspector(CityOverlayMode.Garbage); break;
                case InspectorAction.Traffic: OpenOverlayFromInspector(CityOverlayMode.Traffic); break;
                case InspectorAction.Delivery: OpenFarmDeliveryInspector(); break;
                case InspectorAction.Output:
                    if (!_infoUpgradeSection.gameObject.activeSelf) _infoUpgradeToggle.onClick.Invoke();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_infoModularContent);
                    _infoScroll.StopMovement();
                    var controls = (RectTransform)_infoUtilityControls.transform;
                    float overflow = _infoModularContent.rect.height - _infoViewport.rect.height;
                    float center = _infoModularContent.InverseTransformPoint(controls.position).y;
                    _infoScroll.verticalNormalizedPosition = overflow <= 0 ? 1f :
                        1f - Mathf.Clamp01((-center - controls.rect.height * .5f) / overflow);
                    break;
                case InspectorAction.Focus: FocusInspectedCell(); break;
                case InspectorAction.Logistics: OpenLogisticsReport(); break;
                case InspectorAction.Road when CanSwitchInspectorTool:
                    _activeRoadType = RoadType.Street;
                    ApplyMapOverlay(CityOverlayMode.None);
                    SelectTool(BuildTool.Road);
                    break;
                case InspectorAction.EditRoad when CanSwitchInspectorTool:
                    if (_inspectedOverpassUpper && !_city.GetCell(point.x, point.y).IsBridge) return;
                    var previous = (ReadInspectorTarget(point), _overlays.Mode);
                    ApplyMapOverlay(CityOverlayMode.None);
                    SelectTool(BuildTool.RoadEdit);
                    _infoRoadEditReturn = previous;
                    _roadEditStroke.Visit(_city, CitySimulation.CellIndex(point.x, point.y));
                    EndRoadEditSweep();
                    break;
            }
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
