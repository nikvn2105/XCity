using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 BrushedAluminium = new Color32(152, 158, 161, 255);
        private static readonly Color32 SolarDarkCell = new Color32(40, 54, 72, 255);
        private static readonly Color32 SolarLightCell = new Color32(53, 68, 84, 255);
        private static readonly Color32 ServiceMetal = new Color32(157, 158, 151, 255);
        private static readonly Color32 ServiceShade = new Color32(82, 91, 96, 255);
        private static readonly Color32 UpgradeDownlight = new Color32(205, 167, 110, 3);

        internal static void AddInPlaceUpgrades(MeshBuilder mesh, in BuildingEntity building, bool full, int first, int end)
        {
            mesh.SetFrame(Vector3.zero, 0);
            var flags = building.UpgradeFlags;
            bool commercialDock = building.Model is BuildingModel.VnWholesaleMarket or BuildingModel.VnSupermarket;
            if ((flags & BuildingUpgradeFlags.SolarRoof) != 0 &&
                TryUpgradeRoof(mesh, building, first, end, solar: true, default, out var solar))
                AddSolarUpgrade(mesh, solar, full);
            else solar = default;

            if ((flags & BuildingUpgradeFlags.ParkingOrDockBoost) != 0)
                AddCanopyUpgrade(mesh, building, first, end, commercialDock, full);

            if ((flags & BuildingUpgradeFlags.EfficiencyOrGlow) == 0) return;
            if (TryUpgradeRoof(mesh, building, first, end, solar: false, solar, out var mechanical))
                AddRooftopEquipment(mesh, mechanical, full);
            AddUpgradeLighting(mesh, building, first, end, full);
        }

        private readonly struct MountedRoof
        {
            internal readonly float X, Z, Width, Depth;
            private readonly float _height, _across, _along;

            internal MountedRoof(float x, float z, float width, float depth, float height, float across, float along)
            {
                X = x;
                Z = z;
                Width = width;
                Depth = depth;
                _height = height;
                _across = across;
                _along = along;
            }

            internal float Height(float x, float z) => _height + _across * (x - X) + _along * (z - Z);

            internal bool Intersects(float x, float z, float width, float depth) =>
                Width > 0f && Mathf.Abs(x - X) * 2f < Width + width + .25f &&
                Mathf.Abs(z - Z) * 2f < Depth + depth + .25f;
        }

        // Sample the built shell before adding any fixtures. The nominal catalogue height can be
        // below a crown or well above a pitched eave, and the distant LOD may have a simpler roof.
        private static bool TryUpgradeRoof(MeshBuilder mesh, in BuildingEntity building, int first, int end,
            bool solar, in MountedRoof reserved, out MountedRoof site)
        {
            float w = building.Width, d = building.Depth;
            float width = Mathf.Min(solar ? w * .42f : w * .26f, solar ? 7.8f : 4.6f);
            float depth = Mathf.Min(solar ? d * .24f : d * .20f, solar ? 3.5f : 2.5f);
            float minY = Mathf.Max(2.25f, building.Height * .25f);
            ReadOnlySpan<float> positions = stackalloc float[] { 0f, -.16f, .16f, -.29f, .29f };
            ReadOnlySpan<float> scales = stackalloc float[] { 1f, .70f, .46f };
            foreach (float scale in scales)
                foreach (float zOffset in positions)
                    foreach (float xOffset in positions)
                    {
                        float x = w * xOffset, z = d * (zOffset + (solar ? -.05f : .05f));
                        float hw = width * scale * .5f, hd = depth * scale * .5f;
                        if (reserved.Intersects(x, z, 2f * hw, 2f * hd)) continue;
                        if (!TrySurface(mesh, first, end, x, z, 0, out float center) || center < minY ||
                            !TrySurface(mesh, first, end, x - hw, z - hd, 0, out float backLeft) ||
                            !TrySurface(mesh, first, end, x + hw, z - hd, 0, out float backRight) ||
                            !TrySurface(mesh, first, end, x - hw, z + hd, 0, out float frontLeft) ||
                            !TrySurface(mesh, first, end, x + hw, z + hd, 0, out float frontRight)) continue;
                        float across = (frontRight + backRight - frontLeft - backLeft) / (4f * hw);
                        float along = (frontRight + frontLeft - backRight - backLeft) / (4f * hd);
                        float twist = frontRight + backLeft - frontLeft - backRight;
                        if (Mathf.Abs(twist) > .18f || across * across + along * along > (solar ? .62f : .14f) ||
                            Mathf.Abs(center - (frontRight + frontLeft + backRight + backLeft) * .25f) > .12f)
                            continue;
                        site = new MountedRoof(x, z, hw * 2f, hd * 2f, center, across, along);
                        return true;
                    }
            site = default;
            return false;
        }

        private static bool TrySurface(MeshBuilder mesh, int first, int end, float x, float z, int wallFacing, out float height)
        {
            height = float.NegativeInfinity;
            for (int i = first; i < end; i++)
            {
                mesh.GetTriangle(i, out var a, out var b, out var c);
                if (wallFacing != 0)
                {
                    // A quarter turn maps a front/rear wall onto the same XZ projection used by roofs.
                    a = new Vector3(a.x, wallFacing * a.z, -wallFacing * a.y);
                    b = new Vector3(b.x, wallFacing * b.z, -wallFacing * b.y);
                    c = new Vector3(c.x, wallFacing * c.z, -wallFacing * c.y);
                }
                var u = b - a;
                var v = c - a;
                float det = u.x * v.z - u.z * v.x;
                if (det >= -.0001f) continue;
                float dx = x - a.x, dz = z - a.z;
                float weightB = (dx * v.z - dz * v.x) / det;
                float weightC = (u.x * dz - u.z * dx) / det;
                if (weightB < -.0001f || weightC < -.0001f || weightB + weightC > 1.0001f) continue;
                height = Mathf.Max(height, a.y + u.y * weightB + v.y * weightC);
            }
            return !float.IsNegativeInfinity(height);
        }

        private static void AddSolarUpgrade(MeshBuilder mesh, in MountedRoof roof, bool full)
        {
            float hw = roof.Width * .5f, hd = roof.Depth * .5f;
            float x0 = roof.X - hw, x1 = roof.X + hw, z0 = roof.Z - hd, z1 = roof.Z + hd;
            float roofRise = (roof.Height(roof.X, z1) - roof.Height(roof.X, z0)) / roof.Depth;
            float tilt = Mathf.Abs(roofRise) >= .18f ? 0f : .27f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float x = roof.X + sx * hw * .82f;
                    float z = roof.Z + sz * hd * .76f;
                    float roofY = roof.Height(x, z);
                    float post = .14f + tilt * (z - z0);
                    mesh.AddBox(new Vector3(x, roofY + post * .5f, z), new Vector3(.09f, post, .09f),
                        CampusDoor, BrushedAluminium, wallSurface: BuildingSurface.Panel);
                    if (full)
                        mesh.AddBox(new Vector3(x, roofY + .035f, z), new Vector3(.22f, .07f, .21f),
                            ServiceShade, BrushedAluminium, wallSurface: BuildingSurface.Panel);
                }

            Vector3 a = SolarPoint(roof, x0, z0, z0, tilt, 0f);
            Vector3 b = SolarPoint(roof, x1, z0, z0, tilt, 0f);
            Vector3 c = SolarPoint(roof, x1, z1, z0, tilt, 0f);
            Vector3 d = SolarPoint(roof, x0, z1, z0, tilt, 0f);
            Vector3 thickness = new Vector3(0, .055f, 0);
            mesh.AddQuad(a, b, c, d, Vector3.up, BrushedAluminium, BuildingSurface.Panel);
            mesh.AddQuad(a - thickness, b - thickness, b, a, Vector3.back, CampusDoor, BuildingSurface.Panel);
            mesh.AddQuad(b - thickness, c - thickness, c, b, Vector3.right, CampusDoor, BuildingSurface.Panel);
            mesh.AddQuad(c - thickness, d - thickness, d, c, Vector3.forward, CampusDoor, BuildingSurface.Panel);
            mesh.AddQuad(d - thickness, a - thickness, a, d, Vector3.left, CampusDoor, BuildingSurface.Panel);

            int cols = full ? Mathf.Clamp(Mathf.RoundToInt(roof.Width / .95f), 1, 7) : 1;
            int rows = full && roof.Depth > 2f ? 2 : 1;
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < cols; col++)
                {
                    const float edge = .034f;
                    float left = x0 + col * roof.Width / cols + edge, right = x0 + (col + 1) * roof.Width / cols - edge;
                    float back = z0 + row * roof.Depth / rows + edge, front = z0 + (row + 1) * roof.Depth / rows - edge;
                    mesh.AddQuad(SolarPoint(roof, left, back, z0, tilt, .004f), SolarPoint(roof, right, back, z0, tilt, .004f),
                        SolarPoint(roof, right, front, z0, tilt, .004f), SolarPoint(roof, left, front, z0, tilt, .004f),
                        Vector3.up, ((row + col) & 3) == 1 ? SolarLightCell : SolarDarkCell, BuildingSurface.Glazing);
                }
        }

        private static Vector3 SolarPoint(in MountedRoof roof, float x, float z, float lowEdge, float tilt, float offset) =>
            new Vector3(x, roof.Height(x, z) + .16f + tilt * (z - lowEdge) + offset, z);

        private static void AddRooftopEquipment(MeshBuilder mesh, in MountedRoof roof, bool full)
        {
            float width = roof.Width * .83f, depth = roof.Depth * .79f;
            float x = roof.X, z = roof.Z;
            float low = roof.Height(x, z);
            float pitchRise = Mathf.Max(
                Mathf.Abs(roof.Height(x + width * .5f, z) - low),
                Mathf.Abs(roof.Height(x, z + depth * .5f) - low));
            float baseY = low + pitchRise * 2f + .08f;
            float height = Mathf.Min(depth * .7f, .72f);
            for (int side = -1; side <= 1; side += 2)
            {
                float xp = x + width * side * .4f;
                float y = Mathf.Min(roof.Height(xp, z - depth * .5f), roof.Height(xp, z + depth * .5f));
                mesh.AddBox(new Vector3(xp, (y + baseY) * .5f, z), new Vector3(.10f, baseY - y, depth),
                    CampusDoor, ServiceShade, wallSurface: BuildingSurface.Panel);
            }
            mesh.AddBox(new Vector3(x, baseY + height * .5f, z), new Vector3(width, height, depth),
                ServiceMetal, BrushedAluminium, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Panel);
            if (!full) return;
            int fans = width >= 1.6f ? 2 : 1;
            float r = Mathf.Min(width / (fans * 3f), depth * .33f);
            for (int i = 0; i < fans; i++)
            {
                float cx = x + (i - (fans - 1) * .5f) * width / fans;
                var grate = new Vector3(cx, baseY + height, z);
                mesh.AddCylinder(grate, r + .035f, r + .025f, .055f, 10, ServiceShade, true, CampusDoor);
                for (int j = -1; j <= 1; j++)
                    mesh.AddFlatQuad(cx - r * .76f, z + j * r * .46f - .018f, cx + r * .76f,
                        z + j * r * .46f + .018f, grate.y + .060f, BrushedAluminium);
            }
            float ventZ = z + depth * .5f + .003f;
            for (int j = 1; j <= 4; j++)
            {
                float y = baseY + height * j / 5f;
                mesh.AddQuad(new Vector3(x - width * .41f, y, ventZ), new Vector3(x + width * .41f, y, ventZ),
                    new Vector3(x + width * .41f, y + .018f, ventZ), new Vector3(x - width * .41f, y + .018f, ventZ),
                    Vector3.forward, ServiceShade, BuildingSurface.Panel);
            }
        }

        private static bool TryUpgradeWall(MeshBuilder mesh, in BuildingEntity b, int first, int end, int facing,
            float y, float maxWidth, out float x, out float z, out float width)
        {
            ReadOnlySpan<float> positions = stackalloc float[] { 0f, -.18f, .18f, -.3f, .3f };
            width = Mathf.Min(maxWidth, b.Width * .62f);
            for (int pass = 0; pass < 3; pass++, width *= .63f)
                foreach (float offset in positions)
                {
                    x = offset * b.Width;
                    float probe = width * .47f;
                    if (TrySurface(mesh, first, end, x, -y * facing, facing, out z) &&
                        z < b.Depth * .5f - .17f &&
                        TrySurface(mesh, first, end, x - probe, -y * facing, facing, out float left) &&
                        TrySurface(mesh, first, end, x + probe, -y * facing, facing, out float right) &&
                        Mathf.Abs(z - left) < .24f && Mathf.Abs(z - right) < .24f)
                        return true;
                }
            x = z = width = 0f;
            return false;
        }

        private static void AddCanopyUpgrade(MeshBuilder mesh, in BuildingEntity b, int first, int end, bool dock, bool full)
        {
            int facing = dock ? -1 : 1;
            float y = dock ? 4.7f : 3.1f;
            if (!TryUpgradeWall(mesh, b, first, end, facing, y, dock ? 9f : 5.8f,
                out float x, out float wall, out float width)) return;
            float depth = Mathf.Min(dock ? 3.5f : 2.4f, b.Depth * .5f - wall - .12f);
            if (depth < .32f) return;
            float inner = wall * facing, edge = (wall + depth) * facing;
            float center = (inner + edge) * .5f;
            mesh.AddBox(new Vector3(x, y, center), new Vector3(width, .17f, depth + .04f),
                CampusDoor, ServiceShade, bottom: true, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(x, y - .085f, edge), new Vector3(width, .24f, .14f),
                BrushedAluminium, CampusDoor, wallSurface: BuildingSurface.Panel);
            if (!full) return;

            for (int side = -1; side <= 1; side += 2)
            {
                float px = x + side * width * .36f;
                // Cantilever knees leave the existing driveway and parking manoeuvres unobstructed.
                var a = new Vector3(px - .048f, y - .60f, inner);
                var c = new Vector3(px + .048f, y - .10f, edge - .12f * facing);
                mesh.AddQuad(a, a + Vector3.right * .096f, c, c - Vector3.right * .096f,
                    Vector3.down, CampusDoor, BuildingSurface.Panel);
                float mid = (inner + edge) * .5f;
                mesh.AddQuad(new Vector3(px - .275f, y - .091f, mid - .06f), new Vector3(px + .275f, y - .091f, mid - .06f),
                    new Vector3(px + .275f, y - .091f, mid + .06f), new Vector3(px - .275f, y - .091f, mid + .06f),
                    Vector3.down, UpgradeDownlight);
            }
            if (dock)
                mesh.AddBox(new Vector3(x, y + .18f, edge), new Vector3(width * .48f, .20f, .12f),
                    CampusDoor, BrushedAluminium, wallSurface: BuildingSurface.Panel);
        }

        private static void AddUpgradeLighting(MeshBuilder mesh, in BuildingEntity b, int first, int end, bool full)
        {
            const float height = 2.48f;
            if (!TryUpgradeWall(mesh, b, first, end, 1, height, 4.2f, out float x, out float z, out float w))
                return;
            mesh.AddBox(new Vector3(x, height, z + .065f), new Vector3(w, .17f, .17f), CampusDoor, CampusDoor,
                wallSurface: BuildingSurface.Panel);
            int lamps = full ? Mathf.Clamp(Mathf.RoundToInt(w), 1, 5) : 1;
            for (int i = 0; i < lamps; i++)
            {
                float cx = x + ((i + .5f) / lamps - .5f) * w;
                mesh.AddBox(new Vector3(cx, height - .05f, z + .151f), new Vector3(w * .58f / lamps, .046f, .025f),
                    UpgradeDownlight, ServiceShade, bottom: true, wallSurface: BuildingSurface.Panel);
            }
        }
    }
}
