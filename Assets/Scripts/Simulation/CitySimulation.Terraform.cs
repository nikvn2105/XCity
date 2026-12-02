using System;
using System.Collections.Generic;

namespace XCity
{
    public enum TerrainTool : byte { Raise, Lower, Level, Slope, Soften }

    internal enum TerrainIssue : byte { None, Unchanged, Water, Transport, Building, Funds, Unavailable }

    internal sealed class TerraformPlan
    {
        internal readonly Dictionary<int, TerrainIssue> Cells = new Dictionary<int, TerrainIssue>();
        internal readonly Dictionary<int, byte> Tiers = new Dictionary<int, byte>();
        internal int Cost;
        internal int Version;
        internal TerrainIssue Issue;

        internal bool Matches(TerraformPlan other)
        {
            if (Version != other.Version || Cost != other.Cost || Tiers.Count != other.Tiers.Count) return false;
            foreach (var item in Tiers)
                if (!other.Tiers.TryGetValue(item.Key, out byte tier) || tier != item.Value) return false;
            return true;
        }

        internal TerrainPatch SurfaceAt(int x, int z) => WorldTerrain.IsLand(x, z)
            ? WorldTerrain.SurfaceAfterEdit(x, z, -1, 0, Tiers) : WorldTerrain.GetSurface(x, z);

        internal void Clear(int version)
        {
            Cells.Clear();
            Tiers.Clear();
            Issue = TerrainIssue.None;
            Cost = 0;
            Version = version;
        }
    }

    public sealed partial class CitySimulation
    {
        public const int TerraformCostPerLevel = 50;
        private readonly Dictionary<int, byte> _terrainEdits = new Dictionary<int, byte>();

        internal event Action<int, int> TerrainChanged;
        internal int TerrainVersion { get; private set; }

        internal void ActivateTerrain() => WorldTerrain.Use(Map, _terrainEdits);

        internal static byte TerraformTarget(TerrainTool tool, byte current, byte anchor) => tool switch
        {
            TerrainTool.Raise => (byte)Math.Min(3, current + 1),
            TerrainTool.Lower => (byte)Math.Max(0, current - 1),
            _ => anchor
        };

        private static bool IsTerraformLand(int x, int z)
        {
            // Protect both cardinal banks and the corners used by shoreline rendering.
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (!WorldTerrain.IsLand(x + dx, z + dz)) return false;
            return true;
        }

        private TerrainIssue QuoteTerrainTile(int x, int z, byte target, IReadOnlyDictionary<int, byte> planned)
        {
            if (!IsTerraformLand(x, z)) return TerrainIssue.Water;
            var selected = _cells[x, z];
            if (selected.Type != CellType.Empty) return selected.Type is CellType.Road or CellType.Rail or
                CellType.RailPlatform or CellType.RailYard or CellType.PortYard or CellType.Sidewalk
                ? TerrainIssue.Transport : TerrainIssue.Building;

            int changedIndex = CellIndex(x, z);
            HashSet<int> checkedLots = null;
            // Every corner that samples this tile belongs to one of these touching cells.
            for (int nx = Math.Max(0, x - 1); nx <= Math.Min(GridSize - 1, x + 2); nx++)
            for (int nz = Math.Max(0, z - 1); nz <= Math.Min(GridSize - 1, z + 2); nz++)
            {
                CityCell cell = _cells[nx, nz];
                if (cell.Type is CellType.RailYard or CellType.PortYard || cell.RoadType == RoadType.Highway ||
                    ElevatedHighwayAt(nx, nz) != 0 || DiamondAt(nx, nz) != null || PresetRampAt(nx, nz) != null ||
                    ThroughStationTrack(nx, nz) != RoadConnections.None)
                {
                    TerrainPatch after = WorldTerrain.SurfaceAfterEdit(nx, nz, changedIndex, target, planned);
                    var before = WorldTerrain.SurfaceAfterEdit(nx, nz, -1, 0, planned);
                    if (after.IsSlope || after.MaxY != before.Sample(.5f, .5f)) return TerrainIssue.Transport;
                    continue;
                }
                if ((cell.IsBuildingPart || ParkCatalog.IsPark(cell.Model)) && CustomParkAt(nx, nz) != null)
                {
                    if (WorldTerrain.SurfaceAfterEdit(nx, nz, changedIndex, target, planned).Rise > 0f)
                        return TerrainIssue.Building;
                    continue;
                }
                if (cell.Type == CellType.FarmField)
                {
                    if (!CanSupportLot(WorldTerrain.SurfaceAfterEdit(nx, nz, changedIndex, target, planned).Rise))
                        return TerrainIssue.Building;
                }
                else if (cell.IsBuildingPart || cell.HasBuildingLot || cell.HasSchoolWing)
                {
                    checkedLots ??= new HashSet<int>();
                    int anchor = BuildingAnchorIndex(nx, nz);
                    if (!checkedLots.Add(anchor)) continue;
                    CityCell owner = _cells[anchor / GridSize, anchor % GridSize];
                    if (CheckLotGround(GetBuildingLot(nx, nz), false, changedIndex, target, planned,
                            owner.HasSchoolWing ? SchoolWingLot(owner) : (BuildingLot?)null) != LotIssue.None)
                        return TerrainIssue.Building;
                }
                else if (cell.OverpassAxis != RoadConnections.None || cell.AvenueOverpassStep != 0)
                    return TerrainIssue.Transport;
                else if (cell.Type is not (CellType.Empty or CellType.Road or CellType.Rail) &&
                    !CanSupportLot(WorldTerrain.SurfaceAfterEdit(nx, nz, changedIndex, target, planned).Rise))
                    return TerrainIssue.Building;
            }
            return TerrainIssue.None;
        }

