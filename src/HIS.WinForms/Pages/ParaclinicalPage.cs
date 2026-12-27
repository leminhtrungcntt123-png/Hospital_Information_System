using System.Diagnostics;
using System.Drawing.Printing;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages;

public sealed class ParaclinicalPage : UserControl
{
    private sealed class ParamGridRow
    {
        public int? ParameterId { get; set; }
        public string ParameterName { get; set; } = string.Empty;
        public string? Unit { get; set; }
        public string? ReferenceRange { get; set; }
        public string Value { get; set; } = string.Empty;
        public bool IsAbnormal { get; set; }
    }

    private readonly IDoctorService? _doctorService;
    private readonly IHospitalCatalogService? _catalogService;
    private readonly UserSession? _session;

    private TextBox _txtSearch = null!;
    private ComboBox _cboStatus = null!;
    private Button _btnRefresh = null!;
    private Button _btnConfigParams = null!;
    private DataGridView _gridOrders = null!;
    private Label _lblOrderHeader = null!;
    private Label _lblPaymentWarning = null!;
    private TextBox _txtPatientSummary = null!;
    private DataGridView _gridParams = null!;
    private TextBox _txtResultText = null!;
    private TextBox _txtFilePath = null!;
    private Button _btnBrowseFile = null!;
    private Button _btnOpenFile = null!;
    private PictureBox _picPreview = null!;
    private Button _btnSaveResult = null!;
    private Button _btnAcceptOrder = null!;
    private Button _btnNotPerformed = null!;
    private Button _btnPrintReport = null!;
    private Label _lblCount = null!;
    private Label _lblFooterStatus = null!;

    private List<ParaclinicalOrderDto> _orders = [];
    private ParaclinicalOrderDto? _selectedOrder;
    private List<ParamGridRow> _paramRows = [];
    private bool _isLoading;
    private readonly SemaphoreSlim _dbLock = new(1, 1);

