#if XCITY_CAPTURE_PREVIEW
using System;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private void CaptureTruckUnloadingPreview()
        {
            _simSpeed = 0f;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            SyncWeatherAndClock();
            using var capture = new StarterPreviewCapture(_cam);
            VerifyTruckAndYardContainerSize();
            WatercraftSystem.VerifyCargoLiftSizes();

            var station = BuildRailForkliftPreview(incomingTruck: true).Origin;
            Frame("rail-truck-loaded", _trains.PreviewTruckUnloadingPhase(station, RailContainerHolder.Truck), 21f, 215f);
            Frame("rail-truck-forklift", _trains.PreviewTruckUnloadingPhase(station, RailContainerHolder.Forklift), 21f, 215f);
            if (_city.RailYardInventory(station).Stock != 0)
                throw new InvalidOperationException("The rail container entered inventory before placement.");
            Frame("rail-truck-empty", _trains.PreviewTruckUnloadingPhase(station, RailContainerHolder.Yard), 21f, 215f);
            if (_city.RailYardInventory(station).Stock != 1)
                throw new InvalidOperationException("The rail container was not delivered exactly once.");
            Frame("rail-train-forklift", StageRailForkliftPreview(station, loading: true, worldCoordinates: true), 16f, 215f);
            Frame("rail-train-loaded", _trains.PreviewLoadedWagon(station), 13f, 215f);

            var port = BuildPortFreightPreviewOrder().Origin;
            _city.SeedPortTruckPreviewStock(port);
            var stock = _city.PortYardInventory(port);
            Frame("port-truck-loaded", _vehicles.PreviewPortTruckUnloadingPhase(port, RailContainerHolder.Truck), 23f, 40f);
            Frame("port-truck-forklift", _vehicles.PreviewPortTruckUnloadingPhase(port, RailContainerHolder.Forklift), 23f, 40f);
            Frame("port-truck-empty", _vehicles.PreviewPortTruckUnloadingPhase(port, RailContainerHolder.Yard), 23f, 40f);
            if (_city.PortYardInventory(port) != stock)
                throw new InvalidOperationException("The port truck counted an already accepted shipment again.");

            Debug.Log("XCITY_TRUCK_UNLOAD rail=pass port=pass loaded=pass forklift=pass empty=pass stock=pass");
            Debug.Log("XCITY_CONTAINER_DIMENSIONS truck=pass forklift=pass yard=pass wagon=pass ship=pass");

            void Frame(string name, Vector3 point, float distance, float yaw)
            {
                _camTarget = point;
                _camDistance = distance;
                _camPitch = 59f;
                _camYaw = yaw;
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                capture.Write(Path.Combine(_previewOutput, name + ".png"));
            }
        }

        private static void VerifyTruckAndYardContainerSize()
        {
            var loaded = VehicleMeshFactory.FreightTruck(true).Vertices;
            var empty = VehicleMeshFactory.EmptyContainerTruck.Vertices;
            int count = loaded.Length - empty.Length;
            int first = 0;
            while (first < empty.Length && loaded[first] == empty[first]) first++;
            if (count <= 0 || first == empty.Length)
                throw new InvalidOperationException("Could not isolate the truck's container mesh.");
            var bounds = new Bounds(loaded[first], Vector3.zero);
            for (int i = 1; i < count; i++) bounds.Encapsulate(loaded[first + i]);
            IntermodalContainerMesh.VerifySize(bounds.size, "truck trailer");

            var builder = new MeshBuilder();
            builder.SetFrame(Vector3.zero, 0);
            IntermodalContainerMesh.Add(builder, IntermodalContainerMesh.YardOffset(0, port: true), Color.white, detailed: false);
            var mesh = new Mesh();
            builder.ApplyTo(mesh);
            IntermodalContainerMesh.VerifySize(mesh.bounds.size, "port yard");
            Destroy(mesh);

            if (IntermodalContainerMesh.Length > RailStockMeshes.WagonDeckWidth)
                throw new InvalidOperationException("Containers hang over the wagon deck.");
            float lastEnd = -RailStockMeshes.WagonDeckLength * .5f;
            for (int slot = 0; slot < CitySimulation.CargoPerRailWagon; slot++)
            {
                float center = RailStockMeshes.ContainerPosition(slot).z;
                if (center - IntermodalContainerMesh.Width * .5f < lastEnd)
                    throw new InvalidOperationException("Wagon container slots overlap.");
                lastEnd = center + IntermodalContainerMesh.Width * .5f;
            }
            if (lastEnd > RailStockMeshes.WagonDeckLength * .5f)
                throw new InvalidOperationException("Containers exceed the length of the wagon deck.");
        }
    }
}
#endif
