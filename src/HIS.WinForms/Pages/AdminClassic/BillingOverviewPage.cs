using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public class BillingOverviewPage : OperationPage
{
    private readonly IBillingService? _billing;
    private readonly ClassicPageShell _shell;
    private readonly DateTimePicker _dtpFrom;
    private readonly DateTimePicker _dtpTo;
    private readonly TextBox _txtSearch;
    private bool _isLoading;

    public BillingOverviewPage(IBillingService? billing)
    {
        _billing = billing;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell("Hóa đơn & Sổ cái thu chi", "Theo dõi toàn bộ giao dịch thanh toán và hoàn tiền");

        _shell.ToolbarPanel.Visible = false;

        _dtpFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 145, Margin = new Padding(4), Font = UiHelper.BodyFont, Value = DateTime.Today.AddDays(-14) };
        _dtpTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 145, Margin = new Padding(4), Font = UiHelper.BodyFont, Value = DateTime.Today };
        _txtSearch = new TextBox { Width = 240, Margin = new Padding(4), Font = UiHelper.BodyFont, PlaceholderText = "Mã hóa đơn, tên bệnh nhân..." };
        var btnFilter = ClassicPageShell.CreateClassicButton("Tra cứu", 105, ClassicButtonVariant.Primary, AppIcons.Act_Search);
        btnFilter.Click += async (_, _) => await RunPageAsync(LoadDataAsync, _shell.ConnectionStatusLabel);

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpFrom);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Đến ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpTo);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnFilter);

        Controls.Add(_shell);
        Load += async (_, _) => await RunPageAsync(LoadDataAsync, _shell.ConnectionStatusLabel);
    }

    private async Task LoadDataAsync()
    {
        if (_billing == null || _isLoading || IsDisposed || Disposing)
        {
            if (_billing == null && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "Chưa đăng ký IBillingService";
            return;
        }
        var from = DateOnly.FromDateTime(_dtpFrom.Value);
        var to = DateOnly.FromDateTime(_dtpTo.Value);
        if (from > to)
        {
            _shell.ConnectionStatusLabel.Text = "Từ ngày không được lớn hơn Đến ngày.";
            return;
        }
        _isLoading = true;
        try
        {
            var filter = new LedgerFilterDto(from, to);
            var rows = await CurrentAsync(Service(_billing).GetLedgerAsync(filter, exportAll: true, ct: ReadToken));
            if (IsDisposed || Disposing) return;
            var kw = _txtSearch.Text.Trim();
            var filtered = string.IsNullOrEmpty(kw)
                ? rows
                : rows.Where(x => x.TransactionCode.Contains(kw, StringComparison.OrdinalIgnoreCase)
                    || x.InvoiceNumber.Contains(kw, StringComparison.OrdinalIgnoreCase)
                    || x.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
            _shell.Grid.DataSource = filtered.ToList();
            _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} giao dịch";
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải thu chi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }
}
