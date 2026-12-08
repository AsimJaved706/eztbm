CREATE TABLE Conversations (
    ConversationId UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    UserId INT NOT NULL REFERENCES Users(UserId),
    CompanyId INT NOT NULL REFERENCES Companies(CompanyId),
    Title NVARCHAR(300) NULL,
    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE Messages (
    MessageId UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
    ConversationId UNIQUEIDENTIFIER NOT NULL REFERENCES Conversations(ConversationId),
    RequestId UNIQUEIDENTIFIER NULL,
    Role NVARCHAR(10) NOT NULL,             -- 'user' / 'assistant'
    Content NVARCHAR(MAX) NOT NULL,
    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
CREATE INDEX IX_Messages_Conversation ON Messages(ConversationId, CreatedAt);

CREATE TABLE AiRequestLog (
    LogId BIGINT IDENTITY(1,1) PRIMARY KEY,
    RequestId UNIQUEIDENTIFIER NOT NULL,
    ConversationId UNIQUEIDENTIFIER NULL,
    StepNo INT NOT NULL,
    StepName NVARCHAR(50) NOT NULL,         -- Receive/LoadHistory/BuildPrompt/LlmCall/ToolCall/Authorization/ToolResult/Validation/FinalAnswer/Error
    Timestamp DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CompanyId INT NULL,
    UserId INT NULL,
    UserRole NVARCHAR(50) NULL,
    UserQuery NVARCHAR(MAX) NULL,
    Input NVARCHAR(MAX) NULL,
    Output NVARCHAR(MAX) NULL,
    ToolName NVARCHAR(100) NULL,
    AuthorizationResult NVARCHAR(20) NULL,  -- Allowed/Denied/NotApplicable
    Model NVARCHAR(50) NULL,
    LlmCallNo INT NULL,
    StopReason NVARCHAR(30) NULL,
    InputTokens INT NULL,
    CachedReadTokens INT NULL,
    CacheWriteTokens INT NULL,
    OutputTokens INT NULL,
    CostUsd DECIMAL(10,6) NULL,
    DurationMs INT NULL,
    Status NVARCHAR(20) NOT NULL DEFAULT 'Success',
    ErrorMessage NVARCHAR(MAX) NULL
);
CREATE INDEX IX_AiRequestLog_RequestId ON AiRequestLog(RequestId, StepNo);
CREATE INDEX IX_AiRequestLog_ConversationId ON AiRequestLog(ConversationId, Timestamp);
CREATE INDEX IX_AiRequestLog_Timestamp ON AiRequestLog(Timestamp DESC);

-- Never log ANTHROPIC_API_KEY or X-Api-Key anywhere in Input/Output/ErrorMessage.
