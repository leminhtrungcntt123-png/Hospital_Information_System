using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Dialogs;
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

        var btnSurgery = ClassicPageShell.CreateClassicButton("Phẫu thuật & Hồi phục", 175, ClassicButtonVariant.Primary, AppIcons.Act_Edit);
        btnSurgery.Click += async (_, _) => await OpenSurgeryRecoveryDialogAsync();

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
            new Control[] { btnRefresh, btnView, btnComplete, btnSurgery },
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
            string typeTag = (r.IsEmergency, r.SurgeryCount > 0) switch
            {
                (true, true) => $"Cấp cứu • {r.SurgeryCount} PT",
                (true, false) => "Cấp cứu",
                (false, true) => $"Phẫu thuật ({r.SurgeryCount})",
                _ => "Thường"
            };
            _dgv.Rows.Add(
                r.RecordId,
                r.AppointmentCode,
                r.PatientName,
                $"{r.Age} / {r.Gender}",
                r.DoctorName,
                r.CreatedAt.ToString("dd/MM/yyyy HH:mm"),
                typeTag,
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
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "RecordType", HeaderText = "Phân loại", Width = 120 });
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

        DoctorPageHelper.ShowDetailDialog(
            this,
            $"Chi tiết bệnh án #{rec.RecordId} — {rec.PatientName}",
            $"Mã bệnh án: #{rec.RecordId}   •   Mã hẹn: {rec.AppointmentCode}   •   Ngày lập: {rec.CreatedAt:dd/MM/yyyy HH:mm}",
            AppIcons.Side_Appointments,
            new DoctorPageHelper.DetailSectionSpec(
                "Thông tin hành chính",
                AppIcons.Kpi_Patients,
                new DoctorPageHelper.DetailFieldSpec("Mã bệnh án:", $"#{rec.RecordId}"),
                new DoctorPageHelper.DetailFieldSpec("Mã lịch hẹn:", rec.AppointmentCode),
                new DoctorPageHelper.DetailFieldSpec("Bệnh nhân:", rec.PatientName),
                new DoctorPageHelper.DetailFieldSpec("Tuổi:", $"{rec.Age} tuổi"),
                new DoctorPageHelper.DetailFieldSpec("Giới tính:", rec.Gender),
                new DoctorPageHelper.DetailFieldSpec("Bác sĩ khám:", rec.DoctorName),
                new DoctorPageHelper.DetailFieldSpec("Ngày lập:", $"{rec.CreatedAt:dd/MM/yyyy HH:mm}")),
            new DoctorPageHelper.DetailSectionSpec(
                "Thông tin khám lâm sàng & Chẩn đoán",
                AppIcons.Act_Edit,
                new DoctorPageHelper.DetailFieldSpec("Triệu chứng:", rec.Symptoms, true, 76),
                new DoctorPageHelper.DetailFieldSpec("Khám lâm sàng:", rec.ClinicalExamination, true, 76),
                new DoctorPageHelper.DetailFieldSpec("Mã ICD chính:", rec.DiagnosisCode),
                new DoctorPageHelper.DetailFieldSpec("Chẩn đoán chính:", rec.DiagnosisDesc, true, 64),
                new DoctorPageHelper.DetailFieldSpec("Kết luận / Xử trí:", rec.Conclusion, true, 84)),
            new DoctorPageHelper.DetailSectionSpec(
                "Thông tin Cấp cứu & Phẫu thuật",
                AppIcons.Side_Appointments,
                new DoctorPageHelper.DetailFieldSpec("Hồ sơ Cấp cứu:", rec.IsEmergency ? $"Có ({rec.EmergencyTriageLevel ?? "Chưa phân loại"})" : "Không"),
                new DoctorPageHelper.DetailFieldSpec("Xử trí cấp cứu:", rec.EmergencyIntervention ?? "—", true, 56),
                new DoctorPageHelper.DetailFieldSpec("Hướng xử trí CC:", rec.EmergencyOutcome ?? "—"),
                new DoctorPageHelper.DetailFieldSpec("Số ca phẫu thuật:", rec.SurgeryCount > 0 ? $"{rec.SurgeryCount} ca" : "Chưa có")));
    }

    private async Task OpenSurgeryRecoveryDialogAsync()
    {
        if (_doctorService == null || _ctx == null) return;
        var rec = GetSelectedRecord();
        if (rec == null)
        {
            _lblStatus.Text = "Vui lòng chọn một hồ sơ bệnh án để quản lý phẫu thuật & hồi phục.";
            return;
        }

        using var dlg = new SurgeryRecoveryDialog(_doctorService, _actorId, _ctx.DoctorId, rec);
        dlg.ShowDialog(this);
        if (dlg.HasChanges)
        {
            await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
        }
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

        var wa = Screen.FromControl(this).WorkingArea;
        using var dlg = new Form
        {
            Text = $"Hoàn tất bệnh án #{rec.RecordId} — {rec.PatientName}",
            Size = new Size(Math.Min(1320, Math.Max(1120, wa.Width - 60)), Math.Min(780, Math.Max(660, wa.Height - 60))),
            MinimumSize = new Size(1060, 620),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MaximizeBox = true,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Regular)
        };
        UiHelper.ApplyDarkBlueTitleBar(dlg);

        var topAccent = new Panel
        {
            Dock = DockStyle.Top,
            Height = 5,
            BackColor = ThemeColors.TopNavBackground
        };

        var summaryHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = 62,
            Padding = new Padding(20, 12, 20, 4),
            BackColor = ThemeColors.ContentBackground
        };
        var summaryBar = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 4, 14, 4),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(summaryBar, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);
        ClassicThemeHelper.AttachPanelBorder(summaryBar, ThemeColors.PrimaryBlue, 2);
        var summaryLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30F));
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        summaryLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        summaryLayout.Controls.Add(new PictureBox
        {
            Image = UiHelper.ResizeIcon(AppIcons.Side_Appointments, 20),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        summaryLayout.Controls.Add(new Label
        {
            Text = $"Bệnh nhân: {rec.PatientName} ({rec.Age} tuổi, {rec.Gender})   •   Mã bệnh án: #{rec.RecordId}   •   Mã hẹn: {rec.AppointmentCode}   •   Bác sĩ: {rec.DoctorName}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            UseMnemonic = false
        }, 1, 0);
        summaryBar.Controls.Add(summaryLayout);
        summaryHost.Controls.Add(summaryBar);

        static Panel CreateCard(string title, Image? icon, out Panel bodyHost, Control[]? headerActions = null)
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(2),
                Margin = new Padding(8),
                BackColor = ThemeColors.PanelBackground
            };
            ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);

            var hdr = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(12, 0, 10, 0), BackColor = ThemeColors.GridHeaderBackground };
            UiHelper.AttachGradientBackground(hdr, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom, ThemeColors.PrimaryBlue);

            var titleWrap = new TableLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Padding = new Padding(0),
                Margin = new Padding(0)
            };
            titleWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28F));
            titleWrap.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            titleWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            titleWrap.Controls.Add(new PictureBox
            {
                Image = icon != null ? UiHelper.ResizeIcon(icon, 20) : null,
                SizeMode = PictureBoxSizeMode.CenterImage,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            }, 0, 0);
            titleWrap.Controls.Add(new Label
            {
                Text = title,
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                ForeColor = ThemeColors.DarkBlue,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(0, 10, 0, 0),
                UseMnemonic = false
            }, 1, 0);
            hdr.Controls.Add(titleWrap);

            if (headerActions != null && headerActions.Length > 0)
            {
                var actions = new FlowLayoutPanel
                {
                    Dock = DockStyle.Right,
                    AutoSize = true,
                    WrapContents = false,
                    FlowDirection = FlowDirection.LeftToRight,
                    BackColor = Color.Transparent,
                    Margin = new Padding(0),
                    Padding = new Padding(0)
                };
                actions.Controls.AddRange(headerActions);
                hdr.Controls.Add(actions);
            }

            bodyHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16), BackColor = ThemeColors.PanelBackground };
            card.Controls.Add(bodyHost);
            card.Controls.Add(hdr);
            bodyHost.BringToFront();
            return card;
        }

        static Button CreateHeaderAction(string text, Image? icon, Color foreColor, Color borderColor)
        {
            var btn = new Button
            {
                Text = text,
                Image = icon != null ? UiHelper.ResizeIcon(icon, 15) : null,
                ImageAlign = ContentAlignment.MiddleLeft,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSize = true,
                Height = 28,
                Padding = new Padding(8, 0, 8, 0),
                Margin = new Padding(6, 7, 0, 7),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = foreColor,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = borderColor;
            btn.FlatAppearance.MouseOverBackColor = ThemeColors.SoftBlueSurface;
            return btn;
        }

        var mainSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(12, 8, 12, 12),
            BackColor = ThemeColors.ContentBackground
        };
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        mainSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // Left Card: Chẩn đoán & Kết luận sau CLS
        var leftCard = CreateCard("Chẩn đoán & Kết luận sau CLS", AppIcons.Act_Edit, out var leftBody);
        var leftPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            AutoScroll = true
        };
        leftPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 225F));
        leftPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        TextBox AddField(string label, int row, string initial = "", bool multiline = false, int height = 32)
        {
            leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            leftPanel.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Margin = new Padding(0, 10, 14, 8),
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = ThemeColors.DarkBlue,
                UseMnemonic = false
            }, 0, row);
            var tb = new TextBox { Text = initial, Multiline = multiline, Height = height };
            if (multiline) tb.ScrollBars = ScrollBars.Vertical;
            UiHelper.StyleInputControl(tb);
            tb.Dock = DockStyle.Fill;
            tb.Font = new Font("Segoe UI", 10.5F);
            tb.Margin = new Padding(4, 7, 4, 14);
            leftPanel.Controls.Add(tb, 1, row);
            return tb;
        }

        int r = 0;
        var txtIcd = AddField("Mã ICD chính:", r++, rec.DiagnosisCode);
        var txtDiag = AddField("Chẩn đoán chính:", r++, rec.DiagnosisDesc, true, 64);
        var txtSec = AddField("Chẩn đoán phụ:", r++);
        var txtConclusion = AddField("Kết luận / Xử trí:", r++, rec.Conclusion, true, 84);
        var txtRxNote = AddField("Lời dặn đơn thuốc:", r++);
        leftPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        UiHelper.AttachInputBorders(leftPanel);
        leftBody.Controls.Add(leftPanel);

        // Right Card: Kê đơn thuốc bổ sung
        var rxItems = new List<CreatePrescriptionItemDto>();
        var lstRx = new ListBox { Font = new Font("Segoe UI", 10.5F), BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };
        var cboMeds = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id" };
        cboMeds.DataSource = medications.ToList();
        UiHelper.StyleInputControl(cboMeds);
        cboMeds.Dock = DockStyle.Fill;
        cboMeds.Font = new Font("Segoe UI", 10.5F);
        cboMeds.Margin = new Padding(4, 5, 10, 10);

        var numQty = new NumericUpDown { Width = 72, Minimum = 1, Maximum = 500, Value = 10, Font = new Font("Segoe UI", 10.5F), Margin = new Padding(4, 6, 10, 10) };
        var txtDosage = new TextBox { PlaceholderText = "Liều dùng & cách dùng (vd: Sáng 1v, Chiều 1v sau ăn)" };
        UiHelper.StyleInputControl(txtDosage);
        txtDosage.Dock = DockStyle.Fill;
        txtDosage.Font = new Font("Segoe UI", 10.5F);
        txtDosage.Margin = new Padding(4, 5, 4, 12);

        var numDays = new NumericUpDown { Width = 68, Minimum = 1, Maximum = 90, Value = 5, Font = new Font("Segoe UI", 10.5F), Margin = new Padding(4, 6, 4, 10) };
        var btnAddRx = CreateHeaderAction("Thêm thuốc", AppIcons.Act_Add, ThemeColors.DarkBlue, ThemeColors.PrimaryBlue);
        var btnDelRx = CreateHeaderAction("Xóa", AppIcons.Act_Delete, ThemeColors.Danger, ThemeColors.Danger);
        btnAddRx.Enabled = medications.Count > 0;
        btnDelRx.Enabled = false;
        lstRx.SelectedIndexChanged += (_, _) => btnDelRx.Enabled = lstRx.SelectedIndex >= 0;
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
                lstRx.Items.Add($"{med.Name}  •  SL: {(int)numQty.Value} {med.Unit}  •  {(int)numDays.Value} ngày  •  {txtDosage.Text.Trim()}");
                txtDosage.Clear();
                btnDelRx.Enabled = lstRx.SelectedIndex >= 0;
            }
        };
        btnDelRx.Click += (_, _) =>
        {
            int idx = lstRx.SelectedIndex;
            if (idx >= 0) { rxItems.RemoveAt(idx); lstRx.Items.RemoveAt(idx); }
            btnDelRx.Enabled = lstRx.SelectedIndex >= 0;
        };

        var rightCard = CreateCard("Kê đơn thuốc bổ sung", AppIcons.Side_Services, out var rightBody, new Control[] { btnAddRx, btnDelRx });
        var rxLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        rxLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var chkReplace = new CheckBox
        {
            Text = "Thay thế đơn thuốc cũ (nếu có)",
            AutoSize = true,
            Checked = false,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(4, 2, 4, 10),
            UseMnemonic = false
        };

        var rxRow1 = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, RowCount = 1, Padding = new Padding(0), Margin = new Padding(0) };
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.Controls.Add(cboMeds, 0, 0);
        rxRow1.Controls.Add(new Label { Text = "SL:", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 10F, FontStyle.Bold), Margin = new Padding(4, 9, 4, 0), UseMnemonic = false }, 1, 0);
        rxRow1.Controls.Add(numQty, 2, 0);
        rxRow1.Controls.Add(new Label { Text = "Ngày:", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 10F, FontStyle.Bold), Margin = new Padding(4, 9, 4, 0), UseMnemonic = false }, 3, 0);
        rxRow1.Controls.Add(numDays, 4, 0);
        UiHelper.AttachInputBorders(rxRow1);

        var lstRxWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(2), Margin = new Padding(4, 6, 4, 2), BackColor = Color.White };
        ClassicThemeHelper.AttachPanelBorder(lstRxWrap, ThemeColors.PrimaryBlue, 1);
        lstRxWrap.Controls.Add(lstRx);

        rxLayout.Controls.Add(chkReplace, 0, 0);
        rxLayout.Controls.Add(rxRow1, 0, 1);
        rxLayout.Controls.Add(txtDosage, 0, 2);
        rxLayout.Controls.Add(lstRxWrap, 0, 3);
        UiHelper.AttachInputBorders(rxLayout);
        rightBody.Controls.Add(rxLayout);

        mainSplit.Controls.Add(leftCard, 0, 0);
        mainSplit.Controls.Add(rightCard, 1, 0);

        var btnBar = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(20, 11, 20, 11),
            BackColor = ThemeColors.PanelBackground
        };
        btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        btnBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Border, 1);
            e.Graphics.DrawLine(pen, 0, 0, btnBar.Width, 0);
        };
        btnBar.Controls.Add(new Label
        {
            Text = "Lưu ý: Có thể cập nhật chẩn đoán, kết luận và kê thêm đơn thuốc sau khi có kết quả CLS.",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Italic),
            ForeColor = ThemeColors.DarkBlue,
            UseMnemonic = false
        }, 0, 0);
        var btnFlow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0) };
        var btnCancel = ClassicPageShell.CreateClassicButton("Đóng", 110, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnSave = ClassicPageShell.CreateClassicButton("Hoàn tất", 145, ClassicButtonVariant.Success, AppIcons.Act_Save);
        btnCancel.Margin = new Padding(8, 0, 0, 0);
        btnSave.Margin = new Padding(0);
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnSave.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        btnFlow.Controls.Add(btnCancel);
        btnFlow.Controls.Add(btnSave);
        btnBar.Controls.Add(btnFlow, 1, 0);

        dlg.Controls.Add(mainSplit);
        dlg.Controls.Add(summaryHost);
        dlg.Controls.Add(topAccent);
        dlg.Controls.Add(btnBar);
        mainSplit.BringToFront();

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
