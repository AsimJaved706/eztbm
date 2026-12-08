-- Drops all EZTBM Copilot tables in FK-safe (reverse-creation) order.
-- Safe to run repeatedly; each DROP is guarded with IF EXISTS.

IF OBJECT_ID('ApiCallLog', 'U') IS NOT NULL DROP TABLE ApiCallLog;
IF OBJECT_ID('AppSettings', 'U') IS NOT NULL DROP TABLE AppSettings;
IF OBJECT_ID('AiRequestLog', 'U') IS NOT NULL DROP TABLE AiRequestLog;
IF OBJECT_ID('Messages', 'U') IS NOT NULL DROP TABLE Messages;
IF OBJECT_ID('Conversations', 'U') IS NOT NULL DROP TABLE Conversations;

IF OBJECT_ID('UserBusinessUnitScope', 'U') IS NOT NULL DROP TABLE UserBusinessUnitScope;
IF OBJECT_ID('UserServiceScope', 'U') IS NOT NULL DROP TABLE UserServiceScope;
IF OBJECT_ID('UserCostCenterScope', 'U') IS NOT NULL DROP TABLE UserCostCenterScope;

IF OBJECT_ID('Budget', 'U') IS NOT NULL DROP TABLE Budget;
IF OBJECT_ID('Actuals', 'U') IS NOT NULL DROP TABLE Actuals;

IF OBJECT_ID('BusinessUnits', 'U') IS NOT NULL DROP TABLE BusinessUnits;
IF OBJECT_ID('ServiceCatalog', 'U') IS NOT NULL DROP TABLE ServiceCatalog;
IF OBJECT_ID('Vendors', 'U') IS NOT NULL DROP TABLE Vendors;
IF OBJECT_ID('Accounts', 'U') IS NOT NULL DROP TABLE Accounts;
IF OBJECT_ID('CostCenters', 'U') IS NOT NULL DROP TABLE CostCenters;

IF OBJECT_ID('UserRoles', 'U') IS NOT NULL DROP TABLE UserRoles;
IF OBJECT_ID('Users', 'U') IS NOT NULL DROP TABLE Users;
IF OBJECT_ID('Companies', 'U') IS NOT NULL DROP TABLE Companies;
