using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum TransitModeV2 : byte { Bus, Metro, Ferry, RailPassenger, RailFreight }

    [Serializable]
    public struct SavedYard
    {
        public SavedId Owner;
        public int Count;
    }

    // Player-editable public transport: road stops, routes of every mode and freight yards.
    // Bus routes list stop ids; the other modes list the station buildings they serve.
    public sealed class TransitSystemV2
    {
        public const int MaxStopsPerRoute = 12, MaxYardsPerOwner = 4, MaxRoutesPerMode = 16;
        public const int RailYardCost = 850, PortYardCost = 2400, StopCost = 60;
        private readonly List<SavedBusStop> _stops;
        private readonly List<SavedTransitRoute> _routes;
        private readonly List<SavedYard> _yards;
        private int _nextId;

        public TransitSystemV2(SavedBusStop[] stops, SavedTransitRoute[] routes, SavedYard[] yards = null)
        {
            _stops = new List<SavedBusStop>(stops ?? Array.Empty<SavedBusStop>());
            _routes = new List<SavedTransitRoute>(routes ?? Array.Empty<SavedTransitRoute>());
            _yards = new List<SavedYard>(yards ?? Array.Empty<SavedYard>());
            _nextId = 1048000;
            foreach (var stop in _stops) _nextId = Math.Max(_nextId, stop.Id.Index + 1);
            foreach (var route in _routes) _nextId = Math.Max(_nextId, route.Id.Index + 1);
        }

        public int Version { get; private set; }
        public IReadOnlyList<SavedBusStop> Stops => _stops;
        public IReadOnlyList<SavedTransitRoute> Routes => _routes;
        public IReadOnlyList<SavedYard> Yards => _yards;
        public SavedBusStop[] StopArray() => _stops.ToArray();
        public SavedTransitRoute[] RouteArray() => _routes.ToArray();
        public SavedYard[] YardArray() => _yards.ToArray();

        public static int RouteCost(TransitModeV2 mode, int stops) => mode switch
        {
            TransitModeV2.Bus => 300 + 40 * stops,
            TransitModeV2.Metro => 4000 + 900 * stops,
            TransitModeV2.Ferry => 1500 + 300 * stops,
            TransitModeV2.RailPassenger => 2500 + 500 * stops,
            _ => 2000 + 400 * stops
        };

        public static int MonthlyCost(TransitModeV2 mode, int stops) => RouteCost(mode, stops) / 20;

        public int CountRoutes(TransitModeV2 mode)
        {
            int count = 0;
            foreach (var route in _routes) if (route.Mode == (int)mode) count++;
            return count;
        }

        // Reuses a stop on the same edge within 12 m, otherwise creates one.
        public SavedId FindOrAddStop(EntityId edge, float distance, sbyte side, out bool created)
        {
            created = false;
            if (TryFindNearbyStop(edge, distance, side, out var existing)) return existing;
            var id = new SavedId(new EntityId(_nextId++, 1));
            _stops.Add(new SavedBusStop { Id = id, EdgeId = new SavedId(edge), Distance = distance, Side = side });
            created = true;
            Version++;
            return id;
        }

        internal bool TryFindNearbyStop(EntityId edge, float distance, sbyte side, out SavedId id)
        {
            foreach (var stop in _stops)
            {
                if (stop.EdgeId.Value != edge || stop.Side != side || Math.Abs(stop.Distance - distance) >= 12) continue;
                id = stop.Id;
                return true;
            }
            id = default;
            return false;
        }

        public bool HasStop(SavedId id)
        {
            foreach (var stop in _stops) if (Same(stop.Id, id)) return true;
            return false;
        }

        public bool TryGetStop(SavedId id, out SavedBusStop result)
        {
            foreach (var stop in _stops)
                if (Same(stop.Id, id)) { result = stop; return true; }
            result = default;
            return false;
        }

        public bool CanCreateRoute(TransitModeV2 mode, IReadOnlyList<SavedId> stops)
        {
            if (stops == null || stops.Count < 2 || stops.Count > MaxStopsPerRoute || CountRoutes(mode) >= MaxRoutesPerMode) return false;
            for (int i = 0; i < stops.Count; i++)
            {
                if (stops[i].Generation == 0 || (mode == TransitModeV2.Bus && !HasStop(stops[i]))) return false;
                for (int j = 0; j < i; j++) if (Same(stops[i], stops[j])) return false;
            }
            return true;
        }

        public bool TryCreateRoute(TransitModeV2 mode, IReadOnlyList<SavedId> stops, string name, out SavedId id)
        {
            id = default;
            if (!CanCreateRoute(mode, stops)) return false;
            var copy = new SavedId[stops.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = stops[i];
            id = new SavedId(new EntityId(_nextId++, 1));
            _routes.Add(new SavedTransitRoute { Id = id, Name = name ?? "", Mode = (int)mode, Stops = copy });
            Version++;
            return true;
        }

        public bool RemoveRoute(SavedId id)
        {
            for (int i = 0; i < _routes.Count; i++)
            {
                if (!Same(_routes[i].Id, id)) continue;
                _routes.RemoveAt(i);
                Version++;
                return true;
            }
            return false;
        }

        public int YardCount(EntityId owner)
        {
            foreach (var yard in _yards) if (yard.Owner.Value == owner) return yard.Count;
            return 0;
        }

        public bool AddYard(EntityId owner)
        {
            if (!owner.IsValid) return false;
            for (int i = 0; i < _yards.Count; i++)
            {
                if (_yards[i].Owner.Value != owner) continue;
                if (_yards[i].Count >= MaxYardsPerOwner) return false;
                var yard = _yards[i];
                yard.Count++;
                _yards[i] = yard;
                Version++;
                return true;
            }
            _yards.Add(new SavedYard { Owner = new SavedId(owner), Count = 1 });
            Version++;
            return true;
        }

        public bool RemoveYard(EntityId owner)
        {
            for (int i = 0; i < _yards.Count; i++)
            {
                if (_yards[i].Owner.Value != owner) continue;
                var yard = _yards[i];
                if (--yard.Count <= 0) _yards.RemoveAt(i); else _yards[i] = yard;
                Version++;
                return true;
            }
            return false;
        }

        // Freight trains gain two cars per yard at either end, capped for the iPhone 11 budget.
        public int FreightCars(EntityId from, EntityId to) => Math.Min(12, 4 + 2 * (YardCount(from) + YardCount(to)));

        private static bool Same(SavedId a, SavedId b) => a.Index == b.Index && a.Generation == b.Generation;
    }
}
