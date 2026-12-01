using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct HighwayLeg
    {
        internal readonly int Id;
        internal readonly HighwayGeometry Geometry;
        internal readonly ElevatedHighway Deck;
        internal readonly bool Forward;
        internal readonly DiamondRamp Ramp;
        internal readonly HighwayRamp Preset;
        internal readonly DiamondInterchange Diamond;
        private readonly float _offset, _limit;
        private float FullLength => Deck?.Length ?? Geometry.Arc.Length * ElevatedHighway.TileSize;
        internal float Length => Preset?.Length ?? Ramp?.Length ?? (_limit > 0f ? _limit : FullLength);

        internal HighwayLeg(int id, HighwayGeometry geometry, ElevatedHighway deck, bool forward)
        {
            Id = id; Geometry = geometry; Deck = deck; Forward = forward;
            Ramp = null; Diamond = null; Preset = null; _offset = _limit = 0f;
        }

        private HighwayLeg(HighwayLeg source, float offset, float length)
        {
            Id = source.Id; Geometry = source.Geometry; Deck = source.Deck; Forward = source.Forward;
            Ramp = null; Diamond = null; Preset = null; _offset = offset; _limit = length;
        }

        internal HighwayLeg(DiamondInterchange diamond, DiamondRamp ramp)
        {
            Id = 0; Geometry = null; Deck = null; Forward = ramp.Forward;
            Diamond = diamond; Ramp = ramp; Preset = null; _offset = _limit = 0f;
        }

        internal HighwayLeg(HighwayRamp ramp)
        {
            Id = 0; Geometry = null; Deck = null; Forward = ramp.Saved.forward;
            Diamond = null; Ramp = null; Preset = ramp; _offset = _limit = 0f;
        }

        internal HighwayLeg Trim(float start, float end) => new HighwayLeg(this, start, end - start);

        internal RoadPoint Endpoint(bool entry, out RoadPoint direction)
        {
            RoadPoint point = Geometry.Offset(entry == Forward ? 0f : 1f, 0f, out direction);
            if (!Forward) direction *= -1f;
            return point;
        }

        internal float EndpointHeight(bool entry)
        {
            float parameter = entry == Forward ? 0f : 1f;
            if (Deck != null) return Deck.Height(parameter);
            RoadPoint point = Geometry.Offset(parameter, 0f, out _);
            return WorldTerrain.SurfaceY(point.X * ElevatedHighway.TileSize, point.Z * ElevatedHighway.TileSize, ElevatedHighway.TileSize);
        }

        internal RoadPoint Sample(float distance, bool outer, out float elevation, out RoadPoint direction, out float grade)
        {
            if (Preset != null) return Preset.Sample(distance, out direction, out elevation, out grade);
            if (Ramp != null) return Ramp.Sample(distance, out direction, out elevation, out grade);
            float traveled = distance + _offset;
            float s = Forward ? traveled : FullLength - traveled;
            RoadPoint point;
            if (Deck == null)
            {
                point = Geometry.Arc.Sample(s / ElevatedHighway.TileSize, out direction);
                elevation = WorldTerrain.SurfaceY(point.X * ElevatedHighway.TileSize, point.Z * ElevatedHighway.TileSize, ElevatedHighway.TileSize);
                grade = 0f;
            }
            else
            {
                float parameter = Deck.ParameterAt(s);
                point = Geometry.Offset(parameter, 0f, out direction);
                elevation = Deck.HeightAtDistance(s);
                grade = Deck.GradeAtDistance(s) * (Forward ? 1f : -1f);
            }
            if (!Forward) direction *= -1f;
            return point + direction.Right * (outer ? .8f : .34f);
        }
    }

    public sealed partial class CitySimulation
    {
        internal int HighwayNetworkVersion { get; private set; }

        // A deck is its own segment, independent of every road or track beneath it.
        // End-to-end joins must agree in both bearing and elevation.
        internal bool TryFindHighwayRoute(RoadPoint origin, RoadPoint destination, List<HighwayLeg> result)
        {
            result.Clear();
            var legs = new List<HighwayLeg>((_highways.Count + _elevatedHighways.Count) * 2);
            foreach (var entry in _highways)
            {
                legs.Add(new HighwayLeg(entry.Key, entry.Value, null, true));
                legs.Add(new HighwayLeg(entry.Key, entry.Value, null, false));
            }
            foreach (var entry in _elevatedHighways)
            {
                legs.Add(new HighwayLeg(entry.Key, entry.Value.Geometry, entry.Value, true));
                legs.Add(new HighwayLeg(entry.Key, entry.Value.Geometry, entry.Value, false));
            }
            var entries = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < legs.Count; i++)
            {
                var key = EndpointKey(legs[i].Endpoint(entry: true, out _));
                if (!entries.TryGetValue(key, out var values)) entries.Add(key, values = new List<int>());
                values.Add(i);
            }
            if (!entries.TryGetValue(EndpointKey(origin), out var starting)) return false;
            var prev = new int[legs.Count];
            Array.Fill(prev, -2);
            var pending = new Queue<int>();
            foreach (int i in starting)
            {
                if (!Same(origin, legs[i].Endpoint(entry: true, out _))) continue;
                prev[i] = -1;
                pending.Enqueue(i);
            }
            while (pending.Count != 0)
            {
                int i = pending.Dequeue();
                RoadPoint end = legs[i].Endpoint(entry: false, out var direction);
                if (Same(end, destination))
                {
                    for (int p = i; p != -1; p = prev[p]) result.Add(legs[p]);
                    result.Reverse();
                    return true;
                }
                if (!entries.TryGetValue(EndpointKey(end), out var outgoing)) continue;
                foreach (int next in outgoing)
                {
                    if (prev[next] != -2) continue;
                    RoadPoint start = legs[next].Endpoint(entry: true, out var bearing);
                    if (!Same(end, start) || RoadPoint.Dot(direction, bearing) < .9999f ||
                        Math.Abs(legs[i].EndpointHeight(false) - legs[next].EndpointHeight(true)) > .04f) continue;
                    prev[next] = i;
                    pending.Enqueue(next);
                }
            }
            return false;

            static bool Same(RoadPoint a, RoadPoint b) => (a - b).LengthSquared < 1e-6f;
            static (int, int) EndpointKey(RoadPoint p) => ((int)Math.Round(p.X * 256f), (int)Math.Round(p.Z * 256f));
        }
    }
}
