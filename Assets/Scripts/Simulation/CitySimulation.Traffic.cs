using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private const int TrafficInterval = 30;
        private const int TrafficClusterSize = 8;
        private const int TrafficFrameBudget = 4096;
        private const int TrafficSearchesPerBatch = 300;
        private const int BackgroundClusterThreshold = 48;
        private const int RoadStepCost = 10;
        private const int MaxCommuteCost = 120 * RoadStepCost;
        // Stagger departures over three waves when comparing assigned trips to road capacity.
        private const int CommuteWaves = 3;
        internal const int BusyRoadLoad = 70;
        internal const int JammedRoadLoad = 100;
        private TrafficCalculation _trafficCalculation;
        private TrafficResult _trafficResult;
        private TrafficResult _trafficBuffer;
        private Task<bool> _trafficWorker;
        private CancellationTokenSource _trafficCancellation;
        private bool _trafficDirty = true;
        private bool _trafficInspectionRefresh;
        private long _nextTrafficTick;

        internal bool DeferTraffic { get; set; }
        internal int TrafficVersion { get; private set; }
        internal bool TrafficResultsPending => _trafficResult == null || _trafficDirty;
        internal bool HasTrafficJam => _trafficResult?.HasJam == true;

        internal int GetPrivateTrafficLoad(int x, int z)
        {
            if (_trafficResult == null || !IsInBounds(x, z) || _cells[x, z].Type != CellType.Road) return 0;
            int road = CellIndex(x, z);
            _trafficResult.BusRoadLoad.TryGetValue(road, out int busLoad);
            return _trafficResult.RoadLoad[road] - busLoad;
        }

        /// <summary>Percent of road capacity used. Lots read the busiest adjacent road.</summary>
        public int GetTrafficLoad(int x, int z)
        {
            if (_trafficResult == null || !IsInBounds(x, z)) return 0;
            if (_cells[x, z].Type == CellType.Road) return Load(x, z);
            int highest = 0;
            if (x > 0) highest = Math.Max(highest, Load(x - 1, z));
            if (x + 1 < GridSize) highest = Math.Max(highest, Load(x + 1, z));
            if (z > 0) highest = Math.Max(highest, Load(x, z - 1));
            if (z + 1 < GridSize) highest = Math.Max(highest, Load(x, z + 1));
            return highest;

            int Load(int nx, int nz)
            {
                CityCell road = _cells[nx, nz];
                return road.Type == CellType.Road
                    ? _trafficResult.RoadLoad[CellIndex(nx, nz)]
                    : 0;
            }
        }

        internal int EmploymentAt(int x, int z) =>
            _trafficResult != null && IsInBounds(x, z) ? _trafficResult.Employment[CellIndex(x, z)] : 0;

        private int ReachableJobsAt(int x, int z, int jobs, CityCell cell) =>
            IsZoneLot(cell) && _trafficResult != null &&
                _trafficResult.ZoneLotFilledJobs.TryGetValue(CellIndex(x, z), out int filled)
                ? filled : (jobs * EmploymentAt(x, z) + 50) / 100;

        // Average cost for a staffed trip, expressed in uncongested road tiles.
        internal int GetCommuteTime(int x, int z) =>
            _trafficResult != null && IsInBounds(x, z) ? _trafficResult.Commute[CellIndex(x, z)] : 0;

        private void InvalidateTraffic()
        {
            _trafficDirty = true;
            if (_trafficWorker != null) _trafficCancellation.Cancel();
            else _trafficCalculation?.Cancel();
        }

        internal void CancelTrafficWork() => InvalidateTraffic();

        private void RefreshTraffic()
        {
            if (DeferTraffic) return;
            while (!AdvanceTraffic(int.MaxValue)) { }
        }

        // The Unity update loop calls this even while time is paused. Tick() in the stand-alone simulation
        // drains the same calculation before proceeding, so routing and publication order are identical.
        internal bool AdvanceTraffic(int budget = TrafficFrameBudget) => AdvanceTraffic(budget, background: false);

        internal bool AdvanceTrafficFrame()
        {
            bool ready = AdvanceTraffic(TrafficFrameBudget, background: true);
            return ready || _trafficInspectionRefresh && !_trafficDirty && TickCount < _nextTrafficTick;
        }

        private bool AdvanceTraffic(int budget, bool background)
        {
            // A new load hour may change service before the regular traffic refresh is due.
            RefreshPower();
            bool needsInspection = _inspectedTrafficRoad >= 0 && _publishedTrafficInspection?.Road != _inspectedTrafficRoad;
            if (_trafficInspectionRefresh && (_trafficDirty || TickCount >= _nextTrafficTick ||
                _inspectionWorkRoad != _inspectedTrafficRoad))
            {
                if (_trafficWorker != null) _trafficCancellation.Cancel();
                else
                {
                    _trafficCalculation.Cancel();
                    _trafficInspectionRefresh = false;
                }
            }
            if (!_trafficDirty && TickCount < _nextTrafficTick && !needsInspection &&
                _trafficWorker == null && _trafficCalculation?.Active != true) return true;
            if (_trafficWorker != null)
            {
                if (!_trafficWorker.IsCompleted) return false;
                bool current = _trafficWorker.GetAwaiter().GetResult() && !_trafficCancellation.IsCancellationRequested;
                _trafficWorker = null;
                _trafficCancellation.Dispose();
                _trafficCancellation = null;
                if (current) return CommitTraffic();
                _trafficCalculation.Cancel();
                _trafficInspectionRefresh = false;
            }
            if (!_trafficDirty && TickCount < _nextTrafficTick && !needsInspection && _trafficCalculation?.Active != true) return true;
            _trafficCalculation ??= new TrafficCalculation(this);
            _trafficBuffer ??= new TrafficResult();
            if (!_trafficCalculation.Active)
            {
                _trafficInspectionRefresh = !_trafficDirty && TickCount < _nextTrafficTick;
                _inspectionWorkRoad = _inspectedTrafficRoad;
                RefreshCoverage();
                _trafficCalculation.Begin(_trafficBuffer);
            }
            if (!_trafficCalculation.Prepare(ref budget)) return false;
            if (background && _trafficCalculation.UseWorker)
            {
                // Only the preparation phase reads the live city. The worker owns its graph copy
                // and output buffer until completion or cancellation.
                TrafficCalculation calculation = _trafficCalculation;
                _trafficCancellation = new CancellationTokenSource();
                CancellationToken token = _trafficCancellation.Token;
                _trafficWorker = Task.Run(() =>
                {
                    while (!token.IsCancellationRequested)
                        if (calculation.Advance(TrafficFrameBudget)) return true;
                    return false;
                });
                return false;
            }
            return _trafficCalculation.Advance(budget) && CommitTraffic();
        }

        private bool CommitTraffic()
        {
            if (_trafficInspectionRefresh)
            {
                _trafficInspectionRefresh = false;
                _publishedTrafficInspection = _trafficBuffer.Inspection;
                return true;
            }

            _publishedTrafficInspection = _trafficBuffer.Inspection;
            TrafficResult previous = _trafficResult;
            _trafficResult = _trafficBuffer;
            _trafficBuffer = previous;
            QueueRailShipments(_trafficResult.RailFreightOffers);
            _trafficDirty = false;
            _nextTrafficTick = TickCount + TrafficInterval;
            TrafficVersion++;
            UpdateEmploymentPercent();
            return true;
        }

        private void UpdateEmploymentPercent() =>
            EmploymentPercent = Jobs == 0 ? 100 : Math.Min(100, QualifiedEmployed * 100 / Jobs);

        private sealed class TrafficResult
        {
            internal readonly int[] RoadLoad = new int[GridSize * GridSize];
            internal readonly Dictionary<int, int> BusRoadLoad = new Dictionary<int, int>();
            internal readonly byte[] Employment = new byte[GridSize * GridSize];
            internal readonly ushort[] Commute = new ushort[GridSize * GridSize];
            internal readonly Dictionary<int, int> ZoneLotFilledJobs = new Dictionary<int, int>();
            internal readonly Dictionary<(bool Metro, int Route), int> TransferRiders = new Dictionary<(bool, int), int>();
            internal readonly Dictionary<int, int> BusRiders = new Dictionary<int, int>();
            internal readonly Dictionary<int, int> MetroRiders = new Dictionary<int, int>();
            internal readonly Dictionary<int, int> MetroStationUsage = new Dictionary<int, int>();
            internal readonly Dictionary<int, int> RailRiders = new Dictionary<int, int>();
            internal readonly Dictionary<int, int> RailDeliveries = new Dictionary<int, int>();
            internal readonly List<RailShipment> RailFreightOffers = new List<RailShipment>();
            internal readonly List<(FreightOrder Order, int Units)> FreightAllocations = new List<(FreightOrder, int)>();
            internal readonly byte[] CargoStatus = new byte[GridSize * GridSize];
            internal readonly Dictionary<int, CargoRoad> CargoRoads = new Dictionary<int, CargoRoad>();
            internal TrafficFlowSnapshot Inspection;
            internal int CargoExports, DirectRoadDeliveries, DirectRailDeliveries, FreightTruckLegs;
            internal long FreightRoadTileTrips;
            internal readonly Dictionary<int, int> HarborWaiting = new Dictionary<int, int>();
            internal readonly Dictionary<int, int> HarborImportWaiting = new Dictionary<int, int>();
            internal readonly Dictionary<int, HarborTrade> HarborTrades = new Dictionary<int, HarborTrade>();
            internal int FilledJobs;
            internal bool HasJam;

            internal void Clear()
            {
                Array.Clear(RoadLoad, 0, RoadLoad.Length);
                HasJam = false;
                BusRoadLoad.Clear();
                Array.Clear(Employment, 0, Employment.Length);
                Array.Clear(Commute, 0, Commute.Length);
                ZoneLotFilledJobs.Clear();
                BusRiders.Clear();
                TransferRiders.Clear();
                MetroRiders.Clear();
                MetroStationUsage.Clear();
                RailRiders.Clear();
                RailDeliveries.Clear();
                RailFreightOffers.Clear();
                FreightAllocations.Clear();
                Array.Clear(CargoStatus, 0, CargoStatus.Length);
                CargoRoads.Clear();
                HarborTrades.Clear();
                HarborWaiting.Clear();
                HarborImportWaiting.Clear();
                Inspection = null;
                CargoExports = DirectRoadDeliveries = DirectRailDeliveries = FreightTruckLegs = 0;
                FreightRoadTileTrips = 0;
                FilledJobs = 0;
            }
        }

        private sealed partial class TrafficCalculation
        {
            private struct Cluster
            {
                internal int Road;
                internal int WorkerPoint, JobPoint;
                internal int Workers;
                internal int Jobs;
                internal int WorkerAccessCost;
                internal int JobAccessCost;
                internal int FirstFilled;
                internal int FirstAssigned;
                internal int Filled;
                internal int Assigned;
                internal int DistributedWorkers;
                internal int DistributedJobs;
                internal long CommuteTotal;
                internal int NextAtRoad;
                internal int TransitAccess;
                internal int TransitBoarded;
                internal int TransitHired;
                internal bool Parking;
                internal int FirstParkingTrips, ParkingTrips;
            }

            private readonly CitySimulation _city;
            private readonly List<Cluster> _clusters = new List<Cluster>();
            private readonly Dictionary<int, int> _clusterByRoad = new Dictionary<int, int>();
            private readonly List<(int Lot, int Cluster, int Road, int Count, bool Home)> _lots =
                new List<(int, int, int, int, bool)>();
            private readonly int[] _representative = new int[GridSize * GridSize];
            private readonly int[] _localParent = new int[GridSize * GridSize];
            private readonly RoadConnections[] _exits = new RoadConnections[GridSize * GridSize];
            private readonly byte[] _capacity = new byte[GridSize * GridSize];
            private readonly HashSet<int> _fastRoads = new HashSet<int>();
            private readonly byte[] _signalDelay = new byte[GridSize * GridSize];
            private readonly Dictionary<int, int> _signalPreferences = new Dictionary<int, int>();
            private readonly int[] _localRoads = new int[TrafficClusterSize * TrafficClusterSize];
            private readonly int[] _firstFlow = new int[GridSize * GridSize];
            private readonly List<int> _loadedRoads = new List<int>();
            private int[] _seen = new int[GridSize * GridSize];
            private int[] _distance = new int[GridSize * GridSize];
            private int[] _parent = new int[GridSize * GridSize];
            private readonly List<(int Road, int Cost)> _frontier = new List<(int, int)>();
            private TrafficResult _result;
            private HashSet<int>.Enumerator _roads;
            private SortedSet<int>.Enumerator _portsToCollect;
            private bool _marinePortsCopied;
            private int _consumer, _source, _workers, _workerCount, _jobsLeft, _jobCount, _lot, _pass, _search, _loadedRoad;
            private bool _distributing;
            private int _zoneLotCount, _zoneLotTrips, _zoneLotCommute;
            private int _trafficScale;
            private bool _directional;
            private uint[] _turnExits;
            private byte[] _maneuvers;
            private const int TrafficStateCount = RoadEditRules.NoHeading + 1;
            private readonly HashSet<int> _restrictedPatches = new HashSet<int>();

            private static int TrafficPatch(int road) =>
                road / GridSize / TrafficClusterSize * GridSize + road % GridSize / TrafficClusterSize;

            private int StateRoad(int state) => _directional ? state / TrafficStateCount : state;
            private int RoadState(int road, int heading) => _directional ? road * TrafficStateCount + heading : road;
            private bool _roadsCopied;
            internal bool Active { get; private set; }
            internal bool UseWorker => (HasCommuters || HasActiveTransit || HasCargo) && _clusters.Count + CargoClusterCount >= BackgroundClusterThreshold;
            private bool HasCommuters => _jobCount != 0 && _workerCount != 0;

            internal TrafficCalculation(CitySimulation city) => _city = city;

            internal void Cancel() => Active = false;

            internal void Begin(TrafficResult result)
            {
                _directional = _city.Roads.UsesDirectedRoads;
                _restrictedPatches.Clear();
                _signalPreferences.Clear();
                if (_directional)
                    foreach (var edit in _city.Roads.Edits)
                    {
                        if (!RoadGraph.ChangesTurns(edit.Value)) continue;
                        _restrictedPatches.Add(TrafficPatch(edit.Key));
                        int maneuver = _city.Roads.MedianManeuver(edit.Key / GridSize, edit.Key % GridSize);
                        if (maneuver != 0) _restrictedPatches.Add(TrafficPatch(edit.Key + Step(maneuver & 3)));
                    }
                if (_directional && _turnExits == null)
                {
                    _turnExits = new uint[GridSize * GridSize];
                    _maneuvers = new byte[_turnExits.Length];
                    _seen = new int[GridSize * GridSize * TrafficStateCount];
                    _distance = new int[_seen.Length];
                    _parent = new int[_seen.Length];
                }
                // Keep fractional car loads when parking reduces a trip, even for a single commuter.
                _trafficScale = _city._parkingCoverage.Count == 0 ? 1 : 100;
                _result = result;
                result.Clear();
                if (_city._inspectedTrafficRoad >= 0)
                {
                    int road = _city._inspectedTrafficRoad;
                    result.Inspection = new TrafficFlowSnapshot(road, _city.TrafficInspectionDirections(road), _trafficScale, _city.TickCount);
                }
                Array.Clear(_representative, 0, _representative.Length);
                Array.Clear(_firstFlow, 0, _firstFlow.Length);
                _clusters.Clear();
                _clusterByRoad.Clear();
                _lots.Clear();
                _loadedRoads.Clear();
                _fastRoads.Clear();
                foreach (int road in _city.Roads.OverpassCrossings)
                {
                    _restrictedPatches.Add(TrafficPatch(road));
                    // Diamond decks include road graph nodes without a surface road cell.
                    int x = road / GridSize, z = road % GridSize;
                    if (_city._cells[x, z].Type != CellType.Road && _city.Roads.IsDiamondDeck(x, z))
                        CopyRoad(road);
                }
                _frontier.Clear();
                _consumer = _source = _workers = _workerCount = _jobsLeft = _jobCount = _lot = _pass = _loadedRoad = 0;
                _zoneLotCount = _zoneLotTrips = _zoneLotCommute = 0;
                _distributing = false;
                _roadsCopied = false;
                _marinePortsCopied = _city._marinePorts.Count == 0;
                _portsToCollect = _city._marinePorts.GetEnumerator();
                _roads = _city._utilityRoads.GetEnumerator();
                PrepareTransitCatchments();
                ResetCargo();
                PrepareRailFreight();
                Active = true;
            }

            internal bool Prepare(ref int budget)
            {
                while (budget > 0 && _consumer < _city._orderedConsumers.Count)
                {
                    CollectLot(_city._orderedConsumers[_consumer++]);
                    budget--;
                }
                if (_consumer != _city._orderedConsumers.Count) return false;
                while (!_marinePortsCopied && budget > 0)
                {
                    if (!_portsToCollect.MoveNext())
                    {
                        _marinePortsCopied = true;
                        break;
                    }
                    int port = _portsToCollect.Current;
                    int x = port / GridSize, z = port % GridSize;
                    CityCell cell = _city._cells[x, z];
                    if (cell.Model == BuildingModel.CargoPort)
                        CollectCargo(port, cell, _city.CargoPortRoad(port));
                    budget--;
                }
                if (!_marinePortsCopied) return false;
                if (!HasCommuters && !HasActiveTransit && !HasCargo) return true;
                while (!_roadsCopied && budget > 0)
                {
                    if (!_roads.MoveNext())
                    {
                        _jobsLeft = HasCommuters ? _jobCount : 0;
                        _roadsCopied = true;
                        break;
                    }
                    CopyRoad(_roads.Current);
                    budget--;
                }
                return _roadsCopied;
            }

            private void CopyRoad(int road)
            {
                int x = road / GridSize, z = road % GridSize;
                _exits[road] = _city.Roads.GetVehicleTurns(x, z, RoadEditRules.NoHeading);
                if (_directional)
                {
                    uint turns = 0;
                    for (int arrival = 0; arrival <= RoadEditRules.ViaMedian; arrival++)
                        turns |= (uint)_city.Roads.GetVehicleTurns(x, z, arrival) << (arrival * 4);
                    _turnExits[road] = turns;
                    _maneuvers[road] = (byte)_city.Roads.MedianManeuver(x, z);
                }
                int signal = _city.TrafficLightAnchor(x, z);
                bool signaled = signal >= 0;
                RoadType type = _city._cells[x, z].RoadType;
                if (type == RoadType.Highway)
                {
                    if (_city.Roads.IsDiamondDeck(x, z)) type = RoadType.Street;
                    else _fastRoads.Add(road);
                }
                _capacity[road] = TrafficLightRules.CapacityUnits(RoadCatalog.Capacity(type), signaled);
                _signalDelay[road] = signaled ? (byte)TrafficLightRules.WaitDecitiles(x, z) : (byte)0;
                if (_city.HasCrosswalk(x, z)) _signalDelay[road] += RoadEditRules.CrosswalkDelay;
                int preference = signaled ? TrafficLightRules.SignalPreference(_city.GetSignalSplit(signal)) : 0;
                if (preference != 0) _signalPreferences[road] = preference;
            }

            internal bool Advance(int budget)
            {
                StartTransitPass();
                int searches = 0;
                while (budget > 0)
                {
                    if (_cargoStage)
                    {
                        if (!AdvanceCargo(ref searches)) return false;
                        if (!_cargoStage) _distributing = true;
                    }
                    else if (_distributing)
                    {
                        if (_lot < _lots.Count) DistributeLot();
                        else if (_pass == 0)
                        {
                            _pass = 1;
                            _lot = _source = _workers = 0;
                            _jobsLeft = HasCommuters ? _jobCount : 0;
                            _distributing = false;
                            StartTransitPass();
                        }
                        else
                        {
                            _pass = 2;
                            _distributing = false;
                        }
                    }
                    else if (_pass < 2)
                    {
                        bool searching = _workers > 0 && (_frontier.Count != 0 || HasTransitOffer);
                        if ((_source == _clusters.Count && !searching) || _jobsLeft == 0)
                        {
                            if (HasCargo) StartCargoPass();
                            else _distributing = true;
                            _frontier.Clear();
                        }
                        else if (!searching)
                        {
                            if (_workers == 0 && _frontier.Count != 0) _frontier.Clear();
                            if (searches == TrafficSearchesPerBatch) return false;
                            StartNextSearch();
                            searches++;
                        }
                        else if (HasTransitOffer && (_frontier.Count == 0 || NextTransitOfferCost <= _frontier[0].Cost))
                            VisitTransitOffer();
                        else VisitRoad();
                    }
                    else if (_loadedRoad < _loadedRoads.Count)
                    {
                        int road = _loadedRoads[_loadedRoad++];
                        int flow = _result.RoadLoad[road];
                        int total = PercentLoad(road, flow);
                        if (_result.BusRoadLoad.TryGetValue(road, out int busFlow))
                            _result.BusRoadLoad[road] = total - PercentLoad(road, flow - busFlow * _trafficScale);
                        if (_result.CargoRoads.TryGetValue(road, out CargoRoad cargo))
                        {
                            int privateVehicles = flow - (busFlow + cargo.Trips * (TruckCarEquivalent - 1)) * _trafficScale;
                            cargo.VehicleShare = cargo.Trips * 100 * _trafficScale / privateVehicles;
                            _result.CargoRoads[road] = cargo;
                        }
                        _result.RoadLoad[road] = total;
                        if (total > JammedRoadLoad) _result.HasJam = true;
                    }
                    else
                    {
                        _result.Inspection?.Publish();
                        Active = false;
                        return true;
                    }
                    budget--;
                }
                return false;
            }

            private void CollectLot(int lot)
            {
                int x = lot / GridSize, z = lot % GridSize;
                CityCell cell = _city._cells[x, z];
                bool home = cell.Type == CellType.Residential;
                int count = home ? _city.AgesAt(lot, cell).Workers :
                    _city.OperatingJobs(x, z, cell);
                int road = LotRoad(lot, x, z);
                CollectCargo(lot, cell, road);
                if (count == 0 || road < 0) return;

                if (!IsZoneLot(cell) || cell.IsPlannedZone)
                {
                    CollectCommutes(lot, lot, road, count, home, cell.Type == CellType.Commercial && _city.HasParking(x, z));
                    return;
                }

                // People and jobs are counted once at the anchor. Allocate their commutes over the
                // footprint's access points so two disconnected streets still reach their own sides.
                BuildingLot footprint = _city.GetBuildingLot(x, z);
                int area = footprint.Width * footprint.Depth;
                int previous = 0, tile = 0;
                for (int tx = footprint.MinX; tx <= footprint.MaxX; tx++)
                for (int tz = footprint.MinZ; tz <= footprint.MaxZ; tz++)
                {
                    int tileRoad = _city.FirstAccessRoad(tx, tz, _city.Roads.GetFrontageAccess(tx, tz) & LotEdgeAccess(footprint, tx, tz));
                    int next = count * ++tile / area;
                    if (next > previous)
                        CollectCommutes(lot, CellIndex(tx, tz), tileRoad >= 0 ? tileRoad : road, next - previous, home,
                            cell.Type == CellType.Commercial && _city.HasParking(tx, tz));
                    previous = next;
                }
            }

            private void CollectCommutes(int lot, int accessTile, int road, int count, bool home, bool parking)
            {
                int representative = Representative(road);
                int group = GetTrafficCluster(representative, accessTile, parking);
                Cluster cluster = _clusters[group];
                int accessCost = 0;
                for (int index = road; index != representative; index = _localParent[index])
                    accessCost += RoadStepCost;
                if (home)
                {
                    if (cluster.WorkerPoint == 0) cluster.WorkerPoint = accessTile + 1;
                    cluster.Workers += count;
                    cluster.WorkerAccessCost += accessCost * count;
                    _workerCount += count;
                }
                else
                {
                    if (cluster.JobPoint == 0) cluster.JobPoint = accessTile + 1;
                    cluster.Jobs += count;
                    cluster.JobAccessCost += accessCost * count;
                    _jobCount += count;
                }
                _clusters[group] = cluster;
                _lots.Add((lot, group, road, count, home));
            }

            private int LotRoad(int lot, int x, int z)
            {
                int component = _city._cellComponent[lot];
                if (component == 0) return -1;
                CityCell cell = _city._cells[x, z];
                if (IsFarm(cell.Model)) return _city.FarmRoad(lot, component);
                if (cell.HasBuildingLot) return _city.BuildingAccessRoad(x, z, IsZoneLot(cell) ? component : 0);
                RoadConnections access = _city.Roads.GetFrontageAccess(x, z);
                for (int direction = 0; direction < 4; direction++)
                {
                    if (((int)access & (1 << direction)) == 0) continue;
                    int road = _city.Roads.FrontageRoad(x, z, (RoadConnections)(1 << direction));
                    if (road >= 0 && _city._roadComponent[road] == component) return road;
                }
                return -1;
            }

            // Merge only road entrances that can reach one another in both directions inside the same 8x8 patch.
            // Different sides of a one-way road, bridges and disconnected streets keep independent route seeds.
            private int Representative(int road)
            {
                // Keep individual entrances in patches where a local trunk could bypass a turn restriction.
                if (_restrictedPatches.Contains(TrafficPatch(road))) return road;
                if (_representative[road] != 0) return _representative[road] - 1;
                int patchX = road / GridSize / TrafficClusterSize;
                int patchZ = road % GridSize / TrafficClusterSize;
                int count = 1;
                _localRoads[0] = road;
                _representative[road] = -1;
                _localParent[road] = -1;
                for (int i = 0; i < count; i++)
                {
                    int index = _localRoads[i];
                    RoadConnections exits = _city.Roads.GetVehicleExits(index / GridSize, index % GridSize);
                    for (int direction = 0; direction < 4; direction++)
                    {
                        if (((int)exits & (1 << direction)) == 0) continue;
                        int next = index + Step(direction);
                        int x = next / GridSize, z = next % GridSize;
                        if (_representative[next] != 0 || x / TrafficClusterSize != patchX || z / TrafficClusterSize != patchZ)
                            continue;
                        if (((int)_city.Roads.GetVehicleExits(x, z) & (1 << (direction ^ 1))) == 0) continue;
                        _representative[next] = -1;
                        _localParent[next] = index;
                        _localRoads[count++] = next;
                    }
                }
                for (int i = 0; i < count; i++) _representative[_localRoads[i]] = road + 1;
                return road;
            }

            private void StartNextSearch()
            {
                int sourceIndex = _source++;
                Cluster source = _clusters[sourceIndex];
                _workers = source.Workers;
                StartTransitSearch(sourceIndex);
                if (_workers != 0) BeginRoadSearch(source.Road);
            }

            private void BeginRoadSearch(int road)
            {
                if (++_search == int.MaxValue)
                {
                    Array.Clear(_seen, 0, _seen.Length);
                    _search = 1;
                }
                Queue(RoadState(road, RoadEditRules.NoHeading), TravelCost(road), -1);
            }

            private void VisitRoad()
            {
                var (state, cost) = Pop();
                if (cost != _distance[state]) return;
                int road = StateRoad(state);
                if (_clusterByRoad.TryGetValue(road, out int destination))
                {
                    Cluster source = _clusters[_source - 1];
                    while (destination >= 0)
                    {
                        Cluster target = _clusters[destination];
                        int count = Math.Min(_workers, UnfilledJobs(target));
                        int accessCost = source.WorkerAccessCost / source.Workers;
                        if (count > 0 && cost + accessCost + target.JobAccessCost / target.Jobs <= MaxCommuteCost)
                        {
                            bool selected = false;
                            var inspection = Inspection;
                            for (int cursor = state; cursor >= 0; cursor = _parent[cursor])
                            {
                                int traversed = StateRoad(cursor);
                                AddFlow(traversed, count, target.Parking);
                                if (inspection != null && traversed == inspection.Road) selected = true;
                            }
                            if (selected) ObserveCommute(state, source, target, count,
                                count * (target.Parking ? 100 - ParkingTrafficDiscount : _trafficScale));
                            AssignCommuters(destination, count, cost, transit: false);
                            if (_workers == 0 || _jobsLeft == 0) return;
                        }
                        destination = target.NextAtRoad;
                    }
                }

                QueueRoadNeighbors(state, cost);
            }

            private void QueueRoadNeighbors(int state, int cost)
            {
                int road = StateRoad(state);
                int arrival = _directional ? state % TrafficStateCount : RoadEditRules.NoHeading;
                RoadConnections exits = arrival == RoadEditRules.NoHeading ? _exits[road] :
                    (RoadConnections)((_turnExits[road] >> (arrival * 4)) & 15);
                for (int direction = 0; direction < 4; direction++)
                {
                    if (((int)exits & (1 << direction)) == 0) continue;
                    int next = road + Step(direction);
                    int nextCost = cost + TravelCost(next, direction);
                    int nextArrival = _directional && arrival < 4 &&
                        _maneuvers[road] == RoadGraph.EncodeManeuver(arrival, direction) ?
                        RoadEditRules.ViaMedian : direction;
                    int child = RoadState(next, nextArrival);
                    if (nextCost <= MaxCommuteCost && (_seen[child] != _search || nextCost < _distance[child]))
                        Queue(child, nextCost, state);
                }
            }

            private int UnfilledJobs(Cluster target) => target.Jobs - (_pass == 0 ? target.FirstFilled : target.Filled);

            private void AssignCommuters(int destination, int count, int cost, bool transit)
            {
                _jobsLeft -= count;
                _workers -= count;
                Cluster target = _clusters[destination];
                if (_pass == 0) target.FirstFilled += count;
                else target.Filled += count;
                if (transit) target.TransitHired += count;
                _clusters[destination] = target;

                int sourceIndex = _source - 1;
                Cluster source = _clusters[sourceIndex];
                if (_pass == 0)
                {
                    source.FirstAssigned += count;
                    if (!transit && target.Parking) source.FirstParkingTrips += count;
                }
                else
                {
                    source.Assigned += count;
                    if (!transit && target.Parking) source.ParkingTrips += count;
                    source.CommuteTotal += (long)cost * count;
                    _result.FilledJobs += count;
                }
                if (transit) source.TransitBoarded += count;
                _clusters[sourceIndex] = source;
            }

            private int TravelCost(int road, int heading = RoadEditRules.NoHeading)
            {
                int wait = _signalDelay[road];
                if (_signalPreferences.Count != 0 && _signalPreferences.TryGetValue(road, out int preference))
                    wait = TrafficLightRules.WaitForApproach(wait, preference, heading);
                int baseCost = (_fastRoads.Count != 0 && _fastRoads.Contains(road) ? RoadCatalog.HighwayTravelCost : RoadStepCost) + wait;
                if (_pass == 0) return baseCost;
                int excess = Math.Max(0, PercentLoad(road, _firstFlow[road]) - JammedRoadLoad);
                return baseCost + Math.Min(30, (excess + 9) / 10);
            }

            private int PercentLoad(int road, int flow) => (int)(flow * 400L / (CommuteWaves * _capacity[road] * _trafficScale));

            private void AddFlow(int road, int count, bool parking = false)
            {
                AddScaledFlow(road, count * (parking ? 100 - ParkingTrafficDiscount : _trafficScale));
            }

            private void AddScaledFlow(int road, int count)
            {
                if (_pass == 0) _firstFlow[road] += count;
                else
                {
                    if (_result.RoadLoad[road] == 0) _loadedRoads.Add(road);
                    _result.RoadLoad[road] += count;
                }
            }

            private void DistributeLot()
            {
                var (lot, group, road, count, home) = _lots[_lot++];
                Cluster cluster = _clusters[group];
                int assigned = home
                    ? (_pass == 0 ? cluster.FirstAssigned : cluster.Assigned)
                    : (_pass == 0 ? cluster.FirstFilled : cluster.Filled);
                int total = home ? cluster.Workers : cluster.Jobs;
                int previous = home ? cluster.DistributedWorkers : cluster.DistributedJobs;
                int next = previous + count;
                int trips = (int)((long)next * assigned / total - (long)previous * assigned / total);
                int carAssignments = assigned - (home ? cluster.TransitBoarded : cluster.TransitHired);
                int carTrips = (int)((long)next * carAssignments / total - (long)previous * carAssignments / total);
                if (home) cluster.DistributedWorkers = next == total ? 0 : next;
                else cluster.DistributedJobs = next == total ? 0 : next;
                _clusters[group] = cluster;

                int localFlow = carTrips * _trafficScale;
                if (cluster.Parking) localFlow -= carTrips * ParkingTrafficDiscount;
                else if (home && carAssignments > 0)
                {
                    int parkingTrips = _pass == 0 ? cluster.FirstParkingTrips : cluster.ParkingTrips;
                    localFlow -= (int)((long)carTrips * parkingTrips * ParkingTrafficDiscount / carAssignments);
                }
                int localCost = 0;
                for (int index = road, child = -1; carTrips > 0 && index != cluster.Road; child = index, index = _localParent[index])
                {
                    AddScaledFlow(index, localFlow);
                    var inspection = Inspection;
                    if (inspection != null && index == inspection.Road)
                    {
                        int parent = _localParent[index];
                        inspection.AddLocal(home ? child : parent, home ? parent : child, carTrips, localFlow);
                    }
                    localCost += TravelCost(index);
                }
                if (_pass == 0) return;
                int commute = home && trips > 0 ? (int)((cluster.CommuteTotal + (long)localCost * carAssignments) /
                    (cluster.Assigned * (long)RoadStepCost)) : 0;
                if (_zoneLotCount != 0 || (_lot < _lots.Count && _lots[_lot].Lot == lot))
                {
                    _zoneLotCount += count;
                    _zoneLotTrips += trips;
                    _zoneLotCommute += commute * trips;
                    if (_lot < _lots.Count && _lots[_lot].Lot == lot) return;
                    count = _zoneLotCount;
                    trips = _zoneLotTrips;
                    commute = trips == 0 ? 0 : _zoneLotCommute / trips;
                    if (!home) _result.ZoneLotFilledJobs[lot] = trips;
                    _zoneLotCount = _zoneLotTrips = _zoneLotCommute = 0;
                }
                if (!home) _result.Employment[lot] = (byte)(trips * 100 / count);
                else if (trips > 0) _result.Commute[lot] = (ushort)commute;
            }

            private static int Step(int direction) => direction switch { 0 => -GridSize, 1 => GridSize, 2 => -1, _ => 1 };

            private static bool Before((int Road, int Cost) a, (int Road, int Cost) b) =>
                a.Cost < b.Cost || (a.Cost == b.Cost && a.Road < b.Road);

            private void Queue(int road, int cost, int parent)
            {
                _seen[road] = _search;
                _distance[road] = cost;
                _parent[road] = parent;
                var entry = (road, cost);
                int index = _frontier.Count;
                _frontier.Add(entry);
                while (index > 0)
                {
                    int above = (index - 1) / 2;
                    if (!Before(entry, _frontier[above])) break;
                    _frontier[index] = _frontier[above];
                    index = above;
                }
                _frontier[index] = entry;
            }

            private (int Road, int Cost) Pop()
            {
                var result = _frontier[0];
                int end = _frontier.Count - 1;
                var last = _frontier[end];
                _frontier.RemoveAt(end);
                if (end == 0) return result;
                int index = 0;
                while (index * 2 + 1 < end)
                {
                    int below = index * 2 + 1;
                    if (below + 1 < end && Before(_frontier[below + 1], _frontier[below])) below++;
                    if (!Before(_frontier[below], last)) break;
                    _frontier[index] = _frontier[below];
                    index = below;
                }
                _frontier[index] = last;
                return result;
            }
        }
    }
}
