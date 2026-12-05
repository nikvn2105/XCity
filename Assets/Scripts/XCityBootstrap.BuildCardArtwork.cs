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
                picture.image = Texture;
                picture.uv = Uv;
                SetShown(picture, Texture != null);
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
            if (BuildingRules.IsVietnamIndustrial(option.Model))
            {
                string vnArtKey = option.Model switch
                {
                    BuildingModel.VnMechanicalPlant => "model/" + (int)BuildingModel.Workshop,
                    BuildingModel.VnGarmentFactory => "model/" + (int)BuildingModel.Workshop + "/2",
                    BuildingModel.VnLogisticsCenter => "model/" + (int)BuildingModel.Warehouse,
                    BuildingModel.VnFoodFactory => "model/" + (int)BuildingModel.Factory + "/1",
                    BuildingModel.VnElectronicsPlant => "model/" + (int)BuildingModel.Factory + "/2",
                    _ => "model/" + (int)BuildingModel.Factory
                };
                return FindBuildArt(vnArtKey);
            }
            if (BuildingRules.IsVietnamCommercial(option.Model))
            {
                string vnArtKey = option.Model switch
                {
                    BuildingModel.VnWholesaleMarket => "model/" + (int)BuildingModel.Market,
                    BuildingModel.VnSupermarket => "model/" + (int)BuildingModel.HighStreet,
                    BuildingModel.VnShophouseRow => "model/" + (int)BuildingModel.HighStreet + "/2",
                    BuildingModel.VnShoppingPlaza => "model/" + (int)BuildingModel.ShoppingMall,
                    BuildingModel.VnMegaMall => "model/" + (int)BuildingModel.ShoppingMall + "/2",
                    _ => "model/" + (int)BuildingModel.OfficeTower
                };
                return FindBuildArt(vnArtKey);
            }
            if (BuildingRules.IsVietnamResidential(option.Model))
            {
                string vnArtKey = option.Model switch
                {
                    BuildingModel.VnRuralHome => "model/" + (int)BuildingModel.Villa,
                    BuildingModel.VnTownhouseRow => "model/" + (int)BuildingModel.RowHouse + "/1",
                    BuildingModel.VnMiniApartment => "model/" + (int)BuildingModel.RowHouse + "/2",
                    BuildingModel.VnSocialHousing => "model/" + (int)BuildingModel.Apartment + "/1",
                    BuildingModel.VnVillaCompound => "model/" + (int)BuildingModel.Villa + "/2",
                    BuildingModel.VnMidriseCondo => "model/" + (int)BuildingModel.Apartment + "/2",
                    BuildingModel.VnLuxuryCondo => "model/" + (int)BuildingModel.Apartment + "/3",
                    _ => "model/" + (int)BuildingModel.Apartment
                };
                return FindBuildArt(vnArtKey);
            }
            return option.Model == BuildingModel.Default ? default : FindBuildArt("model/" + (int)option.Model);
        }

        private static string BuildCardSummary(BuildOption option, string details)
        {
            if (details.Length == 0) return "";
            int lineEnd = details.IndexOf('\n');
            string firstLine = lineEnd < 0 ? details : details.Substring(0, lineEnd);
            if (option.Model == BuildingModel.Default)
            {
                if (IsZoneBuildTool(option.Tool)) return UiText.BuildCardVariableSize + "\n" + firstLine;
                return firstLine;
            }

            int extra = firstLine.IndexOf(" · ", StringComparison.Ordinal);
            if (extra >= 0) firstLine = firstLine.Substring(0, extra);
            var footprint = option.Model == BuildingModel.RailStation
                ? new BuildingFootprint(3, 2) : BuildingCatalog.Footprint(option.Model);
            return UiText.BuildingCardSize(footprint.Width, footprint.Depth) + "\n" + firstLine;
        }

        private void CreateBuildCardDetails(BuildCard card, BuildOption option, string stats)
        {
            var panel = XUi.Styled(new VisualElement(), "x-build-card__details");
            card.Root.Add(panel);
            string connection = BuildingCatalog.NeedsShore(option.Model) ? UiText.BuildCardShore :
                IsZoneBuildTool(option.Tool) || option.Model is BuildingModel.BusStop or BuildingModel.BusDepot or BuildingModel.ParkingLot
                    ? UiText.InspectionMissingRoad : "";
            var body = HudText("", XUi.Secondary, "x-build-card__caption");
            panel.Add(body);
            SetShown(panel, false);
            card.DetailPanel = panel;
            var info = XUi.IconButton(UiIcon.Info, null);
            info.AddToClassList("x-build-card__info");
            info.clicked += () =>
            {
                bool open = !Shown(panel);
                if (open)
                {
                    bool dynamicStats = option.Tool == BuildTool.Bridge ||
                        CityBuildRules.ServiceOf(option.Model) is BudgetService.Education or BudgetService.Health or BudgetService.Police or BudgetService.Fire;
                    string current = dynamicStats ? BuildOptionStats(option, false) : stats;
                    body.text = connection.Length == 0 ? current : current + "\n" + connection;
                }
                info.text = open ? UiIcon.Close : UiIcon.Info;
                SetShown(panel, open);
                card.Button.SetEnabled(!open && option.UnlockPopulation <= BuildUnlockPopulation);
            };
            card.Root.Add(info);
        }

        private void RefreshCardGallery(BuildCard card, BuildOption option)
        {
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
                if (card.Zone == CellType.Empty) continue;
                if (!card.Root.worldBound.Overlaps(clip) || Shown(card.DetailPanel))
                {
                    card.NextFrame = 0f;
                    continue;
                }
                RefreshCardGallery(card, category.Options[i]);
                if (card.Frames.Count < 2) continue;
                if (card.NextFrame == 0f) card.NextFrame = now + 1f;
                if (now < card.NextFrame) continue;
                card.Frame = (card.Frame + 1) % card.Frames.Count;
                card.Frames[card.Frame].Show(card.Picture);
                card.NextFrame = now + 1f;
            }
        }
    }
}
