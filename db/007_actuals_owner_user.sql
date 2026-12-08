-- Record-level permission override (client request, post-Iteration-1): a user can see a
-- specific Actuals row even if they don't have cost-center/service access to it, as long as
-- they are personally the OwnerUser on that record. Nullable because the source spreadsheet has
-- no concept of this -- existing imported rows have no owner until explicitly assigned (via the
-- admin UI, a future import extension, or a seed script for demo purposes).
ALTER TABLE Actuals ADD OwnerUserId INT NULL REFERENCES Users(UserId);
CREATE INDEX IX_Actuals_OwnerUserId ON Actuals(OwnerUserId);
