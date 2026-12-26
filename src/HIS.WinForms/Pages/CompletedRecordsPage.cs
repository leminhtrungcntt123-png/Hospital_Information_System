using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;
using HIS.WinForms.Pages.AdminClassic;
using HIS.WinForms.Pages.DoctorClassic;

namespace HIS.WinForms.Pages;

public sealed class CompletedRecordsPage : UserControl
{
    private readonly IDoctorService _doctorService;
    private readonly IDepartmentHeadService _headService;
    private readonly UserSession _session;

    private IReadOnlyList<DoctorListItemDto> _doctors = [];
    private IReadOnlyList<DoctorCompletedRecordDto> _allRecords = [];
    private int _selectedDoctorId;
    private int? _departmentId;
    private bool _isInitializing;

    private readonly ComboBox _cboDoctor;
    private readonly TextBox _txtSearch;
    private readonly DataGridView _gridRecords;
    private readonly Label _lblCount;
    private readonly Label _lblStatus;

    public CompletedRecordsPage(
        IDoctorService doctorService,
        IDepartmentHeadService headService,
        UserSession session)
    {
        _doctorService = doctorService;
        _headService = headService;
        _session = session;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await _dbGate.RunAsync(LoadRecordsAsync);

        var btnViewDetail = ClassicPageShell.CreateClassicButton("Xem chi tiết & KQ CLS", 175, ClassicButtonVariant.Primary, AppIcons.Act_View);
        btnViewDetail.Click += async (_, _) =>
        {
            if (_gridRecords?.CurrentRow?.Tag is DoctorCompletedRecordDto r)
            {
                await _dbGate.RunAsync(() => OpenRecordDetailAsync(r.RecordId));
            }
        };

        _cboDoctor = new ComboBox
        {
            Width = 240,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = UiHelper.BodyFont,
            Enabled = _session.IsAdmin || _session.IsDepartmentHead
        };
        _cboDoctor.SelectedIndexChanged += async (_, _) =>
        {
            if (_isInitializing) return;
            if (_cboDoctor.SelectedItem is DoctorListItemDto d)
            {
                _selectedDoctorId = d.Id;
                await _dbGate.RunAsync(LoadRecordsAsync);
            }
        };

        _txtSearch = new TextBox
        {
            Width = 280,
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm mã phiếu, bệnh nhân, ICD-10, chẩn đoán..."
        };
        _txtSearch.TextChanged += (_, _) => BindFilteredRows();

        var shell = new ClassicPageShell(
            "Hồ sơ bệnh án đã hoàn tất",
            "Tra cứu danh sách bệnh án đã hoàn tất theo bác sĩ trong phạm vi quyền phụ trách.")
        {
            Dock = DockStyle.Fill
        };
        shell.SetSectionTitles("Thao tác", "Bộ lọc hồ sơ", "Danh sách hồ sơ bệnh án đã hoàn tất");
        shell.ToolbarPanel.Controls.AddRange(new Control[] { btnRefresh, btnViewDetail });
        shell.FilterPanel.Controls.AddRange(new Control[]
        {
            ClassicPageShell.CreateFilterLabel("Bác sĩ:"),
            _cboDoctor,
            ClassicPageShell.CreateFilterLabel("Tìm kiếm:"),
            _txtSearch
        });

        _gridRecords = shell.Grid;
        _lblCount = shell.RecordCountLabel;
        _lblStatus = shell.ConnectionStatusLabel;
        _lblStatus.Text = "Đang tải...";

        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 85 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Triệu chứng", FillWeight = 95 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ICD-10", FillWeight = 40 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chẩn đoán chính", FillWeight = 100 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết luận", FillWeight = 100 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hoàn tất", FillWeight = 60 });
        _gridRecords.CellDoubleClick += async (_, _) =>
        {
            if (_gridRecords.CurrentRow?.Tag is not DoctorCompletedRecordDto r) return;
            await _dbGate.RunAsync(() => OpenRecordDetailAsync(r.RecordId));
        };

        Controls.Add(shell);

        Load += async (_, _) => await _dbGate.RunAsync(InitializeAsync);
    }

    private readonly UiDbGate _dbGate = new();

