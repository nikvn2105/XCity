using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private const int MaxVisibleGarbageTrucks = 8;
        private readonly List<int> _garbageRouteScratch = new List<int>(32);
        private float _garbageDispatchTimer;
        private int _garbageTripRotation;

        internal int ActiveGarbageTrucks(int facility)
        {
            int count = 0;
            foreach (Vehicle vehicle in _vehicles)
                if (vehicle.GarbageFacility == facility) count++;
            return count;
        }

        private void UpdateGarbageTrucks(float dt)
        {
            _garbageDispatchTimer -= dt;
            if (_garbageDispatchTimer > 0f) return;
            _garbageDispatchTimer = 1f;
            int active = 0;
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                int facility = _vehicles[i].GarbageFacility;
                if (facility < 0) continue;
                if (!_city.GarbageTruckCanOperate(facility)) RemoveVehicleAt(i);
                else active++;
            }
            if (active >= MaxVisibleGarbageTrucks || _vehicles.Count >= MaxVehicles) return;

            foreach (int facility in _city.GarbageFacilities)
            {
                if (!_view.Contains(facility / CitySimulation.GridSize, facility % CitySimulation.GridSize)) continue;
                if (ActiveGarbageTrucks(facility) >= _city.GarbageFleetSize(facility) || !_city.TryPlanGarbageTrip(facility, _garbageTripRotation,
                    _garbageRouteScratch, out int road, out int stop, out int secondStop)) continue;

                var start = new Vector2Int(road / CitySimulation.GridSize, road % CitySimulation.GridSize);
                bool occupied = false;
                foreach (Vehicle vehicle in _vehicles)
                    if (vehicle.Cell == start) { occupied = true; break; }
                if (occupied) continue;

                var template = VehicleMeshFactory.GarbageTruck;
                int direction = _garbageRouteScratch[0];
                var truckToDispatch = new Vehicle
                {
                    Id = ++_nextVehicleId,
                    GarbageFacility = facility,
                    GarbagePickupStep = stop,
                    GarbageSecondPickupStep = secondStop,
                    Route = new List<int>(_garbageRouteScratch),
                    Cell = start,
                    InDir = SpawnHeading(start, direction),
                    OutDir = direction,
                    T = 0.5f,
                    Speed = template.Speed,
                    CurrentSpeed = template.Speed,
                    Template = template
                };
                PlanAvenueLane(truckToDispatch);
                _vehicles.Add(truckToDispatch);
                _topologyDirty = true;
                _garbageTripRotation = (_garbageTripRotation + 1) & int.MaxValue;
                break;
            }
        }
    }
}
