using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // First-city tutorial as a quest card (top left): one step at a time, the build-bar category it
    // needs pulses gold, and each finished step shows a toast. Skippable; never shown again once done.
    public partial class XCityBootstrap
    {
        private const string TutorialDoneKey = "xcity.tutorial";
        private const int TutorialSteps = 5;

        private enum FirstHint { Roads, Slope, Terrain, Traffic, DirtyPump }
        private int _seenFirstHints;
        private const string FirstHintsKey = "xcity.tutorial.firstHints";

        private bool _tutorialActive;
        private int _tutorialStep;
        private Glass _questCard;
        private Label _questStepText;
        private Label _questTitle;
        private Label _questBody;
        private readonly VisualElement[] _questDots = new VisualElement[TutorialSteps];
        private BuildCategory _spotlightCategory;

        private readonly System.Collections.Generic.List<V2.EntityId> _tutorialBuildings = new System.Collections.Generic.List<V2.EntityId>();
        private readonly System.Collections.Generic.List<V2.EntityId> _tutorialEdges = new System.Collections.Generic.List<V2.EntityId>(64);

        private void SetupTutorial(bool preview = false)
        {
            if (!preview)
            {
                if (_previewOutput != null) return;
                _seenFirstHints = PlayerPrefs.GetInt(FirstHintsKey, 0);
                if (PlayerPrefs.GetInt(TutorialDoneKey, 0) != 0) return;
            }

            _tutorialActive = true;
            _tutorialStep = 0;

            _questCard = XUi.Panel();
            _questCard.AddToClassList("x-quest");
            var header = HudBox("x-quest__header");
            var heading = HudBox("x-quest__heading");
            heading.Add(_questStepText = HudText("", XUi.Caption, "x-quest__step"));
            heading.Add(_questTitle = HudText("", XUi.Title, "x-inspector__wrap"));
            header.Add(heading);
            var skip = XUi.IconButton(UiIcon.Close, SkipTutorial);
            skip.tooltip = UiText.Close;
            header.Add(skip);
            _questCard.Add(header);
            _questCard.Add(_questBody = HudText("", XUi.Body, "x-inspector__wrap"));
            var progress = HudBox("x-quest__progress");
            for (int i = 0; i < TutorialSteps; i++)
                progress.Add(_questDots[i] = HudBox("x-quest__dot"));
            _questCard.Add(progress);
            _hud.Add(_questCard);

            ShowQuestStep();
        }

        private bool HasSeenFirstHint(FirstHint hint) => (_seenFirstHints & (1 << (int)hint)) != 0;

        private void ShowFirstHint(FirstHint hint, string message, Vector3? focus = null,
            CityOverlayMode overlay = CityOverlayMode.None)
        {
            if (_previewOutput != null || _toastRoot == null || HasSeenFirstHint(hint)) return;
            ShowToast(message, ChipKind.Neutral, UiIcon.Info, focus, overlay);
            _seenFirstHints |= 1 << (int)hint;
            PlayerPrefs.SetInt(FirstHintsKey, _seenFirstHints);
            PlayerPrefs.Save();
        }

        private void HintOnBuildCategory(BuildCategory category)
        {
            if (category.Name == UiText.RoadTransport) ShowFirstHint(FirstHint.Roads, UiText.FirstRoadHint);
            else if (category.Name == UiText.Terraform) ShowFirstHint(FirstHint.Terrain, UiText.FirstTerrainHint);
        }

        private Vector3? FindFirstJammedRoadFocus()
        {
            var city = _worldV2.City;
            city.Roads.CopyEdgeIds(_tutorialEdges);
            for (int i = 0; i < _tutorialEdges.Count; i++)
            {
                var edgeId = _tutorialEdges[i];
                if (!city.Economy.Traffic.IsEdgeJammed(edgeId)) continue;
                if (city.Roads.TryGetEdge(edgeId, out var edge))
                {
                    var mid = edge.Curve.Evaluate(0.5f);
                    return new Vector3(mid.X, mid.Y, mid.Z);
                }
            }
            return null;
        }

        private void UpdateFirstHints()
        {
            if (_worldV2 == null || _previewOutput != null || SettingsOpen) return;
            var city = _worldV2.City;
            if (city.Economy.Traffic.HasTrafficJam && !HasSeenFirstHint(FirstHint.Traffic))
                ShowFirstHint(FirstHint.Traffic, UiText.FirstTrafficHint, FindFirstJammedRoadFocus(), CityOverlayMode.Traffic);
            if (HasSeenFirstHint(FirstHint.DirtyPump)) return;
            city.Buildings.CopyIds(_tutorialBuildings);
            for (int i = 0; i < _tutorialBuildings.Count; i++)
            {
                ref var building = ref city.Buildings.GetSimulationRef(_tutorialBuildings[i]);
                if (!building.DirtyWater || building.Model is not (BuildingModel.WaterPump or BuildingModel.LargeWaterPump)) continue;
                ShowFirstHint(FirstHint.DirtyPump, UiText.FirstDirtyPumpHint,
                    V2.RoadRibbonRenderer.Vector(building.Position), CityOverlayMode.PollutedWater);
                break;
            }
        }

        private void SkipTutorial()
        {
            CancelGesture();
            FinishTutorial();
            RefreshHUD();
        }

        private void FinishTutorial()
        {
            _tutorialActive = false;
            if (_previewOutput == null)
            {
                PlayerPrefs.SetInt(TutorialDoneKey, 1);
                PlayerPrefs.Save();
            }
            SetShown(_questCard, false);
            SetSpotlight(null);
        }

        // Pulses the spotlight on the category the current step needs.
        private void UpdateTutorial()
        {
            if (!_tutorialActive) return;
            if (_spotlightCategory == null) ShowQuestStep(); // the build bar may not have existed yet
            float pulse = 0.45f + 0.55f * Mathf.PingPong(Time.unscaledTime * 1.6f, 1f);
            PulseDockSpotlight(pulse);
        }

        // Called from RefreshHUD: advances past every step the city already satisfies.
        private void UpdateTutorialProgress()
        {
            if (!_tutorialActive) return;
            bool hasRoad = false, hasPoweredPlant = false, hasResidential = false, hasBusiness = false, hasWaterPump = false;
            if (_worldV2 == null) return;
            var world = _worldV2.City;
            hasRoad = world.Roads.EdgeCount > 0;
            world.Buildings.CopyIds(_tutorialBuildings);
            foreach (var id in _tutorialBuildings)
            {
                ref var building = ref world.Buildings.GetSimulationRef(id);
                hasPoweredPlant |= building.Type == CellType.PowerPlant && building.Access.IsValid;
                hasResidential |= building.Type == CellType.Residential;
                hasBusiness |= building.Type is CellType.Commercial or CellType.Industrial;
                hasWaterPump |= building.Model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump;
            }

            int before = _tutorialStep;
            while (_tutorialStep < TutorialSteps)
            {
                bool completed = _tutorialStep switch
                {
                    0 => hasRoad,
                    1 => hasPoweredPlant,
                    2 => hasResidential,
                    3 => hasBusiness,
                    _ => hasWaterPump
                };
                if (!completed) break;
                _tutorialStep++;
            }
            if (_tutorialStep == before) return;

            if (_tutorialStep >= TutorialSteps)
            {
                ShowToast(UiText.TutorialDone, ChipKind.Good, UiIcon.Check);
                FinishTutorial();
                return;
            }
            ShowToast(UiText.QuestDone(UiText.QuestTitles[before]), ChipKind.Good, UiIcon.Check);
            ShowQuestStep();
        }

        private void ShowQuestStep()
        {
            if (_questCard == null) return;
            _questStepText.text = UiText.QuestStep(_tutorialStep + 1, TutorialSteps);
            _questTitle.text = UiText.QuestTitles[_tutorialStep];
            _questBody.text = UiText.QuestBodies[_tutorialStep];
            for (int i = 0; i < TutorialSteps; i++)
            {
                _questDots[i].EnableInClassList("x-quest__dot--done", i < _tutorialStep);
                _questDots[i].EnableInClassList("x-quest__dot--current", i == _tutorialStep);
            }

            string category = _tutorialStep switch
            {
                0 => UiText.RoadTransport,
                1 => UiText.Power,
                4 => UiText.WaterAndSewage,
                _ => UiText.PaintZones
            };
            BuildCategory target = null;
            if (_buildCategories != null)
                foreach (BuildCategory c in _buildCategories)
                    if (c.Name == category) target = c;
            SetSpotlight(target);
        }

        private void SetSpotlight(BuildCategory category)
        {
            _spotlightCategory = category;
            var group = category?.Group;
            SetDockSpotlight(group != null && group == _openBuildCategory?.Group ? category.Tab : group?.DockItem);
        }
    }
}
