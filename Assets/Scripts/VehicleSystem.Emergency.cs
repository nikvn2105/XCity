using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private readonly Vehicle[] _emergencyModels = new Vehicle[EmergencyDispatch.MaxVisible + 1];

        private void SyncEmergencyVehicles(float dt)
        {
            if (_emergency == null) return;
            // Core slots survive across trips. The render model for each slot is reused as well.
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                Vehicle vehicle = _vehicles[i];
                EmergencyDispatch.Unit unit = vehicle.Emergency;
                if (unit == null || unit.Id == vehicle.EmergencyId && (unit.Visible || IsFollowed(vehicle))) continue;
                _vehicles.RemoveAt(i);
                vehicle.Emergency = null;
                _topologyDirty = true;
            }

            var active = _emergency.Dispatch.Active;
            for (int i = 0; i < active.Count; i++)
            {
                EmergencyDispatch.Unit unit = active[i];
                Vehicle vehicle = _emergencyModels[unit.Slot];
                if (vehicle.Emergency == null)
                {
                    vehicle.Emergency = unit;
                    vehicle.EmergencyId = unit.Id;
                    vehicle.Id = ++_nextVehicleId;
                    vehicle.WheelAngle = 0f;
                    vehicle.EmergencyStatus = null;
                    vehicle.Template = VehicleMeshFactory.PreviewDriverCabinTemplate(unit.Kind switch
                    {
                        EmergencyKind.Fire => DriverCabinKind.FireEngine,
                        EmergencyKind.Medical => DriverCabinKind.Ambulance,
                        _ => DriverCabinKind.Police
                    });
                    _vehicles.Add(vehicle);
                    _topologyDirty = true;
                }
                UpdateEmergencyPose(vehicle, dt);
                bool visible = unit.Visible && _view.Contains(vehicle.Cell.x, vehicle.Cell.y);
                if (vehicle.EmergencyVisible != visible)
                {
                    vehicle.EmergencyVisible = visible;
                    _topologyDirty = true;
                }
            }
        }

        private void UpdateEmergencyPose(Vehicle vehicle, float dt)
        {
            EmergencyDispatch.Unit unit = vehicle.Emergency;
            int road = unit.Road >= 0 ? unit.Road : unit.RecoveryOrigin;
            int heading = unit.Heading;
            int next = unit.NextDirection;
            float progress = unit.Progress;
            if (heading < 0) heading = next >= 0 ? next : 3;
            if (unit.State == EmergencyTripState.OnScene && unit.Kind == EmergencyKind.Fire)
            {
                var exits = _city.Roads.GetConnections(road / CitySimulation.GridSize, road % CitySimulation.GridSize);
                bool eastWest = (exits & (RoadConnections.East | RoadConnections.West)) != 0;
                heading = (eastWest ? 1 : 3) ^ unit.SceneSlot;
            }
            if (next < 0) next = heading;
            vehicle.InDir = heading;
            vehicle.OutDir = next;
            vehicle.T = .5f + progress;
            if (progress >= .5f)
            {
                road = _emergency.Dispatch.Step(road, next);
                vehicle.InDir = next;
                vehicle.OutDir = unit.FollowingDirection >= 0 ? unit.FollowingDirection : next;
                vehicle.T = progress - .5f;
            }
            vehicle.Cell = new Vector2Int(road / CitySimulation.GridSize, road % CitySimulation.GridSize);
            vehicle.EnteredThroughMedian = progress >= .5f
                ? _city.Roads.NextArrival(unit.Road / CitySimulation.GridSize, unit.Road % CitySimulation.GridSize,
                    unit.Heading, next) == RoadEditRules.ViaMedian
                : unit.Arrival == RoadEditRules.ViaMedian;
            vehicle.CurrentSpeed = unit.Moving ? vehicle.Template.Speed : 0f;
            vehicle.WheelAngle = Mathf.Repeat(vehicle.WheelAngle +
                (vehicle.CurrentSpeed * dt / vehicle.Template.WheelRadius) * Mathf.Rad2Deg, 360f);
        }

        private void SampleEmergencyVehicle(Vehicle vehicle, out Vector3 pos, out Vector3 tangent)
        {
            EmergencyDispatch.Unit unit = vehicle.Emergency;
            if (unit.Road < 0)
            {
                pos = _followPosition;
                tangent = _followTangent;
                return;
            }

            SampleRoadVehicle(vehicle, out pos, out tangent);
            if (!unit.InBay || unit.Home.Closed) return;

            int site = unit.Home.Site;
            BuildingLot lot = _city.GetBuildingLot(site / CitySimulation.GridSize, site % CitySimulation.GridSize);
            RoadsideStation roadside = _city.GetCell(site / CitySimulation.GridSize, site % CitySimulation.GridSize).Roadside;
            if (roadside.Exists)
            {
                RoadPoint front = roadside.Facing;
                var gate = new Vector3(roadside.x * _cellSize + front.X * 1.25f,
                    lot.SurfaceTop() + .1f, roadside.z * _cellSize + front.Z * 1.25f);
                Vector3 heading = pos - gate;
                pos = Vector3.Lerp(gate, pos, unit.BayProgress);
                if (heading.sqrMagnitude > .001f)
                    tangent = unit.State == EmergencyTripState.Outbound ? heading : -heading;
                return;
            }
            Vector3 center = new Vector3((lot.MinX + lot.MaxX + 1) * _cellSize * .5f,
                lot.SurfaceTop() + .08f, (lot.MinZ + lot.MaxZ + 1) * _cellSize * .5f);
            var driveway = new Vector3(
                Mathf.Clamp(pos.x, lot.MinX * _cellSize + .35f, (lot.MaxX + 1) * _cellSize - .35f),
                center.y,
                Mathf.Clamp(pos.z, lot.MinZ * _cellSize + .35f, (lot.MaxZ + 1) * _cellSize - .35f));
            Vector3 exit = pos - driveway;
            pos = Vector3.Lerp(driveway, pos, unit.BayProgress);
            if (exit.sqrMagnitude > .001f)
                tangent = unit.State == EmergencyTripState.Outbound ? exit : -exit;
        }

        private static Color32 EmergencyFlash(Color32 color, bool active) =>
            active ? color : new Color32((byte)(color.r / 2), (byte)(color.g / 2), (byte)(color.b / 2), 255);

        private static string EmergencyFollowLabel(Vehicle vehicle)
        {
            EmergencyDispatch.Unit unit = vehicle.Emergency;
            string status = unit.Waiting ? UiText.EmergencyWaiting : unit.State switch
            {
                EmergencyTripState.AtBase => unit.InBay ? UiText.EmergencyAtBase : UiText.EmergencyStopped,
                EmergencyTripState.OnScene => UiText.EmergencyAtScene,
                _ when unit.CarryingPatient => UiText.EmergencyTransportPatient,
                _ when unit.Patrol => UiText.EmergencyPatrol,
                EmergencyTripState.Returning => UiText.EmergencyReturning,
                _ => UiText.EmergencyResponding
            };
            if (vehicle.EmergencyStatus != status)
            {
                vehicle.EmergencyStatus = status;
                vehicle.EmergencyLabel = vehicle.Template.DisplayName + " · " + status;
            }
            return vehicle.EmergencyLabel;
        }
    }
}
