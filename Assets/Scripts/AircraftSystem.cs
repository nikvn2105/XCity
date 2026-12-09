using System;
using UnityEngine;
using UnityEngine.Rendering;
using XCity.V2;

namespace XCity
{
    /// <summary>
    /// Mobile-optimized, single-draw-call procedural renderer for commercial aircraft
    /// driven by <see cref="AircraftSimulationV2"/>. Renders swept-wing jetliners
    /// with airline liveries, wingtip/strobe lights, and blinking ATC tower beacons.
    /// </summary>
    internal sealed class AircraftSystem : IDisposable
    {
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        private const float StrobeFreq = 2.4f;

        private const byte PartBody = 0;
        private const byte PartStrobeWhite = 1;
        private const byte PartBeaconRed = 2;

        private sealed class JetTemplate
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Color32[] Colors;
            public int[] Triangles;
            public byte[] PartIds;
        }

        private static readonly Color32 FuselageWhite = new Color32(236, 240, 246, 255);
        private static readonly Color32 BellyGrey = new Color32(182, 188, 198, 255);
        private static readonly Color32 WingGrey = new Color32(204, 210, 218, 255);
        private static readonly Color32 EngineDark = new Color32(72, 78, 88, 255);
        private static readonly Color32 CockpitGlass = new Color32(36, 56, 82, 255);
        private static readonly Color32 StrobeDim = new Color32(46, 48, 56, 255);
        private static readonly Color32 StrobeWhite = new Color32(252, 254, 255, 0);
        private static readonly Color32 BeaconRed = new Color32(255, 48, 42, 0);

        private static JetTemplate[] _templates;

        private readonly AircraftSimulationV2 _simulation;
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Bounds _mapBounds;

        private Vector3[] _renderVertices = Array.Empty<Vector3>();
        private Vector3[] _renderNormals = Array.Empty<Vector3>();
        private Color32[] _renderColors = Array.Empty<Color32>();
        private int[] _renderTriangles = Array.Empty<int>();
        private int _vertexCount;
        private int _triangleCount;
        private int _renderedCount = -1;
        private byte[] _renderedLiveries = Array.Empty<byte>();
        private int _lastStrobeStep = -1;
        private float _time;

        public int ActiveCount => _simulation.ActiveCount;
        public AircraftSimulationV2 Simulation => _simulation;

