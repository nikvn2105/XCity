using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Transform _driverCabin;
        private MeshFilter _driverCabinFilter;
        private Material _driverCabinMaterial;
        private readonly Dictionary<DriverCabinKind, Mesh> _driverCabinMeshes = new Dictionary<DriverCabinKind, Mesh>();

        private void ShowDriverCabin(DriverCabinKind kind)
        {
            if (kind == DriverCabinKind.None)
            {
                if (_driverCabin != null) _driverCabin.gameObject.SetActive(false);
                return;
            }
            if (_driverCabin == null)
            {
                var cabin = new GameObject("DriverCabin");
                cabin.SetActive(false);
                _driverCabin = cabin.transform;
                _driverCabin.SetParent(transform, false);
                _driverCabinFilter = cabin.AddComponent<MeshFilter>();
                var renderer = cabin.AddComponent<MeshRenderer>();
                var shader = Resources.Load<Shader>("XCityVehicleInterior");
                if (shader != null) _driverCabinMaterial = new Material(shader);
                renderer.sharedMaterial = _driverCabinMaterial ?? _vertexColorMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            if (!_driverCabinMeshes.TryGetValue(kind, out var mesh))
            {
                mesh = DriverCabinMeshFactory.Build(kind);
                _driverCabinMeshes.Add(kind, mesh);
            }
            _driverCabinFilter.sharedMesh = mesh;
            _driverCabin.gameObject.SetActive(true);
        }

        private void DisposeDriverCabins()
        {
            foreach (Mesh mesh in _driverCabinMeshes.Values) Destroy(mesh);
            _driverCabinMeshes.Clear();
            if (_driverCabinMaterial != null) Destroy(_driverCabinMaterial);
        }
    }
}
