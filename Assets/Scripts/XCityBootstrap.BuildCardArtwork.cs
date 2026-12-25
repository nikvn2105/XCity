using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        [Serializable]
        private sealed class BuildArtIndex
        {
            public int version = 1;
            public int pageSize;
            public int tileSize;
            public int pages;
            public BuildArtEntry[] entries;
        }

        [Serializable]
        private struct BuildArtEntry
        {
            public string key;
            public int page, x, y, width, height;
        }

        [Serializable]
        private sealed class BuildIconIndex
        {
            public BuildArtEntry[] icons;
        }

        private readonly struct CardArt
        {
            public readonly Texture2D Texture;
            public readonly Rect Uv;
            public CardArt(Texture2D texture, BuildArtEntry entry)
            {
                Texture = texture;
                Uv = new Rect((entry.x + .5f) / texture.width, (entry.y + .5f) / texture.height,
                    (entry.width - 1f) / texture.width, (entry.height - 1f) / texture.height);
            }

            public void Show(Image picture)
            {
                bool changed = picture.image != Texture || picture.uv != Uv;
                picture.image = Texture;
                picture.uv = Uv;
                SetShown(picture, Texture != null);
                if (changed)
                    picture.MarkDirtyRepaint();
            }
        }

        private sealed class BuildCard
        {
            public VisualElement Root, DetailPanel;
            public Button Button;
            public Label Title, Details, Glyph, Lock;
            public Image Picture;
            public string Summary, UnlockText;
            public CardArt Still;
            public CellType Zone;
            public int Frame = -1, GalleryMask, GallerySize;
            public readonly List<CardArt> Frames = new List<CardArt>();
            public float NextFrame;
        }

        private readonly Dictionary<string, CardArt> _buildCardArt = new Dictionary<string, CardArt>();
        private readonly Dictionary<(CellType, Density, int), List<CardArt>> _buildZoneArt =
            new Dictionary<(CellType, Density, int), List<CardArt>>();

        private void LoadBuildCardArtwork()
        {
            const string path = "BuildCardArt/";
            TextAsset modelJson = Resources.Load<TextAsset>(path + "build-card-art");
            if (modelJson != null)
            {
                var index = JsonUtility.FromJson<BuildArtIndex>(modelJson.text);
                var pages = new Texture2D[index.pages];
                for (int i = 0; i < pages.Length; i++)
                    pages[i] = Resources.Load<Texture2D>(path + "build-card-art-" + i);
                foreach (var entry in index.entries ?? Array.Empty<BuildArtEntry>())
                {
                    if ((uint)entry.page >= pages.Length || pages[entry.page] == null) continue;
                    var art = new CardArt(pages[entry.page], entry);
                    _buildCardArt[entry.key] = art;
                    if (!entry.key.StartsWith("zone/", StringComparison.Ordinal)) continue;
                    string[] parts = entry.key.Split('/');
                    var key = ((CellType)int.Parse(parts[1]), (Density)int.Parse(parts[2]), int.Parse(parts[3]));
                    if (!_buildZoneArt.TryGetValue(key, out var frames))
                        _buildZoneArt.Add(key, frames = new List<CardArt>());
                    frames.Add(art);
                }
            }

            TextAsset iconJson = Resources.Load<TextAsset>(path + "build-tool-icons");
            Texture2D icons = Resources.Load<Texture2D>(path + "build-tool-icons");
            if (icons == null || iconJson == null) return;
            var iconIndex = JsonUtility.FromJson<BuildIconIndex>(iconJson.text);
            foreach (var entry in iconIndex.icons ?? Array.Empty<BuildArtEntry>())
                _buildCardArt[entry.key] = new CardArt(icons, entry);
        }

        private CardArt FindBuildArt(string key) =>
            key != null && _buildCardArt.TryGetValue(key, out var art) ? art : default;

        private CardArt ArtworkForOption(BuildOption option)
        {
            string key = option.Tool switch
            {
                BuildTool.Road => option.RoadType switch
                {
                    RoadType.OneWay => "tool/road-oneway",
                    RoadType.Highway => "tool/road-highway",
                    RoadType.Pedestrian => "tool/road-pedestrian",
                    _ => "tool/road-street"
                },
                BuildTool.Roundabout => "tool/road-roundabout",
                BuildTool.TrumpetInterchange => "tool/diamond-interchange",
                BuildTool.CloverleafInterchange => "tool/diamond-interchange",
                BuildTool.BusRoute => "tool/bus-route",
                BuildTool.Rail => "tool/rail-track",
                BuildTool.RailFreightStation => "tool/rail-freight-station",
                BuildTool.RailPassengerRoute => "tool/rail-passenger-route",
                BuildTool.RailFreightRoute => "tool/rail-freight-route",
                BuildTool.MetroTunnel => "tool/rail-track",
                BuildTool.MetroRoute => "tool/metro-route",
                BuildTool.FerryRoute => "tool/ferry-route",
                BuildTool.District => "tool/district",
                BuildTool.PowerLine => "tool/power-line",
                BuildTool.WaterPipe => "tool/water-pipe",
                BuildTool.RaiseTerrain => "tool/raise-terrain-3d",
                BuildTool.LowerTerrain => "tool/lower-terrain-3d",
                BuildTool.LevelTerrain => "tool/level-terrain-3d",
                BuildTool.SlopeTerrain => "tool/slope-terrain",
                BuildTool.SoftenTerrain => "tool/soften-terrain",
                BuildTool.WaterSource => "tool/water-source-3d",
                _ => null
            };
            var art = FindBuildArt(key);
            if (art.Texture != null) return art;
            if (option.Tool == BuildTool.RailFreightStation)
                return FindBuildArt("tool/freight-station");
            return option.Model == BuildingModel.Default ? default : FindBuildArt("model/" + (int)option.Model);
        }

        private static string BuildCardCapacityLine(BuildOption option)
        {
            if (option.Model == BuildingModel.Default) return "";
            var item = BuildingCatalog.Get(option.Model);
            var facts = new BuildingFacts { Type = item.Type, Model = option.Model, Level = 1 };
            var utilKind = UtilityCatalog.Kind(facts);
            if (utilKind == UtilityKind.Power)
                return UiText.BuildCardPowerOutput(UtilityCatalog.Capacity(facts));
            if (utilKind is UtilityKind.Water or UtilityKind.Sewage)
                return UiText.BuildCardWaterOutput(UtilityCatalog.Capacity(facts));
            if (GarbageCatalog.IsFacility(option.Model))
                return UiText.BuildCardGarbageOutput(GarbageCatalog.Get(option.Model).Capacity);
            if (item.Type == CellType.Residential)
            {
                int res = HousingRules.Capacity(facts);
                if (res > 0) return UiText.BuildCardResidents(res);
            }
            if (item.Seats > 0)
                return UiText.BuildCardStudents(item.Seats);
            if (option.Model == BuildingModel.BusDepot)
                return UiText.BuildCardDepotRoutes(CityBuildRules.BusDepotRouteCapacity);
            if (option.Model == BuildingModel.ParkingGarage)
                return UiText.ParkingGarageSpaces(CityBuildRules.ParkingGarageCapacity);
            if (option.Model == BuildingModel.Cemetery)
                return UiText.CemeteryCapacityStat(BuildingRules.CemeteryBaseCapacity);
            if (option.Model == BuildingModel.Crematorium)
                return UiText.CrematoriumCapacityStat(BuildingRules.CrematoriumDailyCapacity);
            if (option.Model == BuildingModel.ParkingLot)
                return UiText.BuildCardParkingRadius(CityBuildRules.ParkingRadius * CityBuildRules.MetersPerCell);
            if (option.Model == BuildingModel.BusStop)
                return UiText.BuildCardServiceRadius(CityBuildRules.BusCatchment * CityBuildRules.MetersPerCell, 0);
            if (option.Model == BuildingModel.MetroStation)
                return UiText.BuildCardServiceRadius(CityBuildRules.MetroCatchment * CityBuildRules.MetersPerCell, 0);
            if (ParkCatalog.IsPark(option.Model))
            {
                var park = ParkCatalog.Get(option.Model);
                return UiText.BuildCardParkSummary(park.Bonus, park.Radius);
            }
            float serviceRadius = ServiceCatalog.Get(option.Model).Radius;
            if (serviceRadius > 0f)
            {
                int vehicles = V2.CampusCatalog.TryGet(option.Model, out var campus) ? campus.BaseVehicles : 0;
                return UiText.BuildCardServiceRadius(serviceRadius, vehicles);
            }
            int jobs = ServiceCatalog.Jobs(facts);
            if (jobs > 0)
                return UiText.BuildCardJobs(jobs);
            return "";
        }

        private static string BuildCardSummary(BuildOption option, string details)
        {
            if (option.IsFolder)
            {
                var children = option.SubCategory.Options;
                if (children.Length > 0 && children[0].Tool == BuildTool.School)
                    return UiText.ManualGroupCount(children.Length) + "\n" + option.Hint;
                bool hasSubFolders = children.Length > 0 && children[0].IsFolder;
                string countLine = hasSubFolders
                    ? UiText.ManualSubgroupCount(option.SubCategory.Options.Length)
                    : UiText.ManualGroupCount(option.SubCategory.Options.Length);
                return UiText.ManualPlopMode + "\n" + countLine;
            }
            if (V2.SchoolCatalog.TryGet(option.Model, out var school))
                return UiText.Price(school.Cost, false) + "\n" + UiText.BuildCardStudents(school.Seats) +
                    "\n" + UiText.SchoolAges(school.Tier) + " · " + UiText.SchoolDescription(school.Rank);
            if (IsCustomParkTool(option.Tool)) return details;
            if (details.Length == 0) return "";
            int lineEnd = details.IndexOf('\n');
            string firstLine = lineEnd < 0 ? details : details.Substring(0, lineEnd);
            if (option.Model == BuildingModel.Default)
            {
                if (IsZoneBuildTool(option.Tool)) return UiText.AutoZoneMode + "\n" + firstLine;
                return firstLine;
            }

            int extra = firstLine.IndexOf(" · ", StringComparison.Ordinal);
            if (extra >= 0) firstLine = firstLine.Substring(0, extra);
            var footprint = V2.BuildingManagerV2.ManualDimensions(option.Model);
            string sizeLine = option.Model == BuildingModel.SewagePlant ? UiText.SewageSizes :
                UiText.BuildingCardSize(footprint.Width, footprint.Depth);
            string capacityLine = BuildCardCapacityLine(option);
            return capacityLine.Length > 0
                ? sizeLine + "\n" + capacityLine + "\n" + firstLine
                : sizeLine + "\n" + firstLine;
        }

        // A compact card shows its price on the picture and one short line under the name.
        private static string CompactCardPrice(BuildOption option, string stats)
        {
            if (option.IsFolder || stats.Length == 0 || IsZoneOption(option)) return "";
            int end = stats.IndexOf('\n');
            string line = end < 0 ? stats : stats.Substring(0, end);
            if (!line.StartsWith(UiText.PricePrefix, StringComparison.Ordinal)) return "";
            line = line.Substring(UiText.PricePrefix.Length);
            foreach (string tail in new[] { " · ", " mỗi " })
            {
                int cut = line.IndexOf(tail, StringComparison.Ordinal);
                if (cut >= 0) line = line.Substring(0, cut);
            }
            return line;
        }

        private static string CompactCardMeta(BuildOption option, string summary)
        {
            if (option.Model == BuildingModel.SewagePlant) return UiText.SewageSizes;
            if (IsZoneOption(option) && !string.IsNullOrEmpty(option.Hint)) return option.Hint;
            if (option.Tool == BuildTool.Road) return UiText.RoadCapacity(RoadCatalog.Capacity(option.RoadType));
            if (!option.IsFolder && option.Model != BuildingModel.Default)
            {
                if (!IsCustomParkTool(option.Tool) && V2.BuildingManagerV2.ExpandedSite(option.Model).Width > 0)
                {
                    var size = V2.BuildingManagerV2.ManualDimensions(option.Model);
                    return UiText.BuildingMetreDimensions((int)size.Width, (int)size.Depth);
                }
                string capacity = BuildCardCapacityLine(option);
                if (capacity.Length > 0) return capacity;
            }
            foreach (string line in summary.Split('\n'))
                if (line.Length > 0 && !line.StartsWith(UiText.PricePrefix, StringComparison.Ordinal)) return line;
            return "";
        }

        private static bool IsZoneOption(BuildOption option) =>
            !option.IsFolder && option.Model == BuildingModel.Default && IsZoneBuildTool(option.Tool);

        private static string BuildCardRichDetails(BuildOption option, string fallbackStats)
        {
            if (option.IsFolder) return fallbackStats;
            if (option.Model == BuildingModel.Default)
            {
                string req = IsZoneBuildTool(option.Tool) ? UiText.BuildDetailRequiresRoad : "";
                return req.Length == 0 ? fallbackStats : fallbackStats + "\n" + req;
            }

            var item = BuildingCatalog.Get(option.Model);
            var facts = new BuildingFacts { Type = item.Type, Model = option.Model, Level = 1 };
            var fp = V2.BuildingManagerV2.ManualDimensions(option.Model);
            var sb = new System.Text.StringBuilder(256);
            bool isSchool = V2.SchoolCatalog.TryGet(option.Model, out var school);

            sb.Append(option.Name);
            sb.Append('\n').Append(UiText.BuildDetailRole(UiText.InspectorBuildingType(item.Type)));
            if (isSchool) sb.Append('\n').Append(UiText.SchoolAges(school.Tier) + " · " + UiText.SchoolDescription(school.Rank));
            if (option.Model == BuildingModel.SewagePlant)
                sb.Append('\n').Append(UiText.SewageSizes);
            else if (!IsCustomParkTool(option.Tool))
                sb.Append('\n').Append(UiText.BuildingCardSize(fp.Width, fp.Depth, stacked: !BuildingCatalog.HasShoreUtilityPipes(option.Model)));

            sb.Append('\n').Append(UiText.Price(item.Cost, false));

            int baseUpkeep = item.Type == CellType.PowerPlant
                ? BuildingRules.PowerUpkeep(option.Model)
                : BuildingCatalog.ServiceUpkeep(option.Model);
            int upkeep = UtilityCatalog.Kind(facts) != UtilityKind.None
                ? UtilityCatalog.Upkeep(facts, baseUpkeep)
                : GarbageCatalog.IsFacility(option.Model)
                    ? GarbageCatalog.Get(option.Model).Upkeep
                    : ParkCatalog.IsPark(option.Model)
                        ? ParkCatalog.Get(option.Model).Upkeep
                        : baseUpkeep;
            if (upkeep > 0) sb.Append('\n').Append(UiText.Upkeep(upkeep));

            string cap = BuildCardCapacityLine(option);
            if (cap.Length > 0) sb.Append('\n').Append(cap);

            int powerDemand = UtilityCatalog.PowerDemandKw(facts, 12);
            if (powerDemand > 0) sb.Append('\n').Append(UiText.BuildDetailPowerDemand(powerDemand));
            int waterDemand = UtilityCatalog.WaterDemandM3h(facts, 12);
            if (waterDemand > 0) sb.Append('\n').Append(UiText.BuildDetailWaterDemand(waterDemand));

            if (isSchool) sb.Append('\n').Append(UiText.RadiusMeters(school.Radius));
            if (GarbageCatalog.IsFacility(option.Model))
                sb.Append('\n').Append(UiText.RadiusMeters(GarbageCatalog.Get(option.Model).RadiusMeters));

            if (item.Type == CellType.PowerPlant)
            {
                if (option.Model is BuildingModel.WindPlant or BuildingModel.FusionPlant)
                    sb.Append('\n').Append(UiText.CleanPower);
                else
                    sb.Append('\n').Append(UiText.BuildDetailPollutionAir(36));
                if (option.Model == BuildingModel.WindPlant)
                    sb.Append('\n').Append(UiText.WindCapacityNote);
            }
            else if (item.Type == CellType.Industrial)
            {
                sb.Append('\n').Append(UiText.BuildDetailPollutionAir(22));
                sb.Append('\n').Append(UiText.BuildDetailNoise(18));
            }
            else if (option.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks)
            {
                sb.Append('\n').Append(UiText.BuildDetailWaterPollution(10));
            }

            if (option.Model == BuildingModel.RecyclingCentre) sb.Append('\n').Append(UiText.RecyclingPollution);
            if (option.Model == BuildingModel.NightMarket) sb.Append('\n').Append(UiText.NightMarketTax);
            if (option.Model == BuildingModel.VnMegaUrban) sb.Append('\n').Append(UiText.VnMegaUrbanParkBonus);
            if (option.Model == BuildingModel.RailStation) sb.Append('\n').Append(UiText.RailStationHint);
            if (option.Model == BuildingModel.LargeRailStation) sb.Append('\n').Append(UiText.LargeRailStationHint);
            if (option.Model == BuildingModel.RegionalAirport) sb.Append('\n').Append(UiText.RegionalAirportHint);
            if (option.Model == BuildingModel.FestivalStage)
            {
                sb.Append('\n').Append(UiText.FestivalStageSchedule);
                sb.Append('\n').Append(UiText.FestivalStageNoise(ParkCatalog.FestivalStageNoiseRadius));
            }

            if (V2.BuildingManagerV2.NeedsShore(option.Model))
                sb.Append('\n').Append(UiText.BuildDetailRequiresShore);
            if (V2.BuildingManagerV2.NeedsRoad(option.Model))
                sb.Append('\n').Append(UiText.BuildDetailRequiresRoad);

            return sb.ToString();
        }

        private void CreateBuildCardDetails(BuildCard card, BuildOption option, string stats)
        {
            var panel = XUi.Styled(new VisualElement(), "x-build-card__details");
            card.Root.Add(panel);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("x-build-card__details-scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            var body = HudText("", XUi.Secondary, "x-build-card__caption");
            scroll.Add(body);
            panel.Add(scroll);
            SetShown(panel, false);
            card.DetailPanel = panel;
            string cachedRich = option.Model != BuildingModel.Default ? BuildCardRichDetails(option, stats) : null;
            var info = XUi.IconButton(UiIcon.Info, null);
            info.AddToClassList("x-build-card__info");
            info.clicked += () =>
            {
                bool open = !Shown(panel);
                if (open)
                {
                    if (cachedRich != null) body.text = cachedRich;
                    else
                    {
                        bool dynamicStats = option.Tool == BuildTool.Bridge ||
                            CityBuildRules.ServiceOf(option.Model) is BudgetService.Education or BudgetService.Health or BudgetService.Police or BudgetService.Fire;
                        string current = dynamicStats ? BuildOptionStats(option, false) : stats;
                        body.text = BuildCardRichDetails(option, current);
                    }
                }
                info.text = open ? UiIcon.Close : UiIcon.Info;
                SetShown(panel, open);
                card.Button.SetEnabled(!open && option.UnlockPopulation <= BuildUnlockPopulation);
            };
            card.Root.Add(info);
        }

        private const float CardSlideshowIntervalSeconds = 1f;

        private void PopulateCompositeCardSlideshow(BuildCard card, BuildOption option)
        {
            if (option.SlideshowModels == null || option.SlideshowModels.Length == 0) return;
            card.Frames.Clear();
            for (int i = 0; i < option.SlideshowModels.Length; i++)
            {
                int modelId = (int)option.SlideshowModels[i];
                var art = FindBuildArt("model/" + modelId);
                if (art.Texture != null) card.Frames.Add(art);
            }
            if (card.Frames.Count < 2 && option.SlideshowModels.Length == 1)
            {
                int modelId = (int)option.SlideshowModels[0];
                for (int variant = 1; variant <= 3; variant++)
                {
                    var art = FindBuildArt("model/" + modelId + "/" + variant);
                    if (art.Texture != null) card.Frames.Add(art);
                }
            }
            if (card.Frames.Count == 0 && card.Zone != CellType.Empty)
            {
                Density level = option.PresetZoneDensity ?? Density.Low;
                for (int lot = 1; lot <= 4; lot++)
                    if (_buildZoneArt.TryGetValue((card.Zone, level, lot), out var zoneFrames))
                        card.Frames.AddRange(zoneFrames);
            }
            if (card.Frames.Count > 0)
            {
                card.Frame = 0;
                card.Still = card.Frames[0];
                card.Still.Show(card.Picture);
                SetShown(card.Glyph, card.Still.Texture == null);
            }
        }

        private void RefreshCardGallery(BuildCard card, BuildOption option)
        {
            if (option.SlideshowModels != null && option.SlideshowModels.Length > 0) return;
            if (card.Zone == CellType.Empty) return;
            Density? density = card.Zone == CellType.Residential ? _residentialDensity :
                option.Tool == _activeTool && !option.DeepZoning && _activeBuildingModel == BuildingModel.Default
                    ? _activeZoneLotDensity : Density.Low;
            bool variableLot = option.DeepZoning || card.Zone == CellType.Residential;
            if (variableLot && card.Zone != CellType.Residential) density = null;
            int size = variableLot ? 0 : option.Tool == _activeTool && _activeBuildingModel == BuildingModel.Default
                ? _activeZoneLotSize : 1;
            int mask = 0;
            for (int i = 0; i <= (int)Density.High; i++)
            {
                var candidate = (Density)i;
                if (density.HasValue && density.Value != candidate) continue;
                if (card.Zone == CellType.Residential && BuildUnlockPopulation <
                    BuildingCatalog.UnlockPopulation(CityBuildRules.ResidentialDensityModel(candidate))) continue;
                mask |= 1 << i;
            }
            if (mask == card.GalleryMask && size == card.GallerySize) return;

            card.GalleryMask = mask;
            card.GallerySize = size;
            card.NextFrame = 0f;
            card.Frames.Clear();
            for (int i = 0; i <= (int)Density.High; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                if (variableLot)
                {
                    for (int lot = 1; lot <= 4; lot++) AddFrames((Density)i, lot);
                }
                else AddFrames((Density)i, size);
            }
            card.Frame = card.Frames.Count > 0 ? 0 : -1;
            (card.Frame < 0 ? card.Still : card.Frames[0]).Show(card.Picture);
            SetShown(card.Glyph, !Shown(card.Picture));

            void AddFrames(Density level, int width)
            {
                if (_buildZoneArt.TryGetValue((card.Zone, level, width), out var frames))
                    card.Frames.AddRange(frames);
            }
        }

        private void RotateBuildCardArtwork(float now)
        {
            var category = _openBuildCategory;
            if (category == null || !Shown(_buildPicker) || MainMenuOpen) return;
            Rect clip = _buildPickerScroll.contentViewport.worldBound;
            for (int i = 0; i < category.Cards.Count; i++)
            {
                BuildCard card = category.Cards[i];
                if (card.Frames.Count < 2 && card.Zone == CellType.Empty) continue;
                if (!card.Root.worldBound.Overlaps(clip) || Shown(card.DetailPanel))
                {
                    card.NextFrame = 0f;
                    continue;
                }
                if (card.Zone != CellType.Empty) RefreshCardGallery(card, category.Options[i]);
                if (card.Frames.Count < 2) continue;
                if (card.NextFrame == 0f)
                {
                    card.NextFrame = now + CardSlideshowIntervalSeconds;
                    continue;
                }
                if (now < card.NextFrame) continue;
                card.Frame = (card.Frame + 1) % card.Frames.Count;
                card.Frames[card.Frame].Show(card.Picture);
                card.NextFrame = now + CardSlideshowIntervalSeconds;
            }
        }
    }
}
