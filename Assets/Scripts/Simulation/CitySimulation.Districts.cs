using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct DistrictData
    {
        public int id, color;
        public string name;
    }

    [Serializable]
    internal struct DistrictTile
    {
        public int index, districtId;

        internal DistrictTile(int index, int districtId)
        {
            this.index = index;
            this.districtId = districtId;
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int MaxDistricts = 16;
        internal const int DistrictNameLimit = 36;
        private readonly DistrictData[] _districts = new DistrictData[MaxDistricts + 1];
        private readonly HashSet<int>[] _districtMembers = new HashSet<int>[MaxDistricts + 1];
        private readonly int[] _districtLand = new int[MaxDistricts + 1];
        private readonly int[] _districtX = new int[MaxDistricts + 1], _districtZ = new int[MaxDistricts + 1];
        private readonly int[] _districtCenters = new int[MaxDistricts + 1]; // zero = dirty, otherwise cell index + 1
        private byte[] _districtGrid;

        internal int DistrictVersion { get; private set; }
        internal event Action<int, int> DistrictTileChanged;
        internal DistrictData GetDistrict(int id) => (uint)id <= MaxDistricts ? _districts[id] : default;
        internal int DistrictLandCount(int id) => _districtLand[id];
        internal int LotDistrictAt(int x, int z)
        {
            if (!IsInBounds(x, z)) return 0;
            int anchor = BuildingAnchorIndex(x, z);
            int ax = anchor / GridSize, az = anchor % GridSize;
            return IsZoneLot(_cells[ax, az]) ? DistrictAt(ax, az) : DistrictAt(x, z);
        }

        internal int DistrictAt(int x, int z) => _districtGrid != null && IsInBounds(x, z) ? _districtGrid[CellIndex(x, z)] : 0;
        internal HashSet<int>.Enumerator DistrictCells(int id) => _districtMembers[id].GetEnumerator();

        internal int CreateDistrict()
        {
            int usedColors = 0;
            for (int id = 1; id <= MaxDistricts; id++)
                if (_districts[id].id != 0) usedColors |= 1 << _districts[id].color;
            for (int id = 1; id <= MaxDistricts; id++)
            {
                if (_districts[id].id != 0) continue;
                int color = 0;
                while ((usedColors & (1 << color)) != 0) color++;
                uint seed = unchecked((uint)Map.Seed * 2654435761u ^ (uint)id * 2246822519u);
                seed ^= seed >> 16;
                int first = (int)(seed % (uint)UiText.DistrictNames.Length);
                for (int offset = 0; offset < UiText.DistrictNames.Length; offset++)
                {
                    string name = UiText.DistrictNames[(first + offset) % UiText.DistrictNames.Length];
                    if (DistrictNameIsUsed(name, id)) continue;
                    AddDistrict(new DistrictData { id = id, color = color, name = name });
                    return id;
                }
            }
            return 0;
        }

        private void AddDistrict(DistrictData district)
        {
            _districtGrid ??= new byte[GridSize * GridSize];
            _districts[district.id] = district;
            _districtMembers[district.id] = new HashSet<int>();
            DistrictVersion++;
        }

        private bool DistrictNameIsUsed(string name, int except)
        {
            for (int id = 1; id <= MaxDistricts; id++)
                if (id != except && string.Equals(_districts[id].name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal bool RenameDistrict(int id, string name)
        {
            if (id <= 0 || GetDistrict(id).id == 0 || !ValidDistrictName(name, out name) ||
                name == _districts[id].name) return false;
            _districts[id].name = name;
            DistrictVersion++;
            return true;
        }

        private static bool ValidDistrictName(string name, out string trimmed)
        {
            trimmed = name?.Trim();
            return !string.IsNullOrEmpty(trimmed) && trimmed.Length <= DistrictNameLimit &&
                trimmed.IndexOf('\n') < 0 && trimmed.IndexOf('\r') < 0;
        }

        internal bool SetDistrictColor(int id, int color)
        {
            if (id <= 0 || GetDistrict(id).id == 0 || (uint)color >= MaxDistricts || _districts[id].color == color)
                return false;
            _districts[id].color = color;
            DistrictVersion++;
            foreach (int index in _districtMembers[id])
                DistrictTileChanged?.Invoke(index / GridSize, index % GridSize);
            return true;
        }

        internal bool DeleteDistrict(int id)
        {
            if (id <= 0 || GetDistrict(id).id == 0) return false;
            // Remove entries through SetDistrictTile so borders and cached counts stay in sync.
            var cells = new int[_districtMembers[id].Count];
            _districtMembers[id].CopyTo(cells);
            foreach (int index in cells) SetDistrictTile(index, 0);
            ClearDistrictPolicies(id);
            RemoveHousingDistrict(id);
            _districtMembers[id] = null;
            _districts[id] = default;
            _districtHistories[id] = null;
            // An ID can be reused by a new district. Remove only references to this generation from older strokes.
            for (int i = _undoSteps.Count - 1; i >= 0; i--)
            {
                var step = _undoSteps[i];
                if (step.DistrictTiles == null) continue;
                for (int tile = 0; tile < step.DistrictTiles.Count; tile++)
                    if (step.DistrictTiles[tile].districtId == id)
                        step.DistrictTiles[tile] = new DistrictTile(step.DistrictTiles[tile].index, 0);
            }
            DistrictVersion++;
            return true;
        }

        internal bool TryPaintDistrict(IEnumerable<int> cells, int id)
        {
            if (_districtGrid == null || id < 0 || (id != 0 && GetDistrict(id).id == 0)) return false;
            List<DistrictTile> changes = null;
            foreach (int index in cells)
            {
                if ((uint)index >= _districtGrid.Length || _districtGrid[index] == id) continue;
                (changes ??= new List<DistrictTile>()).Add(new DistrictTile(index, _districtGrid[index]));
                SetDistrictTile(index, id);
            }
            if (changes == null) return false;
            if (_undoSteps.Count == MaxUndoSteps) _undoSteps.RemoveAt(0);
            _undoSteps.Add(new UndoStep { DistrictTiles = changes });
            DistrictVersion++;
            return true;
        }

        private void SetDistrictTile(int index, int id)
        {
            int previous = _districtGrid[index];
            if (previous == id) return;
            DistrictCoverageChanged();
            int x = index / GridSize, z = index % GridSize;
            bool land = WorldTerrain.IsLand(x, z);
            if (previous != 0)
            {
                _districtMembers[previous].Remove(index);
                _districtX[previous] -= x;
                _districtZ[previous] -= z;
                if (land) _districtLand[previous]--;
                _districtCenters[previous] = 0;
            }
            if (id != 0)
            {
                _districtMembers[id].Add(index);
                _districtX[id] += x;
                _districtZ[id] += z;
                if (land) _districtLand[id]++;
                _districtCenters[id] = 0;
            }
            _districtGrid[index] = (byte)id;
            DistrictTileChanged?.Invoke(x, z);
        }

        internal int DistrictCenter(int id)
        {
            var members = _districtMembers[id];
            if (members == null || members.Count == 0) return -1;
            if (_districtCenters[id] != 0) return _districtCenters[id] - 1;

            int rounding = (members.Count - 1) / 2;
            int nearest = CellIndex((_districtX[id] + rounding) / members.Count, (_districtZ[id] + rounding) / members.Count);
            if (_districtGrid[nearest] == id)
            {
                _districtCenters[id] = nearest + 1;
                return nearest;
            }

            // Integer comparison to break centroid ties deterministically across saves and stroke orders.
            long bestDistance = long.MaxValue;
            int best = -1;
            foreach (int index in members)
            {
                long dx = (long)(index / GridSize) * members.Count - _districtX[id];
                long dz = (long)(index % GridSize) * members.Count - _districtZ[id];
                long distance = dx * dx + dz * dz;
                if (distance > bestDistance || distance == bestDistance && index >= best) continue;
                best = index;
                bestDistance = distance;
            }
            _districtCenters[id] = best + 1;
            return best;
        }

        private void WriteDistricts(CitySnapshot snapshot)
        {
            if (_districtGrid == null) return;
            var districts = new List<DistrictData>(MaxDistricts);
            var tiles = new List<DistrictTile>();
            for (int id = 1; id <= MaxDistricts; id++)
            {
                if (_districts[id].id == 0) continue;
                districts.Add(_districts[id]);
                foreach (int index in _districtMembers[id]) tiles.Add(new DistrictTile(index, id));
            }
            if (districts.Count == 0) return;
            tiles.Sort((a, b) => a.index.CompareTo(b.index));
            snapshot.districts = districts.ToArray();
            snapshot.districtTiles = tiles.ToArray();
        }

        private bool RestoreDistricts(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 23) return true;
            if (snapshot.districts != null)
            {
                foreach (var district in snapshot.districts)
                {
                    if (district.id <= 0 || district.id > MaxDistricts || GetDistrict(district.id).id != 0 ||
                        (uint)district.color >= MaxDistricts || !ValidDistrictName(district.name, out string name)) return false;
                    AddDistrict(new DistrictData { id = district.id, color = district.color, name = name });
                }
            }
            if (snapshot.districtTiles == null) return true;
            int previous = -1;
            foreach (var tile in snapshot.districtTiles)
            {
                if (tile.index <= previous || tile.index >= GridSize * GridSize || tile.districtId <= 0 ||
                    GetDistrict(tile.districtId).id == 0) return false;
                SetDistrictTile(tile.index, tile.districtId);
                previous = tile.index;
            }
            return true;
        }
    }
}
