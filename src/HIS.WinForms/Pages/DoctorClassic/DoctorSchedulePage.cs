using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;
using HIS.WinForms.Pages.DepartmentHeadClassic;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Trang theo dõi lịch khám, ca trực đêm và gửi yêu cầu báo nghỉ/đổi ca của bác sĩ.
/// </summary>
public sealed class DoctorSchedulePage : UserControl
{
    private readonly IDoctorService? _doctorService;
    private readonly IDepartmentHeadService? _deptService;
    private readonly IScheduleChangeService? _scheduleChangeService;
    private readonly IDepartmentService? _departmentCatalog;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private DoctorPageHelper.DoctorContext? _ctx;
    private IReadOnlyList<DepartmentScheduleItemDto> _schedules = Array.Empty<DepartmentScheduleItemDto>();
    private IReadOnlyList<DepartmentDutyShiftDto> _dutyShifts = Array.Empty<DepartmentDutyShiftDto>();
    private IReadOnlyList<DepartmentExceptionItemDto> _exceptions = Array.Empty<DepartmentExceptionItemDto>();

    private ComboBox _cboView = null!;
    private DataGridView _dgv = null!;
    private Label _lblCount = null!;
    private Label _lblStatus = null!;

    public DoctorSchedulePage(
        IDoctorService? doctorService,
        IDepartmentHeadService? deptService,
        IScheduleChangeService? scheduleChangeService,
        int actorId,
        IDepartmentService? departmentCatalog = null)
    {
        _doctorService = doctorService;
        _deptService = deptService;
        _scheduleChangeService = scheduleChangeService;
        _actorId = actorId;
        _departmentCatalog = departmentCatalog;
        BuildLayout();
        Load += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);

        var btnLeave = ClassicPageShell.CreateClassicButton("Báo nghỉ / Đổi ca", 150, ClassicButtonVariant.Warning, AppIcons.Act_Edit);
        btnLeave.Click += async (_, _) => await OpenLeaveDialogAsync();

