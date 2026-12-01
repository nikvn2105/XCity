using System;

namespace XCity
{
    internal enum GrowthSector { Housing, Retail, Industry, Office, Count }
    internal enum GrowthReason
    {
        None, JobsAvailable, JobsScarce, ReadyHomes, Tax,
        RetailGap, Customers, GoodsShortage,
        IndustryGap, FreightBlocked, IndustrialStaff, LocalSuppliers,
        Graduates, OfficeStaff
    }

    internal struct GrowthFactor
    {
        internal GrowthReason Reason;
        internal int Points;
    }

    internal struct GrowthOutlook
    {
        internal int Score;
        internal GrowthFactor First, Second, Third;

        internal void Add(GrowthReason reason, int points)
        {
            if (points == 0) return;
            var factor = new GrowthFactor { Reason = reason, Points = points };
            int weight = Math.Abs(points);
            if (weight > Math.Abs(First.Points))
            {
                Third = Second;
                Second = First;
                First = factor;
            }
            else if (weight > Math.Abs(Second.Points))
            {
                Third = Second;
                Second = factor;
            }
            else if (weight > Math.Abs(Third.Points)) Third = factor;
        }
    }

    [Serializable]
    internal struct GrowthPressure
    {
        public int shopShortage, blockedFreight, vacantIndustry, vacantOffice;

        internal void Accumulate(GrowthPressure other, int sign)
        {
            shopShortage += other.shopShortage * sign;
            blockedFreight += other.blockedFreight * sign;
            vacantIndustry += other.vacantIndustry * sign;
            vacantOffice += other.vacantOffice * sign;
        }

        internal bool IsValid => shopShortage is >= 0 and <= 100 && blockedFreight is >= 0 and <= 100 &&
            vacantIndustry is >= 0 and <= 100 && vacantOffice is >= 0 and <= 100;
    }

    public sealed partial class CitySimulation
    {
        internal const int GrowthDemandSchemaVersion = BudgetLedgerSchemaVersion + 1;
        internal const int GrowthWindow = 12;
        private readonly GrowthPressure[] _growthSamples = new GrowthPressure[GrowthWindow];
        private int _growthSampleStart, _growthSampleCount;
        private GrowthPressure _growthPressureSum;
        private readonly GrowthOutlook[] _growthOutlooks = new GrowthOutlook[(int)GrowthSector.Count];

        internal GrowthOutlook GrowthDemand(GrowthSector sector) => _growthOutlooks[(int)sector];

        private struct GrowthBusiness
        {
            internal int Retail, Industry, Office;
            internal int RetailMissingGoods, IndustryBlocked, IndustryVacant, OfficeVacant;

            internal GrowthPressure Pressure() => new GrowthPressure
            {
                shopShortage = Share(RetailMissingGoods, Retail),
                blockedFreight = Share(IndustryBlocked, Industry),
                vacantIndustry = Share(IndustryVacant, Industry),
                vacantOffice = Share(OfficeVacant, Office)
            };

            private static int Share(int part, int total) => (int)((long)part * 100 / Math.Max(12, total));
        }

        private void CountGrowthBusiness(ref GrowthBusiness business, int x, int z, CityCell cell, int jobs)
        {
            if (jobs == 0) return;
            if (cell.Type == CellType.Industrial)
            {
                business.Industry += jobs;
                if (CannotShipCargo(x, z)) business.IndustryBlocked += jobs;
                business.IndustryVacant += Math.Max(0, jobs - ReachableJobsAt(x, z, jobs, cell));
            }
            else if (cell.Type == CellType.Commercial)
            {
                if (IsOffice(cell.Model))
                {
                    business.Office += jobs;
                    int reachable = Math.Min(jobs, ReachableJobsAt(x, z, jobs, cell));
                    business.OfficeVacant += jobs - reachable * QualificationFill(cell.Model, cell.Type) / 100;
                }
                else
                {
                    business.Retail += jobs;
                    if (NeedsCargoDelivery(x, z)) business.RetailMissingGoods += jobs;
                }
            }
        }

        private void AddGrowthSample(GrowthPressure sample)
        {
            int index = (_growthSampleStart + _growthSampleCount) % GrowthWindow;
            if (_growthSampleCount == GrowthWindow)
            {
                _growthPressureSum.Accumulate(_growthSamples[index], -1);
                _growthSampleStart = (_growthSampleStart + 1) % GrowthWindow;
            }
            else _growthSampleCount++;
            _growthSamples[index] = sample;
            _growthPressureSum.Accumulate(sample, 1);
        }

