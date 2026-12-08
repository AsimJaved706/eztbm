-- Generic key-value table backing the Settings admin screen (plan section 1: "EZTBM Copilot --
-- Admin Settings: API Key Management + Usage Dashboard"). Not a rigid single-row settings table
-- so more settings can be added later without another migration. Two rows are used today:
-- 'AnthropicApiKey' (IsEncrypted = 1, via AiSettingsProvider/IDataProtectionProvider) and
-- 'AnthropicModel' (IsEncrypted = 0, optional override of OrchestrationOptions.Model).
CREATE TABLE AppSettings (
    [Key] NVARCHAR(100) PRIMARY KEY,
    Value NVARCHAR(MAX) NULL,
    IsEncrypted BIT NOT NULL DEFAULT 0,
    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedByUserId INT NULL REFERENCES Users(UserId)
);
