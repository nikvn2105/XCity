#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int BuildingEvidenceBudget = 2_000_000;
        private static readonly (BuildingModel Model, int Width, int Depth, float Height, int Cost)[] BuildingEvidenceLots =
        {
            (BuildingModel.Market, 16, 20, 2.3f, 60),
            (BuildingModel.NightMarket, 16, 20, 2.3f, 60),
            (BuildingModel.Office, 24, 28, 4.2f, 90),
            (BuildingModel.LargePark, 24, 24, 1.5f, 1250),
            (BuildingModel.BotanicalGarden, 36, 28, 1.5f, 2000),
            (BuildingModel.CityTheatre, 32, 24, 12f, 6000),
            (BuildingModel.HistoryMuseum, 28, 24, 10f, 5000)
        };

        private sealed class BuildingEvidenceCase
        {
            public readonly string Id;
            public readonly int RequiredVariants;
            public readonly List<string> Images = new List<string>();
            public readonly List<string> Details = new List<string>();
            public readonly List<(string Name, string[] Shots, Func<IEnumerator> Run)> Variants =
                new List<(string, string[], Func<IEnumerator>)>();
            public bool Passed;
            public string Variant;

            public BuildingEvidenceCase(string id, int requiredVariants)
            {
                Id = id;
                RequiredVariants = requiredVariants;
            }
            public string Path(string suffix) => $"{Id}-{Variant}-{suffix}";
        }

        private IEnumerator CaptureBuildingEvidence()
        {
            Application.runInBackground = true;
            var growth = new BuildingEvidenceCase("P1-A", 12);
            var manual = new BuildingEvidenceCase("P1-M", 6);
            var parks = new BuildingEvidenceCase("P2A", 6);
            var venues = new BuildingEvidenceCase("P2B", 8);
            var groups = new[] { growth, manual, parks, venues };
            var demo = new Lazy<RestoredCityV2>(XCityPreviewCityV2.BuildDemoCity);
            var day = new[] { "near-day", "far-day" };
            var dayNight = day.Append("near-night").ToArray();
            var placement = new[] { "preview", "cancel", "blocked" };
            foreach (var lot in BuildingEvidenceLots)
            {
                var (model, width, depth, height, price) = lot;
                var views = model == BuildingModel.NightMarket || ParkCatalog.IsCulturalVenue(model) ? dayNight : day;
                if (model is BuildingModel.Market or BuildingModel.NightMarket or BuildingModel.Office)
                {
                    foreach (var condition in new[] { "missing-column", "missing-row", "blocked", "full" })
                        growth.Variants.Add(($"{model}-{condition}", condition == "full" ? views : new[] { "rejected" },
                            () => BuildingGrowthEvidence(growth, model, width, depth, height, condition)));
                    var manualShots = placement.Concat(views);
                    if (model != BuildingModel.Office) manualShots = manualShots.Append("menu");
                    manual.Variants.Add(($"{model}-manual", manualShots.ToArray(),
                        () => BuildingManualEvidence(manual, model, width, depth, height, price, commercial: true)));
                    manual.Variants.Add(($"{model}-compact", views,
                        () => BuildingCompactEvidence(manual, model, height, commercial: true)));
                }
                else
                {
                    var group = model is BuildingModel.CityTheatre or BuildingModel.HistoryMuseum ? venues : parks;
                    group.Variants.Add(($"{model}-new", placement.Concat(views).ToArray(),
                        () => BuildingManualEvidence(group, model, width, depth, height, price, commercial: false)));
                    group.Variants.Add(($"{model}-rotated", views,
                        () => BuildingRotatedEvidence(group, model, width, depth, height, price)));
                    group.Variants.Add(($"{model}-compact", views, () => BuildingCompactEvidence(group, model,
                        model == BuildingModel.CityTheatre ? 2.8f : model == BuildingModel.HistoryMuseum ? 3.1f : height,
                        commercial: false)));
                    if (group == venues)
                        group.Variants.Add(($"{model}-sample", views,
                            () => BuildingDemoFrontageEvidence(group, demo, model, width, depth, height)));
                }
            }

            if (!WriteReport()) yield break;
            foreach (var group in groups)
            {
                int variantCount = group.Variants.Select(variant => variant.Name).Distinct().Count();
                bool passed = group.Variants.Count == group.RequiredVariants && variantCount == group.RequiredVariants;
                if (!passed) group.Details.Add($"Expected {group.RequiredVariants} variants, registered {group.Variants.Count} ({variantCount} unique)");
                foreach (var (name, requiredShots, run) in group.Variants)
                {
                    group.Variant = name;
                    int before = group.Images.Count;
                    var failures = new List<string>();
                    yield return RunBuildingEvidenceVariant(run, $"{group.Id}/{name}", failures);
                    var missing = requiredShots.Select(shot => group.Path(shot + ".png"))
                        .Except(group.Images.Skip(before)).ToArray();
                    if (missing.Length > 0) failures.Add($"Missing required PNGs: {string.Join(", ", missing)}");
                    int images = group.Images.Count - before;
                    passed &= failures.Count == 0;
                    group.Details.Add(failures.Count == 0 ? $"{name} OK ({images} PNG)" :
                        $"{name} FAIL ({images} PNG): {string.Join(" | ", failures)}");
                    if (!WriteReport()) yield break;
                }
                group.Passed = passed;
                if (!WriteReport()) yield break;
            }

            bool complete = groups.All(group => group.Passed);
            if (complete) Debug.Log("XCITY_BUILDING_EVIDENCE pass");
            Application.Quit(complete ? 0 : 1);

            bool WriteReport()
            {
                var rows = groups.Select(group =>
                {
                    string details = group.Details.Count == 0 ? "Pending fixture" : string.Join("; ", group.Details);
                    return $"{group.Id}\t{(group.Passed ? "pass" : "fail")}\t{string.Join(",", group.Images)}\t" +
                        details.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                });
                try
                {
                    Directory.CreateDirectory(_previewOutput);
                    string report = Path.Combine(_previewOutput, "case-results.tsv");
                    string pending = report + ".tmp";
                    File.WriteAllText(pending, "id\tstatus\tevidence\tdetails\n" + string.Join("\n", rows) + "\n",
                        new UTF8Encoding(false));
                    if (File.Exists(report)) File.Replace(pending, report, destinationBackupFileName: null);
                    else File.Move(pending, report);
                    return true;
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    return false;
                }
            }
        }

        private static IEnumerator RunBuildingEvidenceVariant(Func<IEnumerator> run, string name, List<string> failures)
        {
            var steps = new Stack<IEnumerator>();
            var caught = new List<(string Stage, Exception Error)>();
            bool collectingLogs = true;
            Application.logMessageReceivedThreaded += OnLog;
            try
            {
                try
                {
                    steps.Push(run());
                }
                catch (Exception error)
                {
                    RecordFailure("Start", error);
                }
                while (steps.Count > 0 && !Failed())
                {
                    object wait;
                    try
                    {
                        var step = steps.Peek();
                        if (!step.MoveNext())
                        {
                            DisposeStep();
                            continue;
                        }
                        wait = step.Current;
                        if (wait is IEnumerator nested)
                        {
                            steps.Push(nested);
                            continue;
                        }
                    }
                    catch (Exception error)
                    {
                        RecordFailure("Run", error);
                        break;
                    }
                    if (!Failed()) yield return wait;
                }
            }
            finally
            {
                while (steps.Count > 0) DisposeStep();
                Application.logMessageReceivedThreaded -= OnLog;
                // A logging thread may already hold a copy of the delegate.
                lock (failures) collectingLogs = false;
                foreach (var (stage, error) in caught)
                    Debug.LogError($"XCITY_BUILDING_EVIDENCE {name} {stage}: {error}");
            }

            bool Failed()
            {
                lock (failures) return failures.Count > 0;
            }

            void OnLog(string message, string stack, LogType type)
            {
                if (type is LogType.Error or LogType.Exception or LogType.Assert)
                {
                    lock (failures)
                        if (collectingLogs) failures.Add($"{type}: {message}");
                }
            }

            void DisposeStep()
            {
                try
                {
                    (steps.Pop() as IDisposable)?.Dispose();
                }
                catch (Exception error)
                {
                    RecordFailure("Cleanup", error);
                }
            }

            void RecordFailure(string stage, Exception error)
            {
                lock (failures) failures.Add($"{stage}: {error.Message}");
                caught.Add((stage, error));
            }
        }

        private IEnumerator BuildingGrowthEvidence(BuildingEvidenceCase group, BuildingModel model,
            int width, int depth, float height, string condition)
        {
            Obb2D? obstacle = null;
            var city = CreateBuildingEvidenceCity(RoadKind.Street, false, out var edge,
                box => obstacle.HasValue && Geometry2D.Overlaps(box, obstacle.Value), connectUtilities: true);
            var zones = city.Zones;
            var buildings = city.Buildings;
            var economy = city.Economy;
            const ushort start = 35;
            sbyte side = model == BuildingModel.NightMarket ? (sbyte)-1 : (sbyte)1;
            int cols = width / 4, rows = depth / 4;
            bool full = condition == "full";
            for (int c = 0; c < cols - (condition == "missing-column" ? 1 : 0); c++)
            for (int r = 0; r < rows - (condition == "missing-row" ? 1 : 0); r++)
                Expect(zones.TryAssignZone(Slot(c, r).Id, ZoneCategory.Commercial, ZoneDensity.Low), "Could not paint growth slot.");

            if (condition == "blocked")
            {
                var blocker = SeedBuildingEvidenceNeighbor(buildings, Slot(cols - 1, rows - 1).Footprint.Center, 0);
                obstacle = GetEvidenceBuilding(buildings, blocker).Footprint;
                zones.ResolveOverlaps();
                Expect(Slot(cols - 1, rows - 1).Blocked, "The real neighbor did not block the rear growth slot.");
            }

            var frontage = Slot(0, 0);
            bool office = model == BuildingModel.Office;
            if (office)
            {
                var parkSite = EvidenceRoadSite(city, edge, -1, 14, .32f);
                Expect(buildings.TryPlaceManual(BuildingModel.LargePark, CityWorldV2.Flat(parkSite), 0, 1, out _),
                    "Could not place the park that raises land value for Office growth.");
            }

            var snapshot = CitySnapshotV2.Capture(city);
            snapshot.PeakPopulation = model switch { BuildingModel.Market => 100, BuildingModel.NightMarket => 3000, _ => 500 };
            snapshot.Statistics.CommercialDemand = office ? 0 : 100;
            snapshot.Statistics.OfficeDemand = office ? 100 : 0;
            snapshot.Statistics.UniversityResidents = office ? 1 : 0;
            economy.RestoreState(snapshot);

            var focus = (frontage.Footprint.Center + Slot(cols - 1, rows - 1).Footprint.Center) * .5f;
            EnterBuildingEvidence(city, group);
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var existing = ids.Select(id => GetEvidenceBuilding(buildings, id)).ToArray();
            var before = new List<ZoneSlot>();
            for (int c = 0; c < cols; c++)
            for (int r = 0; r < rows; r++)
                before.Add(Slot(c, r));
            int funds = buildings.AvailableFunds, version = buildings.Version, zoneVersion = zones.Version, parcels = zones.ParcelCount;
            long spending = buildings.NetConstructionSpending;
            uint seed = economy.RandomState;
            float landValue = economy.EffectiveLandValue(frontage.Footprint.Center);
            var reason = economy.GrowthReason(frontage);
            Expect(reason == ZoneGrowthReason.Waiting && (!office || landValue >= 50),
                $"Fixture frontage cannot attempt growth ({reason}, land value {landValue:F1}).");
            group.Details.Add(FormattableString.Invariant($"{group.Variant}: growth seed={seed}, unlock population={economy.UnlockPopulation}, retail/office demand={economy.CommercialDemand}/{economy.OfficeDemand}, land value={landValue:F1}, edge={edge}/{side}, frontage column={start}, slots zoned={before.Count(slot => slot.Category == ZoneCategory.Commercial)}, funds={funds}"));

            var attempts = new List<(EntityId Edge, sbyte Side, ushort Col, BuildingModel Model, bool Placed)>();
            buildings.BuildingEvidenceParcelAttempted += RecordAttempt;
            try
            {
                economy.GrowForBuildingEvidence();
            }
            finally
            {
                buildings.BuildingEvidenceParcelAttempted -= RecordAttempt;
            }

            buildings.CopyIds(ids);
            var added = ids.Except(existing.Select(building => building.Id)).ToArray();
            string observed = added.Length == 0 ? "none" : string.Join(", ", added.Select(id => GetEvidenceBuilding(buildings, id).Model));
            string tried = string.Join(", ", attempts.Select(attempt =>
                $"{attempt.Model} at {attempt.Edge}/{attempt.Side} column {attempt.Col} ({(attempt.Placed ? "placed" : "rejected")})"));
            group.Details.Add($"{group.Variant}: attempts {tried}");
            group.Details.Add($"{group.Variant}: new buildings={observed}, parcels={parcels}->{zones.ParcelCount}, funds={funds}->{buildings.AvailableFunds}");
            if (!full)
            {
                SelectTool(BuildTool.Commercial);
                _activeDeepZoning = true;
                yield return BuildingEvidenceFrame(group, "rejected", new Vec3(focus.X, 3, focus.Z),
                    EvidenceCameraYaw(city, edge, side), 58, 52);
            }

            Expect(attempts.Any(attempt => attempt.Edge == edge && attempt.Side == side && attempt.Col == start &&
                attempt.Model == model && attempt.Placed == full),
                $"Automatic growth did not {(full ? "place" : "reject")} {model} at the target frontage.");
            Expect(funds == buildings.AvailableFunds && spending == buildings.NetConstructionSpending,
                "Automatic growth changed the budget or booked a construction charge.");
            foreach (var building in existing)
                Expect(SameBuildingEvidenceLayout(GetEvidenceBuilding(buildings, building.Id), building),
                    $"Automatic growth changed existing building {building.Id}.");
            if (!full)
            {
                Expect(added.Length == 0 && version == buildings.Version && zoneVersion == zones.Version && parcels == zones.ParcelCount,
                    $"Rejected growth changed the city or parcel count (new buildings: {observed}).");
                foreach (var previous in before)
                    Expect(zones.TryGetSlot(previous.Id, out var slot) && slot.OccupyingBuilding == previous.OccupyingBuilding &&
                        slot.Category == previous.Category && slot.Density == previous.Density && slot.Blocked == previous.Blocked,
                        $"Rejected growth changed zoning at column {previous.Col}, row {previous.Row}.");
                yield break;
            }

            Expect(added.Length == 1, $"Expected exactly one {model}; automatic growth built {observed}.");
            var built = GetEvidenceBuilding(buildings, added[0]);
            Expect(built.Model == model && built.Type == CellType.Commercial, $"Expected commercial {model}, got {built.Type}/{built.Model}.");
            CheckClaim(zones, built, "after growth");
            city = ReloadNewBuildingEvidence(group, city, built);
            var loaded = GetEvidenceBuilding(city.Buildings, built.Id);
            CheckClaim(city.Zones, loaded, "after reload");
            yield return BuildingViews(group, city, loaded, width, depth,
                height * BuildingManagerV2.CatalogHeightScale(model, CellType.Commercial), edge, side);

            void RecordAttempt(EntityId road, sbyte roadSide, ushort col, BuildingModel attempted, bool placed) =>
                attempts.Add((road, roadSide, col, attempted, placed));

            void CheckClaim(ZoneStripSystem target, BuildingEntity building, string stage)
            {
                Expect(target.ParcelCount == parcels + 1 && target.TryGetParcel(building.OwnerParcel, out var parcel) &&
                    parcel.EdgeId == edge && parcel.Side == side && parcel.StartCol == start &&
                    parcel.WidthCols == cols && parcel.DepthRows == rows && parcel.Category == ZoneCategory.Commercial &&
                    parcel.Density == ZoneDensity.Low && parcel.SlotIds.Length == before.Count &&
                    parcel.SlotIds.ToHashSet().SetEquals(before.Select(slot => slot.Id)),
                    $"The parcel does not match the painted lot {stage}.");
                foreach (var previous in before)
                    Expect(target.TryGetSlot(previous.Id, out var slot) && slot.OccupyingBuilding == building.Id &&
                        slot.Category == previous.Category && slot.Density == previous.Density && !slot.Blocked &&
                        building.Footprint.ContainsPoint(slot.Footprint.Center),
                        $"Incorrect parcel claim {stage} at column {previous.Col}, row {previous.Row}.");
            }

            ZoneSlot Slot(int col, int row)
            {
                Expect(zones.TryGetSlot(edge, side, (ushort)(start + col), (byte)row, out var slot), "Growth slot missing.");
                return slot;
            }
        }

        private IEnumerator BuildingManualEvidence(BuildingEvidenceCase group, BuildingModel model,
            int width, int depth, float height, int price, bool commercial)
        {
            bool wide = model == BuildingModel.Office;
            sbyte side = model is BuildingModel.NightMarket or BuildingModel.BotanicalGarden or BuildingModel.HistoryMuseum ? (sbyte)-1 : (sbyte)1;
            var city = CreateBuildingEvidenceCity(wide ? RoadKind.Avenue : RoadKind.Street, wide, out var edge);
            var buildings = city.Buildings;
            var site = EvidenceRoadSite(city, edge, side, commercial ? 2 : depth * .5f + 1, .52f);
            var blockedSite = EvidenceRoadSite(city, edge, side, commercial ? 2 : depth * .5f + 1, .72f);
            var blockedCenter = commercial ? EvidenceRoadSite(city, edge, side, depth * .5f + 1, .72f) : blockedSite;
            var blocker = SeedBuildingEvidenceNeighbor(buildings, CityWorldV2.Flat(blockedCenter), 0);
            EnterBuildingEvidence(city, group);
            int funds = buildings.AvailableFunds, version = buildings.Version, roads = city.Roads.Version,
                parcels = city.Zones.ParcelCount;
            CheckBuildingCamera(site, EvidenceCameraYaw(city, edge, side), 68, 54, LightingMode.Day);
            yield return null;

            if (model == BuildingModel.Office)
            {
                Expect(!FindBuildOptionV2(o => o.Model == model, out _, out _), "Office now has a menu card; update the fixture.");
                SelectTool(BuildTool.Commercial);
                _activeBuildingModel = model;
            }
            else
            {
                Expect(FindBuildOptionV2(o => o.Model == model && !o.IsFolder, out var category, out var option),
                    $"Build card for {model} is missing.");
                OpenBuildPicker(category.IsManual ? category.Parent : category);
                if (category.IsManual) PreviewClick(_buildManualButton);
                var card = category.Cards[Array.IndexOf(category.Options, option)];
                Expect(_openBuildCategory == category && card.Button.enabledInHierarchy &&
                    option.Name == BuildingCatalog.Get(model).Name && card.Title.text == option.Name,
                    $"Build card for {model} has the wrong title, role or availability.");
                if (commercial)
                {
                    Expect(category.IsManual && option.Tool == BuildTool.Commercial && !option.DeepZoning &&
                        option.Name == (model == BuildingModel.Market ? UiText.Market : UiText.NightMarket),
                        "The market card no longer selects the intended manual commercial tool.");
                    yield return BuildingEvidenceFrame(group, "menu", site, EvidenceCameraYaw(city, edge, side), 68, 54);
                }
                PreviewClick(card.Button);
            }

            Expect(ManualPlacementToolV2 && _activeBuildingModel == model, "The manual building tool was not selected.");
            yield return null;
            TapEvidenceBuilding(site);
            yield return BuildingEvidenceFrame(group, "preview", site, EvidenceCameraYaw(city, edge, side), 68, 54);
            Expect(_buildPlacementV2.Open && _buildPlacementV2.Confirm.enabledSelf && _buildingGhostV2.activeSelf &&
                _buildPlacementV2.Quote.Contains(UiText.Price(price, false)), "Valid preview or price missing.");
            var quote = _campusPreview;
            float nominalHeight = height * BuildingManagerV2.CatalogHeightScale(model, quote.Type);
            CheckEvidenceLot(quote, model, width, depth, nominalHeight);
            Expect(funds == buildings.AvailableFunds && version == buildings.Version, "Preview modified budget or lots.");
            PreviewClick(_buildPlacementV2.Cancel);
            Expect(!_buildPlacementV2.Open && !_buildingGhostV2.activeSelf && funds == buildings.AvailableFunds &&
                version == buildings.Version, "Cancel modified budget/lots or left the building ghost.");
            yield return BuildingEvidenceFrame(group, "cancel", site, EvidenceCameraYaw(city, edge, side), 68, 54);

            CheckBuildingCamera(blockedSite, EvidenceCameraYaw(city, edge, side), 68, 54, LightingMode.Day);
            yield return null;
            TapEvidenceBuilding(blockedSite);
            yield return BuildingEvidenceFrame(group, "blocked", blockedSite, EvidenceCameraYaw(city, edge, side), 68, 54);
            Expect(_buildPlacementV2.Open && !_buildPlacementV2.Confirm.enabledSelf &&
                _buildingGhostMaterialV2.GetFloat("_XCityInvalidPlacement") == 1f, "Occupied site did not show an invalid preview.");
            // Exercise the commit handler as well as the disabled button.
            ConfirmManualPlacementV2();
            Expect(version == buildings.Version && roads == city.Roads.Version && funds == buildings.AvailableFunds &&
                parcels == city.Zones.ParcelCount &&
                buildings.TryGet(blocker, out _), "Blocked commit altered the city or budget.");
            PreviewClick(_buildPlacementV2.Cancel);

            CheckBuildingCamera(site, EvidenceCameraYaw(city, edge, side), 68, 54, LightingMode.Day);
            yield return null;
            TapEvidenceBuilding(site);
            Expect(_buildPlacementV2.Open && _buildPlacementV2.Confirm.enabledSelf, "Retry did not reopen a valid build review.");
            Expect((CityWorldV2.Flat(quote.Position - _campusPreview.Position)).Length < .03f &&
                quote.Access.EdgeId == _campusPreview.Access.EdgeId && quote.Access.Side == _campusPreview.Access.Side,
                "The valid quote moved after cancel and retry.");
            quote = _campusPreview;
            PreviewClick(_buildPlacementV2.Confirm);
            Expect(!_buildPlacementV2.Open && funds - buildings.AvailableFunds == price &&
                roads == city.Roads.Version && parcels == city.Zones.ParcelCount, "Confirmation did not complete exactly one paid build.");
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var built = GetEvidenceBuilding(buildings, ids.Single(id => id != blocker));
            Expect(built.Footprint.Equals(quote.Footprint) && built.Access.Equals(quote.Access) && !built.OwnerParcel.IsValid,
                "Manual build differs from the reviewed footprint or road access.");
            Expect(_worldV2.UndoTerrain() && buildings.AvailableFunds == funds &&
                !buildings.TryGet(built.Id, out _) && city.Zones.ParcelCount == parcels &&
                _worldV2.RedoBuild() && funds - buildings.AvailableFunds == price &&
                city.Zones.ParcelCount == parcels &&
                SameBuildingEvidenceLayout(GetEvidenceBuilding(buildings, built.Id), built),
                "Undo/redo changed budget, footprint, or access.");
            group.Details.Add($"{group.Variant}: {(model == BuildingModel.Office ? "dedicated manual handler" : "menu card")}, preview/cancel/blocked/build/undo/redo; charged {price}");
            city = ReloadNewBuildingEvidence(group, city, built);
            yield return BuildingViews(group, city, GetEvidenceBuilding(city.Buildings, built.Id),
                width, depth, nominalHeight, commercial ? edge : default, side);
        }

        private IEnumerator BuildingRotatedEvidence(BuildingEvidenceCase group, BuildingModel model,
            int width, int depth, float height, int price)
        {
            var city = CreateBuildingEvidenceCity(RoadKind.Avenue, true, out var edge);
            var site = EvidenceRoadSite(city, edge, -1, depth * .5f + 1, .5f);
            var buildings = city.Buildings;
            var access = buildings.FindNearbyRoadAccess(CityWorldV2.Flat(site), 40);
            Expect(access.EdgeId == edge && access.Side == -1, "Rotated fixture could not locate the wide curb.");
            float yaw = Mathf.Atan2(-access.OutwardNormal.X, -access.OutwardNormal.Z);
            Expect(buildings.TryPlaceManual(model, CityWorldV2.Flat(site), yaw, 1, out var command) &&
                buildings.AvailableFunds == BuildingEvidenceBudget - price, "Rotated manual placement failed.");
            var built = GetEvidenceBuilding(buildings, command.BuildingId);
            Expect(Mathf.Abs(Mathf.Sin(2 * built.YawRadians)) > .3f && built.YawRadians == yaw,
                "The rotated civic lot lost its requested angle.");
            city = ReloadNewBuildingEvidence(group, city, built);
            group.Details.Add($"{group.Variant}: rotated manual placement beside an oblique avenue, charged {price}; freestanding");
            yield return BuildingViews(group, city, GetEvidenceBuilding(city.Buildings, built.Id),
                width, depth, height, default, -1);
        }

        private IEnumerator BuildingCompactEvidence(BuildingEvidenceCase group, BuildingModel model,
            float height, bool commercial)
        {
            sbyte side = model is BuildingModel.NightMarket or BuildingModel.LargePark or BuildingModel.HistoryMuseum ? (sbyte)-1 : (sbyte)1;
            var city = CreateBuildingEvidenceCity(commercial ? RoadKind.Street : RoadKind.Avenue,
                !commercial, out var edge);
            var buildings = city.Buildings;
            var site = EvidenceRoadSite(city, edge, side, 3, .50f);
            var access = buildings.FindNearbyRoadAccess(CityWorldV2.Flat(site), 40);
            Expect(access.EdgeId == edge && access.Side == side, "Could not seed compact road access.");
            var normal = CityWorldV2.Flat(access.OutwardNormal);
            var along = normal.PerpLeft;
            float yaw = Mathf.Atan2(-normal.X, -normal.Z);
            float expectedHeight = commercial ? height * BuildingManagerV2.CatalogHeightScale(model, CellType.Commercial) : height;
            const ushort col = 35;
            EntityId savedSlot = default;
            BuildingEntity old;
            if (commercial)
            {
                Expect(city.Zones.TryGetSlot(edge, side, col, 0, out var slot) &&
                    city.Zones.TryAssignZone(slot.Id, ZoneCategory.Commercial, ZoneDensity.Low) &&
                    buildings.TryPlaceOnParcel(edge, side, col, 1, 1, model, out _),
                    "Could not create the old one-cell commercial parcel.");
                savedSlot = slot.Id;
                var ids = new List<EntityId>();
                buildings.CopyIds(ids);
                old = GetEvidenceBuilding(buildings, ids.Single());
                site = old.Position;
            }
            else
            {
                old = new BuildingEntity
                {
                    Id = new EntityId(1, 1), Model = model, Type = CellType.CivicService, Level = 1,
                    Position = site, YawRadians = yaw, Width = 4, Depth = 4, Height = height,
                    RuleLotWidth = 1, RuleLotDepth = 1, Access = access,
                    Footprint = Obb2D.FromAngle(CityWorldV2.Flat(site), 2, 2, -yaw)
                };
                buildings.RestoreBuilding(old);
            }
            CheckEvidenceLot(old, model, 4, 4, expectedHeight);

            var neighbor = SeedBuildingEvidenceNeighbor(buildings, CityWorldV2.Flat(site) + along * 4.4f, yaw);
            Expect(buildings.ReattachStaleRoadAccess(ref buildings.GetSimulationRef(neighbor)),
                "Could not seed the compact lot neighbor's saved curb access.");
            var neighborAccess = GetEvidenceBuilding(buildings, neighbor).Access;
            Expect(neighborAccess.EdgeId == edge && neighborAccess.Side == side, "Compact neighbor faces the wrong curb.");
            var snapshot = CitySnapshotV2.Capture(city);
            var saved = snapshot.Buildings.Single(building => building.Id.Value == old.Id).Value;
            var savedNeighbor = snapshot.Buildings.Single(building => building.Id.Value == neighbor).Value;
            // The commercial layouts already used metre-scale heights before the new templates.
            snapshot.BuildingScaleVersion = commercial ? 1 : 0;
            city = ReloadBuildingEvidence(group, snapshot, "old-save");
            Verify(city);
            snapshot = CitySnapshotV2.Capture(city);
            Expect(snapshot.BuildingScaleVersion == 1, "Re-save did not write the current building scale version.");
            city = ReloadBuildingEvidence(group, snapshot, "resave");
            var compact = Verify(city);
            EnterBuildingEvidence(city, group);
            group.Details.Add($"{group.Variant}: load v{(commercial ? 1 : 0)}, save and reload v1; ID, parcel, access, neighbor and funds preserved");
            yield return BuildingViews(group, city, compact, 4, 4, expectedHeight, edge, side);

            BuildingEntity Verify(RestoredCityV2 loaded)
            {
                var building = GetEvidenceBuilding(loaded.Buildings, old.Id);
                var adjacent = GetEvidenceBuilding(loaded.Buildings, neighbor);
                CheckEvidenceLot(building, model, 4, 4, expectedHeight);
                Expect(SameBuildingEvidenceLayout(building, saved) &&
                    building.RuleLotWidth == old.RuleLotWidth && building.RuleLotDepth == old.RuleLotDepth &&
                    loaded.Buildings.CountExtensions(old.Id) == 0 &&
                    loaded.Buildings.AvailableFunds == buildings.AvailableFunds &&
                    SameBuildingEvidenceLayout(adjacent, savedNeighbor) &&
                    !Geometry2D.Overlaps(adjacent.Footprint, building.Footprint), "Compact layout changed during restore.");
                if (commercial)
                {
                    Expect(loaded.Zones.TryGetParcel(building.OwnerParcel, out var parcel) && parcel.WidthCols == 1 &&
                        parcel.DepthRows == 1 && parcel.EdgeId == edge && parcel.Side == side && parcel.StartCol == col &&
                        parcel.SlotIds.Length == 1 && parcel.SlotIds[0] == savedSlot &&
                        loaded.Zones.TryGetSlot(edge, side, col, 0, out var slot) && slot.Id == savedSlot &&
                        slot.OccupyingBuilding == old.Id,
                        "Compact commercial parcel lost its one-cell claim.");
                }
                return building;
            }
        }

        private RestoredCityV2 ReloadNewBuildingEvidence(BuildingEvidenceCase group, RestoredCityV2 city, BuildingEntity built)
        {
            var snapshot = CitySnapshotV2.Capture(city);
            var saved = snapshot.Buildings.Single(building => building.Id.Value == built.Id).Value;
            var loaded = ReloadBuildingEvidence(group, snapshot, "new-save");
            var reloaded = GetEvidenceBuilding(loaded.Buildings, built.Id);
            Expect(SameBuildingEvidenceLayout(reloaded, saved) &&
                loaded.Buildings.AvailableFunds == city.Buildings.AvailableFunds, "New lot or budget changed after reload.");
            // The renderer starts new placements with a construction animation that pauses with the simulation.
            EnterBuildingEvidence(loaded, group);
            return loaded;
        }

        private static bool SameBuildingEvidenceLayout(in BuildingEntity building, in BuildingEntity saved) =>
            building.Id == saved.Id && building.Model == saved.Model && building.Position.Equals(saved.Position) &&
            building.Footprint.Equals(saved.Footprint) && building.YawRadians == saved.YawRadians &&
            building.Access.Equals(saved.Access) && building.OwnerParcel == saved.OwnerParcel &&
            building.ParentBuildingId == saved.ParentBuildingId && building.ExtensionKind == saved.ExtensionKind;

        private RestoredCityV2 ReloadBuildingEvidence(BuildingEvidenceCase group, CitySnapshotV2 snapshot, string suffix)
        {
            string path = Path.Combine(_previewOutput, group.Path(suffix + ".json"));
            File.WriteAllText(path, JsonUtility.ToJson(snapshot), new UTF8Encoding(false));
            var json = JsonUtility.FromJson<CitySnapshotV2>(File.ReadAllText(path));
            var status = CitySnapshotV2.Restore(json, out var restored);
            Expect(status == SnapshotLoadResult.Success, $"Snapshot {suffix} restore returned {status}.");
            return restored;
        }

        private IEnumerator BuildingDemoFrontageEvidence(BuildingEvidenceCase group, Lazy<RestoredCityV2> demo, BuildingModel model,
            int width, int depth, float height)
        {
            var city = demo.Value;
            var ids = new List<EntityId>();
            city.Buildings.CopyIds(ids);
            var venue = ids.Select(id => GetEvidenceBuilding(city.Buildings, id))
                .Single(building => building.Model == model);
            Expect(city.Roads.TryGetEdge(venue.Access.EdgeId, out var road), "The sample venue has no road access.");
            float halfWidth = RoadProfile.Get(road).HalfWidth;
            var expectedRoad = model == BuildingModel.HistoryMuseum ? RoadKind.Boulevard : RoadKind.Street;
            float expectedWidth = model == BuildingModel.HistoryMuseum ? 14.9f : 13.4f;
            Expect(road.Kind == expectedRoad && Mathf.Abs(2 * halfWidth - expectedWidth) < .02f,
                $"Sample {model} should face a {expectedWidth:F1} m {expectedRoad}.");
            EnterBuildingEvidence(city, group);
            group.Details.Add(FormattableString.Invariant($"{group.Variant}: existing sample-city generator; {road.Kind} {halfWidth * 2:F1} m"));
            yield return BuildingViews(group, city, venue, width, depth, height, road.Id, venue.Access.Side);
        }

        private static RestoredCityV2 CreateBuildingEvidenceCity(RoadKind kind, bool oblique,
            out EntityId edge, Func<Obb2D, bool> obstacle = null, bool connectUtilities = false)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 3);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(50, 3, oblique ? 165 : 250);
            var end = new Vec3(462, 3, oblique ? 335 : 250);
            edge = roads.AddEdge(roads.AddNode(start, isMapGate: connectUtilities), roads.AddNode(end), CubicBezier3D.Line(start, end), kind);
            var zones = new ZoneStripSystem(roads, terrain, obstacle);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, BuildingEvidenceBudget, zones, districts);
            zones.SyncWithRoadNetwork();
            var economy = new CityEconomyV2(buildings, districts, residentSeed: unchecked((uint)MapSpec.Classic.Seed));
            var city = new RestoredCityV2(economy, MapSpec.Classic, new RailNetworkV2(terrain.WorldSize), null, null, default);
            var snapshot = CitySnapshotV2.Capture(city);
            snapshot.PeakPopulation = 8000;
            economy.RestoreState(snapshot);
            return city;
        }

        private static EntityId SeedBuildingEvidenceNeighbor(BuildingManagerV2 buildings, Vec2 center, float yaw)
        {
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var id = new EntityId(ids.Count == 0 ? 1 : ids.Max(existing => existing.Index) + 1, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, Type = CellType.Residential, Model = BuildingModel.RowHouse, Level = 1,
                Width = 4, Depth = 4, Height = 4, YawRadians = yaw, RuleLotWidth = 1, RuleLotDepth = 1,
                Position = new Vec3(center.X, buildings.Terrain.SampleHeight(center.X, center.Z), center.Z),
                Footprint = Obb2D.FromAngle(center, 2, 2, -yaw)
            });
            return id;
        }

        private static BuildingEntity GetEvidenceBuilding(BuildingManagerV2 buildings, EntityId id)
        {
            Expect(buildings.TryGet(id, out var building), $"Building {id} missing.");
            return building;
        }

        private void EnterBuildingEvidence(RestoredCityV2 city, BuildingEvidenceCase group)
        {
            Expect(TryEnterV2(city, 0, group.Path("fixture"), false), "Could not enter building fixture.");
            _simSpeed = 0f;
            _quickBuildV2 = false;
            _nextAutosave = float.PositiveInfinity;
            SelectTool(BuildTool.Pan);
            _graphicsLevel = DefaultGraphics;
            _detailDistance = DetailDrawDistances.Default;
            ApplyDisplaySettings();
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            Debug.Log($"XCITY_BUILDING_EVIDENCE {group.Id}/{group.Variant} seed={city.Map.Seed} preset={_graphicsLevel}");
        }

        private static Vec3 EvidenceRoadSite(RestoredCityV2 city, EntityId edge, sbyte side, float setback, float t)
        {
            Expect(city.Roads.TryGetEdge(edge, out var road), "Fixture road missing.");
            var outward = CityWorldV2.Flat(road.Curve.Tangent(t)).Normalized.PerpRight * side;
            var center = road.Curve.Evaluate(t);
            var offset = outward * (RoadProfile.Get(road).HalfWidth + setback);
            return new Vec3(center.X + offset.X, center.Y, center.Z + offset.Z);
        }

        private static float EvidenceCameraYaw(RestoredCityV2 city, EntityId edge, sbyte side)
        {
            Expect(city.Roads.TryGetEdge(edge, out var road), "Fixture road missing for camera.");
            var front = CityWorldV2.Flat(road.Curve.Tangent(.5f)).Normalized.PerpRight * -side;
            return Mathf.Atan2(-front.X, -front.Z) * Mathf.Rad2Deg + 18;
        }

        private void TapEvidenceBuilding(Vec3 site)
        {
            var screen = _cam.WorldToScreenPoint(RoadRibbonRenderer.Vector(site));
            Expect(screen.z > 0 && screen.x >= 0 && screen.x < Screen.width && screen.y >= 0 &&
                screen.y < Screen.height && !IsPointerOverUI(screen), "Building tap is outside the world viewport or over the HUD.");
            BeginWorldGestureV2(screen);
            EndWorldGestureV2(screen);
        }

        private IEnumerator BuildingViews(BuildingEvidenceCase group, RestoredCityV2 city, BuildingEntity building,
            int width, int depth, float height, EntityId edge, sbyte side)
        {
            float yaw = building.YawRadians * Mathf.Rad2Deg + 198;
            float close = width == 4 ? 24 : 58;
            var renderer = _worldV2.BuildingEvidenceRenderer;
            (ChunkDetail Level, MeshBuilder Mesh) near, far;
            try
            {
                renderer.QueueBuildingEvidence(building.Id);
                yield return BuildingEvidenceFrame(group, "near-day", building.Position, yaw, close, 39);
                near = renderer.BuildingEvidenceGeometry;
                renderer.QueueBuildingEvidence(building.Id);
                yield return BuildingEvidenceFrame(group, "far-day", building.Position, yaw, 184, 52);
                far = renderer.BuildingEvidenceGeometry;
                if (ParkCatalog.IsCulturalVenue(building.Model) || building.Model == BuildingModel.NightMarket)
                {
                    renderer.QueueBuildingEvidence(building.Id);
                    yield return BuildingEvidenceFrame(group, "near-night", building.Position, yaw, close, 39, LightingMode.Night);
                    var night = renderer.BuildingEvidenceGeometry;
                    Expect(night.Mesh != null && night.Level == ChunkDetail.Full,
                        $"Expected submitted Full building geometry at night, got {night.Level}.");
                }
            }
            finally
            {
                renderer.QueueBuildingEvidence(default);
            }
            Expect(near.Mesh != null && far.Mesh != null && near.Level == ChunkDetail.Full && far.Level == ChunkDetail.Overview,
                $"Expected submitted Full/Overview building geometry, got {near.Level}/{far.Level}.");
            CheckEvidenceLot(building, building.Model, width, depth, height);
            int jobs = ServiceCatalog.Jobs(UtilitiesV2.Facts(building));
            int expectedJobs = building.Model switch { BuildingModel.Market or BuildingModel.NightMarket => 8, BuildingModel.Office => 18, _ => 0 };
            Expect(jobs == expectedJobs && building.Level == 1 && city.Buildings.CountExtensions(building.Id) == 0,
                $"Expected {expectedJobs} jobs and zero extensions at level 1; got {jobs} jobs.");
            CheckEvidenceAccess(city, building, edge, side);
            var mesh = new MeshBuilder(true, false);
            CheckEvidenceMesh(mesh, far.Mesh, building, false, group);
            CheckEvidenceMesh(mesh, near.Mesh, building, true, group);
            if (ParkCatalog.HasExpandedFootprint(building.Model))
                Expect(near.Mesh.VertexCount > far.Mesh.VertexCount, "Park near mesh did not add detail.");
            group.Details.Add(FormattableString.Invariant($"{group.Variant}: {width}x{depth}x{height:F2} m, position ({building.Position.X:F2},{building.Position.Z:F2}), yaw={building.YawRadians * Mathf.Rad2Deg:F1}, road={edge}/{side}, jobs={jobs}, camera near={close}/39 far=184/52 yaw={yaw:F1}, sunny/high"));
        }

        private void CheckBuildingCamera(Vec3 focus, float yaw, float distance, float pitch, LightingMode mode)
        {
            _camTarget = RoadRibbonRenderer.Vector(focus);
            _camDistance = distance;
            _camPitch = pitch;
            _camYaw = yaw;
            _dayNight.SetMode(mode);
            UpdateCameraTransform();
            DrawWorldV2();
        }

        private IEnumerator BuildingEvidenceFrame(BuildingEvidenceCase group, string shot, Vec3 focus,
            float yaw, float distance, float pitch, LightingMode mode = LightingMode.Day)
        {
            CheckBuildingCamera(focus, yaw, distance, pitch, mode);
            _worldV2.FlushTrailerDetail(_cam);
            yield return null;
            yield return new WaitForEndOfFrame();
            string filename = group.Path(shot + ".png");
            WriteUiKitPreviewFrame(filename);
            Expect(new FileInfo(Path.Combine(_previewOutput, filename)).Length > 8, $"PNG export failed for {filename}.");
            group.Images.Add(filename);
        }

        private static void CheckEvidenceLot(BuildingEntity building, BuildingModel model, int width, int depth, float height)
        {
            Expect(building.Model == model && Mathf.Abs(building.Width - width) < .01f &&
                Mathf.Abs(building.Depth - depth) < .01f && Mathf.Abs(building.Height - height) < .01f &&
                Mathf.Abs(building.Footprint.HalfWidth * 2 - width) < .01f &&
                Mathf.Abs(building.Footprint.HalfDepth * 2 - depth) < .01f,
                $"Expected {model} {width}x{depth}x{height:F2} m, got {building.Model} {building.Width:F2}x{building.Depth:F2}x{building.Height:F2} m.");
        }

        private static void CheckEvidenceAccess(RestoredCityV2 city, BuildingEntity building, EntityId edge, sbyte side)
        {
            var access = building.Access;
            if (!edge.IsValid)
            {
                Expect(!access.IsValid, "Freestanding placement acquired road access.");
                return;
            }

            Expect(access.EdgeId == edge && access.Side == side, "Building chose the wrong road or side.");
            Expect(city.Roads.TryGetEdge(edge, out var road), "Access road is missing.");
            road.Curve.SampleAtDistance(access.Distance, out var center, out var tangent);
            var outward = CityWorldV2.Flat(tangent).Normalized.PerpRight * side;
            var front = new Vec2(Mathf.Sin(building.YawRadians), Mathf.Cos(building.YawRadians));
            var offset = CityWorldV2.Flat(access.RoadPoint - center);
            var toLot = building.Footprint.Center - CityWorldV2.Flat(access.RoadPoint);
            Expect(Vec2.Dot(outward, front) < -.995f && Vec2.Dot(outward, CityWorldV2.Flat(access.OutwardNormal)) > .995f &&
                Vec2.Dot(outward, toLot) >= building.Depth * .5f - .15f &&
                (offset - outward * RoadProfile.Get(road).HalfWidth).Length < .03f,
                "Frontage is misoriented, crosses the road, or misses the actual curb.");
            if (building.Type == CellType.Commercial)
                Expect(Mathf.Abs(Vec2.Dot(outward.PerpLeft, toLot)) <= .15f,
                    "Commercial curb access is offset from the center of the frontage.");
        }

        private static void CheckEvidenceMesh(MeshBuilder bodyMesh, MeshBuilder rendered, BuildingEntity building,
            bool full, BuildingEvidenceCase group)
        {
            bodyMesh.Clear();
            var body = building;
            body.Access = default;
            BuildingRendererV2.BuildLocal(bodyMesh, body, full);
            // The renderer appends the apron and foundation after the body.
            int count = bodyMesh.VertexCount;
            Expect(count > 0 && rendered.VertexCount >= count, "Submitted mesh is missing building geometry.");
            var facing = BuildingRendererV2.Facing(building);
            var localFront = new Vec2(facing.X, facing.Z);
            var localRight = localFront.PerpRight;
            float x = 0, z = 0, roof = 0, planting = 0;
            for (int i = 0; i < count; i++)
            {
                var v = LocalVertex(rendered.VertexAt(i));
                Expect(float.IsFinite(v.sqrMagnitude), "Building mesh contains nonfinite geometry.");
                x = Mathf.Max(x, Mathf.Abs(v.x));
                z = Mathf.Max(z, Mathf.Abs(v.z));
                roof = Mathf.Max(roof, v.y);
                if (v.y > .2f) planting = Mathf.Max(planting, Mathf.Abs(v.x));
            }
            float front = building.Depth * .5f;
            Expect(x <= building.Width * .5f + .01f && z <= front + .01f && roof > .2f,
                $"Mesh exceeds the lot or is empty at {(full ? "Full" : "Overview")} ({x:F2}, {z:F2}, roof {roof:F2}).");
            if (ParkCatalog.HasExpandedFootprint(building.Model))
                Expect(x >= building.Width * .5f - .151f && z >= front - .151f &&
                    (building.Width == 4 || planting > building.Width * .18f), "Park layout lost its base or outlying planting.");
            if (ParkCatalog.IsCulturalVenue(building.Model))
            {
                float expectedRoof = building.Width != 4 ? building.Height :
                    building.Model == BuildingModel.CityTheatre ? 2.88f : 3.14f;
                Expect(Mathf.Abs(roof - expectedRoof) < .02f,
                    $"Cultural venue roof is {roof:F2} m, expected {expectedRoof:F2} m.");
            }

            if (building.Access.IsValid)
            {
                var curbDelta = building.Access.RoadPoint - building.Position;
                var flatCurb = CityWorldV2.Flat(curbDelta);
                float curbZ = Vec2.Dot(flatCurb, localFront);
                float curbX = Vec2.Dot(flatCurb, localRight);
                int atLot = 0, atCurb = 0;
                float lotMinX = float.PositiveInfinity, lotMaxX = float.NegativeInfinity;
                float curbMinX = float.PositiveInfinity, curbMaxX = float.NegativeInfinity;
                for (int i = count; i < rendered.VertexCount; i++)
                {
                    var v = LocalVertex(rendered.VertexAt(i));
                    Expect(float.IsFinite(v.sqrMagnitude), "Submitted mesh contains nonfinite apron or foundation geometry.");
                    if (rendered.NormalAt(i).y <= .001f) continue;
                    if (AtLot(v))
                    {
                        atLot++;
                        lotMinX = Mathf.Min(lotMinX, v.x);
                        lotMaxX = Mathf.Max(lotMaxX, v.x);
                    }
                    if (AtCurb(v))
                    {
                        atCurb++;
                        curbMinX = Mathf.Min(curbMinX, v.x);
                        curbMaxX = Mathf.Max(curbMaxX, v.x);
                    }
                }
                Expect(atLot >= 2 && atCurb >= 2, $"Apron has a gap or floats at {(full ? "Full" : "Overview")}.");
                Expect(Mathf.Abs((lotMinX + lotMaxX) * .5f) <= .03f &&
                    Mathf.Abs((curbMinX + curbMaxX) * .5f - curbX) <= .03f,
                    $"Apron is offset from the frontage or curb access at {(full ? "Full" : "Overview")}.");
                Expect(HasConnectedApron(), $"Apron surface does not connect the lot to the curb at {(full ? "Full" : "Overview")}.");

                // Keep the lot and curb bands separate when the apron overlaps the threshold.
                bool AtLot(Vector3 v) => v.z >= Mathf.Min(front, curbZ) - .15f &&
                    v.z <= Mathf.Min(front + .015f, curbZ - .045f) && Mathf.Abs(v.y - .055f) <= .005f;
                bool AtCurb(Vector3 v) => Mathf.Abs(v.z - curbZ) <= .03f && Mathf.Abs(v.y - curbDelta.Y - .015f) <= .08f;

                bool HasConnectedApron()
                {
                    var remaining = new List<Vector3[]>();
                    var connected = new List<Vector3[]>();
                    for (int i = bodyMesh.TriangleCount; i < rendered.TriangleCount; i++)
                    {
                        rendered.GetTriangle(i, out var a, out var b, out var c);
                        if (Vector3.Cross(b - a, c - a).y <= .00001f) continue;
                        var triangle = new[] { LocalVertex(a), LocalVertex(b), LocalVertex(c) };
                        if (triangle.Count(AtLot) >= 2) connected.Add(triangle);
                        else remaining.Add(triangle);
                    }

                    for (int i = 0; i < connected.Count; i++)
                    {
                        var triangle = connected[i];
                        if (triangle.Count(AtCurb) >= 2) return true;
                        for (int j = remaining.Count - 1; j >= 0; j--)
                        {
                            var next = remaining[j];
                            if (!SharesEdge(triangle, next)) continue;
                            connected.Add(next);
                            remaining.RemoveAt(j);
                        }
                    }
                    return false;
                }

                static bool SharesEdge(Vector3[] first, Vector3[] second)
                {
                    // Match both endpoints separately while allowing duplicate vertices from adjacent faces.
                    const float matchDistanceSquared = 1e-6f;
                    for (int i = 0; i < first.Length; i++)
                    {
                        var a = first[i];
                        var b = first[(i + 1) % first.Length];
                        if ((a - b).sqrMagnitude <= 4 * matchDistanceSquared) continue;
                        for (int j = 0; j < second.Length; j++)
                        {
                            var c = second[j];
                            var d = second[(j + 1) % second.Length];
                            if ((c - d).sqrMagnitude <= 4 * matchDistanceSquared) continue;
                            if ((Match(a, c) && Match(b, d)) || (Match(a, d) && Match(b, c))) return true;
                        }
                    }
                    return false;

                    static bool Match(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= matchDistanceSquared;
                }
            }
            group.Details.Add(FormattableString.Invariant($"{(full ? "Full" : "Overview")} submitted {rendered.VertexCount} vertices, roof {roof:F2} m"));

            Vector3 LocalVertex(Vector3 v)
            {
                var horizontal = new Vec2(v.x, v.z);
                return new Vector3(Vec2.Dot(horizontal, localRight), v.y, Vec2.Dot(horizontal, localFront));
            }
        }
    }
}
#endif
