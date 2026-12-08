using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int DemandSectors = (int)GrowthSector.Count;
        private const int MaxDemandFactors = 6;

        private VisualElement _growthOutlook;
        private readonly int?[] _growthDisplayedScores = new int?[DemandSectors];
        private readonly Label[] _growthScores = new Label[DemandSectors];
        private Label _growthMilestoneTier, _growthMilestoneSummary;
        private VisualElement _growthMilestoneFill;
        private (int Tier, int Population)? _growthShownMilestone;

        private Segmented _demandSectorSelector;
        private int _selectedDemandSector;
        private readonly VisualElement[] _demandFactorRows = new VisualElement[MaxDemandFactors];
        private readonly Label[] _demandFactorSigns = new Label[MaxDemandFactors];
        private readonly Label[] _demandFactorTexts = new Label[MaxDemandFactors];
        private readonly List<V2.EntityId> _demandBuildingIds = new List<V2.EntityId>(128);
        private (long Tick, int Sector, int ResTax, int ComTax, int IndTax, int ResDem, int ComDem, int IndDem, int OffDem)? _demandBreakdownState;

        private bool GrowthOutlookOpen => PopoverOpen(_growthOutlook);

        private void ToggleGrowthOutlook()
        {
            if (MainMenuOpen || BudgetOpen || SettingsOpen || TrainBuilderOpen) return;
            if (GrowthOutlookOpen)
            {
                ClosePopover();
                _audio?.PlayPanel(false);
                return;
            }
            if (_growthOutlook == null) BuildGrowthOutlook();
            CloseBuildPicker();
            OpenPopover(_growthOutlook);
            Array.Clear(_growthDisplayedScores, 0, DemandSectors);
            _growthShownMilestone = null;
            _demandBreakdownState = null;
            RefreshGrowthOutlook();
            _audio?.PlayPanel(true);
        }

        private void BuildGrowthOutlook()
        {
            _growthOutlook = XUi.Panel();
            _growthOutlook.AddToClassList("x-popover");
            _growthOutlook.AddToClassList("x-popover--left");
            _growthOutlook.style.width = 304f;
            _growthOutlook.style.maxWidth = Length.Percent(92f);

            var title = HudText(UiText.GrowthDemandTitle, XUi.Title, "x-popover__title");
            _growthOutlook.Add(title);
            var scroll = CreatePopoverScroll(_growthOutlook);
            string[] zones = { "--zone-residential", "--zone-commercial", "--zone-industrial", "--zone-office" };
            for (int i = 0; i < DemandSectors; i++)
            {
                int sectorIndex = i;
                var row = HudBox("x-growth__row");
                row.pickingMode = PickingMode.Position;
                row.RegisterCallback<ClickEvent>(_ => SelectDemandSector(sectorIndex));
                var dot = HudBox("x-growth__dot");
                dot.AddToClassList("x-demand__fill" + zones[i]);
                row.Add(dot);
                row.Add(HudText(UiText.GrowthSectorName((GrowthSector)i), XUi.Body, "x-growth__name"));
                _growthScores[i] = HudText("", XUi.Body, "x-growth__score");
                row.Add(_growthScores[i]);
                scroll.Add(row);
            }

            // CS2-style 4-group demand breakdown selector + factor list + quick-jump actions.
            var breakdown = new VisualElement { pickingMode = PickingMode.Ignore };
            breakdown.style.marginTop = 8f;
            breakdown.style.paddingTop = 8f;
            breakdown.style.borderTopWidth = 1f;
            breakdown.style.borderTopColor = new Color(1f, 1f, 1f, 0.12f);

            _demandSectorSelector = new Segmented(UiText.GrowthSectorTabs, SelectDemandSector);
            _demandSectorSelector.Selected = _selectedDemandSector;
            _demandSectorSelector.style.marginBottom = 6f;
            for (int i = 0; i < _demandSectorSelector.childCount; i++)
            {
                var item = _demandSectorSelector[i];
                item.style.flexGrow = 1f;
                item.style.flexShrink = 1f;
                item.style.paddingLeft = 4f;
                item.style.paddingRight = 4f;
                item.style.fontSize = 11f;
                item.style.minWidth = 0f;
            }
            breakdown.Add(_demandSectorSelector);

            var factorsTitle = HudText(UiText.GrowthFactorsTitle, XUi.Caption);
            factorsTitle.style.marginBottom = 4f;
            breakdown.Add(factorsTitle);

            for (int i = 0; i < MaxDemandFactors; i++)
            {
                var fRow = new VisualElement { pickingMode = PickingMode.Ignore };
                fRow.style.flexDirection = FlexDirection.Row;
                fRow.style.alignItems = Align.FlexStart;
                fRow.style.marginBottom = 3f;

                var sign = HudText("", XUi.Body);
                sign.style.width = 16f;
                sign.style.flexShrink = 0f;
                sign.style.marginRight = 4f;
                sign.style.paddingLeft = 0f;
                sign.style.paddingRight = 0f;
                sign.style.paddingTop = 0f;
                sign.style.paddingBottom = 0f;
                sign.style.unityTextAlign = TextAnchor.MiddleCenter;

                var text = HudText("", XUi.Secondary);
                text.style.flexGrow = 1f;
                text.style.flexShrink = 1f;
                text.style.whiteSpace = WhiteSpace.Normal;
                text.style.paddingLeft = 0f;
                text.style.paddingRight = 0f;
                text.style.paddingTop = 0f;
                text.style.paddingBottom = 0f;

                fRow.Add(sign);
                fRow.Add(text);
                SetShown(fRow, false);
                breakdown.Add(fRow);

                _demandFactorRows[i] = fRow;
                _demandFactorSigns[i] = sign;
                _demandFactorTexts[i] = text;
            }

            var actions = new VisualElement { pickingMode = PickingMode.Ignore };
            actions.style.flexDirection = FlexDirection.Row;
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 6f;

            var taxJump = XUi.Button(UiText.GrowthJumpTaxes, JumpToBudgetTaxes, ButtonKind.Secondary);
            StyleCompactDemandJump(taxJump);
            taxJump.style.marginRight = 6f;
            actions.Add(taxJump);

            var housingJump = XUi.Button(UiText.GrowthJumpHousing, JumpToHousingDiagnostics, ButtonKind.Secondary);
            StyleCompactDemandJump(housingJump);
            actions.Add(housingJump);

            breakdown.Add(actions);
            scroll.Add(breakdown);

            var milestone = HudBox("x-growth__milestone");
            var head = HudBox("x-milestone__head");
            head.Add(HudText(UiText.MilestoneTitle, XUi.Caption));
            _growthMilestoneTier = HudText("", XUi.Caption, "x-milestone__tier");
            head.Add(_growthMilestoneTier);
            milestone.Add(head);
            var track = HudBox("x-milestone__track");
            _growthMilestoneFill = HudBox("x-milestone__fill");
            track.Add(_growthMilestoneFill);
            milestone.Add(track);
            _growthMilestoneSummary = HudText("", XUi.Secondary, "x-milestone__summary");
            milestone.Add(_growthMilestoneSummary);
            var roadmapBtn = XUi.Button("Xem lộ trình cấp đô thị", OpenMilestoneRoadmap, ButtonKind.Secondary);
            StyleCompactDemandJump(roadmapBtn);
            roadmapBtn.style.marginTop = 6f;
            milestone.Add(roadmapBtn);
            scroll.Add(milestone);
        }

        private ModalScreen _milestoneRoadmapModal;
        private Label _roadmapHeaderSummary;
        private readonly VisualElement[] _roadmapCards = new VisualElement[V2.CityMilestoneV2.TierCount];
        private readonly Label[] _roadmapBadges = new Label[V2.CityMilestoneV2.TierCount];
        private readonly VisualElement[] _roadmapProgressTracks = new VisualElement[V2.CityMilestoneV2.TierCount];
        private readonly VisualElement[] _roadmapProgressFills = new VisualElement[V2.CityMilestoneV2.TierCount];
        private bool MilestoneRoadmapOpen => _milestoneRoadmapModal != null && _milestoneRoadmapModal.Shown;

        private void OpenMilestoneRoadmap()
        {
            ClosePopover();
            if (BudgetOpen) ToggleBudget();
            if (_milestoneRoadmapModal == null) BuildMilestoneRoadmapModal();
            RefreshMilestoneRoadmap();
            _milestoneRoadmapModal.Show();
            _audio?.PlayPanel(true);
        }

        private void CloseMilestoneRoadmap()
        {
            if (_milestoneRoadmapModal == null || !_milestoneRoadmapModal.Shown) return;
            _milestoneRoadmapModal.Hide();
            _audio?.PlayPanel(false);
        }

        private void BuildMilestoneRoadmapModal()
        {
            _milestoneRoadmapModal = new ModalScreen(_ui, "x-milestone-roadmap", CloseMilestoneRoadmap);
            var panel = _milestoneRoadmapModal.Panel;
            panel.style.maxWidth = 920f;
            panel.style.width = Length.Percent(92f);
            panel.Add(PanelKit.Header(XUi.Text("Lộ trình cấp đô thị", XUi.DialogTitle), CloseMilestoneRoadmap));

            var summaryRow = new VisualElement { pickingMode = PickingMode.Ignore };
            summaryRow.style.flexDirection = FlexDirection.Row;
            summaryRow.style.alignItems = Align.Center;
            summaryRow.style.justifyContent = Justify.SpaceBetween;
            summaryRow.style.flexWrap = Wrap.Wrap;
            summaryRow.style.marginBottom = 10f;
            _roadmapHeaderSummary = XUi.Text("", XUi.Secondary);
            _roadmapHeaderSummary.style.flexGrow = 1f;
            summaryRow.Add(_roadmapHeaderSummary);
            var mapButton = XUi.Button("Mở rộng bản đồ", () =>
            {
                CloseMilestoneRoadmap();
                OpenWorldMap();
            }, ButtonKind.Primary);
            summaryRow.Add(mapButton);
            panel.Add(summaryRow);

            var timeline = new ScrollView(ScrollViewMode.Horizontal)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden
            };
            timeline.AddToClassList("x-scroll");
            timeline.contentContainer.style.flexDirection = FlexDirection.Row;
            timeline.contentContainer.style.alignItems = Align.Stretch;
            timeline.style.marginBottom = 4f;

            for (int i = 0; i < V2.CityMilestoneV2.TierCount; i++)
            {
                var tier = V2.CityMilestoneV2.GetTier(i);
                int prevTiles = i > 0 ? V2.CityMilestoneV2.GetTier(i - 1).TileUnlockCount : 0;
                int deltaTiles = tier.TileUnlockCount - prevTiles;

                var card = PanelKit.Box("x-card");
                card.style.width = 212f;
                card.style.flexShrink = 0f;
                card.style.marginRight = i + 1 < V2.CityMilestoneV2.TierCount ? 10f : 0f;
                card.style.paddingTop = 10f;
                card.style.paddingBottom = 10f;
                card.style.paddingLeft = 12f;
                card.style.paddingRight = 12f;
                card.style.borderTopWidth = card.style.borderBottomWidth = card.style.borderLeftWidth = card.style.borderRightWidth = 1.5f;

                var badge = XUi.Text("", XUi.Caption);
                badge.style.marginBottom = 4f;
                card.Add(badge);

                var name = XUi.Text(UiText.CityMilestoneTierLabel(i), XUi.Title);
                name.style.whiteSpace = WhiteSpace.Normal;
                card.Add(name);

                var sub = XUi.Text(UiText.CityMilestoneNameEn(i), XUi.Secondary);
                sub.style.marginBottom = 6f;
                card.Add(sub);

                var popLine = XUi.Text(i == 0 ? "Dân số: Khởi đầu" : $"Dân số mục tiêu: {tier.Population:N0}", XUi.Body);
                card.Add(popLine);

                var rewardLine = XUi.Text(tier.Reward > 0 ? $"Thưởng ngân sách: +${tier.Reward:N0}" : "Thưởng ngân sách: —", XUi.Body);
                rewardLine.style.marginTop = 2f;
                card.Add(rewardLine);

                string tileText = i == 0
                    ? $"Ô bản đồ: {tier.TileUnlockCount}/{V2.CityMilestoneV2.TotalMapTiles} ô khởi đầu"
                    : $"Ô bản đồ: {tier.TileUnlockCount}/{V2.CityMilestoneV2.TotalMapTiles} (+{deltaTiles} ô mới)";
                var tileLine = XUi.Text(tileText, XUi.Body);
                tileLine.style.marginTop = 2f;
                card.Add(tileLine);

                var perkLine = XUi.Text(UiText.CityMilestonePerk(i), XUi.Secondary);
                perkLine.style.whiteSpace = WhiteSpace.Normal;
                perkLine.style.marginTop = 6f;
                perkLine.style.flexGrow = 1f;
                card.Add(perkLine);

                var track = PanelKit.Box("x-milestone__track");
                track.style.marginTop = 8f;
                var fill = PanelKit.Box("x-milestone__fill");
                track.Add(fill);
                card.Add(track);

                timeline.Add(card);
                _roadmapCards[i] = card;
                _roadmapBadges[i] = badge;
                _roadmapProgressTracks[i] = track;
                _roadmapProgressFills[i] = fill;
            }
            panel.Add(timeline);
        }

        private void RefreshMilestoneRoadmap()
        {
            var economy = _worldV2?.City.Economy;
            if (economy == null || _roadmapHeaderSummary == null) return;
            int reached = economy.HighestMilestoneReached;
            int pop = economy.Population;
            _roadmapHeaderSummary.text =
                $"{UiText.CityMilestoneTierLabel(reached)} · Dân số: {pop:N0} · Ô bản đồ: {economy.UnlockedTileCount}/{economy.MaxUnlockedTiles} (tối đa {V2.CityEconomyV2.MapTileCount})";

            for (int i = 0; i < V2.CityMilestoneV2.TierCount; i++)
            {
                bool isReached = i <= reached;
                bool isNext = i == reached + 1;
                var card = _roadmapCards[i];
                var badge = _roadmapBadges[i];
                var track = _roadmapProgressTracks[i];
                var fill = _roadmapProgressFills[i];

                Color borderColor = isReached
                    ? new Color(0.32f, 0.78f, 0.52f, 0.85f)
                    : isNext
                        ? new Color(0.95f, 0.78f, 0.28f, 0.9f)
                        : new Color(1f, 1f, 1f, 0.14f);
                card.style.borderTopColor = card.style.borderBottomColor = card.style.borderLeftColor = card.style.borderRightColor = borderColor;

                badge.text = isReached ? "✓ ĐÃ ĐẠT" : isNext ? "▶ MỐC KẾ TIẾP" : "CHƯA MỞ";
                badge.style.color = isReached
                    ? new Color(0.45f, 0.90f, 0.62f, 1f)
                    : isNext
                        ? new Color(0.98f, 0.82f, 0.36f, 1f)
                        : new Color(0.68f, 0.74f, 0.80f, 0.85f);

                PanelKit.Show(track, isReached || isNext);
                if (isReached)
                {
                    fill.style.width = Length.Percent(100f);
                }
                else if (isNext)
                {
                    float progress = V2.CityMilestoneV2.ProgressToNext(reached, pop);
                    fill.style.width = Length.Percent(progress * 100f);
                }
            }
        }

        private static void StyleCompactDemandJump(Button button)
        {
            button.style.height = 28f;
            button.style.paddingLeft = 10f;
            button.style.paddingRight = 10f;
            button.style.marginTop = 2f;
            button.style.marginBottom = 2f;
            button.style.fontSize = 11f;
            button.style.flexGrow = 1f;
        }

        private void SelectDemandSector(int index)
        {
            if (index < 0 || index >= DemandSectors) return;
            _selectedDemandSector = index;
            if (_demandSectorSelector != null && _demandSectorSelector.Selected != index)
                _demandSectorSelector.Selected = index;
            _demandBreakdownState = null;
            RefreshGrowthOutlook();
            _audio?.PlayBuild();
        }

        private void JumpToBudgetTaxes()
        {
            ClosePopover();
            if (!BudgetOpen) ToggleBudget();
            if (BudgetOpen) ShowBudgetTab(policies: false);
        }

        private void JumpToHousingDiagnostics()
        {
            ClosePopover();
            if (!BudgetOpen) ToggleBudget();
            if (BudgetOpen)
            {
                ShowStatisticsTab();
                ShowHousing(true);
            }
        }

        private void RefreshGrowthOutlook()
        {
            if (!GrowthOutlookOpen) return;
            if (MainMenuOpen || BudgetOpen || SettingsOpen || TrainBuilderOpen)
            {
                ClosePopover();
                return;
            }

            var economy = _worldV2?.City.Economy;
            if (economy == null) return;
            for (int i = 0; i < DemandSectors; i++)
            {
                int score = (GrowthSector)i switch
                {
                    GrowthSector.Housing => economy.ResidentialDemand,
                    GrowthSector.Retail => economy.CommercialDemand,
                    GrowthSector.Office => economy.OfficeDemand,
                    _ => economy.IndustrialDemand
                };
                if (_growthDisplayedScores[i] == score) continue;
                _growthDisplayedScores[i] = score;
                _growthScores[i].text = score.ToString("+#,##0;-#,##0;0");
                _growthScores[i].EnableInClassList("x-growth__score--good", score > 0);
                _growthScores[i].EnableInClassList("x-growth__score--danger", score < 0);
            }

            var breakdownKey = (
                economy.TickCount,
                _selectedDemandSector,
                economy.ResidentialTaxRate,
                economy.CommercialTaxRate,
                economy.IndustrialTaxRate,
                economy.ResidentialDemand,
                economy.CommercialDemand,
                economy.IndustrialDemand,
                economy.OfficeDemand);
            if (_demandBreakdownState != breakdownKey)
            {
                _demandBreakdownState = breakdownKey;
                RefreshDemandBreakdown(economy);
            }

            var milestoneState = (economy.HighestMilestoneReached, economy.Population);
            if (_growthShownMilestone != milestoneState && _growthMilestoneTier != null)
            {
                _growthShownMilestone = milestoneState;
                int tier = economy.HighestMilestoneReached;
                _growthMilestoneTier.text = UiText.CityMilestoneTierLabel(tier);
                _growthMilestoneTier.tooltip = UiText.CityMilestoneTierLabelEn(tier);
                _growthMilestoneSummary.text = UiText.MilestoneProgressSummary(tier, economy.Population);
                float progress = V2.CityMilestoneV2.ProgressToNext(tier, economy.Population);
                _growthMilestoneFill.style.width = Length.Percent(progress * 100f);
            }
        }

        private void RefreshDemandBreakdown(V2.CityEconomyV2 economy)
        {
            var city = _worldV2.City;
            city.Buildings.CopyIds(_demandBuildingIds);

            int retailJobs = 0, industryJobs = 0, publicJobs = 0;
            int housingCapacity = 0, readyVacancies = 0, resCount = 0;
            float resPollutionSum = 0f, resLandValueSum = 0f;

            for (int i = 0; i < _demandBuildingIds.Count; i++)
            {
                ref var b = ref city.Buildings.GetSimulationRef(_demandBuildingIds[i]);
                if (b.Type == CellType.BuildingPart) continue;
                var facts = V2.UtilitiesV2.Facts(b);
                if (b.Type == CellType.Residential)
                {
                    int cap = HousingRules.Capacity(facts);
                    housingCapacity += cap;
                    if (b.Access.IsValid && b.Powered && b.Watered && b.Sewered && !b.DirtyWater)
                        readyVacancies += Math.Max(0, cap - b.ResidentCount);
                    resCount++;
                    resPollutionSum += economy.Fields.SampleAirPollution(b.Footprint.Center);
                    resLandValueSum += economy.EffectiveLandValue(b.Footprint.Center);
                }
                else if (b.Type == CellType.Commercial)
                {
                    retailJobs += ServiceCatalog.Jobs(facts);
                }
                else if (b.Type == CellType.Industrial)
                {
                    industryJobs += ServiceCatalog.Jobs(facts);
                }
                else if (b.Powered)
                {
                    publicJobs += ServiceCatalog.Jobs(facts);
                }
            }

            int totalJobs = retailJobs + industryJobs + publicJobs;
            int wantedJobs = economy.Workers * 110 / 100 + 20;
            int wantedRetail = wantedJobs * 35 / 100;
            bool wasteBacklog = economy.Services.GarbageProduced > economy.Services.GarbageCollected &&
                economy.Services.GarbageProduced > 0;
            bool powerShortage = economy.Utilities.UnpoweredZones > 0 || economy.WaitingZones(V2.ZoneGrowthReason.NoPower) > 0;
            bool waterShortage = economy.Utilities.UnwateredZones > 0 || economy.WaitingZones(V2.ZoneGrowthReason.NoWater) > 0;
            bool sewageShortage = economy.WaitingZones(V2.ZoneGrowthReason.NoSewage) > 0;

            int count = 0;
            switch ((GrowthSector)_selectedDemandSector)
            {
                case GrowthSector.Housing:
                    AddTaxFactor(ref count, economy.ResidentialTaxRate);
                    if (totalJobs > economy.Workers)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorOpenJobs(totalJobs - economy.Workers));
                    else if (economy.Workers > totalJobs + 10)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorJobShortage);

                    if (housingCapacity > 0 && readyVacancies <= Math.Max(4, economy.Population / 20))
                        AddDemandFactor(ref count, 1, UiText.DemandFactorLowVacancy);
                    else if (readyVacancies > Math.Max(12, economy.Population / 5))
                        AddDemandFactor(ref count, -1, UiText.DemandFactorHighVacancy(readyVacancies));

                    if (economy.Population > 0)
                    {
                        if (economy.Happiness >= 70)
                            AddDemandFactor(ref count, 1, UiText.DemandFactorHighHappiness(economy.Happiness));
                        else if (economy.Happiness < 45)
                            AddDemandFactor(ref count, -1, UiText.DemandFactorLowHappiness(economy.Happiness));
                    }

                    if (powerShortage) AddDemandFactor(ref count, -1, UiText.DemandFactorNoPower);
                    if (waterShortage) AddDemandFactor(ref count, -1, UiText.DemandFactorNoWater);
                    if (sewageShortage) AddDemandFactor(ref count, -1, UiText.DemandFactorNoSewage);
                    if (economy.WaitingForHearse > 0)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorHearseWait(economy.WaitingForHearse));

                    if (resCount > 0)
                    {
                        float avgPol = resPollutionSum / resCount;
                        float avgLand = resLandValueSum / resCount;
                        if (avgPol >= 25f) AddDemandFactor(ref count, -1, UiText.DemandFactorAirPollution);
                        else if (avgLand >= 60f) AddDemandFactor(ref count, 1, UiText.DemandFactorHighLandValue);
                    }
                    break;

                case GrowthSector.Retail:
                    AddTaxFactor(ref count, economy.CommercialTaxRate);
                    if (wantedRetail > retailJobs)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorShopperDemand);
                    else if (retailJobs > wantedRetail + 10)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorRetailOversupply);

                    if (economy.Workers > totalJobs)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorWorkforceReady);
                    else if (totalJobs > economy.Workers + 15)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorWorkerShortage);

                    if (economy.Traffic.HasTrafficJam)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorTrafficJam);
                    if (wasteBacklog)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorUncollectedWaste);
                    if (powerShortage)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorNoPower);
                    if (waterShortage)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorNoWater);
                    break;

                case GrowthSector.Industry:
                    AddTaxFactor(ref count, economy.IndustrialTaxRate);
                    int wantedIndustry = wantedJobs - wantedRetail;
                    int currentIndustry = industryJobs + publicJobs;
                    if (wantedIndustry > currentIndustry)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorIndustryNeeded);
                    else if (currentIndustry > wantedIndustry + 10)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorIndustrySaturated);

                    if (economy.Workers > totalJobs)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorWorkforceReady);
                    else if (totalJobs > economy.Workers + 15)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorWorkerShortage);

                    if (economy.Traffic.HasTrafficJam)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorTrafficJam);
                    if (powerShortage)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorNoPower);
                    if (waterShortage)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorNoWater);
                    if (wasteBacklog)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorUncollectedWaste);
                    break;

                default: // GrowthSector.Office
                    AddTaxFactor(ref count, economy.CommercialTaxRate);
                    int wantedOffice = economy.UniversityResidents * 60 / 100 +
                        Math.Max(0, economy.EducatedResidents - economy.UniversityResidents) * 15 / 100;
                    if (wantedOffice == 0 && economy.OfficeJobs == 0)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorNeedEducated);
                    else if (wantedOffice > economy.OfficeJobs)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorEducatedWorkforce(economy.EducatedResidents));
                    else if (economy.OfficeJobs > wantedOffice + 5)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorOfficeSaturated);

                    if (economy.UniversityResidents > 0)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorUniversityWorkforce(economy.UniversityResidents));
                    if (economy.Happiness >= 70)
                        AddDemandFactor(ref count, 1, UiText.DemandFactorAttractiveCity);
                    if (powerShortage)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorNoPower);
                    if (economy.Traffic.HasTrafficJam)
                        AddDemandFactor(ref count, -1, UiText.DemandFactorTrafficJam);
                    break;
            }

            if (count == 0)
                AddDemandFactor(ref count, 0, UiText.DemandFactorBalanced);

            for (int i = count; i < MaxDemandFactors; i++)
                SetShown(_demandFactorRows[i], false);
        }

        private void AddTaxFactor(ref int count, int taxRate)
        {
            if (taxRate < TaxRules.DefaultTaxRate)
                AddDemandFactor(ref count, 1, UiText.DemandFactorTaxLow(taxRate));
            else if (taxRate > TaxRules.DefaultTaxRate)
                AddDemandFactor(ref count, -1, UiText.DemandFactorTaxHigh(taxRate));
        }

        private void AddDemandFactor(ref int count, int polarity, string text)
        {
            if (count >= MaxDemandFactors) return;
            var sign = _demandFactorSigns[count];
            var label = _demandFactorTexts[count];
            sign.text = polarity > 0 ? "+" : polarity < 0 ? "-" : "·";
            sign.EnableInClassList("x-growth__score--good", polarity > 0);
            sign.EnableInClassList("x-growth__score--danger", polarity < 0);
            label.text = text;
            label.EnableInClassList("x-growth__score--good", polarity > 0);
            label.EnableInClassList("x-growth__score--danger", polarity < 0);
            SetShown(_demandFactorRows[count], true);
            count++;
        }
    }
}
