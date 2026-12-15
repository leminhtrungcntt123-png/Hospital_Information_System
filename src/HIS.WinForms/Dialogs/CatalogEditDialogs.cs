using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Dialogs;

internal sealed class RoomEditDialog : Form
{
    private readonly ComboBox _cboDept;
    private readonly TextBox _txtName;
    private readonly TextBox _txtNumber;

    public int DepartmentId => _cboDept.SelectedItem is DepartmentListItemDto d ? d.Id : 0;
    public string RoomName => _txtName.Text.Trim();
    public string RoomNumber => _txtNumber.Text.Trim();

    public RoomEditDialog(IReadOnlyList<DepartmentListItemDto> departments, AdminRoomRow? existing = null)
    {
        Text = existing == null ? "Thêm phòng khám mới" : $"Sửa phòng khám: {existing.RoomNumber}";
        Size = new Size(440, 310);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label { Text = "Chuyên khoa *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _cboDept = new ComboBox { Location = new Point(22, y + 22), Size = new Size(380, 28), DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id", DataSource = departments.ToList() };
        if (existing != null)
        {
            var match = departments.FirstOrDefault(d => d.Id == existing.DepartmentId);
            if (match != null) _cboDept.SelectedItem = match;
        }
        Controls.Add(_cboDept);
        y += 60;

        Controls.Add(new Label { Text = "Số phòng *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtNumber = new TextBox { Location = new Point(22, y + 22), Size = new Size(380, 27), Text = existing?.RoomNumber ?? "" };
        Controls.Add(_txtNumber);
        y += 60;

        Controls.Add(new Label { Text = "Tên phòng khám *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtName = new TextBox { Location = new Point(22, y + 22), Size = new Size(380, 27), Text = existing?.RoomName ?? "" };
        Controls.Add(_txtName);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Lưu", Theme.Blue, Color.White, 90, 32);
        btnSave.Location = new Point(214, 11);
        btnSave.Click += (_, _) =>
        {
            if (DepartmentId <= 0 || string.IsNullOrWhiteSpace(RoomNumber) || string.IsNullOrWhiteSpace(RoomName))
            {
                MessageBox.Show(this, "Vui lòng nhập đầy đủ khoa, số phòng và tên phòng.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(312, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}

internal sealed class ServiceEditDialog : Form
{
    private readonly ComboBox _cboType;
    private readonly TextBox _txtName;
    private readonly NumericUpDown _numPrice;
    private readonly CheckBox _chkActive;

    public int ServiceTypeId => _cboType.SelectedItem is AdminOption o ? o.Id : 0;
    public string ServiceName => _txtName.Text.Trim();
    public decimal Price => _numPrice.Value;
    public bool IsServiceActive => _chkActive.Checked;

    public ServiceEditDialog(IReadOnlyList<AdminOption> types, AdminServiceRow? existing = null)
    {
        Text = existing == null ? "Thêm dịch vụ kỹ thuật / CLS" : $"Sửa dịch vụ: {existing.Name}";
        Size = new Size(450, 340);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label { Text = "Loại dịch vụ *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _cboType = new ComboBox { Location = new Point(22, y + 22), Size = new Size(390, 28), DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id", DataSource = types.ToList() };
        if (existing != null)
        {
            var match = types.FirstOrDefault(t => t.Id == existing.ServiceTypeId);
            if (match != null) _cboType.SelectedItem = match;
        }
        Controls.Add(_cboType);
        y += 60;

        Controls.Add(new Label { Text = "Tên dịch vụ *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtName = new TextBox { Location = new Point(22, y + 22), Size = new Size(390, 27), Text = existing?.Name ?? "" };
        Controls.Add(_txtName);
        y += 60;

        Controls.Add(new Label { Text = "Đơn giá (VNĐ) *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _numPrice = new NumericUpDown { Location = new Point(22, y + 22), Size = new Size(200, 27), Maximum = 1_000_000_000M, ThousandsSeparator = true, Value = existing?.Price ?? 0M };
        Controls.Add(_numPrice);

        _chkActive = new CheckBox { Text = "Đang áp dụng", Location = new Point(240, y + 24), AutoSize = true, Checked = existing?.IsActive ?? true };
        Controls.Add(_chkActive);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Lưu", Theme.Blue, Color.White, 90, 32);
        btnSave.Location = new Point(224, 11);
        btnSave.Click += (_, _) =>
        {
            if (ServiceTypeId <= 0 || string.IsNullOrWhiteSpace(ServiceName))
            {
                MessageBox.Show(this, "Vui lòng chọn loại dịch vụ và nhập tên dịch vụ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(322, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}

internal sealed class MedicationEditDialog : Form
{
    private readonly TextBox _txtName;
    private readonly TextBox _txtIngredient;
    private readonly TextBox _txtStrength;
    private readonly TextBox _txtUnit;
    private readonly NumericUpDown _numPrice;
    private readonly CheckBox _chkActive;

    public string MedName => _txtName.Text.Trim();
    public string? ActiveIngredient => string.IsNullOrWhiteSpace(_txtIngredient.Text) ? null : _txtIngredient.Text.Trim();
    public string? Strength => string.IsNullOrWhiteSpace(_txtStrength.Text) ? null : _txtStrength.Text.Trim();
    public string Unit => _txtUnit.Text.Trim();
    public decimal Price => _numPrice.Value;
    public bool IsMedActive => _chkActive.Checked;

    public MedicationEditDialog(AdminMedicationRow? existing = null)
    {
        Text = existing == null ? "Thêm thuốc mới" : $"Sửa thuốc: {existing.Name}";
        Size = new Size(460, 410);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label { Text = "Tên thuốc *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtName = new TextBox { Location = new Point(22, y + 22), Size = new Size(400, 27), Text = existing?.Name ?? "" };
        Controls.Add(_txtName);
        y += 58;

        Controls.Add(new Label { Text = "Hoạt chất", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtIngredient = new TextBox { Location = new Point(22, y + 22), Size = new Size(400, 27), Text = existing?.ActiveIngredient ?? "" };
        Controls.Add(_txtIngredient);
        y += 58;

        Controls.Add(new Label { Text = "Hàm lượng", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Đơn vị tính *", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtStrength = new TextBox { Location = new Point(22, y + 22), Size = new Size(192, 27), Text = existing?.Strength ?? "" };
        _txtUnit = new TextBox { Location = new Point(230, y + 22), Size = new Size(192, 27), Text = existing?.Unit ?? "Viên" };
        Controls.Add(_txtStrength);
        Controls.Add(_txtUnit);
        y += 58;

        Controls.Add(new Label { Text = "Đơn giá (VNĐ) *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _numPrice = new NumericUpDown { Location = new Point(22, y + 22), Size = new Size(200, 27), Maximum = 1_000_000_000M, ThousandsSeparator = true, Value = existing?.Price ?? 0M };
        _chkActive = new CheckBox { Text = "Đang sử dụng", Location = new Point(240, y + 24), AutoSize = true, Checked = existing?.IsActive ?? true };
        Controls.Add(_numPrice);
        Controls.Add(_chkActive);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Lưu", Theme.Blue, Color.White, 90, 32);
        btnSave.Location = new Point(234, 11);
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(MedName) || string.IsNullOrWhiteSpace(Unit))
            {
                MessageBox.Show(this, "Vui lòng nhập tên thuốc và đơn vị tính.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(332, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}
