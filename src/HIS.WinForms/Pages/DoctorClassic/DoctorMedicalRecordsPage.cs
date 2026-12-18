using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Trang theo dõi hồ sơ bệnh án và hoàn tất chẩn đoán/kê đơn sau kết quả cận lâm sàng.
/// </summary>
public sealed class DoctorMedicalRecordsPage : UserControl
{
    private readonly IDoctorService? _doctorService;
    private readonly IDepartmentHeadService? _deptService;
    private readonly IHospitalCatalogService? _catalogService;
    private readonly IDepartmentService? _departmentCatalog;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private DoctorPageHelper.DoctorContext? _ctx;
    private IReadOnlyList<DepartmentMedicalRecordDto> _all = Array.Empty<DepartmentMedicalRecordDto>();

    private CheckBox _chkMineOnly = null!;
    private TextBox _txtSearch = null!;
    private DataGridView _dgv = null!;
    private Label _lblCount = null!;
    private Label _lblStatus = null!;

    public DoctorMedicalRecordsPage(
        IDoctorService? doctorService,
        IDepartmentHeadService? deptService,
        IHospitalCatalogService? catalogService,
        int actorId,
        IDepartmentService? departmentCatalog = null)
    {
        _doctorService = doctorService;
        _deptService = deptService;
        _catalogService = catalogService;
        _actorId = actorId;
        _departmentCatalog = departmentCatalog;
        BuildLayout();
        Load += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);

        var btnView = ClassicPageShell.CreateClassicButton("Xem chi tiết", 125, ClassicButtonVariant.Default, AppIcons.Act_View);
        btnView.Click += (_, _) => ShowSelectedDetail();

        var btnComplete = ClassicPageShell.CreateClassicButton("Hoàn tất sau CLS", 155, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        btnComplete.Click += async (_, _) => await OpenCompleteAfterLabsDialogAsync();

        _chkMineOnly = new CheckBox
        {
            Text = "Chỉ bệnh án của tôi",
            Checked = true,
            AutoSize = true,
            Font = ClassicThemeHelper.BodyFont,
            Margin = new Padding(4, 5, 12, 4)
        };
        _chkMineOnly.CheckedChanged += (_, _) => BindGrid();

        _txtSearch = new TextBox { Width = 260, Font = UiHelper.BodyFont, PlaceholderText = "Tìm mã hẹn, bệnh nhân, chẩn đoán..." };
        _txtSearch.TextChanged += (_, _) => BindGrid();
        UiHelper.StyleInputControl(_txtSearch);

        var shell = DoctorPageHelper.BuildListShell(
            "Bệnh án & Cận lâm sàng",
            "Danh sách hồ sơ bệnh án trong khoa, xem chi tiết và hoàn tất chẩn đoán/kê đơn sau kết quả CLS",
            new Control[] { btnRefresh, btnView, btnComplete },
            new Control[] { _chkMineOnly, ClassicPageShell.CreateFilterLabel("Tìm kiếm:"), _txtSearch },
            out _dgv,
            out _lblCount,
            out _lblStatus);
        shell.SetSectionTitles("Thao tác bệnh án", "Bộ lọc bệnh án", "Danh sách hồ sơ bệnh án");
        ConfigureColumns();

        _dgv.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowSelectedDetail();
        };

