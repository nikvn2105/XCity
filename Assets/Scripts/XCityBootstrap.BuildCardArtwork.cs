using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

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

            public void Show(RawImage picture)
            {
                picture.texture = Texture;
                picture.uvRect = Uv;
                picture.enabled = Texture != null;
            }
        }

        private sealed class BuildCard
        {
            public Button Button;
            public Image Ring;
            public Text Title, Details, Glyph, Lock;
            public RawImage Picture;
            public GameObject DetailPanel;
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
                BuildTool.Diamond => "tool/diamond-interchange",
                BuildTool.RailFreightStation => "tool/rail-freight-station",
                BuildTool.RailYard or BuildTool.PortYard => "tool/container-yard",
                BuildTool.RaiseTerrain => "tool/raise-terrain",
                BuildTool.LowerTerrain => "tool/lower-terrain",
                BuildTool.LevelTerrain => "tool/level-terrain",
                _ => null
            };
            var art = FindBuildArt(key);
            if (art.Texture != null) return art;
            if (option.Tool == BuildTool.RailFreightStation)
                return FindBuildArt("tool/freight-station");
            return option.Model == BuildingModel.Default ? default : FindBuildArt("model/" + (int)option.Model);
        }

        private static RawImage CreateCardPicture(Transform parent, Vector2 min, Vector2 max, Vector2 bottom, Vector2 top)
        {
            var image = BuildRect(parent, "Artwork", min, max, bottom, top).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        private static string BuildCardSummary(BuildOption option, string details)
        {
            if (details.Length == 0) return "";
            int lineEnd = details.IndexOf('\n');
            string firstLine = lineEnd < 0 ? details : details.Substring(0, lineEnd);
            if (option.Model == BuildingModel.Default)
            {
                if (IsZoneBuildTool(option.Tool)) return UiText.BuildCardVariableSize + "\n" + firstLine;
                return option.Tool is BuildTool.RailYard or BuildTool.PortYard
                    ? UiText.BuildingCardSize(3, 3) + "\n" + firstLine : firstLine;
            }

            int extra = firstLine.IndexOf(" · ", StringComparison.Ordinal);
            if (extra >= 0) firstLine = firstLine.Substring(0, extra);
            var footprint = option.Model == BuildingModel.RailStation
                ? new BuildingFootprint(3, 2) : BuildingCatalog.Footprint(option.Model);
            return UiText.BuildingCardSize(footprint.Width, footprint.Depth) + "\n" + firstLine;
        }

        private void CreateBuildCardDetails(BuildCard card, BuildOption option, RectTransform thumb, string stats)
        {
            var panel = BuildDecoration(thumb.parent, "CardDetails", Vector2.zero, Vector2.one,
                Vector2.one * UiTheme.SpaceSmall, -Vector2.one * UiTheme.SpaceSmall, UiTheme.PanelSolid);
            UiTheme.Round(panel, UiTheme.ButtonRadius, outline: false);
            string connection = BuildingCatalog.NeedsShore(option.Model) ? UiText.BuildCardShore :
                IsZoneBuildTool(option.Tool) || option.Model is BuildingModel.BusStop or BuildingModel.BusDepot or BuildingModel.ParkingLot
                    ? UiText.InspectionMissingRoad : "";
            var body = BuildLabel(panel.transform, "", UiTheme.TinySize, Vector2.zero, Vector2.one,
                Vector2.one * UiTheme.SpaceMedium, new Vector2(-UiTheme.SpaceMedium, -UiTheme.MinTouch),
                TextAnchor.UpperLeft);
            panel.gameObject.SetActive(false);
            card.DetailPanel = panel.gameObject;
            var info = BuildButton(thumb.parent, "Details", Vector2.one, Vector2.one,
                Vector2.one * -(UiTheme.MinTouch + UiTheme.SpaceSmall), -Vector2.one * UiTheme.SpaceSmall);
            info.image.color = UiTheme.PanelSolid;
            UiTheme.Round(info.image, UiTheme.ButtonRadius, outline: false);
            var label = BuildLabel(info.transform, UiIcon.Info, UiTheme.BodySize,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            label.font = UiTheme.IconFont;
            info.onClick.AddListener(() =>
            {
                bool open = !panel.gameObject.activeSelf;
                if (open)
                {
                    bool dynamicStats = option.Tool == BuildTool.Bridge ||
                        CitySimulation.ServiceOf(option.Model) is BudgetService.Education or BudgetService.Health or BudgetService.Police or BudgetService.Fire;
                    string current = dynamicStats ? BuildOptionStats(option, false) : stats;
                    body.text = connection.Length == 0 ? current : current + "\n" + connection;
                }
                label.text = open ? UiIcon.Close : UiIcon.Info;
                panel.gameObject.SetActive(open);
                thumb.gameObject.SetActive(!open);
                card.Button.interactable = !open && option.UnlockPopulation <= BuildUnlockPopulation &&
                    (_worldV2 != null || !_city.IsLandmarkBuilt(option.Model));
            });
        }

        private void SetButtonArtwork(Button button, CardArt art, float size, bool dock = false)
        {
            if (art.Texture == null) return;
            var label = button.GetComponentInChildren<Text>();
            var rect = label.rectTransform;
            var image = CreateCardPicture(rect.parent, rect.anchorMin, rect.anchorMax,
                dock ? Vector2.zero : new Vector2(0f, -size / 2f),
                dock ? Vector2.zero : new Vector2(size, size / 2f));
            if (dock)
            {
                image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(.5f, .72f);
                image.rectTransform.sizeDelta = new Vector2(size, size);
                label.enabled = false;
            }
            else
            {
                image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0f, .5f);
                image.rectTransform.anchoredPosition = new Vector2(UiTheme.SpaceSmall + size / 2f, 0f);
                rect.offsetMin = new Vector2(size + UiTheme.SpaceMedium, rect.offsetMin.y);
                rect.offsetMax = new Vector2(-UiTheme.SpaceSmall, rect.offsetMax.y);
            }
            art.Show(image);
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
                    BuildingCatalog.UnlockPopulation(CitySimulation.ResidentialDensityModel(candidate))) continue;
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
            card.Glyph.enabled = !card.Picture.enabled;

            void AddFrames(Density level, int width)
            {
                if (_buildZoneArt.TryGetValue((card.Zone, level, width), out var frames))
                    card.Frames.AddRange(frames);
            }
        }

        private void RotateBuildCardArtwork(float now)
        {
            var category = _openBuildCategory;
            if (category == null || !_buildPicker.isActiveAndEnabled || MainMenuOpen) return;
            RectTransform viewport = _buildPicker.viewport;
            Rect clip = viewport.rect;
            for (int i = 0; i < category.Cards.Count; i++)
            {
                BuildCard card = category.Cards[i];
                if (card.Zone == CellType.Empty) continue;
                var rect = (RectTransform)card.Button.transform;
                float left = viewport.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.xMin, 0f))).x;
                float right = viewport.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.xMax, 0f))).x;
                if (right <= clip.xMin || left >= clip.xMax || !card.Picture.gameObject.activeInHierarchy)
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
