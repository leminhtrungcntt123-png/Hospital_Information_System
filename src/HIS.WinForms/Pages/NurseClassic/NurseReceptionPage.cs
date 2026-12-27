using System.Windows.Forms;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Dialogs;
using HIS.WinForms.Forms;
using HIS.WinForms.Pages.AdminClassic;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Trang Tiếp đón & Gọi số cho vai trò Điều dưỡng / Lễ tân (Classic UI).
/// Hỗ trợ cấp STT nhánh A/B, nhận diện trễ >15p -> B, gắn ưu tiên Luật KBCB 2023, quét QR, chốt NoShow và mở màn hình TV hàng đợi.
/// </summary>
public sealed class NurseReceptionPage : UserControl
{
    private readonly IReceptionService? _receptionService;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly int _staffAccountId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private readonly ClassicPageShell _shell;
    private readonly TextBox _txtSearch;
    private readonly ComboBox _cboStatusFilter;
    private readonly ComboBox _cboCheckInPriority;
    private readonly CheckBox _chkIdentityVerified;
    private readonly Button _btnCheckIn;
    private readonly Button _btnWalkIn;
    private readonly Button _btnFinalizeNoShows;
    private readonly Button _btnQueueDisplay;

    private ReceptionDesk? _desk;
    private QueueDisplayForm? _queueDisplayForm;

    public NurseReceptionPage(
        IReceptionService? receptionService,
        int staffAccountId,
        IServiceScopeFactory? scopeFactory = null)
    {
        _receptionService = receptionService;
        _staffAccountId = staffAccountId;
        _scopeFactory = scopeFactory;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell(
            "Tiếp đón & Gọi số (Nhánh A / B)",
            "Đối chiếu CCCD/QR, check-in cấp STT nhánh A/B, gắn ưu tiên Luật KBCB 2023 và tiếp nhận bệnh nhân Walk-in");

        DataGridViewHelper.SetColumnSpecs(
            _shell.Grid,
            new GridColumnSpec("STT", 72, 62, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("MaLich", 115, 95),
            new GridColumnSpec("BenhNhan", 155, 125),
            new GridColumnSpec("NgaySinh", 92, 82),
            new GridColumnSpec("SDT", 102, 92),
            new GridColumnSpec("BacSi", 135, 110),
            new GridColumnSpec("Phong", 72, 60),
            new GridColumnSpec("GioDen", 72, 62, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("Kenh", 115, 95),
            new GridColumnSpec("UuTien", 145, 110),
            new GridColumnSpec("TrangThai", 150, 120));
        _shell.Grid.SizeChanged += (_, _) => DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);

        _btnWalkIn = ClassicPageShell.CreateClassicButton("Đăng ký Walk-in (B)", 165, ClassicButtonVariant.Success, AppIcons.Act_Add);
        _btnWalkIn.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, OpenWalkInAsync, _shell.ConnectionStatusLabel);

        _btnCheckIn = ClassicPageShell.CreateClassicButton("Check-in & Cấp STT", 160, ClassicButtonVariant.Primary, AppIcons.Act_Approve);
        _btnCheckIn.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, CheckInSelectedAsync, _shell.ConnectionStatusLabel);

