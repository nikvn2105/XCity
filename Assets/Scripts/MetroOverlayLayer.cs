using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class MetroOverlayLayer : IDisposable
    {
        private static readonly Color32[] LineColors =
        {
            new Color32(179, 123, 255, 240), new Color32(84, 223, 250, 240),
            new Color32(255, 159, 108, 240), new Color32(103, 224, 165, 240)
        };
        private static readonly Color32 Interrupted = new Color32(177, 174, 189, 185);
        private static readonly Color32 Draft = new Color32(255, 208, 104, 245);
        private static readonly Color32 Station = new Color32(236, 226, 255, 250);

        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly GameObject _root;
        private readonly Material _material;
        private readonly Mesh _mesh;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly HashSet<int> _drawnStations = new HashSet<int>();
        private int _routes = -1, _terrain = -1, _selection, _busiest, _draftCount;
        private bool _showAll;
        private MetroPath _preview;
        private RailPath _railPreview;

        internal MetroOverlayLayer(CitySimulation city, float cellSize, Transform parent, Shader fallback)
        {
            _city = city;
            _cellSize = cellSize;
            _root = new GameObject("MetroOverlay");
            _root.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "MetroOverlay" };
            _mesh.MarkDynamic();
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            var shader = Resources.Load<Shader>("XCityOverlay");
            _material = new Material(shader != null ? shader : fallback);
            if (shader != null) _material.SetFloat("_UseVertexAlpha", 1f);
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Hide() => _root.SetActive(false);

        internal void Show(bool all, MetroRoute selected, MetroPath preview, IReadOnlyList<int> draft, int busiest)
        {
            _root.SetActive(true);
            int selection = selected?.Id ?? 0;
            int count = draft?.Count ?? 0;
            if (_routes == _city.MetroRouteVersion && _terrain == _city.TerrainVersion && _showAll == all &&
                _selection == selection && _preview == preview && _draftCount == count && _busiest == busiest) return;
            _routes = _city.MetroRouteVersion;
            _terrain = _city.TerrainVersion;
            _showAll = all;
            _selection = selection;
            _preview = preview;
            _draftCount = count;
            _busiest = busiest;

            _builder.Clear();
            _drawnStations.Clear();
            if (all)
            {
                foreach (var route in _city.MetroRoutes)
                    if (route != selected) DrawRoute(route, selected: false);
            }
            if (selected != null && count == 0) DrawRoute(selected, selected: true);
            if (preview != null) DrawPath(preview, Draft, 0.36f);
            if (draft != null)
                foreach (int station in draft) DrawStation(station, Draft);
            if (busiest >= 0 && _drawnStations.Contains(busiest)) DrawMarker(busiest, Draft, 0.82f, 0.08f);
            _builder.ApplyTo(_mesh);
        }

        private void DrawRoute(MetroRoute route, bool selected)
        {
            var color = route.Active ? LineColors[(route.Id - 1) % LineColors.Length] : Interrupted;
            DrawPath(route.Path, color, selected ? 0.40f : 0.24f);
            foreach (int stop in route.Stations)
                if (_city.IsMetroStation(stop)) DrawStation(stop, route.Active ? Station : Interrupted);
        }

        private void DrawPath(MetroPath path, Color32 color, float width)
            => DrawPath(path.Cells, color, width);

        internal void ShowRail(bool all, RailRoute selected, RailPath preview, IReadOnlyList<int> draft)
        {
            _root.SetActive(true);
            int selection = selected?.Id ?? 0, count = draft?.Count ?? 0;
            int version = _city.RailRouteVersion;
            if (_routes == version && _terrain == _city.TerrainVersion && _showAll == all &&
                _selection == selection && _railPreview == preview && _draftCount == count) return;
            _routes = version;
            _terrain = _city.TerrainVersion;
            _showAll = all;
            _selection = selection;
            _railPreview = preview;
            _draftCount = count;
            _builder.Clear();
            _drawnStations.Clear();
            if (all)
                foreach (var route in _city.RailRoutes)
                    if (route != selected) DrawRailRoute(route, false);
            if (selected != null && count == 0) DrawRailRoute(selected, true);
            if (preview != null) DrawPath(preview.Cells, Draft, 0.36f);
            if (draft != null) foreach (int station in draft) DrawStation(station, Draft);
            _builder.ApplyTo(_mesh);
        }

        private void DrawRailRoute(RailRoute route, bool selected)
        {
            Color32 color = route.Path == null ? Interrupted : LineColors[route.Freight ? 2 : 1];
            if (route.Path != null) DrawPath(route.Path.Cells, color, selected ? 0.4f : 0.24f);
            if (route.SecondActive) DrawPath(route.SecondPath.Cells, color, selected ? 0.4f : 0.24f);
            foreach (int station in route.Stations)
                if (_city.IsRailStation(station)) DrawStation(station, color);
        }

        private void DrawPath(int[] cells, Color32 color, float width)
        {
            for (int i = 1; i < cells.Length; i++)
            {
                Vector3 a = Point(cells[i - 1]), b = Point(cells[i]);
                Vector3 direction = b - a;
                Vector3 side = new Vector3(-direction.z, 0f, direction.x).normalized * width;
                _builder.AddQuad(a - side, a + side, b + side, b - side, Vector3.up, color);
                if (i + 1 < cells.Length) DrawMarker(cells[i], color, width * 1.42f, 0f);
            }
        }

        private void DrawStation(int index, Color32 color)
        {
            if (_drawnStations.Add(index)) DrawMarker(index, color, 0.70f, 0.04f);
        }

        private void DrawMarker(int index, Color32 color, float radius, float lift)
        {
            Vector3 p = Point(index) + Vector3.up * lift;
            _builder.AddQuad(p + Vector3.left * radius, p + Vector3.forward * radius,
                p + Vector3.right * radius, p + Vector3.back * radius, Vector3.up, color);
        }

        private Vector3 Point(int index)
        {
            int x = index / CitySimulation.GridSize, z = index % CitySimulation.GridSize;
            return new Vector3((x + 0.5f) * _cellSize, WorldTerrain.SurfaceY(x, z) + 0.24f, (z + 0.5f) * _cellSize);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
        }
    }
}
