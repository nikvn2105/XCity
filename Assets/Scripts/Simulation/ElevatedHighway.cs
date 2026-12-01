using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct SavedElevatedHighway
    {
        public RoadSegment segment;
        public byte level;
        public float[] piers;
        public float datum;
        public byte endFlags;
    }

    internal enum HighwayDeckQuote { Ready, Geometry, Banks, Ramp, Clearance, Supports, Funds }

    internal sealed class ElevatedHighway
    {
        internal const byte StartHigh = 1, EndHigh = 2;
        internal const float TileSize = 4f;
        internal const float LevelRise = CitySimulation.OverpassRise;
        internal const float DeckThickness = .32f;
        internal const float MaximumGrade = .28f;
        internal const float MaxPierSpacing = 8f * TileSize;
        internal const float RoadClearance = 2.15f;
        internal const float RailClearance = 2.45f;
        internal const float BuildingClearance = 8f;
        private readonly float[] _distance;
        private readonly float _start, _end, _top;
        internal readonly HighwayGeometry Geometry;
        internal readonly byte Level, EndFlags;
        internal readonly float Datum;
        internal readonly float RampUp, RampDown;
        internal float Length => _distance[_distance.Length - 1];
        internal readonly Dictionary<int, float> Piers = new Dictionary<int, float>();

        internal ElevatedHighway(HighwayGeometry geometry, byte level, float start, float end, float datum = 0f, byte endFlags = 0)
        {
            Geometry = geometry;
            Level = level;
            Datum = datum;
            EndFlags = endFlags;
            _top = datum == 0f ? Math.Max(start, end) + level * LevelRise : datum;
            _start = (endFlags & StartHigh) != 0 ? _top : start;
            _end = (endFlags & EndHigh) != 0 ? _top : end;
            _distance = new float[geometry.Steps + 1];
            RoadPoint previous = geometry.Offset(0f, 0f, out _);
            for (int i = 1; i < _distance.Length; i++)
            {
                var point = geometry.Offset(i / (float)geometry.Steps, 0f, out _);
                _distance[i] = _distance[i - 1] + (point - previous).Length * TileSize;
                previous = point;
            }

            // Smoothstep reaches 1.5 times the mean grade at mid-ramp. Reserve enough
            // distance for the inside shoulder of an 8-cell-radius curve as well.
            float grade = MaximumGrade * (1f - HighwayGeometry.HalfWidth / HighwayGeometry.MinimumRadius);
            RampUp = 1.5f * (_top - _start) / grade;
            RampDown = 1.5f * (_top - _end) / grade;
        }

        internal bool FitsRamps => Length >= RampUp + RampDown + TileSize;

        internal float DistanceAt(float parameter)
        {
            float index = Math.Max(0f, Math.Min(1f, parameter)) * Geometry.Steps;
            int i = Math.Min((int)index, Geometry.Steps - 1);
            return _distance[i] + (_distance[i + 1] - _distance[i]) * (index - i);
        }

        internal float ParameterAt(float distance)
        {
            distance = Math.Max(0f, Math.Min(Length, distance));
            int index = Array.BinarySearch(_distance, distance);
            if (index >= 0) return index / (float)Geometry.Steps;
            index = ~index;
            return (index - 1 + (distance - _distance[index - 1]) /
                (_distance[index] - _distance[index - 1])) / Geometry.Steps;
        }

        internal float Height(float parameter) => HeightAtDistance(DistanceAt(parameter));

        internal float HeightAtDistance(float distance)
        {
            if (distance < RampUp) return Blend(_start, _top, distance / RampUp);
            if (distance > Length - RampDown) return Blend(_end, _top, (Length - distance) / RampDown);
            return _top;

            static float Blend(float low, float high, float t)
            {
                t = Math.Max(0f, Math.Min(1f, t));
                return low + (high - low) * t * t * (3f - 2f * t);
            }
        }

        internal float GradeAtDistance(float distance)
        {
            if (distance < RampUp) return Slope(distance / RampUp, (_top - _start) / RampUp);
            if (distance > Length - RampDown) return -Slope((Length - distance) / RampDown, (_top - _end) / RampDown);
            return 0f;

            static float Slope(float t, float heightPerLength) => t <= 0f || t >= 1f
                ? 0f : 6f * t * (1f - t) * heightPerLength;
        }

        internal float Clearance(int x, int z, HighwayGeometry.Slice tile)
        {
            float a = Height(tile.First / (float)Geometry.Steps);
            float b = Height((tile.Last + 1f) / Geometry.Steps);
            return Math.Min(a, b) - DeckThickness - WorldTerrain.GetSurface(x, z).MaxY;
        }
    }
}
