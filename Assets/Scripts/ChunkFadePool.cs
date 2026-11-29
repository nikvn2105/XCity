using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal struct RenderSlot
    {
        public GameObject Object;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public Mesh Mesh;

        public bool Valid => Object != null;
    }

    // Reuses chunk GameObjects/Meshes and one shared MaterialPropertyBlock so LOD crossfades never allocate per frame.
    internal sealed class RenderSlotPool : IDisposable
    {
        private const int MaxPooledSlots = 256;

        private readonly Transform _root;
        private readonly string _slotName;
        private readonly Stack<RenderSlot> _free = new Stack<RenderSlot>(64);
        private readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        private readonly int _fadePropertyId = Shader.PropertyToID("_XCityFade");
        private readonly int _invertPropertyId = Shader.PropertyToID("_XCityFadeInvert");

        public RenderSlotPool(Transform root, string slotName)
        {
            _root = root;
            _slotName = slotName;
        }

        public RenderSlot Acquire(Vector3 localOrigin, Material material, ShadowCastingMode shadows, bool receiveShadows)
        {
            RenderSlot slot;
            if (_free.Count > 0)
            {
                slot = _free.Pop();
            }
            else
            {
                var mesh = new Mesh { name = _slotName };
                mesh.MarkDynamic();
                var go = new GameObject(_slotName);
                go.transform.SetParent(_root, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                slot = new RenderSlot
                {
                    Object = go,
                    Filter = filter,
                    Renderer = renderer,
                    Mesh = mesh
                };
            }

            slot.Object.transform.localPosition = localOrigin;
            slot.Renderer.sharedMaterial = material;
            slot.Renderer.shadowCastingMode = shadows;
            slot.Renderer.receiveShadows = receiveShadows;
            slot.Renderer.enabled = true;
            slot.Object.SetActive(true);
            return slot;
        }

        public void ApplyFade(MeshRenderer renderer, float fade, bool invert)
        {
            if (renderer == null) return;
            if (fade >= 0.9999f)
            {
                renderer.SetPropertyBlock(null);
                return;
            }
            _mpb.Clear();
            _mpb.SetFloat(_fadePropertyId, Mathf.Clamp01(fade));
            if (invert) _mpb.SetFloat(_invertPropertyId, 1f);
            renderer.SetPropertyBlock(_mpb);
        }

        public void Release(ref RenderSlot slot)
        {
            if (!slot.Valid) return;
            if (slot.Mesh != null) slot.Mesh.Clear();
            if (slot.Renderer != null)
            {
                slot.Renderer.SetPropertyBlock(null);
                slot.Renderer.enabled = false;
            }
            slot.Object.SetActive(false);

            if (_free.Count < MaxPooledSlots)
            {
                _free.Push(slot);
            }
            else
            {
                UnityEngine.Object.Destroy(slot.Object);
                if (slot.Mesh != null) UnityEngine.Object.Destroy(slot.Mesh);
            }
            slot = default;
        }

        public void Dispose()
        {
            while (_free.Count > 0)
            {
                RenderSlot slot = _free.Pop();
                if (slot.Object != null) UnityEngine.Object.Destroy(slot.Object);
                if (slot.Mesh != null) UnityEngine.Object.Destroy(slot.Mesh);
            }
        }
    }

    // Two-slot LOD crossfade state (Current + Outgoing): zero mesh leaks under mid-fade detail changes.
    internal struct CrossfadeTrack
    {
        public RenderSlot Current;
        public RenderSlot Outgoing;
        public float CurrentFade;
        public float OutgoingFade;
        public bool HasComplement;

        public bool IsAnimating => Outgoing.Valid || (Current.Valid && CurrentFade < 0.9999f);

        public void PrepareReplacement(RenderSlotPool pool, bool animate)
        {
            if (!animate)
            {
                pool.Release(ref Outgoing);
                OutgoingFade = 0f;
                CurrentFade = 1f;
                HasComplement = false;
                return;
            }

            if (!Current.Valid && !Outgoing.Valid)
            {
                CurrentFade = 0f;
                OutgoingFade = 0f;
                HasComplement = false;
                return;
            }

            if (Current.Valid && (!Outgoing.Valid || CurrentFade >= OutgoingFade))
            {
                pool.Release(ref Outgoing);
                Outgoing = Current;
                OutgoingFade = CurrentFade;
                Current = default;
            }
            else
            {
                pool.Release(ref Current);
            }

            CurrentFade = Mathf.Clamp01(1f - OutgoingFade);
            HasComplement = true;
            pool.ApplyFade(Outgoing.Renderer, OutgoingFade, invert: true);
        }

        public void FadeOutToEmpty(RenderSlotPool pool, bool animate)
        {
            if (!animate)
            {
                ReleaseAll(pool);
                return;
            }

            if (Current.Valid)
            {
                if (!Outgoing.Valid || CurrentFade >= OutgoingFade)
                {
                    pool.Release(ref Outgoing);
                    Outgoing = Current;
                    OutgoingFade = CurrentFade;
                    Current = default;
                }
                else
                {
                    pool.Release(ref Current);
                }
            }

            CurrentFade = 0f;
            HasComplement = false;
            if (Outgoing.Valid) pool.ApplyFade(Outgoing.Renderer, OutgoingFade, invert: false);
        }

        public void SnapOutgoing(RenderSlotPool pool)
        {
            pool.Release(ref Outgoing);
            OutgoingFade = 0f;
            HasComplement = false;
            if (Current.Valid)
            {
                CurrentFade = 1f;
                pool.ApplyFade(Current.Renderer, 1f, invert: false);
            }
            else
            {
                CurrentFade = 0f;
            }
        }

        public bool Step(RenderSlotPool pool, float dt, float duration)
        {
            float step = duration > 0.001f ? dt / duration : 1f;
            if (Current.Valid && CurrentFade < 1f)
            {
                CurrentFade = Mathf.Min(1f, CurrentFade + step);
                pool.ApplyFade(Current.Renderer, CurrentFade, invert: false);
            }

            if (Outgoing.Valid)
            {
                OutgoingFade = Mathf.Max(0f, OutgoingFade - step);
                if (OutgoingFade <= 0.0001f)
                {
                    pool.Release(ref Outgoing);
                    OutgoingFade = 0f;
                    HasComplement = false;
                }
                else
                {
                    pool.ApplyFade(Outgoing.Renderer, OutgoingFade, invert: HasComplement && Current.Valid);
                }
            }

            return IsAnimating;
        }

        public void ReleaseAll(RenderSlotPool pool)
        {
            pool.Release(ref Current);
            pool.Release(ref Outgoing);
            CurrentFade = 0f;
            OutgoingFade = 0f;
            HasComplement = false;
        }
    }
}
