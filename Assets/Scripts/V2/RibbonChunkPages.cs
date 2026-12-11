using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    // One pooled render slot per material per page. A far block and a near chunk use the
    // same writer. Reserve before emitting each primitive so indices always fit UInt16.
    internal sealed class RibbonChunkPages : IDisposable
    {
        internal enum Layer { Surface, Glow, Sea, Fresh }
        private sealed class Group
        {
            internal readonly List<CrossfadeTrack> Pages = new List<CrossfadeTrack>();
        }
        private readonly Dictionary<int, Group> _groups = new Dictionary<int, Group>();
        private readonly int[] _counts = new int[4];
        private readonly MeshBuilder[] _builders = { new MeshBuilder(true, true), new MeshBuilder(wetSurfaces: true), new MeshBuilder(), new MeshBuilder() };
        private readonly RenderSlotPool _pool;
        private readonly Material[] _materials;
        private readonly List<int> _empty = new List<int>();
        private Group _group;
        private bool _animate;
        internal int PeakPageVertices { get; private set; }
#if XCITY_CAPTURE_PREVIEW
        internal bool CastSurfaceShadowsForTrailer { get; set; }
#endif

        internal RibbonChunkPages(Transform root, Material ground, Material glow, Material sea, Material fresh)
        {
            _pool = new RenderSlotPool(root, "Gridless chunk");
            _materials = new[] { ground, glow, sea, fresh };
        }

        internal void Begin(int key, bool animate)
        {
            if (!_groups.TryGetValue(key, out _group)) _groups.Add(key, _group = new Group());
            _animate = animate;
            Array.Clear(_counts, 0, _counts.Length);
        }

        internal MeshBuilder Reserve(int vertices, Layer layer = Layer.Surface)
        {
            int i = (int)layer;
            if (_builders[i].VertexCount + vertices >= 65000) Flush(i);
            return _builders[i];
        }

        internal void AppendModel(MeshBuilder local, Vector3 origin)
        {
            if (local.VertexCount < 65000)
            {
                Reserve(local.VertexCount).AppendTranslated(local, origin);
                return;
            }
            for (int i = 0; i < local.TriangleCount; i++)
                Reserve(3).AppendTriangleTranslated(local, i, origin);
        }

        private void Flush(int layer)
        {
            var builder = _builders[layer];
            if (builder.VertexCount == 0) return;
            if (builder.VertexCount >= 65000) throw new InvalidOperationException("Chunk page exceeded its vertex reservation.");
            PeakPageVertices = Math.Max(PeakPageVertices, builder.VertexCount);
            int page = _counts[layer]++ * 4 + layer;
            while (_group.Pages.Count <= page) _group.Pages.Add(default);
            var track = _group.Pages[page];
            track.PrepareReplacement(_pool, _animate && layer <= (int)Layer.Glow);
            if (!track.Current.Valid)
                track.Current = _pool.Acquire(Vector3.zero, _materials[layer], ShadowCastingMode.Off, layer == 0);
#if XCITY_CAPTURE_PREVIEW
            if (CastSurfaceShadowsForTrailer && layer == (int)Layer.Surface)
                track.Current.Renderer.shadowCastingMode = ShadowCastingMode.On;
#endif
            builder.ApplyTo(track.Current.Mesh);
            _pool.ApplyFade(track.Current.Renderer, track.CurrentFade, false);
            _group.Pages[page] = track;
            builder.Clear();
        }

        internal void End()
        {
            for (int i = 0; i < 4; i++) Flush(i);
            for (int i = 0; i < _group.Pages.Count; i++)
            {
                if (i / 4 < _counts[i % 4]) continue;
                var track = _group.Pages[i];
                track.FadeOutToEmpty(_pool, _animate && i % 4 <= 1);
                _group.Pages[i] = track;
            }
        }

        internal void Tick(float dt)
        {
            _empty.Clear();
            foreach (var pair in _groups)
            {
                bool alive = false;
                var pages = pair.Value.Pages;
                for (int i = 0; i < pages.Count; i++)
                {
                    var track = pages[i];
                    if (track.IsAnimating) { track.Step(_pool, dt, .20f); pages[i] = track; }
                    alive |= track.Current.Valid || track.Outgoing.Valid;
                }
                if (!alive) _empty.Add(pair.Key);
            }
            foreach (int key in _empty) _groups.Remove(key);
        }

        public void Dispose()
        {
            foreach (var group in _groups.Values)
                foreach (var page in group.Pages) page.ReleaseAll(_pool);
            _groups.Clear();
            _pool.Dispose();
        }
    }
}
