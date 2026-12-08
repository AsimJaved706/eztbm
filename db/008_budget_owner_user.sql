-- Extends the client's record-level OwnerUserId override (007_actuals_owner_user.sql) to Budget,
-- per the explicit follow-up brief: "you can add another column named OwnerUser to the Actual
-- table (and other transaction table like budget/contract)". Same semantics as Actuals: a user
-- sees a Budget row if they own its cost center OR if they are personally this row's owner, even
-- without cost-center access. Nullable because existing imported rows have no owner until
-- explicitly assigned.
ALTER TABLE Budget ADD OwnerUserId INT NULL REFERENCES Users(UserId);
CREATE INDEX IX_Budget_OwnerUserId ON Budget(OwnerUserId);
