using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private int _trafficRoad = -1;
        private TrafficFlowPair[] _trafficRows = Array.Empty<TrafficFlowPair>();
        private int _trafficViewRoad = -1, _trafficRoadVersion = -1, _trafficDistrictVersion = -1;
        private int _trafficGradeVersion = -1, _trafficGradeRoad = -1;
        private ScrollRect _infoScroll;

        private string TrafficEndpoint(int index)
        {
            int x = index / GridSize, z = index % GridSize;
            string district = _city.GetDistrict(_city.LotDistrictAt(x, z)).name;
            return UiText.TrafficEndpoint(district, x, z);
        }

        private LineRenderer CreateMapLine(string name, Color color, float width)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = BusPreviewMaterial();
            line.startColor = line.endColor = color;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        private void DrawInspectorRoute(LineRenderer line, IReadOnlyList<int> path, MeshBuilder arrows = null)
        {
            line.positionCount = path.Count;
            arrows?.Clear();
            Vector3 previous = RoutePoint(path[0]);
            line.SetPosition(0, previous);
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 point = RoutePoint(path[i]);
                line.SetPosition(i, point);
                if (arrows != null && i % 4 == 1)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, point - previous).normalized * .74f;
                    Vector3 tail = Vector3.Lerp(previous, point, .30f) + Vector3.up * .25f;
                    Vector3 tip = Vector3.Lerp(previous, point, .75f) + Vector3.up * .25f;
                    arrows.AddTriangle(tail - side, tip, tail + side, Vector3.up, UiTheme.Gold);
                }
                previous = point;
            }
            line.enabled = true;
        }

    }
}
