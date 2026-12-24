using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 LandmarkGranite = new Color32(194, 190, 182, 255);
        private static readonly Color32 LandmarkGraniteDark = new Color32(128, 126, 122, 255);
        private static readonly Color32 LandmarkMarble = new Color32(236, 231, 218, 255);
        private static readonly Color32 LandmarkCream = new Color32(226, 214, 190, 255);
        private static readonly Color32 LandmarkShellWhite = new Color32(242, 239, 232, 255);
        private static readonly Color32 LandmarkBronze = new Color32(146, 110, 72, 255);
        private static readonly Color32 LandmarkGold = new Color32(214, 174, 88, 255);
        private static readonly Color32 LandmarkDomeTeal = new Color32(72, 134, 132, 255);
        private static readonly Color32 LandmarkRoofSlate = new Color32(58, 68, 80, 255);
        private static readonly Color32 LandmarkSteel = new Color32(152, 166, 180, 255);
        private static readonly Color32 LandmarkGlass = new Color32(54, 88, 118, 255);
        private static readonly Color32 LandmarkWater = new Color32(56, 146, 168, 255);
        private static readonly Color32 LandmarkLawn = new Color32(74, 122, 68, 255);

        // Alpha = 0 marks night-emissive surfaces in XCityVertexColor.shader.
        private static readonly Color32 LandmarkWarmGlow = new Color32(255, 206, 118, 0);
        private static readonly Color32 LandmarkGoldGlow = new Color32(255, 182, 76, 0);
        private static readonly Color32 LandmarkCyanGlow = new Color32(116, 224, 255, 0);
        private static readonly Color32 LandmarkWaterGlow = new Color32(92, 212, 228, 0);
        private static readonly Color32 LandmarkBeaconRed = new Color32(255, 72, 58, 0);

        internal static void BuildUniqueLandmark(MeshBuilder b, BuildingModel model, float width, float depth, float height, bool full)
        {
            switch (model)
            {
                case BuildingModel.ObservationTower:
                    BuildObservationTower(b, width, depth, height, full);
                    break;
                case BuildingModel.CityMuseum:
                    BuildCityMuseum(b, width, depth, height, full);
                    break;
                case BuildingModel.GrandOperaHouse:
                    BuildGrandOperaHouse(b, width, depth, height, full);
                    break;
                case BuildingModel.HeritageSquare:
                    BuildHeritageSquare(b, width, depth, height, full);
                    break;
            }
        }

        internal static void BuildMetricCulturalVenue(MeshBuilder b, BuildingModel model, float width, float depth, bool full)
        {
            b.SetFrame(Vector3.zero, 0);
            float hx = width * .5f, hz = depth * .5f;
            const float courtY = .055f;
            b.AddFlatQuad(-hx, -hz, hx, hz, .035f, LandmarkLawn);
            b.AddFlatQuad(-hx + 1.5f, 3f, hx - 1.5f, hz, courtY, LandmarkGranite);

            if (model == BuildingModel.CityTheatre)
            {
                var brick = new Color32(148, 83, 66, 255);
                // The tall, opaque auditorium sits behind a low glazed lobby and street marquee.
                b.AddBox(new Vector3(0, 5.4f, -4f), new Vector3(24f, 10.7f, 13f), brick, LandmarkRoofSlate,
                    wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
                b.AddBox(new Vector3(0, 10.95f, -4f), new Vector3(24.6f, .4f, 13.6f), brick, LandmarkRoofSlate,
                    topSurface: BuildingSurface.Roof);
                b.AddBox(new Vector3(0, 2.7f, 3.7f), new Vector3(20f, 5.3f, 5.4f), LandmarkGlass, LandmarkRoofSlate,
                    wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);
                b.AddBox(new Vector3(0, 3.75f, 6.8f), new Vector3(12f, .65f, 3.4f), LandmarkBronze, LandmarkRoofSlate, bottom: true);
                b.AddBox(new Vector3(0, 3.61f, 8.52f), new Vector3(10.8f, .15f, .10f), LandmarkWarmGlow, LandmarkWarmGlow);
                if (full)
                    for (int bay = -4; bay <= 4; bay++)
                        b.AddBox(new Vector3(bay * 2f, 2.65f, 6.41f), new Vector3(.13f, 5.2f, .13f), LandmarkSteel, LandmarkSteel);
            }
            else
            {
                // An offset entrance block and a lower, windowless exhibition wing share a forecourt.
                b.AddBox(new Vector3(-3.7f, 4.7f, -3.5f), new Vector3(15f, 9.3f, 14f), LandmarkCream, LandmarkRoofSlate,
                    wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
                b.AddBox(new Vector3(-3.7f, 9.45f, -3.5f), new Vector3(15.6f, .2f, 14.6f), LandmarkMarble, LandmarkRoofSlate,
                    topSurface: BuildingSurface.Roof);
                b.AddBox(new Vector3(7.825f, 3.35f, -5.4f), new Vector3(8.05f, 6.6f, 9.8f), LandmarkGraniteDark, LandmarkRoofSlate,
                    wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
                b.AddBox(new Vector3(7.925f, 6.77f, -5.4f), new Vector3(8.45f, .3f, 10.4f), LandmarkBronze, LandmarkRoofSlate);
                b.AddBox(new Vector3(0, 2.1f, 3.54f), new Vector3(4.2f, 4.05f, .15f), LandmarkGlass, LandmarkGlass,
                    wallSurface: BuildingSurface.Glazing);
                b.AddBox(new Vector3(0, 4.27f, 4.3f), new Vector3(5.5f, .4f, 2.6f), LandmarkBronze, LandmarkBronze, bottom: true);
                if (full)
                    for (int bay = 0; bay < 3; bay++)
                        b.AddBox(new Vector3(-9.2f + bay * 2.3f, 5.9f, 3.54f), new Vector3(.75f, 2.4f, .15f),
                            LandmarkGlass, LandmarkGlass, wallSurface: BuildingSurface.Glazing);
            }

            bool theatre = model == BuildingModel.CityTheatre;
            AddVenueServiceDetails(b, theatre, hz, full);
            for (int side = -1; side <= 1; side += 2)
            {
                AddVenueExit(b, theatre, side, full);
                float x = side * (hx - 4f);
                b.AddFlatQuad(x - 1.4f, hz - 4f, x + 1.4f, hz - 1.4f, courtY + .01f, LandmarkLawn);
                AddMetricParkTree(b, x, hz - 2.7f, 1.1f, (uint)(1681 + side), full);
                if (full)
                {
                    AddParkBench(b, new Vector3(x, courtY, hz - 4.8f), 0, LandmarkGraniteDark);
                    AddLandmarkLamp(b, side * 5f, hz - 1.5f, 3.2f);
                }
            }
        }

        private static void AddVenueServiceDetails(MeshBuilder b, bool theatre, float hz, bool full)
        {
            const float courtY = .055f;
            var trim = theatre ? LandmarkBronze : LandmarkMarble;
            float top = theatre ? 11.15f : 9.55f;
            // Screen the stage plant, or admit indirect light through raised clerestories.
            for (int i = -1; i <= 1; i++)
            {
                float xRoof = theatre ? i * 5f : -3.7f + i * 4f;
                float h = theatre ? .85f : .45f;
                b.AddBox(new Vector3(xRoof, top + h * .5f, -4f), new Vector3(2.3f, h, 7f),
                    theatre ? LandmarkSteel : LandmarkGlass, theatre ? LandmarkGraniteDark : LandmarkMarble);
                if (full)
                    b.AddBox(new Vector3(xRoof, top + h * .72f, -4f), new Vector3(2.55f, .12f, 7.25f), trim, trim);
            }

            float loading = theatre ? 0 : 7.8f;
            float rear = theatre ? -10.5f : -10.3f;
            b.AddFlatQuad(loading - 2.6f, -hz, loading + 2.6f, rear, courtY, LandmarkGraniteDark);
            b.AddBox(new Vector3(loading, 1.9f, rear), new Vector3(4.2f, 3.7f, .18f), LandmarkRoofSlate, trim);
            b.AddBox(new Vector3(loading, 3.85f, rear - .4f), new Vector3(4.9f, .24f, 1.1f), trim, LandmarkRoofSlate, bottom: true);
            if (full)
            {
                for (int i = 1; i < 6; i++)
                    b.AddBox(new Vector3(loading, i * .62f, rear - .09f), new Vector3(4f, .06f, .06f), LandmarkSteel, LandmarkSteel);
                int bays = theatre ? 8 : 5;
                for (int i = 0; i <= bays; i++)
                {
                    float pier = (theatre ? -11.7f : -10.9f) + i * (theatre ? 2.925f : 2.88f);
                    if (theatre && i == 4) continue;
                    b.AddBox(new Vector3(pier, top * .5f, -10.5f), new Vector3(.45f, top - .12f, .46f), trim, trim);
                }
                b.AddBox(new Vector3(loading, 3.71f, rear - .46f), new Vector3(3f, .09f, .13f), LandmarkWarmGlow, trim);
                b.AddBox(new Vector3(0, 1.46f, theatre ? 6.44f : 3.61f), new Vector3(3.6f, 2.8f, .14f),
                    LandmarkRoofSlate, LandmarkBronze);
                b.AddBox(new Vector3(0, 1.49f, theatre ? 6.53f : 3.69f), new Vector3(.1f, 2.86f, .08f), trim, trim);
            }
        }

        private static void AddVenueExit(MeshBuilder b, bool theatre, int side, bool full)
        {
            const float courtY = .055f;
            var trim = theatre ? LandmarkBronze : LandmarkMarble;
            bool wing = !theatre && side > 0;
            float wall = side * (theatre ? 12f : wing ? 11.85f : 11.2f);
            float height = wing ? 6.6f : theatre ? 10.75f : 9.35f;
            float end = theatre ? 2.5f : wing ? -.5f : 3.5f;
            float start = wing ? -10.3f : -10.5f;
            float run = end - start;
            float exit = end - 2f;
            b.AddFlatQuad(Mathf.Min(wall, wall + side * 1.9f), exit - 1f, Mathf.Max(wall, wall + side * 1.9f),
                3f, courtY, LandmarkGranite);
            b.AddBox(new Vector3(wall, 1.3f, exit), new Vector3(.2f, 2.5f, 1.8f), LandmarkRoofSlate, trim);
            if (full)
            {
                int count = wing ? 3 : 4;
                for (int i = 0; i <= count; i++)
                {
                    float z = start + .24f + (run - .48f) * i / count;
                    b.AddBox(new Vector3(wall, height * .5f, z), new Vector3(.44f, height - .08f, .46f), trim, trim);
                }
                b.AddBox(new Vector3(wall, height - .76f, end - run * .5f), new Vector3(.28f, .24f, run - .2f), trim, trim);
                b.AddBox(new Vector3(wall, .39f, start + (run - 3f) * .5f), new Vector3(.32f, .68f, run - 3.12f),
                    LandmarkGraniteDark, LandmarkGranite);
                b.AddBox(new Vector3(wall + side * .45f, 2.74f, exit), new Vector3(1.15f, .2f, 2.34f),
                    LandmarkBronze, LandmarkRoofSlate, bottom: true);
                b.AddBox(new Vector3(wall + side * .12f, 2.6f, exit), new Vector3(.12f, .12f, 1.3f),
                    LandmarkWarmGlow, trim);
                for (int i = 0; i < count - 1; i++)
                {
                    float z = start + .24f + (run - .48f) * (i + .5f) / count;
                    b.AddBox(new Vector3(wall, height - 2.3f, z), new Vector3(.1f, 1.45f, 1.5f),
                        LandmarkRoofSlate, trim);
                    for (int slat = -1; slat <= 1; slat++)
                        b.AddBox(new Vector3(wall + side * .07f, height - 2.3f + slat * .39f, z),
                            new Vector3(.16f, .12f, 1.56f), trim, trim);
                }
            }
        }

        private static void AddLandmarkLamp(MeshBuilder b, float x, float z, float height = 3.8f)
        {
            b.AddCylinder(new Vector3(x, 0.08f, z), 0.14f, 0.09f, height, 6, LandmarkGraniteDark, false, LandmarkGraniteDark);
            b.AddBox(new Vector3(x, height + 0.18f, z), new Vector3(0.42f, 0.36f, 0.42f), LandmarkWarmGlow, LandmarkWarmGlow);
        }

        private static void BuildObservationTower(MeshBuilder b, float width, float depth, float height, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;
            float totalH = Mathf.Max(96f, height);

            // Broad landscaped granite plaza & stepped podium
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, LandmarkGranite);
            b.AddFlatQuad(-hx + 2.2f, -hz + 2.2f, hx - 2.2f, hz - 2.2f, grade + 0.03f, LandmarkGraniteDark);
            b.AddBox(new Vector3(0f, 0.9f, 0f), new Vector3(width * 0.72f, 1.65f, depth * 0.72f),
                LandmarkMarble, LandmarkGranite, wallSurface: BuildingSurface.Masonry);
            b.AddBox(new Vector3(0f, 3.6f, 0f), new Vector3(width * 0.54f, 3.8f, depth * 0.54f),
                LandmarkGlass, LandmarkSteel, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);

            // Ceremonial entrance canopy (+Z frontage) with warm backlit lobby ribbon
            b.AddBox(new Vector3(0f, 4.9f, hz * 0.62f), new Vector3(12.5f, 0.45f, 6.2f),
                LandmarkSteel, LandmarkGraniteDark, topSurface: BuildingSurface.Roof);
            b.AddBox(new Vector3(0f, 4.55f, hz * 0.62f), new Vector3(11.6f, 0.18f, 5.4f),
                LandmarkWarmGlow, LandmarkWarmGlow);
            for (int side = -1; side <= 1; side += 2)
                b.AddCylinder(new Vector3(side * 5.2f, 0.9f, hz * 0.74f), 0.28f, 0.24f, 3.8f, 8, LandmarkSteel, false, LandmarkSteel);

            // Stepped tapered tower shaft with illuminated vertical LED ribs
            float shaftBottom = 5.5f;
            float deckBase = totalH * 0.66f;
            float shaftSpan = deckBase - shaftBottom;
            b.AddCylinder(new Vector3(0f, shaftBottom, 0f), 7.4f, 4.4f, shaftSpan * 0.52f, 8, LandmarkMarble, false, LandmarkMarble);
            b.AddCylinder(new Vector3(0f, shaftBottom + shaftSpan * 0.52f, 0f), 4.4f, 3.4f, shaftSpan * 0.48f, 8, LandmarkSteel, false, LandmarkSteel);

            // 4 vertical architectural light fins climbing the shaft
            for (int dir = 0; dir < 4; dir++)
            {
                float angle = dir * Mathf.PI * 0.5f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                float rMid = 4.9f;
                b.AddBox(
                    new Vector3(cos * rMid, shaftBottom + shaftSpan * 0.5f, sin * rMid),
                    new Vector3(dir % 2 == 0 ? 0.55f : 0.95f, shaftSpan * 0.94f, dir % 2 == 0 ? 0.95f : 0.55f),
                    LandmarkCyanGlow, LandmarkCyanGlow);
            }

            // Cantilevered multi-tier panoramic Observation Sky-Deck
            b.AddCylinder(new Vector3(0f, deckBase - 2.6f, 0f), 3.6f, 9.6f, 2.8f, 12, LandmarkSteel, true, LandmarkGraniteDark);
            b.AddCylinder(new Vector3(0f, deckBase + 0.1f, 0f), 9.8f, 9.8f, 0.65f, 12, LandmarkGoldGlow, true, LandmarkGoldGlow);
            b.AddCylinder(new Vector3(0f, deckBase + 0.75f, 0f), 9.4f, 9.8f, 5.4f, 12, LandmarkGlass, true, LandmarkRoofSlate);
            b.AddCylinder(new Vector3(0f, deckBase + 6.15f, 0f), 10.1f, 9.6f, 0.75f, 12, LandmarkCyanGlow, true, LandmarkCyanGlow);
            // Upper sky-lounge pod
            b.AddCylinder(new Vector3(0f, deckBase + 6.9f, 0f), 7.2f, 6.2f, 4.2f, 12, LandmarkGlass, true, LandmarkSteel);
            b.AddCylinder(new Vector3(0f, deckBase + 11.1f, 0f), 6.5f, 2.2f, 3.2f, 12, LandmarkMarble, true, LandmarkSteel);

            // Crown mast & spire reaching full landmark height with aviation beacon
            float spireBase = deckBase + 14.3f;
            float spireH = Mathf.Max(14f, totalH - spireBase - 1.2f);
            b.AddCylinder(new Vector3(0f, spireBase, 0f), 1.45f, 0.22f, spireH, 8, LandmarkSteel, true, LandmarkSteel);
            b.AddCylinder(new Vector3(0f, spireBase + spireH * 0.45f, 0f), 0.95f, 0.95f, 0.8f, 8, LandmarkWarmGlow, true, LandmarkWarmGlow);
            b.AddBox(new Vector3(0f, spireBase + spireH + 0.55f, 0f), new Vector3(0.9f, 1.1f, 0.9f), LandmarkBeaconRed, LandmarkBeaconRed);

            if (!full) return;

            // Corner gardens, trees & warm plaza lamp posts
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float px = sx * (hx - 4.2f);
                    float pz = sz * (hz - 4.2f);
                    b.AddFlatQuad(px - 2.6f, pz - 2.6f, px + 2.6f, pz + 2.6f, grade + 0.05f, LandmarkLawn);
                    TreeMeshFactory.AddStreetTree(b, new Vector3(px, grade + 0.06f, pz), 1.35f, (uint)((sx + 2) * 31 + (sz + 2) * 17));
                    AddLandmarkLamp(b, sx * (hx - 2.2f), sz * (hz - 8.5f), 4.0f);
                }
            }
        }

        private static void BuildCityMuseum(MeshBuilder b, float width, float depth, float height, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            // Stone forecourt & landscaped borders
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, LandmarkGranite);
            b.AddFlatQuad(-hx + 1.4f, -hz + 1.4f, -hx + 5.2f, hz - 2.0f, grade + 0.03f, LandmarkLawn);
            b.AddFlatQuad(hx - 5.2f, -hz + 1.4f, hx - 1.4f, hz - 2.0f, grade + 0.03f, LandmarkLawn);

            // Grand stepped podium & ceremonial stairs (+Z)
            float plinthW = width * 0.78f;
            float plinthD = depth * 0.68f;
            float centerZ = -1.6f;
            b.AddBox(new Vector3(0f, 0.65f, centerZ), new Vector3(plinthW, 1.2f, plinthD),
                LandmarkGraniteDark, LandmarkGranite, wallSurface: BuildingSurface.Masonry);
            for (int step = 0; step < 3; step++)
            {
                float stepD = 1.4f + step * 0.9f;
                float stepY = 0.25f + (2 - step) * 0.32f;
                b.AddBox(new Vector3(0f, stepY, centerZ + plinthD * 0.5f + 0.6f + step * 0.85f),
                    new Vector3(14.0f + step * 1.2f, 0.32f, stepD), LandmarkMarble, LandmarkGranite);
            }

            // Main classical gallery block & symmetrical wings
            float mainW = width * 0.72f;
            float mainD = depth * 0.52f;
            float mainH = 9.2f;
            b.AddBox(new Vector3(0f, 1.25f + mainH * 0.5f, centerZ - 1.2f), new Vector3(mainW, mainH, mainD),
                LandmarkCream, LandmarkGranite, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            // Roof cornice & parapet
            b.AddBox(new Vector3(0f, 1.25f + mainH + 0.45f, centerZ - 1.2f), new Vector3(mainW + 1.2f, 0.9f, mainD + 1.2f),
                LandmarkMarble, LandmarkRoofSlate);

            // Neoclassical front colonnade portico (+Z)
            float porticoZ = centerZ + mainD * 0.5f + 1.2f;
            b.AddBox(new Vector3(0f, 1.25f + mainH + 0.35f, porticoZ - 0.5f), new Vector3(16.8f, 1.1f, 4.8f),
                LandmarkMarble, LandmarkBronze);
            b.AddGableRoof(new Vector3(0f, 1.25f + mainH + 0.9f, porticoZ - 0.5f), 17.4f, 5.2f, 2.8f, 0.2f,
                LandmarkDomeTeal, LandmarkMarble);
            // Warm architectural uplighting along the portico colonnade
            b.AddBox(new Vector3(0f, 1.55f, porticoZ - 1.8f), new Vector3(15.2f, 0.28f, 0.45f),
                LandmarkWarmGlow, LandmarkWarmGlow);
            for (int i = 0; i < 6; i++)
            {
                float cx = -6.75f + i * 2.7f;
                b.AddCylinder(new Vector3(cx, 1.25f, porticoZ + 1.1f), 0.48f, 0.38f, mainH - 0.2f, 10, LandmarkMarble, true, LandmarkMarble);
            }

            // Tall glazed gallery bays on left and right wings with warm night glow headers
            for (int side = -1; side <= 1; side += 2)
            {
                for (int bay = 0; bay < 3; bay++)
                {
                    float wx = side * (9.6f + bay * 2.5f);
                    float wz = centerZ - 1.2f + mainD * 0.5f + 0.08f;
                    b.AddBox(new Vector3(wx, 5.8f, wz), new Vector3(1.55f, 5.6f, 0.16f),
                        LandmarkGlass, LandmarkGlass, wallSurface: BuildingSurface.Glazing);
                    b.AddBox(new Vector3(wx, 8.85f, wz + 0.06f), new Vector3(1.65f, 0.28f, 0.12f),
                        LandmarkWarmGlow, LandmarkWarmGlow);
                }
            }

            // Central copper-patina rotunda drum & dome with glowing lantern crown
            float drumBase = 1.25f + mainH + 0.8f;
            b.AddCylinder(new Vector3(0f, drumBase, centerZ - 1.2f), 6.2f, 6.0f, 2.6f, 12, LandmarkMarble, true, LandmarkBronze);
            b.AddCylinder(new Vector3(0f, drumBase + 2.6f, centerZ - 1.2f), 5.8f, 4.4f, 2.2f, 12, LandmarkDomeTeal, false, LandmarkDomeTeal);
            b.AddCylinder(new Vector3(0f, drumBase + 4.8f, centerZ - 1.2f), 4.4f, 1.6f, 1.8f, 12, LandmarkDomeTeal, true, LandmarkGold);
            b.AddCylinder(new Vector3(0f, drumBase + 6.6f, centerZ - 1.2f), 1.35f, 1.15f, 1.4f, 8, LandmarkWarmGlow, true, LandmarkGoldGlow);
            b.AddCylinder(new Vector3(0f, drumBase + 8.0f, centerZ - 1.2f), 0.22f, 0.06f, 1.6f, 6, LandmarkGold, true, LandmarkGold);

            if (!full) return;

            for (int side = -1; side <= 1; side += 2)
            {
                TreeMeshFactory.AddStreetTree(b, new Vector3(side * (hx - 3.3f), grade + 0.05f, hz - 5.0f), 1.3f, (uint)(side + 11));
                TreeMeshFactory.AddStreetTree(b, new Vector3(side * (hx - 3.3f), grade + 0.05f, -hz + 5.5f), 1.25f, (uint)(side + 29));
                AddLandmarkLamp(b, side * 9.5f, hz - 3.2f, 3.8f);
                AddLandmarkLamp(b, side * 16.5f, hz - 3.2f, 3.8f);
            }
        }

        private static void BuildGrandOperaHouse(MeshBuilder b, float width, float depth, float height, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            // Broad stone promenade & flanking reflecting pools
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, LandmarkGranite);
            for (int side = -1; side <= 1; side += 2)
            {
                float px0 = side < 0 ? -hx + 2.0f : 9.5f;
                float px1 = side < 0 ? -9.5f : hx - 2.0f;
                b.AddFlatQuad(px0, hz - 8.5f, px1, hz - 2.0f, grade + 0.04f, LandmarkWater);
                b.AddBox(new Vector3((px0 + px1) * 0.5f, grade + 0.12f, hz - 2.15f),
                    new Vector3(px1 - px0 - 0.6f, 0.12f, 0.26f), LandmarkWaterGlow, LandmarkWaterGlow);
            }

            // Elevated marble terrace podium & sweeping entrance steps (+Z)
            float podW = width * 0.84f;
            float podD = depth * 0.68f;
            float podZ = -2.2f;
            b.AddBox(new Vector3(0f, 1.15f, podZ), new Vector3(podW, 2.2f, podD),
                LandmarkMarble, LandmarkGranite, wallSurface: BuildingSurface.Masonry);
            for (int step = 0; step < 4; step++)
            {
                b.AddBox(new Vector3(0f, 0.32f + (3 - step) * 0.45f, podZ + podD * 0.5f + 0.8f + step * 1.0f),
                    new Vector3(16.0f + step * 1.4f, 0.44f, 1.3f), LandmarkMarble, LandmarkGranite);
            }

            // Auditorium & foyer core with warm amber glazed curtain wall (+Z)
            float coreW = width * 0.68f;
            float coreD = depth * 0.50f;
            b.AddBox(new Vector3(0f, 2.25f + 5.2f, podZ - 0.8f), new Vector3(coreW, 10.4f, coreD),
                LandmarkCream, LandmarkRoofSlate, wallSurface: BuildingSurface.Masonry);
            // Illuminated grand glass foyer facing +Z
            float foyerZ = podZ - 0.8f + coreD * 0.5f + 0.12f;
            b.AddBox(new Vector3(0f, 2.25f + 4.8f, foyerZ), new Vector3(coreW * 0.78f, 9.2f, 0.24f),
                LandmarkGlass, LandmarkGlass, wallSurface: BuildingSurface.Glazing);
            // Warm interior chandelier glow strips visible across the glass foyer
            b.AddBox(new Vector3(0f, 2.25f + 2.8f, foyerZ + 0.14f), new Vector3(coreW * 0.72f, 0.42f, 0.12f),
                LandmarkWarmGlow, LandmarkWarmGlow);
            b.AddBox(new Vector3(0f, 2.25f + 6.4f, foyerZ + 0.14f), new Vector3(coreW * 0.64f, 0.42f, 0.12f),
                LandmarkGoldGlow, LandmarkGoldGlow);

            // Iconic overlapping sculpted vaulted shell roofs (3 tiered shells)
            AddOperaShell(b, new Vector3(0f, 2.25f, podZ + 2.8f), coreW * 0.76f, 11.2f, 18.5f, 8);
            AddOperaShell(b, new Vector3(0f, 2.25f, podZ - 2.6f), coreW * 0.86f, 12.6f, 22.0f, 8);
            AddOperaShell(b, new Vector3(0f, 2.25f, podZ - 8.2f), coreW * 0.64f, 9.4f, 15.5f, 8);

            // Warm facade uplight bar along the podium edge
            b.AddBox(new Vector3(0f, 2.38f, podZ + podD * 0.5f - 0.35f), new Vector3(podW - 2.4f, 0.24f, 0.32f),
                LandmarkGoldGlow, LandmarkGoldGlow);

            if (!full) return;

            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                AddLandmarkLamp(b, i * 10.5f, hz - 1.2f, 3.6f);
            }
            for (int side = -1; side <= 1; side += 2)
                TreeMeshFactory.AddStreetTree(b, new Vector3(side * (hx - 3.0f), grade + 0.05f, -hz + 3.5f), 1.35f, (uint)(side + 53));
        }

        private static void AddOperaShell(MeshBuilder b, Vector3 baseCenter, float spanX, float depthZ, float apexY, int segments)
        {
            float halfZ = depthZ * 0.5f;
            float baseY = baseCenter.y + 8.5f;
            float rise = Mathf.Max(4f, apexY - baseY);
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments;
                float t1 = (i + 1) / (float)segments;
                float x0 = baseCenter.x + (t0 - 0.5f) * spanX;
                float x1 = baseCenter.x + (t1 - 0.5f) * spanX;
                float y0 = baseY + Mathf.Sin(t0 * Mathf.PI) * rise;
                float y1 = baseY + Mathf.Sin(t1 * Mathf.PI) * rise;

                var f0 = new Vector3(x0, y0, baseCenter.z + halfZ);
                var f1 = new Vector3(x1, y1, baseCenter.z + halfZ);
                var b0 = new Vector3(x0, y0 * 0.92f + baseY * 0.08f, baseCenter.z - halfZ);
                var b1 = new Vector3(x1, y1 * 0.92f + baseY * 0.08f, baseCenter.z - halfZ);

                b.AddQuad(f0, b0, b1, f1, Vector3.up, LandmarkShellWhite, BuildingSurface.Roof);
                // Gilded rim fascia on the front arch lip
                b.AddQuad(
                    new Vector3(x0, y0 - 0.45f, baseCenter.z + halfZ + 0.06f),
                    f0 + new Vector3(0f, 0f, 0.06f),
                    f1 + new Vector3(0f, 0f, 0.06f),
                    new Vector3(x1, y1 - 0.45f, baseCenter.z + halfZ + 0.06f),
                    Vector3.forward, LandmarkGold, BuildingSurface.Panel);
            }
        }

        private static void BuildHeritageSquare(MeshBuilder b, float width, float depth, float height, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            // Grand ceremonial stone plaza with inlaid axial promenade bands
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, LandmarkGranite);
            b.AddFlatQuad(-4.2f, -hz + 0.8f, 4.2f, hz - 0.8f, grade + 0.025f, LandmarkMarble);
            b.AddFlatQuad(-hx + 0.8f, -4.2f, hx - 0.8f, 4.2f, grade + 0.025f, LandmarkMarble);
            b.AddFlatQuad(-11.5f, -11.5f, 11.5f, 11.5f, grade + 0.035f, LandmarkGraniteDark);

            // Central circular illuminated reflecting fountain & tiered monument
            b.AddCylinder(new Vector3(0f, grade + 0.04f, 0f), 9.4f, 9.4f, 0.65f, 16, LandmarkMarble, true, LandmarkWater);
            b.AddCylinder(new Vector3(0f, grade + 0.68f, 0f), 8.6f, 8.6f, 0.16f, 16, LandmarkWaterGlow, true, LandmarkWaterGlow);
            b.AddCylinder(new Vector3(0f, grade + 0.55f, 0f), 4.8f, 4.2f, 1.35f, 8, LandmarkMarble, true, LandmarkGranite);
            b.AddCylinder(new Vector3(0f, grade + 1.9f, 0f), 3.2f, 2.8f, 1.6f, 8, LandmarkCream, true, LandmarkBronze);

            // Tapered heritage monument obelisk / lotus spire (~16m tall)
            float spireH = Mathf.Max(11.5f, height - 4.2f);
            b.AddCylinder(new Vector3(0f, grade + 3.5f, 0f), 1.95f, 0.72f, spireH, 4, LandmarkMarble, true, LandmarkGold);
            // Illuminated golden heritage lantern crown at the summit
            float topY = grade + 3.5f + spireH;
            b.AddBox(new Vector3(0f, topY + 0.55f, 0f), new Vector3(1.25f, 1.1f, 1.25f), LandmarkGoldGlow, LandmarkGoldGlow);
            b.AddCylinder(new Vector3(0f, topY + 1.1f, 0f), 0.55f, 0.08f, 1.4f, 4, LandmarkGold, true, LandmarkGold);

            // Four corner classical pavilions with warm glowing eaves
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float px = sx * (hx - 6.8f);
                    float pz = sz * (hz - 6.8f);
                    b.AddBox(new Vector3(px, grade + 0.28f, pz), new Vector3(7.6f, 0.55f, 7.6f), LandmarkGraniteDark, LandmarkMarble);
                    for (int cx = -1; cx <= 1; cx += 2)
                        for (int cz = -1; cz <= 1; cz += 2)
                            b.AddCylinder(new Vector3(px + cx * 2.8f, grade + 0.55f, pz + cz * 2.8f),
                                0.34f, 0.28f, 4.0f, 8, LandmarkMarble, true, LandmarkMarble);
                    b.AddBox(new Vector3(px, grade + 4.75f, pz), new Vector3(7.4f, 0.45f, 7.4f), LandmarkBronze, LandmarkBronze);
                    b.AddBox(new Vector3(px, grade + 4.48f, pz), new Vector3(6.8f, 0.16f, 6.8f), LandmarkWarmGlow, LandmarkWarmGlow);
                    AddHipRoof(b, new Vector3(px, grade + 4.98f, pz), 8.2f, 8.2f, 2.3f, LandmarkDomeTeal);
                }
            }

            if (!full) return;

            // Symmetrical formal garden beds, trees & warm ceremonial lamps
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float gx = sx * 12.2f;
                    float gz = sz * 12.2f;
                    b.AddFlatQuad(gx - 3.2f, gz - 3.2f, gx + 3.2f, gz + 3.2f, grade + 0.04f, LandmarkLawn);
                    TreeMeshFactory.AddStreetTree(b, new Vector3(gx, grade + 0.06f, gz), 1.25f, (uint)((sx + 3) * 41 + (sz + 3) * 19));
                    AddLandmarkLamp(b, sx * 5.2f, sz * (hz - 3.0f), 3.8f);
                    AddLandmarkLamp(b, sx * (hx - 3.0f), sz * 5.2f, 3.8f);
                }
            }
        }
    }
}
