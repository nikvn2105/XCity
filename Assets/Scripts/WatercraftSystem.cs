using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal static partial class WatercraftSystem
    {
        private const byte PartHull = 0;
        private const byte PartWake = 1;
        private const byte PartStrobe = 2;
        private const byte PartCargoLift = 3;

        private enum VesselKind
        {
            CargoShip,
            Ferry,
            Tugboat,
            CoastGuard,
            Yacht,
            SuperContainer
        }

        private sealed class VesselTemplate
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Color32[] Colors;
            public int[] Triangles;
            public byte[] PartIds;
            public VesselKind Kind;
            public string DisplayName;
            public float Speed;
            public float Radius;
            public float Length;
            public Color32 StrobeColor;
        }

        private static readonly Color32 WakeFoam = new Color32(232, 246, 252, 255);
        private static readonly Color32 GlassDark = new Color32(36, 54, 72, 0);
        private static readonly Color32 NavGlowWhite = new Color32(246, 250, 255, 0);
        private static readonly Color32 StrobeDim = new Color32(42, 42, 48, 255);

        private static VesselTemplate[] _templates;

        private static void AddHullShape(MeshBuilder b, float width, float sternLen, float bowLen, float freeboard,
            Color32 bootTop, Color32 lowerHull, Color32 upperHull, Color32 deckColor)
        {
            const float keel = -0.16f;
            float bootTopY = freeboard > 1.2f ? freeboard * 0.32f : Mathf.Min(freeboard * 0.34f, 0.24f);
            float gunwaleY = freeboard > 1.2f ? freeboard - 0.16f : freeboard - 0.12f;
            float zShoulder = sternLen * 0.5f;
            float zMidBow = zShoulder + bowLen * 0.52f;
            float zBow = zShoulder + bowLen;
            float hw = width * 0.5f;
            float sternZ = -zShoulder;
            Span<float> stations = stackalloc float[] { sternZ, sternZ + sternLen * .14f, zShoulder, zMidBow, zBow };
            Span<float> widths = stackalloc float[] { hw * .78f, hw, hw, hw * .56f, 0f };

            // The stern closes at a chamfered transom and the bow narrows to a raked stem.
            for (int i = 0; i < stations.Length - 1; i++)
            {
                float z0 = stations[i], z1 = stations[i + 1];
                float w0 = widths[i], w1 = widths[i + 1];
                Tier(z0, z1, w0, w1, keel, bootTopY, .68f, .91f, bootTop);
                Tier(z0, z1, w0, w1, bootTopY, gunwaleY, .91f, .99f, lowerHull);
                Tier(z0, z1, w0, w1, gunwaleY, freeboard, .99f, 1f, upperHull);
                var left = new Vector3(-w0, freeboard, z0);
                var right = new Vector3(w0, freeboard, z0);
                if (w1 == 0f) b.AddTriangle(left, right, new Vector3(0f, freeboard, z1), Vector3.up, deckColor);
                else b.AddQuad(left, right, new Vector3(w1, freeboard, z1), new Vector3(-w1, freeboard, z1), Vector3.up, deckColor);
            }

            void Tier(float z0, float z1, float w0, float w1, float lower, float upper,
                float lowerBeam, float upperBeam, Color32 paint)
            {
                float bottomZ = w1 == 0f ? z1 - bowLen * .115f * (freeboard - lower) / (freeboard - keel) : z1;
                float topZ = w1 == 0f ? z1 - bowLen * .115f * (freeboard - upper) / (freeboard - keel) : z1;
                for (int side = -1; side <= 1; side += 2)
                    b.AddQuad(new Vector3(side * w0 * lowerBeam, lower, z0),
                        new Vector3(side * w1 * lowerBeam, lower, bottomZ),
                        new Vector3(side * w1 * upperBeam, upper, topZ),
                        new Vector3(side * w0 * upperBeam, upper, z0), Vector3.right * side, paint);
                if (z0 == sternZ)
                    b.AddQuad(new Vector3(-w0 * lowerBeam, lower, z0), new Vector3(w0 * lowerBeam, lower, z0),
                        new Vector3(w0 * upperBeam, upper, z0), new Vector3(-w0 * upperBeam, upper, z0), Vector3.back, paint);
            }
        }

               private static void AddWakeFoam(MeshBuilder b, List<byte> parts, float sternZ, float halfBeam, float length, Action<int, byte> mark)
        {
            int start = b.VertexCount;
            Color32 foamBright = new Color32(236, 246, 252, 255);
            Color32 foamMid = new Color32(158, 206, 228, 255);
            Color32 seaSoft = new Color32(62, 122, 162, 255);

            const int steps = 3;
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps;
                float t1 = (i + 1) / (float)steps;
                float z0 = sternZ - length * t0;
                float z1 = sternZ - length * t1;
                Color32 c0 = Color32.Lerp(foamBright, i == 0 ? foamMid : seaSoft, t0);
                Color32 c1 = Color32.Lerp(foamBright, seaSoft, t1);

                float in0 = Mathf.Lerp(halfBeam * 0.35f, halfBeam * 0.72f, t0);
                float out0 = Mathf.Lerp(halfBeam * 0.85f, halfBeam * 1.75f, t0);
                float in1 = Mathf.Lerp(halfBeam * 0.35f, halfBeam * 0.72f, t1);
                float out1 = Mathf.Lerp(halfBeam * 0.85f, halfBeam * 1.75f, t1);

                b.AddQuadColors(
                    new Vector3(-out0, 0f, z0), new Vector3(-in0, 0f, z0),
                    new Vector3(-in1, 0f, z1), new Vector3(-out1, 0f, z1),
                    c0, c0, c1, c1, Vector3.up);
                b.AddQuadColors(
                    new Vector3(in0, 0f, z0), new Vector3(out0, 0f, z0),
                    new Vector3(out1, 0f, z1), new Vector3(in1, 0f, z1),
                    c0, c0, c1, c1, Vector3.up);
            }

            b.AddQuadColors(
                new Vector3(-halfBeam * 0.28f, 0.01f, sternZ), new Vector3(halfBeam * 0.28f, 0.01f, sternZ),
                new Vector3(halfBeam * 0.42f, 0.01f, sternZ - length * 0.65f), new Vector3(-halfBeam * 0.42f, 0.01f, sternZ - length * 0.65f),
                foamBright, foamBright, seaSoft, seaSoft, Vector3.up);

            mark(start, PartWake);
        }

        private static VesselTemplate Bake(MeshBuilder b, List<byte> parts, VesselKind kind, string name,
            float speed, float radius, Color32 strobeColor)
        {
            var mesh = new Mesh();
            b.ApplyTo(mesh);
            Vector3[] verts = mesh.vertices;
            while (parts.Count < verts.Length) parts.Add(PartHull);

            var tpl = new VesselTemplate
            {
                Vertices = verts,
                Normals = mesh.normals,
                Colors = mesh.colors32,
                Triangles = mesh.triangles,
                PartIds = parts.ToArray(),
                Kind = kind,
                DisplayName = name,
                Speed = speed,
                Radius = radius,
                StrobeColor = strobeColor
            };
            UnityEngine.Object.Destroy(mesh);
            return tpl;
        }

    }
}
