-- Endpoint-level API call tracking, separate from AiRequestLog (which tracks orchestrator
-- *steps* like Receive/BuildPrompt/ToolCall). This table tracks every actual network hop --
-- Web -> AiService, and AiService -> Anthropic -- with the endpoint, protocol, auth type, and
-- full request/response payload for each hop. Never store a real secret value in AuthType or
-- the payload columns; describe the auth mechanism only (e.g. "Bearer {ANTHROPIC_API_KEY}").
CREATE TABLE ApiCallLog (
    ApiCallLogId BIGINT IDENTITY(1,1) PRIMARY KEY,
    ConversationId UNIQUEIDENTIFIER NULL,
    RequestId UNIQUEIDENTIFIER NOT NULL,
    OperationSequenceNo INT NOT NULL,
    CreatedAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    QueryStage NVARCHAR(20) NOT NULL,          -- Initial / Intermediate / Final
    EndpointName NVARCHAR(100) NOT NULL,       -- e.g. 'EZTBM AiService', 'Anthropic API'
    EndpointDetail NVARCHAR(200) NULL,         -- e.g. model name or tool name
    EndpointUrl NVARCHAR(500) NULL,
    EndpointProtocol NVARCHAR(20) NULL,        -- HTTPS / Internal
    AuthType NVARCHAR(200) NULL,               -- mechanism only, never the real secret
    AdditionalInstructionsSource NVARCHAR(300) NULL,
    RequestPayload NVARCHAR(MAX) NULL,
    ResponsePayload NVARCHAR(MAX) NULL,
    DurationMs INT NULL,
    Status NVARCHAR(20) NOT NULL DEFAULT 'Success',
    ErrorMessage NVARCHAR(MAX) NULL
);
CREATE INDEX IX_ApiCallLog_RequestId ON ApiCallLog(RequestId, OperationSequenceNo);
CREATE INDEX IX_ApiCallLog_ConversationId ON ApiCallLog(ConversationId, CreatedAtUtc);
