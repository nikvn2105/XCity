using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 CampusPaving = new Color32(142, 147, 145, 255);
        private static readonly Color32 CampusPaint = new Color32(237, 231, 203, 255);
        private static readonly Color32 CampusGateRed = new Color32(187, 64, 48, 255);
        private static readonly Color32 CampusDoor = new Color32(65, 79, 87, 255);

        internal static void CampusYard(MeshBuilder mesh, in BuildingEntity building, CampusDefinition campus, bool full)
        {
            float w = campus.WidthM, d = campus.DepthM, front = d * .5f;
            mesh.SetFrame(new Vector3(0,0,(building.Depth-campus.DepthM)*.5f), 0);
            mesh.AddFlatQuad(-w / 2, -front, w / 2, front, .12f, CampusPaving);
            if (!full) return;
            Gate(mesh, (int)campus.Entrance * w * .325f, front);
            if (campus.Exit.HasValue)
            {
                Gate(mesh, (int)campus.Exit.Value * w * .325f, front);
                mesh.AddFlatQuad(-2, front - 1.8f, 2, front - 1.5f, .16f, CampusPaint);
                mesh.AddTriangle(new Vector3(2,.16f,front-2.4f), new Vector3(2,.16f,front-.9f),
                    new Vector3(3,.16f,front-1.65f), Vector3.up, CampusPaint);
            }
            int spots = campus.ParkingSpots + (building.RoofUpgraded && building.Model == BuildingModel.PolicePost ? 1 : 0);
            float spacing = Mathf.Min(2.5f, (w - 2) / spots);
            for (int i = 0; i <= spots; i++)
            {
                float x = (i - spots * .5f) * spacing;
                mesh.AddFlatQuad(x, front - 4, x + .09f, front - 2, .15f, CampusPaint);
            }
            if (!building.RoofUpgraded || campus.RoofUpgrade != CampusRoof.ExtraVehicle) return;
            if (building.Model == BuildingModel.Clinic)
            {
                mesh.AddBox(new Vector3(-2,2.8f,front-3), new Vector3(3,.18f,3), CampusDoor, CampusPaint);
                mesh.AddBox(new Vector3(-3.3f,1.4f,front-2), new Vector3(.15f,2.8f,.15f), CampusDoor, CampusDoor);
            }
            if (building.Model == BuildingModel.FireStationSmall)
                mesh.AddBox(new Vector3(2,1.4f,front-4), new Vector3(2.8f,2.8f,.3f), CampusDoor, CampusDoor);
        }

        private static void Gate(MeshBuilder mesh, float x, float z)
        {
            mesh.AddBox(new Vector3(x-1.5f,.65f,z-.3f), new Vector3(.4f,1.3f,.4f), CampusDoor, CampusPaint);
            mesh.AddBox(new Vector3(x,1.1f,z-.3f), new Vector3(3,.17f,.18f), CampusGateRed, CampusPaint);
        }

        internal static void CampusAnnex(MeshBuilder mesh, in BuildingEntity b, bool full)
        {
            float w = b.Width, d = b.Depth;
            mesh.SetFrame(Vector3.zero, 0);
            mesh.AddFlatQuad(-w/2,-d/2,w/2,d/2,.12f,CampusPaving);
            if (b.ExtensionKind == BuildingExtensionKind.ContainerYard)
            {
                for (int i = -1; i <= 1; i++)
                    mesh.AddBox(new Vector3(i*w*.26f,1.2f,-1), new Vector3(w*.22f,2.4f,d*.62f),
                        i == 0 ? CampusGateRed : CampusDoor, CampusPaving);
            }
            else if (b.ExtensionKind is BuildingExtensionKind.Silo or BuildingExtensionKind.PumpModule)
                mesh.AddCylinder(new Vector3(0,.12f,0),w*.34f,w*.34f,
                    b.ExtensionKind == BuildingExtensionKind.Silo ? 7 : 3, full ? 12 : 6, CampusPaving, true, CampusDoor);
            else
            {
                bool hall = b.ExtensionKind == BuildingExtensionKind.ProcessingHall;
                float height = hall ? 5 : 3.6f;
                mesh.AddBox(new Vector3(0,height/2,-d*.12f),new Vector3(w*.92f,height,d*.68f),CampusPaving,CampusDoor);
                if (full)
                {
                    int bays = b.ExtensionKind == BuildingExtensionKind.BusShed ? 3 : 2;
                    for (int i = 0; i < bays; i++)
                        mesh.AddBox(new Vector3(((i+.5f)/bays-.5f)*w,1.45f,d*.23f),
                            new Vector3(w*.7f/bays,2.9f,.1f),CampusDoor,CampusDoor);
                }
            }
            if (full && b.SlotName != "S") Gate(mesh,0,d*.5f);
        }
    }
}
