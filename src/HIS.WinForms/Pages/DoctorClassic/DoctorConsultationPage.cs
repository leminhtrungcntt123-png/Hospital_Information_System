using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Trang hàng đợi khám ngoại trú, bắt đầu khám và lập bệnh án cho bác sĩ.
/// </summary>
public sealed class DoctorConsultationPage : UserControl
{
    private readonly IDoctorService? _doctorService;
    private readonly IDepartmentHeadService? _deptService;
    private readonly IHospitalCatalogService? _catalogService;
    private readonly IDepartmentService? _departmentCatalog;
    private readonly IInpatientService? _inpatientService;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private DoctorPageHelper.DoctorContext? _ctx;
    private IReadOnlyList<QueuePatientDto> _queue = Array.Empty<QueuePatientDto>();

    private DateTimePicker _dtpDate = null!;
    private ComboBox _cboShift = null!;
    private TextBox _txtSearch = null!;
    private DataGridView _dgvQueue = null!;
    private Label _lblDoctorHeader = null!;
    private Label _lblWaitingVal = null!;
    private Label _lblPriorityVal = null!;
    private Label _lblShiftVal = null!;
    private Label _lblDeptVal = null!;
    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;

    public DoctorConsultationPage(
        IDoctorService? doctorService,
        IDepartmentHeadService? deptService,
        IHospitalCatalogService? catalogService,
        int actorId,
        IDepartmentService? departmentCatalog = null,
        IInpatientService? inpatientService = null)
    {
        _doctorService = doctorService;
        _deptService = deptService;
        _catalogService = catalogService;
        _actorId = actorId;
        _departmentCatalog = departmentCatalog;
        _inpatientService = inpatientService;
        BuildLayout();
        Load += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(8);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.ContentBackground
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 0. Toolbar
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 2, 6, 2),
            Margin = new Padding(0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(toolbar, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        toolbar.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, toolbar);
        toolbar.ControlAdded += (_, e) =>
        {
            if (e.Control is Button btn) UiHelper.StyleCompactToolbarButton(btn);
            else if (e.Control is Label lbl)
            {
                lbl.BackColor = Color.Transparent;
                lbl.Anchor = AnchorStyles.Left;
                lbl.Margin = new Padding(8, 4, 6, 4);
            }
        };

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);

        var btnStart = ClassicPageShell.CreateClassicButton("Bắt đầu khám", 130, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        btnStart.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, StartSelectedConsultationAsync, _lblStatus);

        var btnRecord = ClassicPageShell.CreateClassicButton("Lập bệnh án & Kê đơn", 175, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        btnRecord.Click += async (_, _) => await OpenCreateRecordDialogAsync();

        var btnAdmitOrder = ClassicPageShell.CreateClassicButton("Chỉ định nhập viện →", 175, ClassicButtonVariant.Warning, AppIcons.Act_Approve);
        btnAdmitOrder.Click += async (_, _) => await OpenAdmissionOrderDialogAsync();

        _lblDoctorHeader = new Label
        {
            AutoSize = true,
            Font = ClassicThemeHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Text = "Bác sĩ: Đang tải..."
        };

        toolbar.Controls.Add(btnRefresh);
        toolbar.Controls.Add(btnStart);
        toolbar.Controls.Add(btnRecord);
        toolbar.Controls.Add(btnAdmitOrder);
        toolbar.Controls.Add(_lblDoctorHeader);

        var toolbarSection = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 42,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 8),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(toolbarSection, ThemeColors.TopNavGradientBottom, 2);
        toolbarSection.Controls.Add(toolbar);
        toolbar.SizeChanged += (_, _) =>
        {
            toolbarSection.Height = toolbar.Height + toolbarSection.Padding.Vertical;
            root.PerformLayout();
        };