        internal void QuoteTerraform(IEnumerable<(int X, int Z)> points, TerrainTool tool, byte? levelTier,
            TerraformPlan plan, bool reportRemaining = true)
        {
            plan.Clear(TerrainVersion);
            using var stroke = points.GetEnumerator();
            if (IsBankrupt || tool > TerrainTool.Level || !stroke.MoveNext())
            {
                plan.Issue = IsBankrupt ? TerrainIssue.Funds : TerrainIssue.Unavailable;
                return;
            }
            var first = stroke.Current;
            byte anchor = levelTier ?? WorldTerrain.Tier(first.X, first.Z);
            bool invalidAnchor = tool == TerrainTool.Level && !WorldTerrain.IsLand(first.X, first.Z);
            if (anchor > 3)
            {
                plan.Issue = TerrainIssue.Unavailable;
                return;
            }

            bool pastBudget = false;
            do
            {
                var (x, z) = stroke.Current;
                if (!IsInBounds(x, z)) continue;
                int index = CellIndex(x, z);
                if (plan.Cells.ContainsKey(index)) continue;

                byte old = WorldTerrain.Tier(x, z);
                byte target = TerraformTarget(tool, old, anchor);
                int cost = Math.Abs(target - old) * TerraformCostPerLevel;
                TerrainIssue issue = invalidAnchor || !WorldTerrain.IsLand(x, z) ? TerrainIssue.Water :
                    cost == 0 ? TerrainIssue.Unchanged : QuoteTerrainTile(x, z, target, plan.Tiers);
                if (issue == TerrainIssue.None && (pastBudget || cost > Money - plan.Cost))
                {
                    pastBudget = true;
                    issue = TerrainIssue.Funds;
                }
                if (issue == TerrainIssue.None)
                {
                    plan.Cost += cost;
                    plan.Tiers.Add(index, target);
                }
                else if (issue != TerrainIssue.Unchanged && (plan.Issue == TerrainIssue.None || issue == TerrainIssue.Funds))
                    plan.Issue = issue;

                plan.Cells.Add(index, issue);
            } while ((!pastBudget || reportRemaining) && stroke.MoveNext());
            if (plan.Tiers.Count == 0 && plan.Issue == TerrainIssue.None) plan.Issue = TerrainIssue.Unchanged;
        }

