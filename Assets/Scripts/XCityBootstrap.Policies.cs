using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly CityPolicy[] Policies = { CityPolicy.TaxIncentive, CityPolicy.Recycling };
        private readonly Button[] _policyDistrictRows = new Button[CitySimulation.MaxDistricts + 1];
        private readonly Image[] _policyDistrictColors = new Image[CitySimulation.MaxDistricts + 1];
        private readonly Text[] _policyDistrictNames = new Text[CitySimulation.MaxDistricts + 1];
        private readonly Button[,] _policyToggles = new Button[2, 2];
        private readonly Text[,] _policyToggleText = new Text[2, 2];
        private RectTransform _policyPage, _districtPolicies;
        private Text _policyDistrictHeading, _policyDistrictEmpty;
        private int _policyDistrict, _shownPolicyDistrict = -1;
        private int _policyRevision = -1, _policyDistrictRevision = -1;

        private void OpenDistrictPolicies(int district)
        {
            if (_city.GetDistrict(district).id == 0) return;
            CancelGesture();
            CloseBuildPicker();
            if (_budgetPanel == null) BuildBudgetPanel();
            _budgetPanel.SetActive(true);
            _budgetPanel.transform.SetAsLastSibling();
            _policyDistrict = district;
            ShowBudgetTab(policies: true);
        }

        private void BuildPolicyPage()
        {
            _policyPage = BuildRect(_budgetPanel.transform, "Policies", Vector2.zero, Vector2.one,
                new Vector2(20f, 16f), new Vector2(-20f, -110f));

            var selector = BuildRect(_policyPage, "DistrictSelector", Vector2.zero, new Vector2(0f, 1f),
                Vector2.zero, new Vector2(207f, 0f));
            AddPolicyColumn(selector);
            PolicyHeading(selector, UiText.District);
            Transform districts = CreateDistrictList(selector, out _);
            _policyDistrictEmpty = PolicyHeading(districts, UiText.NoPolicyDistricts);
            _policyDistrictEmpty.color = UiTheme.TextMuted;
            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
            {
                int scope = id;
                _policyDistrictRows[id] = AddDistrictChoice(districts, () =>
                {
                    _policyDistrict = scope;
                    RefreshPolicyPage();
                }, out _policyDistrictColors[id], out _policyDistrictNames[id]);
            }

            RectTransform detail = BuildRect(_policyPage, "PolicyDetails", Vector2.zero, Vector2.one,
                new Vector2(223f, 0f), Vector2.zero);
            AddPolicyColumn(detail);
            AddPolicySection(detail, UiText.CityWidePolicies, 0);
            _districtPolicies = BuildRect(detail, "DistrictPolicies", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddPolicyColumn(_districtPolicies);
            _policyDistrictHeading = AddPolicySection(_districtPolicies, "", 1);
            _policyDistrictHeading.supportRichText = false;
        }

        private static void AddPolicyColumn(Transform parent)
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 5f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
        }

        private static Text PolicyHeading(Transform parent, string name)
        {
            Text label = DistrictLabel(parent, name, 0f, UiTheme.SmallSize);
            label.alignment = TextAnchor.MiddleLeft;
            label.fontStyle = FontStyle.Bold;
            label.GetComponent<LayoutElement>().minHeight = 24f;
            return label;
        }

        private Text AddPolicySection(Transform parent, string heading, int section)
        {
            Text label = PolicyHeading(parent, heading);
            AddPolicyRow(parent, section, 0, UiText.TaxIncentive, UiText.TaxIncentiveDescription,
                UiText.TaxIncentiveFee);
            AddPolicyRow(parent, section, 1, UiText.RecyclingPolicy, UiText.RecyclingPolicyDescription,
                UiText.RecyclingPolicyFee);
            return label;
        }

        private void AddPolicyRow(Transform parent, int section, int index, string name, string description, string fee)
        {
            GameObject card = CreatePanel(parent, "Policy", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, UiTheme.Inset);
            UiTheme.Round(card.GetComponent<Image>(), outline: false);
            card.AddComponent<LayoutElement>().minHeight = 76f;

            Text heading = BuildLabel(card.transform, name, UiTheme.SmallSize, new Vector2(0f, 1f), Vector2.one,
                new Vector2(10f, -26f), new Vector2(-168f, -4f), TextAnchor.MiddleLeft);
            heading.fontStyle = FontStyle.Bold;
            Text cost = BuildLabel(card.transform, fee, UiTheme.TinySize, new Vector2(0f, 1f), Vector2.one,
                new Vector2(10f, -45f), new Vector2(-168f, -26f), TextAnchor.MiddleLeft);
            cost.color = UiTheme.TextSoft;
            Text detail = BuildLabel(card.transform, description, UiTheme.TinySize, Vector2.zero, Vector2.right,
                new Vector2(10f, 4f), new Vector2(-10f, 31f), TextAnchor.MiddleLeft);
            detail.color = UiTheme.TextSoft;
            detail.resizeTextForBestFit = false;
            detail.verticalOverflow = VerticalWrapMode.Overflow;

            Button toggle = DistrictButton(card.transform, "", () =>
            {
                int scope = section == 0 ? 0 : _policyDistrict;
                if ((section != 0 && scope == 0) || !PolicyToggle.TryToggle(_city, scope, Policies[index])) return;
                _cityDirty = true;
                _audio?.PlayBuild();
                RefreshHUD();
            });
            Place((RectTransform)toggle.transform, Vector2.one, Vector2.one,
                new Vector2(-162f, -UiTheme.MinTouch - 3f), new Vector2(-6f, -3f));
            _policyToggles[section, index] = toggle;
            _policyToggleText[section, index] = toggle.GetComponentInChildren<Text>();
        }

        private void RefreshPolicyPage()
        {
            bool districtsChanged = _policyDistrictRevision != _city.DistrictVersion;
            if (!districtsChanged && _policyRevision == _city.PolicyVersion && _shownPolicyDistrict == _policyDistrict)
                return;

            if (districtsChanged)
            {
                int first = 0;
                for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
                {
                    DistrictData district = _city.GetDistrict(id);
                    _policyDistrictRows[id].gameObject.SetActive(district.id != 0);
                    if (district.id == 0) continue;
                    if (first == 0) first = id;
                    _policyDistrictNames[id].text = district.name;
                    _policyDistrictColors[id].color = DistrictOverlayLayer.DistrictColor(district.color);
                }
                if (_city.GetDistrict(_policyDistrict).id == 0) _policyDistrict = first;
                _policyDistrictEmpty.gameObject.SetActive(first == 0);
            }

            _policyDistrictRevision = _city.DistrictVersion;
            _policyRevision = _city.PolicyVersion;
            _shownPolicyDistrict = _policyDistrict;
            _districtPolicies.gameObject.SetActive(_policyDistrict != 0);
            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
                _policyDistrictRows[id].image.color = id == _policyDistrict ? UiTheme.Active : UiTheme.Button;
            if (_policyDistrict != 0)
                _policyDistrictHeading.text = _city.GetDistrict(_policyDistrict).name;

            for (int i = 0; i < Policies.Length; i++)
            {
                RefreshToggle(0, i, 0);
                if (_policyDistrict != 0) RefreshToggle(1, i, _policyDistrict);
            }
        }

        private void RefreshToggle(int section, int index, int scope)
        {
            CityPolicy policy = Policies[index];
            bool inherited = PolicyToggle.IsInherited(_city, scope, policy);
            bool enabled = _city.HasPolicy(scope, policy);
            Button button = _policyToggles[section, index];
            button.interactable = !inherited;
            button.image.color = inherited ? UiTheme.ButtonLocked : enabled ? UiTheme.Active : UiTheme.Button;
            Text label = _policyToggleText[section, index];
            label.color = inherited ? UiTheme.TextMuted : UiTheme.Text;
            label.text = inherited ? UiText.PolicyInherited : enabled ? UiText.PolicyOn : UiText.PolicyOff;
        }
    }
}