    public ParaclinicalPage(
        IDoctorService? doctorService,
        IHospitalCatalogService? catalogService,
        UserSession? session)
    {
        _doctorService = doctorService;
        _catalogService = catalogService;
        _session = session;

        BuildLayout();
        Load += async (_, _) => await LoadOrdersAsync();
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        _txtSearch = new TextBox
        {
            Width = 260,
            Font = UiHelper.BodyFont,
            PlaceholderText = "Nhập tên bệnh nhân / mã phiếu..."
        };
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await LoadOrdersAsync();
            }
        };

        _cboStatus = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 180,
            Font = UiHelper.BodyFont
        };
        _cboStatus.Items.AddRange(["Chờ / Đang thực hiện", "Đã trả kết quả", "Tất cả", "Không thực hiện"]);
        _cboStatus.SelectedIndex = 0;
        _cboStatus.SelectedIndexChanged += async (_, _) => await LoadOrdersAsync();

        _btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới / Tìm", 130, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        _btnRefresh.Click += async (_, _) => await LoadOrdersAsync();

        bool canManageParams = (_session?.IsAdmin == true) ||
            (_session?.IsDepartmentHead == true && _session.IsParaclinicalDepartment);
        _btnConfigParams = ClassicPageShell.CreateClassicButton("Cấu hình chỉ số XN", 175, ClassicButtonVariant.Default, AppIcons.Side_Settings);
        _btnConfigParams.Visible = canManageParams;
        _btnConfigParams.Click += async (_, _) => await OpenParameterConfigDialogAsync();

        var shell = new ClassicPageShell(
            "Khoa Cận lâm sàng — Tiếp nhận chỉ định, nhập chỉ số & trả kết quả",
            "Tiếp nhận chỉ định cận lâm sàng, nhập kết quả xét nghiệm và đính kèm hình ảnh.",
            includeGrid: false)
        {
            Dock = DockStyle.Fill
        };
        shell.SetSectionTitles("Thao tác cận lâm sàng", "Bộ lọc chỉ định", "Tiếp nhận chỉ định & Trả kết quả Cận lâm sàng");
        shell.ToolbarPanel.Controls.Add(_btnRefresh);
        if (canManageParams)
        {
            shell.ToolbarPanel.Controls.Add(_btnConfigParams);
        }

        shell.FilterPanel.Controls.AddRange(new Control[]
        {
            ClassicPageShell.CreateFilterLabel("Tìm theo tên BN / Mã phiếu:"),
            _txtSearch,
            ClassicPageShell.CreateFilterLabel("Trạng thái:"),
            _cboStatus
        });

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            FixedPanel = FixedPanel.Panel1,
            BackColor = ThemeColors.ContentBackground,
            SplitterWidth = 6
        };
        bool splitterInitialized = false;
        split.SizeChanged += (_, _) =>
        {
            if (split.Width < 700 || (splitterInitialized && split.Panel2.Width >= 380)) return;
            splitterInitialized = true;
            split.SplitterDistance = Math.Min(split.Width - 386, Math.Clamp((int)(split.Width * 0.40), 320, 560));
        };

        _gridOrders = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridOrders);
        _gridOrders.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCode", HeaderText = "Mã phiếu", FillWeight = 16 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPatient", HeaderText = "Bệnh nhân", FillWeight = 22 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colService", HeaderText = "Dịch vụ CLS", FillWeight = 26 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDept", HeaderText = "Khoa gửi", FillWeight = 14 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPaid", HeaderText = "Thu ngân", FillWeight = 11 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus", HeaderText = "Trạng thái", FillWeight = 11 });
        foreach (DataGridViewColumn col in _gridOrders.Columns)
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        _gridOrders.CurrentCellChanged += async (_, _) =>
        {
            if (!_isLoading)
            {
                await BindSelectedOrderAsync();
            }
        };
        split.Panel1.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_gridOrders));

        var rightCard = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(2)
        };
        ClassicThemeHelper.AttachPanelBorder(rightCard, ThemeColors.Border, 1);

        var rightScroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(14)
        };

        var rightLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 9,
            BackColor = ThemeColors.PanelBackground
        };
        rightLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _lblOrderHeader = new Label
        {
            Text = "Chọn một phiếu chỉ định ở danh sách bên trái",
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4),
            UseMnemonic = false
        };
        rightLayout.Controls.Add(_lblOrderHeader, 0, 0);

        _lblPaymentWarning = new Label
        {
            Text = string.Empty,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.Danger,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8),
            UseMnemonic = false
        };
        rightLayout.Controls.Add(_lblPaymentWarning, 0, 1);

        rightLayout.Controls.Add(ClassicPageShell.CreateFilterLabel("1. Hồ sơ khám sơ bộ của bệnh nhân (chỉ đọc):"), 0, 2);

        _txtPatientSummary = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 96,
            MinimumSize = new Size(0, 96),
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Font = UiHelper.BodyFont,
            Margin = new Padding(0, 2, 0, 10)
        };
        UiHelper.StyleInputControl(_txtPatientSummary);
        rightLayout.Controls.Add(_txtPatientSummary, 0, 3);

        rightLayout.Controls.Add(ClassicPageShell.CreateFilterLabel("2. Bảng chỉ số xét nghiệm theo loại dịch vụ:"), 0, 4);

        _gridParams = new DataGridView
        {
            Height = 220,
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = false
        };
        DataGridViewHelper.ConfigureGrid(_gridParams);
        _gridParams.ReadOnly = false;
        _gridParams.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.ParameterName), HeaderText = "Tên chỉ số", ReadOnly = true, FillWeight = 34 });
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.Value), HeaderText = "Kết quả đo *", ReadOnly = false, FillWeight = 24 });
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.Unit), HeaderText = "Đơn vị", ReadOnly = true, FillWeight = 14 });
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.ReferenceRange), HeaderText = "Ngưỡng bình thường", ReadOnly = true, FillWeight = 18 });
        _gridParams.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(ParamGridRow.IsAbnormal), HeaderText = "Bất thường", ReadOnly = false, FillWeight = 10 });
        var paramsFrame = DataGridViewHelper.CreateBlueGridFrame(_gridParams);
        paramsFrame.Dock = DockStyle.Fill;
        paramsFrame.Height = 220;
        paramsFrame.MinimumSize = new Size(0, 220);
        paramsFrame.Margin = new Padding(0, 2, 0, 10);
        rightLayout.Controls.Add(paramsFrame, 0, 5);

        rightLayout.Controls.Add(ClassicPageShell.CreateFilterLabel("3. Mô tả chi tiết / Kết luận cận lâm sàng:"), 0, 6);

        _txtResultText = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 82,
            MinimumSize = new Size(0, 82),
            Dock = DockStyle.Fill,
            Font = UiHelper.BodyFont,
            PlaceholderText = "Nhập mô tả hình ảnh (X-Quang, Siêu âm) hoặc nhận xét tổng quát...",
            Margin = new Padding(0, 2, 0, 10)
        };
        UiHelper.StyleInputControl(_txtResultText);
        rightLayout.Controls.Add(_txtResultText, 0, 7);

        var attachBox = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 3
        };
        attachBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        attachBox.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));

        var lblAttach = ClassicPageShell.CreateFilterLabel("4. Đính kèm hình ảnh / File kết quả (lưu vào thư mục Attachments):");
        lblAttach.Margin = new Padding(0, 0, 0, 4);
        attachBox.Controls.Add(lblAttach, 0, 0);
        attachBox.SetColumnSpan(lblAttach, 2);

        var fileFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };
        _txtFilePath = new TextBox
        {
            Width = 280,
            ReadOnly = true,
            Font = UiHelper.BodyFont,
            PlaceholderText = "Chưa có tệp đính kèm..."
        };
        UiHelper.StyleInputControl(_txtFilePath);
        _btnBrowseFile = ClassicPageShell.CreateClassicButton("Chọn ảnh / PDF...", 140, ClassicButtonVariant.Default, AppIcons.Act_Add);
        _btnBrowseFile.Click += (_, _) => BrowseAndCopyAttachment();

        _btnOpenFile = ClassicPageShell.CreateClassicButton("Mở file", 95, ClassicButtonVariant.Default, AppIcons.Act_View);
        _btnOpenFile.Click += (_, _) => OpenAttachment();
        fileFlow.Controls.AddRange([_txtFilePath, _btnBrowseFile, _btnOpenFile]);

        var actionFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Padding = new Padding(6),
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 10, 0, 0)
        };
        _btnSaveResult = ClassicPageShell.CreateClassicButton("Lưu & Trả kết quả cho BS", 215, ClassicButtonVariant.Success, AppIcons.Act_Save);
        _btnSaveResult.Click += async (_, _) => await SaveResultAsync();

        _btnPrintReport = ClassicPageShell.CreateClassicButton("In phiếu kết quả", 185, ClassicButtonVariant.Primary, AppIcons.Act_Export);
        _btnPrintReport.Click += (_, _) => PrintHardCopy();

        _btnAcceptOrder = ClassicPageShell.CreateClassicButton("Tiếp nhận CLS", 145, ClassicButtonVariant.Primary, AppIcons.Act_Approve);
        _btnAcceptOrder.Click += async (_, _) => await AcceptSelectedOrderAsync();

        _btnNotPerformed = ClassicPageShell.CreateClassicButton("Không thực hiện", 155, ClassicButtonVariant.Danger, AppIcons.Act_Reject);
        _btnNotPerformed.Click += async (_, _) => await MarkNotPerformedAsync();

        actionFlow.Controls.AddRange([_btnAcceptOrder, _btnSaveResult, _btnNotPerformed, _btnPrintReport]);

        attachBox.Controls.Add(fileFlow, 0, 1);

        _picPreview = new PictureBox
        {
            Width = 195,
            Height = 130,
            BorderStyle = BorderStyle.FixedSingle,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = ThemeColors.ContentBackground
        };
        attachBox.Controls.Add(_picPreview, 1, 1);

        rightLayout.Controls.Add(attachBox, 0, 8);
        UiHelper.AttachInputBorders(rightLayout);
        rightScroll.Controls.Add(rightLayout);
        rightCard.Controls.Add(rightScroll);
        rightCard.Controls.Add(actionFlow);
        split.Panel2.Controls.Add(rightCard);

        shell.BodyPanel.Controls.Add(split);
        _lblCount = shell.RecordCountLabel;
        _lblFooterStatus = shell.ConnectionStatusLabel;

        Controls.Add(shell);
    }

    private async Task LoadOrdersAsync()
    {
        if (_doctorService == null) return;
        await _dbLock.WaitAsync();
        _isLoading = true;
        try
        {
            LabOrderStatus? status = _cboStatus.SelectedIndex switch
            {
                0 => LabOrderStatus.Pending,
                1 => LabOrderStatus.Completed,
                3 => LabOrderStatus.NotPerformed,
                _ => null
            };

            var selectedId = _selectedOrder?.LabOrderId;
            string search = _txtSearch.Text;
            var orders = (await _doctorService.GetParaclinicalOrdersAsync(search, status)).ToList();
            if (status == LabOrderStatus.Pending)
                orders.AddRange(await _doctorService.GetParaclinicalOrdersAsync(search, LabOrderStatus.InProgress));
            if (IsDisposed) return;
            _orders = orders;
            _gridOrders.Rows.Clear();

            foreach (var o in _orders)
            {
                int idx = _gridOrders.Rows.Add(
                    o.AppointmentCode,
                    o.PatientName,
                    o.ServiceName,
                    o.OrderingDepartmentName ?? "-",
                    o.IsPaid ? "Đã thu" : "Chưa thu",
                    o.Status switch
                    {
                        LabOrderStatus.Completed => "Đã trả KQ",
                        LabOrderStatus.NotPerformed => "Không thực hiện",
                        LabOrderStatus.InProgress => "Đang thực hiện",
                        _ => "Chờ XN"
                    });

                var row = _gridOrders.Rows[idx];
                row.Tag = o;
                row.Cells["colPaid"].Style.ForeColor = o.IsPaid ? ThemeColors.Success : ThemeColors.Danger;
                row.Cells["colStatus"].Style.ForeColor = o.Status == LabOrderStatus.Completed ? ThemeColors.Success : ThemeColors.PrimaryBlue;
            }

            _lblCount.Text = $"Tổng số: {_orders.Count} phiếu";
            _lblFooterStatus.Text = $"Tổng số phiếu hiển thị: {_orders.Count}.";
            _lblFooterStatus.ForeColor = ThemeColors.MutedText;

            if (_gridOrders.Rows.Count > 0)
            {
                int index = orders.FindIndex(o => o.LabOrderId == selectedId);
                _gridOrders.CurrentCell = _gridOrders.Rows[Math.Max(index, 0)].Cells[0];
                await BindSelectedOrderCoreAsync();
            }
            else
            {
                ClearDetails();
            }
        }
        catch (Exception ex)
        {
            _lblFooterStatus.Text = $"Lỗi tải danh sách phiếu CLS: {ex.Message}";
            _lblFooterStatus.ForeColor = ThemeColors.Danger;
        }
        finally
        {
            _isLoading = false;
            _dbLock.Release();
        }
    }

    private void ClearDetails()
    {
        _selectedOrder = null;
        _lblOrderHeader.Text = "Không có phiếu nào được chọn";
        _lblPaymentWarning.Text = string.Empty;
        _txtPatientSummary.Text = string.Empty;
        _gridParams.DataSource = null;
        _txtResultText.Text = string.Empty;
        _txtFilePath.Text = string.Empty;
        SetPreviewImage(null);
        _btnAcceptOrder.Enabled = false;
        _btnNotPerformed.Enabled = false;
        _btnSaveResult.Enabled = false;
        _btnPrintReport.Enabled = false;
    }

    private async Task BindSelectedOrderAsync()
    {
        await _dbLock.WaitAsync();
        try
        {
            await BindSelectedOrderCoreAsync();
        }
        finally
        {
            _dbLock.Release();
        }
    }

    private async Task BindSelectedOrderCoreAsync()
    {
        if (_gridOrders.CurrentRow?.Tag is not ParaclinicalOrderDto order)
        {
            ClearDetails();
            return;
        }

        _btnAcceptOrder.Enabled = _btnNotPerformed.Enabled = _btnSaveResult.Enabled = false;
        _selectedOrder = order;
        _lblOrderHeader.Text = $"{order.PatientName} · {order.ServiceName} (Phiếu: {order.AppointmentCode})";

        bool isCompleted = order.Status == LabOrderStatus.Completed;
        if (isCompleted)
        {
            _lblPaymentWarning.Text = $"Đã trả kết quả lúc {order.RecordedAt:dd/MM/yyyy HH:mm} ({order.PerformedByName}) — Khóa chỉnh sửa theo quy định pháp lý.";
            _lblPaymentWarning.ForeColor = ThemeColors.Success;
        }
        else if (order.Status == LabOrderStatus.NotPerformed)
        {
            _lblPaymentWarning.Text = "Phiếu đã đóng · Không thực hiện.";
            _lblPaymentWarning.ForeColor = ThemeColors.Danger;
        }
        else if (!order.IsPaid)
        {
            _lblPaymentWarning.Text = "CẢNH BÁO: Bệnh nhân CHƯA THANH TOÁN dịch vụ tại quầy Thu ngân — không được thực hiện xét nghiệm.";
            _lblPaymentWarning.ForeColor = ThemeColors.Danger;
        }
        else
        {
            _lblPaymentWarning.Text = "Đã thanh toán — Sẵn sàng thực hiện và trả kết quả.";
            _lblPaymentWarning.ForeColor = ThemeColors.Success;
        }

        _txtPatientSummary.Text =
            $"Bệnh nhân: {order.PatientName} | Ngày sinh: {order.PatientDateOfBirth:dd/MM/yyyy} | Giới tính: {order.PatientGender ?? "-"}\r\n" +
            $"BS chỉ định: {order.OrderingDoctorName ?? "-"} ({order.OrderingDepartmentName ?? "-"})\r\n" +
            $"Triệu chứng: {order.Symptoms ?? "-"} | Khám LS: {order.ClinicalExamination ?? "-"}\r\n" +
            $"Chẩn đoán sơ bộ: {order.PreliminaryDiagnosis ?? "-"} | Ghi chú chỉ định: {order.OrderNote ?? "-"}";

        if (isCompleted)
        {
            _paramRows = order.Items.Select(i => new ParamGridRow
            {
                ParameterId = i.ParameterId,
                ParameterName = i.ParameterName,
                Unit = i.Unit,
                ReferenceRange = i.ReferenceRange,
                Value = i.Value,
                IsAbnormal = i.IsAbnormal
            }).ToList();
        }
        else if (_doctorService != null)
        {
            var defs = await _doctorService.GetLabTestParametersAsync(order.ServiceId, activeOnly: true);
            _paramRows = defs.Select(d => new ParamGridRow
            {
                ParameterId = d.Id,
                ParameterName = d.Name,
                Unit = d.Unit,
                ReferenceRange = d.ReferenceRange,
                Value = string.Empty,
                IsAbnormal = false
            }).ToList();
        }

        _gridParams.DataSource = null;
        _gridParams.DataSource = _paramRows;
        bool isNotPerformed = order.Status == LabOrderStatus.NotPerformed;
        bool canEdit = !isCompleted && !isNotPerformed && order.IsPaid;
        _gridParams.ReadOnly = !canEdit;
        _txtResultText.ReadOnly = !canEdit;
        _txtResultText.Text = order.ResultText ?? string.Empty;
        _txtFilePath.Text = order.ResultFilePath ?? string.Empty;
        SetPreviewImage(ResolveAttachmentPath(order.ResultFilePath));

        _btnAcceptOrder.Enabled = order.Status == LabOrderStatus.Pending && order.IsPaid;
        _btnNotPerformed.Enabled = order.Status is LabOrderStatus.Pending or LabOrderStatus.InProgress;
        _btnBrowseFile.Enabled = canEdit;
        _btnOpenFile.Enabled = !string.IsNullOrWhiteSpace(order.ResultFilePath);
        _btnSaveResult.Enabled = canEdit;
        _btnPrintReport.Enabled = true;
    }

    private static string GetAttachmentsDirectory()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Attachments");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string? ResolveAttachmentPath(string? storedPath)
    {
        if (string.IsNullOrWhiteSpace(storedPath)) return null;
        if (File.Exists(storedPath)) return storedPath;
        var combined = Path.Combine(AppContext.BaseDirectory, storedPath);
        return File.Exists(combined) ? combined : null;
    }

    private void BrowseAndCopyAttachment()
    {
        if (_selectedOrder == null) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Chọn hình ảnh hoặc file kết quả xét nghiệm / CĐHA",
            Filter = "Ảnh & PDF (*.png;*.jpg;*.jpeg;*.bmp;*.pdf)|*.png;*.jpg;*.jpeg;*.bmp;*.pdf|Tất cả (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var attachDir = GetAttachmentsDirectory();
            var safeFileName = $"{_selectedOrder.AppointmentCode}_LO{_selectedOrder.LabOrderId}_{Path.GetFileName(dialog.FileName)}";
            var destPath = Path.Combine(attachDir, safeFileName);
            File.Copy(dialog.FileName, destPath, overwrite: true);

            var relative = Path.Combine("Attachments", safeFileName);
            _txtFilePath.Text = relative;
            _btnOpenFile.Enabled = true;
            SetPreviewImage(destPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể sao chép tệp vào thư mục Attachments: {ex.Message}", "Lỗi tệp", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenAttachment()
    {
        var fullPath = ResolveAttachmentPath(_txtFilePath.Text);
        if (fullPath == null)
        {
            MessageBox.Show("Không tìm thấy tệp đính kèm trên máy.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true });
    }

    private void SetPreviewImage(string? fullPath)
    {
        _picPreview.Image?.Dispose();
        _picPreview.Image = null;

        if (fullPath == null) return;
        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif")
        {
            try
            {
                using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                _picPreview.Image = Image.FromStream(stream);
            }
            catch
            {
                _picPreview.Image = null;
            }
        }
    }

    private async Task SaveResultAsync()
    {
        if (_doctorService == null || _selectedOrder == null || _session == null) return;

        var order = _selectedOrder;
        if (!ReferenceEquals(_gridOrders.CurrentRow?.Tag, order)) return;
        _gridParams.EndEdit();
        var itemInputs = _paramRows
            .Where(r => !string.IsNullOrWhiteSpace(r.Value))
            .Select(r => new LabResultItemInputDto(
                r.ParameterId,
                r.ParameterName,
                r.Unit,
                r.ReferenceRange,
                r.Value.Trim(),
                r.IsAbnormal))
            .ToList();

        _btnSaveResult.Enabled = false;
        HIS.BLL.Common.Result res;
        await _dbLock.WaitAsync();
        try
        {
            if (_selectedOrder != order || !ReferenceEquals(_gridOrders.CurrentRow?.Tag, order)) return;
            res = await _doctorService.SaveParaclinicalResultAsync(
                new SaveParaclinicalResultRequest(
                    _session.AccountId,
                    _selectedOrder.LabOrderId,
                    _txtResultText.Text,
                    _txtFilePath.Text,
                    itemInputs));
        }
        finally
        {
            _dbLock.Release();
        }

        if (!res.IsSuccess)
        {
            _btnSaveResult.Enabled = true;
            MessageBox.Show(res.Error.Message, "Không thể lưu kết quả", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MessageBox.Show("Đã lưu và chuyển kết quả cận lâm sàng về bác sĩ chỉ định.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadOrdersAsync();
    }

    private void PrintHardCopy()
    {
        if (_selectedOrder == null) return;
        _gridParams.EndEdit();

        using var doc = new PrintDocument();
        doc.DocumentName = $"PhieuKetQuaCLS_{_selectedOrder.AppointmentCode}_{_selectedOrder.LabOrderId}";
        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            float x = 50;
            float y = 50;
            using var titleFont = new Font("Segoe UI", 14F, FontStyle.Bold);
            using var boldFont = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var regFont = new Font("Segoe UI", 10F);

            g.DrawString("BỆNH VIỆN ĐA KHOA TRUNG TÂM - KHOA CẬN LÂM SÀNG", titleFont, Brushes.Navy, x, y);
            y += 30;
            g.DrawString("PHIẾU KẾT QUẢ XÉT NGHIỆM / CHẨN ĐOÁN HÌNH ẢNH", titleFont, Brushes.Black, x, y);
            y += 34;

            g.DrawString($"Họ tên bệnh nhân: {_selectedOrder.PatientName}   |   Ngày sinh: {_selectedOrder.PatientDateOfBirth:dd/MM/yyyy}", regFont, Brushes.Black, x, y);
            y += 22;
            g.DrawString($"Mã phiếu khám: {_selectedOrder.AppointmentCode}   |   BS chỉ định: {_selectedOrder.OrderingDoctorName} ({_selectedOrder.OrderingDepartmentName})", regFont, Brushes.Black, x, y);
            y += 22;
            g.DrawString($"Dịch vụ thực hiện: {_selectedOrder.ServiceName}", boldFont, Brushes.Black, x, y);
            y += 28;

            if (_paramRows.Count > 0)
            {
                g.DrawString("Chỉ số", boldFont, Brushes.Black, x, y);
                g.DrawString("Kết quả", boldFont, Brushes.Black, x + 230, y);
                g.DrawString("Đơn vị", boldFont, Brushes.Black, x + 360, y);
                g.DrawString("Ngưỡng chuẩn", boldFont, Brushes.Black, x + 460, y);
                y += 22;
                g.DrawLine(Pens.Gray, x, y, x + 650, y);
                y += 6;

                foreach (var row in _paramRows)
                {
                    var val = string.IsNullOrWhiteSpace(row.Value) ? "-" : (row.IsAbnormal ? $"{row.Value} (*)" : row.Value);
                    g.DrawString(row.ParameterName, regFont, Brushes.Black, x, y);
                    g.DrawString(val, row.IsAbnormal ? boldFont : regFont, row.IsAbnormal ? Brushes.DarkRed : Brushes.Black, x + 230, y);
                    g.DrawString(row.Unit ?? "", regFont, Brushes.Black, x + 360, y);
                    g.DrawString(row.ReferenceRange ?? "", regFont, Brushes.Black, x + 460, y);
                    y += 22;
                }
                y += 10;
            }

            if (!string.IsNullOrWhiteSpace(_txtResultText.Text))
            {
                g.DrawString("Mô tả / Kết luận cận lâm sàng:", boldFont, Brushes.Black, x, y);
                y += 20;
                g.DrawString(_txtResultText.Text, regFont, Brushes.Black, new RectangleF(x, y, 650, 120));
                y += 100;
            }

            if (!string.IsNullOrWhiteSpace(_txtFilePath.Text))
            {
                g.DrawString($"Tệp đính kèm: {_txtFilePath.Text}", regFont, Brushes.DimGray, x, y);
                y += 24;
            }

            y += 20;
            g.DrawString($"Người thực hiện: {_selectedOrder.PerformedByName ?? _session?.FullName ?? "-"}   |   Thời gian: {(_selectedOrder.RecordedAt ?? DateTime.Now):dd/MM/yyyy HH:mm}", regFont, Brushes.Black, x, y);
        };

        using var preview = new PrintPreviewDialog
        {
            Document = doc,
            Width = 900,
            Height = 700
        };
        preview.ShowDialog(this);
    }

    private async Task OpenParameterConfigDialogAsync()
    {
        if (_session == null) return;
        using var dlg = new Form
        {
            Text = "Cấu hình chỉ số xét nghiệm (LabTestParameters)",
            Size = new Size(1050, 620),
            StartPosition = FormStartPosition.CenterParent
        };
        var page = new LabParameterConfigPage(_doctorService, _catalogService, _session.AccountId)
        {
            Dock = DockStyle.Fill
        };
        dlg.Controls.Add(page);
        dlg.ShowDialog(this);
        await BindSelectedOrderAsync();
    }

    private async Task AcceptSelectedOrderAsync()
    {
        if (_doctorService == null || _selectedOrder == null || _session == null) return;
        if (!ReferenceEquals(_gridOrders.CurrentRow?.Tag, _selectedOrder)) return;
        var res = await _doctorService.AcceptLabOrderAsync(_selectedOrder.LabOrderId, _session.AccountId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể tiếp nhận CLS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadOrdersAsync();
    }

    private async Task MarkNotPerformedAsync()
    {
        if (_doctorService == null || _selectedOrder == null || _session == null) return;
        if (!ReferenceEquals(_gridOrders.CurrentRow?.Tag, _selectedOrder)) return;
        var order = _selectedOrder;
        string? reason = PromptReason("Xác nhận không thực hiện CLS", "Nhập lý do không thực hiện dịch vụ:");
        if (string.IsNullOrWhiteSpace(reason) || !ReferenceEquals(_gridOrders.CurrentRow?.Tag, order)) return;

        var res = await _doctorService.MarkLabOrderNotPerformedAsync(_selectedOrder.LabOrderId, _session.AccountId, reason);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadOrdersAsync();
    }

    private static string? PromptReason(string title, string label)
    {
        using var dlg = new Form
        {
            Text = title,
            Width = 440,
            Height = 190,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = ClassicThemeHelper.BodyFont
        };
        var lbl = ClassicPageShell.CreateFilterLabel(label);
        lbl.Location = new Point(14, 16);
        var txt = new TextBox { Left = 14, Top = 42, Width = 396, Font = ClassicThemeHelper.BodyFont };
        UiHelper.StyleInputControl(txt);
        var ok = ClassicPageShell.CreateClassicButton("Xác nhận", 110, ClassicButtonVariant.Primary, AppIcons.Act_Approve);
        ok.Location = new Point(196, 92);
        ok.Enabled = false;
        txt.TextChanged += (_, _) => ok.Enabled = !string.IsNullOrWhiteSpace(txt.Text);
        ok.DialogResult = DialogResult.OK;
        var cancel = ClassicPageShell.CreateClassicButton("Hủy", 96, ClassicButtonVariant.Default, AppIcons.Act_Reject);
        cancel.Location = new Point(dlg.ClientSize.Width - cancel.Width - 12, 92);
        ok.Left = cancel.Left - ok.Width - 8;
        cancel.DialogResult = DialogResult.Cancel;
        dlg.Controls.AddRange([lbl, txt, ok, cancel]);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        return dlg.ShowDialog() == DialogResult.OK ? txt.Text : null;
    }
}
