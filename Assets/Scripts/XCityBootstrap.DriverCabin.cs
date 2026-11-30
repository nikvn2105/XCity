using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Transform _driverCabin;
        private Mesh _driverCabinMesh;

        private void SetDriverCabinVisible(bool visible)
        {
            if (_driverCabin == null && visible)
            {
                _driverCabinMesh = BuildBusDriverCabin();
                var cabin = new GameObject("BusDriverCabin");
                _driverCabin = cabin.transform;
                _driverCabin.SetParent(transform, false);
                cabin.AddComponent<MeshFilter>().sharedMesh = _driverCabinMesh;
                var renderer = cabin.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _vertexColorMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            if (_driverCabin != null) _driverCabin.gameObject.SetActive(visible);
        }

        private static Mesh BuildBusDriverCabin()
        {
            // The driver's eye is the local origin. Window openings share the main camera's world view.
            var mesh = new MeshBuilder();
            mesh.SetFrame(Vector3.zero, 0);
            var frame = new Color32(43, 51, 59, 255);
            var rubber = new Color32(24, 29, 33, 255);
            var dash = new Color32(66, 78, 86, 255);
            var panel = new Color32(33, 40, 46, 255);
            var headliner = new Color32(128, 130, 123, 255);
            var door = new Color32(49, 74, 77, 255);
            var floor = new Color32(72, 78, 77, 255);
            var steel = new Color32(150, 162, 164, 255);
            var amber = new Color32(222, 171, 71, 10);
            var mint = new Color32(127, 218, 186, 10);
            const float left = -.32f, right = .75f, front = .68f, sill = -.25f, roof = .31f;
            const float center = (left + right) * .5f, width = right - left;

            // Windshield surround and the near portions of the side windows and door.
            Box(left, .025f, front, .055f, .61f, .066f, frame);
            Box(right, .025f, front, .063f, .61f, .066f, frame);
            Box(.43f, .036f, front, .028f, .55f, .026f, rubber);
            Box(center, roof, front, width + .065f, .05f, .068f, frame);
            Box(center, sill, front, width + .065f, .05f, .075f, frame);
            Box(center, roof + .035f, -.14f, width + .07f, .057f, 1.69f, headliner);
            Side(left, dash);
            Side(right, door);
            Box(right, .009f, .12f, .041f, .56f, .034f, frame);
            Box(right - .032f, -.035f, .30f, .022f, .43f, .023f, amber);
            Box(right - .032f, -.126f, .34f, .028f, .026f, .095f, steel);
            Box(center, -.54f, -.14f, width + .045f, .07f, 1.69f, floor);
            Box(center, -.421f, front, width + .045f, .31f, .068f, panel);

            // Molded dashboard, center console and instrument cluster.
            Box(center, -.353f, .51f, width - .012f, .24f, .34f, panel);
            Box(center, -.267f, .51f, width - .01f, .07f, .345f, dash);
            Box(.018f, -.218f, .50f, .355f, .077f, .17f, panel);
            Box(.008f, -.224f, .412f, .278f, .052f, .014f, rubber);
            Box(.008f, -.223f, .402f, .117f, .033f, .009f, new Color32(32, 106, 103, 10));
            Box(-.012f, -.223f, .396f, .057f, .005f, .004f, mint);
            Box(.038f, -.219f, .396f, .012f, .015f, .004f, mint);
            for (int i = 0; i < 4; i++)
            {
                Box(-.111f + i * .012f, -.223f, .400f, .005f, .020f - i * .003f, .007f, mint);
                Box(.077f + i * .013f, -.23f, .400f, .006f, .007f, .007f, amber);
            }
            Box(.331f, -.261f, .403f, .175f, .057f, .08f, panel);
            for (int i = 0; i < 5; i++)
                Box(.274f + .029f * i, -.251f, .36f, .018f, .013f, .009f, i == 0 ? amber : steel);
            Box(-.226f, -.264f, .385f, .113f, .064f, .203f, panel);
            Box(-.236f, -.22f, .345f, .027f, .022f, .039f, amber);
            BuildSteeringWheel();

            // Metallic mirror faces suggest glass without a second scene render.
            Mirror(-.45f, .063f, .77f, .094f, .172f);
            Mirror(.86f, .075f, .81f, .133f, .16f);
            Mirror(.24f, .198f, .60f, .203f, .063f);

            var result = new Mesh { name = "BusDriverCabin" };
            mesh.ApplyTo(result);
            return result;

            void Box(float x, float y, float z, float w, float h, float d, Color32 color) =>
                mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color, bottom: true);

            void Side(float x, Color32 lower)
            {
                Box(x, -.405f, -.14f, .043f, .31f, 1.65f, lower);
                Box(x, sill, -.14f, .059f, .042f, 1.65f, frame);
                Box(x, roof, -.14f, .058f, .059f, 1.65f, frame);
                Box(x, .035f, -.64f, .052f, .55f, .047f, frame);
            }

            void Mirror(float x, float y, float z, float w, float h)
            {
                Box(x, y, z, w, h, .023f, rubber);
                var upper = new Color32(113, 143, 158, 10);
                var lower = new Color32(72, 91, 103, 10);
                float dx = w * .43f, dy = h * .41f;
                mesh.AddQuadColors(new Vector3(x - dx, y - dy, z - .013f), new Vector3(x + dx, y - dy, z - .013f),
                    new Vector3(x + dx, y + dy, z - .013f), new Vector3(x - dx, y + dy, z - .013f),
                    lower, lower, upper, upper, Vector3.back);
            }

            void BuildSteeringWheel()
            {
                var hub = new Vector3(0f, -.263f, .305f);
                var axis = new Vector3(0f, .49f, -.87f).normalized;
                for (int i = 0; i < 24; i++)
                {
                    float from = i * Mathf.PI / 12f, to = (i + 1) * Mathf.PI / 12f;
                    Ring(.142f, .117f, 0f, axis, from, to, rubber);
                    Ring(.142f, .117f, -.016f, -axis, from, to, frame);
                    mesh.AddQuad(Point(.142f, from, 0f), Point(.142f, to, 0f), Point(.142f, to, -.016f),
                        Point(.142f, from, -.016f), Point(1f, (from + to) * .5f, 0f) - hub, frame);
                    mesh.AddQuad(Point(.117f, from, 0f), Point(.117f, from, -.016f), Point(.117f, to, -.016f),
                        Point(.117f, to, 0f), hub - Point(1f, (from + to) * .5f, 0f), rubber);
                }
                Box(0f, -.263f, .304f, .078f, .043f, .034f, rubber);
                Box(0f, -.267f, .323f, .235f, .021f, .021f, frame);
                Box(0f, -.305f, .307f, .022f, .09f, .021f, frame);
                Box(0f, -.259f, .284f, .026f, .006f, .005f, steel);

                void Ring(float outer, float inner, float offset, Vector3 normal, float a, float b, Color32 color) =>
                    mesh.AddQuad(Point(outer, a, offset), Point(outer, b, offset), Point(inner, b, offset),
                        Point(inner, a, offset), normal, color);

                Vector3 Point(float radius, float angle, float offset)
                {
                    float up = Mathf.Sin(angle) * radius;
                    return hub + new Vector3(Mathf.Cos(angle) * radius, .87f * up, .49f * up) + axis * offset;
                }
            }
        }
    }
}
