using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XButton = UnityEngine.UIElements.Button;
using XImage = UnityEngine.UIElements.Image;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private enum ExtraBuildBarTool
        {
            None,
            PropBrush,
            StandaloneQuay
        }

        private sealed class BuildOption
        {
            public readonly string Name;
            public readonly BuildTool Tool;
            public readonly BuildingModel Model;
            public readonly CityOverlayMode Overlay;
            public readonly bool WorldMap, DeepZoning;
            public readonly RoadType RoadType;
            public readonly byte HighwayLevel;
            public readonly Density? PresetZoneDensity;
            public readonly BuildCategory SubCategory;
            public readonly BuildingModel[] SlideshowModels;
            public readonly string Hint;
            public readonly string IconOverride;
            public readonly ExtraBuildBarTool ExtraTool;
            public readonly string GroupTitle;

            public bool IsFolder => SubCategory != null;

            public BuildOption(string name, BuildTool tool, BuildingModel model = BuildingModel.Default,
                CityOverlayMode overlay = CityOverlayMode.None, bool worldMap = false, RoadType roadType = RoadType.Street,
                bool deepZoning = false, byte highwayLevel = 0, Density? presetZoneDensity = null,
                BuildCategory subCategory = null, BuildingModel[] slideshowModels = null,
                string hint = null, string iconOverride = null, ExtraBuildBarTool extraTool = ExtraBuildBarTool.None,
                string groupTitle = null)
            {
                Name = name;
                Tool = tool;
                Model = model;
                Overlay = overlay;
                WorldMap = worldMap;
                DeepZoning = deepZoning;
                RoadType = roadType;
                HighwayLevel = highwayLevel;
                PresetZoneDensity = presetZoneDensity;
                SubCategory = subCategory;
                SlideshowModels = slideshowModels;
                Hint = hint;
                IconOverride = iconOverride;
                ExtraTool = extraTool;
                GroupTitle = groupTitle;
            }

            public int UnlockPopulation => IsFolder || ExtraTool != ExtraBuildBarTool.None ? 0 :
                (Tool == BuildTool.Road && RoadType == RoadType.Highway) ||
                Tool is BuildTool.TrumpetInterchange or BuildTool.CloverleafInterchange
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
            public BuildCategory Parent;
            public BuildCategory RootCategory;
            public string BreadcrumbTitle;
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
        private ExtraBuildBarTool _extraBuildTool;
        private ExtraBuildBarTool _buildBarExtraTool;
        private bool ViewingMap => _buildViewOnly || (_activeTool == BuildTool.Pan && _extraBuildTool == ExtraBuildBarTool.None);
        private bool ToolControlsVisible => _openBuildCategory == null;
        private bool ToolReviewOpen => _reviewV2?.Open == true || _siteReviewV2?.Open == true ||
            _railReviewV2?.Open == true || _routeReviewV2?.Open == true ||
            _zoneReviewV2?.Open == true || _buildPlacementV2?.Open == true || _entityReviewV2?.Open == true ||
            _interchangeReviewV2?.Open == true || _roundaboutReviewV2?.Open == true ||
            _waterSourceReviewV2?.Open == true;

        private bool BuildActionPanelOpen => ToolReviewOpen || _demolitionPickerV2 != null;

        private Glass _buildPicker;
        private XButton _overlayOffButton;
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
        private XButton _buildPickerBackButton;

        private static BuildOption AutoZoneOption(string name, BuildTool tool, Density density, string hint, params BuildingModel[] slideshowModels) =>
            new BuildOption(name, tool, deepZoning: true, presetZoneDensity: density, slideshowModels: slideshowModels, hint: hint);

        private static BuildOption FolderOption(string name, string icon, BuildCategory subCategory, string hint, params BuildingModel[] slideshowModels) =>
            new BuildOption(name, BuildTool.Pan, subCategory: subCategory, slideshowModels: slideshowModels, hint: hint, iconOverride: icon);

        private static BuildOption SchoolFolder(string name, BuildingModel standard, BuildingModel urban, BuildingModel modern) =>
            FolderOption(name, UiIcon.School,
                SubCategory(name, UiIcon.School, MapPresentationColors.Education,
                    ModelOption(BuildTool.School, standard),
                    ModelOption(BuildTool.School, urban),
                    ModelOption(BuildTool.School, modern)),
                UiText.SchoolFolderHint, standard, urban, modern);

        private static BuildCategory SubCategory(string name, string icon, Color swatch, params BuildOption[] options) =>
            new BuildCategory(name, icon, swatch, false, options);

        private static void RegisterSubCategories(BuildCategory parent, List<BuildCategory> all)
        {
            BuildCategory root = parent.RootCategory ?? parent;
            parent.RootCategory = root;
            for (int i = 0; i < parent.Options.Length; i++)
            {
                BuildCategory sub = parent.Options[i].SubCategory;
                if (sub == null) continue;
                sub.Parent = parent;
                sub.Group = parent.Group;
                sub.RootCategory = root;
                sub.BreadcrumbTitle = UiText.PickerBreadcrumb(parent.BreadcrumbTitle ?? parent.Name, sub.Name);
                all.Add(sub);
                RegisterSubCategories(sub, all);
            }
        }

        private bool IsDescendantActive(BuildCategory category)
        {
            if (category == null || ViewingMap) return false;
            for (int i = 0; i < category.Options.Length; i++)
            {
                BuildOption opt = category.Options[i];
                if (opt.IsFolder)
                {
                    if (IsDescendantActive(opt.SubCategory)) return true;
                }
                else if (IsOptionActive(opt))
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsOptionActive(BuildOption option)
        {
            if (option.IsFolder) return false;
            if (option.ExtraTool != ExtraBuildBarTool.None)
                return _extraBuildTool == option.ExtraTool;
            if (_extraBuildTool != ExtraBuildBarTool.None) return false;
            return (_activeTool == option.Tool || (option.Tool == BuildTool.Rail && (_activeTool is BuildTool.Rail or BuildTool.DoubleRail))) &&
                _activeBuildingModel == option.Model &&
                _activeDeepZoning == option.DeepZoning &&
                (!option.PresetZoneDensity.HasValue || FrontageZoneDensity == option.PresetZoneDensity) &&
                (option.Tool != BuildTool.Road || (_activeRoadType == option.RoadType && _highwayLevel == option.HighwayLevel));
        }

        private static string OptionIcon(BuildOption option)
        {
            if (!string.IsNullOrEmpty(option.IconOverride)) return option.IconOverride;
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
                case CityOverlayMode.PublicTransit:
                case CityOverlayMode.Underground: return UiIcon.Layers;
                case CityOverlayMode.District: return UiIcon.Map;
            }
            switch (option.Tool)
            {
                case BuildTool.Pan: return option.Name == UiText.View ? UiIcon.Pointer : UiIcon.Close;
                case BuildTool.Road: return option.RoadType == RoadType.Pedestrian ? UiIcon.People : UiIcon.Road;
                case BuildTool.Roundabout:
                case BuildTool.TrumpetInterchange:
                case BuildTool.CloverleafInterchange: return UiIcon.Road;
                case BuildTool.District: return UiIcon.Map;
                case BuildTool.School: return UiIcon.School;
                case BuildTool.Sidewalk: return UiIcon.People;
                case BuildTool.BusRoute: return UiIcon.Road;
                case BuildTool.FerryRoute: return UiIcon.Boat;
                case BuildTool.MetroRoute:
                case BuildTool.MetroTunnel: return UiIcon.Layers;
                case BuildTool.Rail:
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
                case BuildTool.WaterSource: return UiIcon.Water;
            }
            if (option.Model == BuildingModel.Default)
            {
                if (option.Tool == BuildTool.Residential) return option.PresetZoneDensity == Density.Low ? UiIcon.Cottage : option.PresetZoneDensity == Density.High ? UiIcon.Apartment : UiIcon.Home;
                if (option.Tool == BuildTool.Commercial) return UiIcon.Store;
                if (option.Tool == BuildTool.Industrial) return UiIcon.Factory;
            }
            return option.Model switch
            {
                BuildingModel.BusStop or BuildingModel.BusDepot or BuildingModel.ParkingLot or BuildingModel.ParkingGarage => UiIcon.Road,
                BuildingModel.MetroStation or BuildingModel.RailStation or BuildingModel.LargeRailStation => UiIcon.Layers,
                BuildingModel.RegionalAirport => UiIcon.Map,
                BuildingModel.Villa or BuildingModel.VnRuralHome or BuildingModel.VnVillaCompound => UiIcon.Cottage,
                BuildingModel.Apartment or BuildingModel.VnMiniApartment or BuildingModel.VnSocialHousing or
                    BuildingModel.VnMidriseCondo or BuildingModel.VnLuxuryCondo or BuildingModel.VnMegaUrban => UiIcon.Apartment,
                BuildingModel.RowHouse or BuildingModel.TubeHouse or BuildingModel.VnTownhouseRow => UiIcon.Home,
                BuildingModel.Office => UiIcon.Domain,
                BuildingModel.OfficeTower or BuildingModel.ShoppingMall or BuildingModel.VnShoppingPlaza or
                    BuildingModel.VnMegaMall or BuildingModel.VnGradeATower => UiIcon.Business,
                BuildingModel.Market or BuildingModel.HighStreet or BuildingModel.NightMarket or
                    BuildingModel.VnWholesaleMarket or BuildingModel.VnSupermarket or
                    BuildingModel.VnShophouseRow => UiIcon.Store,
                BuildingModel.Workshop => UiIcon.Construction,
                BuildingModel.Warehouse or BuildingModel.FarmWarehouse or BuildingModel.VnLogisticsCenter => UiIcon.Warehouse,
                BuildingModel.Factory or BuildingModel.RiceMill or BuildingModel.VnMechanicalPlant or
                    BuildingModel.VnGarmentFactory or BuildingModel.VnFoodFactory or
                    BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex => UiIcon.Factory,
                BuildingModel.PolicePost or BuildingModel.PoliceStation or BuildingModel.ProvincialPolice => UiIcon.Police,
                BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital => UiIcon.Hospital,
                BuildingModel.Cemetery => UiIcon.Park,
                BuildingModel.Crematorium => UiIcon.Domain,
                BuildingModel.FireStationSmall or BuildingModel.FireStation or BuildingModel.ProvincialFireStation => UiIcon.Fire,
                BuildingModel.EmergencyShelter => UiIcon.Shield,
                BuildingModel.ClockTower => UiIcon.Clock,
                BuildingModel.CityTheatre or BuildingModel.GrandOperaHouse => UiIcon.Business,
                BuildingModel.HistoryMuseum or BuildingModel.CityMuseum => UiIcon.School,
                BuildingModel.ObservationTower => UiIcon.Domain,
                BuildingModel.HeritageSquare => UiIcon.Bank,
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
            _overlayCategory = new BuildCategory(UiText.BuildOverlays, UiIcon.Layers, MapPresentationColors.MapTeal, true, new[]
                {
                    // Four clusters: infrastructure, traffic, the city's people, then regional maps.
                    // Water folds supply, sewage and polluted water into one view; the underground view opens
                    // by itself with the metro tools, and the pinned "off" button replaces the old last card.
                    new BuildOption(UiText.Power, BuildTool.Pan, overlay: CityOverlayMode.Power, groupTitle: UiText.OverlayGroupInfrastructure),
                    new BuildOption(UiText.WaterSupply, BuildTool.Pan, overlay: CityOverlayMode.Water),
                    new BuildOption(UiText.Garbage, BuildTool.Pan, overlay: CityOverlayMode.Garbage),
                    new BuildOption(UiText.Traffic, BuildTool.Pan, overlay: CityOverlayMode.Traffic, groupTitle: UiText.OverlayGroupTraffic),
                    new BuildOption(UiText.PublicTransit, BuildTool.Pan, overlay: CityOverlayMode.PublicTransit),
                    new BuildOption(UiText.Services, BuildTool.Pan, overlay: CityOverlayMode.Services, groupTitle: UiText.OverlayGroupCity),
                    new BuildOption(UiText.Education, BuildTool.Pan, overlay: CityOverlayMode.Education),
                    new BuildOption(UiText.AgeOverlay, BuildTool.Pan, overlay: CityOverlayMode.Age),
                    new BuildOption(UiText.Happiness, BuildTool.Pan, overlay: CityOverlayMode.Happiness),
                    new BuildOption(UiText.LandValue, BuildTool.Pan, overlay: CityOverlayMode.LandValue),
                    new BuildOption(UiText.Environment, BuildTool.Pan, overlay: CityOverlayMode.Environment),
                    new BuildOption(UiText.ResidentialGrowthMap, BuildTool.Pan, overlay: CityOverlayMode.ResidentialGrowth),
                    new BuildOption(UiText.District, BuildTool.Pan, overlay: CityOverlayMode.District, groupTitle: UiText.OverlayGroupRegion),
                    new BuildOption(UiText.FarmSoils, BuildTool.Pan, overlay: CityOverlayMode.FarmSoil),
                    new BuildOption(UiText.WorldMap, BuildTool.Pan, worldMap: true)
                });
            LoadBuildCardArtwork();
            _buildGroups = new[]
            {
                new BuildGroup(UiText.Traffic, UiIcon.Road, MapPresentationColors.RoadGray,
                    Category(UiText.RoadTransport, UiIcon.Road, MapPresentationColors.RoadGray,
                        RoadOption(RoadType.Street),
                        RoadOption(RoadType.OneWay),
                        RoadOption(RoadType.Highway),
                        RoadOption(RoadType.Pedestrian),
                        new BuildOption(UiText.Roundabout, BuildTool.Roundabout),
                        new BuildOption(UiText.TrumpetInterchange, BuildTool.TrumpetInterchange),
                        new BuildOption(UiText.CloverleafInterchange, BuildTool.CloverleafInterchange),
                        ModelOption(BuildTool.CivicService, BuildingModel.ParkingLot),
                        ModelOption(BuildTool.CivicService, BuildingModel.ParkingGarage)),
                    Category(UiText.BusTransit, UiIcon.Road, MapPresentationColors.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.BusStop),
                        ModelOption(BuildTool.CivicService, BuildingModel.BusDepot),
                        new BuildOption(UiText.BusRoutes, BuildTool.BusRoute)),
                    Category(UiText.BuildRail, UiIcon.Layers, MapPresentationColors.MapTeal,
                        new BuildOption(UiText.RailTrack, BuildTool.Rail),
                        ModelOption(BuildTool.CivicService, BuildingModel.RailStation),
                        ModelOption(BuildTool.CivicService, BuildingModel.LargeRailStation),
                        new BuildOption(UiText.PassengerTrain, BuildTool.RailPassengerRoute),
                        new BuildOption(UiText.FreightTrain, BuildTool.RailFreightRoute)),
                    Category(UiText.BuildMetro, UiIcon.Layers, MapPresentationColors.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.MetroStation),
                        new BuildOption(UiText.MetroTunnel, BuildTool.MetroTunnel),
                        new BuildOption(UiText.MetroRoutes, BuildTool.MetroRoute)),
                    Category(UiText.MarineTransport, UiIcon.Boat, MapPresentationColors.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.CargoPort),
                        ModelOption(BuildTool.CivicService, BuildingModel.FerryTerminal),
                        ModelOption(BuildTool.CivicService, BuildingModel.Marina),
                        new BuildOption(UiText.FerryRoute, BuildTool.FerryRoute)),
                    Category(UiText.AirTransport, UiIcon.Map, MapPresentationColors.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.RegionalAirport))),
                new BuildGroup(UiText.BuildingZones, UiIcon.Home, MapPresentationColors.Residential,
                    Category(UiText.Residential, UiIcon.Home, MapPresentationColors.Residential,
                        AutoZoneOption(UiText.ZoneAutomaticResidential, BuildTool.Residential, Density.AutomaticResidential,
                            UiText.ZoneAutomaticResidentialHint, BuildingModel.TubeHouse, BuildingModel.VnTownhouseRow,
                            BuildingModel.VnMiniApartment, BuildingModel.VnSocialHousing),
                        AutoZoneOption(UiText.ZoneTubeHouse, BuildTool.Residential, Density.Medium, UiText.ZoneTubeHouseHint,
                            BuildingModel.TubeHouse, BuildingModel.VnTownhouseRow),
                        AutoZoneOption(UiText.ZoneRuralHome, BuildTool.Residential, Density.Low, UiText.ZoneRuralHomeHint,
                            BuildingModel.VnRuralHome, BuildingModel.VnVillaCompound),
                        AutoZoneOption(UiText.ZoneUrbanApartment, BuildTool.Residential, Density.High, UiText.ZoneUrbanApartmentHint,
                            BuildingModel.VnMiniApartment, BuildingModel.VnSocialHousing, BuildingModel.VnMidriseCondo,
                            BuildingModel.VnLuxuryCondo, BuildingModel.VnMegaUrban),
                        FolderOption(UiText.ManualPlopMode, UiIcon.FolderOpen,
                            SubCategory(UiText.ManualPlopMode, UiIcon.FolderOpen, MapPresentationColors.Residential,
                                FolderOption(UiText.ManualResTownhouse, UiIcon.Home,
                                    SubCategory(UiText.ManualResTownhouse, UiIcon.Home, MapPresentationColors.Residential,
                                        ModelOption(BuildTool.Residential, BuildingModel.TubeHouse),
                                        ModelOption(BuildTool.Residential, BuildingModel.VnTownhouseRow)),
                                    UiText.ZoneTubeHouseHint,
                                    BuildingModel.TubeHouse, BuildingModel.VnTownhouseRow),
                                FolderOption(UiText.ManualResVilla, UiIcon.Cottage,
                                    SubCategory(UiText.ManualResVilla, UiIcon.Cottage, MapPresentationColors.Residential,
                                        ModelOption(BuildTool.Residential, BuildingModel.VnRuralHome),
                                        ModelOption(BuildTool.Residential, BuildingModel.VnVillaCompound)),
                                    UiText.ZoneRuralHomeHint,
                                    BuildingModel.VnRuralHome, BuildingModel.VnVillaCompound),
                                FolderOption(UiText.ManualResApartment, UiIcon.Apartment,
                                    SubCategory(UiText.ManualResApartment, UiIcon.Apartment, MapPresentationColors.Residential,
                                        ModelOption(BuildTool.Residential, BuildingModel.VnMiniApartment),
                                        ModelOption(BuildTool.Residential, BuildingModel.VnSocialHousing),
                                        ModelOption(BuildTool.Residential, BuildingModel.VnMidriseCondo),
                                        ModelOption(BuildTool.Residential, BuildingModel.VnLuxuryCondo),
                                        ModelOption(BuildTool.Residential, BuildingModel.VnMegaUrban)),
                                    UiText.ZoneUrbanApartmentHint,
                                    BuildingModel.VnMiniApartment, BuildingModel.VnSocialHousing, BuildingModel.VnMidriseCondo,
                                    BuildingModel.VnLuxuryCondo, BuildingModel.VnMegaUrban)),
                            UiText.ManualResidentialHint,
                            BuildingModel.TubeHouse, BuildingModel.VnRuralHome, BuildingModel.VnTownhouseRow,
                            BuildingModel.VnVillaCompound, BuildingModel.VnMidriseCondo, BuildingModel.VnMegaUrban)),
                    Category(UiText.Commercial, UiIcon.Store, MapPresentationColors.MapTeal,
                        AutoZoneOption(UiText.ZoneCommercialStreet, BuildTool.Commercial, Density.Low, UiText.ZoneCommercialStreetHint,
                            BuildingModel.NightMarket, BuildingModel.VnWholesaleMarket, BuildingModel.VnShophouseRow),
                        AutoZoneOption(UiText.ZoneCommercialPlaza, BuildTool.Commercial, Density.Medium, UiText.ZoneCommercialPlazaHint,
                            BuildingModel.VnSupermarket, BuildingModel.VnShoppingPlaza, BuildingModel.VnMegaMall),
                        AutoZoneOption(UiText.ZoneCommercialTower, BuildTool.Commercial, Density.High, UiText.ZoneCommercialTowerHint,
                            BuildingModel.VnGradeATower, BuildingModel.VnShoppingPlaza, BuildingModel.VnMegaMall),
                        FolderOption(UiText.ManualPlopMode, UiIcon.FolderOpen,
                            SubCategory(UiText.ManualPlopMode, UiIcon.FolderOpen, MapPresentationColors.MapTeal,
                                FolderOption(UiText.ManualComMarket, UiIcon.Store,
                                    SubCategory(UiText.ManualComMarket, UiIcon.Store, MapPresentationColors.MapTeal,
                                        ModelOption(BuildTool.Commercial, BuildingModel.NightMarket),
                                        ModelOption(BuildTool.Commercial, BuildingModel.VnWholesaleMarket),
                                        ModelOption(BuildTool.Commercial, BuildingModel.VnShophouseRow)),
                                    UiText.ZoneCommercialStreetHint,
                                    BuildingModel.NightMarket, BuildingModel.VnWholesaleMarket, BuildingModel.VnShophouseRow),
                                FolderOption(UiText.ManualComMall, UiIcon.Business,
                                    SubCategory(UiText.ManualComMall, UiIcon.Business, MapPresentationColors.MapTeal,
                                        ModelOption(BuildTool.Commercial, BuildingModel.VnSupermarket),
                                        ModelOption(BuildTool.Commercial, BuildingModel.VnShoppingPlaza),
                                        ModelOption(BuildTool.Commercial, BuildingModel.VnMegaMall)),
                                    UiText.ZoneCommercialPlazaHint,
                                    BuildingModel.VnSupermarket, BuildingModel.VnShoppingPlaza, BuildingModel.VnMegaMall),
                                FolderOption(UiText.ManualComOffice, UiIcon.Domain,
                                    SubCategory(UiText.ManualComOffice, UiIcon.Domain, MapPresentationColors.MapTeal,
                                        ModelOption(BuildTool.Commercial, BuildingModel.VnGradeATower)),
                                    UiText.ZoneCommercialTowerHint,
                                    BuildingModel.VnGradeATower)),
                            UiText.ManualCommercialHint,
                            BuildingModel.NightMarket, BuildingModel.VnWholesaleMarket, BuildingModel.VnSupermarket,
                            BuildingModel.VnShophouseRow, BuildingModel.VnShoppingPlaza, BuildingModel.VnMegaMall,
                            BuildingModel.VnGradeATower)),
                    Category(UiText.Industrial, UiIcon.Factory, MapPresentationColors.Utilities,
                        AutoZoneOption(UiText.ZoneIndustrialLight, BuildTool.Industrial, Density.Low, UiText.ZoneIndustrialLightHint,
                            BuildingModel.Workshop, BuildingModel.Factory, BuildingModel.Warehouse),
                        AutoZoneOption(UiText.ZoneIndustrialMedium, BuildTool.Industrial, Density.Medium, UiText.ZoneIndustrialMediumHint,
                            BuildingModel.VnMechanicalPlant, BuildingModel.VnGarmentFactory, BuildingModel.VnLogisticsCenter),
                        AutoZoneOption(UiText.ZoneIndustrialHeavy, BuildTool.Industrial, Density.High, UiText.ZoneIndustrialHeavyHint,
                            BuildingModel.VnFoodFactory, BuildingModel.VnElectronicsPlant, BuildingModel.VnIndustrialComplex),
                        FolderOption(UiText.ManualPlopMode, UiIcon.FolderOpen,
                            SubCategory(UiText.ManualPlopMode, UiIcon.FolderOpen, MapPresentationColors.Utilities,
                                FolderOption(UiText.ManualIndWorkshop, UiIcon.Warehouse,
                                    SubCategory(UiText.ManualIndWorkshop, UiIcon.Warehouse, MapPresentationColors.Utilities,
                                        ModelOption(BuildTool.Industrial, BuildingModel.VnMechanicalPlant),
                                        ModelOption(BuildTool.Industrial, BuildingModel.VnGarmentFactory),
                                        ModelOption(BuildTool.Industrial, BuildingModel.VnLogisticsCenter)),
                                    UiText.ZoneIndustrialMediumHint,
                                    BuildingModel.VnMechanicalPlant, BuildingModel.VnGarmentFactory, BuildingModel.VnLogisticsCenter),
                                FolderOption(UiText.ManualIndFactory, UiIcon.Factory,
                                    SubCategory(UiText.ManualIndFactory, UiIcon.Factory, MapPresentationColors.Utilities,
                                        ModelOption(BuildTool.Industrial, BuildingModel.VnFoodFactory),
                                        ModelOption(BuildTool.Industrial, BuildingModel.VnElectronicsPlant)),
                                    UiText.ZoneIndustrialHeavyHint,
                                    BuildingModel.VnFoodFactory, BuildingModel.VnElectronicsPlant),
                                FolderOption(UiText.ManualIndComplex, UiIcon.Factory,
                                    SubCategory(UiText.ManualIndComplex, UiIcon.Factory, MapPresentationColors.Utilities,
                                        ModelOption(BuildTool.Industrial, BuildingModel.VnIndustrialComplex)),
                                    UiText.ZoneIndustrialHeavyHint,
                                    BuildingModel.VnIndustrialComplex),
                                FolderOption(UiText.ManualIndAgri, UiIcon.Park,
                                    SubCategory(UiText.ManualIndAgri, UiIcon.Park, MapPresentationColors.Utilities,
                                        ModelOption(BuildTool.CivicService, BuildingModel.RiceFarm),
                                        ModelOption(BuildTool.CivicService, BuildingModel.VegetableFarm),
                                        ModelOption(BuildTool.CivicService, BuildingModel.FarmWarehouse),
                                        ModelOption(BuildTool.CivicService, BuildingModel.RiceMill)),
                                    UiText.FarmSoils,
                                    BuildingModel.RiceFarm, BuildingModel.VegetableFarm, BuildingModel.FarmWarehouse, BuildingModel.RiceMill)),
                            UiText.ManualIndustrialHint,
                            BuildingModel.VnMechanicalPlant, BuildingModel.VnGarmentFactory, BuildingModel.VnLogisticsCenter,
                            BuildingModel.VnFoodFactory, BuildingModel.VnElectronicsPlant, BuildingModel.VnIndustrialComplex,
                            BuildingModel.RiceFarm, BuildingModel.RiceMill)),
                    Category(UiText.District, UiIcon.Map, MapPresentationColors.MapTeal, new BuildOption(UiText.District, BuildTool.District))),
                new BuildGroup(UiText.Utilities, UiIcon.Bolt, MapPresentationColors.Utilities,
                    Category(UiText.Power, UiIcon.Bolt, MapPresentationColors.Utilities,
                        ModelOption(BuildTool.PowerPlant, BuildingModel.DieselPlant),
                        ModelOption(BuildTool.PowerPlant, BuildingModel.CoalPlant),
                        ModelOption(BuildTool.PowerPlant, BuildingModel.FusionPlant),
                        ModelOption(BuildTool.PowerPlant, BuildingModel.WindPlant),
                        new BuildOption(UiText.PowerLine, BuildTool.PowerLine)),
                    Category(UiText.WaterAndSewage, UiIcon.Water, MapPresentationColors.MapTeal,
                        ModelOption(BuildTool.CivicService, BuildingModel.WaterPump),
                        ModelOption(BuildTool.CivicService, BuildingModel.LargeWaterPump),
                        ModelOption(BuildTool.CivicService, BuildingModel.WastewaterWorks),
                        new BuildOption(UiText.WaterPipe, BuildTool.WaterPipe)),
                    Category(UiText.Garbage, UiIcon.Recycling, MapPresentationColors.Utilities,
                        ModelOption(BuildTool.CivicService, BuildingModel.Landfill),
                        ModelOption(BuildTool.CivicService, BuildingModel.Incinerator),
                        ModelOption(BuildTool.CivicService, BuildingModel.RecyclingCentre))),
                new BuildGroup(UiText.Services, UiIcon.Shield, MapPresentationColors.Services,
                    Category(UiText.Education, UiIcon.School, MapPresentationColors.Education,
                        SchoolFolder(UiText.PreschoolLevel, BuildingModel.Preschool,
                            BuildingModel.UrbanPreschool, BuildingModel.ModernPreschool),
                        SchoolFolder(UiText.PrimarySchoolLevel, BuildingModel.PrimarySchool,
                            BuildingModel.UrbanPrimarySchool, BuildingModel.ModernPrimarySchool),
                        SchoolFolder(UiText.HighSchoolLevel, BuildingModel.HighSchool,
                            BuildingModel.UrbanHighSchool, BuildingModel.ModernHighSchool),
                        SchoolFolder(UiText.UniversityLevel, BuildingModel.University,
                            BuildingModel.UrbanUniversity, BuildingModel.ModernUniversity)),
                    Category(UiText.BuildHealth, UiIcon.Hospital, MapPresentationColors.Services,
                        ModelOption(BuildTool.CivicService, BuildingModel.Clinic),
                        ModelOption(BuildTool.CivicService, BuildingModel.Hospital),
                        ModelOption(BuildTool.CivicService, BuildingModel.ProvincialHospital)),
                    Category(UiText.BuildPolice, UiIcon.Police, MapPresentationColors.Services,
                        ModelOption(BuildTool.CivicService, BuildingModel.PolicePost),
                        ModelOption(BuildTool.CivicService, BuildingModel.PoliceStation),
                        ModelOption(BuildTool.CivicService, BuildingModel.ProvincialPolice)),
                    Category(UiText.BuildFire, UiIcon.Fire, MapPresentationColors.Services,
                        ModelOption(BuildTool.CivicService, BuildingModel.FireStationSmall),
                        ModelOption(BuildTool.CivicService, BuildingModel.FireStation),
                        ModelOption(BuildTool.CivicService, BuildingModel.ProvincialFireStation),
                        ModelOption(BuildTool.CivicService, BuildingModel.EmergencyShelter)),
                    Category(UiText.BuildDeathcare, UiIcon.Park, MapPresentationColors.Services,
                        ModelOption(BuildTool.CivicService, BuildingModel.Cemetery),
                        ModelOption(BuildTool.CivicService, BuildingModel.Crematorium))),
                new BuildGroup(UiText.Parks, UiIcon.Park, MapPresentationColors.Residential,
                    Category(UiText.Parks, UiIcon.Park, MapPresentationColors.Residential,
                        new BuildOption(UiText.CustomPark, BuildTool.CustomPark, BuildingModel.SmallPark),
                        new BuildOption(UiText.Plaza, BuildTool.CustomPlaza, BuildingModel.Plaza),
                        new BuildOption(UiText.PropBrushTitle, BuildTool.Pan, iconOverride: UiIcon.Park,
                            hint: UiText.PropBrushHint, extraTool: ExtraBuildBarTool.PropBrush),
                        ModelOption(BuildTool.CivicService, BuildingModel.LargePark),
                        ModelOption(BuildTool.CivicService, BuildingModel.BotanicalGarden),
                        ModelOption(BuildTool.CivicService, BuildingModel.ClockTower),
                        ModelOption(BuildTool.CivicService, BuildingModel.CityTheatre),
                        ModelOption(BuildTool.CivicService, BuildingModel.HistoryMuseum)),
                    Category(UiText.Landmarks, UiIcon.Bank, MapPresentationColors.Residential,
                        ModelOption(BuildTool.CivicService, BuildingModel.HeritageSquare),
                        ModelOption(BuildTool.CivicService, BuildingModel.CityMuseum),
                        ModelOption(BuildTool.CivicService, BuildingModel.GrandOperaHouse),
                        ModelOption(BuildTool.CivicService, BuildingModel.ObservationTower))),
                new BuildGroup(UiText.Terraform, UiIcon.Layers, MapPresentationColors.Residential,
                    Category(UiText.Terraform, UiIcon.Layers, MapPresentationColors.Residential,
                        new BuildOption(UiText.RaiseTerrain, BuildTool.RaiseTerrain),
                        new BuildOption(UiText.LowerTerrain, BuildTool.LowerTerrain),
                        new BuildOption(UiText.LevelTerrain, BuildTool.LevelTerrain),
                        new BuildOption(UiText.SlopeTerrain, BuildTool.SlopeTerrain),
                        new BuildOption(UiText.SoftenTerrain, BuildTool.SoftenTerrain),
                        new BuildOption(UiText.WaterSource, BuildTool.WaterSource),
                        new BuildOption(UiText.WaterfrontQuayTitle, BuildTool.Pan, iconOverride: UiIcon.Boat,
                            hint: UiText.WaterfrontQuayHint, extraTool: ExtraBuildBarTool.StandaloneQuay))),
            };
            var categories = new List<BuildCategory> { _overlayCategory };
            foreach (BuildGroup group in _buildGroups)
            {
                foreach (BuildCategory category in group.Categories)
                {
                    categories.Add(category);
                    RegisterSubCategories(category, categories);
                }
            }
            _buildCategories = categories.ToArray();

            _buildPicker = XUi.Panel();
            _buildPicker.AddToClassList("x-picker");
            var pickerHeader = HudBox("x-picker__header");
            var headerLeft = HudBox("x-picker__header-left");
            _overlayOffButton = XUi.Styled(new XButton(TurnOverlayOff), "x-picker__off");
            _overlayOffButton.Add(HudIcon(UiIcon.Close, "x-picker__off-icon"));
            _overlayOffButton.Add(HudText(UiText.OverlayOff, XUi.Caption, "x-picker__off-label"));
            SetShown(_overlayOffButton, false);
            headerLeft.Add(_overlayOffButton);
            _buildPickerBackButton = XUi.Styled(new XButton(NavigateBuildPickerBack), "x-picker__back");
            _buildPickerBackButton.Add(HudIcon(UiIcon.ArrowBack, "x-picker__back-icon"));
            _buildPickerBackButton.Add(HudText(UiText.PickerBack, XUi.Caption, "x-picker__back-label"));
            SetShown(_buildPickerBackButton, false);
            headerLeft.Add(_buildPickerBackButton);
            _buildPickerTitle = HudText("", XUi.Caption, "x-picker__title");
            headerLeft.Add(_buildPickerTitle);
            pickerHeader.Add(headerLeft);
            _buildPicker.Add(pickerHeader);
            _buildPickerScroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped
            };
            _buildPickerScroll.contentViewport.pickingMode = PickingMode.Position;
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
                    var tab = XUi.Styled(new XButton(() => OpenBuildPicker(category)), "x-picker__tab");
                    tab.tooltip = category.Name;
                    tab.Add(HudIcon(category.Icon, "x-picker__tab-icon"));
                    tab.Add(HudText(category.Name, XUi.Caption, "x-picker__tab-label"));
                    category.Tab = tab;
                    group.Tabs.Add(tab);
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
                if (category.IsMap && option.GroupTitle != null)
                {
                    var group = HudBox("x-picker__group");
                    group.Add(HudText(option.GroupTitle, XUi.Caption, "x-picker__group-label"));
                    category.Content.Add(group);
                }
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
                    Zone = !option.IsFolder && option.Model == BuildingModel.Default ? option.Tool switch
                    {
                        BuildTool.Residential => CellType.Residential,
                        BuildTool.Commercial => CellType.Commercial,
                        BuildTool.Industrial => CellType.Industrial,
                        _ => CellType.Empty
                    } : CellType.Empty
                };
                PopulateCompositeCardSlideshow(entry, option);
                category.Cards.Add(entry);
                if (stats.Length != 0 && !category.IsMap) CreateBuildCardDetails(entry, option, stats);
            }
        }

        private string BuildOptionStats(BuildOption option, bool isMap)
        {
            if (isMap) return "";
            if (V2.SchoolCatalog.TryGet(option.Model, out var school))
                return UiText.Price(school.Cost, false) + "\n" + UiText.BuildCardStudents(school.Seats) +
                    "\n" + UiText.RadiusMeters(school.Radius);
            if (option.ExtraTool != ExtraBuildBarTool.None) return option.Hint ?? "";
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
                return UiText.MetroRouteHint + "\n" + UiText.LinearPrice(CityBuildRules.MetroTunnelCostPerMeter);
            if (option.Tool == BuildTool.MetroTunnel) return UiText.LinearPrice(CityBuildRules.RailCostPerMeter * 2) + "\n" + UiText.MetroTunnelHint;
            if (option.Tool == BuildTool.Rail) return UiText.LinearPrice(CityBuildRules.RailCostPerMeter) + "\n" + UiText.RailTrackHint;
            if (option.Tool is BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute) return UiText.RailRouteHint;
            if (option.Tool == BuildTool.Roundabout)
                return UiText.Price(V2.RoadBuilderV2.QuoteRoundaboutCost(20f), false) + "\n" + UiText.RoundaboutHint;
            if (option.Tool == BuildTool.TrumpetInterchange)
                return UiText.Price(V2.RoadBuilderV2.TrumpetInterchangeCost, false) + "\n" + UiText.TrumpetInterchangeHint;
            if (option.Tool == BuildTool.CloverleafInterchange)
                return UiText.Price(V2.RoadBuilderV2.CloverleafInterchangeCost, false) + "\n" + UiText.CloverleafInterchangeHint;
            if (option.Model == BuildingModel.BusDepot)
                return UiText.Price(CityBuildRules.BusDepotCost, false) + "\n" +
                    UiText.Upkeep(CityBuildRules.BusDepotUpkeep) + " · " + UiText.DepotCapacity(CityBuildRules.BusDepotRouteCapacity);
            if (option.Model == BuildingModel.ParkingGarage)
                return UiText.Price(CityBuildRules.ParkingGarageCost, false) + "\n" +
                    UiText.Upkeep(CityBuildRules.ParkingGarageUpkeep) + " · " +
                    UiText.ParkingGarageSpaces(CityBuildRules.ParkingGarageCapacity) + "\n" +
                    UiText.ParkingGarageDescription;
            if (option.Model == BuildingModel.Cemetery)
                return UiText.Price(BuildingCatalog.Get(BuildingModel.Cemetery).Cost, false) + "\n" +
                    UiText.Upkeep(BuildingCatalog.ServiceUpkeep(BuildingModel.Cemetery)) + " · " +
                    UiText.CemeteryCapacityStat(BuildingRules.CemeteryBaseCapacity) + "\n" +
                    UiText.CemeteryDescription;
            if (option.Model == BuildingModel.Crematorium)
                return UiText.Price(BuildingCatalog.Get(BuildingModel.Crematorium).Cost, false) + "\n" +
                    UiText.Upkeep(BuildingCatalog.ServiceUpkeep(BuildingModel.Crematorium)) + " · " +
                    UiText.CrematoriumCapacityStat(BuildingRules.CrematoriumDailyCapacity) + "\n" +
                    UiText.CrematoriumDescription;
            if (option.Model == BuildingModel.ParkingLot)
                return UiText.Price(CityBuildRules.ParkingLotCost, false) + "\n" +
                    UiText.Upkeep(CityBuildRules.ParkingLotUpkeep) + " · " + UiText.Radius(CityBuildRules.ParkingRadius);
            if (option.Model == BuildingModel.BusStop)
                return UiText.Price(CityBuildRules.BusStopCost, false) + "\n" + UiText.Radius(CityBuildRules.BusCatchment);
            if (option.Model == BuildingModel.MetroStation)
                return UiText.Price(CityBuildRules.MetroStationCost, false) + "\n" + UiText.Radius(CityBuildRules.MetroCatchment);
            if (option.Model == BuildingModel.RailStation)
                return UiText.Price(CityBuildRules.RailStationCost, false) + "\n" + UiText.RailStationHint;
            if (option.Model == BuildingModel.LargeRailStation)
                return UiText.Price(CityBuildRules.LargeRailStationCost, false) + "\n" +
                    UiText.Upkeep(BuildingCatalog.ServiceUpkeep(BuildingModel.LargeRailStation)) + "\n" + UiText.LargeRailStationHint;
            if (option.Model == BuildingModel.RegionalAirport)
                return UiText.Price(CityBuildRules.RegionalAirportCost, false) + "\n" +
                    UiText.Upkeep(BuildingCatalog.ServiceUpkeep(BuildingModel.RegionalAirport)) + " · " +
                    UiText.AirportCapacityStat(CityBuildRules.RegionalAirportPassengerCapacity, CityBuildRules.RegionalAirportCargoCapacity) + "\n" +
                    UiText.RegionalAirportHint;
            if (IsTerraformAction(option.Tool)) return UiText.TerraformPrice(CityBuildRules.TerraformCostPerLevel);
            if (option.Tool == BuildTool.WaterSource) return UiText.WaterSourceHint;
            if (option.Tool == BuildTool.Road)
                return UiText.LinearPrice(V2.RoadProfile.Get(RoadKindOf(option.RoadType)).CostPerMeter) + "\n" +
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

            if (option.IsFolder)
                return option.Hint ?? "";

            if (option.Model == BuildingModel.Default && IsZoneBuildTool(option.Tool))
            {
                if (!string.IsNullOrEmpty(option.Hint))
                    return UiText.Price(CityBuildRules.ZoneCost, true) + "\n" + option.Hint;
                if (option.PresetZoneDensity.HasValue)
                    return UiText.Price(CityBuildRules.ZoneCost, true) + "\n" +
                        (option.PresetZoneDensity == Density.Medium ? UiText.ZoneTubeHouseHint : UiText.ZoneRuralHomeHint);
                return UiText.Price(CityBuildRules.ZoneCost, true) + (option.DeepZoning ? "\n" + UiText.DeepZoneHint : "");
            }

            var item = BuildingCatalog.Get(option.Model);
            var park = ParkCatalog.Get(option.Model);
            float radiusMeters = ParkCatalog.IsPark(option.Model) ? park.Radius * CityBuildRules.MetersPerCell :
                ServiceCatalog.Get(option.Model).Radius * V2.ServiceCoverageV2.CivicServiceMetersPerRadiusUnit;
            int baseUpkeep = BuildingCatalog.ServiceUpkeep(option.Model);
            int upkeep = baseUpkeep;
            if (ServiceCatalog.CivicTier(option.Model) != 0)
                return UiText.Price(item.Cost, false) + " · " + UiText.SchoolDimensions(BuildingCatalog.Footprint(option.Model)) +
                    "\n" + UiText.Upkeep(upkeep) + "\n" + UiText.RadiusMeters(radiusMeters);
            if (BuildingRules.IsVietnamIndustrial(option.Model))
            {
                var fp = BuildingCatalog.Footprint(option.Model);
                var facts = new BuildingFacts { Type = CellType.Industrial, Model = option.Model, Level = 1 };
                return UiText.Price(item.Cost, false) + " · " +
                    UiText.BuildingMetreDimensions(fp.Width * 4, fp.Depth * 4) + "\n" +
                    UiText.IndustrialJobs(ServiceCatalog.Jobs(facts));
            }
            if (BuildingRules.IsVietnamCommercial(option.Model))
            {
                var fp = BuildingCatalog.Footprint(option.Model);
                var facts = new BuildingFacts { Type = CellType.Commercial, Model = option.Model, Level = 1 };
                return UiText.Price(item.Cost, false) + " · " +
                    UiText.BuildingMetreDimensions(fp.Width * 4, fp.Depth * 4) + "\n" +
                    UiText.CommercialJobs(ServiceCatalog.Jobs(facts));
            }
            if (BuildingRules.IsVietnamResidential(option.Model))
            {
                var fp = BuildingCatalog.Footprint(option.Model);
                var facts = new BuildingFacts { Type = CellType.Residential, Model = option.Model, Level = 1 };
                return UiText.Price(item.Cost, false) + " · " +
                    UiText.BuildingMetreDimensions(fp.Width * 4, fp.Depth * 4) + "\n" +
                    UiText.ResidentialCapacity(BuildingCatalog.Residents(facts)) +
                    (option.Model == BuildingModel.VnMegaUrban ? "\n" + UiText.VnMegaUrbanParkBonus : "");
            }
            if (BuildingRules.IsUniqueLandmark(option.Model))
            {
                var fp = BuildingCatalog.Footprint(option.Model);
                var lm = BuildingCatalog.Landmark(option.Model);
                return UiText.Price(item.Cost, false) + " · " +
                    UiText.BuildingMetreDimensions(fp.Width * 4, fp.Depth * 4) + "\n" +
                    UiText.Upkeep(upkeep) + " · " + UiText.LandmarkUniqueTag + "\n" +
                    UiText.LandmarkAttractiveness(lm.Attractiveness) + " · " +
                    UiText.LandmarkLandValueBoost((int)lm.LandValueRadius, (int)lm.LandValueBoost);
            }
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
            // Re-tapping the category of the tool in use leaves that tool.
            if (_activeTool != BuildTool.Pan && !_buildViewOnly && ActiveToolBuildGroup() == group)
            {
                CloseBuildPicker();
                SelectTool(BuildTool.Pan);
            }
            else if (_openBuildCategory?.Group == group) CloseBuildPicker();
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
            if (category == _overlayCategory)
            {
                if (_trafficRoutesActiveV2 && SelectedOverlay == CityOverlayMode.TrafficRoutes)
                    ShowTrafficRoutesForEdgeV2(_trafficRoutesEdgeV2);
            }
            else if (SelectedOverlay != CityOverlayMode.None)
                ApplyMapOverlay(CityOverlayMode.None);
            BuildGroup group = category.Group;
            BuildCategory activeTab = category.RootCategory ?? category;
            if (group != null)
            {
                if (category.Parent == null) group.Current = category;
                SetShown(group.Tabs, true);
                if (group.Tabs != null)
                    foreach (BuildCategory tab in group.Categories)
                        tab.Tab.EnableInClassList("x-picker__tab--selected", tab == activeTab);
            }
            SetShown(_buildPickerBackButton, category.Parent != null);
            _buildPickerTitle.text = category.BreadcrumbTitle ?? category.Name;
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

        private const float OverlayGroupWidth = 58f;

        private void FitBuildPicker()
        {
            if (_openBuildCategory == null) return;
            int visibleCards = _openBuildCategory.Options.Length;
            int tabCount = _openBuildCategory.Group?.Categories.Length ?? 1;
            float cardsWidth = visibleCards * (BuildCardWidth + 8f) + 16f;
            if (_openBuildCategory.IsMap)
                foreach (BuildOption option in _openBuildCategory.Options)
                    if (option.GroupTitle != null) cardsWidth += OverlayGroupWidth;
            float width = BuildPickerLayout.PanelWidth(float.MaxValue, cardsWidth, tabCount);
            _buildPicker.style.width = width;
        }

        private void NavigateBuildPickerBack()
        {
            if (_openBuildCategory?.Parent != null)
                OpenBuildPicker(_openBuildCategory.Parent);
        }

        private BuildGroup ActiveToolBuildGroup()
        {
            if (_buildCategories == null || ViewingMap || (_activeTool == BuildTool.Pan && _extraBuildTool == ExtraBuildBarTool.None) || _activeTool == BuildTool.Bulldoze)
                return null;
            for (int c = 0; c < _buildCategories.Length; c++)
            {
                BuildCategory category = _buildCategories[c];
                if (category.Group == null) continue;
                for (int i = 0; i < category.Options.Length; i++)
                {
                    BuildOption option = category.Options[i];
                    if (option.IsFolder) continue;
                    if (_extraBuildTool != ExtraBuildBarTool.None)
                    {
                        if (option.ExtraTool == _extraBuildTool) return category.Group;
                        continue;
                    }
                    if (option.ExtraTool != ExtraBuildBarTool.None) continue;
                    bool toolMatch = _activeTool == option.Tool || (option.Tool == BuildTool.Rail && (_activeTool is BuildTool.Rail or BuildTool.DoubleRail));
                    if (!toolMatch) continue;
                    if (option.Model != _activeBuildingModel) continue;
                    if (option.Tool == BuildTool.Road && option.RoadType != _activeRoadType) continue;
                    return category.Group;
                }
            }
            return null;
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
            RefreshOverlayOffButton();
            RefreshBuildingStylePicker();
            RefreshBuildDockState();
            RefreshHUD();
        }

        private void ToggleBuildView()
        {
            CloseBuildPicker();
            if (_extraBuildTool != ExtraBuildBarTool.None)
            {
                DeactivateExtraBuildTool();
                _buildViewOnly = false;
            }
            else
            {
                _buildViewOnly = _activeTool != BuildTool.Pan && !_buildViewOnly;
            }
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
            if (option.IsFolder)
            {
                OpenBuildPicker(option.SubCategory);
                return;
            }
            CloseBuildPicker();
            if (option.WorldMap)
            {
                // The world map opens a modal and does not replace the remembered overlay.
                OpenWorldMap();
                return;
            }

            if (category.IsMap)
            {
                var next = option.Overlay != CityOverlayMode.None && SelectedOverlay == option.Overlay
                    ? CityOverlayMode.None : option.Overlay;
                SetBuildBarOverlay(next);
                return;
            }

            category.Pick = option;
            if (option.ExtraTool != ExtraBuildBarTool.None)
            {
                ActivateExtraBuildTool(option.ExtraTool);
                return;
            }
            _activeBuildingModel = option.Model;
            if (option.PresetZoneDensity.HasValue)
            {
                int zIdx = option.Tool == BuildTool.Commercial ? 1 : option.Tool == BuildTool.Industrial ? 2 : 0;
                _zoneDensityV2[zIdx] = option.PresetZoneDensity.Value;
            }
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
            if (_extraBuildTool != ExtraBuildBarTool.None) DeactivateExtraBuildTool();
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
            DeactivateExtraBuildTool();
            if (_worldV2 != null) CancelWorldGestureV2();
            if (_activeTool == BuildTool.Bulldoze && tool != BuildTool.Bulldoze) RestoreBulldozeOverlayV2();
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
            if (tool is BuildTool.MetroTunnel or BuildTool.MetroRoute)
                ApplyMapOverlay(CityOverlayMode.Underground);
            else if (tool == BuildTool.Bulldoze && _bulldozeFilterV2 == BulldozeFilterMode.UtilitiesAndUnderground)
                ApplyBulldozeOverlayV2();
            else if (tool != BuildTool.Pan && SelectedOverlay != CityOverlayMode.None)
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
                _activeBuildingModel == _buildBarModel && _activeDeepZoning == _buildBarDeepZoning &&
                overlay == _buildBarOverlay && _extraBuildTool == _buildBarExtraTool)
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
                    _audio?.PlayLevelUp();
                    XCityHaptics.Milestone();
                    ShowToast(UiText.Unlocked(string.Join(", ", names)), ChipKind.Neutral, UiIcon.LockOpen);
                }
            }
            _buildUnlockTier = tier;
            _buildBarTool = _activeTool;
            _buildBarRoadType = _activeRoadType;
            _buildBarModel = _activeBuildingModel;
            _buildBarDeepZoning = _activeDeepZoning;
            _buildBarOverlay = overlay;
            _buildBarExtraTool = _extraBuildTool;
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

        // The Water card covers its two sub-views (sewage, polluted water) so it stays lit for either.
        private bool OverlayMatchesOption(BuildOption option)
        {
            CityOverlayMode selected = SelectedOverlay;
            if (selected == option.Overlay) return true;
            return option.Overlay == CityOverlayMode.Water &&
                selected is CityOverlayMode.PollutedWater or CityOverlayMode.Sewage;
        }

        private void TurnOverlayOff()
        {
            if (SelectedOverlay == CityOverlayMode.None) return;
            if (_trafficRoutesActiveV2) ClearTrafficRoutesV2();
            SetBuildBarOverlay(CityOverlayMode.None);
            if (_openBuildCategory != null) UpdateBuildCategory(_openBuildCategory);
        }

        private void RefreshOverlayOffButton()
        {
            if (_overlayOffButton == null) return;
            bool visible = _openBuildCategory == _overlayCategory;
            SetShown(_overlayOffButton, visible);
            if (!visible) return;
            bool active = SelectedOverlay != CityOverlayMode.None;
            _overlayOffButton.SetEnabled(active);
            _overlayOffButton.EnableInClassList("x-picker__off--on", active);
        }

        private void UpdateBuildCategory(BuildCategory category)
        {
            if (category == _overlayCategory) RefreshOverlayOffButton();
            if (_openBuildCategory != category) return;
            for (int i = 0; i < category.Cards.Count; i++)
            {
                var card = category.Cards[i];
                BuildOption option = category.Options[i];
                bool unlocked = option.UnlockPopulation <= BuildUnlockPopulation;
                card.Button.SetEnabled(unlocked && !Shown(card.DetailPanel));
                bool chosen = category.IsMap ? !option.WorldMap && OverlayMatchesOption(option) :
                    option.IsFolder ? IsDescendantActive(option.SubCategory) :
                    !ViewingMap && IsOptionActive(option);
                chosen &= unlocked;
                card.Root.EnableInClassList("x-build-card--selected", chosen);
                card.Root.EnableInClassList("x-build-card--locked", !unlocked);
                card.Glyph.style.color = unlocked ? category.Swatch : StyleKeyword.Null;
                card.Lock.text = unlocked ? "" : card.UnlockText;
                card.Details.text = card.Summary;
                RefreshCardGallery(card, option);
            }
        }

        // --- Interactive Tree/Prop Brush & Standalone Waterfront Quay Controls ---

        private VisualElement _extraToolInputLayer;
        private Glass _extraToolPanel;
        private Label _extraToolTitle;
        private VisualElement _propBrushControls;
        private VisualElement _quayControls;
        private XButton _brushModeTreesBtn, _brushModeShrubsBtn, _brushModeBouldersBtn, _brushModeEraseBtn;
        private XButton _brushRadiusBtn, _brushDensityBtn, _quayWidthBtn;

        private int _propBrushCategory; // 0 = Trees, 1 = Shrubs, 2 = Boulders
        private bool _propBrushErase;
        private int _propBrushRadiusIndex = 1; // 0: 8m, 1: 16m, 2: 28m
        private int _propBrushDensityIndex = 1; // 0: Low, 1: Med, 2: High
        private int _quayWidthIndex = 1; // 0: 4m, 1: 5m, 2: 6.5m
        private int _extraToolPointerId = PointerId.invalidPointerId;
        private V2.Vec2? _lastPropStampPos;
        private V2.Vec2? _quayDragStart;

        private float CurrentPropBrushRadius => _propBrushRadiusIndex == 0 ? 8f : (_propBrushRadiusIndex == 1 ? 16f : 28f);
        private float CurrentPropBrushDensity => _propBrushDensityIndex == 0 ? 0.5f : (_propBrushDensityIndex == 1 ? 1.0f : 1.8f);
        private float CurrentQuayWidth => _quayWidthIndex == 0 ? 4f : (_quayWidthIndex == 1 ? 5f : 6.5f);

        private void ActivateExtraBuildTool(ExtraBuildBarTool tool)
        {
            SelectTool(BuildTool.Pan);
            _extraBuildTool = tool;
            _buildViewOnly = false;
            ClearFollow();
            if (SelectedOverlay != CityOverlayMode.None) ApplyMapOverlay(CityOverlayMode.None);
            EnsureExtraToolUi();
            SetShown(_extraToolInputLayer, true);
            SetShown(_extraToolPanel, true);
            SetShown(_propBrushControls, tool == ExtraBuildBarTool.PropBrush);
            SetShown(_quayControls, tool == ExtraBuildBarTool.StandaloneQuay);
            RefreshExtraToolUi();
            RefreshBuildDockState();
            RefreshHUD();
        }

        private void DeactivateExtraBuildTool()
        {
            if (_extraBuildTool == ExtraBuildBarTool.None) return;
            ReleaseExtraToolPointer();
            _extraBuildTool = ExtraBuildBarTool.None;
            if (_extraToolInputLayer != null) SetShown(_extraToolInputLayer, false);
            if (_extraToolPanel != null) SetShown(_extraToolPanel, false);
        }

        private void EnsureExtraToolUi()
        {
            if (_extraToolInputLayer != null) return;

            // Insert behind all HUD controls so dock, picker, and tool panel remain interactive on top.
            _extraToolInputLayer = new VisualElement { pickingMode = PickingMode.Position };
            _extraToolInputLayer.style.position = Position.Absolute;
            _extraToolInputLayer.style.left = 0;
            _extraToolInputLayer.style.right = 0;
            _extraToolInputLayer.style.top = 0;
            _extraToolInputLayer.style.bottom = 0;
            _extraToolInputLayer.RegisterCallback<PointerDownEvent>(OnExtraToolPointerDown);
            _extraToolInputLayer.RegisterCallback<PointerMoveEvent>(OnExtraToolPointerMove);
            _extraToolInputLayer.RegisterCallback<PointerUpEvent>(OnExtraToolPointerUp);
            _extraToolInputLayer.RegisterCallback<PointerCaptureOutEvent>(_ => FinishExtraToolStroke());
            _hud.Insert(0, _extraToolInputLayer);
            SetShown(_extraToolInputLayer, false);

            _extraToolPanel = XUi.Panel();
            _extraToolPanel.style.position = Position.Absolute;
            _extraToolPanel.style.bottom = 92;
            _extraToolPanel.style.alignSelf = Align.Center;
            _extraToolPanel.style.flexDirection = FlexDirection.Row;
            _extraToolPanel.style.alignItems = Align.Center;
            _extraToolPanel.style.paddingLeft = 12;
            _extraToolPanel.style.paddingRight = 12;
            _extraToolPanel.style.paddingTop = 8;
            _extraToolPanel.style.paddingBottom = 8;

            _extraToolTitle = HudText("", XUi.Caption, "x-picker__title");
            _extraToolTitle.style.marginRight = 10;
            _extraToolPanel.Add(_extraToolTitle);

            _propBrushControls = new VisualElement();
            _propBrushControls.style.flexDirection = FlexDirection.Row;
            _propBrushControls.style.alignItems = Align.Center;

            _brushModeTreesBtn = XUi.Button(UiText.PropBrushTrees, () => { _propBrushCategory = 0; _propBrushErase = false; RefreshExtraToolUi(); }, ButtonKind.Secondary);
            _brushModeShrubsBtn = XUi.Button(UiText.PropBrushShrubs, () => { _propBrushCategory = 1; _propBrushErase = false; RefreshExtraToolUi(); }, ButtonKind.Secondary);
            _brushModeBouldersBtn = XUi.Button(UiText.PropBrushBoulders, () => { _propBrushCategory = 2; _propBrushErase = false; RefreshExtraToolUi(); }, ButtonKind.Secondary);
            _brushModeEraseBtn = XUi.Button(UiText.PropBrushErase, () => { _propBrushErase = !_propBrushErase; RefreshExtraToolUi(); }, ButtonKind.Secondary);
            _brushRadiusBtn = XUi.Button(UiText.PropBrushRadius(16), () => { _propBrushRadiusIndex = (_propBrushRadiusIndex + 1) % 3; RefreshExtraToolUi(); }, ButtonKind.Secondary);
            _brushDensityBtn = XUi.Button(UiText.PropBrushDensity(1), () => { _propBrushDensityIndex = (_propBrushDensityIndex + 1) % 3; RefreshExtraToolUi(); }, ButtonKind.Secondary);

            AddSpaced(_propBrushControls, _brushModeTreesBtn);
            AddSpaced(_propBrushControls, _brushModeShrubsBtn);
            AddSpaced(_propBrushControls, _brushModeBouldersBtn);
            AddSpaced(_propBrushControls, _brushModeEraseBtn);
            AddSpaced(_propBrushControls, _brushRadiusBtn);
            AddSpaced(_propBrushControls, _brushDensityBtn);
            _extraToolPanel.Add(_propBrushControls);

            _quayControls = new VisualElement();
            _quayControls.style.flexDirection = FlexDirection.Row;
            _quayControls.style.alignItems = Align.Center;
            var quayHint = HudText(UiText.QuayDragHint, XUi.Secondary, "x-build-card__caption");
            quayHint.style.marginRight = 8;
            _quayWidthBtn = XUi.Button(UiText.QuayWidth(5f), () => { _quayWidthIndex = (_quayWidthIndex + 1) % 3; RefreshExtraToolUi(); }, ButtonKind.Secondary);
            _quayControls.Add(quayHint);
            AddSpaced(_quayControls, _quayWidthBtn);
            _extraToolPanel.Add(_quayControls);

            var doneBtn = XUi.Button(UiText.Done, () => SelectTool(BuildTool.Pan), ButtonKind.Primary);
            _extraToolPanel.Add(doneBtn);

            _hud.Add(_extraToolPanel);
            SetShown(_extraToolPanel, false);

            static void AddSpaced(VisualElement parent, VisualElement child)
            {
                child.style.marginRight = 6;
                parent.Add(child);
            }
        }

        private void RefreshExtraToolUi()
        {
            if (_extraToolPanel == null) return;
            _extraToolTitle.text = _extraBuildTool == ExtraBuildBarTool.PropBrush ? UiText.PropBrushTitle : UiText.WaterfrontQuayTitle;
            if (_extraBuildTool == ExtraBuildBarTool.PropBrush)
            {
                _brushModeTreesBtn.EnableInClassList("x-btn--primary", !_propBrushErase && _propBrushCategory == 0);
                _brushModeShrubsBtn.EnableInClassList("x-btn--primary", !_propBrushErase && _propBrushCategory == 1);
                _brushModeBouldersBtn.EnableInClassList("x-btn--primary", !_propBrushErase && _propBrushCategory == 2);
                _brushModeEraseBtn.EnableInClassList("x-btn--primary", _propBrushErase);
                _brushRadiusBtn.text = UiText.PropBrushRadius(Mathf.RoundToInt(CurrentPropBrushRadius));
                _brushDensityBtn.text = UiText.PropBrushDensity(_propBrushDensityIndex);
            }
            else if (_extraBuildTool == ExtraBuildBarTool.StandaloneQuay)
            {
                _quayWidthBtn.text = UiText.QuayWidth(CurrentQuayWidth);
            }
        }

        private bool TryPickExtraToolGround(Vector3 panelPos, out V2.Vec2 groundPt)
        {
            groundPt = default;
            if (_worldV2 == null || _cam == null || _ui == null) return false;
            var screen = new Vector2(panelPos.x * _ui.PixelsPerUnit, Screen.height - panelPos.y * _ui.PixelsPerUnit);
            if (!_worldV2.PickGround(_cam.ScreenPointToRay(screen), out var hit)) return false;
            groundPt = new V2.Vec2(hit.X, hit.Z);
            return true;
        }

        private void OnExtraToolPointerDown(PointerDownEvent evt)
        {
            if (_extraBuildTool == ExtraBuildBarTool.None || evt.button != 0) return;
            if (!TryPickExtraToolGround(evt.position, out var pt)) return;
            _extraToolPointerId = evt.pointerId;
            _extraToolInputLayer.CapturePointer(evt.pointerId);
            evt.StopPropagation();

            if (_extraBuildTool == ExtraBuildBarTool.PropBrush)
            {
                _worldV2.BeginPropBrushStroke();
                int changed = _worldV2.StampPropBrush(pt, CurrentPropBrushRadius, _propBrushCategory, CurrentPropBrushDensity, _propBrushErase);
                _lastPropStampPos = pt;
                if (changed > 0) { _audio?.PlayBuild(_propBrushErase ? BuildMaterialKind.Default : BuildMaterialKind.Nature); if (_propBrushErase) XCityHaptics.Bulldoze(); else XCityHaptics.Build(); }
            }
            else if (_extraBuildTool == ExtraBuildBarTool.StandaloneQuay)
            {
                _quayDragStart = pt;
            }
        }

        private void OnExtraToolPointerMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _extraToolPointerId || _extraBuildTool != ExtraBuildBarTool.PropBrush) return;
            if (!TryPickExtraToolGround(evt.position, out var pt)) return;
            float minStep = CurrentPropBrushRadius * 0.45f;
            if (_lastPropStampPos.HasValue && V2.Vec2.Distance(_lastPropStampPos.Value, pt) < minStep) return;
            _worldV2.StampPropBrush(pt, CurrentPropBrushRadius, _propBrushCategory, CurrentPropBrushDensity, _propBrushErase);
            _lastPropStampPos = pt;
        }

        private void OnExtraToolPointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != _extraToolPointerId) return;
            if (_extraBuildTool == ExtraBuildBarTool.StandaloneQuay && _quayDragStart.HasValue &&
                TryPickExtraToolGround(evt.position, out var endPt))
            {
                if (_worldV2.TryPlaceStandaloneQuay(_quayDragStart.Value, endPt, CurrentQuayWidth))
                {
                    _audio?.PlayBuild(BuildMaterialKind.Default);
                    XCityHaptics.Build();
                    ShowToast(UiText.WaterfrontQuayBuilt, ChipKind.Neutral, UiIcon.Boat);
                }
            }
            ReleaseExtraToolPointer();
        }

        private void ReleaseExtraToolPointer()
        {
            int id = _extraToolPointerId;
            _extraToolPointerId = PointerId.invalidPointerId;
            if (id != PointerId.invalidPointerId && _extraToolInputLayer != null && _extraToolInputLayer.HasPointerCapture(id))
                _extraToolInputLayer.ReleasePointer(id);
            FinishExtraToolStroke();
        }

        private void FinishExtraToolStroke()
        {
            if (_extraBuildTool == ExtraBuildBarTool.PropBrush)
                _worldV2?.EndPropBrushStroke();
            _lastPropStampPos = null;
            _quayDragStart = null;
            _extraToolPointerId = PointerId.invalidPointerId;
        }
    }
}
