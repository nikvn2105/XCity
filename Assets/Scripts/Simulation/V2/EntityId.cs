using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public readonly struct EntityId : IEquatable<EntityId>, IComparable<EntityId>
    {
        public static readonly EntityId Invalid = default;
        public int Index { get; }
        public ushort Generation { get; }
        public EntityId(int index, ushort generation) => (Index, Generation) = (index, generation);
        public bool IsValid => Index >= 0 && Generation != 0;
        public bool Equals(EntityId other) => Index == other.Index && Generation == other.Generation;
        public override bool Equals(object obj) => obj is EntityId other && Equals(other);
        public override int GetHashCode() => unchecked(Index * 397 ^ Generation);
        public int CompareTo(EntityId other) => Index != other.Index ? Index.CompareTo(other.Index) : Generation.CompareTo(other.Generation);
        public static bool operator ==(EntityId a, EntityId b) => a.Equals(b);
        public static bool operator !=(EntityId a, EntityId b) => !a.Equals(b);
        public override string ToString() => $"{Index}:{Generation}";
    }

    public sealed class EntityPool<T>
    {
        private T[] _items;
        private ushort[] _generations;
        private bool[] _alive;
        private int[] _freeStack;
        private int _freeTop, _highWater;
        public int Capacity => _items.Length;
        public int Count { get; private set; }
        internal EntityId NextId
        {
            get
            {
                int index = _freeTop > 0 ? _freeStack[_freeTop - 1] : _highWater;
                return new EntityId(index, index < Capacity && _generations[index] != 0 ? _generations[index] : (ushort)1);
            }
        }

        public EntityPool(int capacity = 16)
        {
            _items = new T[capacity];
            _generations = new ushort[capacity];
            _alive = new bool[capacity];
            _freeStack = new int[capacity];
        }

        private void Ensure(int index)
        {
            if (index < Capacity) return;
            int size = Math.Max(checked(index + 1), checked(Capacity * 2));
            Array.Resize(ref _items, size);
            Array.Resize(ref _generations, size);
            Array.Resize(ref _alive, size);
            Array.Resize(ref _freeStack, size);
        }

        public EntityId Allocate() => Allocate(default);
        public EntityId Allocate(in T value)
        {
            int i;
            if (_freeTop > 0) i = _freeStack[--_freeTop];
            else
            {
                Ensure(_highWater);
                i = _highWater++;
            }
            if (_generations[i] == 0) _generations[i] = 1;
            _items[i] = value;
            _alive[i] = true;
            Count++;
            return new EntityId(i, _generations[i]);
        }

        internal bool IsIndexOccupied(int index) => (uint)index < (uint)_highWater && _alive[index];

        public bool IsAlive(EntityId id) => (uint)id.Index < (uint)_highWater && _alive[id.Index] && id.Generation == _generations[id.Index];
        public bool TryGet(EntityId id, out T value)
        {
            bool found = IsAlive(id);
            value = found ? _items[id.Index] : default;
            return found;
        }

        // Reacquire the reference after pool growth, release or restore.
        public ref T GetRef(EntityId id)
        {
            if (!IsAlive(id)) throw new InvalidOperationException("Entity is no longer alive.");
            return ref _items[id.Index];
        }

        public bool Release(EntityId id)
        {
            if (!IsAlive(id)) return false;
            int i = id.Index;
            _alive[i] = false;
            _items[i] = default;
            _generations[i] = id.Generation == ushort.MaxValue ? (ushort)1 : (ushort)(id.Generation + 1);
            _freeStack[_freeTop++] = i;
            Count--;
            return true;
        }

        public void RestoreAt(EntityId id, in T value)
        {
            if (!id.IsValid) throw new ArgumentException("Invalid entity ID.", nameof(id));
            int i = id.Index;
            Ensure(i);
            if (_alive[i] && !IsAlive(id)) throw new InvalidOperationException("Slot belongs to another generation.");
            if (!_alive[i])
            {
                if (i < _highWater)
                {
                    int pos = Array.IndexOf(_freeStack, i, 0, _freeTop);
                    if (pos < 0) throw new InvalidOperationException("Free list does not hold slot " + i + ".");
                    _freeStack[pos] = _freeStack[--_freeTop];
                }
                else
                {
                    while (_highWater < i) _freeStack[_freeTop++] = _highWater++;
                    _highWater++;
                }
                Count++;
            }
            _alive[i] = true;
            _items[i] = value;
            _generations[i] = id.Generation;
        }

        public void Clear()
        {
            for (int i = 0; i < _highWater; i++)
                if (_alive[i]) Release(new EntityId(i, _generations[i]));
            _freeTop = _highWater = 0;
        }

        public void CopyAliveIds(List<EntityId> results)
        {
            results.Clear();
            for (int i = 0; i < _highWater; i++)
                if (_alive[i]) results.Add(new EntityId(i, _generations[i]));
        }

        public void CopyAliveIds(List<EntityId> results, InPredicate<T> keep)
        {
            results.Clear();
            for (int i = 0; i < _highWater; i++)
                if (_alive[i] && keep(in _items[i])) results.Add(new EntityId(i, _generations[i]));
        }
    }

    public delegate bool InPredicate<T>(in T value);
}