        private void RefreshGrowthDemand(int jobs, GrowthBusiness business, bool sample)
        {
            if (sample) AddGrowthSample(business.Pressure());
            GrowthPressure pressure = _growthSampleCount == 0 ? business.Pressure() : _growthPressureSum;
            int count = Math.Max(1, _growthSampleCount);
            int population = Population, workers = Workers;
            int maturity = Math.Min(100, population / 4);

            int laborGap = (int)((long)(jobs - workers) * 100 / Math.Max(40, workers));
            int housingTax = TaxDemandShift(TaxZone.Residential);
            int vacancies = Math.Min(30, _readyHousingForDemand / Math.Max(4, population / 40));
            _residentialMarketDemand = ClampDemand(10 + laborGap + housingTax);
            ResidentialDemand = ClampDemand(_residentialMarketDemand - vacancies);
            ref GrowthOutlook housing = ref _growthOutlooks[(int)GrowthSector.Housing];
            housing = new GrowthOutlook { Score = ResidentialDemand };
            housing.Add(laborGap < 0 ? GrowthReason.JobsScarce : GrowthReason.JobsAvailable, laborGap);
            housing.Add(GrowthReason.ReadyHomes, -vacancies);
            housing.Add(GrowthReason.Tax, housingTax);

            int wantedJobs = workers * 110 / 100 + 20;
            int wantedRetail = wantedJobs * 35 / 100;
            int retailGap = Gap(wantedRetail, business.Retail);
            int purchasingPower = 7 + population * 22 / 100;
            int customers = Math.Max(-12, Math.Min(12, Gap(purchasingPower, wantedRetail) / 3));
            int goods = Effect(pressure.shopShortage, 18);
            int retailTax = TaxDemandShift(TaxZone.Commercial);
            CommercialDemand = ClampDemand(retailGap + customers - goods + retailTax);
            ref GrowthOutlook retail = ref _growthOutlooks[(int)GrowthSector.Retail];
            retail = new GrowthOutlook { Score = CommercialDemand };
            retail.Add(GrowthReason.RetailGap, retailGap);
            retail.Add(GrowthReason.Customers, customers);
            retail.Add(GrowthReason.GoodsShortage, -goods);
            retail.Add(GrowthReason.Tax, retailTax);

            // Public services compete for the same workers; office jobs are accounted for in the office market.
            int publicJobs = Math.Max(0, jobs - business.Retail - business.Office - business.Industry);
            int wantedIndustry = wantedJobs - wantedRetail;
            int industryGap = Gap(wantedIndustry, business.Industry + publicJobs);
            int freight = Effect(pressure.blockedFreight, 16);
            int staffing = Effect(pressure.vacantIndustry, 14);
            int localSales = Effect(pressure.shopShortage, 10) * (16 - freight) / 16;
            int industryTax = TaxDemandShift(TaxZone.Industrial);
            IndustrialDemand = ClampDemand(industryGap - freight - staffing + localSales + industryTax);
            ref GrowthOutlook industry = ref _growthOutlooks[(int)GrowthSector.Industry];
            industry = new GrowthOutlook { Score = IndustrialDemand };
            industry.Add(GrowthReason.IndustryGap, industryGap);
            industry.Add(GrowthReason.FreightBlocked, -freight);
            industry.Add(GrowthReason.IndustrialStaff, -staffing);
            industry.Add(GrowthReason.LocalSuppliers, localSales);
            industry.Add(GrowthReason.Tax, industryTax);

            int graduates = _officeWorkerSurplus * 100 / Math.Max(20, _workersByEducation[2]);
            int officeStaffing = Effect(pressure.vacantOffice, 20);
            OfficeDemand = _officeWorkerSurplus == 0 ? 0 :
                Math.Max(0, ClampDemand(graduates - officeStaffing + retailTax / 2));
            ref GrowthOutlook office = ref _growthOutlooks[(int)GrowthSector.Office];
            office = new GrowthOutlook { Score = OfficeDemand };
            office.Add(GrowthReason.Graduates, graduates == 0 ? -100 : graduates);
            office.Add(GrowthReason.OfficeStaff, -officeStaffing);
            if (graduates > 0) office.Add(GrowthReason.Tax, retailTax / 2);

            int Effect(int sum, int maximum) => sum * maximum * maturity / (10000 * count);
        }

        private static int Gap(int wanted, int existing) =>
            (int)((long)(wanted - existing) * 100 / Math.Max(20, wanted));

        private static int ClampDemand(int score) => Math.Max(-100, Math.Min(100, score));

        private void WriteGrowthDemand(CitySnapshot snapshot)
        {
            if (_growthSampleCount == 0) return;
            snapshot.growthPressure = new GrowthPressure[_growthSampleCount];
            for (int i = 0; i < _growthSampleCount; i++)
                snapshot.growthPressure[i] = _growthSamples[(_growthSampleStart + i) % GrowthWindow];
        }

        private bool RestoreGrowthDemand(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < GrowthDemandSchemaVersion || snapshot.growthPressure == null) return true;
            if (snapshot.growthPressure.Length > GrowthWindow) return false;
            foreach (GrowthPressure sample in snapshot.growthPressure)
            {
                if (!sample.IsValid) return false;
                AddGrowthSample(sample);
            }
            return true;
        }
    }
}
