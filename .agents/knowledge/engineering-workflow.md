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
