-- Adds the soft-delete flag used by the Users admin screen (CIO/TBM Admin role, see
-- AiService\Access\UserScope.IsAdmin). Deactivated users disappear from the login dropdown
-- (LookupRepository.GetUsersAsync) and the admin's active list; their historical
-- Conversations/Messages/AiRequestLog rows are untouched.
ALTER TABLE Users ADD IsActive BIT NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT 1;
