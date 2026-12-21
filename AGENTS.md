# Hospital Information System (HIS) — Project Knowledge Base & Agent Rules

> Shared project memory for AI Agents and Developers. Always follow these rules before designing, coding, or reviewing PRs in `Hospital_Information_System`.

## 1. Architecture & Tech Stack (Technical Knowledge)
- **Target:** `.NET 10`, Central Package Management (`Directory.Packages.props`).
- **Layering (strict dependency direction):**
  - `src/HIS.Domain`: Pure entities & enums (`PascalCase`). No EF/UI dependencies.
  - `src/HIS.DAL`: EF Core 10 + Npgsql PostgreSQL (`snake_case` naming convention). Every new table/column must have an `IEntityTypeConfiguration<T>` and a clean, isolated EF Core Migration (never include unrelated snapshot drift in a feature migration).
  - `src/HIS.BLL`: Shared business logic for WinForms & Web. Use `Result` / `Result<T>` for expected failures, `FluentValidation` for request validation, `TimeProvider` (never `DateTime.Now` in core services), and log sensitive medical-record access/writes to `AccessLogs`.
  - `src/HIS.WinForms`: Desktop app for hospital staff (`net10.0-windows`). Must preserve parameterless constructors on Designer forms/controls.
  - `src/HIS.Web`: ASP.NET Core Razor/MVC patient portal.
  - `tests/HIS.Tests`: xUnit + Moq unit tests (do not add `EF.InMemory` unless explicitly approved; validate DTOs/validators/services cleanly).

## 2. Role & Business Boundaries (Business Knowledge)
- **Strict Separation of Clinical vs. Financial Duties:**
  - **Doctor (`DOCTOR`):** Examines patients, writes diagnoses, prescriptions, lab orders, inpatient progress notes, and **issues discharge orders (`Chỉ định xuất viện`)**. Doctors do **NOT** collect fees, show billing totals, or manage invoices on clinical screens.
  - **Nurse (`NURSE`):** Reception, vital signs, bed/ward support, nursing care.
  - **Cashier (`ketoan` / `Cashier`):** Deposits, invoices, bed-fee settlement, VietQR payments, refunds.
  - **Department Head (`DEPARTMENT_HEAD`):** Supervises department schedules, shift bidding, and views department medical records (both Outpatient & Inpatient) with mandatory `AccessLog`.
  - **Admin (`ADMIN`):** System catalog, staff accounts, audit logs, hospital-wide dashboards & reports.
- See full rules in `.agents/knowledge/business-rules.md`.

## 3. WinForms UI & UX Standards (Quality Knowledge & Figma Sync)
- **Unified Classic Shell (`AdminClassic` / `DepartmentHeadClassic` / `DoctorClassic` / `NurseClassic`):**
  - All staff roles use the **Windows Blue Classic** shell (`Top Nav -> Left Sidebar -> ClassicPageShell Content`) defined in `ThemeColors.cs` and `ClassicPageShell.cs`.
  - When generating or syncing designs in **Figma**, always match the **Windows Blue Classic** palette (`PrimaryBlue #1B6EC2`, `TopNav #488AD6 → #1A56A2`, `Active Tab #FFD699`, `Content #EEF2F7`, `Sidebar #F2F4F8`, `Border #78808A`) and 3-band `ClassicPageShell` structure.
- **Never ship cramped or broken WinForms layouts:**
  - Always style `DataGridView` with `DataGridViewHelper.ConfigureGrid(...)` and `DataGridViewHelper.SetColumnSpecs(...)` so headers and cells never truncate into unreadable `...`.
  - Never set `SplitContainer.SplitterDistance` / `Panel1MinSize` / `Panel2MinSize` in constructors before the control has a real size (always clamp safely on `HandleCreated` / `SizeChanged`).
  - Keep primary action buttons (`Lưu`, `Tạo mới`, `Làm mới`) pinned and visible without requiring vertical scroll; never allow status labels to overlap buttons.
  - Clicking a row in a master grid must immediately load its detail panel (wire both `CellClick` and `SelectionChanged`).
  - Use high-contrast, unmistakable navigation buttons/tabs rather than faint default WinForms tabs.
- See full UI & Figma design-token specs in `.agents/knowledge/winforms-ui-standards.md`.

## 4. Active Jira Epic/Story Reference (`leminhtrungcntt1-1789994098096.atlassian.net`)
- **Project `HIS` (`Viusal programing`) → Epic `HIS-11` (*Bác sĩ - Hồ sơ bệnh án*) → Story `HIS-50` (*Xử lý quy trình lưu hồ sơ khám nội trú cho bệnh nhân*):**
  - Subtasks: `HIS-52` (DB/DAL 4 bảng), `HIS-53` (BLL `InpatientService`), `HIS-54` (WinForms Bác sĩ A1–A4/D1), `HIS-55` (WinForms Điều dưỡng B1–B2/A3/C1 & Dashboard), `HIS-56` (3-layer Test & GitHub PR), `HIS-57` (Thu ngân Nội trú T1–T2), `HIS-58` (Admin Giường & Định mức tạm ứng).
  - Full architecture & Figma reference (read this instead of scanning all code): `.agents/knowledge/inpatient-architecture.md`.
  - Always work on feature branch `feature/HIS-50-inpatient-records` (never push directly over teammates' `migration` commits).

## 4. AI-Driven Engineering Workflow (MCP + Continuous Learning)
1. **Requirements (Jira / Atlassian TWG):** Read ticket description & Acceptance Criteria (AC) before proposing any code.
2. **Design (Figma MCP):** Inspect the approved Figma frame/design tokens (`get_design_context`) before building or refactoring UI.
3. **Database Verification (PostgreSQL MCP):** Verify actual table columns and seed data before writing migrations or seed scripts.
4. **Plan & Approve:** Present a concise, layer-by-layer plan (`Domain → DAL → BLL → UI → Tests`) and wait for user approval on non-trivial features.
5. **Implement & Verify:** Run `dotnet build HIS.sln` (`0 Error(s), 0 Warning(s)`) and `dotnet test tests/HIS.Tests/HIS.Tests.csproj` (100% pass).
6. **PR & Continuous Learning (GitHub MCP):** Create PR with clear Summary, DB/API/UI changes, and Verification evidence. After any bug or UI review feedback, update `.agents/knowledge/` so the same mistake never repeats.
- See full workflow in `.agents/knowledge/engineering-workflow.md`.