    private async Task InitializeAsync()
    {
        _isInitializing = true;
        try
        {
            if (_session.IsAdmin)
            {
                var list = new List<DoctorListItemDto> { new(0, "-- Tất cả bác sĩ --", "", "", "") };
                list.AddRange(await _doctorService.GetDoctorsAsync());
                _doctors = list;
            }
            else if (_session.IsDepartmentHead)
            {
                var deptId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                if (deptId <= 0)
                {
                    _doctors = [];
                    _cboDoctor.DataSource = _doctors.ToList();
                    _cboDoctor.Enabled = false;
                    _lblStatus.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách.";
                    _lblStatus.ForeColor = ThemeColors.Danger;
                    return;
                }
                _departmentId = deptId;
                var list = new List<DoctorListItemDto> { new(0, "-- Tất cả bác sĩ trong khoa --", "", "", "") };
                list.AddRange(await _headService.GetDoctorsInDepartmentAsync(deptId));
                _doctors = list;
            }
            else
            {
                var deptId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                var allDoctors = deptId > 0
                    ? await _headService.GetDoctorsInDepartmentAsync(deptId)
                    : await _doctorService.GetDoctorsAsync();
                _doctors = allDoctors.Where(d => d.AccountId == _session.AccountId).ToList();
            }

            _cboDoctor.DisplayMember = "FullName";
            _cboDoctor.ValueMember = "Id";
            _cboDoctor.DataSource = _doctors.ToList();

            if (_session.IsDepartmentHead || _session.IsAdmin)
            {
                _selectedDoctorId = 0;
                if (_doctors.Count > 0) _cboDoctor.SelectedIndex = 0;
            }
            else
            {
                var mine = _doctors.FirstOrDefault(d => d.AccountId == _session.AccountId) ?? _doctors.FirstOrDefault();
                if (mine != null)
                {
                    _cboDoctor.SelectedItem = mine;
                    _selectedDoctorId = mine.Id;
                }
                else
                {
                    _selectedDoctorId = 0;
                }
            }

            await LoadRecordsAsync();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải hồ sơ bệnh án: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private async Task LoadRecordsAsync()
    {
        if (_selectedDoctorId <= 0 && !_session.IsDepartmentHead && !_session.IsAdmin)
        {
            _allRecords = [];
            BindFilteredRows();
            return;
        }

        try
        {
            _allRecords = await _doctorService.GetCompletedMedicalRecordsAsync(_selectedDoctorId, _departmentId);
            BindFilteredRows();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải hồ sơ bệnh án: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
    }

    private async Task OpenRecordDetailAsync(int recordId)
    {
        var detail = await _doctorService.GetMedicalRecordDetailAsync(recordId);
        if (detail == null)
        {
            MessageBox.Show(this, "Không tìm thấy chi tiết hồ sơ bệnh án.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Hồ sơ bệnh án #{detail.RecordId} — {detail.PatientName} ({detail.AppointmentCode})",
            Size = new Size(1180, 720),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = ThemeColors.ContentBackground,
            Font = ClassicThemeHelper.BodyFont
        };

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6,
            BackColor = ThemeColors.ContentBackground
        };
        bool sized = false;
        split.SizeChanged += (_, _) =>
        {
            if (sized || split.Width < 700) return;
            sized = true;
            split.Panel1MinSize = 350;
            split.Panel2MinSize = 350;
            split.SplitterDistance = Math.Clamp((int)(split.Width * 0.52), 420, 720);
        };

        var labViewer = new LabResultsViewerControl();
        labViewer.BindLabOrders(
            detail.LabOrders,
            $"Kết quả cận lâm sàng ({detail.LabOrders.Count} chỉ định)");
        split.Panel1.Controls.Add(labViewer);

        var rightCard = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(1)
        };
        ClassicThemeHelper.AttachPanelBorder(rightCard, ThemeColors.PrimaryBlue, 1);

        var rightHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            Padding = new Padding(10, 0, 10, 0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(rightHeader, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        rightHeader.Controls.Add(new Label
        {
            Text = $"Hồ sơ khám & Chẩn đoán cuối — {detail.PatientName}",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        });

        var rightPanel = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground, Padding = new Padding(12), AutoScroll = true };
        var rightStack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 3 };
        rightStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var txtSummary = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 220,
            MinimumSize = new Size(0, 220),
            BackColor = ThemeColors.ContentBackground,
            Font = ClassicThemeHelper.BodyFont,
            Text =
                $"Mã phiếu: {detail.AppointmentCode}  |  BS khám: {detail.DoctorName}\r\n" +
                $"Ngày sinh: {detail.PatientDateOfBirth:dd/MM/yyyy}  |  Giới tính: {detail.PatientGender ?? "—"}\r\n" +
                $"Triệu chứng: {detail.Symptoms ?? "—"}\r\n" +
                $"Khám lâm sàng: {detail.ClinicalExamination ?? "—"}\r\n" +
                $"ICD-10: {detail.PrimaryDiagnosisCode ?? "—"}  |  Chẩn đoán chính: {detail.PrimaryDiagnosisDesc ?? "—"}\r\n" +
                $"Chẩn đoán phụ: {detail.SecondaryDiagnosis ?? "—"}\r\n" +
                $"Kết luận cuối cùng: {detail.Conclusion ?? "—"}\r\n" +
                $"Hoàn tất lúc: {detail.UpdatedAt:dd/MM/yyyy HH:mm}"
        };
        UiHelper.StyleInputControl(txtSummary);
        rightStack.Controls.Add(txtSummary, 0, 0);

        rightStack.Controls.Add(new Label
        {
            Text = $"Đơn thuốc đã kê ({detail.PrescriptionItems.Count} loại)" +
                   (string.IsNullOrWhiteSpace(detail.PrescriptionNote) ? "" : $" — Lời dặn: {detail.PrescriptionNote}"),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(0, 12, 0, 6)
        }, 0, 1);

        var gridRx = ClassicPageShell.CreateClassicGrid();
        gridRx.AutoGenerateColumns = false;
        gridRx.ReadOnly = true;
        gridRx.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.MedicationName), HeaderText = "Thuốc", FillWeight = 34 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.Unit), HeaderText = "ĐVT", FillWeight = 12 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.Quantity), HeaderText = "SL", FillWeight = 9 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.Dosage), HeaderText = "Liều dùng", FillWeight = 20 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.UsageInstructions), HeaderText = "Cách dùng", FillWeight = 25 });
        gridRx.DataSource = detail.PrescriptionItems.ToList();
        var gridRxFrame = DataGridViewHelper.CreateBlueGridFrame(gridRx);
        gridRxFrame.Dock = DockStyle.Fill;
        gridRxFrame.Height = 250;
        gridRxFrame.MinimumSize = new Size(0, 250);
        rightStack.Controls.Add(gridRxFrame, 0, 2);

        rightPanel.Controls.Add(rightStack);
        rightCard.Controls.Add(rightPanel);
        rightCard.Controls.Add(rightHeader);
        split.Panel2.Controls.Add(rightCard);
        dlg.Controls.Add(split);
        dlg.ShowDialog(this);
    }

    private void BindFilteredRows()
    {
        var kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrWhiteSpace(kw)
            ? _allRecords
            : _allRecords.Where(r =>
                r.AppointmentCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                r.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (r.PrimaryDiagnosisCode?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (r.PrimaryDiagnosisDesc?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (r.Symptoms?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (r.Conclusion?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        _gridRecords.Rows.Clear();
        foreach (var r in filtered)
        {
            var row = new DataGridViewRow { Tag = r };
            row.CreateCells(
                _gridRecords,
                r.RecordId,
                r.AppointmentCode,
                r.PatientName,
                r.Symptoms ?? "—",
                r.PrimaryDiagnosisCode ?? "—",
                r.PrimaryDiagnosisDesc ?? "—",
                r.Conclusion ?? "—",
                r.UpdatedAt.ToString("dd/MM HH:mm"));
            _gridRecords.Rows.Add(row);
        }

        _lblCount.Text = $"Tổng số: {filtered.Count} bản ghi";
        _lblStatus.Text = $"Hiển thị {filtered.Count}/{_allRecords.Count} hồ sơ bệnh án đã hoàn tất.";
        _lblStatus.ForeColor = ThemeColors.Success;
    }
}