        _btnFinalizeNoShows = ClassicPageShell.CreateClassicButton("Chốt vắng mặt cuối ca", 175, ClassicButtonVariant.Warning, AppIcons.Status_Warning);
        _btnFinalizeNoShows.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, FinalizeNoShowsAsync, _shell.ConnectionStatusLabel);

        _btnQueueDisplay = ClassicPageShell.CreateClassicButton("Mở màn hình hàng đợi", 175, ClassicButtonVariant.Primary, AppIcons.Side_Appointments);
        _btnQueueDisplay.Click += (_, _) => OpenQueueDisplay();

        _shell.ToolbarPanel.Controls.Add(btnRefresh);
        _shell.ToolbarPanel.Controls.Add(_btnWalkIn);
        _shell.ToolbarPanel.Controls.Add(_btnCheckIn);
        _shell.ToolbarPanel.Controls.Add(_btnFinalizeNoShows);
        _shell.ToolbarPanel.Controls.Add(_btnQueueDisplay);

        _txtSearch = NursePageHelper.CreateSearchTextBox("Mã lịch / Quét QR (HIS|APPT|...) / SĐT...", 270);
        _txtSearch.Margin = new Padding(0, 4, 4, 4);
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
            }
        };

        _cboStatusFilter = NursePageHelper.CreateFilterComboBox(210);
        _cboStatusFilter.Items.AddRange(new object[]
        {
            "Tất cả trạng thái",
            "Chờ check-in (Đã xác nhận)",
            "Đã check-in (Chờ sinh hiệu)",
            "Sẵn sàng khám",
            "Đang khám"
        });
        _cboStatusFilter.SelectedIndex = 0;
        _cboStatusFilter.SelectedIndexChanged += (_, _) => BindVisits();

        _cboCheckInPriority = NursePageHelper.CreateFilterComboBox(265);
        _cboCheckInPriority.Items.Add("Tự động gợi ý theo tuổi (<6T, ≥75T)");
        foreach (var opt in QueuePriorityRules.Options)
        {
            _cboCheckInPriority.Items.Add(opt.Label);
        }
        _cboCheckInPriority.SelectedIndex = 0;

        _chkIdentityVerified = new CheckBox
        {
            Text = "Đã đối chiếu CCCD / BHYT",
            AutoSize = true,
            Checked = true,
            Anchor = AnchorStyles.Left,
            Font = UiHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(8, 4, 6, 4)
        };

        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Anchor = AnchorStyles.Left;
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnSearch);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Trạng thái:"));
        _shell.FilterPanel.Controls.Add(_cboStatusFilter);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Ưu tiên Check-in:"));
        _shell.FilterPanel.Controls.Add(_cboCheckInPriority);
        _shell.FilterPanel.Controls.Add(_chkIdentityVerified);

        _shell.Grid.SelectionChanged += (_, _) => UpdateActionState();

        Controls.Add(_shell);
        Load += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
    }

    private async Task LoadDataAsync()
    {
        if (_receptionService == null || _staffAccountId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "Thiếu dịch vụ tiếp đón hoặc phiên đăng nhập.";
            return;
        }

        _shell.ConnectionStatusLabel.Text = "Đang tải danh sách tiếp đón...";
        string keyword = _txtSearch.Text.Trim();
        var result = await _receptionService.GetDeskAsync(_staffAccountId, keyword);
        if (IsDisposed || Disposing) return;

        if (!result.IsSuccess || result.Value is null)
        {
            _desk = null;
            _shell.Grid.DataSource = null;
            _shell.RecordCountLabel.Text = "Tổng số: 0";
            _shell.ConnectionStatusLabel.Text = result.Error.Message;
            UpdateActionState();
            return;
        }

        _desk = result.Value;
        // Fallback lọc theo tên BN / khớp gần đúng trong ngày khi BLL không khớp chính xác mã hẹn/SĐT/CCCD
        if (keyword.Length > 0 && _desk.Visits.Count == 0)
        {
            var allRes = await _receptionService.GetDeskAsync(_staffAccountId, null);
            if (IsDisposed || Disposing) return;
            if (allRes.IsSuccess && allRes.Value is not null)
            {
                var matched = allRes.Value.Visits
                    .Where(v => v.PatientName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                             || v.Code.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                             || v.Phone.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                             || (v.QueueNumber?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
                _desk = _desk with { Visits = matched };
            }
        }
        BindVisits();
        _shell.ConnectionStatusLabel.Text =
            $"Khoa {_desk.Department} ({_desk.Date:dd/MM/yyyy}) · {_desk.Schedules.Count} ca đang tiếp nhận";
    }

    private void BindVisits()
    {
        if (_desk == null || IsDisposed || Disposing) return;

        IEnumerable<ReceptionVisit> visits = _desk.Visits;
        visits = _cboStatusFilter.SelectedIndex switch
        {
            1 => visits.Where(v => v.StatusId == (int)AppointmentStatusId.Confirmed),
            2 => visits.Where(v => v.StatusId == (int)AppointmentStatusId.CheckedIn),
            3 => visits.Where(v => v.StatusId == (int)AppointmentStatusId.ReadyForDoctor),
            4 => visits.Where(v => v.StatusId == (int)AppointmentStatusId.InProgress),
            _ => visits
        };

        var rows = visits.Select(v => new
        {
            v.Id,
            v.StatusId,
            STT = string.IsNullOrWhiteSpace(v.QueueNumber) ? "-" : v.QueueNumber,
            MaLich = v.Code,
            BenhNhan = v.PatientName,
            NgaySinh = v.BirthDate.ToString("dd/MM/yyyy"),
            SDT = v.Phone,
            BacSi = v.Doctor,
            Phong = string.IsNullOrWhiteSpace(v.Room) ? "-" : v.Room,
            GioDen = v.ArrivalTime.ToString("HH:mm"),
            Kenh = v.Channel == BookingChannel.Web
                ? (v.IsLateArrival ? "A (Trễ → B)" : "A (Đặt trước)")
                : "B (Trực tiếp)",
            UuTien = QueuePriorityRules.FormatPriorityLabel(v.PriorityLevel, v.PriorityReason),
            TrangThai = NursePageHelper.FormatAppointmentStatus(v.StatusId)
        }).ToList();

        _shell.Grid.DataSource = rows;
        if (_shell.Grid.Columns.Contains("Id"))
            _shell.Grid.Columns["Id"]!.Visible = false;
        if (_shell.Grid.Columns.Contains("StatusId"))
            _shell.Grid.Columns["StatusId"]!.Visible = false;

        SetHeader("STT", "STT");
        SetHeader("MaLich", "Mã lịch");
        SetHeader("BenhNhan", "Bệnh nhân");
        SetHeader("NgaySinh", "Ngày sinh");
        SetHeader("SDT", "SĐT");
        SetHeader("BacSi", "Bác sĩ");
        SetHeader("Phong", "Phòng");
        SetHeader("GioDen", "Giờ hẹn");
        SetHeader("Kenh", "Kênh (A/B)");
        SetHeader("UuTien", "Nhóm ưu tiên");
        SetHeader("TrangThai", "Trạng thái");

        DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);
        _shell.RecordCountLabel.Text = $"Tổng số: {rows.Count} lượt";
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        if (IsDisposed || Disposing) return;
        _btnQueueDisplay.Enabled = _scopeFactory != null;
        _btnFinalizeNoShows.Enabled = _receptionService != null;

        if (_shell.Grid.CurrentRow == null || !_shell.Grid.Columns.Contains("StatusId"))
        {
            _btnCheckIn.Enabled = false;
            return;
        }

        object? statusObj = _shell.Grid.CurrentRow.Cells["StatusId"].Value;
        bool canCheckIn = statusObj is int statusId && statusId == (int)AppointmentStatusId.Confirmed;
        _btnCheckIn.Enabled = canCheckIn;
    }

    private async Task CheckInSelectedAsync()
    {
        if (_receptionService == null) return;
        if (!NursePageHelper.TryGetSelectedRowId(_shell.Grid, "Id", out int appointmentId))
        {
            MessageBox.Show(this, "Vui lòng chọn một lượt khám cần check-in.", "Chưa chọn lượt khám",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        int? selectedPriority = null;
        string? selectedReason = null;
        if (_cboCheckInPriority.SelectedIndex > 0)
        {
            var opt = QueuePriorityRules.Options[_cboCheckInPriority.SelectedIndex - 1];
            selectedPriority = opt.Level;
            selectedReason = opt.DefaultReason;
        }

        var res = await _receptionService.CheckInWithDetailsAsync(
            _staffAccountId,
            appointmentId,
            _chkIdentityVerified.Checked,
            selectedPriority,
            selectedReason);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess || res.Value == null)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể check-in", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _shell.ConnectionStatusLabel.Text = res.Error.Message;
            return;
        }

        var info = res.Value;
        if (info.IsLateArrival && !string.IsNullOrWhiteSpace(info.WarningMessage))
        {
            MessageBox.Show(
                this,
                $"Đã cấp số thứ tự {info.QueueNumber}.\n\n{info.WarningMessage}",
                "Cảnh báo trễ giờ hẹn",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            _shell.ConnectionStatusLabel.Text = $"Đã cấp số {info.QueueNumber} (Trễ giờ → Luồng B).";
        }
        else
        {
            string okMsg = $"Check-in thành công — Đã cấp số thứ tự {info.QueueNumber}.";
            _shell.ConnectionStatusLabel.Text = okMsg;
            MessageBox.Show(this, okMsg, "Check-in & Cấp STT thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        _cboCheckInPriority.SelectedIndex = 0;
        await LoadDataAsync();
    }

    private async Task OpenWalkInAsync()
    {
        if (_receptionService == null) return;
        if (_desk == null)
        {
            await LoadDataAsync();
            if (_desk == null) return;
        }

        if (_desk.Schedules.Count == 0)
        {
            MessageBox.Show(this, "Hiện chưa có ca bác sĩ nào đang trực và mở tiếp nhận trong khoa.", "Không có ca khám",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new WalkInReceptionDialog(_desk.Schedules, _desk.Patients);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ResultRequest == null)
        {
            return;
        }

        var res = await _receptionService.RegisterWalkInAsync(_staffAccountId, dialog.ResultRequest);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Đăng ký Walk-in thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _shell.ConnectionStatusLabel.Text = res.Error.Message;
            return;
        }

        string okMsg = string.IsNullOrWhiteSpace(res.Value)
            ? "Đăng ký Walk-in thành công."
            : $"Đăng ký Walk-in thành công — Đã cấp số {res.Value}.";
        _shell.ConnectionStatusLabel.Text = okMsg;
        MessageBox.Show(this, okMsg, "Đăng ký Walk-in & Cấp STT thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadDataAsync();
    }

    private async Task FinalizeNoShowsAsync()
    {
        if (_receptionService == null) return;
        var confirm = MessageBox.Show(
            this,
            "Chuyển tất cả lịch hẹn đã xác nhận nhưng chưa tiếp nhận của các ca đã kết thúc sang trạng thái Vắng mặt (No-show) và giải phóng slot?",
            "Xác nhận chốt vắng mặt cuối ca",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes) return;

        var res = await _receptionService.FinalizeShiftNoShowsAsync(_staffAccountId);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Chốt vắng mặt thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string msg = res.Value > 0
            ? $"Đã chốt {res.Value} lịch hẹn sang trạng thái Vắng mặt (No-show) và giải phóng slot."
            : "Không có lịch hẹn nào quá giờ kết thúc ca cần chốt vắng mặt.";
        _shell.ConnectionStatusLabel.Text = msg;
        MessageBox.Show(this, msg, "Kết quả chốt cuối ca", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadDataAsync();
    }

    private void OpenQueueDisplay()
    {
        if (_scopeFactory == null)
        {
            MessageBox.Show(this, "Chưa cấu hình IServiceScopeFactory để mở màn hình hàng đợi.", "Thông báo",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_queueDisplayForm != null && !_queueDisplayForm.IsDisposed)
        {
            _queueDisplayForm.BringToFront();
            _queueDisplayForm.Focus();
            return;
        }

        int? deptId = _desk?.DepartmentId > 0 ? _desk.DepartmentId : null;
        _queueDisplayForm = new QueueDisplayForm(_scopeFactory, deptId, null);
        _queueDisplayForm.FormClosed += (_, _) => _queueDisplayForm = null;
        _queueDisplayForm.Show();
    }

    private void SetHeader(string col, string header)
    {
        if (_shell.Grid.Columns.Contains(col))
            _shell.Grid.Columns[col]!.HeaderText = header;
    }
}
