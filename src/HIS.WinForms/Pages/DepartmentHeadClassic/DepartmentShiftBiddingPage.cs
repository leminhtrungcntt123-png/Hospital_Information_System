using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

public sealed class DepartmentShiftBiddingPage : UserControl
{
    private readonly IDepartmentHeadService? _service;
    private readonly int _actorId;
    private int _deptId;

    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;
    private ComboBox _cmbPeriod = null!;
    private DateTimePicker _dtpMatrixDate = null!;
    private ComboBox _cmbMatrixShift = null!;
    private ComboBox _cmbTargetRoom = null!;

    private DataGridView _dgvDemand = null!;
    private DataGridView _dgvMatrix = null!;
    private Label _lblDemandSummary = null!;
    private Label _lblMatrixSummary = null!;

    private IReadOnlyList<SchedulingPeriodDto> _periods = Array.Empty<SchedulingPeriodDto>();
    private IReadOnlyList<ShiftDemandCellDto> _demandCells = Array.Empty<ShiftDemandCellDto>();
    private DecisionMatrixResultDto? _matrix;
    private bool _isLoading;
    private bool _suppressEvents;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public DepartmentShiftBiddingPage(IDepartmentHeadService? service, int actorId)
    {
        _service = service;
        _actorId = actorId;
        BuildLayout();
        Load += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, InitializeAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(8);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.ContentBackground
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 0. Toolbar
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 46F));  // 1. Demand Grid Box
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 54F));  // 2. Decision Matrix Box
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 3. Footer

        // 0. Compact Classic Toolbar (matching ClassicPageShell)
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 2, 6, 2),
            Margin = new Padding(0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(toolbar, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        toolbar.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, toolbar);
        toolbar.ControlAdded += (_, e) =>
        {
            if (e.Control is Button btn) UiHelper.StyleCompactToolbarButton(btn);
        };

        var btnCreatePeriod = ClassicPageShell.CreateClassicButton("Tạo kỳ trực", 118, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnApprove = ClassicPageShell.CreateClassicButton("Duyệt ca & Gán phòng", 155, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        var btnReallocate = ClassicPageShell.CreateClassicButton("Điều chuyển ca", 132, ClassicButtonVariant.Default, AppIcons.Act_Edit);
        var btnPublish = ClassicPageShell.CreateClassicButton("Công bố kỳ", 115, ClassicButtonVariant.Primary, AppIcons.Side_ApproveChange);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Default, AppIcons.Act_Refresh);

        btnCreatePeriod.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, CreatePeriodAsync, _lblStatus);
        btnApprove.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, ApproveSelectedCandidateAsync, _lblStatus);
        btnReallocate.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, ReallocateSelectedCandidateAsync, _lblStatus);
        btnPublish.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, PublishSelectedPeriodAsync, _lblStatus);
        btnRefresh.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, ReloadAllAsync, _lblStatus);
        toolbar.Controls.AddRange(new Control[] { btnCreatePeriod, btnApprove, btnReallocate, btnPublish, btnRefresh });

        var toolbarSection = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 42,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 10),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(toolbarSection, ThemeColors.TopNavGradientBottom, 2);
        toolbarSection.Controls.Add(toolbar);
        toolbar.SizeChanged += (_, _) =>
        {
            toolbarSection.Height = toolbar.Height + toolbarSection.Padding.Vertical;
            root.PerformLayout();
        };

        // 1. Standalone Box: Demand Grid + Period selector
        _cmbPeriod = new ComboBox { Width = 430, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 12, 4) };
        _cmbPeriod.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressEvents) return;
            await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDemandGridAsync, _lblStatus);
        };
        var demandFilter = CreateSectionFilterBar(
            ClassicPageShell.CreateFilterLabel("Kỳ trực:"),
            _cmbPeriod);

        _dgvDemand = CreateGrid();
        _dgvDemand.SelectionChanged += async (_, _) =>
        {
            if (_suppressEvents) return;
            await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, OnDemandRowSelectedAsync, _lblStatus);
        };
        var demandBox = BuildStandaloneSection(
            "1. Lưới nhu cầu ca trong kỳ (chọn 1 ca để xem Ma trận quyết định bên dưới)",
            demandFilter,
            _dgvDemand,
            out _lblDemandSummary);

        // 2. Standalone Box: Decision Matrix + Date/Shift/Room controls
        _dtpMatrixDate = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 130, Value = DateTime.Today, Margin = new Padding(0, 2, 12, 2) };
        _cmbMatrixShift = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 12, 2) };
        _cmbMatrixShift.Items.AddRange(new object[]
        {
            new ComboItem<ExamShift>(ExamShift.Morning, "Ca sáng"),
            new ComboItem<ExamShift>(ExamShift.Afternoon, "Ca chiều")
        });
        _cmbMatrixShift.SelectedIndex = 0;

        var btnLoadMatrix = ClassicPageShell.CreateClassicButton("Xem ma trận", 132, ClassicButtonVariant.Primary, AppIcons.Act_Search);
        btnLoadMatrix.Height = 34;
        btnLoadMatrix.Margin = new Padding(0, 2, 12, 2);
        btnLoadMatrix.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDecisionMatrixAsync, _lblStatus);

        _cmbTargetRoom = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 8, 4) };

        var matrixFilter = CreateSectionFilterBar(
            ClassicPageShell.CreateFilterLabel("Ngày:"),
            _dtpMatrixDate,
            ClassicPageShell.CreateFilterLabel("Ca:"),
            _cmbMatrixShift,
            btnLoadMatrix,
            ClassicPageShell.CreateFilterLabel("Phòng gán:"),
            _cmbTargetRoom);

        _dgvMatrix = CreateGrid();
        var matrixBox = BuildStandaloneSection(
            "2. Ma trận quyết định ứng viên (Ưu tiên luân phiên / Xung đột trực đêm / Tái khám)",
            matrixFilter,
            _dgvMatrix,
            out _lblMatrixSummary);
        matrixBox.Margin = new Padding(0);

        // 3. Footer
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            Padding = new Padding(0, 6, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        _lblRecordCount = new Label
        {
            Text = "Tổng số: 0 ca",
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 4, 12, 4)
        };
        _lblStatus = new Label
        {
            Text = "",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            ForeColor = SystemColors.GrayText,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(8, 4, 8, 0)
        };
        footer.Controls.Add(_lblRecordCount, 0, 0);
        footer.Controls.Add(_lblStatus, 1, 0);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(demandBox, 0, 1);
        root.Controls.Add(matrixBox, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private static FlowLayoutPanel CreateSectionFilterBar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 6, 10, 6),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Divider, 1);
            int y = bar.ClientSize.Height - 1;
            if (y >= 0) e.Graphics.DrawLine(pen, 0, y, bar.ClientSize.Width, y);
        };
        foreach (var c in controls)
        {
            c.Anchor = AnchorStyles.Left;
            if (c is not Button && c is not Label)
                UiHelper.StyleInputControl(c);
            bar.Controls.Add(c);
        }
        UiHelper.AttachInputBorders(bar);
        return bar;
    }

    private static DataGridView CreateGrid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        DataGridViewHelper.ConfigureGrid(g);
        return g;
    }

    private static Panel BuildStandaloneSection(string title, FlowLayoutPanel filterBar, DataGridView grid, out Label summaryLabel)
    {
        var box = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(3),
            Margin = new Padding(0, 0, 0, 10),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicPageShell.AttachThickBorder(box, 3);

        int headerH = Math.Max(34, TextRenderer.MeasureText("Ág", ClassicThemeHelper.GroupHeaderFont).Height + 14);
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = headerH,
            BackColor = ThemeColors.TopNavBackground
        };
        UiHelper.AttachGradientBackground(header, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.HeaderBorder);
        summaryLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = title,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 10, 0),
            UseMnemonic = false
        };
        header.Controls.Add(summaryLabel);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 10), BackColor = ThemeColors.PanelBackground };
        body.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(grid));

        box.Controls.Add(body);
        box.Controls.Add(filterBar);
        box.Controls.Add(header);
        body.BringToFront();
        return box;
    }

    private async Task InitializeAsync()
    {
        if (_service == null || _actorId <= 0)
        {
            _lblStatus.Text = "[Chưa kết nối BLL: IDepartmentHeadService]";
            return;
        }

        _deptId = await DepartmentHeadPageHelper.ResolveDepartmentIdAsync(_service, _actorId);
        if (_deptId <= 0)
        {
            _lblStatus.Text = "Tài khoản chưa được gán khoa phụ trách.";
            return;
        }

        await ReloadAllAsync();
    }

    private async Task ReloadAllAsync()
    {
        if (_service == null || _deptId <= 0 || _isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            _periods = await _service.GetSchedulingPeriodsAsync(_deptId);
            if (IsDisposed || Disposing) return;

            int? prevId = (_cmbPeriod.SelectedItem as ComboItem<int>)?.Value;
            _suppressEvents = true;
            try
            {
                _cmbPeriod.Items.Clear();
                foreach (var p in _periods)
                    _cmbPeriod.Items.Add(new ComboItem<int>(p.Id, $"{p.Name} ({DepartmentHeadPageHelper.FormatPeriodStatus(p.Status)})"));

                if (_cmbPeriod.Items.Count > 0)
                {
                    int idx = prevId.HasValue ? _periods.ToList().FindIndex(p => p.Id == prevId.Value) : 0;
                    _cmbPeriod.SelectedIndex = idx >= 0 ? idx : 0;
                }
                else
                {
                    _demandCells = Array.Empty<ShiftDemandCellDto>();
                    _dgvDemand.DataSource = null;
                }
            }
            finally
            {
                _suppressEvents = false;
            }

            _lblStatus.Text = "Đã kết nối BLL (IDepartmentHeadService)";
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing) _lblStatus.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }

        await LoadDemandGridAsync();
        await LoadDecisionMatrixAsync();
    }

    private async Task LoadDemandGridAsync()
    {
        if (_service == null || _deptId <= 0 || _cmbPeriod.SelectedItem is not ComboItem<int> period) return;
        var grid = await _service.GetDepartmentDemandGridAsync(_deptId, period.Value);
        if (IsDisposed || Disposing) return;

        _demandCells = grid.Cells;
        _suppressEvents = true;
        try
        {
            _dgvDemand.DataSource = _demandCells.Select((c, idx) => new
            {
                Index = idx,
                Ngay = c.WorkDate.ToString("dd/MM/yyyy"),
                Ca = DepartmentHeadPageHelper.FormatShift(c.Shift),
                DangKy = $"{c.CurrentBidders} / {c.TotalRooms}",
                DaDuyet = c.ApprovedCount,
                MucDo = DepartmentHeadPageHelper.FormatDemandLevel(c.Level),
                CaHot = c.IsHotShift ? "Hot" : "-",
                UngVien = string.Join(", ", c.Bidders.Select(b => b.DoctorName))
            }).ToList();

            if (_dgvDemand.Columns["Index"] != null) _dgvDemand.Columns["Index"]!.Visible = false;
            _dgvDemand.ClearSelection();
        }
        finally
        {
            _suppressEvents = false;
        }
        _lblDemandSummary.Text = $"1. Lưới nhu cầu ca — {grid.DepartmentName} (Tổng {grid.TotalActiveRooms} phòng, {_demandCells.Count} ca)";
        _lblRecordCount.Text = $"Kỳ: {period} | Số ca: {_demandCells.Count}";
    }

    private async Task OnDemandRowSelectedAsync()
    {
        if (_dgvDemand.CurrentRow?.Cells["Index"]?.Value is not int idx || idx < 0 || idx >= _demandCells.Count)
            return;

        var cell = _demandCells[idx];
        _dtpMatrixDate.Value = cell.WorkDate.ToDateTime(TimeOnly.MinValue);
        _cmbMatrixShift.SelectedIndex = cell.Shift == ExamShift.Morning ? 0 : 1;
        await LoadDecisionMatrixAsync();
    }

    private async Task LoadDecisionMatrixAsync()
    {
        if (_service == null || _deptId <= 0) return;
        var date = DateOnly.FromDateTime(_dtpMatrixDate.Value.Date);
        var shift = (_cmbMatrixShift.SelectedItem as ComboItem<ExamShift>)?.Value ?? ExamShift.Morning;

        _matrix = await _service.GetDecisionMatrixAsync(_deptId, date, shift);
        if (IsDisposed || Disposing) return;

        _cmbTargetRoom.Items.Clear();
        foreach (var r in _matrix.AvailableRooms)
            _cmbTargetRoom.Items.Add(new ComboItem<int>(r.Id, $"{r.RoomNumber} - {r.RoomName}"));
        if (_cmbTargetRoom.Items.Count > 0) _cmbTargetRoom.SelectedIndex = 0;

        _dgvMatrix.DataSource = _matrix.Candidates.Select(c => new
        {
            c.ScheduleId,
            BacSi = c.DoctorName,
            ChuyenKhoa = c.Specialty ?? "-",
            TrucDem = c.HasNightDutyConflict ? "Xung đột" : "An toàn",
            LuanPhien = c.RotationBadgeText,
            SoCaTrongKy = $"{c.ApprovedShiftsThisPeriod} (Min {c.MinShiftsPerWeek}/Max {c.MaxShiftsPerWeek})",
            TaiKham = c.ContinuityOfCareFollowUpCount,
            Phong = c.RoomNumber ?? "-",
            TrangThai = DepartmentHeadPageHelper.FormatScheduleStatus(c.Status),
            GhiChu = c.DoctorNote ?? ""
        }).ToList();

        if (_dgvMatrix.Columns["ScheduleId"] != null) _dgvMatrix.Columns["ScheduleId"]!.Visible = false;
        _lblMatrixSummary.Text =
            $"2. Ma trận quyết định — {date:dd/MM/yyyy} ({DepartmentHeadPageHelper.FormatShift(shift)}) | " +
            $"Ứng viên: {_matrix.Candidates.Count} | Phòng trống: {_matrix.AvailableRooms.Count}";
    }

    private async Task ApproveSelectedCandidateAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (_dgvMatrix.CurrentRow?.Cells["ScheduleId"]?.Value is not int scheduleId)
        {
            MessageBox.Show(this, "Vui lòng chọn ứng viên trong Ma trận quyết định.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_cmbTargetRoom.SelectedItem is not ComboItem<int> room)
        {
            MessageBox.Show(this, "Không có phòng khám khả dụng để gán.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var res = await _service.ApproveShiftAsync(new ApproveShiftRequest(scheduleId, room.Value, _actorId, _deptId));
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await LoadDemandGridAsync();
        await LoadDecisionMatrixAsync();
    }

    private async Task ReallocateSelectedCandidateAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (_dgvMatrix.CurrentRow?.Cells["ScheduleId"]?.Value is not int scheduleId)
        {
            MessageBox.Show(this, "Vui lòng chọn ứng viên cần điều chuyển.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_cmbTargetRoom.SelectedItem is not ComboItem<int> room)
        {
            MessageBox.Show(this, "Vui lòng chọn phòng đích.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = "Điều chuyển sang ca / ngày khác",
            ClientSize = new Size(340, 165),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = UiHelper.BodyFont
        };
        var dtpDate = new DateTimePicker { Left = 120, Top = 18, Width = 195, Format = DateTimePickerFormat.Short, Value = _dtpMatrixDate.Value };
        var cmbShift = new ComboBox { Left = 120, Top = 56, Width = 195, DropDownStyle = ComboBoxStyle.DropDownList };
        cmbShift.Items.AddRange(new object[]
        {
            new ComboItem<ExamShift>(ExamShift.Morning, "Ca sáng"),
            new ComboItem<ExamShift>(ExamShift.Afternoon, "Ca chiều")
        });
        cmbShift.SelectedIndex = 0;
        var btnOk = new Button { Text = "Điều chuyển", Left = 125, Top = 110, DialogResult = DialogResult.OK };
        var btnCancel = new Button { Text = "Hủy", Left = 227, Top = 110, DialogResult = DialogResult.Cancel };
        UiHelper.ApplyButtonStyle(btnOk, ClassicButtonVariant.Primary, height: 32, minWidth: 94);
        UiHelper.ApplyButtonStyle(btnCancel, ClassicButtonVariant.Default, height: 32, minWidth: 88);

        dlg.Controls.AddRange(new Control[]
        {
            new Label { Text = "Ngày mới:", Left = 20, Top = 22, AutoSize = true }, dtpDate,
            new Label { Text = "Ca mới:", Left = 20, Top = 60, AutoSize = true }, cmbShift,
            btnOk, btnCancel
        });
        dlg.AcceptButton = btnOk;
        dlg.CancelButton = btnCancel;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var targetShift = (cmbShift.SelectedItem as ComboItem<ExamShift>)?.Value ?? ExamShift.Morning;
        var res = await _service.ReallocateShiftAsync(new ReallocateShiftRequest(
            scheduleId,
            DateOnly.FromDateTime(dtpDate.Value.Date),
            targetShift,
            room.Value,
            _actorId,
            _deptId));

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await LoadDemandGridAsync();
        await LoadDecisionMatrixAsync();
    }

    private async Task PublishSelectedPeriodAsync()
    {
        if (_service == null || _deptId <= 0 || _cmbPeriod.SelectedItem is not ComboItem<int> period) return;
        if (MessageBox.Show(this, "Công bố kỳ trực và tự động sinh khung giờ khám cho bệnh nhân đặt lịch?", "Xác nhận công bố", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        var res = await _service.PublishSchedulingPeriodAsync(period.Value, _actorId, _deptId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MessageBox.Show(this, $"Đã công bố kỳ trực và sinh {res.Value} khung giờ khám.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await ReloadAllAsync();
    }

    private async Task CreatePeriodAsync()
    {
        if (_service == null || _deptId <= 0) return;

        using var dlg = new Form
        {
            Text = "Tạo kỳ trực mới",
            ClientSize = new Size(400, 240),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = UiHelper.BodyFont
        };

        var txtName = new TextBox { Left = 140, Top = 18, Width = 235, Text = $"Kỳ trực tháng {DateTime.Today:MM/yyyy}" };
        var dtpStart = new DateTimePicker { Left = 140, Top = 52, Width = 235, Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(1) };
        var dtpEnd = new DateTimePicker { Left = 140, Top = 86, Width = 235, Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(14) };
        var dtpOpen = new DateTimePicker { Left = 140, Top = 120, Width = 235, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Now };
        var dtpClose = new DateTimePicker { Left = 140, Top = 154, Width = 235, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Now.AddDays(3) };

        var btnOk = new Button { Text = "Tạo kỳ", Left = 185, Top = 194, DialogResult = DialogResult.OK };
        var btnCancel = new Button { Text = "Hủy", Left = 285, Top = 194, DialogResult = DialogResult.Cancel };
        UiHelper.ApplyButtonStyle(btnOk, ClassicButtonVariant.Primary, height: 32, minWidth: 90);
        UiHelper.ApplyButtonStyle(btnCancel, ClassicButtonVariant.Default, height: 32, minWidth: 90);

        dlg.Controls.AddRange(new Control[]
        {
            new Label { Text = "Tên kỳ trực:", Left = 18, Top = 22, AutoSize = true }, txtName,
            new Label { Text = "Từ ngày:", Left = 18, Top = 56, AutoSize = true }, dtpStart,
            new Label { Text = "Đến ngày:", Left = 18, Top = 90, AutoSize = true }, dtpEnd,
            new Label { Text = "Mở đăng ký:", Left = 18, Top = 124, AutoSize = true }, dtpOpen,
            new Label { Text = "Đóng đăng ký:", Left = 18, Top = 158, AutoSize = true }, dtpClose,
            btnOk, btnCancel
        });
        dlg.AcceptButton = btnOk;
        dlg.CancelButton = btnCancel;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = await _service.CreateSchedulingPeriodAsync(new CreateSchedulingPeriodRequest(
            _deptId,
            txtName.Text.Trim(),
            DateOnly.FromDateTime(dtpStart.Value.Date),
            DateOnly.FromDateTime(dtpEnd.Value.Date),
            dtpOpen.Value,
            dtpClose.Value,
            _actorId));

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await ReloadAllAsync();
    }

    private sealed record ComboItem<T>(T Value, string Text)
    {
        public override string ToString() => Text;
    }
}
