using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace EZTBM.Copilot.DataImport
{

// One record per spreadsheet row. Field names mirror the real column headers
// (see plan section "Real spreadsheet columns" / ASSUMPTIONS.md).

public class CostCenterRow
{
    public string Customer { get; }
    public string CcNumber { get; }
    public string CcName { get; }
    public string CcOwner { get; }

    public CostCenterRow(string Customer, string CcNumber, string CcName, string CcOwner)
    {
        this.Customer = Customer;
        this.CcNumber = CcNumber;
        this.CcName = CcName;
        this.CcOwner = CcOwner;
    }
}

public class AccountRow
{
    public string Customer { get; }
    public string AccountNumber { get; }
    public string AccountDescription { get; }
    public string Type { get; }
    public string FinanceCategory { get; }

    public AccountRow(string Customer, string AccountNumber, string AccountDescription, string Type, string FinanceCategory)
    {
        this.Customer = Customer;
        this.AccountNumber = AccountNumber;
        this.AccountDescription = AccountDescription;
        this.Type = Type;
        this.FinanceCategory = FinanceCategory;
    }
}

public class VendorRow
{
    public string VendorNumber { get; }
    public string VendorName { get; }

    public VendorRow(string VendorNumber, string VendorName)
    {
        this.VendorNumber = VendorNumber;
        this.VendorName = VendorName;
    }
}

public class ServiceCatalogRow
{
    public string Customer { get; }
    public string CcNumber { get; }
    public string CcName { get; }
    public string ServiceName { get; }
    public string ServiceOwner { get; }
    public string ConsumptionUnit { get; }
    public string ServiceCategory { get; }
    public string ServiceCode { get; }
    public int FiscalYear { get; }
    public decimal? DirectCost { get; }
    public decimal? LaborCost { get; }
    public decimal? TotalInitialCost { get; }

    public ServiceCatalogRow(string Customer, string CcNumber, string CcName, string ServiceName, string ServiceOwner, string ConsumptionUnit, string ServiceCategory, string ServiceCode, int FiscalYear, decimal? DirectCost, decimal? LaborCost, decimal? TotalInitialCost)
    {
        this.Customer = Customer;
        this.CcNumber = CcNumber;
        this.CcName = CcName;
        this.ServiceName = ServiceName;
        this.ServiceOwner = ServiceOwner;
        this.ConsumptionUnit = ConsumptionUnit;
        this.ServiceCategory = ServiceCategory;
        this.ServiceCode = ServiceCode;
        this.FiscalYear = FiscalYear;
        this.DirectCost = DirectCost;
        this.LaborCost = LaborCost;
        this.TotalInitialCost = TotalInitialCost;
    }
}

public class BusinessUnitRow
{
    public string Customer { get; }
    public string BuNumber { get; }
    public string BuName { get; }
    public string BuOwner { get; }

    public BusinessUnitRow(string Customer, string BuNumber, string BuName, string BuOwner)
    {
        this.Customer = Customer;
        this.BuNumber = BuNumber;
        this.BuName = BuName;
        this.BuOwner = BuOwner;
    }
}

public class UserRow
{
    public string Customer { get; }
    public string Name { get; }
    public string Role { get; }

    public UserRow(string Customer, string Name, string Role)
    {
        this.Customer = Customer;
        this.Name = Name;
        this.Role = Role;
    }
}

public class ActualsRow
{
    public string AccountNumber { get; }
    public string ExpenseDescription { get; }
    public string VendorNumber { get; }
    public decimal AmountUsd { get; }
    public string VendorName { get; }
    public string AccountDescription { get; }
    public string SpendCategory { get; }
    public string CostCenterName { get; }
    public string CostCenterNumber { get; }
    public string CcOwnerName { get; }
    public string AccountingPeriod { get; }
    public int FiscalYear { get; }
    public string Customer { get; }
    public string ContractNumber { get; }
    public string ServiceCode { get; }
    public string AllocatedService { get; }
    public string ServiceMappingStatus { get; }

    public ActualsRow(string AccountNumber, string ExpenseDescription, string VendorNumber, decimal AmountUsd, string VendorName, string AccountDescription, string SpendCategory, string CostCenterName, string CostCenterNumber, string CcOwnerName, string AccountingPeriod, int FiscalYear, string Customer, string ContractNumber, string ServiceCode, string AllocatedService, string ServiceMappingStatus)
    {
        this.AccountNumber = AccountNumber;
        this.ExpenseDescription = ExpenseDescription;
        this.VendorNumber = VendorNumber;
        this.AmountUsd = AmountUsd;
        this.VendorName = VendorName;
        this.AccountDescription = AccountDescription;
        this.SpendCategory = SpendCategory;
        this.CostCenterName = CostCenterName;
        this.CostCenterNumber = CostCenterNumber;
        this.CcOwnerName = CcOwnerName;
        this.AccountingPeriod = AccountingPeriod;
        this.FiscalYear = FiscalYear;
        this.Customer = Customer;
        this.ContractNumber = ContractNumber;
        this.ServiceCode = ServiceCode;
        this.AllocatedService = AllocatedService;
        this.ServiceMappingStatus = ServiceMappingStatus;
    }
}

public class BudgetRow
{
    public string Customer { get; }
    public int FiscalYear { get; }
    public string AccountNumber { get; }
    public string AccountDescription { get; }
    public string ItemDescription { get; }
    public string CostCenterNumber { get; }
    public string CostCenterName { get; }
    public string CostCenterOwnerName { get; }
    public string VendorNumber { get; }
    public string VendorName { get; }
    public string SpendCategory { get; }
    public string ContractNumber { get; }
    public decimal? Jan { get; }
    public decimal? Feb { get; }
    public decimal? Mar { get; }
    public decimal? Apr { get; }
    public decimal? May { get; }
    public decimal? Jun { get; }
    public decimal? Jul { get; }
    public decimal? Aug { get; }
    public decimal? Sep { get; }
    public decimal? Oct { get; }
    public decimal? Nov { get; }
    public decimal? Dec { get; }
    public decimal? Total { get; }

    public BudgetRow(string Customer, int FiscalYear, string AccountNumber, string AccountDescription, string ItemDescription, string CostCenterNumber, string CostCenterName, string CostCenterOwnerName, string VendorNumber, string VendorName, string SpendCategory, string ContractNumber, decimal? Jan, decimal? Feb, decimal? Mar, decimal? Apr, decimal? May, decimal? Jun, decimal? Jul, decimal? Aug, decimal? Sep, decimal? Oct, decimal? Nov, decimal? Dec, decimal? Total)
    {
        this.Customer = Customer;
        this.FiscalYear = FiscalYear;
        this.AccountNumber = AccountNumber;
        this.AccountDescription = AccountDescription;
        this.ItemDescription = ItemDescription;
        this.CostCenterNumber = CostCenterNumber;
        this.CostCenterName = CostCenterName;
        this.CostCenterOwnerName = CostCenterOwnerName;
        this.VendorNumber = VendorNumber;
        this.VendorName = VendorName;
        this.SpendCategory = SpendCategory;
        this.ContractNumber = ContractNumber;
        this.Jan = Jan;
        this.Feb = Feb;
        this.Mar = Mar;
        this.Apr = Apr;
        this.May = May;
        this.Jun = Jun;
        this.Jul = Jul;
        this.Aug = Aug;
        this.Sep = Sep;
        this.Oct = Oct;
        this.Nov = Nov;
        this.Dec = Dec;
        this.Total = Total;
    }
}
}
