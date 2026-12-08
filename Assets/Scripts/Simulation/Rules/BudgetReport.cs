using System;
using System.Collections.Generic;

namespace XCity
{
    public struct BudgetReport
    {
        public int ResidentialTax, CommercialTax, IndustrialTax;
        public int Roads, Power, Education, Health, Police, Fire, Garbage, Other, Admin, Loan, WaterAndSewage;
        public int BusFares, BusOperations, CargoExportIncome, FarmIncome, TradeImportCost, TourismIncome;
        public int PowerFeeIncome, WaterFeeIncome, UtilityExportIncome, GovernmentSubsidy, ParkingIncome;
        public int MetroFares, MetroOperations;
        public int RailFares, RailOperations, FerryFares, FerryOperations, AirportRevenue;
        // These breakdowns are already included in RailOperations and Other.
        public int FreightRailOperations, CargoPortUpkeep, AirportUpkeep;
        /// <summary>Recycling fees. TaxIncentiveLoss is informational: tax not collected because of incentives.</summary>
        public int Policies, TaxIncentiveLoss;

        public int TaxIncome => ResidentialTax + CommercialTax + IndustrialTax;
        public int Income => TaxIncome + BusFares + MetroFares + RailFares + FerryFares + AirportRevenue + CargoExportIncome + FarmIncome + TourismIncome +
            PowerFeeIncome + WaterFeeIncome + UtilityExportIncome + GovernmentSubsidy + ParkingIncome;
        public int OperatingSpending => Roads + Power + WaterAndSewage + Education + Health + Police + Fire + Garbage + Other + Admin +
            BusOperations + MetroOperations + RailOperations + FerryOperations + Policies + TradeImportCost;
        public int Spending => OperatingSpending + Loan;
        public int OperatingNet => Income - OperatingSpending;
        public int Net => OperatingNet - Loan;
    }
}
