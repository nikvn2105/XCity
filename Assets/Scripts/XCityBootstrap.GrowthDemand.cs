using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int DemandSectors = (int)GrowthSector.Count;
        private VisualElement _growthOutlook;
        private readonly int?[] _growthDisplayedScores = new int?[DemandSectors];
        private readonly Label[] _growthScores = new Label[DemandSectors];
        private Label _growthMilestoneTier, _growthMilestoneSummary;
        private VisualElement _growthMilestoneFill;
        private (int Tier, int Population)? _growthShownMilestone;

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
            System.Array.Clear(_growthDisplayedScores, 0, DemandSectors);
            _growthShownMilestone = null;
            RefreshGrowthOutlook();
            _audio?.PlayPanel(true);
        }

        private void BuildGrowthOutlook()
        {
            _growthOutlook = XUi.Panel();
            _growthOutlook.AddToClassList("x-popover");
            _growthOutlook.AddToClassList("x-popover--left");
            var title = HudText(UiText.GrowthDemandTitle, XUi.Title, "x-popover__title");
            _growthOutlook.Add(title);
            var scroll = CreatePopoverScroll(_growthOutlook);
            string[] zones = { "--zone-residential", "--zone-commercial", "--zone-industrial", "--zone-office" };
            for (int i = 0; i < DemandSectors; i++)
            {
                var row = HudBox("x-growth__row");
                var dot = HudBox("x-growth__dot");
                dot.AddToClassList("x-demand__fill" + zones[i]);
                row.Add(dot);
                row.Add(HudText(UiText.GrowthSectorName((GrowthSector)i), XUi.Body, "x-growth__name"));
                _growthScores[i] = HudText("", XUi.Body, "x-growth__score");
                row.Add(_growthScores[i]);
                scroll.Add(row);
            }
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
            scroll.Add(milestone);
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
    }
}
