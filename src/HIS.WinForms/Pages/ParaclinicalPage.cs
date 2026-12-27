using HIS.WinForms.Infrastructure;
using System.Diagnostics;
using System.Drawing.Printing;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages;

public sealed class ParaclinicalPage : OperationPage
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
    private Label _lblFooterStatus = null!;

    private List<ParaclinicalOrderDto> _orders = [];
    private ParaclinicalOrderDto? _selectedOrder;
    private List<ParamGridRow> _paramRows = [];
    private bool _isLoading;

    public ParaclinicalPage(
        IDoctorService? doctorService,
        IHospitalCatalogService? catalogService,
        UserSession? session)
    {
        _doctorService = doctorService;
        _catalogService = catalogService;
        _session = session;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(LoadOrdersAsync, _lblFooterStatus);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Padding = new Padding(16);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var title = new Label
        {
            Text = "Khoa Cận lâm sàng — Tiếp nhận chỉ định, nhập chỉ số & trả kết quả",
            Font = new Font("Segoe UI", 14F, FontStyle.Bold),
            ForeColor = ThemeColors.Text,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8)
        };
        root.Controls.Add(title, 0, 0);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 10)
        };

        toolbar.Controls.Add(new Label
        {
            Text = "Tìm theo tên BN / Mã phiếu:",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Margin = new Padding(0, 7, 6, 0)
        });
        _txtSearch = new TextBox
        {
            Width = 240,
            Font = new Font("Segoe UI", 9.5F),
            PlaceholderText = "Nhập tên bệnh nhân..."
        };
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SelectLatestAsync(_gridOrders, LoadOrdersAsync, _lblFooterStatus, lockPage: true);
            }
        };
        toolbar.Controls.Add(_txtSearch);

        toolbar.Controls.Add(new Label
        {
            Text = "Trạng thái:",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Margin = new Padding(12, 7, 6, 0)
        });
        _cboStatus = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 170,
            Font = new Font("Segoe UI", 9.5F)
        };
        _cboStatus.Items.AddRange(["Chờ xét nghiệm", "Đã trả kết quả", "Tất cả"]);
        _cboStatus.SelectedIndex = 0;
        _cboStatus.SelectionChangeCommitted += async (_, _) =>
            await SelectLatestAsync(_gridOrders, LoadOrdersAsync, _lblFooterStatus, lockPage: true);
        toolbar.Controls.Add(_cboStatus);

        _btnRefresh = new Button
        {
            Text = "Làm mới / Tìm",
            Width = 120,
            Height = 30,
            BackColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(10, 1, 0, 0)
        };
        _btnRefresh.Click += async (_, _) => await RunPageAsync(LoadOrdersAsync, _lblFooterStatus);
        toolbar.Controls.Add(_btnRefresh);

        bool canManageParams = (_session?.IsAdmin == true) ||
            (_session?.IsDepartmentHead == true && _session.IsParaclinicalDepartment);
        _btnConfigParams = new Button
        {
            Text = "⚙ Cấu hình chỉ số XN",
            Width = 165,
            Height = 30,
            BackColor = ThemeColors.DarkBlue,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Visible = canManageParams,
            Margin = new Padding(12, 1, 0, 0)
        };
        _btnConfigParams.FlatAppearance.BorderSize = 0;
        _btnConfigParams.Click += async (_, _) => await RunPageAsync(OpenParameterConfigDialogAsync, _lblFooterStatus);
        toolbar.Controls.Add(_btnConfigParams);

        root.Controls.Add(toolbar, 0, 1);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            FixedPanel = FixedPanel.Panel1
        };
        bool splitterInitialized = false;
        split.SizeChanged += (_, _) =>
        {
            if (splitterInitialized || split.Width < 700) return;
            splitterInitialized = true;
            split.SplitterDistance = Math.Clamp((int)(split.Width * 0.40), 420, 560);
        };

        _gridOrders = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoGenerateColumns = false,
            BackgroundColor = Color.White,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCode", HeaderText = "Mã phiếu", FillWeight = 16 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPatient", HeaderText = "Bệnh nhân", FillWeight = 22 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colService", HeaderText = "Dịch vụ CLS", FillWeight = 26 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDept", HeaderText = "Khoa gửi", FillWeight = 14 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPaid", HeaderText = "Thu ngân", FillWeight = 11 });
        _gridOrders.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus", HeaderText = "Trạng thái", FillWeight = 11 });
        _gridOrders.SelectionChanged += async (_, _) => await SelectOrderAsync();
        _gridOrders.CellClick += async (_, _) => await SelectOrderAsync();
        split.Panel1.Controls.Add(_gridOrders);

        var rightScroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White,
            Padding = new Padding(14)
        };

        var rightLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 9
        };
        rightLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _lblOrderHeader = new Label
        {
            Text = "Chọn một phiếu chỉ định ở danh sách bên trái",
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            ForeColor = ThemeColors.PrimaryBlue,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };
        rightLayout.Controls.Add(_lblOrderHeader, 0, 0);

        _lblPaymentWarning = new Label
        {
            Text = string.Empty,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.Danger,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8)
        };
        rightLayout.Controls.Add(_lblPaymentWarning, 0, 1);

        rightLayout.Controls.Add(new Label
        {
            Text = "1. Hồ sơ khám sơ bộ của bệnh nhân (chỉ đọc):",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 4)
        }, 0, 2);

        _txtPatientSummary = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 92,
            Dock = DockStyle.Top,
            BackColor = ThemeColors.ContentBackground,
            Font = new Font("Segoe UI", 9.5F),
            Margin = new Padding(0, 0, 0, 10)
        };
        rightLayout.Controls.Add(_txtPatientSummary, 0, 3);

        rightLayout.Controls.Add(new Label
        {
            Text = "2. Bảng chỉ số xét nghiệm theo loại dịch vụ:",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 4)
        }, 0, 4);

        _gridParams = new DataGridView
        {
            Height = 220,
            Dock = DockStyle.Top,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = false,
            BackgroundColor = Color.White,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            Margin = new Padding(0, 0, 0, 10)
        };
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.ParameterName), HeaderText = "Tên chỉ số", ReadOnly = true, FillWeight = 34 });
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.Value), HeaderText = "Kết quả đo *", ReadOnly = false, FillWeight = 24 });
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.Unit), HeaderText = "Đơn vị", ReadOnly = true, FillWeight = 14 });
        _gridParams.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(ParamGridRow.ReferenceRange), HeaderText = "Ngưỡng bình thường", ReadOnly = true, FillWeight = 18 });
        _gridParams.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(ParamGridRow.IsAbnormal), HeaderText = "Bất thường", ReadOnly = false, FillWeight = 10 });
        rightLayout.Controls.Add(_gridParams, 0, 5);

        rightLayout.Controls.Add(new Label
        {
            Text = "3. Mô tả chi tiết / Kết luận cận lâm sàng:",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 4)
        }, 0, 6);

        _txtResultText = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 76,
            Dock = DockStyle.Top,
            Font = new Font("Segoe UI", 9.5F),
            PlaceholderText = "Nhập mô tả hình ảnh (X-Quang, Siêu âm) hoặc nhận xét tổng quát...",
            Margin = new Padding(0, 0, 0, 10)
        };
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

        attachBox.Controls.Add(new Label
        {
            Text = "4. Đính kèm hình ảnh / File kết quả (lưu vào thư mục Attachments):",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        }, 0, 0);
        attachBox.SetColumnSpan(attachBox.GetControlFromPosition(0, 0)!, 2);

        var fileFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };
        _txtFilePath = new TextBox
        {
            Width = 300,
            ReadOnly = true,
            Font = new Font("Segoe UI", 9F),
            PlaceholderText = "Chưa có tệp đính kèm..."
        };
        _btnBrowseFile = new Button
        {
            Text = "Chọn ảnh / PDF...",
            Width = 125,
            Height = 28,
            BackColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        _btnBrowseFile.Click += (_, _) => BrowseAndCopyAttachment();

        _btnOpenFile = new Button
        {
            Text = "Mở file",
            Width = 80,
            Height = 28,
            BackColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        _btnOpenFile.Click += (_, _) => OpenAttachment();
        fileFlow.Controls.AddRange([_txtFilePath, _btnBrowseFile, _btnOpenFile]);

        var actionFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 10, 0, 0)
        };
        _btnSaveResult = new Button
        {
            Text = "✔ Lưu & Trả kết quả cho BS",
            Width = 215,
            Height = 36,
            BackColor = ThemeColors.Success,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };
        _btnSaveResult.FlatAppearance.BorderSize = 0;
        _btnSaveResult.Click += async (_, _) => await RunPageAsync(SaveResultAsync, _lblFooterStatus);

        _btnPrintReport = new Button
        {
            Text = "🖨 In phiếu kết quả (Bản cứng)",
            Width = 225,
            Height = 36,
            BackColor = ThemeColors.PrimaryBlue,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };
        _btnPrintReport.FlatAppearance.BorderSize = 0;
        _btnPrintReport.Click += (_, _) => PrintHardCopy();

        _btnAcceptOrder = new Button
        {
            Text = "▶ Tiếp nhận CLS",
            Width = 135,
            Height = 36,
            BackColor = ThemeColors.DarkBlue,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };
        _btnAcceptOrder.FlatAppearance.BorderSize = 0;
        _btnAcceptOrder.Click += async (_, _) => await RunPageAsync(AcceptSelectedOrderAsync, _lblFooterStatus);

        _btnNotPerformed = new Button
        {
            Text = "✖ Không thực hiện",
            Width = 145,
            Height = 36,
            BackColor = ThemeColors.Danger,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };
        _btnNotPerformed.FlatAppearance.BorderSize = 0;
        _btnNotPerformed.Click += async (_, _) => await RunPageAsync(MarkNotPerformedAsync, _lblFooterStatus);

        actionFlow.Controls.AddRange([_btnAcceptOrder, _btnSaveResult, _btnNotPerformed, _btnPrintReport]);

        var leftAttachStack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true
        };
        leftAttachStack.Controls.Add(fileFlow);
        leftAttachStack.Controls.Add(actionFlow);
        attachBox.Controls.Add(leftAttachStack, 0, 1);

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
        rightScroll.Controls.Add(rightLayout);
        split.Panel2.Controls.Add(rightScroll);
        root.Controls.Add(split, 0, 2);

        _lblFooterStatus = new Label
        {
            AutoSize = true,
            ForeColor = ThemeColors.MutedText,
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(0, 6, 0, 0)
        };
        root.Controls.Add(_lblFooterStatus, 0, 3);

        Controls.Add(root);
    }

    private async Task LoadOrdersAsync()
    {
        if (_doctorService == null) return;
        _isLoading = true;
        try
        {
            LabOrderStatus? status = _cboStatus.SelectedIndex switch
            {
                0 => LabOrderStatus.Pending,
                1 => LabOrderStatus.Completed,
                _ => null
            };

            ClearDetails();
            _orders = (await CurrentAsync(Service(_doctorService).GetParaclinicalOrdersAsync(_txtSearch.Text, status, cancellationToken: ReadToken))).ToList();
            _gridOrders.Rows.Clear();

            foreach (var o in _orders)
            {
                int idx = _gridOrders.Rows.Add(
                    o.AppointmentCode,
                    o.PatientName,
                    o.ServiceName,
                    o.OrderingDepartmentName ?? "-",
                    o.IsPaid ? "Đã thu" : "Chưa thu",
                    o.Status == LabOrderStatus.Completed ? "Đã trả KQ" : "Chờ XN");

                var row = _gridOrders.Rows[idx];
                row.Tag = o;
                row.Cells["colPaid"].Style.ForeColor = o.IsPaid ? ThemeColors.Success : ThemeColors.Danger;
                row.Cells["colStatus"].Style.ForeColor = o.Status == LabOrderStatus.Completed ? ThemeColors.Success : ThemeColors.PrimaryBlue;
            }

            _lblFooterStatus.Text = $"Tổng số phiếu hiển thị: {_orders.Count}.";
            _lblFooterStatus.ForeColor = ThemeColors.MutedText;

            if (_gridOrders.Rows.Count > 0)
            {
                _gridOrders.Rows[0].Selected = true;
                await BindSelectedOrderCoreAsync();
            }
            else
            {
                ClearDetails();
            }
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblFooterStatus.Text = $"Lỗi tải danh sách phiếu CLS: {ex.Message}";
            _lblFooterStatus.ForeColor = ThemeColors.Danger;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void ClearDetails()
    {
        _selectedOrder = null;
        _paramRows = [];
        _btnAcceptOrder.Enabled = false;
        _btnNotPerformed.Enabled = false;
        _lblOrderHeader.Text = "Không có phiếu nào được chọn";
        _lblPaymentWarning.Text = string.Empty;
        _txtPatientSummary.Text = string.Empty;
        _gridParams.DataSource = null;
        _txtResultText.Text = string.Empty;
        _txtFilePath.Text = string.Empty;
        SetPreviewImage(null);
        _btnSaveResult.Enabled = false;
        _btnPrintReport.Enabled = false;
    }

    private Task SelectOrderAsync()
    {
        if (_isLoading || Lifetime.IsStopping || (_selectedOrder != null && ReferenceEquals(_gridOrders.CurrentRow?.Tag, _selectedOrder))) return Task.CompletedTask;
        ClearDetails();
        return SelectLatestAsync(_gridOrders, BindSelectedOrderCoreAsync, _lblFooterStatus);
    }

    private async Task BindSelectedOrderCoreAsync()
    {
        if (_gridOrders.CurrentRow?.Tag is not ParaclinicalOrderDto order)
        {
            ClearDetails();
            return;
        }

        _lblOrderHeader.Text = $"{order.PatientName} · {order.ServiceName} (Phiếu: {order.AppointmentCode})";

        bool isCompleted = order.Status == LabOrderStatus.Completed;
        if (isCompleted)
        {
            _lblPaymentWarning.Text = $"Đã trả kết quả lúc {order.RecordedAt:dd/MM/yyyy HH:mm} ({order.PerformedByName}) — Khóa chỉnh sửa theo quy định pháp lý.";
            _lblPaymentWarning.ForeColor = ThemeColors.Success;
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
            var defs = await CurrentAsync(Service(_doctorService).GetLabTestParametersAsync(order.ServiceId, activeOnly: true, cancellationToken: ReadToken));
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
        bool canEdit = !isCompleted && order.IsPaid;
        _gridParams.ReadOnly = !canEdit;
        _txtResultText.ReadOnly = !canEdit;
        _txtResultText.Text = order.ResultText ?? string.Empty;
        _txtFilePath.Text = order.ResultFilePath ?? string.Empty;
        SetPreviewImage(ResolveAttachmentPath(order.ResultFilePath));

        _btnBrowseFile.Enabled = canEdit;
        _btnOpenFile.Enabled = !string.IsNullOrWhiteSpace(order.ResultFilePath);
        _btnSaveResult.Enabled = canEdit;
        _selectedOrder = order;
        _btnAcceptOrder.Enabled = true;
        _btnNotPerformed.Enabled = true;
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
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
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

        var res = await CurrentAsync(Service(_doctorService).SaveParaclinicalResultAsync(
            new SaveParaclinicalResultRequest(
                _session.AccountId,
                _selectedOrder.LabOrderId,
                _txtResultText.Text,
                _txtFilePath.Text,
                itemInputs)));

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
        page.Runner = Runner;
        dlg.Controls.Add(page);
        dlg.ShowDialog(this);
        await page.Lifetime.StopAsync();
        ReadToken.ThrowIfCancellationRequested();
        await BindSelectedOrderCoreAsync();
    }

    private async Task AcceptSelectedOrderAsync()
    {
        if (_doctorService == null || _selectedOrder == null || _session == null) return;
        var res = await CurrentAsync(Service(_doctorService).AcceptLabOrderAsync(_selectedOrder.LabOrderId, _session.AccountId));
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
        string? reason = PromptReason("Xác nhận không thực hiện CLS", "Nhập lý do không thực hiện dịch vụ:");
        if (string.IsNullOrWhiteSpace(reason)) return;

        var res = await CurrentAsync(Service(_doctorService).MarkLabOrderNotPerformedAsync(_selectedOrder.LabOrderId, _session.AccountId, reason));
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadOrdersAsync();
    }

    private static string? PromptReason(string title, string label)
    {
        using var dlg = new Form { Text = title, Width = 420, Height = 175, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var lbl = new Label { Text = label, Left = 14, Top = 14, AutoSize = true };
        var txt = new TextBox { Left = 14, Top = 38, Width = 376 };
        var ok = new Button { Text = "Xác nhận", Left = 224, Top = 78, Width = 80, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Hủy", Left = 310, Top = 78, Width = 80, DialogResult = DialogResult.Cancel };
        dlg.Controls.AddRange([lbl, txt, ok, cancel]);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        return dlg.ShowDialog() == DialogResult.OK ? txt.Text : null;
    }
}