        _cboView = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList, Font = UiHelper.BodyFont };
        _cboView.Items.AddRange(new object[] { "Lịch khám theo ca", "Lịch trực đêm / Ngoài giờ", "Đơn nghỉ phép & Đổi ca" });
        _cboView.SelectedIndex = 0;
        _cboView.SelectedIndexChanged += (_, _) => BindGrid();

        var shell = DoctorPageHelper.BuildListShell(
            "Lịch khám & Ca trực của tôi",
            "Theo dõi lịch khám được phân công, ca trực đêm và trạng thái đơn nghỉ/đổi ca",
            new Control[] { btnRefresh, btnLeave },
            new Control[] { ClassicPageShell.CreateFilterLabel("Chế độ xem:"), _cboView },
            out _dgv,
            out _lblCount,
            out _lblStatus);
        shell.SetSectionTitles("Thao tác lịch trực", "Chế độ hiển thị", "Lịch khám & Ca trực của bác sĩ");
        BindGrid();

        Controls.Add(shell);
    }

    private async Task LoadDataAsync()
    {
        if (_doctorService == null || _deptService == null)
        {
            _lblStatus.Text = "Dịch vụ IDoctorService / IDepartmentHeadService chưa được đăng ký.";
            return;
        }

        _lblStatus.Text = "Đang tải lịch làm việc của bác sĩ...";
        _ctx = await DoctorPageHelper.ResolveDoctorContextAsync(_doctorService, _deptService, _actorId, _departmentCatalog);
        if (_ctx == null || _ctx.DepartmentId <= 0)
        {
            _lblStatus.Text = "Không xác định được khoa của bác sĩ.";
            return;
        }

        _schedules = (await _deptService.GetSchedulesAsync(_ctx.DepartmentId))
            .Where(s => s.DoctorId == _ctx.DoctorId)
            .OrderByDescending(s => s.WorkDate)
            .ToList();
        _dutyShifts = (await _deptService.GetDutyShiftsAsync(_ctx.DepartmentId))
            .Where(d => d.AccountId == _actorId)
            .OrderByDescending(d => d.StartTime)
            .ToList();
        _exceptions = (await _deptService.GetExceptionsAsync(_ctx.DepartmentId))
            .Where(e => e.DoctorId == _ctx.DoctorId)
            .OrderByDescending(e => e.Date)
            .ToList();

        BindGrid();
        string displayName = _ctx.FullName.StartsWith("BS.", StringComparison.OrdinalIgnoreCase)
            ? _ctx.FullName
            : $"BS. {_ctx.FullName}";
        _lblStatus.Text = $"Đã tải lịch của {displayName}.";
    }

    private void BindGrid()
    {
        _dgv.Columns.Clear();
        _dgv.Rows.Clear();

        if (_cboView.SelectedIndex == 0)
        {
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", Visible = false });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "WorkDate", HeaderText = "Ngày khám", Width = 115 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Shift", HeaderText = "Ca khám", Width = 110 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "Khung giờ", Width = 130 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "RoomNumber", HeaderText = "Phòng khám", Width = 115 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái", Width = 130 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Note", HeaderText = "Ghi chú", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

            foreach (var s in _schedules)
            {
                _dgv.Rows.Add(
                    s.Id,
                    s.WorkDate.ToString("dd/MM/yyyy"),
                    DepartmentHeadPageHelper.FormatShift(s.Shift),
                    $"{s.StartTime:HH:mm} - {s.EndTime:HH:mm}",
                    s.RoomNumber ?? "-",
                    DepartmentHeadPageHelper.FormatScheduleStatus(s.Status),
                    s.DoctorNote ?? "-");
            }
            _lblCount.Text = $"Tổng số: {_schedules.Count} ca khám";
        }
        else if (_cboView.SelectedIndex == 1)
        {
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", Visible = false });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "StartTime", HeaderText = "Bắt đầu", Width = 155 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "EndTime", HeaderText = "Kết thúc", Width = 155 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "AssignedBy", HeaderText = "Người phân công", Width = 160 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Note", HeaderText = "Ghi chú", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

            foreach (var d in _dutyShifts)
            {
                _dgv.Rows.Add(d.Id, d.StartTime.ToString("dd/MM/yyyy HH:mm"), d.EndTime.ToString("dd/MM/yyyy HH:mm"), d.AssignedByName ?? "-", d.Note ?? "-");
            }
            _lblCount.Text = $"Tổng số: {_dutyShifts.Count} ca trực";
        }
        else
        {
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", Visible = false });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "Ngày", Width = 115 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Shift", HeaderText = "Ca", Width = 100 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Loại", Width = 140 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái", Width = 115 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Replacement", HeaderText = "BS thay thế", Width = 150 });
            _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Reason", HeaderText = "Lý do", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

            foreach (var e in _exceptions)
            {
                _dgv.Rows.Add(
                    e.Id,
                    e.Date.ToString("dd/MM/yyyy"),
                    e.Shift.HasValue ? DepartmentHeadPageHelper.FormatShift(e.Shift.Value) : "Cả ngày",
                    DepartmentHeadPageHelper.FormatExceptionType(e.Type),
                    DepartmentHeadPageHelper.FormatExceptionStatus(e.Status),
                    e.ReplacementDoctorName ?? "-",
                    e.Reason);
            }
            _lblCount.Text = $"Tổng số: {_exceptions.Count} đơn";
        }
    }

    private async Task OpenLeaveDialogAsync()
    {
        if (_scheduleChangeService == null || _ctx == null)
        {
            _lblStatus.Text = "Dịch vụ IScheduleChangeService chưa được đăng ký.";
            return;
        }

        using var dlg = new Form
        {
            Text = "Báo nghỉ / Đổi ca khám",
            Size = new Size(440, 220),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = ClassicThemeHelper.BodyFont
        };

        var dtp = new DateTimePicker { Dock = DockStyle.Fill, Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(1) };
        var cbo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        cbo.Items.AddRange(new object[] { "Cả ngày", "Ca sáng (MORNING)", "Ca chiều (AFTERNOON)" });
        cbo.SelectedIndex = 0;

        var tbl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(16) };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(new Label { Text = "Ngày nghỉ:", AutoSize = true, Margin = new Padding(0, 6, 8, 8), Font = ClassicThemeHelper.BodyBoldFont }, 0, 0);
        tbl.Controls.Add(dtp, 1, 0);
        tbl.Controls.Add(new Label { Text = "Ca áp dụng:", AutoSize = true, Margin = new Padding(0, 6, 8, 8), Font = ClassicThemeHelper.BodyBoldFont }, 0, 1);
        tbl.Controls.Add(cbo, 1, 1);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 8, 12, 8) };
        var btnOk = ClassicPageShell.CreateClassicButton("Xác nhận", 115, ClassicButtonVariant.Warning, AppIcons.Act_Save);
        var btnCancel = ClassicPageShell.CreateClassicButton("Đóng", 90, ClassicButtonVariant.Default, AppIcons.Act_Close);
        btnOk.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnBar.Controls.Add(btnCancel);
        btnBar.Controls.Add(btnOk);

        dlg.Controls.Add(tbl);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        string? shift = cbo.SelectedIndex switch
        {
            1 => "MORNING",
            2 => "AFTERNOON",
            _ => null
        };

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            var res = await _scheduleChangeService.ProcessDoctorLeaveAsync(_ctx.DoctorId, DateOnly.FromDateTime(dtp.Value), shift, null);
            if (res.IsSuccess)
            {
                _lblStatus.Text = "Đã xử lý báo nghỉ / điều chuyển lịch khám.";
                await LoadDataAsync();
            }
            else
            {
                _lblStatus.Text = $"Không thể xử lý: {res.Error}";
            }
        }, _lblStatus);
    }
}
