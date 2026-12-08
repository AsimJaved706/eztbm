CREATE TABLE Companies (
    CompanyId INT IDENTITY(1,1) PRIMARY KEY,
    Code NVARCHAR(20) NOT NULL UNIQUE,      -- 'A-Company','B-Company','C-Company'
    Name NVARCHAR(100) NOT NULL,
    Kind NVARCHAR(50) NULL                  -- 'University','Hospital','Bank' (display only)
);

CREATE TABLE Users (
    UserId INT IDENTITY(1,1) PRIMARY KEY,
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    Name NVARCHAR(200) NOT NULL,
    CONSTRAINT UQ_Users UNIQUE (CompanyId, Name)
);

CREATE TABLE UserRoles (
    UserRoleId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NOT NULL REFERENCES Users(UserId),
    Role NVARCHAR(50) NOT NULL,             -- 'Cost Center Owner','Service Owner','Business Unit Owner','CIO','TBM Admin'
    CONSTRAINT UQ_UserRoles UNIQUE (UserId, Role)
);

CREATE TABLE CostCenters (
    CostCenterId INT IDENTITY(1,1) PRIMARY KEY,
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    CostCenterNumber NVARCHAR(20) NOT NULL,
    CostCenterName NVARCHAR(200) NOT NULL,
    CcOwnerName NVARCHAR(200) NULL,
    CONSTRAINT UQ_CostCenters UNIQUE (CompanyId, CostCenterNumber)
);

CREATE TABLE Accounts (
    AccountId INT IDENTITY(1,1) PRIMARY KEY,
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    AccountNumber NVARCHAR(20) NOT NULL,
    AccountDescription NVARCHAR(300) NOT NULL,
    Type NVARCHAR(50) NULL,
    FinanceCategory NVARCHAR(100) NULL,
    CONSTRAINT UQ_Accounts UNIQUE (CompanyId, AccountNumber)
);

CREATE TABLE Vendors (
    VendorId INT IDENTITY(1,1) PRIMARY KEY,
    VendorNumber NVARCHAR(20) NOT NULL UNIQUE,   -- global, no CompanyId
    VendorName NVARCHAR(300) NOT NULL
);

CREATE TABLE ServiceCatalog (
    ServiceId INT IDENTITY(1,1) PRIMARY KEY,
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    CostCenterNumber NVARCHAR(20) NULL,
    CostCenterName NVARCHAR(200) NULL,
    ServiceName NVARCHAR(200) NOT NULL,
    ServiceOwnerName NVARCHAR(200) NULL,
    ConsumptionUnit NVARCHAR(100) NULL,
    ServiceCategory NVARCHAR(100) NULL,
    ServiceCode NVARCHAR(30) NOT NULL,
    FiscalYear INT NOT NULL,
    DirectCost DECIMAL(18,2) NULL,
    LaborCost DECIMAL(18,2) NULL,
    TotalInitialCost DECIMAL(18,2) NULL,
    CONSTRAINT UQ_ServiceCatalog UNIQUE (CompanyId, ServiceCode, FiscalYear)
);

CREATE TABLE BusinessUnits (
    BusinessUnitId INT IDENTITY(1,1) PRIMARY KEY,
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    BuNumber NVARCHAR(20) NOT NULL,
    BuName NVARCHAR(200) NOT NULL,
    BuOwnerName NVARCHAR(200) NULL,
    CONSTRAINT UQ_BusinessUnits UNIQUE (CompanyId, BuNumber)
);

CREATE TABLE Actuals (
    ActualId BIGINT IDENTITY(1,1) PRIMARY KEY,
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    AccountId INT NULL REFERENCES Accounts(AccountId),
    AccountNumber NVARCHAR(20) NOT NULL,
    ExpenseDescription NVARCHAR(400) NULL,
    VendorId INT NULL REFERENCES Vendors(VendorId),
    VendorNumber NVARCHAR(20) NULL,
    VendorName NVARCHAR(300) NULL,
    AmountUsd DECIMAL(18,2) NOT NULL,
    AccountDescription NVARCHAR(300) NULL,
    SpendCategory NVARCHAR(100) NULL,
    CostCenterId INT NULL REFERENCES CostCenters(CostCenterId),
    CostCenterNumber NVARCHAR(20) NOT NULL,
    CostCenterName NVARCHAR(200) NULL,
    CcOwnerName NVARCHAR(200) NULL,
    AccountingPeriod NVARCHAR(10) NOT NULL,     -- 'Jul' etc
    FiscalYear INT NOT NULL,
    ContractNumber NVARCHAR(30) NULL,
    ServiceCode NVARCHAR(30) NULL,
    AllocatedService NVARCHAR(200) NULL,
    ServiceMappingStatus NVARCHAR(50) NULL
);
CREATE INDEX IX_Actuals_Company_CC_FY ON Actuals(CompanyId, CostCenterId, FiscalYear);
CREATE INDEX IX_Actuals_Company_FY ON Actuals(CompanyId, FiscalYear);
CREATE INDEX IX_Actuals_ServiceCode ON Actuals(CompanyId, ServiceCode);

CREATE TABLE Budget (
    BudgetId BIGINT IDENTITY(1,1) PRIMARY KEY,
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    FiscalYear INT NOT NULL,
    AccountId INT NULL REFERENCES Accounts(AccountId),
    AccountNumber NVARCHAR(20) NOT NULL,
    AccountDescription NVARCHAR(300) NULL,
    ItemDescription NVARCHAR(400) NULL,
    CostCenterId INT NULL REFERENCES CostCenters(CostCenterId),
    CostCenterNumber NVARCHAR(20) NOT NULL,
    CostCenterName NVARCHAR(200) NULL,
    CostCenterOwnerName NVARCHAR(200) NULL,
    VendorId INT NULL REFERENCES Vendors(VendorId),
    VendorNumber NVARCHAR(20) NULL,
    VendorName NVARCHAR(300) NULL,
    SpendCategory NVARCHAR(100) NULL,
    ContractNumber NVARCHAR(30) NULL,
    Jan DECIMAL(18,2) NULL, Feb DECIMAL(18,2) NULL, Mar DECIMAL(18,2) NULL, Apr DECIMAL(18,2) NULL,
    May DECIMAL(18,2) NULL, Jun DECIMAL(18,2) NULL, Jul DECIMAL(18,2) NULL, Aug DECIMAL(18,2) NULL,
    Sep DECIMAL(18,2) NULL, Oct DECIMAL(18,2) NULL, Nov DECIMAL(18,2) NULL, Dec DECIMAL(18,2) NULL,
    Total DECIMAL(18,2) NULL
);
CREATE INDEX IX_Budget_Company_CC_FY ON Budget(CompanyId, CostCenterId, FiscalYear);
