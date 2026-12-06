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

        private static readonly Color32 Paint = new Color32(198, 147, 53, 255);
        private static readonly Color32 Highlight = new Color32(222, 179, 93, 255);
        private static readonly Color32 Frame = new Color32(48, 54, 58, 255);
        private static readonly Color32 Steel = new Color32(131, 138, 141, 255);
        private static readonly Color32 Rubber = new Color32(28, 31, 33, 255);

        internal static Mesh Build(MeshBuilder builder)
        {
            builder.Clear();
            builder.SetFrame(Vector3.zero, 0);
            AddBody(builder);
            AddForks(builder);
            var mesh = new Mesh { name = "Cargo forklift" };
            builder.ApplyTo(mesh);
            ScaleMesh(mesh, RealScale);
            return mesh;
        }

        private static void AddBody(MeshBuilder builder)
        {
            // Taper the counterweight toward the bumper and shadow the lower chassis.
            HullBand(builder, .11f, .23f, .18f, -.59f, .34f, .30f, -.54f, .35f, Frame);
            HullBand(builder, .23f, .43f, .30f, -.54f, .35f, .27f, -.48f, .28f, Paint);
            builder.AddBox(new Vector3(0, .437f, -.345f), new Vector3(.50f, .018f, .25f), Paint, Highlight);
            builder.AddBox(new Vector3(0, .49f, -.23f), new Vector3(.21f, .07f, .18f), Rubber, Frame);
            builder.AddBox(new Vector3(0, .56f, -.33f), new Vector3(.21f, .15f, .044f), Rubber, Frame);
            builder.AddBox(new Vector3(0, .49f, .12f), new Vector3(.32f, .095f, .13f), Frame, Frame);
            builder.AddBox(new Vector3(-.075f, .55f, .085f), new Vector3(.075f, .025f, .06f), Rubber, Frame);
            builder.AddBox(new Vector3(0, .84f, -.12f), new Vector3(.55f, .047f, .51f), Paint, Highlight);
            for (int i = -2; i <= 2; i++)
                builder.AddBox(new Vector3(i * .095f, .81f, -.12f), new Vector3(.023f, .035f, .48f), Frame, Frame);
            builder.AddBox(new Vector3(0, .896f, -.31f), new Vector3(.073f, .064f, .072f),
                new Color32(193, 121, 38, 255), Highlight);
            builder.AddBox(new Vector3(0, .62f, .34f), new Vector3(.42f, .043f, .055f), Frame, Steel);
            builder.AddBox(new Vector3(0, .45f, .333f), new Vector3(.05f, .53f, .05f), Frame, Steel);
            builder.AddBox(new Vector3(0, .68f, .333f), new Vector3(.024f, .32f, .024f), Steel, Steel);
            for (int side = -1; side <= 1; side += 2)
            {
                builder.AddWheelCylinder(new Vector3(.284f * side, .139f, -.413f), .139f, .122f, 12, Rubber, Steel);
                builder.AddWheelCylinder(new Vector3(.30f * side, .17f, .212f), .17f, .14f, 12, Rubber, Steel);
                builder.AddBox(new Vector3(side * .244f, .63f, -.342f), new Vector3(.038f, .413f, .042f), Frame, Steel);
                builder.AddBox(new Vector3(side * .244f, .63f, .091f), new Vector3(.038f, .413f, .042f), Frame, Steel);
                builder.AddBox(new Vector3(side * .19f, .53f, .34f), new Vector3(.058f, .93f, .058f), Frame, Steel);
                builder.AddBox(new Vector3(side * .187f, .55f, .373f), new Vector3(.014f, .84f, .012f), Steel, Steel);
                builder.AddBox(new Vector3(side * .188f, .36f, -.514f), new Vector3(.079f, .038f, .015f),
                    new Color32(156, 47, 43, 255), Frame);
                builder.AddBox(new Vector3(side * .235f, .764f, .11f), new Vector3(.075f, .045f, .044f),
                    new Color32(226, 211, 167, 255), Frame);
                for (int slat = 0; slat < 3; slat++)
                    builder.AddBox(new Vector3(side * .273f, .345f + slat * .018f, -.31f),
                        new Vector3(.018f, .006f, .16f), Frame, Frame);
            }
        }

        private static void AddForks(MeshBuilder builder)
        {
            builder.AddBox(new Vector3(0, .075f, .40f), new Vector3(.48f, .19f, .08f), Frame, Steel);
            for (int side = -1; side <= 1; side += 2)
            {
                builder.AddBox(new Vector3(.115f * side, .103f, .436f), new Vector3(.075f, .188f, .044f), Frame, Steel);
                builder.AddBox(new Vector3(.115f * side, TineY, .606f), new Vector3(.075f, TineThickness, .472f), Frame, Steel);
                float x = .115f * side;
                var left = new Vector3(x - .0375f, TineY + TineThickness * .5f, .842f);
                var right = new Vector3(x + .0375f, left.y, left.z);
                var leftTip = new Vector3(x - .029f, .006f, .91f);
                var rightTip = new Vector3(x + .029f, leftTip.y, leftTip.z);
                var bottom = Vector3.down * (TineThickness - .007f);
                var tipBottom = Vector3.down * .006f;
                builder.AddQuad(left, right, rightTip, leftTip, new Vector3(0, 1, .39f).normalized, Steel);
                builder.AddQuad(left + bottom, left, leftTip, leftTip + tipBottom, Vector3.left, Frame);
                builder.AddQuad(right, right + bottom, rightTip + tipBottom, rightTip, Vector3.right, Frame);
                builder.AddQuad(leftTip, rightTip, rightTip + tipBottom, leftTip + tipBottom, Vector3.forward, Steel);
            }
        }

        private static void HullBand(MeshBuilder builder, float low, float high, float lowerWidth, float lowerRear,
            float lowerFront, float upperWidth, float upperRear, float upperFront, Color32 color)
        {
            var a = new Vector3(-lowerWidth, low, lowerRear);
            var b = new Vector3(lowerWidth, low, lowerRear);
            var c = new Vector3(lowerWidth, low, lowerFront);
            var d = new Vector3(-lowerWidth, low, lowerFront);
            var e = new Vector3(-upperWidth, high, upperRear);
            var f = new Vector3(upperWidth, high, upperRear);
            var g = new Vector3(upperWidth, high, upperFront);
            var h = new Vector3(-upperWidth, high, upperFront);
            builder.AddQuad(a, b, f, e, Vector3.Cross(b - a, e - a).normalized, color);
            builder.AddQuad(b, c, g, f, Vector3.Cross(c - b, f - b).normalized, color);
            builder.AddQuad(c, d, h, g, Vector3.Cross(d - c, g - c).normalized, color);
            builder.AddQuad(d, a, e, h, Vector3.Cross(a - d, h - d).normalized, color);
            builder.AddQuad(e, f, g, h, Vector3.up, color);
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
