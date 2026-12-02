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

            var station = BuildRailForkliftPreview(incomingTruck: true).Origin;
            Frame("rail-truck-loaded", _trains.PreviewTruckUnloadingPhase(station, RailContainerHolder.Truck), 21f, 215f);
            Frame("rail-truck-forklift", _trains.PreviewTruckUnloadingPhase(station, RailContainerHolder.Forklift), 21f, 215f);
            if (_city.RailYardInventory(station).Stock != 0)
                throw new InvalidOperationException("The rail container entered inventory before placement.");
            Frame("rail-truck-empty", _trains.PreviewTruckUnloadingPhase(station, RailContainerHolder.Yard), 21f, 215f);
            if (_city.RailYardInventory(station).Stock != 1)
                throw new InvalidOperationException("The rail container was not delivered exactly once.");

            var port = BuildPortFreightPreviewOrder().Origin;
            _city.SeedPortTruckPreviewStock(port);
            var stock = _city.PortYardInventory(port);
            Frame("port-truck-loaded", _vehicles.PreviewPortTruckUnloadingPhase(port, RailContainerHolder.Truck), 23f, 40f);
            Frame("port-truck-forklift", _vehicles.PreviewPortTruckUnloadingPhase(port, RailContainerHolder.Forklift), 23f, 40f);
            Frame("port-truck-empty", _vehicles.PreviewPortTruckUnloadingPhase(port, RailContainerHolder.Yard), 23f, 40f);
            if (_city.PortYardInventory(port) != stock)
                throw new InvalidOperationException("The port truck counted an already accepted shipment again.");

            Debug.Log("XCITY_TRUCK_UNLOAD rail=pass port=pass loaded=pass forklift=pass empty=pass stock=pass");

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
    }
}
#endif
