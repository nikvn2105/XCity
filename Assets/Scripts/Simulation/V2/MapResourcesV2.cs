using System;
using System.Collections.Generic;

namespace XCity.V2
{
    [Serializable]
    public struct ForestStockRecord
    {
        public int Cell, Units;
        public long HarvestDay;
    }

    internal sealed class MapResourcesV2
    {
        private const int CellSize = 64;
        internal const int WoodShipment = 10;
        internal const int ForestCapacity = 300;
        private const int DailyRecovery = 5;
        private readonly ContinuousHeightmap _terrain;
        private readonly int _side;
        private readonly Dictionary<int, ForestStockRecord> _forest = new Dictionary<int, ForestStockRecord>();
        private readonly HashSet<EntityId> _suppliedToday = new HashSet<EntityId>();
        private Vec2[] _railApproaches;
        private long _day = 1;
        internal long Day
        {
            get => _day;
            set
            {
                if (value == _day) return;
                _day = value;
                _suppliedToday.Clear();
            }
        }
        internal int WoodCredit { get; set; }

        internal MapResourcesV2(ContinuousHeightmap terrain)
        {
            _terrain = terrain;
            _side = (int)Math.Ceiling(terrain.WorldSize / CellSize);
        }

        internal int ForestNear(Vec2 point)
        {
            int cx = (int)(point.X / CellSize), cz = (int)(point.Z / CellSize);
            float best = 112 * 112;
            int result = -1;
            for (int x = Math.Max(0, cx - 2); x <= Math.Min(_side - 1, cx + 2); x++)
            for (int z = Math.Max(0, cz - 2); z <= Math.Min(_side - 1, cz + 2); z++)
            {
                var center = new Vec2((x + .5f) * CellSize, (z + .5f) * CellSize);
                float distance = Vec2.DistanceSq(center, point);
                if (distance >= best || !_terrain.IsLand(center.X, center.Z)) continue;
                int treeSamples = 0;
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var sample = center + new Vec2(dx * 20, dz * 20);
                    if (_terrain.SampleLandCover(sample) == 10 && _terrain.IsLand(sample.X, sample.Z)) treeSamples++;
                }
                if (treeSamples < 5) continue;
                result = x * _side + z;
                best = distance;
            }
            return result;
        }

        internal int Stock(int cell)
        {
            if (cell < 0 || cell >= _side * _side) return 0;
            if (!_forest.TryGetValue(cell, out var data)) return ForestCapacity;
            long idle = Math.Clamp(Day - data.HarvestDay - 1, 0, ForestCapacity / DailyRecovery);
            return Math.Min(ForestCapacity, data.Units + (int)idle * DailyRecovery);
        }

        internal bool CanHarvest(int cell) => Stock(cell) >= WoodShipment &&
            (!_forest.TryGetValue(cell, out var data) || data.HarvestDay < Day);

        internal bool CompleteHarvest(int cell)
        {
            if (!CanHarvest(cell)) return false;
            _forest[cell] = new ForestStockRecord { Cell = cell, Units = Stock(cell) - WoodShipment, HarvestDay = Day };
            return true;
        }

        internal ForestStockRecord[] CaptureForest()
        {
            var records = new List<ForestStockRecord>(_forest.Count);
            foreach (var pair in _forest)
                if (Stock(pair.Key) < ForestCapacity || pair.Value.HarvestDay == Day) records.Add(pair.Value);
            records.Sort((a, b) => a.Cell.CompareTo(b.Cell));
            return records.ToArray();
        }

        internal bool NeedsWood(EntityId receiver) => !_suppliedToday.Contains(receiver);

        internal bool DeliverWood(int cell, EntityId receiver)
        {
            if (!receiver.IsValid || !NeedsWood(receiver) || !CompleteHarvest(cell)) return false;
            _suppliedToday.Add(receiver);
            return true;
        }

