-- Convenience wrapper: creates the full EZTBM Copilot schema in order.
-- Run from the db\ directory, e.g.:
--   sqlcmd -S "(localdb)\MSSQLLocalDB" -d EZTBM_Copilot -i db\000_run_all.sql
-- Or run the numbered scripts individually in order:
--   001_schema_business.sql, 002_schema_scope_junctions.sql, 003_schema_app.sql, 004_users_admin.sql,
--   005_app_settings.sql, 006_api_call_log.sql, 007_actuals_owner_user.sql, 008_budget_owner_user.sql,
--   009_widen_userrole_column.sql
-- To wipe and start over, run 099_reset.sql first.

:r 001_schema_business.sql
:r 002_schema_scope_junctions.sql
:r 003_schema_app.sql
:r 004_users_admin.sql
:r 005_app_settings.sql
:r 006_api_call_log.sql
:r 007_actuals_owner_user.sql
:r 008_budget_owner_user.sql
:r 009_widen_userrole_column.sql
