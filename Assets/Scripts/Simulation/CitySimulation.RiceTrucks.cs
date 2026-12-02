using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum RiceTruckPhase : byte { Loading, LeavingMill, Outbound, Docking, Unloading, LeavingMarket, Returning, Parking }

    [Serializable]
    internal struct SavedRiceTruck
    {
        public int origin, market, road, arrival, units;
        public RiceTruckPhase phase;
        public bool returningCargo;
    }

    internal sealed class RiceTruckTrip
    {
        internal SavedRiceTruck State;
        internal List<int> Path = new List<int>();
        internal int PathStart, Step, PathVersion = -1, PathEndpoints = -1;
        internal int PreviousRoad, PreviousHeading;
        internal bool Waiting;
        internal bool GoingToMarket => State.phase <= RiceTruckPhase.Unloading && !State.returningCargo;
    }

    public sealed partial class CitySimulation
    {
        internal const int RiceTruckSchemaVersion = RiceMillSchemaVersion + 1;
        internal const int RiceTruckCapacity = RiceMillRate;

        private SortedDictionary<int, RiceTruckTrip> _riceTrucks;
        internal SortedDictionary<int, RiceTruckTrip> RiceTrucks => _riceTrucks;
        private List<int> _finishedRiceTrucks;
        private List<int> _riceTruckProbe;

        private int ReservedReturnSpace(int mill) => _riceTrucks?.GetValueOrDefault(mill)?.State.units ?? 0;
        private static int FreeMarketDemand(ProduceMarket market) => FarmMarketDemand - market.Received - market.Reserved;

        private int AdvanceRiceTrucks()
        {
            if (_riceTrucks == null) return 0;
            int delivered = 0;
            foreach (var trip in _riceTrucks.Values)
                if (trip.GoingToMarket && trip.State.market >= 0 &&
                    _produceMarkets?.TryGetValue(trip.State.market, out var market) == true)
                    market.Reserved += trip.State.units;

            foreach (var trip in _riceTrucks.Values)
            {
                ref var state = ref trip.State;
                trip.PreviousRoad = state.road;
                trip.PreviousHeading = RiceTruckHeading(trip);
                if (trip.GoingToMarket && (state.market < 0 || _produceMarkets?.ContainsKey(state.market) != true))
                    RedirectRiceTruck(trip);
                switch (state.phase)
                {
                    case RiceTruckPhase.Loading:
                        if (trip.PathVersion != Roads.Version || trip.PathEndpoints != _farmDeliveryEndpointVersion)
                            FindRiceTruckRoute(trip, state.market);
                        if (trip.Waiting) break;
                        state.phase = RiceTruckPhase.LeavingMill;
                        break;
                    case RiceTruckPhase.LeavingMill:
                    case RiceTruckPhase.Outbound:
                        state.phase = RiceTruckPhase.Outbound;
                        MoveRiceTruck(trip, state.market, RiceTruckPhase.Docking);
                        break;
                    case RiceTruckPhase.Docking:
                        state.phase = RiceTruckPhase.Unloading;
                        break;
                    case RiceTruckPhase.Unloading:
                        var market = _produceMarkets[state.market];
                        market.Reserved -= state.units;
                        market.Received += state.units;
                        market.RiceReceived += state.units;
                        _riceMills[state.origin].Delivered += state.units;
                        delivered += state.units;
                        (_farmShipments ??= new List<FarmShipment>()).Add(
                            new FarmShipment(state.origin, state.market, trip.PathStart, state.units, trip.Path, simulated: true));
                        state.units = 0;
                        state.phase = RiceTruckPhase.LeavingMarket;
                        break;
                    case RiceTruckPhase.LeavingMarket:
                        state.phase = RiceTruckPhase.Returning;
                        state.arrival = -1;
                        trip.PathVersion = -1;
                        trip.Waiting = false;
                        break;
                    case RiceTruckPhase.Returning:
                        MoveRiceTruck(trip, state.origin, RiceTruckPhase.Parking);
                        break;
                    case RiceTruckPhase.Parking:
                        _riceMills[state.origin].Stock += state.units;
                        (_finishedRiceTrucks ??= new List<int>()).Add(state.origin);
                        break;
                }
            }

            if (_finishedRiceTrucks != null)
            {
                foreach (int origin in _finishedRiceTrucks) _riceTrucks.Remove(origin);
                _finishedRiceTrucks.Clear();
            }
            return delivered;
        }

        private void DispatchRiceTrucks()
        {
            if (_riceMills == null) return;
            foreach (var (origin, mill) in _riceMills)
            {
                if (mill.Stock == 0 || !_powered[origin] || _riceTrucks?.ContainsKey(origin) == true) continue;
                foreach (var route in mill.Routes)
                {
                    var market = _produceMarkets[route.Market];
                    int units = Math.Min(Math.Min(mill.Stock, RiceTruckCapacity), FreeMarketDemand(market));
                    if (units <= 0) continue;

                    var trip = new RiceTruckTrip
                    {
                        State = new SavedRiceTruck { origin = origin, market = route.Market, road = route.Source,
                            arrival = -1, units = units, phase = RiceTruckPhase.Loading },
                        PreviousRoad = route.Source,
                        PreviousHeading = -1
                    };
                    if (!TryFindFarmPath(route.Source, route.Destination, trip.Path)) continue;
                    trip.PathStart = route.Source;
                    trip.PathVersion = Roads.Version;
                    trip.PathEndpoints = _farmDeliveryEndpointVersion;
                    (_riceTrucks ??= new SortedDictionary<int, RiceTruckTrip>()).Add(origin, trip);
                    mill.Stock -= units;
                    market.Reserved += units;
                    break;
                }
            }
        }

        private void RedirectRiceTruck(RiceTruckTrip trip)
        {
            ref var state = ref trip.State;
            int replacement = -1, best = int.MaxValue;
            _riceTruckProbe ??= new List<int>();
            if (_produceMarkets != null)
                foreach (var candidate in _produceMarkets)
                {
                    if (FreeMarketDemand(candidate.Value) < state.units) continue;
                    foreach (int end in candidate.Value.Roads.AsSpan(0, candidate.Value.RoadCount))
                        if (TryFindFarmPath(state.road, end, _riceTruckProbe, state.arrival) && _riceTruckProbe.Count < best)
                        {
                            replacement = candidate.Key;
                            best = _riceTruckProbe.Count;
                        }
                }
            if (replacement >= 0)
            {
                FindRiceTruckRoute(trip, replacement);
                _produceMarkets[replacement].Reserved += state.units;
                state.market = replacement;
                state.phase = RiceTruckPhase.Outbound;
                return;
            }
            state.market = -1;
            state.returningCargo = true;
            state.phase = RiceTruckPhase.Returning;
            trip.PathVersion = -1;
        }

        private bool FindRiceTruckRoute(RiceTruckTrip trip, int target)
        {
            int road = trip.State.road;
            Span<int> roads = stackalloc int[8];
            int count = CollectFarmRoads(target, roads, frontageOnly: true);
            trip.Path = new List<int>();
            trip.Step = 0;
            trip.PathStart = road;
            trip.PathVersion = Roads.Version;
            trip.PathEndpoints = _farmDeliveryEndpointVersion;
            int nearest = int.MaxValue;
            for (int i = 0; i < count; i++)
                if (TryFindFarmPath(road, roads[i], _farmRouteScratch, trip.State.arrival) && _farmRouteScratch.Count < nearest)
                {
                    nearest = _farmRouteScratch.Count;
                    trip.Path.Clear();
                    trip.Path.AddRange(_farmRouteScratch);
                }
            trip.Waiting = nearest == int.MaxValue;
            return !trip.Waiting;
        }

        private void MoveRiceTruck(RiceTruckTrip trip, int target, RiceTruckPhase arrived)
        {
            if (trip.PathVersion != Roads.Version || trip.PathEndpoints != _farmDeliveryEndpointVersion)
                FindRiceTruckRoute(trip, target);
            if (trip.Waiting || trip.Step == trip.Path.Count && !IsRiceTruckFrontage(trip.State.road, target))
            {
                trip.Waiting = true;
                return;
            }
            ref var state = ref trip.State;
            if (trip.Step < trip.Path.Count)
            {
                int direction = trip.Path[trip.Step++];
                int x = state.road / GridSize, z = state.road % GridSize;
                state.arrival = Roads.NextArrival(x, z, Roads.ArrivalHeading(x, z, state.arrival), direction);
                state.road += direction switch { 0 => -GridSize, 1 => GridSize, 2 => -1, _ => 1 };
                return;
            }
            state.phase = arrived;
        }

        private bool IsRiceTruckFrontage(int road, int target)
        {
            Span<int> roads = stackalloc int[8];
            int count = CollectFarmRoads(target, roads, frontageOnly: true);
            return roads[..count].IndexOf(road) >= 0;
        }

        internal int RiceTruckHeading(RiceTruckTrip trip)
        {
            int road = trip.State.road;
            if (trip.State.arrival >= 0) return Roads.ArrivalHeading(road / GridSize, road % GridSize, trip.State.arrival);
            return trip.Step < trip.Path.Count ? trip.Path[trip.Step] : -1;
        }

        internal int RiceTruckMarketReserved(int market) =>
            _produceMarkets?.GetValueOrDefault(market)?.Reserved ?? 0;

        private void SaveRiceTrucks(CitySnapshot snapshot)
        {
            if (!(_riceTrucks?.Count > 0)) return;
            snapshot.riceTrucks = new SavedRiceTruck[_riceTrucks.Count];
            int i = 0;
            foreach (var trip in _riceTrucks.Values) snapshot.riceTrucks[i++] = trip.State;
        }

        private bool RestoreRiceTrucks(CitySnapshot snapshot)
        {
            if (snapshot.riceTrucks == null || snapshot.riceTrucks.Length == 0) return true;
            if (snapshot.schemaVersion < RiceTruckSchemaVersion || _riceMills == null ||
                snapshot.riceTrucks.Length > _riceMills.Count) return false;
            _riceTrucks = new SortedDictionary<int, RiceTruckTrip>();
            foreach (var state in snapshot.riceTrucks)
            {
                if ((uint)state.road >= GridSize * GridSize || state.arrival < -1 || state.arrival >= RoadEditRules.NoHeading ||
                    state.phase > RiceTruckPhase.Parking || state.units < 0 || state.units > RiceTruckCapacity ||
                    !_riceMills.TryGetValue(state.origin, out var mill) || mill.Stock + state.units > RiceMillCapacity ||
                    _riceTrucks.ContainsKey(state.origin) || state.market < -1 || state.market >= GridSize * GridSize ||
                    (state.phase <= RiceTruckPhase.Unloading || state.returningCargo) != (state.units > 0) ||
                    state.returningCargo && state.phase < RiceTruckPhase.Returning ||
                    state.phase <= RiceTruckPhase.Unloading && state.market == state.origin) return false;
                var trip = new RiceTruckTrip { State = state, PathStart = state.road, PreviousRoad = state.road, PreviousHeading = -1 };
                if (trip.GoingToMarket && _produceMarkets?.TryGetValue(state.market, out var market) == true)
                {
                    market.Reserved += state.units;
                    if (market.Reserved > FarmMarketDemand) return false;
                }
                _riceTrucks.Add(state.origin, trip);
            }
            return true;
        }
    }
}
