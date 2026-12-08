CREATE TABLE UserCostCenterScope (
    UserId INT NOT NULL REFERENCES Users(UserId),
    CostCenterId INT NOT NULL REFERENCES CostCenters(CostCenterId),
    PRIMARY KEY (UserId, CostCenterId)
);
CREATE TABLE UserServiceScope (
    UserId INT NOT NULL REFERENCES Users(UserId),
    ServiceId INT NOT NULL REFERENCES ServiceCatalog(ServiceId),
    PRIMARY KEY (UserId, ServiceId)
);
CREATE TABLE UserBusinessUnitScope (
    UserId INT NOT NULL REFERENCES Users(UserId),
    BusinessUnitId INT NOT NULL REFERENCES BusinessUnits(BusinessUnitId),
    PRIMARY KEY (UserId, BusinessUnitId)
);
