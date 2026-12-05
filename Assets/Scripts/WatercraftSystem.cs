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
            float hwMid = hw * 0.56f;

            b.AddBox(new Vector3(0f, (keel + bootTopY) * 0.5f, 0f), new Vector3(width * 0.98f, bootTopY - keel, sternLen), bootTop, bootTop);
            b.AddBox(new Vector3(0f, (bootTopY + gunwaleY) * 0.5f, 0f), new Vector3(width, gunwaleY - bootTopY, sternLen), lowerHull, lowerHull);
            b.AddBox(new Vector3(0f, (gunwaleY + freeboard) * 0.5f, 0f), new Vector3(width + 0.04f, freeboard - gunwaleY, sternLen + 0.04f), upperHull, deckColor);

            void BowTier(float y0, float y1, Color32 col)
            {
                b.AddQuad(new Vector3(-hw, y1, zShoulder), new Vector3(-hwMid, y1, zMidBow),
                    new Vector3(-hwMid, y0, zMidBow), new Vector3(-hw, y0, zShoulder), Vector3.left, col);
                b.AddQuad(new Vector3(-hwMid, y1, zMidBow), new Vector3(0f, y1 + 0.02f, zBow),
                    new Vector3(0f, y0, zBow), new Vector3(-hwMid, y0, zMidBow), Vector3.left, col);
                b.AddQuad(new Vector3(0f, y1 + 0.02f, zBow), new Vector3(hwMid, y1, zMidBow),
                    new Vector3(hwMid, y0, zMidBow), new Vector3(0f, y0, zBow), Vector3.right, col);
                b.AddQuad(new Vector3(hwMid, y1, zMidBow), new Vector3(hw, y1, zShoulder),
                    new Vector3(hw, y0, zShoulder), new Vector3(hwMid, y0, zMidBow), Vector3.right, col);
            }

            BowTier(keel, bootTopY, bootTop);
            BowTier(bootTopY, gunwaleY, lowerHull);
            BowTier(gunwaleY, freeboard, upperHull);

            var deckL = new Vector3(-hw, freeboard, zShoulder);
            var deckR = new Vector3(hw, freeboard, zShoulder);
            var midL = new Vector3(-hwMid, freeboard, zMidBow);
            var midR = new Vector3(hwMid, freeboard, zMidBow);
            var bowTop = new Vector3(0f, freeboard + 0.06f, zBow);
            b.AddQuad(deckL, deckR, midR, midL, Vector3.up, deckColor);
            b.AddTriangle(midL, midR, bowTop, Vector3.up, deckColor);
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
