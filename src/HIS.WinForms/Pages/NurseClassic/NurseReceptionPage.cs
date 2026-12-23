using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Dialogs;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Trang Tiếp đón & Gọi số cho vai trò Điều dưỡng / Lễ tân (Classic UI).
/// </summary>
public sealed class NurseReceptionPage : UserControl
{
    private readonly IReceptionService? _receptionService;
    private readonly int _staffAccountId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private readonly ClassicPageShell _shell;
    private readonly TextBox _txtSearch;
    private readonly ComboBox _cboStatusFilter;
    private readonly CheckBox _chkIdentityVerified;
    private readonly Button _btnCheckIn;
    private readonly Button _btnWalkIn;

    private ReceptionDesk? _desk;

    public NurseReceptionPage(IReceptionService? receptionService, int staffAccountId)
    {
        _receptionService = receptionService;
        _staffAccountId = staffAccountId;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell(
            "Tiếp đón & Gọi số",
            "Đối chiếu thông tin, check-in cấp số thứ tự và tiếp nhận bệnh nhân Walk-in");

        DataGridViewHelper.SetColumnSpecs(
            _shell.Grid,
            new GridColumnSpec("STT", 65, 55, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("MaLich", 105, 90),
            new GridColumnSpec("BenhNhan", 165, 130),
            new GridColumnSpec("NgaySinh", 95, 85),
            new GridColumnSpec("SDT", 105, 95),
            new GridColumnSpec("BacSi", 145, 115),
            new GridColumnSpec("Phong", 80, 65),
            new GridColumnSpec("GioDen", 75, 65, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("Kenh", 85, 75),
            new GridColumnSpec("UuTien", 85, 75),
            new GridColumnSpec("TrangThai", 160, 130));
        _shell.Grid.SizeChanged += (_, _) => DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);

        _btnWalkIn = ClassicPageShell.CreateClassicButton("Đăng ký Walk-in", 150, ClassicButtonVariant.Success, AppIcons.Act_Add);
        _btnWalkIn.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, OpenWalkInAsync, _shell.ConnectionStatusLabel);

        _btnCheckIn = ClassicPageShell.CreateClassicButton("Check-in & Cấp STT", 165, ClassicButtonVariant.Primary, AppIcons.Act_Approve);
        _btnCheckIn.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, CheckInSelectedAsync, _shell.ConnectionStatusLabel);

        _shell.ToolbarPanel.Controls.Add(btnRefresh);
        _shell.ToolbarPanel.Controls.Add(_btnWalkIn);
        _shell.ToolbarPanel.Controls.Add(_btnCheckIn);

        _txtSearch = NursePageHelper.CreateSearchTextBox("Mã lịch, tên BN, SĐT...", 280);
        _txtSearch.Margin = new Padding(0, 4, 4, 4);
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
            }
        };

        _cboStatusFilter = NursePageHelper.CreateFilterComboBox(240);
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
            Kenh = v.Channel == BookingChannel.Web ? "Đặt trước" : "Trực tiếp",
            UuTien = v.PriorityLevel switch
            {
                3 => "Khẩn cấp",
                2 => "Cao",
                1 => "Ưu tiên",
                _ => "Thường"
            },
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
        SetHeader("GioDen", "Giờ đến");
        SetHeader("Kenh", "Kênh");
        SetHeader("UuTien", "Ưu tiên");
        SetHeader("TrangThai", "Trạng thái");

        DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);
        _shell.RecordCountLabel.Text = $"Tổng số: {rows.Count} lượt";
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        if (IsDisposed || Disposing) return;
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

        var res = await _receptionService.CheckInAsync(_staffAccountId, appointmentId, _chkIdentityVerified.Checked);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể check-in", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _shell.ConnectionStatusLabel.Text = res.Error.Message;
            return;
        }

        string okMsg = res.Value ?? "Check-in thành công.";
        _shell.ConnectionStatusLabel.Text = okMsg;
        MessageBox.Show(this, okMsg, "Check-in & Cấp STT thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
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

        string okMsg = res.Value ?? "Đăng ký Walk-in thành công.";
        _shell.ConnectionStatusLabel.Text = okMsg;
        MessageBox.Show(this, okMsg, "Đăng ký Walk-in & Cấp STT thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadDataAsync();
    }

    private void SetHeader(string col, string header)
    {
        if (_shell.Grid.Columns.Contains(col))
            _shell.Grid.Columns[col]!.HeaderText = header;
    }
}
