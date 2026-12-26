# AI-Driven Engineering Workflow (MCP Integration)

## 1. Connected MCP Context Layer
| MCP / Plugin | Purpose in Workflow |
| :--- | :--- |
| **Atlassian TWG (Jira)** | Read Jira tickets, User Stories, Acceptance Criteria (AC), and update task status. |
| **Figma MCP** | Read approved UI frames, design tokens, spacing, and components (`get_design_context`). |
| **PostgreSQL MCP** | Inspect live `his_db` schema, verify migrations, and check test data before running app. |
| **GitHub MCP** | Create branches, open Pull Requests, review diffs, check CI status, and generate release notes. |

## 2. Standard 6-Step Feature Lifecycle
1. **Task Intake (Jira):** Fetch ticket details & AC; confirm role boundaries against `business-rules.md`.
2. **Design Alignment (Figma):** Inspect Figma frame (or draft layout & confirm with user if no Figma frame exists).
3. **Schema Check (PostgreSQL):** Inspect existing tables/columns before adding Domain entities or EF Migrations.
4. **Plan & Approve:** Draft a clear plan (`Domain → DAL → BLL → WinForms/Web → Tests`) and get approval.
5. **Build & Test:** Implement according to `AGENTS.md` + `winforms-ui-standards.md`, then run:
   - `dotnet build HIS.sln` (`0 Warning(s), 0 Error(s)`)
   - `dotnet test tests/HIS.Tests/HIS.Tests.csproj` (100% pass)
6. **PR & Knowledge Update (GitHub):**
   - Open PR with sections: **Summary**, **Domain & DB Changes**, **BLL & UI Changes**, **Verification**.
   - Record any new business rule, edge case, or UI lesson into `.agents/knowledge/` (Continuous Learning Loop).

## PostgreSQL checks for queue and booking changes

- Keep migration IDs already recorded in `__EFMigrationsHistory`. Check both upgrade paths on a restored database and run `dotnet ef migrations has-pending-model-changes` against the merged model.
- A skipped visit still occupies its slot. Keep `ActiveBookingStatusIds` and the partial unique index `uq_patient_slot_active` aligned. Verify that both the doctor queue and display board show the missed call, then reinsert it once into B with the original ticket number.
- With Npgsql retries enabled, run explicit transactions inside `CreateExecutionStrategy().ExecuteAsync(...)`. Select `xmin` explicitly when locking configuration rows via raw SQL. Exercise an actual configuration change and reload the value on PostgreSQL.
- A database built solely from the first 12 migrations lacks 24 model columns across `scheduling_periods`, `doctor_schedules`, `schedule_exceptions`, `duty_shifts` and `clinic_rooms`. Compare the deployed schema with `dotnet ef dbcontext script` before using a fresh database.