        internal SavedId[] CaptureWoodReceivers()
        {
            var ids = new List<EntityId>(_suppliedToday);
            ids.Sort((a, b) => a.Index == b.Index ? a.Generation.CompareTo(b.Generation) : a.Index.CompareTo(b.Index));
            return ids.ConvertAll(id => new SavedId(id)).ToArray();
        }

        internal void RestoreForest(ForestStockRecord[] records, SavedId[] woodReceivers, long tick, int credit)
        {
            Day = GameClock.DayAt(Math.Max(0, tick));
            WoodCredit = Math.Max(0, credit);
            _forest.Clear();
            _suppliedToday.Clear();
            foreach (var receiver in woodReceivers ?? Array.Empty<SavedId>())
                if (receiver.Value.IsValid) _suppliedToday.Add(receiver.Value);
            foreach (var record in records ?? Array.Empty<ForestStockRecord>())
            {
                if (record.Cell < 0 || record.Cell >= _side * _side || record.Units < 0 ||
                    record.Units > ForestCapacity || record.HarvestDay < 1 || record.HarvestDay > Day ||
                    _forest.ContainsKey(record.Cell))
                    throw new ArgumentException("Invalid forest stock record.");
                _forest.Add(record.Cell, record);
            }
        }

        internal int TakeWoodCredit(int importCost)
        {
            int credit = Math.Min(importCost / 10, WoodCredit);
            WoodCredit = 0;
            return credit;
        }

        internal int WindBonus(Vec2 point)
        {
            float baseHeight = _terrain.NaturalHeight(point);
            float shelter = 0;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                float height = _terrain.NaturalHeight(point + new Vec2(dx * 72, dz * 72));
                shelter += Math.Clamp((height - baseHeight) / 18f, 0, 1);
            }
            float exposure = 1f - shelter / 8f;
            return Math.Clamp((int)MathF.Round(30 * exposure * (.6f + .4f * Math.Clamp(baseHeight / 40f, 0, 1))), 0, 30);
        }

        internal bool OreSurvey(Vec2 point) => _terrain.NaturalHeight(point) >= 28f &&
            _terrain.SampleLandCover(point) == 60;

        internal bool TrySnapRailApproach(Vec2 point, out Vec2 gate)
        {
            _railApproaches ??= FindRailApproaches();
            gate = point;
            float best = 18 * 18;
            foreach (var candidate in _railApproaches)
            {
                float distance = Vec2.DistanceSq(point, candidate);
                if (distance >= best || !_terrain.IsLand(candidate.X, candidate.Z)) continue;
                best = distance;
                gate = candidate;
            }
            return best < 18 * 18;
        }

        private Vec2[] FindRailApproaches()
        {
            var result = new List<Vec2>(4);
            float size = _terrain.WorldSize;
            for (int side = 0; side < 4; side++)
            {
                int best = int.MaxValue;
                Vec2 at = default;
                Vec2 into = side switch { 0 => new Vec2(1, 0), 1 => new Vec2(-1, 0), 2 => new Vec2(0, 1), _ => new Vec2(0, -1) };
                for (float along = 64; along <= size - 64; along += 32)
                {
                    var candidate = side switch
                    {
                        0 => new Vec2(16, along), 1 => new Vec2(size - 16, along),
                        2 => new Vec2(along, 16), _ => new Vec2(along, size - 16)
                    };
                    var approach = candidate - into * 48;
                    float last = _terrain.SampleSurroundings(approach.X, approach.Z, out _, out bool inSource);
                    if (!inSource || last < .1f) continue;
                    int score = 0;
                    for (int i = -2; i <= 5; i++)
                    {
                        float next = _terrain.NaturalHeight(candidate + into * (i * 16));
                        float rise = Math.Abs(next - last);
                        if (next < .1f || rise > 1.2f) { score = int.MaxValue; break; }
                        score += (int)MathF.Round(rise * 100 + next * .5f);
                        last = next;
                    }
                    if (score >= best) continue;
                    best = score;
                    at = candidate;
                }
                if (best != int.MaxValue) result.Add(at);
            }
            return result.ToArray();
        }
    }
}
