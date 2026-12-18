using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;

namespace HIS.WinForms.Pages;

public sealed class ReceptionPage : UserControl
{
    private readonly IReceptionService _receptionService;
    private readonly int _staffAccountId;

    private readonly Label _lblHeader = new();
    private readonly TextBox _txtSearch = new();
    private readonly Button _btnSearch = new();
    private readonly Button _btnClear = new();
    private readonly Button _btnWalkIn = new();
    private readonly Button _btnReload = new();

    private readonly DataGridView _grid = new();
    private readonly CheckBox _chkIdentityVerified = new();
    private readonly Button _btnCheckIn = new();
    private readonly Label _lblMatchInfo = new();
    private readonly Label _lblStatus = new();

    private ReceptionDesk? _desk;
    private bool _isBusy;

    public ReceptionPage(IReceptionService receptionService, int staffAccountId)
    {
        _receptionService = receptionService;
        _staffAccountId = staffAccountId;

        BackColor = Theme.Canvas;
        Font = new Font("Segoe UI", 9.5F);
        Padding = new Padding(16);

        BuildLayout();
        Load += async (_, _) => await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (_isBusy) return;
        _isBusy = true;
        SetBusy(true, "Đang tải danh sách tiếp đón...");

        try
        {
            var result = await _receptionService.GetDeskAsync(_staffAccountId, _txtSearch.Text);
            if (!result.IsSuccess || result.Value is null)
            {
                _desk = null;
                _grid.Rows.Clear();
                _lblMatchInfo.Text = string.Empty;
                UpdateActionState();
                SetStatus(result.Error.Message, isError: true);
                return;
            }

            _desk = result.Value;
            _lblHeader.Text = $"Tiếp đón & Hàng đợi · {_desk.Department} · {_desk.Date:dd/MM/yyyy}";
            BindVisits(_desk.Visits);

            _lblMatchInfo.Text = _desk.Patients.Count > 0
                ? $"Tìm thấy {_desk.Patients.Count} hồ sơ bệnh nhân khớp (có thể chọn khi đăng ký Walk-in)."
                : string.Empty;

            SetStatus($"Hiển thị {_desk.Visits.Count} lượt khám · {_desk.Schedules.Count} ca đang tiếp nhận.", isError: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Lỗi tải dữ liệu tiếp đón: {ex.Message}", isError: true);
        }
        finally
        {
            _isBusy = false;
            SetBusy(false);
        }
    }

    public async Task OpenWalkInAsync()
    {
        if (_isBusy) return;
        if (_desk is null)
        {
            await RefreshAsync();
            if (_desk is null) return;
        }

        if (_desk.Schedules.Count == 0)
        {
            MessageBox.Show(this, "Hiện chưa có ca bác sĩ nào đang trực và mở tiếp nhận trong khoa.", "Không có ca khám",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new WalkInReceptionDialog(_desk.Schedules, _desk.Patients);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ResultRequest is null)
        {
            return;
        }

        _isBusy = true;
        SetBusy(true, "Đang đăng ký bệnh nhân Walk-in...");
        try
        {
            var result = await _receptionService.RegisterWalkInAsync(_staffAccountId, dialog.ResultRequest);
            if (!result.IsSuccess)
            {
                MessageBox.Show(this, result.Error.Message, "Không thể đăng ký Walk-in",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetStatus(result.Error.Message, isError: true);
                return;
            }

            MessageBox.Show(this, $"Đăng ký Walk-in thành công.\nSố thứ tự: {result.Value}", "Tiếp nhận thành công",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            _isBusy = false;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi hệ thống", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus($"Lỗi đăng ký Walk-in: {ex.Message}", isError: true);
        }
        finally
        {
            _isBusy = false;
            SetBusy(false);
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.Canvas
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 1. Header
        _lblHeader.Text = "Tiếp đón & Hàng đợi";
        _lblHeader.Font = new Font("Segoe UI Semibold", 14F);
        _lblHeader.ForeColor = Theme.Navy;
        _lblHeader.AutoSize = true;
        _lblHeader.Margin = new Padding(0, 0, 0, 8);

        // 2. Search & toolbar
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            BackColor = Theme.Canvas,
            Margin = new Padding(0, 0, 0, 10)
        };

        _txtSearch.Width = 280;
        _txtSearch.BorderStyle = BorderStyle.FixedSingle;
        _txtSearch.PlaceholderText = "Tìm theo Mã hẹn, SĐT, CCCD hoặc STT...";
        _txtSearch.Margin = new Padding(0, 4, 6, 4);
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await RefreshAsync();
        };

        StyleButton(_btnSearch, "Tìm kiếm", Theme.Navy, Color.White, 92);
        _btnSearch.Click += async (_, _) => await RefreshAsync();

        StyleButton(_btnClear, "Xóa lọc", Theme.Surface, Theme.Text, 82, bordered: true);
        _btnClear.Click += async (_, _) =>
        {
            _txtSearch.Clear();
            await RefreshAsync();
        };

        StyleButton(_btnWalkIn, "+ Tiếp nhận Walk-in", Theme.Blue, Color.White, 160);
        _btnWalkIn.Click += async (_, _) => await OpenWalkInAsync();

        StyleButton(_btnReload, "Làm mới", Theme.Surface, Theme.Navy, 88, bordered: true);
        _btnReload.Click += async (_, _) => await RefreshAsync();

        bar.Controls.AddRange([_txtSearch, _btnSearch, _btnClear, _btnWalkIn, _btnReload]);

        // 3. Visits grid card
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        ConfigureGrid();
        gridCard.Controls.Add(_grid);

        // 4. Bottom check-in & status panel
        var bottomCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(12), Margin = new Padding(0, 10, 0, 0) };
        var bottomLayout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2 };

        var actionRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _chkIdentityVerified.Text = "Đã đối chiếu giấy tờ tùy thân (CCCD / BHYT)";
        _chkIdentityVerified.Checked = true;
        _chkIdentityVerified.AutoSize = true;
        _chkIdentityVerified.Margin = new Padding(0, 7, 16, 4);

        StyleButton(_btnCheckIn, "Check-in & Cấp STT", Theme.Green, Color.White, 155);
        _btnCheckIn.Enabled = false;
        _btnCheckIn.Click += async (_, _) => await CheckInSelectedAsync();

        _lblMatchInfo.AutoSize = true;
        _lblMatchInfo.ForeColor = Theme.Blue;
        _lblMatchInfo.Margin = new Padding(14, 7, 0, 4);

        actionRow.Controls.AddRange([_chkIdentityVerified, _btnCheckIn, _lblMatchInfo]);

        _lblStatus.AutoSize = true;
        _lblStatus.ForeColor = Theme.Muted;
        _lblStatus.Margin = new Padding(0, 6, 0, 0);

        bottomLayout.Controls.Add(actionRow, 0, 0);
        bottomLayout.Controls.Add(_lblStatus, 0, 1);
        bottomCard.Controls.Add(bottomLayout);

        root.Controls.Add(_lblHeader, 0, 0);
        root.Controls.Add(bar, 0, 1);
        root.Controls.Add(gridCard, 0, 2);
        root.Controls.Add(bottomCard, 0, 3);
        Controls.Add(root);
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.BackgroundColor = Theme.Surface;
        _grid.BorderStyle = BorderStyle.None;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.ReadOnly = true;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.RowHeadersVisible = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.RowTemplate.Height = 34;

        _grid.Columns.Add("Queue", "STT");
        _grid.Columns.Add("Code", "Mã hẹn");
        _grid.Columns.Add("Patient", "Bệnh nhân");
        _grid.Columns.Add("Phone", "SĐT");
        _grid.Columns.Add("Doctor", "Bác sĩ");
        _grid.Columns.Add("Room", "Phòng");
        _grid.Columns.Add("Time", "Giờ hẹn");
        _grid.Columns.Add("Channel", "Kênh");
        _grid.Columns.Add("Status", "Trạng thái");

        _grid.Columns["Queue"]!.FillWeight = 45;
        _grid.Columns["Code"]!.FillWeight = 85;
        _grid.Columns["Patient"]!.FillWeight = 135;
        _grid.Columns["Phone"]!.FillWeight = 85;
        _grid.Columns["Doctor"]!.FillWeight = 110;
        _grid.Columns["Room"]!.FillWeight = 55;
        _grid.Columns["Time"]!.FillWeight = 60;
        _grid.Columns["Channel"]!.FillWeight = 65;
        _grid.Columns["Status"]!.FillWeight = 95;

        _grid.SelectionChanged += (_, _) => UpdateActionState();
    }

    private void BindVisits(IReadOnlyList<ReceptionVisit> visits)
    {
        _grid.Rows.Clear();
        foreach (var v in visits)
        {
            int idx = _grid.Rows.Add(
                v.QueueNumber ?? "—",
                v.Code,
                v.PatientName,
                v.Phone,
                v.Doctor,
                string.IsNullOrWhiteSpace(v.Room) ? "—" : v.Room,
                v.ArrivalTime.ToString("HH:mm"),
                v.Channel == BookingChannel.Web ? "Đặt Web" : "Trực tiếp",
                FormatStatus(v.StatusId));

            _grid.Rows[idx].Tag = v;
        }
        UpdateActionState();
    }

    private async Task CheckInSelectedAsync()
    {
        if (_isBusy || SelectedVisit() is not { } visit) return;

        _isBusy = true;
        SetBusy(true, $"Đang check-in lịch hẹn {visit.Code}...");
        try
        {
            var result = await _receptionService.CheckInAsync(_staffAccountId, visit.Id, _chkIdentityVerified.Checked);
            if (!result.IsSuccess)
            {
                MessageBox.Show(this, result.Error.Message, "Không thể check-in",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SetStatus(result.Error.Message, isError: true);
                return;
            }

            MessageBox.Show(this, $"Check-in thành công cho {visit.PatientName}.\nSố thứ tự: {result.Value}",
                "Check-in thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _isBusy = false;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi hệ thống", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus($"Lỗi check-in: {ex.Message}", isError: true);
        }
        finally
        {
            _isBusy = false;
            SetBusy(false);
        }
    }

    private ReceptionVisit? SelectedVisit() =>
        _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as ReceptionVisit : null;

    private void UpdateActionState()
    {
        var visit = SelectedVisit();
        bool canCheckIn = visit is not null
            && (visit.StatusId == (int)AppointmentStatusId.Pending
                || visit.StatusId == (int)AppointmentStatusId.Confirmed);
        _btnCheckIn.Enabled = !_isBusy && canCheckIn;
    }

    private static string FormatStatus(int statusId) => (AppointmentStatusId)statusId switch
    {
        AppointmentStatusId.Pending => "Chờ xác nhận",
        AppointmentStatusId.Confirmed => "Đã xác nhận",
        AppointmentStatusId.CheckedIn => "Đã tiếp nhận",
        AppointmentStatusId.ReadyForDoctor => "Chờ khám BS",
        AppointmentStatusId.InProgress => "Đang khám",
        AppointmentStatusId.Completed => "Hoàn tất",
        AppointmentStatusId.Cancelled => "Đã hủy",
        AppointmentStatusId.NoShow => "Vắng mặt",
        AppointmentStatusId.Expired => "Hết hạn",
        AppointmentStatusId.RescheduleRequired => "Cần đổi lịch",
        _ => $"#{statusId}"
    };

    private static void StyleButton(Button btn, string text, Color back, Color fore, int width, bool bordered = false)
    {
        btn.Text = text;
        btn.Size = new Size(width, 30);
        btn.Margin = new Padding(4, 2, 4, 2);
        btn.FlatStyle = FlatStyle.Flat;
        btn.BackColor = back;
        btn.ForeColor = fore;
        btn.FlatAppearance.BorderSize = bordered ? 1 : 0;
        if (bordered) btn.FlatAppearance.BorderColor = Theme.LineDark;
        btn.Cursor = Cursors.Hand;
    }

    private void SetBusy(bool busy, string? message = null)
    {
        UseWaitCursor = busy;
        _btnSearch.Enabled = !busy;
        _btnClear.Enabled = !busy;
        _btnWalkIn.Enabled = !busy;
        _btnReload.Enabled = !busy;
        UpdateActionState();
        if (message is not null) SetStatus(message, isError: false);
    }

    private void SetStatus(string message, bool isError)
    {
        _lblStatus.Text = message;
        _lblStatus.ForeColor = isError ? Theme.Red : Theme.Muted;
    }
}
