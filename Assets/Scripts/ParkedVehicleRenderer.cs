using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal readonly struct ParkedVehiclePose
    {
        internal readonly Vector3 Position;
        internal readonly int Turns;
        internal readonly VehicleTemplate Template;

        internal ParkedVehiclePose(Vector3 position, int turns, VehicleTemplate template)
        {
            Position = position;
            Turns = turns;
            Template = template;
        }
    }

    internal sealed class ParkedVehicleRenderer : System.IDisposable
    {
        private const int Size = ChunkRenderScheduler.Size;
        private readonly Transform _root;
        private readonly Material _material;
        private readonly RenderSlotPool _slots;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly Dictionary<int, RenderSlot> _chunks = new Dictionary<int, RenderSlot>(64);
        private readonly HashSet<int> _dirty = new HashSet<int>();
        private readonly float _cellSize;

        internal ParkedVehicleRenderer(float cellSize, Material material, Transform parent)
        {
            _cellSize = cellSize;
            _material = material;
            _root = new GameObject("ParkedVehicles").transform;
            _root.SetParent(parent, false);
            _slots = new RenderSlotPool(_root, "ParkedVehicleChunk");
        }

        internal void SetVisible(bool visible)
        {
            if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
        }

        internal static int ChunkAt(int cell)
        {
            int x = cell / CitySimulation.GridSize / Size;
            int z = cell % CitySimulation.GridSize / Size;
            return CitySimulation.CellIndex(x, z);
        }

        internal void Mark(int cell) => _dirty.Add(ChunkAt(cell));

        internal void Rebuild(VehicleSystem owner, int budget)
        {
            for (int i = 0; i < budget && _dirty.Count > 0; i++)
            {
                var pending = _dirty.GetEnumerator();
                pending.MoveNext();
                int chunk = pending.Current;
                _dirty.Remove(chunk);
                var origin = new Vector3(chunk / CitySimulation.GridSize * Size * _cellSize, 0f,
                    chunk % CitySimulation.GridSize * Size * _cellSize);
                _builder.Clear();
                owner.AppendParkedVehicles(chunk, origin, _builder);
                _chunks.TryGetValue(chunk, out RenderSlot slot);
                if (_builder.VertexCount == 0)
                {
                    _slots.Release(ref slot);
                    _chunks.Remove(chunk);
                    continue;
                }
                if (!slot.Valid)
                {
                    slot = _slots.Acquire(origin, _material, ShadowCastingMode.Off, receiveShadows: true);
                    _chunks.Add(chunk, slot);
                }
                _builder.ApplyTo(slot.Mesh);
            }
        }

        internal static void Append(MeshBuilder builder, Vector3 origin, ParkedVehiclePose pose)
        {
            builder.SetFrame(pose.Position - origin, pose.Turns);
            builder.AddParkedVehicle(pose.Template, Vector3.zero, 1, 1, reverse: false);
        }

        public void Dispose()
        {
            foreach (var entry in _chunks)
            {
                RenderSlot slot = entry.Value;
                _slots.Release(ref slot);
            }
            _slots.Dispose();
            UnityEngine.Object.Destroy(_root.gameObject);
        }
    }
}