        public AircraftSystem(BuildingManagerV2 buildings, Material material, Transform parent)
        {
            _simulation = new AircraftSimulationV2(buildings);
            float span = buildings.Terrain.WorldSize;
            float pad = AircraftSimulationV2.SkyEdgeDistance;
            _mapBounds = new Bounds(
                new Vector3(span * 0.5f, 160f, span * 0.5f),
                new Vector3(span + pad * 2f, 480f, span + pad * 2f));

            _mesh = new Mesh { name = "CityCommercialAircraft" };
            _mesh.MarkDynamic();
            _mesh.bounds = _mapBounds;

            _go = new GameObject("CommercialAircraft");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        public void Update(float dt)
        {
            if (dt > 0f)
            {
                _time += dt;
                _simulation.Tick(dt);
            }
            RenderAircraft();
        }

        private void RenderAircraft()
        {
            int count = _simulation.ActiveCount;
            if (count == 0)
            {
                if (_renderedCount != 0)
                {
                    _mesh.Clear();
                    _vertexCount = 0;
                    _triangleCount = 0;
                    _renderedCount = 0;
                }
                return;
            }

            EnsureTemplates();
            bool topologyDirty = count != _renderedCount;
            for (int i = 0; !topologyDirty && i < count; i++)
                topologyDirty = _simulation.GetAgent(i).LiveryIndex != _renderedLiveries[i];
            if (topologyDirty)
            {
                if (_renderedLiveries.Length < count) Array.Resize(ref _renderedLiveries, count);
                int totalVerts = 0;
                int totalTris = 0;
                for (int i = 0; i < count; i++)
                {
                    var agent = _simulation.GetAgent(i);
                    JetTemplate tpl = _templates[agent.LiveryIndex % _templates.Length];
                    _renderedLiveries[i] = agent.LiveryIndex;
                    totalVerts += tpl.Vertices.Length;
                    totalTris += tpl.Triangles.Length;
                }

                _vertexCount = totalVerts;
                _triangleCount = totalTris;
                if (_renderVertices.Length < totalVerts)
                {
                    _renderVertices = new Vector3[totalVerts];
                    _renderNormals = new Vector3[totalVerts];
                    _renderColors = new Color32[totalVerts];
                }
                if (_renderTriangles.Length < totalTris)
                    _renderTriangles = new int[totalTris];

                int vOffset = 0;
                int tOffset = 0;
                for (int i = 0; i < count; i++)
                {
                    var agent = _simulation.GetAgent(i);
                    JetTemplate tpl = _templates[agent.LiveryIndex % _templates.Length];
                    Array.Copy(tpl.Colors, 0, _renderColors, vOffset, tpl.Colors.Length);
                    int[] srcTris = tpl.Triangles;
                    for (int t = 0; t < srcTris.Length; t++)
                        _renderTriangles[tOffset + t] = srcTris[t] + vOffset;

                    vOffset += tpl.Vertices.Length;
                    tOffset += srcTris.Length;
                }
                _renderedCount = count;
                _lastStrobeStep = -1;
            }

            int strobeStep = (int)(_time * StrobeFreq) & 1;
            bool updateColors = topologyDirty || strobeStep != _lastStrobeStep;
            _lastStrobeStep = strobeStep;

            int vertCursor = 0;
            for (int i = 0; i < count; i++)
            {
                var agent = _simulation.GetAgent(i);
                JetTemplate tpl = _templates[agent.LiveryIndex % _templates.Length];

                Vector3 basePos = new Vector3(agent.Position.X, agent.Position.Y, agent.Position.Z);
                // Pitch up is negative X rotation in Unity when forward is +Z.
                Quaternion rot = Quaternion.Euler(
                    -agent.PitchRadians * Mathf.Rad2Deg,
                    agent.YawRadians * Mathf.Rad2Deg,
                    agent.RollRadians * Mathf.Rad2Deg);

                Vector3[] srcV = tpl.Vertices;
                Vector3[] srcN = tpl.Normals;
                byte[] partIds = tpl.PartIds;
                bool lightsOn = agent.LightsOn;

                for (int k = 0; k < srcV.Length; k++)
                {
                    _renderVertices[vertCursor] = basePos + rot * srcV[k];
                    _renderNormals[vertCursor] = rot * srcN[k];

                    if (updateColors)
                    {
                        byte part = partIds[k];
                        if (part == PartStrobeWhite)
                            _renderColors[vertCursor] = lightsOn && strobeStep == 0 ? StrobeWhite : StrobeDim;
                        else if (part == PartBeaconRed)
                            _renderColors[vertCursor] = lightsOn && strobeStep == 1 ? BeaconRed : StrobeDim;
                    }
                    vertCursor++;
                }
            }

            if (topologyDirty)
            {
                _mesh.Clear();
                if (_vertexCount > 0)
                {
                    _mesh.SetVertices(_renderVertices, 0, _vertexCount, DynamicMeshFlags);
                    _mesh.SetNormals(_renderNormals, 0, _vertexCount, DynamicMeshFlags);
                    _mesh.SetColors(_renderColors, 0, _vertexCount, DynamicMeshFlags);
                    _mesh.SetTriangles(_renderTriangles, 0, _triangleCount, 0, false, 0);
                }
                _mesh.bounds = _mapBounds;
            }
            else if (_vertexCount > 0)
            {
                _mesh.SetVertices(_renderVertices, 0, _vertexCount, DynamicMeshFlags);
                _mesh.SetNormals(_renderNormals, 0, _vertexCount, DynamicMeshFlags);
                if (updateColors) _mesh.SetColors(_renderColors, 0, _vertexCount, DynamicMeshFlags);
            }
        }

        private static void EnsureTemplates()
        {
            if (_templates != null) return;
            _templates = new[]
            {
                BuildJetTemplate(new Color32(18, 92, 168, 255), new Color32(238, 192, 54, 255)),  // VietSky Blue & Gold
                BuildJetTemplate(new Color32(186, 38, 44, 255), new Color32(242, 196, 56, 255)),  // Lotus Red & Gold
                BuildJetTemplate(new Color32(24, 134, 114, 255), new Color32(234, 240, 246, 255)) // Emerald Coastal
            };
        }

        private static JetTemplate BuildJetTemplate(Color32 tailColor, Color32 stripeColor)
        {
            // Local space: +Z nose forward, +Y up, +X right. ~16m long narrow-body regional jet.
            var builder = new MeshBuilder();
            var partIds = new System.Collections.Generic.List<byte>(256);

            void TrackPart(int before, byte part)
            {
                int added = builder.VertexCount - before;
                for (int i = 0; i < added; i++) partIds.Add(part);
            }

            int start = builder.VertexCount;
            // Fuselage main body & belly
            builder.AddBox(new Vector3(0f, 1.55f, 0.2f), new Vector3(1.85f, 1.85f, 11.2f), FuselageWhite, FuselageWhite);
            builder.AddBox(new Vector3(0f, 0.82f, 0.2f), new Vector3(1.65f, 0.52f, 10.6f), BellyGrey, BellyGrey);
            // Airline livery cheatline along fuselage
            builder.AddBox(new Vector3(0f, 1.48f, 0.0f), new Vector3(1.92f, 0.24f, 10.2f), stripeColor, stripeColor);
            // Tapered nose cone & cockpit windshield
            builder.AddBox(new Vector3(0f, 1.42f, 6.7f), new Vector3(1.45f, 1.45f, 2.2f), FuselageWhite, FuselageWhite);
            builder.AddBox(new Vector3(0f, 1.25f, 8.2f), new Vector3(0.95f, 0.95f, 1.2f), FuselageWhite, FuselageWhite);
            builder.AddBox(new Vector3(0f, 1.86f, 6.45f), new Vector3(1.38f, 0.44f, 1.15f), CockpitGlass, CockpitGlass);
            // Tail cone
            builder.AddBox(new Vector3(0f, 1.65f, -6.5f), new Vector3(1.25f, 1.35f, 2.5f), tailColor, tailColor);

            // Swept main wings (left & right) + winglets
            for (int side = -1; side <= 1; side += 2)
            {
                builder.AddBox(new Vector3(side * 3.2f, 1.25f, 0.4f), new Vector3(4.8f, 0.26f, 2.6f), WingGrey, WingGrey);
                builder.AddBox(new Vector3(side * 6.5f, 1.32f, -0.45f), new Vector3(3.6f, 0.20f, 1.65f), WingGrey, WingGrey);
                // Winglet tip
                builder.AddBox(new Vector3(side * 8.3f, 1.82f, -0.75f), new Vector3(0.18f, 0.95f, 0.72f), tailColor, tailColor);
                // Underwing turbofan engine nacelle
                builder.AddBox(new Vector3(side * 3.1f, 0.72f, 1.25f), new Vector3(0.86f, 0.86f, 2.15f), EngineDark, FuselageWhite);
            }

            // Horizontal stabilizer & vertical tail fin
            builder.AddBox(new Vector3(0f, 1.95f, -6.9f), new Vector3(6.2f, 0.20f, 1.45f), WingGrey, WingGrey);
            builder.AddBox(new Vector3(0f, 3.65f, -6.5f), new Vector3(0.26f, 3.2f, 2.25f), tailColor, tailColor);
            builder.AddBox(new Vector3(0f, 3.95f, -6.7f), new Vector3(0.30f, 0.55f, 1.85f), stripeColor, stripeColor);
            // Landing gear struts (subtle dark stubs underneath)
            builder.AddBox(new Vector3(0f, 0.35f, 5.4f), new Vector3(0.24f, 0.55f, 0.24f), EngineDark, EngineDark);
            builder.AddBox(new Vector3(-1.5f, 0.35f, 0.2f), new Vector3(0.28f, 0.55f, 0.28f), EngineDark, EngineDark);
            builder.AddBox(new Vector3(1.5f, 0.35f, 0.2f), new Vector3(0.28f, 0.55f, 0.28f), EngineDark, EngineDark);
            TrackPart(start, PartBody);

            // Wingtip strobe lights
            start = builder.VertexCount;
            builder.AddBox(new Vector3(-8.45f, 1.45f, -0.75f), new Vector3(0.24f, 0.24f, 0.24f), StrobeWhite, StrobeWhite);
            builder.AddBox(new Vector3(8.45f, 1.45f, -0.75f), new Vector3(0.24f, 0.24f, 0.24f), StrobeWhite, StrobeWhite);
            TrackPart(start, PartStrobeWhite);

            // Upper dorsal anti-collision red beacon
            start = builder.VertexCount;
            builder.AddBox(new Vector3(0f, 2.58f, 1.2f), new Vector3(0.26f, 0.22f, 0.26f), BeaconRed, BeaconRed);
            TrackPart(start, PartBeaconRed);

            var tmpMesh = new Mesh();
            builder.ApplyTo(tmpMesh);
            var tpl = new JetTemplate
            {
                Vertices = tmpMesh.vertices,
                Normals = tmpMesh.normals,
                Colors = tmpMesh.colors32,
                Triangles = tmpMesh.triangles,
                PartIds = partIds.ToArray()
            };
            UnityEngine.Object.DestroyImmediate(tmpMesh);
            return tpl;
        }

        public void Dispose()
        {
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
