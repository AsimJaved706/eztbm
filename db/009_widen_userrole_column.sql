-- Fixes a production bug: AiRequestLog.UserRole was NVARCHAR(50), but ChatOrchestrator.LogAsync
-- writes a comma-joined list of ALL of a user's roles (string.Join(",", scope.Roles)). A user
-- with every role (Business Unit Owner, CIO, Cost Center Owner, Service Owner, TBM Admin) produces
-- a 66+ character string, which SQL Server truncates on INSERT -- "String or binary data would be
-- truncated" -- terminating the statement and crashing the entire chat request for that user.
-- 200 chars comfortably covers all 5 current role labels joined, plus headroom for new roles.
ALTER TABLE AiRequestLog ALTER COLUMN UserRole NVARCHAR(200) NULL;
