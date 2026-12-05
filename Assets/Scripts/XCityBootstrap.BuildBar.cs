using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;
using XButton = UnityEngine.UIElements.Button;
using XImage = UnityEngine.UIElements.Image;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private sealed class BuildOption
        {
            public readonly string Name;
            public readonly BuildTool Tool;
            public readonly BuildingModel Model;
            public readonly CityOverlayMode Overlay;
            public readonly bool WorldMap, DeepZoning;
            public readonly RoadType RoadType;
            public readonly byte HighwayLevel;

            public BuildOption(string name, BuildTool tool, BuildingModel model = BuildingModel.Default,
                CityOverlayMode overlay = CityOverlayMode.None, bool worldMap = false, RoadType roadType = RoadType.Street, bool deepZoning = false, byte highwayLevel = 0)
            {
                Name = name;
                Tool = tool;
                Model = model;
                Overlay = overlay;
                WorldMap = worldMap;
                DeepZoning = deepZoning;
                RoadType = roadType;
                HighwayLevel = highwayLevel;
            }

            public int UnlockPopulation => Tool == BuildTool.Road && RoadType == RoadType.Highway
                ? RoadCatalog.HighwayUnlock : BuildingCatalog.UnlockPopulation(Model);
        }

        private sealed class BuildCategory
        {
            public readonly string Name;
            public readonly Color Swatch;
            public readonly BuildOption[] Options;
            public readonly bool IsMap;
            public readonly string Icon;
            public readonly List<BuildCard> Cards = new List<BuildCard>();
            public BuildOption Pick;
            public XButton Tab;
            public VisualElement Content;
            public BuildGroup Group;
            public float ScrollOffset;

            public BuildCategory(string name, string icon, Color swatch, bool isMap, BuildOption[] options)
            {
                Name = name;
                Icon = icon;
                Swatch = swatch;
                IsMap = isMap;
                Options = options;
            }
        }

        private sealed class BuildGroup
        {
            public readonly string Name, Icon;
            public readonly Color Swatch;
            public readonly BuildCategory[] Categories;
            public BuildCategory Current;
            public UnityEngine.UIElements.Button DockItem;
            public VisualElement Tabs;

            public BuildGroup(string name, string icon, Color swatch, params BuildCategory[] categories)
            {
                Name = name;
                Icon = icon;
                Swatch = swatch;
                Categories = categories;
                Current = categories[0];
                foreach (BuildCategory category in categories) category.Group = this;
            }
        }

        private BuildGroup[] _buildGroups;
        private BuildCategory[] _buildCategories;
        private BuildCategory _overlayCategory;
        private BuildCategory _openBuildCategory;
        private bool _buildViewOnly;
        private bool ViewingMap => _buildViewOnly || _activeTool == BuildTool.Pan;
        private bool ToolControlsVisible => _openBuildCategory == null;
        private bool ToolReviewOpen => _reviewV2?.Open == true || _siteReviewV2?.Open == true ||
            _railReviewV2?.Open == true || _routeReviewV2?.Open == true || _roadEditV2?.Open == true;

        private bool LegacyBuildActionPanelOpen => PanelOpen(_zoneReviewV2) || PanelOpen(_buildPlacementV2) ||
            PanelOpen(_entityReviewV2) || PanelOpen(_demolitionPickerV2);

        private bool BuildActionPanelOpen => ToolReviewOpen || LegacyBuildActionPanelOpen;

        private static bool PanelOpen(GameObject panel) => panel != null && panel.activeSelf;
        private Glass _buildPicker;
        private ScrollView _buildPickerScroll;
        private int _buildUnlockTier = -1;
        private BuildTool _buildBarTool;
        private BuildingModel _buildBarModel;
        private bool _activeDeepZoning, _buildBarDeepZoning;
        private CityOverlayMode _buildBarOverlay;

        private RoadType _activeRoadType, _buildBarRoadType;

        private static BuildOption RoadOption(RoadType type) => new BuildOption(UiText.RoadName(type), BuildTool.Road, roadType: type);

        private static BuildOption ModelOption(BuildTool tool, BuildingModel model) =>
            new BuildOption(BuildingCatalog.Get(model).Name, tool, model);

        private static BuildCategory Category(string name, string icon, Color swatch, params BuildOption[] options) =>
            new BuildCategory(name, icon, swatch, false, options);

        private const float BuildCardWidth = 152f;
        private Label _buildPickerTitle;

        private static string OptionIcon(BuildOption option)
        {
            if (option.WorldMap) return UiIcon.Map;
            switch (option.Overlay)
            {
                case CityOverlayMode.Power: return UiIcon.Bolt;
                case CityOverlayMode.Services: return UiIcon.Shield;
                case CityOverlayMode.Education: return UiIcon.School;
                case CityOverlayMode.Age: return UiIcon.People;
                case CityOverlayMode.Environment: return UiIcon.Park;
                case CityOverlayMode.Happiness: return UiIcon.Smile;
                case CityOverlayMode.FarmSoil: return UiIcon.Park;
                case CityOverlayMode.ResidentialGrowth: return UiIcon.Home;
                case CityOverlayMode.LandValue: return UiIcon.Map;
                case CityOverlayMode.Garbage: return UiIcon.Recycling;
                case CityOverlayMode.PollutedWater:
                case CityOverlayMode.Water:
                case CityOverlayMode.Sewage: return UiIcon.Water;
                case CityOverlayMode.Traffic: return UiIcon.Road;
                case CityOverlayMode.PublicTransit: return UiIcon.Layers;
                case CityOverlayMode.District: return UiIcon.Map;
            }
            switch (option.Tool)
            {
                case BuildTool.Pan: return option.Name == UiText.View ? UiIcon.Pointer : UiIcon.Close;
                case BuildTool.Road: return option.RoadType == RoadType.Pedestrian ? UiIcon.People : UiIcon.Road;
                case BuildTool.Bridge:
                case BuildTool.Overpass:
                case BuildTool.AvenueOverpass: return UiIcon.Road;
                case BuildTool.District: return UiIcon.Map;
                case BuildTool.Sidewalk: return UiIcon.People;
                case BuildTool.RoadEdit:
                case BuildTool.TrafficLight:
                case BuildTool.BusRoute: return UiIcon.Road;
                case BuildTool.FerryRoute: return UiIcon.Boat;
                case BuildTool.MetroRoute: return UiIcon.Layers;
                case BuildTool.Rail:
                case BuildTool.DoubleRail:
                case BuildTool.RailFreightStation:
                case BuildTool.RailPassengerRoute:
                case BuildTool.RailFreightRoute: return UiIcon.Layers;
                case BuildTool.PowerPlant:
                case BuildTool.PowerLine: return UiIcon.Bolt;
                case BuildTool.WaterPipe: return UiIcon.Water;
                case BuildTool.Bulldoze: return UiIcon.Delete;
                case BuildTool.RaiseTerrain: return UiIcon.ExpandLess;
                case BuildTool.LowerTerrain: return UiIcon.ExpandMore;
                case BuildTool.LevelTerrain: return UiIcon.Layers;
                case BuildTool.SlopeTerrain: return UiIcon.Road;
                case BuildTool.SoftenTerrain: return UiIcon.Park;
            }
            if (option.Model == BuildingModel.Default)
            {
                if (option.Tool == BuildTool.Residential) return UiIcon.Home;
                if (option.Tool == BuildTool.Commercial) return UiIcon.Store;
                if (option.Tool == BuildTool.Industrial) return UiIcon.Factory;
            }
            return option.Model switch
            {
                BuildingModel.BusStop or BuildingModel.BusDepot or BuildingModel.ParkingLot => UiIcon.Road,
                BuildingModel.MetroStation or BuildingModel.RailStation => UiIcon.Layers,
                BuildingModel.Villa => UiIcon.Cottage,
                BuildingModel.Apartment => UiIcon.Apartment,
                BuildingModel.RowHouse or BuildingModel.TubeHouse => UiIcon.Home,
                BuildingModel.Office => UiIcon.Domain,
                BuildingModel.OfficeTower or BuildingModel.ShoppingMall => UiIcon.Business,
                BuildingModel.Market or BuildingModel.HighStreet or BuildingModel.NightMarket => UiIcon.Store,
                BuildingModel.Workshop => UiIcon.Construction,
                BuildingModel.Warehouse or BuildingModel.FarmWarehouse => UiIcon.Warehouse,
                BuildingModel.Factory or BuildingModel.RiceMill => UiIcon.Factory,
                BuildingModel.PolicePost or BuildingModel.PoliceStation or BuildingModel.ProvincialPolice => UiIcon.Police,
                BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital => UiIcon.Hospital,
                BuildingModel.FireStationSmall or BuildingModel.FireStation or BuildingModel.ProvincialFireStation => UiIcon.Fire,
                BuildingModel.ClockTower => UiIcon.Clock,
                BuildingModel.CityTheatre => UiIcon.Business,
                BuildingModel.HistoryMuseum => UiIcon.School,
                _ when ParkCatalog.IsPark(option.Model) => UiIcon.Park,
                BuildingModel.Harbor => UiIcon.Boat,
                BuildingModel.WaterPump or BuildingModel.LargeWaterPump => UiIcon.Water,
                BuildingModel.Landfill => UiIcon.Delete,
                BuildingModel.SewagePlant or BuildingModel.WastewaterWorks or BuildingModel.Incinerator or BuildingModel.RecyclingCentre => UiIcon.Recycling,
                _ => UiIcon.School
            };
        }

        private void SetupBuildBar()
        {
            _overlayCategory = new BuildCategory(UiText.BuildOverlays, UiIcon.Layers, UiTheme.MapTeal, true, new[]
                {
                    // Utilities first, then city services, then how people feel, then planning views.
                    new BuildOption(UiText.Power, BuildTool.Pan, overlay: CityOverlayMode.Power),
                    new BuildOption(UiText.WaterSupply, BuildTool.Pan, overlay: CityOverlayMode.Water),
                    new BuildOption(UiText.PollutedWaterOverlay, BuildTool.Pan, overlay: CityOverlayMode.PollutedWater),
                    new BuildOption(UiText.ResidentialGrowthMap, BuildTool.Pan, overlay: CityOverlayMode.ResidentialGrowth),
                    new BuildOption(UiText.Garbage, BuildTool.Pan, overlay: CityOverlayMode.Garbage),
                    new BuildOption(UiText.Traffic, BuildTool.Pan, overlay: CityOverlayMode.Traffic),
                    new BuildOption(UiText.PublicTransit, BuildTool.Pan, overlay: CityOverlayMode.PublicTransit),
                    new BuildOption(UiText.Services, BuildTool.Pan, overlay: CityOverlayMode.Services),
                    new BuildOption(UiText.Education, BuildTool.Pan, overlay: CityOverlayMode.Education),
                    new BuildOption(UiText.AgeOverlay, BuildTool.Pan, overlay: CityOverlayMode.Age),
                    new BuildOption(UiText.Happiness, BuildTool.Pan, overlay: CityOverlayMode.Happiness),
                    new BuildOption(UiText.LandValue, BuildTool.Pan, overlay: CityOverlayMode.LandValue),
                    new BuildOption(UiText.Environment, BuildTool.Pan, overlay: CityOverlayMode.Environment),
                    new BuildOption(UiText.District, BuildTool.Pan, overlay: CityOverlayMode.District),
                    new BuildOption(UiText.FarmSoils, BuildTool.Pan, overlay: CityOverlayMode.FarmSoil),
                    new BuildOption(UiText.WorldMap, BuildTool.Pan, worldMap: true),
                    new BuildOption(UiText.OverlayOff, BuildTool.Pan)
                });
            LoadBuildCardArtwork();
            _buildGroups = new[]
            {
                new BuildGroup(UiText.Traffic, UiIcon.Road, UiTheme.RoadGray,
                    Category(UiText.RoadTransport, UiIcon.Road, UiTheme.RoadGray,
                        RoadOption(RoadType.Street), RoadOption(RoadType.OneWay), RoadOption(RoadType.Boulevard),
                        RoadOption(RoadType.Avenue), RoadOption(RoadType.Pedestrian), RoadOption(RoadType.Highway),
                        ModelOption(BuildTool.CivicService, BuildingModel.ParkingLot)),
                    Category(UiText.BusTransit, UiIcon.Road, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.BusStop),
                        ModelOption(BuildTool.CivicService, BuildingModel.BusDepot),
                        new BuildOption(UiText.BusRoutes, BuildTool.BusRoute)),
                    Category(UiText.BuildRail, UiIcon.Layers, UiTheme.MapTeal,
                        new BuildOption(UiText.RailTrack, BuildTool.Rail),
                        ModelOption(BuildTool.CivicService, BuildingModel.RailStation),
                        new BuildOption(UiText.FreightRailStation, BuildTool.RailFreightStation, BuildingModel.RailStation),
                        new BuildOption(UiText.PassengerTrain, BuildTool.RailPassengerRoute),
                        new BuildOption(UiText.FreightTrain, BuildTool.RailFreightRoute)),
                    Category(UiText.BuildMetro, UiIcon.Layers, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.MetroStation),
                        new BuildOption(UiText.MetroRoutes, BuildTool.MetroRoute)),
                    Category(UiText.MarineTransport, UiIcon.Boat, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.CargoPort),
                        ModelOption(BuildTool.CivicService, BuildingModel.FerryTerminal),
                        ModelOption(BuildTool.CivicService, BuildingModel.Marina),
                        new BuildOption(UiText.FerryRoute, BuildTool.FerryRoute))),
                new BuildGroup(UiText.BuildingZones, UiIcon.Home, UiTheme.Residential,
                    Category(UiText.PaintZones, UiIcon.Home, UiTheme.Residential,
                        new BuildOption(UiText.Residential, BuildTool.Residential, deepZoning: true),
                        new BuildOption(UiText.Commercial, BuildTool.Commercial, deepZoning: true),
                        new BuildOption(UiText.Industrial, BuildTool.Industrial, deepZoning: true)),
                    Category(UiText.ManualModels, UiIcon.Apartment, UiTheme.Residential,
                        ModelOption(BuildTool.Residential, BuildingModel.TubeHouse),
                        ModelOption(BuildTool.Residential, BuildingModel.RowHouse),
                        ModelOption(BuildTool.Residential, BuildingModel.Villa),
                        ModelOption(BuildTool.Residential, BuildingModel.Apartment),
                        ModelOption(BuildTool.Commercial, BuildingModel.Market),
                        ModelOption(BuildTool.Commercial, BuildingModel.NightMarket),
                        ModelOption(BuildTool.Commercial, BuildingModel.HighStreet),
                        ModelOption(BuildTool.Commercial, BuildingModel.ShoppingMall),
                        ModelOption(BuildTool.Commercial, BuildingModel.Office),
                        ModelOption(BuildTool.Commercial, BuildingModel.OfficeTower),
                        ModelOption(BuildTool.Industrial, BuildingModel.Workshop),
                        ModelOption(BuildTool.Industrial, BuildingModel.Warehouse),
                        ModelOption(BuildTool.Industrial, BuildingModel.Factory)),
                    Category(UiText.Agriculture, UiIcon.Park, UiTheme.Residential,
                        ModelOption(BuildTool.CivicService, BuildingModel.RiceFarm),
                        ModelOption(BuildTool.CivicService, BuildingModel.VegetableFarm),
                        ModelOption(BuildTool.CivicService, BuildingModel.FarmWarehouse),
                        ModelOption(BuildTool.CivicService, BuildingModel.RiceMill)),
                    Category(UiText.District, UiIcon.Map, UiTheme.MapTeal, new BuildOption(UiText.District, BuildTool.District))),
                new BuildGroup(UiText.Utilities, UiIcon.Bolt, UiTheme.Utilities,
                    Category(UiText.Power, UiIcon.Bolt, UiTheme.Utilities,
                        ModelOption(BuildTool.PowerPlant, BuildingModel.DieselPlant),
                        ModelOption(BuildTool.PowerPlant, BuildingModel.CoalPlant),
                        ModelOption(BuildTool.PowerPlant, BuildingModel.FusionPlant),
                        ModelOption(BuildTool.PowerPlant, BuildingModel.WindPlant),
                        new BuildOption(UiText.PowerLine, BuildTool.PowerLine)),
                    Category(UiText.WaterAndSewage, UiIcon.Water, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.WaterPump),
                        ModelOption(BuildTool.CivicService, BuildingModel.LargeWaterPump),
                        ModelOption(BuildTool.CivicService, BuildingModel.WastewaterWorks),
                        new BuildOption(UiText.WaterPipe, BuildTool.WaterPipe)),
                    Category(UiText.Garbage, UiIcon.Recycling, UiTheme.Utilities,
                        ModelOption(BuildTool.CivicService, BuildingModel.Landfill),
                        ModelOption(BuildTool.CivicService, BuildingModel.Incinerator),
                        ModelOption(BuildTool.CivicService, BuildingModel.RecyclingCentre))),
                new BuildGroup(UiText.Services, UiIcon.Shield, UiTheme.Services,
                    Category(UiText.Education, UiIcon.School, UiTheme.Education,
                        ModelOption(BuildTool.School, BuildingModel.Preschool),
                        ModelOption(BuildTool.School, BuildingModel.PrimarySchool),
                        ModelOption(BuildTool.School, BuildingModel.HighSchool),
                        ModelOption(BuildTool.School, BuildingModel.University)),
                    Category(UiText.BuildHealth, UiIcon.Hospital, UiTheme.Services,
                        ModelOption(BuildTool.CivicService, BuildingModel.Clinic),
                        ModelOption(BuildTool.CivicService, BuildingModel.Hospital),
                        ModelOption(BuildTool.CivicService, BuildingModel.ProvincialHospital)),
                    Category(UiText.BuildPolice, UiIcon.Police, UiTheme.Services,
                        ModelOption(BuildTool.CivicService, BuildingModel.PolicePost),
                        ModelOption(BuildTool.CivicService, BuildingModel.PoliceStation),
                        ModelOption(BuildTool.CivicService, BuildingModel.ProvincialPolice)),
                    Category(UiText.BuildFire, UiIcon.Fire, UiTheme.Services,
                        ModelOption(BuildTool.CivicService, BuildingModel.FireStationSmall),
                        ModelOption(BuildTool.CivicService, BuildingModel.FireStation),
                        ModelOption(BuildTool.CivicService, BuildingModel.ProvincialFireStation))),
                new BuildGroup(UiText.Parks, UiIcon.Park, UiTheme.Residential,
                    Category(UiText.Parks, UiIcon.Park, UiTheme.Residential,
                        new BuildOption(UiText.Parks, BuildTool.CustomPark, BuildingModel.SmallPark),
                        new BuildOption(UiText.Plaza, BuildTool.CustomPlaza, BuildingModel.Plaza),
                        ModelOption(BuildTool.CivicService, BuildingModel.LargePark),
                        ModelOption(BuildTool.CivicService, BuildingModel.BotanicalGarden),
                        ModelOption(BuildTool.CivicService, BuildingModel.ClockTower),
                        ModelOption(BuildTool.CivicService, BuildingModel.CityTheatre),
                        ModelOption(BuildTool.CivicService, BuildingModel.HistoryMuseum))),
                new BuildGroup(UiText.Terraform, UiIcon.Layers, UiTheme.Residential,
                    Category(UiText.Terraform, UiIcon.Layers, UiTheme.Residential,
                        new BuildOption(UiText.RaiseTerrain, BuildTool.RaiseTerrain),
                        new BuildOption(UiText.LowerTerrain, BuildTool.LowerTerrain),
                        new BuildOption(UiText.LevelTerrain, BuildTool.LevelTerrain),
                        new BuildOption(UiText.SlopeTerrain, BuildTool.SlopeTerrain),
                        new BuildOption(UiText.SoftenTerrain, BuildTool.SoftenTerrain))),
            };
            var categories = new List<BuildCategory> { _overlayCategory };
            foreach (BuildGroup group in _buildGroups)
                categories.AddRange(group.Categories);
            _buildCategories = categories.ToArray();

            _buildPicker = XUi.Panel();
            _buildPicker.AddToClassList("x-picker");
            _buildPickerTitle = HudText("", XUi.Caption, "x-picker__title");
            _buildPicker.Add(_buildPickerTitle);
            _buildPickerScroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped
            };
            _buildPickerScroll.AddToClassList("x-picker__scroll");
            _buildPicker.Add(_buildPickerScroll);
            var pickerDock = HudBox("x-picker-dock");
            pickerDock.Add(_buildPicker);
            _hud.Add(pickerDock);

            foreach (BuildGroup group in _buildGroups)
            {
                if (group.Categories.Length <= 1) continue;
                group.Tabs = HudBox("x-picker__tabs");
                _buildPicker.Add(group.Tabs);
                foreach (BuildCategory category in group.Categories)
                {
                    category.Tab = XUi.IconButton(category.Icon, () => OpenBuildPicker(category));
                    category.Tab.tooltip = category.Name;
                    group.Tabs.Add(category.Tab);
                }
                SetShown(group.Tabs, false);
            }
            foreach (BuildCategory category in _buildCategories) CreateBuildCards(category);
            SetShown(_buildPicker, false);

            SetupDock();
            RefreshBuildBar();
        }

        private void CreateBuildCards(BuildCategory category)
        {
            category.Content = HudBox("x-picker__cards");
            foreach (BuildOption option in category.Options)
            {
                var root = HudBox("x-build-card");
                var card = XUi.Styled(new XButton(() => PickBuildOption(category, option)), "x-build-card__select");
                root.Add(card);
                category.Content.Add(root);

                var thumb = HudBox("x-build-card__thumb");
                var picture = new XImage { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleToFit };
                picture.AddToClassList("x-build-card__art");
                string icon = OptionIcon(option);
                var glyph = HudIcon(icon, "x-build-card__glyph");
                thumb.Add(picture);
                thumb.Add(glyph);
                card.Add(thumb);
                var title = HudText(option.Name, XUi.Caption, "x-build-card__name");
                var stats = BuildOptionStats(option, category.IsMap);
                var summary = BuildCardSummary(option, stats);
                var caption = HudText(summary, XUi.Secondary, "x-build-card__caption");
                var status = HudText("", XUi.Secondary, "x-build-card__lock");
                card.Add(title);
                card.Add(caption);
                card.Add(status);

                var still = ArtworkForOption(option);
                still.Show(picture);
                SetShown(glyph, still.Texture == null);
                if (option.Tool == BuildTool.RailFreightStation)
                {
                    var badge = FindBuildArt("tool/freight-station");
                    if (badge.Texture != null && badge.Texture != still.Texture)
                    {
                        var badgePicture = new XImage { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleToFit };
                        badgePicture.AddToClassList("x-build-card__badge");
                        badge.Show(badgePicture);
                        thumb.Add(badgePicture);
                    }
                }
                var entry = new BuildCard
                {
                    Root = root, Button = card, Title = title, Details = caption, Picture = picture, Glyph = glyph,
                    Lock = status, Still = still, Summary = summary,
                    UnlockText = option.UnlockPopulation == 0 ? "" : UiText.UnlockAt(option.UnlockPopulation),
                    Zone = option.Model == BuildingModel.Default ? option.Tool switch
                    {
                        BuildTool.Residential => CellType.Residential,
                        BuildTool.Commercial => CellType.Commercial,
                        BuildTool.Industrial => CellType.Industrial,
                        _ => CellType.Empty
                    } : CellType.Empty
                };
                category.Cards.Add(entry);
                if (stats.Length != 0 && !category.IsMap) CreateBuildCardDetails(entry, option, stats);
            }
        }

        private string BuildOptionStats(BuildOption option, bool isMap)
        {
            if (isMap) return "";
            if (option.Tool == BuildTool.WaterPipe) return UiText.UtilityLineUnitPrice(V2.UtilityLineKind.WaterPipe) + "\n" + UiText.RemoteConnection;
            if (option.Tool == BuildTool.PowerLine) return UiText.UtilityLineUnitPrice(V2.UtilityLineKind.PowerLine) + "\n" + UiText.RemoteConnection;
            if (IsCustomParkTool(option.Tool))
            {
                var kind = ParkCatalog.Get(option.Model);
                return UiText.Price(BuildingCatalog.Get(option.Model).Cost, false) + "\n" + UiText.Upkeep(kind.Upkeep) +
                    " · " + UiText.Radius(kind.Radius) + "\n" + UiText.ParkPlacementHint;
            }
            if (option.Tool == BuildTool.BusRoute) return UiText.BusRouteHint;
            if (option.Tool == BuildTool.MetroRoute)
                return UiText.MetroRouteHint + "\n" + UiText.LinearPrice(CityBuildRules.MetroTunnelCost);
            if (option.Tool == BuildTool.Rail) return UiText.LinearPrice(CityBuildRules.RailTileCost) + "\n" + UiText.RailTrackHint;
            if (option.Tool == BuildTool.DoubleRail) return UiText.LinearPrice(2 * CityBuildRules.RailTileCost) + "\n" + UiText.DoubleRailHint;
            if (option.Tool is BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute) return UiText.RailRouteHint;
            if (option.Tool == BuildTool.TrafficLight) return UiText.Price(CityBuildRules.TrafficLightCost, false);
            if (option.Model == BuildingModel.BusDepot)
                return UiText.Price(CityBuildRules.BusDepotCost, false) + "\n" +
                    UiText.Upkeep(CityBuildRules.BusDepotUpkeep) + " · " + UiText.DepotCapacity(CityBuildRules.BusDepotRouteCapacity);
            if (option.Model == BuildingModel.ParkingLot)
                return UiText.Price(CityBuildRules.ParkingLotCost, false) + "\n" +
                    UiText.Upkeep(CityBuildRules.ParkingLotUpkeep) + " · " + UiText.Radius(CityBuildRules.ParkingRadius);
            if (option.Model == BuildingModel.BusStop)
                return UiText.Price(CityBuildRules.BusStopCost, false) + "\n" + UiText.Radius(CityBuildRules.BusCatchment);
            if (option.Model == BuildingModel.MetroStation)
                return UiText.Price(CityBuildRules.MetroStationCost, false) + "\n" + UiText.Radius(CityBuildRules.MetroCatchment);
            if (option.Model == BuildingModel.RailStation)
                return UiText.Price(CityBuildRules.RailStationCost, false) + "\n" + UiText.RailStationHint;
            if (IsTerraformAction(option.Tool)) return UiText.TerraformPrice(CityBuildRules.TerraformCostPerLevel);
            if (option.Tool == BuildTool.Bridge)
                return UiText.BridgePrice(CityBuildRules.BridgeTileCost + RoadCatalog.UpgradeCost(RoadType.Street, _activeRoadType),
                    RoadCatalog.Cost(_activeRoadType)) + "\n" + UiText.Upkeep(RoadCatalog.Upkeep(_activeRoadType));
            if (option.Tool == BuildTool.Road)
                return UiText.LinearPrice(option.HighwayLevel == 0 ? RoadCatalog.Cost(option.RoadType) : CityBuildRules.ElevatedTileCost) + "\n" +
                    UiText.Upkeep(option.HighwayLevel == 0 ? RoadCatalog.Upkeep(option.RoadType) : CityBuildRules.ElevatedUpkeep) + "\n" + UiText.RoadCapacity(RoadCatalog.Capacity(option.RoadType));
            if (option.Tool == BuildTool.PowerPlant)
                return UiText.Price(option.Model == BuildingModel.Default ? CityBuildRules.PowerPlantCost : BuildingCatalog.Get(option.Model).Cost, false) +
                    "\n" + UiText.Upkeep(BuildingRules.PowerUpkeep(option.Model)) + "\n" + UiText.PowerSupply(BuildingRules.PowerCapacity(option.Model)) +
                    " · " + UiText.SchoolDimensions(BuildingCatalog.Footprint(option.Model)) +
                    (option.Model == BuildingModel.WindPlant ? "\n" + UiText.CleanPower + "\n" + UiText.WindCapacityNote : "");

            if (option.Model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump or BuildingModel.SewagePlant or BuildingModel.WastewaterWorks)
            {
                var source = new BuildingFacts { Type = CellType.CivicService, Model = option.Model };
                return UiText.Price(BuildingCatalog.Get(option.Model).Cost, false) + "\n" +
                    UiText.Upkeep(BuildingCatalog.ServiceUpkeep(option.Model)) + "\n" +
                    UiText.UtilityUsage(UtilityCatalog.Kind(source), UtilityCatalog.Capacity(source)) + " · " +
                    UiText.SchoolDimensions(BuildingCatalog.Footprint(option.Model));
            }

            if (GarbageCatalog.IsFacility(option.Model))
            {
                var facility = GarbageCatalog.Get(option.Model);
                return UiText.Price(facility.Cost, false) + "\n" + UiText.Upkeep(facility.Upkeep) + "\n" +
                    UiText.Radius(facility.Radius) + "\n" + UiText.GarbageCapacity(facility.Capacity) +
                    (option.Model == BuildingModel.RecyclingCentre ? "\n" + UiText.RecyclingPollution : "");
            }

            if (option.Model == BuildingModel.Default && IsZoneBuildTool(option.Tool))
                return UiText.Price(CityBuildRules.ZoneCost, true) + (option.DeepZoning ? "\n" + UiText.DeepZoneHint : "");

            var item = BuildingCatalog.Get(option.Model);
            var park = ParkCatalog.Get(option.Model);
            float radiusMeters = ParkCatalog.IsPark(option.Model) ? park.Radius * CityBuildRules.MetersPerCell :
                ServiceCatalog.Get(option.Model).Radius * V2.ServiceCoverageV2.CivicServiceMetersPerRadiusUnit;
            int baseUpkeep = BuildingCatalog.ServiceUpkeep(option.Model);
            int upkeep = baseUpkeep;
            if (ServiceCatalog.CivicTier(option.Model) != 0)
                return UiText.Price(item.Cost, false) + " · " + UiText.SchoolDimensions(BuildingCatalog.Footprint(option.Model)) +
                    "\n" + UiText.Upkeep(upkeep) + "\n" + UiText.RadiusMeters(radiusMeters);
            if (item.Type == CellType.Residential || item.Type == CellType.Commercial)
            {
                Density density = BuildingCatalog.DensityOf(option.Model);
                return UiText.Price(item.Cost, true) + "\n" +
                    UiText.DensityLine((int)density, BuildingCatalog.MinLandValue(density)) +
                    (option.Model == BuildingModel.NightMarket ? "\n" + UiText.NightMarketTax : "");
            }
            return UiText.Price(item.Cost, !BuildingCatalog.IsPublicService(item.Type)) + "\n" +
                UiText.Upkeep(upkeep) +
                (radiusMeters > 0 ? "\n" + (option.Model == BuildingModel.HistoryMuseum ? UiText.Education + " · " : "") + UiText.RadiusMeters(radiusMeters) : "") +
                (item.Seats > 0 ? "\n" + UiText.Seats(item.Seats) + " · " + UiText.SchoolDimensions(BuildingCatalog.Footprint(option.Model)) : "") +
                (park.Bonus > 0 ? "\n" + UiText.ParkHappiness(park.Bonus) : "");
        }

        private void ToggleBuildGroup(BuildGroup group)
        {
            if (_openBuildCategory?.Group == group) CloseBuildPicker();
            else OpenBuildPicker(group.Current);
        }

        private void ToggleBuildPicker(BuildCategory category)
        {
            if (_openBuildCategory == category) CloseBuildPicker();
            else OpenBuildPicker(category);
        }

        private void OpenBuildPicker(BuildCategory category)
        {
            if (_openBuildCategory == category) return;
            CloseBuildPicker();
            _openBuildCategory = category;
            ClearToolPlacement();
            if (SelectedOverlay != CityOverlayMode.None) ApplyMapOverlay(CityOverlayMode.None);
            BuildGroup group = category.Group;
            if (group != null)
            {
                group.Current = category;
                SetShown(group.Tabs, true);
                if (group.Tabs != null)
                    foreach (BuildCategory tab in group.Categories)
                        tab.Tab.EnableInClassList("x-picker__tab--selected", tab == category);
            }
            _buildPickerTitle.text = category.Name;
            _buildPickerScroll.Add(category.Content);
            SetShown(_buildPicker, true);
            FitBuildPicker();
            _buildPickerScroll.scrollOffset = Vector2.zero;
            category.Content.schedule.Execute(() =>
            {
                if (_openBuildCategory == category)
                    _buildPickerScroll.scrollOffset = new Vector2(BuildPickerLayout.ClampOffset(category.ScrollOffset,
                        category.Content.layout.width, _buildPickerScroll.contentViewport.layout.width), 0f);
            });
            RefreshBuildingStylePicker();
            _audio?.PlayPanel(true);
            UpdateBuildCategory(category);
            RefreshBuildDockState();
            RefreshHUD();
            HintOnBuildCategory(category);
        }

        private void FitBuildPicker()
        {
            if (_openBuildCategory == null) return;
            int tabCount = _openBuildCategory.Group?.Categories.Length ?? 1;
            float width = BuildPickerLayout.PanelWidth(float.MaxValue,
                _openBuildCategory.Options.Length * (BuildCardWidth + 8f) + 16f, tabCount);
            _buildPicker.style.width = width;
        }

        private void CloseBuildPicker()
        {
            if (_openBuildCategory == null) return;
            var category = _openBuildCategory;
            foreach (var card in category.Cards) card.NextFrame = 0f;
            category.ScrollOffset = _buildPickerScroll.scrollOffset.x;
            _openBuildCategory = null;
            SetShown(_buildPicker, false);
            _audio?.PlayPanel(false);
            category.Content.RemoveFromHierarchy();
            SetShown(category.Group?.Tabs, false);
            RefreshBuildingStylePicker();
            RefreshBuildDockState();
            RefreshHUD();
        }

        private void ToggleBuildView()
        {
            CloseBuildPicker();
            _buildViewOnly = _activeTool != BuildTool.Pan && !_buildViewOnly;
            if (!ViewingMap)
            {
                _inspectedCell = null;
                ClearFollow();
            }
            _isDragging = false;
            _activeFingerId = -1;
            _waitForTouchRelease = false;
            _pinchFirstId = _pinchSecondId = -1;
            StopCameraInertia();
            RefreshBuildDockState();
            RefreshHUD();
        }

        private void PickBuildOption(BuildCategory category, BuildOption option)
        {
            if (option.UnlockPopulation > BuildUnlockPopulation) return;
            CloseBuildPicker();
            if (option.WorldMap)
            {
                // The world map opens a modal and does not replace the remembered overlay.
                OpenWorldMap();
                return;
            }

            if (category.IsMap)
            {
                SetBuildBarOverlay(option.Overlay);
                return;
            }

            category.Pick = option;
            _activeBuildingModel = option.Model;
            _activeDeepZoning = option.DeepZoning || (_worldV2 != null && option.Model == BuildingModel.Default &&
                option.Tool is BuildTool.Commercial or BuildTool.Industrial);
            if (option.Tool == BuildTool.Road)
            {
                _activeRoadType = option.RoadType;
                _highwayLevel = option.HighwayLevel;
                if (_worldV2 != null) _liftV2 = 6 * option.HighwayLevel;
            }
            SelectTool(option.Tool);
            HintOnBuildCategory(category);
        }

        private void SetBuildBarOverlay(CityOverlayMode mode)
        {
            CancelGesture();
            if (_activeTool == BuildTool.District && mode != CityOverlayMode.District) SelectTool(BuildTool.Pan);
            if ((_activeTool is BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute) && mode == CityOverlayMode.PublicTransit) SelectTool(BuildTool.Pan);
            if (mode is CityOverlayMode.Traffic or CityOverlayMode.FarmSoil or CityOverlayMode.ResidentialGrowth && SelectedOverlay != mode && _activeTool != BuildTool.Pan)
                SelectTool(BuildTool.Pan);
            ApplyMapOverlay(mode);
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private CityOverlayMode SelectedOverlay => _worldV2.Overlay;

        private void ApplyMapOverlay(CityOverlayMode mode) => _worldV2.Overlay = mode;

        private void SelectTool(BuildTool tool)
        {
            if (_worldV2 != null) CancelWorldGestureV2();
            _buildViewOnly = false;
            ClearToolPlacement();
            if (tool != BuildTool.Pan) ClearFollow();
            if (tool == BuildTool.Pan) _activeBuildingModel = BuildingModel.Default;
            else if (BuildingCatalog.UnlockPopulation(_activeBuildingModel) > BuildUnlockPopulation)
            {
                _activeBuildingModel = BuildingModel.Default;
                if (tool == BuildTool.School || tool == BuildTool.CivicService) tool = BuildTool.Road;
            }
            _activeTool = _gestureToolV2 = tool;
            if (tool != BuildTool.Pan && SelectedOverlay != CityOverlayMode.None)
                ApplyMapOverlay(CityOverlayMode.None);
            if (!IsZoneBuildTool(tool)) _activeDeepZoning = false;
            _activeBuildingStyle = 0;
            _activeZoneLotSize = 1;
            _activeZoneLotDensity = Density.Low;
            CloseBuildPicker();
            RefreshBuildingStylePicker();
            _inspectedCell = null;
            _shoreWarningUntil = 0f;
            RefreshBuildDockState();
            RefreshHUD();
        }

        private void ClearToolPlacement()
        {
            _isDragging = false;
            _activeFingerId = -1;
            _waitForTouchRelease = false;
            _pinchFirstId = _pinchSecondId = -1;
            CloseRailPurchase();
            CancelWorldGestureV2();
        }

        private void RefreshBuildBar()
        {
            if (_buildCategories == null) return;
            int peak = BuildUnlockPopulation;
            int tier = 0;
            foreach (BuildCategory category in _buildCategories)
                foreach (BuildOption option in category.Options)
                    if (option.UnlockPopulation <= peak)
                        tier = Mathf.Max(tier, option.UnlockPopulation);

            CityOverlayMode overlay = SelectedOverlay;
            if (tier == _buildUnlockTier && _activeTool == _buildBarTool && _activeRoadType == _buildBarRoadType &&
                _activeBuildingModel == _buildBarModel && _activeDeepZoning == _buildBarDeepZoning && overlay == _buildBarOverlay)
            {
                UpdateLandmarkCards();
                return;
            }

            if (_buildUnlockTier >= 0 && tier > _buildUnlockTier)
            {
                var names = new List<string>();
                foreach (BuildCategory category in _buildCategories)
                    foreach (BuildOption option in category.Options)
                        if (option.UnlockPopulation > _buildUnlockTier && option.UnlockPopulation <= tier)
                            names.Add(option.Name);
                if (names.Count > 0)
                {
                    _audio?.PlayMilestone();
                    ShowToast(UiText.Unlocked(string.Join(", ", names)), UiTheme.Active, UiIcon.LockOpen);
                }
            }
            _buildUnlockTier = tier;
            _buildBarTool = _activeTool;
            _buildBarRoadType = _activeRoadType;
            _buildBarModel = _activeBuildingModel;
            _buildBarDeepZoning = _activeDeepZoning;
            _buildBarOverlay = overlay;
            RefreshBuildDockState();
            foreach (BuildCategory category in _buildCategories)
            {
                if (category.Pick == null || category.Pick.UnlockPopulation > peak)
                    foreach (BuildOption option in category.Options)
                        if (option.UnlockPopulation <= peak)
                        {
                            category.Pick = option;
                            break;
                        }
                UpdateBuildCategory(category);
            }
        }

        private void UpdateLandmarkCards()
        {
            foreach (BuildCategory category in _buildCategories)
                if (category.Name == UiText.Parks && (category == _openBuildCategory ||
                    (category.Pick != null && ParkCatalog.IsLandmark(category.Pick.Model))))
                    UpdateBuildCategory(category);
        }

        private void UpdateBuildCategory(BuildCategory category)
        {
            if (_openBuildCategory != category) return;
            for (int i = 0; i < category.Cards.Count; i++)
            {
                var card = category.Cards[i];
                BuildOption option = category.Options[i];
                bool unlocked = option.UnlockPopulation <= BuildUnlockPopulation;
                card.Button.SetEnabled(unlocked && !Shown(card.DetailPanel));
                bool chosen = category.IsMap ? !option.WorldMap && SelectedOverlay == option.Overlay :
                    !ViewingMap && (_activeTool == option.Tool || option.Tool == BuildTool.Rail && RailToolV2) &&
                    _activeBuildingModel == option.Model &&
                    _activeDeepZoning == option.DeepZoning &&
                    (option.Tool != BuildTool.Road || _activeRoadType == option.RoadType && _highwayLevel == option.HighwayLevel);
                chosen &= unlocked;
                card.Root.EnableInClassList("x-build-card--selected", chosen);
                card.Root.EnableInClassList("x-build-card--locked", !unlocked);
                card.Glyph.style.color = unlocked ? category.Swatch : StyleKeyword.Null;
                card.Lock.text = unlocked ? "" : card.UnlockText;
                card.Details.text = option.Tool == BuildTool.Bridge
                    ? BuildCardSummary(option, BuildOptionStats(option, false)) : card.Summary;
                RefreshCardGallery(card, option);
            }
        }

        private static RectTransform BuildRect(Transform parent, string name, Vector2 min, Vector2 max,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        private static Image BuildDecoration(Transform parent, string name, Vector2 min, Vector2 max,
            Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            Image image = BuildRect(parent, name, min, max, offsetMin, offsetMax).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Button BuildButton(Transform parent, string name, Vector2 min, Vector2 max,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = BuildRect(parent, name, min, max, offsetMin, offsetMax).gameObject;
            Image background = go.AddComponent<Image>();
            background.color = UiTheme.Button;
            Button button = go.AddComponent<Button>();
            button.targetGraphic = background;
            UiAudio.Wire(button);
            button.transition = Selectable.Transition.None;
            return button;
        }

        private static Text BuildLabel(Transform parent, string value, int fontSize, Vector2 min, Vector2 max,
            Vector2 offsetMin, Vector2 offsetMax, TextAnchor align = TextAnchor.MiddleCenter)
        {
            Text text = BuildRect(parent, "Label", min, max, offsetMin, offsetMax).gameObject.AddComponent<Text>();
            text.font = UiTheme.Font;
            text.fontSize = fontSize;
            text.color = UiTheme.Text;
            text.alignment = align;
            text.text = value;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Min(UiTheme.TinySize, fontSize - 3);
            text.resizeTextMaxSize = fontSize;
            return text;
        }
    }
}
