using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // First-city tutorial as a quest card (top left): 10 progressive steps, the build-bar category
    // each step needs pulses gold, and each finished step shows a toast. Skippable and replayable
    // from Settings. Also hosts the compact challenge-scenario progress card when playing a scenario.
    public partial class XCityBootstrap
    {
        private const string TutorialDoneKey = "xcity.tutorial";
        private const int TutorialSteps = 10;

        private enum FirstHint { Roads, Slope, Terrain, Traffic, DirtyPump }
        private int _seenFirstHints;
        private const string FirstHintsKey = "xcity.tutorial.firstHints";

        private bool _tutorialActive;
        private bool _tutorialBudgetVisited;
        private int _tutorialStep;
        private Glass _questCard;
        private Label _questStepText;
        private Label _questTitle;
        private Label _questBody;
        private readonly VisualElement[] _questDots = new VisualElement[TutorialSteps];
        private BuildCategory _spotlightCategory;

        // Compact HUD progress card for active challenge scenarios (shares top-left slot with tutorial).
        private Glass _scenarioCard;
        private Label _scenarioHeaderText;
        private Label _scenarioTitleText;
        private Label _scenarioBodyText;
        private (V2.ScenarioKindV2 Kind, V2.ScenarioStatusV2 Status, int Remaining, int MetricA, int MetricB, bool Flag)? _shownScenarioHud;

        private readonly System.Collections.Generic.List<V2.EntityId> _tutorialBuildings = new System.Collections.Generic.List<V2.EntityId>();
        private readonly System.Collections.Generic.List<V2.EntityId> _tutorialEdges = new System.Collections.Generic.List<V2.EntityId>(64);
        private readonly System.Collections.Generic.List<V2.EntityId> _tutorialDistricts = new System.Collections.Generic.List<V2.EntityId>(16);

        private void SetupTutorial(bool preview = false)
        {
            SetupScenarioHud();
            if (!preview)
            {
                if (_previewOutput != null) return;
                _seenFirstHints = PlayerPrefs.GetInt(FirstHintsKey, 0);
                if (PlayerPrefs.GetInt(TutorialDoneKey, 0) != 0) return;
            }

            StartTutorialCard();
        }

        private void StartTutorialCard()
        {
            _tutorialActive = true;
            _tutorialStep = 0;
            _tutorialBudgetVisited = false;

            if (_questCard == null)
            {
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
            }

            bool inScenario = _worldV2 != null && _worldV2.City.Economy.Scenario.HasScenario;
            SetShown(_questCard, !inScenario);
            ShowQuestStep();
        }

        private void RestartTutorial()
        {
            if (_previewOutput == null)
            {
                PlayerPrefs.SetInt(TutorialDoneKey, 0);
                PlayerPrefs.Save();
            }
            if (_hud == null) return;
            StartTutorialCard();
            ShowToast(UiText.TutorialReopened, ChipKind.Neutral, UiIcon.Hint);
            RefreshHUD();
        }

        private void SetupScenarioHud()
        {
            if (_scenarioCard != null || _hud == null) return;
            _scenarioCard = XUi.Panel();
            _scenarioCard.AddToClassList("x-quest");
            var header = HudBox("x-quest__header");
            var heading = HudBox("x-quest__heading");
            heading.Add(_scenarioHeaderText = HudText("", XUi.Caption, "x-quest__step"));
            heading.Add(_scenarioTitleText = HudText("", XUi.Title, "x-inspector__wrap"));
            header.Add(heading);
            _scenarioCard.Add(header);
            _scenarioCard.Add(_scenarioBodyText = HudText("", XUi.Body, "x-inspector__wrap"));
            SetShown(_scenarioCard, false);
            _hud.Add(_scenarioCard);
        }

        private void RefreshScenarioHud()
        {
            if (_worldV2 == null)
            {
                SetShown(_scenarioCard, false);
                return;
            }
            var economy = _worldV2.City.Economy;
            var scenario = economy.Scenario;
            if (!scenario.HasScenario)
            {
                _shownScenarioHud = null;
                SetShown(_scenarioCard, false);
                if (_tutorialActive && _questCard != null) SetShown(_questCard, true);
                return;
            }

            if (_scenarioCard == null) SetupScenarioHud();
            if (_scenarioCard == null) return;

            // Keep top-left clean while a challenge scenario is active.
            if (_questCard != null) SetShown(_questCard, false);
            SetShown(_scenarioCard, true);

            int metricA = 0, metricB = 0;
            bool flag = false;
            switch (scenario.Kind)
            {
                case V2.ScenarioKindV2.TrafficRescue:
                    metricA = economy.EffectiveTrafficFlowPercent;
                    metricB = economy.Population;
                    break;
                case V2.ScenarioKindV2.IslandMetropolis:
                    metricA = economy.Population;
                    metricB = economy.Budget.Net;
                    flag = scenario.HasWaterLink;
                    break;
                case V2.ScenarioKindV2.DebtRecovery:
                    metricA = economy.LoanBalance;
                    metricB = economy.Money;
                    break;
            }

            var state = (scenario.Kind, scenario.Status, scenario.RemainingDays, metricA, metricB, flag);
            if (_shownScenarioHud == state) return;
            _shownScenarioHud = state;

            _scenarioHeaderText.text = scenario.Status switch
            {
                V2.ScenarioStatusV2.Won => UiText.ScenarioHudWon,
                V2.ScenarioStatusV2.Lost => UiText.ScenarioHudLost,
                _ => UiText.ScenarioHudActive(scenario.RemainingDays)
            };
            _scenarioHeaderText.EnableInClassList("x-growth__score--good", scenario.Status == V2.ScenarioStatusV2.Won);
            _scenarioHeaderText.EnableInClassList("x-growth__score--danger", scenario.Status == V2.ScenarioStatusV2.Lost);
            _scenarioTitleText.text = UiText.ScenarioTitle(scenario.Kind);
            _scenarioBodyText.text = scenario.Kind switch
            {
                V2.ScenarioKindV2.TrafficRescue => UiText.ScenarioProgressTraffic(
                    metricA, V2.ScenarioCatalogV2.TrafficRescueTargetFlowPercent,
                    metricB, scenario.RequiredStablePopulation),
                V2.ScenarioKindV2.IslandMetropolis => UiText.ScenarioProgressIsland(
                    metricA, V2.ScenarioCatalogV2.IslandMetropolisTargetPopulation,
                    flag, metricB),
                V2.ScenarioKindV2.DebtRecovery => UiText.ScenarioProgressDebt(
                    metricA, metricB, V2.ScenarioCatalogV2.DebtRecoveryTargetCash),
                _ => ""
            };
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
            if (_worldV2 != null && _worldV2.City.Economy.Scenario.HasScenario) return;
            if (BudgetOpen) _tutorialBudgetVisited = true;
            if (_spotlightCategory == null && _tutorialStep != 7) ShowQuestStep(); // the build bar may not have existed yet
            float pulse = 0.45f + 0.55f * Mathf.PingPong(Time.unscaledTime * 1.6f, 1f);
            PulseDockSpotlight(pulse);
        }

        private static bool HasAdjustedBudgetOrTax(V2.CityEconomyV2 economy)
        {
            if (economy.GetTaxRate(TaxZone.Residential) != TaxRules.DefaultTaxRate ||
                economy.GetTaxRate(TaxZone.Commercial) != TaxRules.DefaultTaxRate ||
                economy.GetTaxRate(TaxZone.Industrial) != TaxRules.DefaultTaxRate)
                return true;

            for (int i = 0; i <= (int)BudgetService.Transit; i++)
            {
                if (economy.GetFunding((BudgetService)i) != 100)
                    return true;
            }
            return false;
        }

        // Called from RefreshHUD: advances past every step the city already satisfies.
        private void UpdateTutorialProgress()
        {
            if (!_tutorialActive) return;
            if (_worldV2 == null) return;
            var world = _worldV2.City;
            if (world.Economy.Scenario.HasScenario) return;
            if (BudgetOpen) _tutorialBudgetVisited = true;

            bool hasRoad = world.Roads.EdgeCount > 0;
            bool hasPoweredPlant = false, hasResidential = false, hasBusiness = false;
            bool hasWaterPump = false, hasSewage = false, hasGarbage = false;

            world.Buildings.CopyIds(_tutorialBuildings);
            for (int i = 0; i < _tutorialBuildings.Count; i++)
            {
                ref var building = ref world.Buildings.GetSimulationRef(_tutorialBuildings[i]);
                hasPoweredPlant |= building.Type == CellType.PowerPlant && building.Access.IsValid;
                hasResidential |= building.Type == CellType.Residential;
                hasBusiness |= building.Type is CellType.Commercial or CellType.Industrial;
                hasWaterPump |= building.Model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump;
                hasSewage |= building.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks;
                hasGarbage |= GarbageCatalog.IsFacility(building.Model);
            }

            bool hasBudgetAdjusted = _tutorialBudgetVisited || HasAdjustedBudgetOrTax(world.Economy);

            bool hasDistrict = world.Districts.HasDistricts;
            bool hasPolicy = world.Economy.GlobalPolicies != CityPolicy.None;
            if (hasDistrict && !hasPolicy)
            {
                world.Districts.CopyDistrictIds(_tutorialDistricts);
                for (int i = 0; i < _tutorialDistricts.Count; i++)
                {
                    if (world.Districts.TryGetSnapshot(_tutorialDistricts[i], out var district) &&
                        (district.PolicyFlags != 0u || district.Specialization != V2.DistrictSpecialization.None))
                    {
                        hasPolicy = true;
                        break;
                    }
                }
            }
            bool hasDistrictAndPolicy = hasDistrict && hasPolicy;
            bool hasTransitRoute = world.Transit.Routes.Count > 0;

            int before = _tutorialStep;
            while (_tutorialStep < TutorialSteps)
            {
                bool completed = _tutorialStep switch
                {
                    0 => hasRoad,
                    1 => hasPoweredPlant,
                    2 => hasResidential,
                    3 => hasBusiness,
                    4 => hasWaterPump,
                    5 => hasSewage,
                    6 => hasGarbage,
                    7 => hasBudgetAdjusted,
                    8 => hasDistrictAndPolicy,
                    _ => hasTransitRoute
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
                2 => UiText.Residential,
                3 => UiText.Commercial,
                4 => UiText.WaterAndSewage,
                5 => UiText.WaterAndSewage,
                6 => UiText.Garbage,
                7 => null,
                8 => UiText.District,
                _ => UiText.BusTransit
            };
            BuildCategory target = null;
            if (category != null && _buildCategories != null)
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
