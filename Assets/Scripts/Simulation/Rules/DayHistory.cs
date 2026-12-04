using System;
using System.Collections.Generic;

namespace XCity
{
    internal sealed class DayHistory<T> where T : struct
    {
        internal const int Capacity = 30;
        private readonly T[] _samples = new T[Capacity];
        private int _start;
        internal int Count { get; private set; }
        internal T this[int index] => _samples[(_start + index) % Capacity];

        internal void Add(T sample)
        {
            _samples[(_start + Count) % Capacity] = sample;
            if (Count < Capacity) Count++;
            else _start = (_start + 1) % Capacity;
        }

        internal T[] Snapshot()
        {
            var result = new T[Count];
            for (int i = 0; i < Count; i++) result[i] = this[i];
            return result;
        }
    }
}
