using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float BuildBarTop = 90f;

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
            public Button Tab;
            public RectTransform Content;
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
            public Button Button;
            public Image SelectionMark;
            public RectTransform Tabs;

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
        private Button _buildViewButton, _buildDemolishButton;
        private Image _buildViewMark;
        private Text _buildViewLabel;
        private bool _buildViewOnly;
        private bool ViewingMap => _buildViewOnly || _activeTool == BuildTool.Pan;
        private bool ToolControlsVisible => _openBuildCategory == null;
        private bool BuildActionPanelOpen => PanelOpen(_reviewV2) || PanelOpen(_siteReviewV2) ||
            PanelOpen(_railReviewV2) || PanelOpen(_zoneReviewV2) || PanelOpen(_buildPlacementV2) ||
            PanelOpen(_entityReviewV2) || PanelOpen(_routeReviewV2) || PanelOpen(_roadEditV2) ||
            PanelOpen(_demolitionPickerV2);

        private static bool PanelOpen(GameObject panel) => panel != null && panel.activeSelf;
        private ScrollRect _buildPicker;
        private RectTransform _buildBarRect, _buildBarContent;
        private int _buildUnlockTier = -1;
        private BuildTool _buildBarTool;
        private BuildingModel _buildBarModel;
        private bool _activeDeepZoning, _buildBarDeepZoning;
        private CityOverlayMode _buildBarOverlay;

        private RoadType _activeRoadType, _buildBarRoadType;

        private static BuildOption ElevatedHighwayOption(byte level) =>
            new BuildOption(UiText.ElevatedHighwayName(level), BuildTool.Road, roadType: RoadType.Highway, highwayLevel: level);

        private static BuildOption RoadOption(RoadType type) => new BuildOption(UiText.RoadName(type), BuildTool.Road, roadType: type);

        private static BuildOption ModelOption(BuildTool tool, BuildingModel model) =>
            new BuildOption(BuildingCatalog.Get(model).Name, tool, model);

        private static BuildCategory Category(string name, string icon, Color swatch, params BuildOption[] options) =>
            new BuildCategory(name, icon, swatch, false, options);

        private const float BuildSlotWidth = 112f;
        private const float BuildViewWidth = 128f;
        private const float BuildDockInset = 6f;
        private const float BuildPinnedLeftWidth = BuildViewWidth + 2f * BuildDockInset;
        private const float BuildPinnedRightWidth = BuildSlotWidth + BuildDockInset;
        private const float BuildSlotHeight = 52f;
        private const float BuildCardWidth = UiTheme.BuildingCardWidth;
        private const float BuildCardHeight = 190f;
        private const float BuildPickerHeight = BuildCardHeight + UiTheme.MinTouch + 22f;
        private const float BuildPickerBottom = 12f + BuildSlotHeight + 12f + UiTheme.SpaceSmall;
        private const float BuildPickerTabSpace = UiTheme.MinTouch + 12f;
        private RectTransform _buildPickerRect;
        private Text _buildPickerTitle;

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
                case BuildTool.Diamond:
                case BuildTool.UnifiedRamp:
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
                case BuildTool.RailYard:
                case BuildTool.PortYard:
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
                        RoadOption(RoadType.Street), RoadOption(RoadType.Avenue),
                        RoadOption(RoadType.OneWay), RoadOption(RoadType.Boulevard), RoadOption(RoadType.Pedestrian), RoadOption(RoadType.Highway),
                        ElevatedHighwayOption(1), ElevatedHighwayOption(2), ElevatedHighwayOption(3),
                        new BuildOption(UiText.Bridge, BuildTool.Bridge),
                        new BuildOption(UiText.Overpass, BuildTool.Overpass),
                        new BuildOption(UiText.DiamondName, BuildTool.Diamond),
                        new BuildOption(UiText.UnifiedRamp, BuildTool.UnifiedRamp),
                        new BuildOption(UiText.AvenueOverpass, BuildTool.AvenueOverpass),
                        new BuildOption(UiText.TrafficLight, BuildTool.TrafficLight),
                        new BuildOption(UiText.Sidewalk, BuildTool.Sidewalk),
                        new BuildOption(UiText.RoadEdit, BuildTool.RoadEdit),
                        ModelOption(BuildTool.CivicService, BuildingModel.ParkingLot)),
                    Category(UiText.BusTransit, UiIcon.Road, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.BusStop),
                        ModelOption(BuildTool.CivicService, BuildingModel.BusDepot),
                        new BuildOption(UiText.BusRoutes, BuildTool.BusRoute)),
                    Category(UiText.BuildRail, UiIcon.Layers, UiTheme.MapTeal,
                        new BuildOption(UiText.RailTrack, BuildTool.Rail),
                        new BuildOption(UiText.DoubleRailTrack, BuildTool.DoubleRail),
                        ModelOption(BuildTool.CivicService, BuildingModel.RailStation),
                        new BuildOption(UiText.FreightRailStation, BuildTool.RailFreightStation, BuildingModel.RailStation),
                        new BuildOption(UiText.RailYard, BuildTool.RailYard),
                        new BuildOption(UiText.PassengerTrain, BuildTool.RailPassengerRoute),
                        new BuildOption(UiText.FreightTrain, BuildTool.RailFreightRoute)),
                    Category(UiText.BuildMetro, UiIcon.Layers, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.MetroStation),
                        new BuildOption(UiText.MetroRoutes, BuildTool.MetroRoute)),
                    Category(UiText.MarineTransport, UiIcon.Boat, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.CargoPort),
                        new BuildOption(UiText.PortYard, BuildTool.PortYard),
                        ModelOption(BuildTool.CivicService, BuildingModel.FerryTerminal),
                        ModelOption(BuildTool.CivicService, BuildingModel.Marina),
                        new BuildOption(UiText.FerryRoute, BuildTool.FerryRoute))),
                new BuildGroup(UiText.BuildingZones, UiIcon.Home, UiTheme.Residential,
                    Category(UiText.Residential, UiIcon.Home, UiTheme.Residential,
                        new BuildOption(UiText.ResidentialBrush, BuildTool.Residential, deepZoning: true),
                        ModelOption(BuildTool.Residential, BuildingModel.TubeHouse),
                        ModelOption(BuildTool.Residential, BuildingModel.RowHouse),
                        ModelOption(BuildTool.Residential, BuildingModel.Villa),
                        ModelOption(BuildTool.Residential, BuildingModel.Apartment)),
                    Category(UiText.Commercial, UiIcon.Store, UiTheme.Commercial,
                        new BuildOption(UiText.GrowableZone, BuildTool.Commercial),
                        new BuildOption(UiText.DeepZoning, BuildTool.Commercial, deepZoning: true),
                        ModelOption(BuildTool.Commercial, BuildingModel.Market),
                        ModelOption(BuildTool.Commercial, BuildingModel.NightMarket),
                        ModelOption(BuildTool.Commercial, BuildingModel.HighStreet),
                        ModelOption(BuildTool.Commercial, BuildingModel.ShoppingMall),
                        ModelOption(BuildTool.Commercial, BuildingModel.Office),
                        ModelOption(BuildTool.Commercial, BuildingModel.OfficeTower)),
                    Category(UiText.Industrial, UiIcon.Factory, UiTheme.Industrial,
                        new BuildOption(UiText.GrowableZone, BuildTool.Industrial),
                        new BuildOption(UiText.DeepZoning, BuildTool.Industrial, deepZoning: true),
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
                    Category(UiText.BuildCleanWater, UiIcon.Water, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.WaterPump),
                        ModelOption(BuildTool.CivicService, BuildingModel.LargeWaterPump),
                        new BuildOption(UiText.WaterPipe, BuildTool.WaterPipe)),
                    Category(UiText.BuildWastewater, UiIcon.Water, UiTheme.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.WastewaterWorks)),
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
                        new BuildOption(UiText.CustomNeighborhoodPark, BuildTool.CustomPark, BuildingModel.SmallPark),
                        new BuildOption(UiText.CustomPlaza, BuildTool.CustomPlaza, BuildingModel.Plaza),
                        ModelOption(BuildTool.CivicService, BuildingModel.SmallPark),
                        ModelOption(BuildTool.CivicService, BuildingModel.Plaza),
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

            // A floating dock centred on the bottom edge; BuildBarTop stays the height it reserves.
            var bar = CreatePanel(_safeAreaRoot, "BuildBar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, Vector2.zero, UiTheme.Panel);
            var barRect = (RectTransform)bar.transform;
            barRect.pivot = new Vector2(0.5f, 0f);
            barRect.anchoredPosition = new Vector2(0f, 12f);
            barRect.sizeDelta = new Vector2(0f, BuildSlotHeight + 12f);
            UiTheme.Glass(bar.GetComponent<Image>());
            _buildBarRect = barRect;
            var pinned = BuildRect(bar.transform, "PinnedView", Vector2.zero, Vector2.up,
                new Vector2(BuildDockInset, BuildDockInset), new Vector2(BuildDockInset + BuildViewWidth, -BuildDockInset));
            _buildViewButton = CreateDockButton(pinned, UiIcon.Pointer, UiText.BuildView, UiTheme.TextSoft,
                ToggleBuildView, out _buildViewLabel);
            _buildViewMark = CreateUiSelectionMark(_buildViewButton);
            var pinnedDemolish = BuildRect(bar.transform, "PinnedDemolish", Vector2.right, Vector2.one,
                new Vector2(-BuildPinnedRightWidth, BuildDockInset), new Vector2(-BuildDockInset, -BuildDockInset));
            _buildDemolishButton = CreateDockButton(pinnedDemolish, UiIcon.Delete, UiText.Bulldoze, UiTheme.Demolish,
                () =>
                {
                    _activeBuildingModel = BuildingModel.Default;
                    SelectTool(BuildTool.Bulldoze);
                }, out _);

            // Only the six category buttons scroll.
            var dockViewport = BuildRect(bar.transform, "Viewport", Vector2.zero, Vector2.one,
                new Vector2(BuildPinnedLeftWidth, 0f), new Vector2(-BuildPinnedRightWidth, 0f));
            var dockScroll = dockViewport.gameObject.AddComponent<ScrollRect>();
            dockScroll.horizontal = true;
            dockScroll.vertical = false;
            dockScroll.movementType = ScrollRect.MovementType.Clamped;
            dockViewport.gameObject.AddComponent<Image>().color = Color.clear;
            dockViewport.gameObject.AddComponent<RectMask2D>();
            dockScroll.viewport = dockViewport;
            _buildBarContent = BuildRect(dockViewport, "Slots", Vector2.zero, Vector2.up, Vector2.zero, Vector2.zero);
            _buildBarContent.pivot = new Vector2(0f, .5f);
            dockScroll.content = _buildBarContent;
            var row = _buildBarContent.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(0, 6, 6, 6);
            row.spacing = UiTheme.SpaceSmall;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = true;
            _buildBarContent.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            var picker = CreatePanel(_safeAreaRoot, "BuildPicker", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, Vector2.zero, UiTheme.PanelSolid);
            _buildPickerRect = (RectTransform)picker.transform;
            _buildPickerRect.pivot = new Vector2(0.5f, 0f);
            _buildPickerRect.anchoredPosition = new Vector2(0f, BuildPickerBottom);
            UiTheme.Glass(picker.GetComponent<Image>());
            _buildPickerTitle = BuildLabel(picker.transform, "", UiTheme.SmallSize - 1, new Vector2(0, 1), Vector2.one,
                new Vector2(16, -34), new Vector2(-16, -8), TextAnchor.MiddleLeft);
            _buildPickerTitle.supportRichText = true;
            _buildPicker = picker.AddComponent<ScrollRect>();
            _buildPicker.horizontal = true;
            _buildPicker.vertical = false;
            _buildPicker.movementType = ScrollRect.MovementType.Clamped;
            var viewport = BuildRect(picker.transform, "Viewport", Vector2.zero, Vector2.one,
                new Vector2(UiTheme.SpaceSmall, UiTheme.SpaceSmall), new Vector2(-UiTheme.SpaceSmall, -BuildPickerTabSpace));
            viewport.gameObject.AddComponent<RectMask2D>();
            _buildPicker.viewport = viewport;

            foreach (BuildGroup group in _buildGroups)
            {
                var slot = BuildRect(_buildBarContent, "Group", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var slotSize = slot.gameObject.AddComponent<LayoutElement>();
                slotSize.minWidth = slotSize.preferredWidth = BuildSlotWidth;
                slotSize.minHeight = BuildSlotHeight;
                group.Button = CreateDockButton(slot, group.Icon, group.Name, group.Swatch,
                    () => ToggleBuildGroup(group), out _);
                string artwork = group.Name switch
                {
                    UiText.Traffic => "group/transport",
                    UiText.BuildingZones => "group/zoning",
                    UiText.Utilities => "group/utilities",
                    UiText.Services => "group/services",
                    UiText.Parks => "group/parks",
                    UiText.Terraform => "group/terrain",
                    _ => null
                };
                SetButtonArtwork(group.Button, FindBuildArt(artwork), 30f, dock: true);
                group.SelectionMark = CreateUiSelectionMark(group.Button);

                if (group.Categories.Length <= 1) continue;
                group.Tabs = BuildRect(picker.transform, "Tabs", Vector2.zero, Vector2.right,
                    new Vector2(UiTheme.SpaceMedium, UiTheme.SpaceSmall),
                    new Vector2(-UiTheme.SpaceMedium, UiTheme.MinTouch + UiTheme.SpaceSmall));
                var tabs = group.Tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
                tabs.spacing = UiTheme.SpaceSmall;
                tabs.childControlWidth = tabs.childControlHeight = true;
                tabs.childForceExpandWidth = tabs.childForceExpandHeight = true;
                foreach (BuildCategory category in group.Categories)
                    category.Tab = CreateUiIconButton(group.Tabs, category.Icon, category.Name,
                        () => OpenBuildPicker(category));
                group.Tabs.gameObject.SetActive(false);
            }
            foreach (BuildCategory category in _buildCategories) CreateBuildCards(viewport, category);
            picker.SetActive(false);

            RefreshBuildBar();
        }

        private readonly List<Text> _dockLabels = new List<Text>();
        private bool _compactDock;

        private Button CreateDockButton(Transform parent, string icon, string caption, Color swatch,
            UnityEngine.Events.UnityAction selected, out Text label)
        {
            var button = BuildButton(parent, "Choose", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiTheme.Round(button.image, UiTheme.HudButtonRadius, outline: false);
            Text glyph = BuildLabel(button.transform, icon, 24,
                new Vector2(0f, .42f), Vector2.one, Vector2.zero, new Vector2(0f, -UiTheme.SpaceSmall));
            glyph.font = UiTheme.IconFont;
            glyph.color = swatch;
            label = BuildLabel(button.transform, caption, Mathf.RoundToInt(UiTheme.SmallSize * .8f),
                Vector2.zero, new Vector2(1f, .44f), new Vector2(2f, 2f), new Vector2(-2f, 0f));
            label.fontStyle = FontStyle.Bold;
            _dockLabels.Add(label);
            button.onClick.AddListener(selected);
            return button;
        }

        // Called every frame; only touches the layout when the safe area or slot row changes size.
        private void FitBuildBar()
        {
            if (_buildBarRect == null) return;
            bool compact = BuildActionPanelOpen;
            if (compact != _compactDock)
            {
                _compactDock = compact;
                foreach (var group in _buildGroups)
                {
                    var size = group.Button.transform.parent.GetComponent<LayoutElement>();
                    size.minWidth = size.preferredWidth = compact ? UiTheme.MinTouch + 8 : BuildSlotWidth;
                    size.minHeight = compact ? UiTheme.MinTouch : BuildSlotHeight;
                }
                foreach (var label in _dockLabels)
                {
                    label.gameObject.SetActive(!compact);
                    var glyph = (RectTransform)label.transform.parent.GetChild(0);
                    glyph.anchorMin = new Vector2(0, compact ? 0 : .42f);
                    var picture = label.transform.parent.GetComponentInChildren<RawImage>();
                    if (picture != null) picture.rectTransform.anchorMin = picture.rectTransform.anchorMax =
                        new Vector2(.5f, compact ? .5f : .72f);
                }
                _buildBarRect.sizeDelta = new Vector2(_buildBarRect.sizeDelta.x, compact ? UiTheme.MinTouch + 12 : BuildSlotHeight + 12);
                _buildBarRect.anchoredPosition = new Vector2(0, compact ? 2 : 12);
            }
            float width = Mathf.Min(_buildBarContent.rect.width + BuildPinnedLeftWidth + BuildPinnedRightWidth,
                _safeAreaRoot.rect.width - 16f);
            if (Mathf.Abs(_buildBarRect.sizeDelta.x - width) > 0.5f)
                _buildBarRect.sizeDelta = new Vector2(width, _buildBarRect.sizeDelta.y);
        }

        private void CreateBuildCards(RectTransform viewport, BuildCategory category)
        {
            category.Content = BuildRect(viewport, "Cards", Vector2.zero, new Vector2(0, 1),
                Vector2.zero, Vector2.zero);
            category.Content.pivot = new Vector2(0, 0.5f);
            var row = category.Content.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 8;
            row.padding = new RectOffset(8, 8, 4, 6);
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = true;
            category.Content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit =
                ContentSizeFitter.FitMode.PreferredSize;

            foreach (BuildOption option in category.Options)
            {
                Button card = BuildButton(category.Content, "Card", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var size = card.gameObject.AddComponent<LayoutElement>();
                size.minWidth = size.preferredWidth = BuildCardWidth;
                size.minHeight = UiTheme.MinTouch;
                UiTheme.Round(card.image, 12f);
                Image ring = card.transform.Find("Outline").GetComponent<Image>();

                float inset = UiTheme.SpaceMedium;
                const float artHeight = 88f;
                var thumb = BuildDecoration(card.transform, "Thumb", Vector2.up, Vector2.one,
                    new Vector2(inset, -artHeight - inset), new Vector2(-inset, -inset), UiTheme.Inset);
                UiTheme.Round(thumb, UiTheme.ButtonRadius, outline: false);
                Vector2 artSize = new Vector2(artHeight, artHeight) - Vector2.one * (2f * UiTheme.SpaceSmall);
                var picture = CreateCardPicture(thumb.transform, Vector2.one * .5f, Vector2.one * .5f,
                    -.5f * artSize, .5f * artSize);
                string icon = OptionIcon(option);
                Text glyph = BuildLabel(thumb.transform, icon, 32, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                glyph.font = UiTheme.IconFont;
                glyph.resizeTextForBestFit = false;

                float titleTop = artHeight + inset;
                Text title = BuildLabel(card.transform, option.Name, UiTheme.SmallSize, Vector2.up, Vector2.one,
                    new Vector2(inset, -titleTop - 27f), new Vector2(-inset, -titleTop), TextAnchor.MiddleLeft);
                title.fontStyle = FontStyle.Bold;
                string stats = BuildOptionStats(option, category.IsMap);
                string summary = BuildCardSummary(option, stats);
                var caption = BuildLabel(card.transform, summary, UiTheme.TinySize, Vector2.up, Vector2.one,
                    new Vector2(inset, -titleTop - 63f), new Vector2(-inset, -titleTop - 27f), TextAnchor.UpperLeft);
                caption.color = UiTheme.TextSoft;
                var status = BuildLabel(card.transform, "", UiTheme.TinySize, Vector2.zero, Vector2.right,
                    new Vector2(inset, UiTheme.SpaceSmall), new Vector2(-inset, 26f), TextAnchor.MiddleLeft);
                status.color = UiTheme.Warning;

                var still = ArtworkForOption(option);
                still.Show(picture);
                glyph.enabled = !picture.enabled;
                if (option.Tool == BuildTool.RailFreightStation)
                {
                    var badge = FindBuildArt("tool/freight-station");
                    if (badge.Texture != null && badge.Texture != still.Texture)
                        badge.Show(CreateCardPicture(thumb.transform, Vector2.up, Vector2.up,
                            new Vector2(UiTheme.SpaceSmall, -32f), new Vector2(32f, -UiTheme.SpaceSmall)));
                }
                var entry = new BuildCard
                {
                    Button = card, Ring = ring, Title = title, Details = caption, Picture = picture, Glyph = glyph,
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
                if (stats.Length != 0 && !category.IsMap)
                    CreateBuildCardDetails(entry, option, thumb.rectTransform, stats);
                card.onClick.AddListener(() => PickBuildOption(category, option));
            }

            category.Content.gameObject.SetActive(false);
        }

        private string BuildOptionStats(BuildOption option, bool isMap)
        {
            if (isMap) return "";
            if (option.Tool == BuildTool.WaterPipe) return UiText.UtilityLineUnitPrice(V2.UtilityLineKind.WaterPipe);
            if (option.Tool == BuildTool.PowerLine) return UiText.UtilityLineUnitPrice(V2.UtilityLineKind.PowerLine);
            if (IsCustomParkTool(option.Tool))
            {
                var kind = ParkCatalog.Get(option.Model);
                return UiText.CustomParkUnitStats(kind.Cost, kind.Upkeep) + "\n" + UiText.Radius(kind.Radius);
            }
            if (option.Tool == BuildTool.BusRoute) return UiText.BusRouteHint;
            if (option.Tool == BuildTool.MetroRoute)
                return UiText.MetroRouteHint + "\n" + UiText.LinearPrice(CityBuildRules.MetroTunnelCost);
            if (option.Tool == BuildTool.Rail) return UiText.LinearPrice(CityBuildRules.RailTileCost) + "\n" + UiText.RailTrackHint;
            if (option.Tool == BuildTool.RailYard) return UiText.Price(CityBuildRules.RailYardCost, false) + "\n" + UiText.RailYardHint;
            if (option.Tool == BuildTool.PortYard) return UiText.Price(V2.TransitSystemV2.PortYardCost, false) + "\n" + UiText.PortYardHint;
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
                if (group.Tabs != null)
                {
                    group.Tabs.gameObject.SetActive(true);
                    foreach (BuildCategory tab in group.Categories)
                        StyleUiButton(tab.Tab, tab == category ? UiTheme.Selected : UiTheme.Button);
                }
            }
            bool hasTabs = group?.Tabs != null;
            _buildPickerTitle.gameObject.SetActive(!hasTabs);
            _buildPickerTitle.text = category.Name;
            _buildPicker.viewport.offsetMin = new Vector2(UiTheme.SpaceSmall, hasTabs ? BuildPickerTabSpace : UiTheme.SpaceSmall);
            _buildPicker.viewport.offsetMax = new Vector2(-UiTheme.SpaceSmall, hasTabs ? -UiTheme.SpaceSmall : -BuildPickerTabSpace);
            RefreshBuildingStylePicker();
            FitBuildPicker();
            category.Content.gameObject.SetActive(true);
            _buildPicker.transform.SetAsLastSibling();
            _buildPicker.content = category.Content;
            _buildPicker.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            _buildPicker.StopMovement();
            category.Content.anchoredPosition = new Vector2(-BuildPickerLayout.ClampOffset(category.ScrollOffset,
                category.Content.rect.width, _buildPicker.viewport.rect.width), 0f);
            _audio?.PlayPanel(true);
            UpdateBuildCategory(category);
            RefreshBuildDockState();
            RefreshHUD();
            HintOnBuildCategory(category);
        }

        private void FitBuildPicker()
        {
            if (_openBuildCategory == null) return;
            float safeWidth = _safeAreaRoot.rect.width;
            float width = BuildPickerLayout.PanelWidth(safeWidth - 16f - BuildPanelRightInset,
                _openBuildCategory.Options.Length * (BuildCardWidth + 8f) + 16f,
                _openBuildCategory.Group?.Categories.Length ?? 1);
            float center = Mathf.Min(0f, (safeWidth - width) * .5f - BuildPanelRightInset);
            _buildPickerRect.sizeDelta = new Vector2(width, BuildPickerHeight);
            _buildPickerRect.anchoredPosition = new Vector2(center, BuildPickerBottom);
        }

        private void CloseBuildPicker()
        {
            if (_openBuildCategory == null) return;
            var category = _openBuildCategory;
            foreach (var card in category.Cards) card.NextFrame = 0f;
            category.ScrollOffset = BuildPickerLayout.ClampOffset(-category.Content.anchoredPosition.x,
                category.Content.rect.width, _buildPicker.viewport.rect.width);
            _openBuildCategory = null;
            _buildPicker.StopMovement();
            _buildPicker.gameObject.SetActive(false);
            _audio?.PlayPanel(false);
            category.Content.gameObject.SetActive(false);
            if (category.Group?.Tabs != null) category.Group.Tabs.gameObject.SetActive(false);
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

        private void RefreshBuildDockState()
        {
            if (_buildGroups == null) return;
            _buildViewLabel.text = _buildViewOnly ? UiText.BuildResume : UiText.BuildView;
            _buildViewButton.image.color = ViewingMap ? UiTheme.Selected : UiTheme.HudInset;
            _buildViewMark.enabled = ViewingMap;
            _buildDemolishButton.image.color = !ViewingMap && _activeTool == BuildTool.Bulldoze
                ? UiTheme.Danger : UiTheme.Button;
            var activeGroup = _openBuildCategory?.Group;
            foreach (BuildGroup group in _buildGroups)
            {
                bool selected = group == activeGroup;
                group.Button.image.color = selected ? UiTheme.Selected : UiTheme.HudInset;
                group.SelectionMark.enabled = selected;
            }
            RefreshHudOverlayButton();
            if (_spotlightCategory != null) SetSpotlight(_spotlightCategory);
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
            _activeTool = tool;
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
            Color tint = category.Swatch;
            for (int i = 0; i < category.Cards.Count; i++)
            {
                var card = category.Cards[i];
                BuildOption option = category.Options[i];
                bool unlocked = option.UnlockPopulation <= BuildUnlockPopulation;
                card.Button.interactable = unlocked && (card.DetailPanel == null || !card.DetailPanel.activeSelf);
                bool chosen = category.IsMap ? !option.WorldMap && SelectedOverlay == option.Overlay :
                    !ViewingMap && _activeTool == option.Tool && _activeBuildingModel == option.Model &&
                    _activeDeepZoning == option.DeepZoning &&
                    (option.Tool != BuildTool.Road || _activeRoadType == option.RoadType && _highwayLevel == option.HighwayLevel);
                chosen &= unlocked;
                card.Button.image.color = chosen ? Color.Lerp(UiTheme.Inset, tint, .28f) : UiTheme.Button;
                card.Ring.color = chosen ? tint : UiTheme.Outline;
                card.Title.color = unlocked ? UiTheme.Text : UiTheme.TextMuted;
                card.Picture.color = unlocked ? Color.white : Color.Lerp(Color.white, UiTheme.TextMuted, .35f);
                card.Glyph.color = unlocked ? tint : UiTheme.TextMuted;
                card.Details.color = unlocked ? UiTheme.TextSoft : UiTheme.TextMuted;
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