        Controls.Add(shell);
    }

    private async Task LoadDataAsync()
    {
        if (_doctorService == null || _deptService == null)
        {
            _lblStatus.Text = "Dịch vụ IDoctorService / IDepartmentHeadService chưa được đăng ký.";
            return;
        }

        _lblStatus.Text = "Đang tải danh sách bệnh án...";
        _ctx = await DoctorPageHelper.ResolveDoctorContextAsync(_doctorService, _deptService, _actorId, _departmentCatalog);
        if (_ctx == null || _ctx.DepartmentId <= 0)
        {
            _lblStatus.Text = "Không xác định được khoa của bác sĩ.";
            return;
        }

        _all = await _deptService.GetMedicalRecordsAsync(_ctx.DepartmentId, _actorId);
        BindGrid();
        _lblStatus.Text = $"Đã tải {_all.Count} hồ sơ bệnh án thuộc khoa {_ctx.DepartmentName}.";
    }

    private void BindGrid()
    {
        string kw = _txtSearch.Text.Trim();
        IEnumerable<DepartmentMedicalRecordDto> query = _all;

        if (_chkMineOnly.Checked && _ctx != null)
        {
            query = query.Where(r => string.Equals(r.DoctorName, _ctx.FullName, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(kw))
        {
            query = query.Where(r =>
                r.AppointmentCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                r.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                r.DiagnosisCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                r.DiagnosisDesc.Contains(kw, StringComparison.OrdinalIgnoreCase));
        }

        var rows = query.ToList();
        ConfigureColumns();
        _dgv.Rows.Clear();

        foreach (var r in rows)
        {
            _dgv.Rows.Add(
                r.RecordId,
                r.AppointmentCode,
                r.PatientName,
                $"{r.Age} / {r.Gender}",
                r.DoctorName,
                r.CreatedAt.ToString("dd/MM/yyyy HH:mm"),
                r.DiagnosisCode,
                r.DiagnosisDesc);
        }

        _lblCount.Text = $"Tổng số: {rows.Count} bệnh án";
    }

    private void ConfigureColumns()
    {
        _dgv.Columns.Clear();
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "RecordId", HeaderText = "Mã BA", Width = 80 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "AppointmentCode", HeaderText = "Mã hẹn", Width = 120 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "PatientName", HeaderText = "Bệnh nhân", Width = 175 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "AgeGender", HeaderText = "Tuổi / Giới", Width = 110 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "DoctorName", HeaderText = "Bác sĩ", Width = 155 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "CreatedAt", HeaderText = "Ngày lập", Width = 135 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "DiagnosisCode", HeaderText = "ICD", Width = 75 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "DiagnosisDesc", HeaderText = "Chẩn đoán", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 140 });
    }

    private DepartmentMedicalRecordDto? GetSelectedRecord()
    {
        if (!DoctorPageHelper.TryGetSelectedRowId(_dgv, "RecordId", out int recordId))
            return null;
        return _all.FirstOrDefault(r => r.RecordId == recordId);
    }

    private void ShowSelectedDetail()
    {
        var rec = GetSelectedRecord();
        if (rec == null)
        {
            _lblStatus.Text = "Vui lòng chọn một hồ sơ bệnh án.";
            return;
        }

        string msg =
            $"Mã bệnh án: #{rec.RecordId} | Mã hẹn: {rec.AppointmentCode}\n" +
            $"Bệnh nhân: {rec.PatientName} ({rec.Age} tuổi, {rec.Gender})\n" +
            $"Bác sĩ: {rec.DoctorName} | Ngày lập: {rec.CreatedAt:dd/MM/yyyy HH:mm}\n\n" +
            $"Triệu chứng: {rec.Symptoms ?? "-"}\n" +
            $"Khám lâm sàng: {rec.ClinicalExamination ?? "-"}\n" +
            $"Chẩn đoán: [{rec.DiagnosisCode}] {rec.DiagnosisDesc}\n" +
            $"Kết luận: {rec.Conclusion}";

        MessageBox.Show(this, msg, $"Chi tiết bệnh án #{rec.RecordId}", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task OpenCompleteAfterLabsDialogAsync()
    {
        if (_doctorService == null || _ctx == null) return;
        var rec = GetSelectedRecord();
        if (rec == null)
        {
            _lblStatus.Text = "Vui lòng chọn một hồ sơ bệnh án để hoàn tất sau CLS.";
            return;
        }

        IReadOnlyList<AdminMedicationRow> medications = Array.Empty<AdminMedicationRow>();
        if (_catalogService != null)
        {
            await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
            {
                medications = (await _catalogService.GetMedicationsAsync()).Where(m => m.IsActive).ToList();
            }, _lblStatus);
        }

        using var dlg = new Form
        {
            Text = $"Hoàn tất bệnh án #{rec.RecordId} — {rec.PatientName}",
            Size = new Size(700, 520),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = ClassicThemeHelper.BodyFont
        };

        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(14), AutoScroll = true };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        TextBox AddField(string label, int row, string initial = "", bool multiline = false, int height = 28)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 8, 4), Font = ClassicThemeHelper.BodyBoldFont }, 0, row);
            var tb = new TextBox { Dock = DockStyle.Fill, Text = initial, Multiline = multiline, Height = height, Margin = new Padding(0, 2, 0, 6) };
            panel.Controls.Add(tb, 1, row);
            return tb;
        }

        int r = 0;
        var txtIcd = AddField("Mã ICD chính:", r++, rec.DiagnosisCode);
        var txtDiag = AddField("Chẩn đoán chính:", r++, rec.DiagnosisDesc);
        var txtSec = AddField("Chẩn đoán phụ:", r++);
        var txtConclusion = AddField("Kết luận:", r++, rec.Conclusion, true, 54);
        var txtRxNote = AddField("Lời dặn đơn thuốc:", r++);

        var chkReplace = new CheckBox { Text = "Thay thế đơn thuốc cũ (nếu có)", AutoSize = true, Checked = false };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label { Text = "", AutoSize = true }, 0, r);
        panel.Controls.Add(chkReplace, 1, r++);

        var rxItems = new List<CreatePrescriptionItemDto>();
        var lstRx = new ListBox { Dock = DockStyle.Fill, Height = 76 };
        var cboMeds = new ComboBox { Width = 210, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id" };
        cboMeds.DataSource = medications.ToList();
        var numQty = new NumericUpDown { Width = 58, Minimum = 1, Maximum = 500, Value = 10 };
        var txtDosage = new TextBox { Width = 110, PlaceholderText = "Liều dùng" };
        var numDays = new NumericUpDown { Width = 54, Minimum = 1, Maximum = 90, Value = 5 };
        var btnAddRx = ClassicPageShell.CreateClassicButton("+ Thuốc", 80, ClassicButtonVariant.Primary);
        var btnDelRx = ClassicPageShell.CreateClassicButton("Xóa", 56, ClassicButtonVariant.Default);
        btnAddRx.Click += (_, _) =>
        {
            if (cboMeds.SelectedItem is AdminMedicationRow med)
            {
                rxItems.Add(new CreatePrescriptionItemDto
                {
                    MedicationId = med.Id,
                    Quantity = (int)numQty.Value,
                    Dosage = txtDosage.Text.Trim(),
                    DurationDays = (int)numDays.Value,
                    UsageInstructions = txtDosage.Text.Trim()
                });
                lstRx.Items.Add($"{med.Name} x{(int)numQty.Value} {med.Unit} ({(int)numDays.Value} ngày)");
                txtDosage.Clear();
            }
        };
        btnDelRx.Click += (_, _) =>
        {
            int idx = lstRx.SelectedIndex;
            if (idx >= 0) { rxItems.RemoveAt(idx); lstRx.Items.RemoveAt(idx); }
        };

        var rxFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 2, 0, 4) };
        rxFlow.Controls.AddRange(new Control[] { cboMeds, numQty, txtDosage, numDays, btnAddRx, btnDelRx });
        var rxWrap = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 2, 0, 6) };
        rxWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rxWrap.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rxWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        rxWrap.Controls.Add(rxFlow, 0, 0);
        rxWrap.Controls.Add(lstRx, 0, 1);
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label { Text = "Kê đơn bổ sung:", AutoSize = true, Margin = new Padding(0, 6, 8, 4), Font = ClassicThemeHelper.BodyBoldFont }, 0, r);
        panel.Controls.Add(rxWrap, 1, r++);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 8, 12, 8) };
        var btnCancel = ClassicPageShell.CreateClassicButton("Đóng", 90, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnSave = ClassicPageShell.CreateClassicButton("Hoàn tất", 120, ClassicButtonVariant.Success, AppIcons.Act_Save);
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnSave.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        btnBar.Controls.Add(btnCancel);
        btnBar.Controls.Add(btnSave);

        dlg.Controls.Add(panel);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var req = new CompleteRecordAfterLabsRequest
        {
            MedicalRecordId = rec.RecordId,
            DoctorId = _ctx.DoctorId,
            PrimaryDiagnosisCode = txtIcd.Text.Trim(),
            PrimaryDiagnosisDesc = txtDiag.Text.Trim(),
            SecondaryDiagnosis = txtSec.Text.Trim(),
            Conclusion = txtConclusion.Text.Trim(),
            PrescriptionNote = txtRxNote.Text.Trim(),
            ReplaceExistingPrescriptions = chkReplace.Checked,
            PrescriptionItems = rxItems
        };

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            var res = await _doctorService.CompleteRecordAfterLabsAsync(req);
            if (res.IsSuccess)
            {
                _lblStatus.Text = $"Đã hoàn tất bệnh án #{rec.RecordId}.";
                await LoadDataAsync();
            }
            else
            {
                _lblStatus.Text = $"Không thể hoàn tất: {res.Error}";
            }
        }, _lblStatus);
    }
}