        internal void QuoteTerraformSoften(IEnumerable<(int X, int Z)> points, TerraformPlan plan, bool reportRemaining = true)
        {
            plan.Clear(TerrainVersion);
            if (IsBankrupt)
            {
                plan.Issue = TerrainIssue.Funds;
                return;
            }
            bool pastBudget = false;
            foreach (var (x, z) in points)
            {
                if (!IsInBounds(x, z)) continue;
                int index = CellIndex(x, z);
                if (plan.Cells.ContainsKey(index)) continue;

                byte old = WorldTerrain.Tier(x, z);
                int sum = 0, count = 0;
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    int nx = x + dx, nz = z + dz;
                    if (!IsInBounds(nx, nz) || !WorldTerrain.IsLand(nx, nz)) continue;
                    sum += WorldTerrain.Tier(nx, nz);
                    count++;
                }
                byte target = count > 0 ? (byte)Math.Clamp((sum + count / 2) / count, 0, 3) : old;
                int cost = Math.Abs(target - old) * TerraformCostPerLevel;
                TerrainIssue issue = !WorldTerrain.IsLand(x, z) ? TerrainIssue.Water :
                    cost == 0 ? TerrainIssue.Unchanged : QuoteTerrainTile(x, z, target, plan.Tiers);
                if (issue == TerrainIssue.None && (pastBudget || cost > Money - plan.Cost))
                {
                    pastBudget = true;
                    issue = TerrainIssue.Funds;
                }
                if (issue == TerrainIssue.None)
                {
                    plan.Cost += cost;
                    plan.Tiers.Add(index, target);
                }
                else if (issue != TerrainIssue.Unchanged && (plan.Issue == TerrainIssue.None || issue == TerrainIssue.Funds))
                    plan.Issue = issue;

                plan.Cells.Add(index, issue);
                if (pastBudget && !reportRemaining) break;
            }
            if (plan.Tiers.Count == 0 && plan.Issue == TerrainIssue.None) plan.Issue = TerrainIssue.Unchanged;
        }

