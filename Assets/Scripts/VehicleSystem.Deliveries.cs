using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private sealed class FreightTruck
        {
            internal readonly Vehicle Vehicle = new Vehicle();
            internal readonly FreightItinerary Itinerary = new FreightItinerary();
            internal FreightOrder Order;
            internal Transform Body;
            internal MeshFilter Filter;
            internal Vector3 Position, Tangent;
            internal int RoadVersion, PreviousRoad;
            internal float UnloadTime;
            internal bool AtTerminal;
            internal TruckYardUnloader.Job Unloading;
            internal RailYardSlot PortDropSlot;
        }

        private const float FreightDwell = 5f;
        private const int FreightPathBudget = 3;
        private readonly List<FreightTruck> _freightTrucks = new List<FreightTruck>(FreightMissionQueue.ActiveLimit);
        private readonly Stack<FreightTruck> _freightPool = new Stack<FreightTruck>(FreightMissionQueue.ActiveLimit);
        private readonly Dictionary<FreightOrder, (int Start, int End)> _freightDisconnected =
            new Dictionary<FreightOrder, (int, int)>();
        private readonly List<int> _freightDispatchRoute = new List<int>();
        private readonly List<int> _freightReturnCheck = new List<int>();
        private Func<FreightOrder, bool> _canDispatchFreight;
        private Predicate<FreightOrder> _isInvalidFreight;
        private Mesh _freightBoxMesh, _freightContainerMesh, _freightEmptyMesh;
        private TruckYardUnloader _roadYardUnloader;
        private int _freightRoadVersion = -1, _freightDispatchRoad, _freightSearches;
        private long _freightTick = -1;
        private float _freightDispatchTimer;

        internal int FreightTruckCount => _freightTrucks.Count;
        internal int FreightTruckIdAt(int index) => _freightTrucks[index].Vehicle.Id;

        internal void UpdateFreightMissions(float dt)
        {
            int roads = _city.Roads.Version;
            if (_freightRoadVersion != roads || _freightTick != _city.TickCount)
            {
                if (_freightRoadVersion != roads) _freightDisconnected.Clear();
                _freightRoadVersion = roads;
                _freightTick = _city.TickCount;
                _isInvalidFreight ??= order => !_city.FreightEndpointsExist(order);
                _city.FreightMissions.RemoveInvalid(_isInvalidFreight);
            }

            for (int i = _freightTrucks.Count - 1; i >= 0; i--)
            {
                FreightTruck truck = _freightTrucks[i];
                AdvanceFreightTruck(truck, dt);
                if (truck.Itinerary.CanRecycle(IsFollowed(truck.Vehicle)))
                {
                    truck.Body.gameObject.SetActive(false);
                    _freightTrucks.RemoveAt(i);
                    _city.FreightMissions.Complete(truck.Order);
                    _freightPool.Push(truck);
                    continue;
                }
            }

            if (dt <= 0f || _freightTrucks.Count >= FreightMissionQueue.ActiveLimit) return;
            _freightDispatchTimer = Mathf.Max(0f, _freightDispatchTimer - dt);
            if (_freightDispatchTimer > 0f) return;
            _freightDispatchTimer = .25f;
            _freightSearches = 0;
            _canDispatchFreight ??= CanDispatchFreight;
            if (!_city.FreightMissions.TryDispatch(_canDispatchFreight, out var order)) return;
            if (order.IsOffMap)
                SpawnOutsideTrip(order.IsOutsideExport ? OutsideTrip.Export : OutsideTrip.Import,
                    order.IsOutsideExport ? order.Origin : order.Destination, order, _freightOutsideRoute);
            else SpawnFreightTruck(order);
        }

        private bool CanDispatchFreight(FreightOrder order)
        {
            if (_freightSearches >= FreightPathBudget) return false;
            if (order.IsOffMap)
            {
                if (_vehicles.Count >= MaxVehicles || !_city.IsOutsideFreightEligible(order)) return false;
                bool ready = PlanOutsideTrip(order.IsOutsideExport ? order.Origin : order.Destination,
                    order.IsOutsideExport, _freightOutsideRoute, out bool searched);
                if (searched) _freightSearches++;
                return ready;
            }
            int start = _city.FreightAccessRoad(order, origin: true);
            int end = _city.FreightAccessRoad(order, origin: false);
            if (_freightDisconnected.TryGetValue(order, out var blocked) && blocked == (start, end)) return false;
            if (start >= 0 && FreightRoadOccupied(ToFreightCell(start), null)) return false;
            _freightSearches++;
            if (!FindFreightPath(start, end, _freightDispatchRoute) || !FindFreightPath(end, start, _freightReturnCheck))
            {
                _freightDisconnected[order] = (start, end);
                return false;
            }
            _freightDisconnected.Remove(order);
            _freightDispatchRoad = start;
            return true;
        }

        private void SpawnFreightTruck(FreightOrder order)
        {
            FreightTruck truck = _freightPool.Count == 0 ? CreateFreightTruck() : _freightPool.Pop();
            truck.Order = order;
            truck.Itinerary.Reset();
            truck.Itinerary.Directions.AddRange(_freightDispatchRoute);
            truck.RoadVersion = _freightRoadVersion;
            truck.PreviousRoad = -1;
            truck.UnloadTime = 0f;
            truck.Unloading = null;
            var vehicle = truck.Vehicle;
            vehicle.Id = ++_nextVehicleId;
            vehicle.Template = VehicleMeshFactory.FreightTruck(order.IsContainer);
            vehicle.Cell = ToFreightCell(_freightDispatchRoad);
            vehicle.InDir = _freightDispatchRoute.Count == 0 ? FreightHeading(vehicle.Cell) : _freightDispatchRoute[0];
            vehicle.Route = truck.Itinerary.Directions;
            vehicle.RouteStep = 0;
            vehicle.T = .5f;
            vehicle.CurrentSpeed = 0f;
            vehicle.EntryOuter = vehicle.ExitOuter = true;
            vehicle.OnAvenueOverpass = false;
            vehicle.BusPassRoad = vehicle.NextAvenueExit = vehicle.SignalTurn = vehicle.SignalApproach = -1;
            SetFreightHeading(truck);
            truck.Filter.sharedMesh = FreightMesh(vehicle.Template, order.IsContainer);
            PlaceFreightTruck(truck);
            truck.Body.gameObject.SetActive(_streetEffectsVisible && _view.Contains(vehicle.Cell.x, vehicle.Cell.y));
            _freightTrucks.Add(truck);
        }

        private FreightTruck CreateFreightTruck()
        {
            var go = new GameObject("Freight mission truck");
            go.transform.SetParent(_go.transform, false);
            var filter = go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = _go.GetComponent<MeshRenderer>().sharedMaterial;
            return new FreightTruck { Body = go.transform, Filter = filter };
        }

        private Mesh FreightMesh(VehicleTemplate template, bool container)
        {
            Mesh existing = container ? _freightContainerMesh : _freightBoxMesh;
            if (existing != null) return existing;
            Mesh mesh = CreateFreightMesh(template);
            if (container) _freightContainerMesh = mesh;
            else _freightBoxMesh = mesh;
            return mesh;
        }

        internal static Mesh CreateFreightMesh(VehicleTemplate template)
        {
            var mesh = new Mesh { name = template.DisplayName, vertices = template.Vertices, normals = template.Normals,
                colors32 = template.Colors, triangles = template.Triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private void EmptyFreightTrailer(FreightTruck truck)
        {
            if (!truck.Order.IsContainer) return;
            truck.Vehicle.Template = VehicleMeshFactory.EmptyContainerTruck;
            truck.Filter.sharedMesh = _freightEmptyMesh ??= CreateFreightMesh(truck.Vehicle.Template);
        }

        private bool AdvancePortTruckUnloading(FreightTruck truck, float dt)
        {
            int port = truck.Order.Destination;
            int road = CitySimulation.CellIndex(truck.Vehicle.Cell.x, truck.Vehicle.Cell.y);
            if (_city.FreightAccessRoad(truck.Order, origin: false) != road ||
                truck.Unloading != null && !PortStillOwnsDrop(truck))
            {
                if (truck.Unloading != null) FinishPortTruckUnloading(truck, applied: false);
                return true;
            }

            _roadYardUnloader ??= new TruckYardUnloader(_cellSize,
                _go.GetComponent<MeshRenderer>().sharedMaterial, _go.transform);
            if (truck.Unloading == null)
            {
                if (_roadYardUnloader.Busy(port)) return false;
                if (!_city.TryPortTruckDrop(port, road, out truck.PortDropSlot)) return true;
                Vector3 drop = IntermodalContainerMesh.YardPosition(truck.PortDropSlot, _cellSize, port: true);
                truck.Unloading = _roadYardUnloader.Start(port, truck.Body, drop);
                _city.ShowPortTruckUnloading(port, true);
            }

            var job = truck.Unloading;
            _roadYardUnloader.Update(job, dt, truck.Body.gameObject.activeInHierarchy);
            if (job.Transfer.Holder == RailContainerHolder.Forklift) EmptyFreightTrailer(truck);
            if (job.Transfer.Stage != RailForkliftStage.Place) return false;
            FinishPortTruckUnloading(truck, applied: true);
            return true;
        }

        private bool PortStillOwnsDrop(FreightTruck truck)
        {
            var cell = ToFreightCell(truck.PortDropSlot.Cell);
            CityCell tile = _city.GetCell(cell.x, cell.y);
            return tile.Type == CellType.PortYard && tile.PortOwner == truck.Order.Destination + 1;
        }

        private void FinishPortTruckUnloading(FreightTruck truck, bool applied)
        {
            _roadYardUnloader.Finish(truck.Unloading, applied);
            truck.Unloading = null;
            _city.ShowPortTruckUnloading(truck.Order.Destination, false);
            if (applied) return;
            truck.Vehicle.Template = VehicleMeshFactory.FreightTruck(true);
            truck.Filter.sharedMesh = FreightMesh(truck.Vehicle.Template, true);
        }

        private void AdvanceFreightTruck(FreightTruck truck, float dt, bool preview = false)
        {
            var vehicle = truck.Vehicle;
            if (dt <= 0f || truck.Itinerary.Leg == FreightLeg.Complete) return;
            if (truck.Itinerary.Leg == FreightLeg.Unloading)
            {
                if (truck.Order.PortExport)
                {
                    if (!AdvancePortTruckUnloading(truck, dt)) return;
                }
                else
                {
                    truck.UnloadTime -= dt;
                    if (truck.UnloadTime > 0f) return;
                }
                // If the destination was removed mid-unload, the truck takes its container back.
                if (!truck.Order.PortExport) EmptyFreightTrailer(truck);
                truck.Itinerary.ReturnHome();
                if (!ReplanFreightTruck(truck)) return;
            }
            else if (truck.RoadVersion != _freightRoadVersion ||
                truck.Itinerary.Leg == FreightLeg.Outbound && !_city.FreightEndpointExists(truck.Order, origin: false))
            {
                if (!ReplanFreightTruck(truck)) return;
            }
            if (truck.Itinerary.Leg == FreightLeg.Waiting) return;

            float limit = truck.AtTerminal ? .5f : 1f;
            if (!preview && !truck.AtTerminal && FreightRoadOccupied(vehicle.Cell + Dir2D[vehicle.OutDir], truck, vehicle.OutDir))
                limit = .76f;
            if (!preview && !truck.AtTerminal && HoldsAtSignal(vehicle, vehicle.Cell + Dir2D[vehicle.OutDir], busesOnly: !_streetEffectsVisible))
                limit = Mathf.Min(limit, TrafficLightRules.StopProgress);
            float step = vehicle.Template.Speed * dt / VehiclePathLength(vehicle);
            vehicle.T = Mathf.MoveTowards(vehicle.T, Mathf.Max(vehicle.T, limit), step);
            PlaceFreightTruck(truck);
            if (truck.AtTerminal && vehicle.T >= .5f)
            {
                truck.Itinerary.Arrive();
                truck.UnloadTime = FreightDwell;
                return;
            }
            if (vehicle.T < 1f) return;

            truck.PreviousRoad = CitySimulation.CellIndex(vehicle.Cell.x, vehicle.Cell.y);
            vehicle.EnteredThroughMedian = ArrivalAtNextCell(vehicle) == RoadEditRules.ViaMedian;
            vehicle.Cell += Dir2D[vehicle.OutDir];
            vehicle.OnAvenueOverpass = ApproachesAvenueDeck(vehicle, vehicle.Cell);
            vehicle.InDir = vehicle.OutDir;
            vehicle.EntryOuter = vehicle.ExitOuter;
            vehicle.RouteStep++;
            vehicle.T = 0f;
            SetFreightHeading(truck);
        }

        private bool ReplanFreightTruck(FreightTruck truck)
        {
            truck.RoadVersion = _freightRoadVersion;
            Vehicle vehicle = truck.Vehicle;
            int start = CitySimulation.CellIndex(vehicle.Cell.x, vehicle.Cell.y);
            if (!IsRoad(vehicle.Cell.x, vehicle.Cell.y) && truck.PreviousRoad >= 0)
            {
                Vector2Int previous = ToFreightCell(truck.PreviousRoad);
                if (IsRoad(previous.x, previous.y))
                {
                    start = truck.PreviousRoad;
                    vehicle.Cell = previous;
                    vehicle.InDir = vehicle.OutDir = FreightHeading(previous);
                    vehicle.T = .5f;
                    truck.AtTerminal = false;
                    PlaceFreightTruck(truck);
                }
            }
            bool planned = truck.Itinerary.Plan((home, directions) =>
                FindFreightPath(start, _city.FreightAccessRoad(truck.Order, origin: home), directions,
                    start == CitySimulation.CellIndex(vehicle.Cell.x, vehicle.Cell.y)
                        ? _city.Roads.GetVehicleTurns(vehicle.Cell.x, vehicle.Cell.y, VehicleArrival(vehicle))
                        : RoadConnections.All));
            if (!planned) return false;
            vehicle.Cell = ToFreightCell(start);
            vehicle.RouteStep = 0;
            vehicle.T = .5f;
            SetFreightHeading(truck);
            return true;
        }

        private void SetFreightHeading(FreightTruck truck)
        {
            Vehicle vehicle = truck.Vehicle;
            truck.AtTerminal = vehicle.RouteStep >= vehicle.Route.Count;
            vehicle.OutDir = truck.AtTerminal ? vehicle.InDir : vehicle.Route[vehicle.RouteStep];
            vehicle.SignalTurn = vehicle.SignalApproach = -1;
            PlanAvenueLane(vehicle);
        }

        private bool FindFreightPath(int start, int goal, List<int> route,
            RoadConnections departures = RoadConnections.All)
        {
            route.Clear();
            if (start < 0 || goal < 0) return false;
            Vector2Int a = ToFreightCell(start), b = ToFreightCell(goal);
            if (!IsRoad(a.x, a.y) || !IsRoad(b.x, b.y)) return false;
            return start == goal || _city.Roads.TryFindPath(a.x, a.y, b.x, b.y, route, departures, RoadConnections.All);
        }

        private static Vector2Int ToFreightCell(int road) =>
            new Vector2Int(road / CitySimulation.GridSize, road % CitySimulation.GridSize);

        private int FreightHeading(Vector2Int cell)
        {
            int exits = (int)_city.Roads.GetVehicleExits(cell.x, cell.y);
            for (int direction = 0; direction < 4; direction++)
                if ((exits & (1 << direction)) != 0) return direction;
            return 3;
        }

        private bool FreightRoadOccupied(Vector2Int cell, FreightTruck except, int heading = -1)
        {
            foreach (var other in _freightTrucks)
                if (other != except && other.Itinerary.Leg is not (FreightLeg.Complete or FreightLeg.Unloading) &&
                    Conflicts(other.Vehicle)) return true;
            if (_streetEffectsVisible)
                foreach (var other in _vehicles)
                    if ((other.Highway == null || other.Highway.StreetActive && !other.Highway.Finished) &&
                        other.Emergency?.Visible != false && Conflicts(other) && other.T < .6f) return true;
            return false;

            bool Conflicts(Vehicle other) => other.Cell == cell &&
                (heading < 0 || other.InDir != (heading ^ 1) || other.OutDir != other.InDir);
        }

        private void PlaceFreightTruck(FreightTruck truck)
        {
            SampleVehicle(truck.Vehicle, out truck.Position, out truck.Tangent);
            if (truck.AtTerminal)
            {
                int lot = truck.Itinerary.Leg == FreightLeg.Returning ? truck.Order.Origin : truck.Order.Destination;
                var right = Right3D[truck.Vehicle.InDir];
                Vector2Int endpoint = ToFreightCell(lot);
                Vector2Int cell = truck.Vehicle.Cell;
                float side = Math.Sign(right.x * (endpoint.x - cell.x) + right.z * (endpoint.y - cell.y));
                float t = Mathf.Clamp01(truck.Vehicle.T * 2f);
                truck.Position += right * side * (_cellSize * .22f * t * t * (3f - 2f * t));
            }
            if (truck.Tangent.sqrMagnitude < 1e-6f) truck.Tangent = Dir3D[truck.Vehicle.InDir];
            truck.Body.SetPositionAndRotation(truck.Position, Quaternion.LookRotation(truck.Tangent));
        }

#if XCITY_CAPTURE_PREVIEW
        internal Vector3 PreviewPortTruckUnloadingPhase(int port, RailContainerHolder holder)
        {
            if (holder == RailContainerHolder.Truck)
            {
                _freightDispatchRoad = _city.FreightAccessRoad(new FreightOrder(FreightSource.Industry, -1, port,
                    portExport: true), origin: false);
                if (_freightDispatchRoad < 0) throw new InvalidOperationException("The preview port has no yard road.");
                _freightDispatchRoute.Clear();
                SpawnFreightTruck(new FreightOrder(FreightSource.Industry, -1, port, portExport: true));
            }
            FreightTruck truck = _freightTrucks[_freightTrucks.Count - 1];
            truck.Body.gameObject.SetActive(true);
            for (int frame = 0; frame < 800; frame++)
            {
                AdvanceFreightTruck(truck, .05f, preview: true);
                var job = truck.Unloading;
                if (holder == RailContainerHolder.Yard && job == null && truck.Filter.sharedMesh == _freightEmptyMesh)
                {
                    var slot = truck.PortDropSlot;
                    var cell = ToFreightCell(slot.Cell);
                    if (_city.PortYardTileContainers(cell.x, cell.y, _city.GetCell(cell.x, cell.y)) <= slot.Layer)
                        throw new InvalidOperationException("The delivered port container is missing from the yard mesh input.");
                    return (truck.Body.position + IntermodalContainerMesh.YardPosition(slot, _cellSize, port: true)) * .5f;
                }
                if (job == null || job.Transfer.Holder != holder) continue;
                if (holder == RailContainerHolder.Truck && truck.Filter.sharedMesh == _freightContainerMesh)
                    return (truck.Body.position + job.Drop) * .5f;
                if (holder == RailContainerHolder.Forklift && job.Transfer.Stage == RailForkliftStage.Carry &&
                    job.Transfer.Progress > .35f && truck.Filter.sharedMesh == _freightEmptyMesh)
                {
                    IntermodalContainerMesh.VerifySize(job.Cargo, "port truck forklift");
                    return (truck.Body.position + job.Cargo.position) * .5f;
                }
            }
            throw new InvalidOperationException("The port truck did not reach " + holder);
        }
#endif

        internal Vector3 PreviewFreightMission(FreightOrder order, bool unloading)
        {
            int start = _city.FreightAccessRoad(order, origin: true);
            int end = _city.FreightAccessRoad(order, origin: false);
            if (!FindFreightPath(start, end, _freightDispatchRoute) || _freightDispatchRoute.Count == 0)
                throw new InvalidOperationException("Freight preview has no outbound road route.");
            _freightDispatchRoad = start;
            int prior = _freightTrucks.Count;
            _freightRoadVersion = _city.Roads.Version;
            SpawnFreightTruck(order);
            FreightTruck truck = _freightTrucks[prior];
            try
            {
                for (int frame = 0; frame < 700; frame++)
                {
                    AdvanceFreightTruck(truck, .08f, preview: true);
                    if (unloading ? truck.Itinerary.Leg != FreightLeg.Unloading : truck.Vehicle.RouteStep < 1)
                        continue;
                    truck.Body.gameObject.SetActive(true);
                    Debug.Log($"XCITY_FREIGHT_PREVIEW source={order.Source} destination={order.Destination} leg={truck.Itinerary.Leg}");
                    return truck.Position;
                }
                throw new InvalidOperationException("Freight preview truck did not reach the requested stage.");
            }
            finally
            {
                // The preview truck is removed from dispatch bookkeeping, but remains visible for the render.
                _freightTrucks.RemoveAt(prior);
                if (_previewFreightTruck != null) UnityEngine.Object.Destroy(_previewFreightTruck.gameObject);
                _previewFreightTruck = truck.Body;
            }
        }

        private Transform _previewFreightTruck;

        internal void ClearPreviewFreightTruck()
        {
            if (_previewFreightTruck == null) return;
            _previewFreightTruck.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_previewFreightTruck.gameObject);
            _previewFreightTruck = null;
        }

        internal void DisposeFreightVisuals()
        {
            foreach (var truck in _freightTrucks)
            {
                if (truck.Unloading != null) FinishPortTruckUnloading(truck, applied: false);
                _city.FreightMissions.Complete(truck.Order);
            }
            _roadYardUnloader?.Dispose();
            _freightTrucks.Clear();
            _freightPool.Clear();
            if (_freightBoxMesh != null) UnityEngine.Object.Destroy(_freightBoxMesh);
            if (_freightContainerMesh != null) UnityEngine.Object.Destroy(_freightContainerMesh);
            if (_freightEmptyMesh != null) UnityEngine.Object.Destroy(_freightEmptyMesh);
        }

        internal void RefreshFreightVisibility()
        {
            foreach (var truck in _freightTrucks)
            {
                Vehicle vehicle = truck.Vehicle;
                bool visible = vehicle.Id != _driverViewVehicleId &&
                    (_streetEffectsVisible && _view.Contains(vehicle.Cell.x, vehicle.Cell.y) || IsFollowed(vehicle));
                if (truck.Body.gameObject.activeSelf != visible) truck.Body.gameObject.SetActive(visible);
                if (truck.Unloading != null) TruckYardUnloader.SetVisible(truck.Unloading, visible);
            }
        }

        internal bool TryPickFreightTruck(Ray ray, out int id, out float nearest)
        {
            id = -1;
            nearest = float.PositiveInfinity;
            foreach (var truck in _freightTrucks)
            {
                if (!truck.Body.gameObject.activeInHierarchy) continue;
                var localRay = new Ray(truck.Body.InverseTransformPoint(ray.origin),
                    truck.Body.InverseTransformDirection(ray.direction));
                if (!truck.Filter.sharedMesh.bounds.IntersectRay(localRay, out float distance) || distance >= nearest) continue;
                nearest = distance;
                id = truck.Vehicle.Id;
            }
            return id >= 0;
        }

        internal bool TryGetFreightFocus(int id, out Vector3 position, out string label)
        {
            foreach (var truck in _freightTrucks)
            {
                if (truck.Vehicle.Id != id) continue;
                position = truck.Position;
                label = FreightLabel(truck);
                return true;
            }
            position = default;
            label = null;
            return false;
        }

        private string FreightLabel(FreightTruck truck) => truck.Itinerary.Leg switch
        {
            FreightLeg.Unloading => UiText.FreightUnloading,
            FreightLeg.Returning => UiText.FreightReturning,
            FreightLeg.Waiting => UiText.FreightWaiting,
            FreightLeg.Complete => UiText.FreightComplete,
            _ => truck.Order.PortExport ? UiText.FreightToPort :
                truck.Order.IsContainer ? UiText.FreightFromPort :
                CitySimulation.IsProduceMarket(_city.GetCell(truck.Order.Destination / CitySimulation.GridSize,
                    truck.Order.Destination % CitySimulation.GridSize)) ? UiText.FreightToMarket : UiText.FreightToShop
        };

        internal bool TryGetFreightDriverPose(int id, out Vector3 position, out Vector3 eye,
            out Quaternion heading, out DriverCabinKind kind)
        {
            foreach (var truck in _freightTrucks)
            {
                if (truck.Vehicle.Id != id) continue;
                position = truck.Position;
                heading = Quaternion.LookRotation(truck.Tangent, Vector3.up);
                eye = position + heading * truck.Vehicle.Template.DriverEye;
                kind = truck.Vehicle.Template.DriverCabin;
                return true;
            }
            position = eye = default;
            heading = Quaternion.identity;
            kind = DriverCabinKind.None;
            return false;
        }
    }
}
