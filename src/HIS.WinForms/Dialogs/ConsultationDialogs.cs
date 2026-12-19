using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Dialogs;

internal sealed class LabResultEditDialog : Form
{
    private readonly TextBox _txtResult;
    private readonly TextBox _txtFilePath;

    public string ResultText => _txtResult.Text.Trim();
    public string? ResultFilePath => string.IsNullOrWhiteSpace(_txtFilePath.Text) ? null : _txtFilePath.Text.Trim();

    public LabResultEditDialog(DoctorLabOrderDto order)
    {
        Text = $"Kết quả CLS: {order.ServiceName} ({order.PatientName})";
        Size = new Size(520, 360);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label
        {
            Text = $"Phiếu: {order.AppointmentCode} · Bệnh nhân: {order.PatientName} · Dịch vụ: {order.ServiceName}",
            Location = new Point(22, y),
            Size = new Size(460, 22),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Theme.Blue
        });
        y += 30;

        Controls.Add(new Label { Text = "Nội dung / Kết luận cận lâm sàng *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtResult = new TextBox { Location = new Point(22, y + 22), Size = new Size(460, 110), Multiline = true, ScrollBars = ScrollBars.Vertical, Text = order.ResultText ?? "" };
        Controls.Add(_txtResult);
        y += 144;

        Controls.Add(new Label { Text = "Tệp kết quả đính kèm (PDF, Ảnh, TXT...)", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtFilePath = new TextBox { Location = new Point(22, y + 22), Size = new Size(340, 27), Text = order.ResultFilePath ?? "" };
        var btnBrowse = UiHelpers.CreateButton("Chọn tệp...", Theme.Surface, Theme.Navy, 112, 28);
        btnBrowse.Location = new Point(370, y + 21);
        btnBrowse.Click += (_, _) => OnBrowseFile(order.LabOrderId);
        Controls.Add(_txtFilePath);
        Controls.Add(btnBrowse);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Lưu & Trả kết quả", Theme.Green, Color.White, 150, 32);
        btnSave.Location = new Point(226, 11);
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(ResultText) && string.IsNullOrWhiteSpace(ResultFilePath))
            {
                MessageBox.Show(this, "Vui lòng nhập kết quả hoặc đính kèm tệp kết quả.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(384, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }

    private void OnBrowseFile(int orderId)
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Chọn tệp kết quả xét nghiệm / CĐHA",
            Filter = "Tài liệu & Ảnh|*.pdf;*.png;*.jpg;*.jpeg;*.txt;*.docx|Tất cả|*.*"
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var labDir = Path.Combine(AppContext.BaseDirectory, "LabResults");
            Directory.CreateDirectory(labDir);
            var safeName = $"order_{orderId}_{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(ofd.FileName)}";
            var destPath = Path.Combine(labDir, safeName);
            File.Copy(ofd.FileName, destPath, overwrite: true);
            _txtFilePath.Text = destPath;
        }
        catch
        {
            _txtFilePath.Text = ofd.FileName;
        }
    }
}

internal sealed class CompleteAfterLabsDialog : Form
{
    private readonly TextBox _txtIcd;
    private readonly TextBox _txtPrimaryDesc;
    private readonly TextBox _txtSecondary;
    private readonly TextBox _txtConclusion;
    private readonly TextBox _txtRxNote;
    private readonly ComboBox _cboMed;
    private readonly NumericUpDown _numQty;
    private readonly TextBox _txtDosage;
    private readonly CheckBox _chkReplaceRx;
    private readonly DataGridView _gridRx;
    private readonly List<CreatePrescriptionItemDto> _rxItems = [];

    public string IcdCode => _txtIcd.Text.Trim();
    public string PrimaryDesc => _txtPrimaryDesc.Text.Trim();
    public string? SecondaryDesc => string.IsNullOrWhiteSpace(_txtSecondary.Text) ? null : _txtSecondary.Text.Trim();
    public string? Conclusion => string.IsNullOrWhiteSpace(_txtConclusion.Text) ? null : _txtConclusion.Text.Trim();
    public string? RxNote => string.IsNullOrWhiteSpace(_txtRxNote.Text) ? null : _txtRxNote.Text.Trim();
    public bool ReplaceExistingPrescriptions => _chkReplaceRx.Checked;
    public List<CreatePrescriptionItemDto> PrescriptionItems => _rxItems;

    public CompleteAfterLabsDialog(DoctorLabOrderDto order, IReadOnlyList<AdminMedicationRow> medications)
    {
        Text = $"Chẩn đoán cuối cùng sau CLS: {order.PatientName}";
        Size = new Size(680, 620);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 16;
        var labBox = new Panel { Location = new Point(20, y), Size = new Size(624, 78), BackColor = Theme.BlueSoft, Padding = new Padding(10) };
        var lblLabSummary = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Theme.Navy,
            Font = new Font("Segoe UI", 9F),
            Text = $"Dịch vụ: {order.ServiceName} ({order.Status})\nKết quả: {(string.IsNullOrWhiteSpace(order.ResultText) ? "(Chưa có mô tả)" : order.ResultText)}"
        };
        labBox.Controls.Add(lblLabSummary);
        if (!string.IsNullOrWhiteSpace(order.ResultFilePath))
        {
            var btnOpenFile = UiHelpers.CreateButton("Mở file kết quả", Theme.Blue, Color.White, 130, 28);
            btnOpenFile.Dock = DockStyle.Right;
            btnOpenFile.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(order.ResultFilePath) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, $"Không mở được tệp: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            labBox.Controls.Add(btnOpenFile);
        }
        Controls.Add(labBox);
        y += 88;

        Controls.Add(new Label { Text = "Mã ICD-10 *", Location = new Point(20, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Chẩn đoán chính *", Location = new Point(150, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtIcd = new TextBox { Location = new Point(20, y + 22), Size = new Size(118, 27), Text = order.PrimaryDiagnosisCode ?? "" };
        _txtPrimaryDesc = new TextBox { Location = new Point(150, y + 22), Size = new Size(494, 27), Text = order.PrimaryDiagnosisDesc ?? "" };
        Controls.Add(_txtIcd);
        Controls.Add(_txtPrimaryDesc);
        y += 56;

        Controls.Add(new Label { Text = "Chẩn đoán phụ", Location = new Point(20, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtSecondary = new TextBox { Location = new Point(20, y + 22), Size = new Size(624, 27) };
        Controls.Add(_txtSecondary);
        y += 56;

        Controls.Add(new Label { Text = "Kết luận & Hướng điều trị", Location = new Point(20, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtConclusion = new TextBox { Location = new Point(20, y + 22), Size = new Size(624, 52), Multiline = true, Text = order.Conclusion ?? "" };
        Controls.Add(_txtConclusion);
        y += 82;

        Controls.Add(new Label { Text = "Bổ sung đơn thuốc (nếu có):", Location = new Point(20, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _chkReplaceRx = new CheckBox { Text = "Ghi đè đơn thuốc giai đoạn 1", Location = new Point(430, y), AutoSize = true };
        Controls.Add(_chkReplaceRx);
        y += 24;

        _cboMed = new ComboBox { Location = new Point(20, y), Size = new Size(260, 28), DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id", DataSource = medications.Where(m => m.IsActive).ToList() };
        _numQty = new NumericUpDown { Location = new Point(288, y), Size = new Size(68, 27), Minimum = 1, Maximum = 999, Value = 10 };
        _txtDosage = new TextBox { Location = new Point(364, y), Size = new Size(180, 27), PlaceholderText = "Sáng 1, Chiều 1 sau ăn" };
        var btnAddMed = UiHelpers.CreateButton("+ Thêm", Theme.Blue, Color.White, 92, 28);
        btnAddMed.Location = new Point(552, y);
        btnAddMed.Click += (_, _) => OnAddMed();
        Controls.AddRange([_cboMed, _numQty, _txtDosage, btnAddMed]);
        y += 34;

        _gridRx = UiHelpers.CreateGrid();
        _gridRx.Dock = DockStyle.None;
        _gridRx.Location = new Point(20, y);
        _gridRx.Size = new Size(624, 110);
        _gridRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thuốc", FillWeight = 110 });
        _gridRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SL", FillWeight = 35 });
        _gridRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Liều dùng", FillWeight = 110 });
        Controls.Add(_gridRx);
        y += 116;

        _txtRxNote = new TextBox { Location = new Point(20, y), Size = new Size(624, 27), PlaceholderText = "Lời dặn đơn thuốc..." };
        Controls.Add(_txtRxNote);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Chốt bệnh án & Hoàn tất ca", Theme.Green, Color.White, 195, 32);
        btnSave.Location = new Point(345, 11);
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(IcdCode) || string.IsNullOrWhiteSpace(PrimaryDesc))
            {
                MessageBox.Show(this, "Vui lòng nhập đầy đủ mã ICD-10 và chẩn đoán chính.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(550, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }

    private void OnAddMed()
    {
        if (_cboMed.SelectedItem is not AdminMedicationRow med) return;
        _rxItems.Add(new CreatePrescriptionItemDto
        {
            MedicationId = med.Id,
            Quantity = (int)_numQty.Value,
            Dosage = _txtDosage.Text.Trim(),
            UsageInstructions = _txtDosage.Text.Trim()
        });
        _gridRx.Rows.Add(med.Name, (int)_numQty.Value, _txtDosage.Text.Trim());
    }
}
