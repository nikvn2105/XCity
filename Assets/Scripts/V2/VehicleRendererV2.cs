using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace XCity.V2
{
    // Presented by the V2 world owner. No GameObject or material per road vehicle.
    internal sealed class VehicleRendererV2 : IDisposable
    {
        private readonly VehicleSimulationV2 _simulation;
        private readonly GameObject _root, _cabin;
        private readonly Mesh _fleet;
        private readonly MeshFilter _interior;
        private readonly Material _paint, _interiorMaterial;
        private readonly Dictionary<DriverCabinKind, Mesh> _cabins = new Dictionary<DriverCabinKind, Mesh>();
        private readonly List<Vector3> _positions = new List<Vector3>(), _normals = new List<Vector3>();
        private readonly List<Color32> _colors = new List<Color32>();
        private readonly List<int> _triangles = new List<int>();
        private EntityId _driver;
        private int _version = -1;

        internal VehicleRendererV2(VehicleSimulationV2 simulation, Transform parent)
        {
            _simulation = simulation;
            _root = new GameObject("V2 vehicles");
            _root.transform.SetParent(parent, false);
            _fleet = new Mesh { name = "V2 fleet", indexFormat = IndexFormat.UInt32 };
            _fleet.MarkDynamic();
            _root.AddComponent<MeshFilter>().sharedMesh = _fleet;
            _paint = new Material(Resources.Load<Shader>("XCityVertexColor"));
            _root.AddComponent<MeshRenderer>().sharedMaterial = _paint;
            _cabin = new GameObject("Driver cabin");
            _cabin.transform.SetParent(_root.transform, false);
            _interior = _cabin.AddComponent<MeshFilter>();
            _interiorMaterial = new Material(Resources.Load<Shader>("XCityVehicleInterior"));
            _cabin.AddComponent<MeshRenderer>().sharedMaterial = _interiorMaterial;
            _cabin.SetActive(false);
        }
        // Cabin meshes are authored in camera space, like the V1 driver view.
        internal void SetDriverView(EntityId vehicle, Transform camera)
        {
            _driver = camera == null ? default : vehicle;
            _cabin.transform.SetParent(camera == null ? _root.transform : camera, false);
            _cabin.transform.localPosition = Vector3.zero;
            _cabin.transform.localRotation = Quaternion.identity;
            _version = -1;
        }
        private static VehicleTemplate Template(VehicleAgent vehicle) => vehicle.Role switch
        {
            VehicleRole.Bus => VehicleMeshFactory.RouteBus,
            VehicleRole.Garbage => VehicleMeshFactory.GarbageTruck,
            VehicleRole.Freight => VehicleMeshFactory.FreightTruck((vehicle.VisualVariant & 1) != 0),
            VehicleRole.Emergency => VehicleMeshFactory.PreviewDriverCabinTemplate((EmergencyServiceV2)vehicle.VisualVariant switch
            {
                EmergencyServiceV2.Fire => DriverCabinKind.FireEngine,
                EmergencyServiceV2.Medical => DriverCabinKind.Ambulance,
                _ => DriverCabinKind.Police
            }),
            _ => VehicleMeshFactory.ParkedCar(vehicle.VisualVariant)
        };
        internal void Update()
        {
            bool dirty = _version != _simulation.FleetVersion;
            if (!_simulation.IsCurrent) { _fleet.Clear(); _cabin.SetActive(false); _version = -1; return; }
            if (dirty) { _triangles.Clear(); _fleet.Clear(); }
            _positions.Clear(); _normals.Clear(); _colors.Clear();
            bool driverVisible = false;
            int flash = (int)(Time.time * 6) & 1;
            for (int i = 0; i < _simulation.Count; i++)
            {
                var vehicle = _simulation.GetVehicle(i);
                if (!vehicle.Active || !_simulation.SampleVehiclePose(vehicle.Id, out var pos, out var forward, out _)) continue;
                var model = Template(vehicle);
                if (vehicle.Id == _driver)
                {
                    if (!_cabins.TryGetValue(model.DriverCabin, out var mesh))
                        _cabins.Add(model.DriverCabin, mesh = DriverCabinMeshFactory.Build(model.DriverCabin));
                    _interior.sharedMesh = mesh;
                    driverVisible = true;
                    continue;
                }
                int first = _positions.Count;
                if (dirty) foreach (int index in model.Triangles) _triangles.Add(first + index);
                float scale = vehicle.Length / model.Length;
                bool sedan = vehicle.Role is VehicleRole.Car or VehicleRole.OutsideTraffic;
                var dimensions = sedan ? new Vector3(1.8f / .82f, 1.5f / .76f, vehicle.Length / 1.74f) : Vector3.one * scale;
                var inverse = new Vector3(1 / dimensions.x, 1 / dimensions.y, 1 / dimensions.z);
                var rotation = Quaternion.LookRotation(RoadRibbonRenderer.Vector(forward));
                var origin = RoadRibbonRenderer.Vector(pos);
                var spin = Quaternion.AngleAxis(vehicle.Travelled * Mathf.Rad2Deg / (model.WheelRadius * dimensions.z), Vector3.right);
                for (int v = 0; v < model.Vertices.Length; v++)
                {
                    byte part = model.PartIds[v];
                    var point = model.Vertices[v]; var normal = model.Normals[v]; var color = model.Colors[v];
                    if (part >= VehicleMeshFactory.PartWheelFL && part <= VehicleMeshFactory.PartWheelRR ||
                        part == VehicleMeshFactory.PartWheelML || part == VehicleMeshFactory.PartWheelMR ||
                        part >= VehicleMeshFactory.PartTrailerWheelFL)
                    {
                        var pivot = model.PartPivots[part];
                        point = pivot + spin * (point - pivot);
                        normal = spin * normal;
                    }
                    if (part == VehicleMeshFactory.PartStrobeL && flash == 0) color = model.StrobeLeftColor;
                    if (part == VehicleMeshFactory.PartStrobeR && flash == 1) color = model.StrobeRightColor;
                    _positions.Add(origin + rotation * Vector3.Scale(point, dimensions));
                    _normals.Add(rotation * (sedan ? Vector3.Scale(normal, inverse).normalized : normal));
                    _colors.Add(color);
                }
            }
            if (_cabin.activeSelf != driverVisible) _cabin.SetActive(driverVisible);
            _fleet.SetVertices(_positions); _fleet.SetNormals(_normals); _fleet.SetColors(_colors);
            if (dirty) _fleet.SetTriangles(_triangles, 0, false);
            _fleet.RecalculateBounds();
            _version = _simulation.FleetVersion;
        }
        public void Dispose()
        {
            foreach (var mesh in _cabins.Values) Object.Destroy(mesh);
            Object.Destroy(_cabin); Object.Destroy(_fleet); Object.Destroy(_paint);
            Object.Destroy(_interiorMaterial); Object.Destroy(_root);
        }
    }
}
