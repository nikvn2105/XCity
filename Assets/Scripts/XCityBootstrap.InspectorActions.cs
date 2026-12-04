using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {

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
        private RectTransform _infoDiagnosis, _infoMoreActions;
        private Text _infoDiagnosisText, _infoDiagnosisCaption, _infoPinCaption, _infoPrimaryCaption;
        private Button _infoDiagnosisButton, _infoPinButton, _infoPrimaryButton, _infoMoreButton, _infoMoreFocus;

        private void CloseInspectorMore()
        {
            _infoMoreActions.gameObject.SetActive(false);
            ResetInfoDemolition();
        }

    }
}
