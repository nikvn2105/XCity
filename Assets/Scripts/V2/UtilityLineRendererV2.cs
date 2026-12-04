using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class UtilityLineRendererV2 : IDisposable
    {
        private static readonly Color32 PoleColor = new Color32(112, 106, 92, 255);
        private static readonly Color32 WireColor = new Color32(45, 48, 54, 255);
        private static readonly Color32 PipeColor = new Color32(38, 224, 245, 245);
        private readonly ContinuousHeightmap _terrain;
        private readonly UtilitiesV2 _utilities;
        private readonly Material _pipeMaterial;
        private readonly Mesh _wireMesh = new Mesh { name = "Power lines" }, _pipeMesh = new Mesh { name = "Water pipes" };
        private readonly MeshRenderer _pipeRenderer;
        private readonly MeshBuilder _wire = new MeshBuilder(), _pipe = new MeshBuilder();
        private int _lineVersion = -1, _terrainVersion = -1;

        internal UtilityLineRendererV2(Transform parent, RestoredCityV2 city, Material surface)
        {
            _terrain = city.Terrain;
            _utilities = city.Economy.Utilities;
            _pipeMaterial = new Material(Resources.Load<Shader>("XCityOverlay")) { renderQueue = 3013 };
            _pipeMaterial.SetFloat("_UseVertexAlpha", 1);
            CreateRenderer(parent, _wireMesh, surface);
            _pipeRenderer = CreateRenderer(parent, _pipeMesh, _pipeMaterial);
            _pipeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _pipeRenderer.receiveShadows = false;
            _pipeRenderer.enabled = false;
        }

        private static MeshRenderer CreateRenderer(Transform parent, Mesh mesh, Material material)
        {
            var root = new GameObject(mesh.name);
            root.transform.SetParent(parent, false);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        internal void Refresh(bool showPipes)
        {
            if (_pipeRenderer.enabled != showPipes) _pipeRenderer.enabled = showPipes;
            if (_lineVersion == _utilities.LineVersion && _terrainVersion == _terrain.Version) return;
            _lineVersion = _utilities.LineVersion;
            _terrainVersion = _terrain.Version;
            _pipe.Clear();
            _wire.Clear();
            for (int i = 0; i < _utilities.LineCount; i++)
            {
                var line = _utilities.LineAt(i);
                for (int p = 1; p < line.PointCount; p++)
                {
                    var start = line.Point(p - 1);
                    var end = line.Point(p);
                    if (line.Kind == UtilityLineKind.PowerLine) AddWireSpan(start, end, p == 1);
                    else AddPipeSpan(start, end);
                }
            }
            _pipe.ApplyTo(_pipeMesh);
            _wire.ApplyTo(_wireMesh);
        }

        private Vector3 AboveSurface(Vec3 point, float clearance) => new Vector3(point.X,
            Mathf.Max(0, _terrain.SampleHeight(point.X, point.Z)) + clearance, point.Z);

        private void AddPipeSpan(Vec3 start, Vec3 end)
        {
            Vector3 side = new Vector3(end.Z - start.Z, 0, start.X - end.X).normalized * .9f;
            if (side.sqrMagnitude == 0) return;
            int sections = Mathf.Max(1, Mathf.CeilToInt(UtilityLineV2.Distance(start, end) / 4));
            Vector3 previous = AboveSurface(start, .2f);
            for (int i = 1; i <= sections; i++)
            {
                Vector3 current = AboveSurface(Vec3.Lerp(start, end, i / (float)sections), .2f);
                _pipe.AddQuad(previous - side, previous + side, current + side, current - side, Vector3.up, PipeColor);
                previous = current;
            }
            _pipe.AddQuad(previous - side, previous + Vector3.Cross(side, Vector3.up), previous + side,
                previous - Vector3.Cross(side, Vector3.up), Vector3.up, PipeColor);
        }

        private void AddWireSpan(Vec3 start, Vec3 end, bool firstSpan)
        {
            float distance = UtilityLineV2.Distance(start, end);
            if (distance == 0) return;
            Vector3 side = new Vector3(end.Z - start.Z, 0, start.X - end.X).normalized;
            int spans = Mathf.CeilToInt(distance / 40);
            Vector3 previous = PoleTop(start);
            if (firstSpan) AddPole(previous);
            for (int i = 1; i <= spans; i++)
            {
                Vector3 next = PoleTop(Vec3.Lerp(start, end, i / (float)spans));
                AddPole(next);
                float sag = Mathf.Min(1.5f, distance / spans * .035f);
                Vector3 from = previous;
                for (int s = 1; s <= 6; s++)
                {
                    float t = s / 6f;
                    Vector3 to = Vector3.Lerp(previous, next, t) - Vector3.up * (4 * sag * t * (1 - t));
                    AddBeam(from, to, side, .10f, WireColor);
                    from = to;
                }
                previous = next;
            }

            Vector3 PoleTop(Vec3 p) => new Vector3(p.X, Mathf.Max(AboveSurface(p, 0).y, p.Y) + 9, p.Z);

            void AddPole(Vector3 top)
            {
                float baseY = Mathf.Max(-.5f, _terrain.SampleHeight(top.x, top.z));
                var foot = new Vector3(top.x, baseY, top.z);
                _wire.AddCylinder(foot, .34f, .22f, top.y - foot.y, 6, PoleColor, true, PoleColor);
                Vector3 bracket = top - Vector3.up * .42f;
                AddBeam(bracket - side * 1.12f, bracket + side * 1.12f, Vector3.Cross(side, Vector3.up), .13f, PoleColor);
            }
        }

        private void AddBeam(Vector3 a, Vector3 b, Vector3 sideDirection, float halfWidth, Color32 color)
        {
            Vector3 side = sideDirection * halfWidth;
            Vector3 up = Vector3.Cross(sideDirection, (b - a).normalized) * halfWidth;
            _wire.AddQuad(a - side + up, b - side + up, b + side + up, a + side + up, up.normalized, color);
            _wire.AddQuad(a + side - up, b + side - up, b - side - up, a - side - up, -up.normalized, color);
            _wire.AddQuad(a + side + up, b + side + up, b + side - up, a + side - up, sideDirection, color);
            _wire.AddQuad(a - side - up, b - side - up, b - side + up, a - side + up, -sideDirection, color);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_wireMesh);
            UnityEngine.Object.Destroy(_pipeMesh);
            UnityEngine.Object.Destroy(_pipeMaterial);
        }
    }
}
