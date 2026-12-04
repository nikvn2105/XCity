using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {

        private (V2.EntityId Building, V2.EntityId Road, V2.EntityId Zone) _pinnedV2;
        private (V2.EntityId Building, V2.EntityId Road, V2.EntityId Zone) SelectedTargetV2
        {
            get => (_inspectBuildingV2, _inspectRoadV2, _inspectZoneV2);
            set => (_inspectBuildingV2, _inspectRoadV2, _inspectZoneV2) = value;
        }
        private bool _confirmRemovalV2;
        private Button _pinControlV2, _demolishControlV2, _diagnosisControlV2, _lessOutputV2, _moreOutputV2, _moduleV2;
        private CityOverlayMode _diagnosisOverlayV2;

        private void SetupEntityControlsV2(RectTransform content)
        {
            _diagnosisControlV2 = CreateUiSecondaryButton(content, "", () =>
            {
                if (_worldV2 == null || _diagnosisOverlayV2 == CityOverlayMode.None) return;
                _pinnedV2 = SelectedTargetV2;
                ApplyMapOverlay(_diagnosisOverlayV2);
                FocusEntityV2();
                RefreshInspectorV2();
            });
            _lessOutputV2 = CreateUiSecondaryButton(content, "", () => AdjustOutputV2(-UtilityCatalog.OutputStep));
            _moreOutputV2 = CreateUiSecondaryButton(content, "", () => AdjustOutputV2(UtilityCatalog.OutputStep));
            _moduleV2 = CreateUiSecondaryButton(content, "", () =>
            {
                if (_worldV2.City.Buildings.InstallUtilityModule(_inspectBuildingV2)) _cityDirty = true;
                RefreshInspectorV2();
            });
            CreateUiSecondaryButton(content, UiText.FocusInspectedCell, FocusEntityV2);
            _demolishControlV2 = CreateUiSecondaryButton(content, UiText.Bulldoze, RemoveInspectedV2);
            _pinControlV2 = DistrictButton(_infoPanel, UiText.InspectorPin, TogglePinV2);
            Place((RectTransform)_pinControlV2.transform, Vector2.zero, Vector2.right,
                new Vector2(12,10), new Vector2(-12,10 + UiTheme.MinTouch));
        }

        private void TogglePinV2()
        {
            if (_pinnedV2 == default) _pinnedV2 = SelectedTargetV2;
            else if (_pinnedV2 != SelectedTargetV2 || _worldV2.Overlay != CityOverlayMode.None)
            {
                SelectedTargetV2 = _pinnedV2;
                ApplyMapOverlay(CityOverlayMode.None);
                FocusEntityV2();
            }
            else _pinnedV2 = default;
            _confirmRemovalV2 = false;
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

        private void RemoveInspectedV2()
        {
            if (!_confirmRemovalV2) { _confirmRemovalV2 = true; RefreshInspectorV2(); return; }
            var city = _worldV2.City;
            bool removed = false;
            if (_inspectBuildingV2.IsValid) removed = city.Buildings.RemoveBuilding(_inspectBuildingV2);
            else if (_inspectRoadV2.IsValid && city.Roads.RemoveEdge(_inspectRoadV2))
            {
                city.Zones.SyncWithRoadNetwork();
                removed = true;
            }
            if (removed) { _cityDirty = true; CloseInfoView(); }
            else
            {
                _confirmRemovalV2 = false;
                ShowToast(UiText.RemoveExtensionFirst, UiTheme.Warning, UiIcon.Info);
                RefreshInspectorV2();
            }
        }

        private void AdjustOutputV2(int change)
        {
            var buildings = _worldV2.City.Buildings;
            if (buildings.TryGet(_inspectBuildingV2, out var b) && buildings.SetUtilityOutput(b.Id,
                UtilityCatalog.Output(V2.UtilitiesV2.Facts(b)) + change)) _cityDirty = true;
            RefreshInspectorV2();
        }

        private void RefreshEntityControlsV2(V2.BuildingEntity b)
        {
            bool hasBuilding = b.Id.IsValid;
            var facts = V2.UtilitiesV2.Facts(b);
            var kind = UtilityCatalog.Kind(facts);
            bool utility = hasBuilding && kind != UtilityKind.None;
            _lessOutputV2.gameObject.SetActive(utility);
            _moreOutputV2.gameObject.SetActive(utility);
            if (utility)
            {
                int output = UtilityCatalog.Output(facts);
                UiButtonCaption(_lessOutputV2).text = UiText.UtilityOutputChange(output, false);
                UiButtonCaption(_moreOutputV2).text = UiText.UtilityOutputChange(output, true);
                _lessOutputV2.interactable = output > UtilityCatalog.MinOutput;
                _moreOutputV2.interactable = output < UtilityCatalog.MaxOutput;
            }
            int price = UtilityCatalog.ModuleCost(b.Model);
            _moduleV2.gameObject.SetActive(utility && price != 0);
            if (utility && price != 0)
            {
                UiButtonCaption(_moduleV2).text = b.HasUtilityModule ? UiText.UtilityModuleInstalled : UiText.UtilityModulePurchase(b.Model, price);
                _moduleV2.interactable = !b.HasUtilityModule && _worldV2.City.Economy.Money >= price;
            }
            _demolishControlV2.gameObject.SetActive(hasBuilding || _inspectRoadV2.IsValid);
            UiButtonCaption(_demolishControlV2).text = _confirmRemovalV2 ? UiText.BusConfirmDelete : UiText.Bulldoze;
            UiButtonCaption(_pinControlV2).text = _pinnedV2 == default ? UiText.InspectorPin :
                _pinnedV2 != SelectedTargetV2 || _worldV2.Overlay != CityOverlayMode.None ? UiText.InspectorBack : UiText.InspectorUnpin;
            string diagnosis = "";
            _diagnosisOverlayV2 = CityOverlayMode.None;
            int hour = _worldV2.City.Economy.Hour;
            int water = UtilityCatalog.WaterDemandM3h(facts, hour);
            if (hasBuilding && V2.BuildingManagerV2.NeedsRoad(b.Model) && !b.ParentBuildingId.IsValid && b.NetworkId == 0)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingRoad, CityOverlayMode.Traffic);
            else if (hasBuilding && UtilityCatalog.PowerDemandKw(facts, hour) > 0 && !b.Powered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingPower, CityOverlayMode.Power);
            else if (hasBuilding && b.DirtyWater)
                (diagnosis, _diagnosisOverlayV2) = (UiText.UtilityDiagnosis(UtilityIssue.PollutedWater), CityOverlayMode.Water);
            else if (hasBuilding && water > 0 && !b.Watered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingWater, CityOverlayMode.Water);
            else if (hasBuilding && UtilityCatalog.SewageDemandM3h(facts, water) > 0 && !b.Sewered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingSewage, CityOverlayMode.Water);
            else if (_worldV2.City.Roads.TryGetEdge(_inspectRoadV2, out var road) && road.TrafficLoad >= 1)
                (diagnosis, _diagnosisOverlayV2) = (UiText.StatsMetrics[3], CityOverlayMode.Traffic);
            _diagnosisControlV2.gameObject.SetActive(diagnosis.Length != 0);
            if (diagnosis.Length != 0) UiButtonCaption(_diagnosisControlV2).text = diagnosis;
        }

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
        private RectTransform _infoMoreActions;
        private Text _infoPinCaption;
        private Button _infoPinButton, _infoPrimaryButton, _infoMoreButton;

        private void CloseInspectorMore()
        {
            _infoMoreActions.gameObject.SetActive(false);
            ResetInfoDemolition();
        }

    }
}
