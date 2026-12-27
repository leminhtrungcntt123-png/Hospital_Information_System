using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public class MedicationCatalogPage : OperationPage
{
    private readonly IHospitalCatalogService? _catalog;
    private readonly ClassicPageShell _shell;
    private readonly TextBox _txtSearch;
    private readonly TextBox _txtEditName;
    private readonly TextBox _txtEditIng;
    private readonly TextBox _txtEditStr;
    private readonly TextBox _txtEditUnit;
    private readonly NumericUpDown _numEditPrice;
    private readonly CheckBox _chkEditActive;
    private IReadOnlyList<AdminMedicationRow> _all = Array.Empty<AdminMedicationRow>();
    private bool _isLoading;

    public MedicationCatalogPage(IHospitalCatalogService? catalog)
    {
        _catalog = catalog;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell("Danh mục Thuốc", "Quản lý danh mục thuốc, đơn vị tính và đơn giá");
        _shell.SetSectionTitles("Bảng điều khiển", "Tìm kiếm thuốc", "Danh sách thuốc");

        var btnAdd = ClassicPageShell.CreateClassicButton("Thêm", 95, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnEdit = ClassicPageShell.CreateClassicButton("Sửa", 95, ClassicButtonVariant.Primary, AppIcons.Act_Edit);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Default, AppIcons.Act_Refresh);
        var btnExport = ClassicPageShell.CreateClassicButton("Xuất Excel", 130, ClassicButtonVariant.Success, AppIcons.Act_Export);
        btnAdd.Click += async (_, _) => await RunPageAsync(() => UpsertAsync(null), _shell.ConnectionStatusLabel);
        btnEdit.Click += async (_, _) =>
        {
            if (_shell.Grid.CurrentRow?.DataBoundItem is AdminMedicationRow r) await RunPageAsync(() => UpsertAsync(r), _shell.ConnectionStatusLabel);
            else MessageBox.Show("Vui lòng chọn thuốc cần sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        btnRefresh.Click += async (_, _) => await RunPageAsync(() =>
        {
            ClearEditor();
            return LoadDataAsync();
        }, _shell.ConnectionStatusLabel);
        btnExport.Click += (_, _) => UiHelper.ExportGridToCsv(_shell.Grid, "thuoc", this);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnAdd, btnEdit, btnRefresh, btnExport });

        _txtEditName = new TextBox { PlaceholderText = "Nhập tên thuốc..." };
        _txtEditIng = new TextBox { PlaceholderText = "Nhập hoạt chất..." };
        _txtEditStr = new TextBox { PlaceholderText = "VD: 500mg..." };
        _txtEditUnit = new TextBox { Text = "Viên", PlaceholderText = "VD: Viên, Hộp..." };
        _numEditPrice = new NumericUpDown { Maximum = 100000000, Increment = 1000, ThousandsSeparator = true };
        _chkEditActive = new CheckBox { Text = "Đang hoạt động", Checked = true };
        _shell.SetInlineEditor("Thông tin thuốc", ClassicPageShell.CreateInlineEditorGrid(
            ("Tên thuốc:", _txtEditName),
            ("Hoạt chất:", _txtEditIng),
            ("Hàm lượng:", _txtEditStr),
            ("Đơn vị:", _txtEditUnit),
            ("Đơn giá (đ):", _numEditPrice),
            ("Trạng thái:", _chkEditActive)));
        _shell.Grid.SelectionChanged += (_, _) => PopulateEditorFromSelection();

        _txtSearch = new TextBox { Width = 280, Margin = new Padding(4), Font = UiHelper.BodyFont, PlaceholderText = "Tìm tên thuốc, hoạt chất..." };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm kiếm:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);

        Controls.Add(_shell);
        Load += async (_, _) => await RunPageAsync(LoadDataAsync, _shell.ConnectionStatusLabel);
    }

    private async Task LoadDataAsync()
    {
        if (_catalog == null || _isLoading || IsDisposed || Disposing)
        {
            if (_catalog == null && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "Chưa đăng ký IHospitalCatalogService";
            return;
        }
        _isLoading = true;
        try
        {
            _all = await CurrentAsync(Service(_catalog).GetMedicationsAsync(ct: ReadToken));
            if (IsDisposed || Disposing) return;
            _shell.BindWithoutSelection(ApplyFilter, ClearEditor);
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải thuốc: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void ApplyFilter()
    {
        var kw = _txtSearch.Text.Trim();
        var rows = string.IsNullOrEmpty(kw)
            ? _all
            : _all.Where(x => x.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || (x.ActiveIngredient?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        _shell.Grid.DataSource = rows.ToList();
        if (_shell.Grid.Columns["Id"] != null) _shell.Grid.Columns["Id"]!.HeaderText = "Mã";
        if (_shell.Grid.Columns["Name"] != null) _shell.Grid.Columns["Name"]!.HeaderText = "Tên thuốc";
        if (_shell.Grid.Columns["ActiveIngredient"] != null) _shell.Grid.Columns["ActiveIngredient"]!.HeaderText = "Hoạt chất";
        if (_shell.Grid.Columns["Strength"] != null) _shell.Grid.Columns["Strength"]!.HeaderText = "Hàm lượng";
        if (_shell.Grid.Columns["Unit"] != null) _shell.Grid.Columns["Unit"]!.HeaderText = "Đơn vị";
        if (_shell.Grid.Columns["Price"] != null) { _shell.Grid.Columns["Price"]!.HeaderText = "Đơn giá"; _shell.Grid.Columns["Price"]!.DefaultCellStyle.Format = "N0"; }
        if (_shell.Grid.Columns["IsActive"] != null) _shell.Grid.Columns["IsActive"]!.HeaderText = "Hoạt động";
        _shell.RecordCountLabel.Text = $"Tổng số: {rows.Count} thuốc";
    }

    private void PopulateEditorFromSelection()
    {
        if (_shell.IsSelectionSuppressed || _shell.Grid.SelectedRows.Count == 0) return;
        var r = ClassicPageShell.GetSelectedRow<AdminMedicationRow>(_shell.Grid);
        if (r == null) return;
        _txtEditName.Text = r.Name;
        _txtEditIng.Text = r.ActiveIngredient;
        _txtEditStr.Text = r.Strength;
        _txtEditUnit.Text = r.Unit;
        _numEditPrice.Value = Math.Clamp(r.Price, 0, 100000000);
        _chkEditActive.Checked = r.IsActive;
    }

    private void ClearEditor()
    {
        _txtEditName.Clear();
        _txtEditIng.Clear();
        _txtEditStr.Clear();
        _txtEditUnit.Text = "Viên";
        _numEditPrice.Value = 0;
        _chkEditActive.Checked = true;
    }

    private async Task UpsertAsync(AdminMedicationRow? existing)
    {
        if (_catalog == null) return;
        var name = _txtEditName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Vui lòng nhập Tên thuốc.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEditName.Focus();
            return;
        }

        try
        {
            await CurrentAsync(Service(_catalog).UpsertMedicationAsync(new UpsertMedicationRequest
            {
                Id = existing?.Id,
                Name = name,
                ActiveIngredient = _txtEditIng.Text.Trim(),
                Strength = _txtEditStr.Text.Trim(),
                Unit = _txtEditUnit.Text.Trim(),
                Price = _numEditPrice.Value,
                IsActive = _chkEditActive.Checked
            }));
            if (existing == null) ClearEditor();
            await LoadDataAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
