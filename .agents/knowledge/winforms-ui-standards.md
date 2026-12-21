# WinForms UI & UX Standards (Windows Blue Classic & Figma Sync)

## 1. Windows Blue Classic Design System (for WinForms & Figma)
All staff modules (`AdminClassic`, `DepartmentHeadClassic`, `DoctorClassic`, `NurseClassic`) share one consistent shell and color system from `ThemeColors.cs`:
- **Shell Structure:** `Top Navigation Bar` (blue gradient `#488AD6` → `#1A56A2`, white text, selected tab `#FFD699` with `#733400` text and `#E08020` border, red Logout `#CC343E`) → `Left Sidebar` (`#F2F4F8`, `#192A44` text, grouped items with `16×16` `AppIcons`) → `Content Area` (`#EEF2F7`) using `ClassicPageShell` (Header + Toolbar/Filter + Body Grid + Inline Editor).
- **Core Palette (`ThemeColors.cs`):**
  - `PrimaryBlue`: `#1B6EC2` | `SecondaryBlue`: `#3E8EDA` | `DarkBlue`: `#0F3A74`
  - `RibbonLight`: `#C6E0FA` | `RibbonDark`: `#92C0F0`
  - `ContentBackground`: `#EEF2F7` | `SidebarBackground`: `#F2F4F8` | `PanelBackground`: `#FFFFFF`
  - `Border`: `#78808A` | `HeaderBorder`: `#626A74` | `Divider`: `#9EA6B0`
  - `Text`: `#1C2636` | `MutedText`: `#58667A`
  - `Success`: `#188452` | `Warning`: `#D67A12` | `Danger`: `#C6303A`
- **Figma Guidance:** Whenever generating Figma frames for new WinForms screens (Step 3 of Engineering Workflow), use this exact **Windows Blue Classic** desktop ERP aesthetic (crisp `#78808A` borders, `#EEF2F7` canvas, `#FFFFFF` cards/grids, `#1B6EC2` primary actions, `Segoe UI` typography) so generated designs match `DoctorClassic` / `NurseClassic` / `AdminClassic`.

## 2. Layout & Controls
- **Grid Styling:** Always use `DataGridViewHelper.ConfigureGrid(grid, ...)` and `DataGridViewHelper.SetColumnSpecs(grid, ...)` with Vietnamese headers. Keep master-list grids to 3–5 essential columns so text is never truncated with `...`.
- **SplitContainer Safety:** Never set `SplitterDistance`, `Panel1MinSize`, or `Panel2MinSize` inside a constructor or object initializer. Apply them safely inside `HandleCreated` / `SizeChanged` after verifying `total > min1 + min2 + SplitterWidth`.
- **Action Visibility:** Primary buttons (`Lưu`, `Thêm mới`, `Làm mới`) must remain visible at all times (pinned in a top toolbar or bottom action bar), never buried inside a scrollable area.
- **No Overlapping Labels:** Right-aligned status labels in headers must be positioned dynamically relative to right-aligned buttons on `Resize`.
- **Clear Navigation:** Use high-contrast active/inactive states (`Theme.Blue` active with white bold text; `Theme.Surface` inactive with `Theme.NavyDeep` text and border) for sub-module tabs.

## 2. Master-Detail Interaction
- Selecting a row in a master grid must **immediately** update the detail pane (handle both `CellClick` and `SelectionChanged`).
- Editing vs. Creating states must be explicitly indicated with a visible mode label (e.g., `Chế độ: Thêm phiếu khám mới` vs `Chế độ: Đang sửa phiếu #...`).
- Provide a clear reset button (`Làm mới form (Thêm phiếu mới)`) that clears grid selection and resets the form to Create mode.

## 3. Lessons Learned (Continuous Learning Log)
- **2026-12-17 (Inpatient UI Review):**
  - *Bug:* Setting `SplitterDistance = 430` in constructor threw `InvalidOperationException` before layout. *Fix:* Defer & clamp in `HandleCreated`/`SizeChanged`.
  - *UX:* Doctors should see `Chỉ định xuất viện`, NOT `Xuất viện & Viện phí` (billing belongs to Cashier).
  - *DB:* Always verify `AppDbContextModelSnapshot.cs` against live PostgreSQL before applying a newly scaffolded migration so unrelated table diffs don't fail on existing columns.
- **2026-12-19 (Context-First IA Review — Loop back to Step 1):**
  - *Navigation:* Keep exact `navnoitru.png` DevExpress Classic Accordion Sidebar + minimal Top Ribbon (`Trang chủ | Đổi mật khẩu | User | Đăng xuất`). Never duplicate sidebar items in the Top Nav.
  - *Context Separation (Critical):* Never mix different scopes into one Master-Detail shell. Split Inpatient into **3 independent screens**:
    1. **Màn hình A — Hồ sơ điều trị nội trú** (*Patient-Scoped*): Master-Detail with filter bar **inside** the left panel (horizontal scroll enabled), fixed Patient Summary Banner on the right, and 4 patient-only sub-tabs (`1. Ghi Tờ điều trị` [ReadOnly Doctor, `dd/MM/yyyy HH:mm`, ICD-10 picker, `Medications` picker, no redundant reset button], `2. Lịch sử Tờ điều trị`, `3. Theo dõi Sinh hiệu`, `4. Chỉ định xuất viện` [pre-discharge clinical summary + discharge type]).
    2. **Màn hình B — Tiếp nhận & Chuyển nội trú** (*Admission-Scoped*): No admitted-patient Master List or Banner. 2 focused sub-tabs (`Chờ chuyển từ Ngoại trú` & `Tiếp nhận nhập viện mới`), selecting directly from searchable left tables (no giant dropdowns).
    3. **Màn hình C — Sơ đồ & Quản lý giường bệnh** (*Ward-Scoped*): Full-width KPI cards + filters + quick-add bed + bed table with jump action to Màn hình A.