        // 1. 4 KPI Cards
        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        cards.Controls.Add(CreateStatCard("Chờ khám", AppIcons.Kpi_Patients, ThemeColors.PrimaryBlue, out _lblWaitingVal), 0, 0);
        cards.Controls.Add(CreateStatCard("Ca ưu tiên", AppIcons.Status_Warning, ThemeColors.Warning, out _lblPriorityVal), 1, 0);
        cards.Controls.Add(CreateStatCard("Ca đang chọn", AppIcons.Side_Slots, ThemeColors.Success, out _lblShiftVal), 2, 0);
        cards.Controls.Add(CreateStatCard("Chuyên khoa", AppIcons.Kpi_Doctors, ThemeColors.ChartPurple, out _lblDeptVal), 3, 0);

        // 2. Queue Section
        var section = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(3),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicPageShell.AttachThickBorder(section, 3);

        int headerH = Math.Max(34, TextRenderer.MeasureText("Ág", ClassicThemeHelper.GroupHeaderFont).Height + 14);
        var headerHost = new Panel { Dock = DockStyle.Top, Height = headerH, BackColor = ThemeColors.TopNavBackground };
        UiHelper.AttachGradientBackground(headerHost, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.HeaderBorder);
        headerHost.Controls.Add(new Label
        {
            Text = "Hàng đợi khám ngoại trú theo ca",
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 10, 0),
            UseMnemonic = false
        });

        _dtpDate = new DateTimePicker { Width = 125, Format = DateTimePickerFormat.Short, Value = DateTime.Today, Font = UiHelper.BodyFont, Margin = new Padding(0, 2, 8, 2) };
        UiHelper.StyleInputControl(_dtpDate);
        _dtpDate.ValueChanged += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadQueueOnlyAsync, _lblStatus);

        _cboShift = new ComboBox { Width = 115, DropDownStyle = ComboBoxStyle.DropDownList, Font = UiHelper.BodyFont, Margin = new Padding(0, 2, 8, 2) };
        UiHelper.StyleInputControl(_cboShift);
        _cboShift.Items.AddRange(new object[] { "Ca sáng", "Ca chiều" });
        _cboShift.SelectedIndex = DateTime.Now.Hour < 12 ? 0 : 1;
        _cboShift.SelectedIndexChanged += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadQueueOnlyAsync, _lblStatus);

        _txtSearch = new TextBox { Width = 200, Margin = new Padding(0, 2, 8, 2), Font = UiHelper.BodyFont, PlaceholderText = "Tìm mã hẹn, tên BN, số TT..." };
        _txtSearch.TextChanged += (_, _) => BindQueue();
        UiHelper.StyleInputControl(_txtSearch);

        var filterBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 6, 10, 6),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        filterBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Divider, 1);
            int y = filterBar.ClientSize.Height - 1;
            if (y >= 0) e.Graphics.DrawLine(pen, 0, y, filterBar.ClientSize.Width, y);
        };
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Ngày khám:"));
        filterBar.Controls.Add(_dtpDate);
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Ca khám:"));
        filterBar.Controls.Add(_cboShift);
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm kiếm:"));
        filterBar.Controls.Add(_txtSearch);
        UiHelper.AttachInputBorders(filterBar);

        _dgvQueue = ClassicPageShell.CreateClassicGrid();
        ConfigureQueueColumns();
        _dgvQueue.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0) await OpenCreateRecordDialogAsync();
        };

        var gridBody = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 10), BackColor = ThemeColors.PanelBackground };
        gridBody.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_dgvQueue));

        section.Controls.Add(gridBody);
        section.Controls.Add(filterBar);
        section.Controls.Add(headerHost);
        gridBody.BringToFront();

        // 3. Footer
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            Padding = new Padding(0, 6, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        _lblRecordCount = new Label
        {
            Text = "Tổng số: 0 bệnh nhân",
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 4, 12, 4)
        };
        _lblStatus = new Label
        {
            Text = "",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            ForeColor = SystemColors.GrayText,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(8, 4, 8, 0)
        };
        footer.Controls.Add(_lblRecordCount, 0, 0);
        footer.Controls.Add(_lblStatus, 1, 0);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(cards, 0, 1);
        root.Controls.Add(section, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private static Panel CreateStatCard(string title, Image? icon, Color accent, out Label valueLabel)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MinimumSize = new Size(0, 104),
            Margin = new Padding(6),
            Padding = new Padding(12, 8, 12, 10),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.TopNavBackground, 3);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var pic = new PictureBox
        {
            Image = icon != null ? UiHelper.ResizeIcon(icon, 42) : null,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 8, 2)
        };
        var lblTitle = new Label
        {
            Text = title,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 2, 0, 4),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
            ForeColor = ThemeColors.MutedText,
            UseMnemonic = false
        };
        valueLabel = new Label
        {
            Text = "0",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = accent,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        layout.Controls.Add(pic, 0, 0);
        layout.SetRowSpan(pic, 2);
        layout.Controls.Add(lblTitle, 1, 0);
        layout.Controls.Add(valueLabel, 1, 1);
        card.Controls.Add(layout);
        return card;
    }

    private void ConfigureQueueColumns()
    {
        _dgvQueue.Columns.Clear();
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "AppointmentId", HeaderText = "ID", Visible = false });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "QueueNumber", HeaderText = "Số TT", Width = 90 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "AppointmentCode", HeaderText = "Mã lịch hẹn", Width = 140 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "PatientName", HeaderText = "Bệnh nhân", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "Priority", HeaderText = "Ưu tiên", Width = 100 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "CheckedInAt", HeaderText = "Giờ check-in", Width = 150 });
    }

    private ExamShift SelectedShift => _cboShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;

    private async Task LoadDataAsync()
    {
        if (_doctorService == null)
        {
            _lblStatus.Text = "Dịch vụ IDoctorService chưa được đăng ký.";
            return;
        }

        _lblStatus.Text = "Đang tải thông tin bác sĩ và hàng đợi...";
        _ctx = await DoctorPageHelper.ResolveDoctorContextAsync(_doctorService, _deptService, _actorId, _departmentCatalog);
        if (_ctx == null)
        {
            _lblDoctorHeader.Text = "Không tìm thấy hồ sơ bác sĩ tương ứng tài khoản hiện tại.";
            _lblStatus.Text = "Tài khoản chưa liên kết bản ghi Doctors.";
            return;
        }

        _lblDoctorHeader.Text = $"BS. {_ctx.FullName}  •  {_ctx.Specialty}  •  {_ctx.DepartmentName}";
        _lblDeptVal.Text = string.IsNullOrWhiteSpace(_ctx.DepartmentName) ? "-" : _ctx.DepartmentName;
        await LoadQueueOnlyAsync();
    }

    private async Task LoadQueueOnlyAsync()
    {
        if (_doctorService == null || _ctx == null) return;

        var date = DateOnly.FromDateTime(_dtpDate.Value);
        var shift = SelectedShift;
        _lblShiftVal.Text = shift == ExamShift.Morning ? "Sáng" : "Chiều";
        _queue = await _doctorService.GetQueuePatientsAsync(_ctx.DoctorId, date, shift);
        BindQueue();
        _lblStatus.Text = $"Đã tải {_queue.Count} lượt chờ khám ngày {date:dd/MM/yyyy} ({_lblShiftVal.Text}).";
    }

    private void BindQueue()
    {
        string kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _queue
            : _queue.Where(q =>
                q.AppointmentCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                q.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (q.QueueNumber?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        _lblWaitingVal.Text = _queue.Count.ToString();
        _lblPriorityVal.Text = _queue.Count(q => q.PriorityLevel > 0).ToString();

        ConfigureQueueColumns();
        _dgvQueue.Rows.Clear();

        foreach (var item in filtered)
        {
            _dgvQueue.Rows.Add(
                item.AppointmentId,
                item.QueueNumber ?? "-",
                item.AppointmentCode,
                item.PatientName,
                item.PriorityLevel > 0 ? $"Ưu tiên ({item.PriorityLevel})" : "Thường",
                item.CheckedInAt?.ToString("HH:mm dd/MM/yyyy") ?? "-");
        }

        _lblRecordCount.Text = $"Tổng số: {filtered.Count} bệnh nhân";
    }

    private QueuePatientDto? GetSelectedQueuePatient()
    {
        if (!DoctorPageHelper.TryGetSelectedRowId(_dgvQueue, "AppointmentId", out int apptId))
            return null;
        return _queue.FirstOrDefault(q => q.AppointmentId == apptId);
    }

    private async Task StartSelectedConsultationAsync()
    {
        if (_doctorService == null) return;
        var selected = GetSelectedQueuePatient();
        if (selected == null)
        {
            _lblStatus.Text = "Vui lòng chọn một bệnh nhân trong hàng đợi.";
            return;
        }

        var res = await _doctorService.StartConsultationAsync(_actorId, selected.AppointmentId);
        if (res.IsSuccess)
        {
            _lblStatus.Text = $"Đã bắt đầu khám cho {selected.PatientName} ({selected.AppointmentCode}).";
            await LoadQueueOnlyAsync();
        }
        else
        {
            _lblStatus.Text = $"Không thể bắt đầu khám: {res.Error}";
        }
    }

    private async Task OpenCreateRecordDialogAsync()
    {
        if (_doctorService == null || _ctx == null) return;
        var selected = GetSelectedQueuePatient();
        if (selected == null)
        {
            _lblStatus.Text = "Vui lòng chọn một bệnh nhân trong hàng đợi.";
            return;
        }

        IReadOnlyList<AdminServiceRow> services = Array.Empty<AdminServiceRow>();
        IReadOnlyList<AdminMedicationRow> medications = Array.Empty<AdminMedicationRow>();
        if (_catalogService != null)
        {
            await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
            {
                services = (await _catalogService.GetServicesAsync()).Where(s => s.IsActive).ToList();
                medications = (await _catalogService.GetMedicationsAsync()).Where(m => m.IsActive).ToList();
            }, _lblStatus);
        }

        using var dlg = new Form
        {
            Text = $"Lập bệnh án — {selected.PatientName} ({selected.AppointmentCode})",
            Size = new Size(820, 720),
            MinimumSize = new Size(760, 640),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = ClassicThemeHelper.BodyFont
        };

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(14),
            AutoScroll = true
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        TextBox AddField(string label, int row, bool multiline = false, int height = 28)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 8, 4), Font = ClassicThemeHelper.BodyBoldFont }, 0, row);
            var tb = new TextBox { Dock = DockStyle.Fill, Multiline = multiline, Height = height, Margin = new Padding(0, 2, 0, 6) };
            if (multiline) tb.ScrollBars = ScrollBars.Vertical;
            panel.Controls.Add(tb, 1, row);
            return tb;
        }

        int r = 0;
        var txtSymptoms = AddField("Triệu chứng:", r++, true, 48);
        var txtClinical = AddField("Khám lâm sàng:", r++, true, 48);
        var txtIcd = AddField("Mã ICD chính:", r++);
        var txtDiagDesc = AddField("Chẩn đoán chính:", r++);
        var txtSecondary = AddField("Chẩn đoán phụ:", r++);
        var txtConclusion = AddField("Kết luận / Xử trí:", r++, true, 48);
        var txtAllergies = AddField("Tiền sử dị ứng:", r++);
        var txtRxNote = AddField("Lời dặn đơn thuốc:", r++);

        // Lab Orders picker
        var labOrders = new List<CreateLabOrderItemDto>();
        var lstLabs = new ListBox { Dock = DockStyle.Fill, Height = 64 };
        var cboServices = new ComboBox { Width = 280, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id" };
        cboServices.DataSource = services.ToList();
        var txtLabNote = new TextBox { Width = 140, PlaceholderText = "Ghi chú CLS" };
        var btnAddLab = ClassicPageShell.CreateClassicButton("+ CLS", 72, ClassicButtonVariant.Primary);
        var btnDelLab = ClassicPageShell.CreateClassicButton("Xóa", 56, ClassicButtonVariant.Default);
        btnAddLab.Click += (_, _) =>
        {
            if (cboServices.SelectedItem is AdminServiceRow svc)
            {
                labOrders.Add(new CreateLabOrderItemDto { ServiceId = svc.Id, Note = txtLabNote.Text.Trim() });
                lstLabs.Items.Add($"{svc.Name} {(string.IsNullOrWhiteSpace(txtLabNote.Text) ? "" : $"({txtLabNote.Text.Trim()})")}");
                txtLabNote.Clear();
            }
        };
        btnDelLab.Click += (_, _) =>
        {
            int idx = lstLabs.SelectedIndex;
            if (idx >= 0) { labOrders.RemoveAt(idx); lstLabs.Items.RemoveAt(idx); }
        };

        var labFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 2, 0, 4) };
        labFlow.Controls.AddRange(new Control[] { cboServices, txtLabNote, btnAddLab, btnDelLab });
        var labWrap = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 2, 0, 6) };
        labWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        labWrap.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        labWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        labWrap.Controls.Add(labFlow, 0, 0);
        labWrap.Controls.Add(lstLabs, 0, 1);
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label { Text = "Chỉ định CLS:", AutoSize = true, Margin = new Padding(0, 6, 8, 4), Font = ClassicThemeHelper.BodyBoldFont }, 0, r);
        panel.Controls.Add(labWrap, 1, r++);

        // Prescription picker
        var rxItems = new List<CreatePrescriptionItemDto>();
        var lstRx = new ListBox { Dock = DockStyle.Fill, Height = 70 };
        var cboMeds = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id" };
        cboMeds.DataSource = medications.ToList();
        var numQty = new NumericUpDown { Width = 60, Minimum = 1, Maximum = 500, Value = 10 };
        var txtDosage = new TextBox { Width = 110, PlaceholderText = "Liều dùng (1v x 2)" };
        var numDays = new NumericUpDown { Width = 55, Minimum = 1, Maximum = 90, Value = 5 };
        var btnAddRx = ClassicPageShell.CreateClassicButton("+ Thuốc", 82, ClassicButtonVariant.Primary);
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
                lstRx.Items.Add($"{med.Name} x{(int)numQty.Value} {med.Unit} ({(int)numDays.Value} ngày) {txtDosage.Text.Trim()}");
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
        rxWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        rxWrap.Controls.Add(rxFlow, 0, 0);
        rxWrap.Controls.Add(lstRx, 0, 1);
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label { Text = "Kê đơn thuốc:", AutoSize = true, Margin = new Padding(0, 6, 8, 4), Font = ClassicThemeHelper.BodyBoldFont }, 0, r);
        panel.Controls.Add(rxWrap, 1, r++);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 8, 12, 8) };
        var btnCancel = ClassicPageShell.CreateClassicButton("Đóng", 90, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnSave = ClassicPageShell.CreateClassicButton("Lưu bệnh án", 130, ClassicButtonVariant.Success, AppIcons.Act_Save);
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnSave.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        btnBar.Controls.Add(btnCancel);
        btnBar.Controls.Add(btnSave);

        dlg.Controls.Add(panel);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var req = new CreateMedicalRecordRequest
        {
            AppointmentId = selected.AppointmentId,
            DoctorId = _ctx.DoctorId,
            Symptoms = txtSymptoms.Text.Trim(),
            ClinicalExamination = txtClinical.Text.Trim(),
            PrimaryDiagnosisCode = txtIcd.Text.Trim(),
            PrimaryDiagnosisDesc = txtDiagDesc.Text.Trim(),
            SecondaryDiagnosis = txtSecondary.Text.Trim(),
            Conclusion = txtConclusion.Text.Trim(),
            Allergies = txtAllergies.Text.Trim(),
            PrescriptionNote = txtRxNote.Text.Trim(),
            LabOrders = labOrders,
            PrescriptionItems = rxItems
        };

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            int recordId = await _doctorService.CreateMedicalRecordAsync(req);
            _lblStatus.Text = $"Đã lập bệnh án #{recordId} cho {selected.PatientName}.";
            await LoadQueueOnlyAsync();
        }, _lblStatus);
    }

    private async Task OpenAdmissionOrderDialogAsync()
    {
        if (_inpatientService is null || _departmentCatalog is null)
        {
            MessageBox.Show("Chưa cấu hình dịch vụ nội trú để tạo chỉ định nhập viện.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var selected = GetSelectedQueuePatient();
        if (selected is null)
        {
            MessageBox.Show("Vui lòng chọn một bệnh nhân trong hàng đợi để chỉ định nhập viện.", "Chưa chọn bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        IReadOnlyList<DepartmentListItemDto> departments = Array.Empty<DepartmentListItemDto>();
        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            departments = await _departmentCatalog.GetDepartmentsAsync();
        }, _lblStatus);

        if (departments.Count == 0)
        {
            MessageBox.Show("Không tải được danh sách khoa nội trú.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Chỉ định nhập viện — {selected.PatientName} ({selected.AppointmentCode})",
            Width = 520,
            Height = 360,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Color.White,
            Font = ClassicThemeHelper.BodyFont
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var lblPatient = new Label
        {
            Text = $"Bệnh nhân: {selected.PatientName}  |  Lượt khám: {selected.AppointmentCode}",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            AutoSize = true
        };
        layout.Controls.Add(lblPatient, 0, 0);
        layout.SetColumnSpan(lblPatient, 2);

        var cboTargetDept = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (var d in departments)
        {
            cboTargetDept.Items.Add(new DeptOption(d.Id, d.Name));
        }
        if (cboTargetDept.Items.Count > 0) cboTargetDept.SelectedIndex = 0;

        var txtDiagnosis = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Nhập chẩn đoán sơ bộ bắt buộc..." };
        var txtNote = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            Height = 84,
            ScrollBars = ScrollBars.Vertical,
            PlaceholderText = "Ghi chú bàn giao cho Điều dưỡng khoa nội trú (VD: Cần theo dõi SpO2, ưu tiên giường tầng 2)..."
        };

        layout.Controls.Add(new Label { Text = "Khoa nội trú nhận:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = ClassicThemeHelper.BodyBoldFont }, 0, 1);
        layout.Controls.Add(cboTargetDept, 1, 1);
        layout.Controls.Add(new Label { Text = "Chẩn đoán sơ bộ:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = ClassicThemeHelper.BodyBoldFont }, 0, 2);
        layout.Controls.Add(txtDiagnosis, 1, 2);
        layout.Controls.Add(new Label { Text = "Lời dặn / Ghi chú:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Font = ClassicThemeHelper.BodyBoldFont, Padding = new Padding(0, 6, 0, 0) }, 0, 3);
        layout.Controls.Add(txtNote, 1, 3);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 8, 12, 8) };
        var btnCancel = ClassicPageShell.CreateClassicButton("Hủy", 85, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnConfirm = ClassicPageShell.CreateClassicButton("Xác nhận chỉ định nhập viện", 215, ClassicButtonVariant.Warning, AppIcons.Act_Approve);
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnConfirm.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtDiagnosis.Text))
            {
                MessageBox.Show("Vui lòng nhập chẩn đoán sơ bộ trước khi chỉ định nhập viện.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            dlg.DialogResult = DialogResult.OK;
        };
        btnBar.Controls.Add(btnCancel);
        btnBar.Controls.Add(btnConfirm);

        dlg.Controls.Add(layout);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var chosenDept = cboTargetDept.SelectedItem as DeptOption;
        if (chosenDept is null) return;

        var orderReq = new CreateOutpatientAdmissionOrderRequest(
            selected.AppointmentId,
            chosenDept.Id,
            txtDiagnosis.Text.Trim(),
            txtNote.Text.Trim());

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            var res = await _inpatientService.CreateOutpatientAdmissionOrderAsync(_actorId, orderReq);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể tạo chỉ định nhập viện.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _lblStatus.Text = $"Đã gửi chỉ định nhập viện vào {chosenDept.Name} cho {selected.PatientName}.";
            MessageBox.Show(
                $"Đã lập chỉ định nhập viện vào khoa {chosenDept.Name} cho bệnh nhân {selected.PatientName}.\n\nBệnh nhân đã xuất hiện trong danh sách 'Chờ chuyển từ Ngoại trú' của Điều dưỡng.",
                "Chỉ định nhập viện thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }, _lblStatus);
    }

    private sealed record DeptOption(int Id, string Name)
    {
        public override string ToString() => Name;
    }
}
