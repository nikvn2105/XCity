using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    /// <summary>Draws the visible gridless zoning slots while the zoning tool is open.</summary>
    public sealed class ZoneStripOverlayV2 : IDisposable
    {
        private const float ViewChunk = 32f;
        private const float Lift = .12f;
        private readonly ZoneStripSystem _zones;
        private readonly GameObject _root;
        private readonly Material _material;
        private readonly Mesh _mesh;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly List<EntityId> _slots = new List<EntityId>();
        private Bounds2D _bounds;
        private int _version = -1;
        private bool _visible;

        public ZoneStripOverlayV2(ZoneStripSystem zones, Transform parent)
        {
            _zones = zones ?? throw new ArgumentNullException(nameof(zones));
            var shader = Resources.Load<Shader>("XCityOverlay");
            if (shader == null) throw new InvalidOperationException("Missing XCityOverlay shader.");
            _material = new Material(shader);
            _material.SetFloat("_UseVertexAlpha", 1);
            _material.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);
            _root = new GameObject("ZoneStripOverlayV2");
            _root.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "Gridless zoning slots" };
            _mesh.MarkDynamic();
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _root.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            _root.SetActive(visible && _builder.VertexCount > 0);
        }

        public void Update(Bounds2D visibleBounds)
        {
            if (!_visible) return;
            _zones.SyncWithRoadNetwork();
            var bounds = new Bounds2D(Mathf.Floor(visibleBounds.MinX / ViewChunk) * ViewChunk,
                Mathf.Floor(visibleBounds.MinZ / ViewChunk) * ViewChunk,
                Mathf.Ceil(visibleBounds.MaxX / ViewChunk) * ViewChunk,
                Mathf.Ceil(visibleBounds.MaxZ / ViewChunk) * ViewChunk);
            if (_version == _zones.Version && _bounds.MinX == bounds.MinX && _bounds.MinZ == bounds.MinZ &&
                _bounds.MaxX == bounds.MaxX && _bounds.MaxZ == bounds.MaxZ) return;

            _builder.Clear();
            _zones.QuerySlots(bounds, _slots);
            foreach (var id in _slots)
                if (_zones.TryGetSlot(id, out var slot) && !slot.Blocked) AddSlot(slot);
            _builder.ApplyTo(_mesh);
            _root.SetActive(_builder.VertexCount > 0);
            _bounds = bounds;
            _version = _zones.Version;
        }

        private void AddSlot(in ZoneSlot slot)
        {
            var box = slot.Footprint;
            // A visible gap keeps the edges legible at a distance and at the fan of a bend.
            var display = new Obb2D(box.Center, box.HalfWidth - .08f, box.HalfDepth - .08f, box.Cos, box.Sin);
            Span<Vec2> corners = stackalloc Vec2[4];
            display.GetCorners(corners);
            Color32 color = SlotColor(slot.Category, slot.Density);
            var a = Position(corners[0], slot.GroundY);
            var b = Position(corners[1], slot.GroundY);
            var c = Position(corners[2], slot.GroundY);
            var d = Position(corners[3], slot.GroundY);
            _builder.AddQuad(a, b, c, d, Vector3.up, color);
        }

        private Vector3 Position(Vec2 point, float fallbackY)
        {
            float y = _zones.Terrain?.SampleHeight(point.X, point.Z) ?? fallbackY;
            return new Vector3(point.X, y + Lift, point.Z);
        }

        private static Color32 SlotColor(ZoneCategory category, ZoneDensity density)
        {
            byte opacity = (byte)(110 + 38 * (int)density);
            return category switch
            {
                ZoneCategory.Residential => new Color32(71, 207, 103, opacity),
                ZoneCategory.Commercial => new Color32(76, 154, 242, opacity),
                ZoneCategory.Industrial => new Color32(239, 188, 66, opacity),
                _ => new Color32(206, 217, 224, 82)
            };
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
        }
    }
}
