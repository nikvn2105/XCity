using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        public int ActiveFadeCount => _fadingChunks.Count;

        public void FlushUrgentFarBlocks()
        {
            if (_urgentFarBlocks.Count == 0) return;
            foreach (Vector2Int block in _urgentFarBlocks)
            {
                _dirtyFar.Remove(block);
                RebuildFarBlock(block);
            }
            _urgentFarBlocks.Clear();
        }

        public void UpdateFades(float dt, float duration)
        {
            for (int i = _fadingChunks.Count - 1; i >= 0; i--)
            {
                Vector2Int c = _fadingChunks[i];
                bool any = _groundTracks[c.x, c.y].Step(_slotPool, dt, duration);
                any |= _sceneryTracks[c.x, c.y].Step(_slotPool, dt, duration);
                any |= _glowTracks[c.x, c.y].Step(_slotPool, dt, duration);
                if (any) continue;

                _isFading[c.x, c.y] = false;
                int last = _fadingChunks.Count - 1;
                _fadingChunks[i] = _fadingChunks[last];
                _fadingChunks.RemoveAt(last);

                if (_details[c.x, c.y] == ChunkDetail.Far && !_inMergedFar[c.x, c.y])
                    _dirtyFar.Add(new Vector2Int(c.x / FarBlockChunks, c.y / FarBlockChunks));
            }
        }

        private void TrackFade(int x, int z)
        {
            if (_isFading[x, z] ||
                !(_groundTracks[x, z].IsAnimating || _sceneryTracks[x, z].IsAnimating || _glowTracks[x, z].IsAnimating))
            {
                return;
            }
            _isFading[x, z] = true;
            _fadingChunks.Add(new Vector2Int(x, z));
        }

        private void SnapGroundFades()
        {
            for (int i = 0; i < _fadingChunks.Count; i++)
            {
                Vector2Int c = _fadingChunks[i];
                _groundTracks[c.x, c.y].SnapOutgoing(_slotPool);
            }
        }

        private void ApplyTrackLayer(MeshBuilder builder, ref CrossfadeTrack track, Vector3 origin, ShadowCastingMode shadows,
            Material material = null)
        {
            if (builder.VertexCount == 0)
            {
                _slotPool.Release(ref track.Current);
                track.HasComplement = false;
                return;
            }

            Material mat = material ?? _material;
            bool receiveShadows = material == null;
            if (!track.Current.Valid)
            {
                track.Current = _slotPool.Acquire(origin, mat, shadows, receiveShadows);
            }
            else
            {
                track.Current.Renderer.sharedMaterial = mat;
                track.Current.Renderer.shadowCastingMode = shadows;
                track.Current.Renderer.receiveShadows = receiveShadows;
                track.Current.Object.transform.localPosition = origin;
            }
            builder.ApplyTo(track.Current.Mesh);
            _slotPool.ApplyFade(track.Current.Renderer, track.CurrentFade, invert: false);
        }

        private void BuildSingleFarChunk(int cx, int cz, bool outgoing)
        {
            _farSurface.Clear();
            _farSurface.SetFrame(Vector3.zero, 0);
            int originX = cx * ChunkSize;
            int originZ = cz * ChunkSize;
            AppendFarChunkSurface(_farSurface, cx, cz, originX, originZ);
            if (_farSurface.VertexCount == 0)
            {
                if (!outgoing) _groundTracks[cx, cz].HasComplement = false;
                return;
            }

            var origin = new Vector3(originX * _cellSize, 0f, originZ * _cellSize);
            RenderSlot slot = _slotPool.Acquire(origin, _material, ShadowCastingMode.Off, receiveShadows: true);
            _farSurface.ApplyTo(slot.Mesh);
            ref CrossfadeTrack track = ref _groundTracks[cx, cz];
            if (outgoing)
            {
                _slotPool.Release(ref track.Outgoing);
                track.Outgoing = slot;
                track.OutgoingFade = 1f;
                track.HasComplement = false;
                _slotPool.ApplyFade(slot.Renderer, 1f, invert: false);
            }
            else
            {
                _slotPool.Release(ref track.Current);
                track.Current = slot;
                _slotPool.ApplyFade(slot.Renderer, track.CurrentFade, invert: false);
            }
        }
    }
}
