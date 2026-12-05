using UnityEngine;

namespace XCity
{
    internal static class ForkliftMeshFactory
    {
        internal const float Reach = .80f;
        private const float TineY = .01f, TineThickness = .045f;
        internal const float CargoCenterHeight = TineY + TineThickness * .5f + IntermodalContainerMesh.HalfHeight;

        internal static Vector3 RealScale
        {
            get
            {
                VehicleDimensions dim = VehicleScaleCatalog.Get(VehicleModelKind.Forklift);
                // Base authored geometry spans 0.74m (W) x 0.995m (H) x 1.50m (L including forks).
                VehicleScaleCatalog.ComputeNonUniformScale(
                    dim.Width, dim.Height, dim.Length,
                    0.74f, 0.995f, 1.50f,
                    out float sx, out float sy, out float sz);
                return new Vector3(sx, sy, sz);
            }
        }

        internal static void Build(MeshBuilder builder, out Mesh body, out Mesh forks)
        {
            var yellow = new Color32(234, 175, 39, 255);
            var steel = new Color32(62, 67, 74, 255);
            var glass = new Color32(78, 116, 132, 255);
            builder.Clear();
            builder.SetFrame(Vector3.zero, 0);
            builder.AddBox(new Vector3(0f, .24f, -.13f), new Vector3(.62f, .27f, .92f), yellow, yellow);
            builder.AddBox(new Vector3(0f, .56f, -.17f), new Vector3(.43f, .38f, .40f), glass, steel);
            builder.AddBox(new Vector3(0f, .78f, -.17f), new Vector3(.54f, .07f, .47f), yellow, yellow);
            for (int side = -1; side <= 1; side += 2)
            {
                builder.AddBox(new Vector3(.29f * side, .16f, -.42f), new Vector3(.12f, .30f, .25f), steel, steel);
                builder.AddBox(new Vector3(.30f * side, .16f, .22f), new Vector3(.14f, .30f, .26f), steel, steel);
                builder.AddBox(new Vector3(.19f * side, .53f, .34f), new Vector3(.058f, .93f, .058f), steel, steel);
            }
            body = new Mesh { name = "Freight yard forklift" };
            builder.ApplyTo(body);

            builder.Clear();
            builder.SetFrame(Vector3.zero, 0);
            builder.AddBox(new Vector3(0f, .04f, .40f), new Vector3(.48f, .12f, .08f), steel, steel);
            for (int side = -1; side <= 1; side += 2)
                builder.AddBox(new Vector3(.115f * side, TineY, .64f), new Vector3(.075f, TineThickness, .54f), steel, steel);
            forks = new Mesh { name = "Forklift carriage" };
            builder.ApplyTo(forks);

            Vector3 scale = RealScale;
            ScaleMesh(body, scale);
            ScaleMesh(forks, scale);
        }

        private static void ScaleMesh(Mesh mesh, Vector3 scale)
        {
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] = Vector3.Scale(verts[i], scale);
                norms[i] = Vector3.Scale(norms[i], inv).normalized;
            }
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.RecalculateBounds();
        }
    }
}
