using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class ScheduleChangeApprovalPage : OperationPage
{
    private readonly IScheduleChangeService? _scheduleChangeService;
    private readonly int _actorId;

    private ClassicPageShell _shell = null!;
    private ComboBox _cmbStatus = null!;
    private TextBox _txtSearch = null!;
    private TextBox _txtDetailDoctor = null!;
    private TextBox _txtDetailDepartment = null!;
    private TextBox _txtDetailDateShift = null!;
    private TextBox _txtDetailTypeStatus = null!;
    private TextBox _txtDetailReplacement = null!;
    private TextBox _txtDetailReason = null!;
    private IReadOnlyList<ScheduleRequestRow> _requests = Array.Empty<ScheduleRequestRow>();
    private bool _isLoading;

    public ScheduleChangeApprovalPage(IScheduleChangeService? scheduleChangeService, int actorId)
    {
        _scheduleChangeService = scheduleChangeService;
        _actorId = actorId;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(LoadRequestsAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Duyệt yêu cầu đổi lịch",
            "Xem xét và phê duyệt hoặc từ chối các đề nghị đổi ca / nghỉ phép.");
        _shell.SetSectionTitles(body: "Danh sách yêu cầu đổi lịch");

        var btnApprove = ClassicPageShell.CreateClassicButton("Duyệt", 105, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        var btnReject = ClassicPageShell.CreateClassicButton("Từ chối", 105, ClassicButtonVariant.Danger, AppIcons.Act_Reject);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);

        btnApprove.Click += async (_, _) => await RunPageAsync(() => ReviewSelectedAsync(true), _shell.ConnectionStatusLabel);
        btnReject.Click += async (_, _) => await RunPageAsync(() => ReviewSelectedAsync(false), _shell.ConnectionStatusLabel);
        btnRefresh.Click += async (_, _) => await RunPageAsync(LoadRequestsAsync, _shell.ConnectionStatusLabel);

        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnApprove, btnReject, btnRefresh });

        _txtSearch = new TextBox
        {
            Width = 230,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm bác sĩ, khoa, lý do..."
        };
        _txtSearch.TextChanged += (_, _) => BindFiltered();

        _cmbStatus = new ComboBox { Width = 185, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4) };
        _cmbStatus.Items.AddRange(new object[] { "Tất cả", "PENDING", "APPROVED", "REJECTED" });
        _cmbStatus.SelectedIndex = 0;
        _cmbStatus.SelectedIndexChanged += (_, _) => BindFiltered();

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Trạng thái:"));
        _shell.FilterPanel.Controls.Add(_cmbStatus);

        _txtDetailDoctor = new TextBox { ReadOnly = true };
        _txtDetailDepartment = new TextBox { ReadOnly = true };
        _txtDetailDateShift = new TextBox { ReadOnly = true };
        _txtDetailTypeStatus = new TextBox { ReadOnly = true };
        _txtDetailReplacement = new TextBox { ReadOnly = true };
        _txtDetailReason = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 64 };

        _shell.SetInlineEditor("Chi tiết yêu cầu", ClassicPageShell.CreateInlineEditorGrid(
            ("Bác sĩ:", _txtDetailDoctor),
            ("Khoa:", _txtDetailDepartment),
            ("Ngày / Ca:", _txtDetailDateShift),
            ("Loại / Trạng thái:", _txtDetailTypeStatus),
            ("Bác sĩ thay thế:", _txtDetailReplacement),
            ("Lý do:", _txtDetailReason)));

        _shell.Grid.SelectionChanged += (_, _) => ShowSelectedDetail();

        Controls.Add(_shell);
    }

    private async Task LoadRequestsAsync()
    {
        if (_scheduleChangeService == null || _actorId <= 0 || _isLoading || IsDisposed || Disposing)
        {
            if ((_scheduleChangeService == null || _actorId <= 0) && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IScheduleChangeService]";
            return;
        }

        _isLoading = true;
        try
        {
            _requests = await CurrentAsync(Service(_scheduleChangeService).GetRequestsAsync(_actorId, ct: ReadToken));
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (IScheduleChangeService)";
            _shell.BindWithoutSelection(BindFiltered, ClearDetail);
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void BindFiltered()
    {
        string status = _cmbStatus.SelectedIndex > 0 ? _cmbStatus.SelectedItem?.ToString() ?? "" : "";
        string kw = _txtSearch.Text.Trim();
        var list = _requests
            .Where(r => (string.IsNullOrEmpty(status) || string.Equals(r.Status, status, StringComparison.OrdinalIgnoreCase)) &&
                        (string.IsNullOrEmpty(kw) ||
                         r.Doctor.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                         r.Department.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                         (r.Reason != null && r.Reason.Contains(kw, StringComparison.OrdinalIgnoreCase)) ||
                         (r.Replacement != null && r.Replacement.Contains(kw, StringComparison.OrdinalIgnoreCase))))
            .ToList();

        _shell.Grid.DataSource = list.Select(r => new
        {
            r.Id,
            BacSi = r.Doctor,
            Khoa = r.Department,
            Ngay = r.Date.ToString("dd/MM/yyyy"),
            Ca = r.Shift,
            Loai = r.Type,
            TrangThai = r.Status,
            NguoiThay = r.Replacement ?? "-"
        }).ToList();
        foreach (var (name, header) in new[] { ("Id", "Mã"), ("BacSi", "Bác sĩ"), ("Khoa", "Khoa"), ("Ngay", "Ngày"), ("Ca", "Ca"), ("Loai", "Loại"), ("TrangThai", "Trạng thái"), ("NguoiThay", "Người thay") })
        {
            if (_shell.Grid.Columns[name] is { } col) col.HeaderText = header;
        }
        _shell.RecordCountLabel.Text = $"Tổng số: {list.Count} yêu cầu";
    }

    private void ClearDetail()
    {
        _txtDetailDoctor.Clear();
        _txtDetailDepartment.Clear();
        _txtDetailDateShift.Clear();
        _txtDetailTypeStatus.Clear();
        _txtDetailReplacement.Clear();
        _txtDetailReason.Clear();
    }

    private void ShowSelectedDetail()
    {
        if (_shell.IsSelectionSuppressed || _shell.Grid.SelectedRows.Count == 0) return;
        var row = _shell.Grid.SelectedRows[0];
        if (row.Cells["Id"]?.Value is not int id)
        {
            ClearDetail();
            return;
        }

        var r = _requests.FirstOrDefault(x => x.Id == id);
        if (r == null)
        {
            ClearDetail();
            return;
        }

        _txtDetailDoctor.Text = r.Doctor;
        _txtDetailDepartment.Text = r.Department;
        _txtDetailDateShift.Text = $"{r.Date:dd/MM/yyyy} - Ca: {r.Shift}";
        _txtDetailTypeStatus.Text = $"{r.Type} | {r.Status}";
        _txtDetailReplacement.Text = r.Replacement ?? "(Chưa chỉ định)";
        _txtDetailReason.Text = r.Reason ?? "(Không có)";
    }

    private async Task ReviewSelectedAsync(bool approve)
    {
        if (_scheduleChangeService == null || _actorId <= 0)
        {
            MessageBox.Show(this, "Chức năng chưa kết nối IScheduleChangeService.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var selectedRow = _shell.Grid.SelectedRows.Count > 0 ? _shell.Grid.SelectedRows[0] : _shell.Grid.CurrentRow;
        if (selectedRow?.Cells["Id"]?.Value is not int id ||
            _requests.FirstOrDefault(r => r.Id == id) is not { } selected)
        {
            MessageBox.Show(this, "Vui lòng chọn một yêu cầu để xử lý.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            var request = new ScheduleDecisionRequest(id, approve, null, selected.DepartmentId);
            var result = await CurrentAsync(Service(_scheduleChangeService).ReviewAsync(_actorId, request));
            MessageBox.Show(
                this,
                $"Đã xử lý. Chuyển lịch: {result.Transferred}, Cần đặt lại: {result.NeedsRebooking}, Hết hạn giữ: {result.ExpiredHolds}.",
                "Kết quả",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            await LoadRequestsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(this, ex.Message, "Lỗi duyệt yêu cầu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
