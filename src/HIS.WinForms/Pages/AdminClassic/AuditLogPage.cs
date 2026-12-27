using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class AuditLogPage : OperationPage
{
    private readonly IAdminReportService? _reportService;
    private readonly int _actorId;

    private ClassicPageShell _shell = null!;
    private DateTimePicker _dtpFrom = null!;
    private DateTimePicker _dtpTo = null!;
    private ComboBox _cmbAction = null!;
    private TextBox _txtKeyword = null!;
    private bool _isLoading;

    public AuditLogPage(IAdminReportService? reportService, int actorId)
    {
        _reportService = reportService;
        _actorId = actorId;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(LoadLogsAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Nhật ký hoạt động (Audit Log)",
            "Tra cứu lịch sử thao tác của người dùng trong hệ thống.");

        _shell.ToolbarPanel.Visible = false;

        _dtpFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 135, Margin = new Padding(4), Value = DateTime.Today.AddDays(-7) };
        _dtpTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 135, Margin = new Padding(4), Value = DateTime.Today };
        _cmbAction = new ComboBox { Width = 150, DropDownStyle = ComboBoxStyle.DropDown, Margin = new Padding(4) };
        _cmbAction.Items.AddRange(new object[] { "", "LOGIN", "CREATE", "UPDATE", "DELETE", "VIEW" });
        _txtKeyword = new TextBox { Width = 220, Margin = new Padding(4), PlaceholderText = "Tài khoản, bệnh nhân, hành động..." };
        var btnSearch = ClassicPageShell.CreateClassicButton("Tra cứu", 105, ClassicButtonVariant.Primary, AppIcons.Act_Search);
        btnSearch.Click += async (_, _) => await RunPageAsync(LoadLogsAsync, _shell.ConnectionStatusLabel);

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpFrom);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Đến ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpTo);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Hành động:"));
        _shell.FilterPanel.Controls.Add(_cmbAction);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtKeyword);
        _shell.FilterPanel.Controls.Add(btnSearch);

        Controls.Add(_shell);
    }

    private async Task LoadLogsAsync()
    {
        if (_reportService == null || _actorId <= 0 || _isLoading || IsDisposed || Disposing)
        {
            if ((_reportService == null || _actorId <= 0) && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IAdminReportService]";
            return;
        }

        var from = DateOnly.FromDateTime(_dtpFrom.Value.Date);
        var to = DateOnly.FromDateTime(_dtpTo.Value.Date);
        if (from > to)
        {
            _shell.ConnectionStatusLabel.Text = "Từ ngày không được lớn hơn Đến ngày.";
            return;
        }

        _isLoading = true;
        try
        {
            string? action = string.IsNullOrWhiteSpace(_cmbAction.Text) ? null : _cmbAction.Text.Trim();
            string? search = string.IsNullOrWhiteSpace(_txtKeyword.Text) ? null : _txtKeyword.Text.Trim();

            var logs = await CurrentAsync(Service(_reportService).GetAuditLogsAsync(_actorId, from, to, action, search, ct: ReadToken));
            if (IsDisposed || Disposing) return;

            _shell.Grid.DataSource = logs.Select(l => new
            {
                l.Id,
                ThoiGian = l.OccurredAt.ToString("dd/MM/yyyy HH:mm:ss"),
                TaiKhoan = l.Username,
                HoTen = l.FullName,
                HanhDong = l.Action,
                BenhNhan = l.PatientName ?? "-",
                DiaChiIP = l.IpAddress ?? "-"
            }).ToList();

            _shell.RecordCountLabel.Text = $"Tổng số: {logs.Count} bản ghi";
            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (GetAuditLogsAsync)";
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
}