        internal void QuoteTerraformSlope((int X, int Z) start, (int X, int Z) end, int halfWidth,
            TerraformPlan plan, List<(int X, int Z)> outSelection = null, bool reportRemaining = true)
        {
            plan.Clear(TerrainVersion);
            outSelection?.Clear();
            if (IsBankrupt)
            {
                plan.Issue = TerrainIssue.Funds;
                return;
            }
            if (!IsInBounds(start.X, start.Z) || !IsInBounds(end.X, end.Z) ||
                !WorldTerrain.IsLand(start.X, start.Z) || !WorldTerrain.IsLand(end.X, end.Z))
            {
                plan.Issue = TerrainIssue.Water;
                return;
            }

            byte startTier = WorldTerrain.Tier(start.X, start.Z);
            byte endTier = WorldTerrain.Tier(end.X, end.Z);
            int dx = end.X - start.X, dz = end.Z - start.Z;
            int steps = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dz)));
            float len = MathF.Sqrt(dx * dx + dz * dz);
            float perpX = len > 0.001f ? -dz / len : 0f;
            float perpZ = len > 0.001f ? dx / len : 1f;
            int width = Math.Clamp(halfWidth, 0, 4);
            bool pastBudget = false;

            for (int step = 0; step <= steps; step++)
            {
                float t = step / (float)steps;
                float cx = start.X + dx * t;
                float cz = start.Z + dz * t;
                byte target = (byte)Math.Clamp((int)MathF.Round(startTier + (endTier - startTier) * t), 0, 3);
                for (int w = -width; w <= width; w++)
                {
                    int x = (int)MathF.Round(cx + perpX * w);
                    int z = (int)MathF.Round(cz + perpZ * w);
                    if (!IsInBounds(x, z)) continue;
                    int index = CellIndex(x, z);
                    if (plan.Cells.ContainsKey(index)) continue;
                    outSelection?.Add((x, z));

                    byte old = WorldTerrain.Tier(x, z);
                    int cost = Math.Abs(target - old) * TerraformCostPerLevel;
                    TerrainIssue issue = !WorldTerrain.IsLand(x, z) ? TerrainIssue.Water :
                        cost == 0 ? TerrainIssue.Unchanged : QuoteTerrainTile(x, z, target, plan.Tiers);
                    if (issue == TerrainIssue.None && (pastBudget || cost > Money - plan.Cost))
                    {
                        pastBudget = true;
                        issue = TerrainIssue.Funds;
                    }
                    if (issue == TerrainIssue.None)
                    {
                        plan.Cost += cost;
                        plan.Tiers.Add(index, target);
                    }
                    else if (issue != TerrainIssue.Unchanged && (plan.Issue == TerrainIssue.None || issue == TerrainIssue.Funds))
                        plan.Issue = issue;

                    plan.Cells.Add(index, issue);
                    if (pastBudget && !reportRemaining) return;
                }
            }
            if (plan.Tiers.Count == 0 && plan.Issue == TerrainIssue.None) plan.Issue = TerrainIssue.Unchanged;
        }

        /// <summary>Level uses <paramref name="levelTier"/> when given, otherwise the first cell's tier.</summary>
        public bool TryTerraform(IEnumerable<(int X, int Z)> points, TerrainTool tool, byte? levelTier = null)
        {
            var plan = new TerraformPlan();
            QuoteTerraform(points, tool, levelTier, plan, reportRemaining: false);
            return ApplyTerraform(plan);
        }

        // The build-review flow re-quotes immediately before applying, then commits those exact tiers in one undo step.
        internal bool ApplyTerraform(TerraformPlan plan)
        {
            if (IsBankrupt || plan.Version != TerrainVersion || plan.Tiers.Count == 0 || plan.Cost > Money)
                return false;
            var previous = new List<(int X, int Z, byte Tier)>(plan.Tiers.Count);
            foreach (var edit in plan.Tiers)
            {
                int x = edit.Key / GridSize, z = edit.Key % GridSize;
                previous.Add((x, z, WorldTerrain.Tier(x, z)));
                SetTerrainTier(x, z, edit.Value);
            }

            Money -= plan.Cost;
            PushUndo(null, plan.Cost, previous);
            NotifyTerrainChanged(previous);
            return true;
        }

        private void SetTerrainTier(int x, int z, byte tier)
        {
            int index = CellIndex(x, z);
            if (WorldTerrain.SetTier(x, z, tier) == tier) _terrainEdits.Remove(index);
            else _terrainEdits[index] = tier;
        }

        private void NotifyTerrainChanged(List<(int X, int Z, byte Tier)> edits)
        {
            TerrainVersion++;
            _bridgeProfiles.Clear();
            var dirty = new HashSet<int>();
            var spans = new HashSet<int>();
            // The rounded surface also reads the corner one step across each edge.
            foreach (var (x, z, _) in edits)
            for (int nx = Math.Max(0, x - 2); nx <= Math.Min(GridSize - 1, x + 3); nx++)
            for (int nz = Math.Max(0, z - 2); nz <= Math.Min(GridSize - 1, z + 3); nz++)
            {
                if (!dirty.Add(CellIndex(nx, nz)) || !WorldTerrain.IsLand(nx, nz) || _cells[nx, nz].Type != CellType.Road)
                    continue;
                MarkSpan(nx, nz, -1, 0, BridgeAlongX);
                MarkSpan(nx, nz, 1, 0, BridgeAlongX);
                MarkSpan(nx, nz, 0, -1, BridgeAlongZ);
                MarkSpan(nx, nz, 0, 1, BridgeAlongZ);
            }
            dirty.UnionWith(spans);
            foreach (int index in dirty)
            {
                TerrainChanged?.Invoke(index / GridSize, index % GridSize);
                CellChanged?.Invoke(index / GridSize, index % GridSize);
            }

            void MarkSpan(int x, int z, int dx, int dz, RoadConnections axis)
            {
                x += dx;
                z += dz;
                while (IsInBounds(x, z) && _cells[x, z].BridgeAxis == axis && spans.Add(CellIndex(x, z)))
                {
                    x += dx;
                    z += dz;
                }
            }
        }

        private void WriteTerrainEdits(CitySnapshot snapshot)
        {
            if (_terrainEdits.Count == 0) return;
            snapshot.terrainIndices = new int[_terrainEdits.Count];
            _terrainEdits.Keys.CopyTo(snapshot.terrainIndices, 0);
            Array.Sort(snapshot.terrainIndices);
            snapshot.terrainTiers = new byte[snapshot.terrainIndices.Length];
            for (int i = 0; i < snapshot.terrainIndices.Length; i++)
                snapshot.terrainTiers[i] = _terrainEdits[snapshot.terrainIndices[i]];
        }

        private bool RestoreTerrainEdits(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 17 || (snapshot.terrainIndices == null && snapshot.terrainTiers == null)) return true;
            if (snapshot.terrainIndices == null || snapshot.terrainTiers == null ||
                snapshot.terrainIndices.Length != snapshot.terrainTiers.Length ||
                snapshot.terrainIndices.Length > GridSize * GridSize) return false;
            int previous = -1;
            for (int i = 0; i < snapshot.terrainIndices.Length; i++)
            {
                int index = snapshot.terrainIndices[i];
                byte tier = snapshot.terrainTiers[i];
                if (index <= previous || index >= GridSize * GridSize || tier > 3 ||
                    !IsTerraformLand(index / GridSize, index % GridSize)) return false;
                previous = index;
                SetTerrainTier(index / GridSize, index % GridSize, tier);
            }
            return true;
        }
    }
}
