using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static (Color32 Wall, Color32 Roof, Color32 Trim) SchoolPalette(BuildingModel model) => model switch
        {
            BuildingModel.Preschool => (new Color32(247, 222, 159, 255), new Color32(180, 94, 66, 255), new Color32(61, 137, 139, 255)),
            BuildingModel.PrimarySchool => (new Color32(226, 210, 166, 255), new Color32(67, 112, 108, 255), new Color32(179, 101, 68, 255)),
            BuildingModel.HighSchool => (new Color32(169, 104, 88, 255), new Color32(106, 115, 118, 255), new Color32(224, 214, 186, 255)),
            _ => (new Color32(210, 204, 183, 255), new Color32(71, 92, 108, 255), new Color32(142, 98, 78, 255))
        };

        internal static void BuildSchoolCampus(MeshBuilder mesh, BuildingVisual cell, Vector3 origin, int facing,
            float width, float depth, bool detailed)
        {
            mesh.SetFrame(origin + Vector3.up * BuildingVisual.BaseHeight, facing);
            var (wall, roof, trim) = SchoolPalette(cell.Model);
            float h = cell.Height;
            bool compact = width < 5f;
            mesh.AddFlatQuad(-width * .49f, -depth * .49f, width * .49f, depth * .49f, .018f, LotGrass);
            mesh.AddFlatQuad(-width * .43f, -depth * .43f, width * .43f, depth * .43f, .029f, LotPaving);
            mesh.AddFlatQuad(-.44f, depth * .30f, .44f, depth * .5f, .033f, ConcreteLight);

            if (cell.Model == BuildingModel.Preschool)
            {
                SchoolBlock(mesh, 0, -depth * .15f, width * .69f, depth * .45f, h * .62f, 1, wall, roof, trim, detailed);
                mesh.AddGableRoof(new Vector3(0, h * .62f + .04f, -depth * .15f), width * .69f, depth * .45f,
                    h * .26f, .05f, roof, wall);
                mesh.AddFlatQuad(-width * .4f, depth * .13f, width * .4f, depth * .42f, .037f, trim);
                if (detailed)
                {
                    mesh.AddBox(new Vector3(-.76f, .21f, .88f), new Vector3(.68f, .37f, .48f), roof, wall);
                    mesh.AddGableRoof(new Vector3(-.76f, .40f, .88f), .68f, .48f, .18f, .04f, wall, roof);
                    for (int i = 0; i < 3; i++)
                        mesh.AddCylinder(new Vector3(.36f + i * .25f, .04f, .91f), .09f, .09f,
                            .12f + i * .11f, 7, wall, true, wall);
                }
            }
            else if (compact)
            {
                SchoolBlock(mesh, 0, -depth * .15f, width * .77f, depth * .49f, h * .82f,
                    cell.Model == BuildingModel.PrimarySchool ? 2 : 3, wall, roof, trim, detailed);
                SchoolCourt(mesh, 0, depth * .28f, width * .64f, depth * .25f, trim, detailed);
            }
            else if (cell.Model == BuildingModel.PrimarySchool)
            {
                SchoolBlock(mesh, 0, -depth * .26f, width * .82f, depth * .30f, h * .81f, 2, wall, roof, trim, detailed);
                SchoolBlock(mesh, -width * .29f, depth * .07f, width * .23f, depth * .29f, h * .55f, 1, wall, roof, trim, detailed);
                SchoolCourt(mesh, width * .12f, depth * .16f, width * .47f, depth * .39f, trim, detailed);
            }
            else if (cell.Model == BuildingModel.HighSchool)
            {
                SchoolBlock(mesh, -width * .19f, -depth * .24f, width * .47f, depth * .37f, h * .89f, 3, wall, roof, trim, detailed);
                SchoolBlock(mesh, width * .27f, -depth * .22f, width * .29f, depth * .41f, h * .63f, 2, wall, roof, trim, detailed);
                SchoolCourt(mesh, width * .14f, depth * .18f, width * .56f, depth * .36f,
                    new Color32(90, 135, 109, 255), detailed);
            }
            else
            {
                SchoolBlock(mesh, -width * .26f, -depth * .13f, width * .27f, depth * .53f, h * .9f, 4, wall, roof, trim, detailed);
                SchoolBlock(mesh, width * .26f, -depth * .20f, width * .29f, depth * .39f, h * .72f, 3, wall, roof, trim, detailed);
                SchoolBlock(mesh, 0, -depth * .29f, width * .19f, depth * .24f, h * .59f, 2, trim, roof, wall, detailed);
                mesh.AddCylinder(new Vector3(0, .043f, depth * .06f), .68f, .55f, .17f,
                    detailed ? 12 : 6, ConcreteLight, true, new Color32(102, 159, 176, 255));
            }

            if (detailed)
            {
                SchoolTree(mesh, -width * .37f, depth * .35f);
                SchoolTree(mesh, width * .37f, depth * .35f);
                mesh.AddBox(new Vector3(-.65f, .61f, depth * .435f), new Vector3(.08f, 1.22f, .08f), trim, trim);
                mesh.AddBox(new Vector3(-.39f, 1.14f, depth * .435f), new Vector3(.46f, .23f, .055f), trim, trim);
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        internal static void BuildSchoolWing(MeshBuilder mesh, BuildingVisual cell, Vector3 origin, int schoolFacing,
            float width, float depth, bool detailed)
        {
            mesh.SetFrame(origin + Vector3.up * BuildingVisual.BaseHeight, schoolFacing);
            var (wall, roof, trim) = SchoolPalette(cell.Model);
            float height = cell.Height * (cell.Model == BuildingModel.Preschool ? .58f : .65f);
            mesh.AddFlatQuad(-width * .49f, -depth * .49f, width * .49f, depth * .49f, .022f, LotPaving);
            SchoolBlock(mesh, 0, -depth * .09f, width * .81f, depth * .68f, height,
                cell.Model == BuildingModel.Preschool ? 1 : 2, wall, roof, trim, detailed);
            if (cell.Model == BuildingModel.Preschool)
                mesh.AddGableRoof(new Vector3(0, height + .04f, -depth * .09f), width * .81f, depth * .68f,
                    .44f, .065f, roof, wall);
            if (detailed) SchoolTree(mesh, width * .33f, depth * .35f);
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void SchoolBlock(MeshBuilder mesh, float x, float z, float w, float d, float h, int floors,
            Color32 wall, Color32 roof, Color32 trim, bool detailed)
        {
            var foot = new Vector3(x, .04f, z);
            int blocks = detailed ? Mathf.Clamp(Mathf.RoundToInt(w / 2.6f), 1, 5) : 1;
            if (detailed)
                for (int i = 0; i < blocks; i++)
                    AddWindowBlock(mesh, foot + Vector3.right * ((i + .5f) * w / blocks - w * .5f),
                        w / blocks, d, h, floors, wall, roof);
            else
                mesh.AddSimpleBox(foot + Vector3.up * h * .5f, new Vector3(w, h, d), wall, roof);

            float front = z + d * .5f;
            var entrance = new Vector3(x, Mathf.Min(.52f, h * .27f), front + .055f);
            float doorWidth = Mathf.Min(1.05f, w * .53f);
            mesh.AddBox(entrance, new Vector3(doorWidth, entrance.y * 2f, .10f), WindowGlass, WindowGlass, wallSurface: BuildingSurface.Glazing);
            mesh.AddBox(new Vector3(x, entrance.y * 2f + .08f, front + .18f),
                new Vector3(doorWidth + .2f, .11f, .48f), trim, trim);
        }

        private static void SchoolCourt(MeshBuilder mesh, float x, float z, float w, float d, Color32 color, bool detailed)
        {
            float left = x - w * .5f, right = x + w * .5f, back = z - d * .5f, front = z + d * .5f;
            mesh.AddFlatQuad(left, back, right, front, .046f, color);
            if (!detailed) return;
            const float line = .035f;
            mesh.AddFlatQuad(left, back, right, back + line, .05f, ConcreteLight);
            mesh.AddFlatQuad(left, front - line, right, front, .05f, ConcreteLight);
            mesh.AddFlatQuad(left, back, left + line, front, .05f, ConcreteLight);
            mesh.AddFlatQuad(right - line, back, right, front, .05f, ConcreteLight);
            mesh.AddFlatQuad(x - line * .5f, back, x + line * .5f, front, .05f, ConcreteLight);
        }

        private static void SchoolTree(MeshBuilder mesh, float x, float z)
        {
            mesh.AddCylinder(new Vector3(x, .035f, z), .065f, .05f, .61f, 5, DoorWood, false, DoorWood);
            mesh.AddCylinder(new Vector3(x, .42f, z), .35f, .06f, .61f, 7, FoliageGreen, true, FoliageGreen);
        }
    }
}
