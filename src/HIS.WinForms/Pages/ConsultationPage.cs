using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages;

public sealed class ConsultationPage : UserControl
{
    private readonly IDoctorService _doctorService;
    private readonly IQueueService _queueService;
    private readonly IVitalSignsService _vitalSignsService;
    private readonly IHospitalCatalogService _catalogService;
    private readonly IDepartmentService _departmentService;
    private readonly IDepartmentHeadService _headService;
    private readonly UserSession _session;

    private IReadOnlyList<DoctorListItemDto> _doctors = [];
    private IReadOnlyList<AdminRoomRow> _rooms = [];
    private IReadOnlyList<AdminServiceRow> _services = [];
    private IReadOnlyList<AdminMedicationRow> _medications = [];
    private IReadOnlyList<DoctorLabOrderDto> _labOrders = [];

    private int _selectedDoctorId;
    private int _selectedDoctorAccountId;
    private int _selectedAppointmentId;
    private bool _isInitializing;
    private bool _suppressQueueSelection;
    private readonly UiDbGate _dbGate = new();
    private readonly List<CreateLabOrderItemDto> _pendingLabs = [];
    private readonly List<CreatePrescriptionItemDto> _pendingRx = [];

    private readonly ComboBox _cboDoctor;
    private readonly ComboBox _cboRoom;
    private readonly DateTimePicker _dtpDate;
    private readonly ComboBox _cboShift;
    private readonly Control _mainTabHost;
    private readonly Action<int> _selectMainTab;
    private readonly Label _lblStatus;

    // Tab 1: Queue & Exam
    private readonly DataGridView _gridQueue;
    private readonly Label _lblPatientBanner;
    private readonly Label _lblVitals;
    private readonly TextBox _txtSymptoms;
    private readonly TextBox _txtClinical;
    private readonly TextBox _txtAllergies;
    private readonly TextBox _txtIcd;
    private readonly TextBox _txtPrimaryDesc;
    private readonly TextBox _txtSecondaryDesc;
    private readonly TextBox _txtConclusion;
    private readonly ComboBox _cboLabService;
    private readonly TextBox _txtLabNote;
    private readonly DataGridView _gridLabPick;
    private readonly ComboBox _cboMed;
    private readonly NumericUpDown _numMedQty;
    private readonly TextBox _txtMedDosage;
    private readonly TextBox _txtRxNote;
    private readonly DataGridView _gridRxPick;
    private readonly Label _lblConclusion;
    private readonly Button _btnHoldForLabs;
    private readonly Button _btnSaveRecord;

    // Tab 2: Labs (1 row = 1 patient/MedicalRecord, Left = LabResultsViewer, Right = Final Diagnosis & Rx)
    private readonly DataGridView _gridLabOrders;
    private readonly LabResultsViewerControl _labResultsViewer;
    private readonly Label _lblPostLabBanner;
    private readonly TextBox _txtPostIcd;
    private readonly TextBox _txtPostPrimary;
    private readonly TextBox _txtPostSecondary;
    private readonly TextBox _txtPostConclusion;
    private readonly ComboBox _cboPostMed;
    private readonly NumericUpDown _numPostQty;
    private readonly TextBox _txtPostDosage;
    private readonly DataGridView _gridPostRx;
    private readonly TextBox _txtPostRxNote;
    private readonly CheckBox _chkPostReplaceRx;
    private readonly Button _btnCompleteAfterLab;
    private readonly List<CreatePrescriptionItemDto> _postRxItems = [];
    private int _selectedLabRecordId;
    private bool _suppressLabSelection;

    public ConsultationPage(
        IDoctorService doctorService,
        IQueueService queueService,
        IVitalSignsService vitalSignsService,
        IHospitalCatalogService catalogService,
        IDepartmentService departmentService,
        IDepartmentHeadService headService,
        UserSession session)
    {
        _doctorService = doctorService;
        _queueService = queueService;
        _vitalSignsService = vitalSignsService;
        _catalogService = catalogService;
        _departmentService = departmentService;
        _headService = headService;
        _session = session;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        ForeColor = ThemeColors.Text;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(6);

        var bodyFont = new Font("Segoe UI", 9.5F, FontStyle.Regular);
        var bodyBoldFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        var tabFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        var headerFont = new Font("Segoe UI", 10F, FontStyle.Bold);
        int headerBarH = Math.Max(30, TextRenderer.MeasureText("Ág", headerFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 10);
        int tabBtnH = Math.Max(32, TextRenderer.MeasureText("Ág", tabFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 12);

        void BindResponsiveHeight(Panel outer, Control inner)
        {
            void Sync()
            {
                if (outer.IsDisposed || inner.IsDisposed || outer.ClientSize.Width <= 200) return;
                int availW = Math.Max(200, outer.ClientSize.Width - outer.Padding.Horizontal);
                var pref = inner.GetPreferredSize(new Size(availW, 0));
                int targetH = Math.Max(34, pref.Height + outer.Padding.Vertical);
                if (outer.Height != targetH)
                {
                    outer.Height = targetH;
                    outer.Parent?.PerformLayout();
                }
            }
            outer.HandleCreated += (_, _) => Sync();
            outer.SizeChanged += (_, _) => Sync();
            outer.VisibleChanged += (_, _) => Sync();
            inner.ControlAdded += (_, _) => Sync();
        }

        Panel CreateSectionBox(string title, Control body, bool fillBody, Image? icon = null, Padding? margin = null, Padding? bodyPadding = null, Control? headerRight = null)
        {
            var box = new Panel
            {
                Dock = fillBody ? DockStyle.Fill : DockStyle.Top,
                BackColor = ThemeColors.PanelBackground,
                Padding = new Padding(2),
                Margin = margin ?? new Padding(0, 0, 0, 6)
            };
            ClassicThemeHelper.AttachPanelBorder(box, ThemeColors.PrimaryBlue, 2);

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = headerRight is not null ? Math.Max(headerBarH, 40) : headerBarH,
                BackColor = ThemeColors.TopNavBackground
            };
            UiHelper.AttachGradientBackground(header, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.PrimaryBlue);

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = (icon is not null ? 2 : 1) + (headerRight is not null ? 1 : 0),
                RowCount = 1,
                BackColor = Color.Transparent,
                Padding = new Padding(8, 0, headerRight is not null ? 6 : 8, 0)
            };
            int colIdx = 0;
            if (icon is not null)
            {
                headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24F));
                headerLayout.Controls.Add(new PictureBox
                {
                    Image = UiHelper.ResizeIcon(icon, 16),
                    SizeMode = PictureBoxSizeMode.CenterImage,
                    Dock = DockStyle.Fill,
                    BackColor = Color.Transparent
                }, colIdx++, 0);
            }
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            headerLayout.Controls.Add(new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                Font = headerFont,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false
            }, colIdx++, 0);
            if (headerRight is not null)
            {
                headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                headerRight.Anchor = AnchorStyles.Right;
                headerLayout.Controls.Add(headerRight, colIdx, 0);
            }
            header.Controls.Add(headerLayout);

            var content = new Panel
            {
                Dock = fillBody ? DockStyle.Fill : DockStyle.Top,
                BackColor = ThemeColors.PanelBackground,
                Padding = bodyPadding ?? new Padding(6)
            };
            body.Dock = fillBody ? DockStyle.Fill : DockStyle.Top;
            content.Controls.Add(body);

            box.Controls.Add(content);
            box.Controls.Add(header);
            if (fillBody) content.BringToFront();
            else
            {
                void SyncBox()
                {
                    if (box.IsDisposed || box.ClientSize.Width <= 80) return;
                    int availW = Math.Max(120, box.ClientSize.Width - box.Padding.Horizontal - content.Padding.Horizontal);
                    if (body is Label lblBody && lblBody.AutoSize)
                    {
                        lblBody.MinimumSize = new Size(availW, Math.Max(68, lblBody.MinimumSize.Height));
                        lblBody.MaximumSize = new Size(availW, 0);
                    }
                    var pref = body.GetPreferredSize(new Size(availW, 0));
                    int contentH = Math.Max(28, pref.Height + content.Padding.Vertical);
                    if (content.Height != contentH) content.Height = contentH;
                    int boxH = header.Height + contentH + box.Padding.Vertical;
                    if (box.Height != boxH)
                    {
                        box.Height = boxH;
                        box.Parent?.PerformLayout();
                    }
                }
                box.HandleCreated += (_, _) => SyncBox();
                box.SizeChanged += (_, _) => SyncBox();
                body.TextChanged += (_, _) => SyncBox();
                body.SizeChanged += (_, _) => SyncBox();
            }
            return box;
        }

        // Flat card without a header bar for use inside sub-tabs to preserve vertical space.
        Panel CreateFramedCard(Control body, Padding? padding = null)
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ThemeColors.PanelBackground,
                Padding = padding ?? new Padding(6),
                Margin = new Padding(0)
            };
            ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);
            body.Dock = DockStyle.Fill;
            card.Controls.Add(body);
            return card;
        }

        // Classic top action toolbar chrome with gradient background and separators.
        Panel CreateActionToolbar(params Control[] items)
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(8, 2, 4, 2),
                Margin = new Padding(0),
                BackColor = ThemeColors.GridHeaderBackground
            };
            UiHelper.AttachGradientBackground(flow, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
            flow.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, flow);
            flow.ControlAdded += (_, e) =>
            {
                if (e.Control is Button btn)
                {
                    UiHelper.StyleCompactToolbarButton(btn, iconSize: 16);
                    btn.Font = bodyBoldFont;
                    btn.Padding = new Padding(7, 0, 7, 0);
                    btn.Margin = new Padding(0, 2, 6, 2);
                    btn.Height = Math.Max(30, TextRenderer.MeasureText("Ág", bodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 10);
                    int tw = TextRenderer.MeasureText(btn.Text, bodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                    int iw = btn.Image is not null ? 22 : 0;
                    btn.Width = tw + iw + btn.Padding.Horizontal + 12;
                }
            };
            flow.Controls.AddRange(items);

            var section = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = 38,
                Padding = new Padding(2),
                Margin = new Padding(0, 0, 0, 6),
                BackColor = ThemeColors.RibbonLight
            };
            ClassicThemeHelper.AttachPanelBorder(section, ThemeColors.PrimaryBlue, 2);
            section.Controls.Add(flow);
            BindResponsiveHeight(section, flow);
            return section;
        }

        Label CreateFieldLabel(string text, bool topAlign = false) => new()
        {
            Text = text,
            AutoSize = true,
            UseMnemonic = false,
            Font = bodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Anchor = topAlign ? (AnchorStyles.Top | AnchorStyles.Left) : AnchorStyles.Left,
            Margin = topAlign ? new Padding(0, 7, 10, 4) : new Padding(0, 4, 10, 4)
        };

        Button CreateFixedClassicButton(string text, ClassicButtonVariant variant, Image? icon = null, int minWidth = 96)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = false,
                Margin = new Padding(0, 2, 0, 2)
            };
            UiHelper.ApplyButtonStyle(btn, variant, icon, height: 32, minWidth: minWidth);
            btn.Font = bodyBoldFont;
            if (icon is not null) btn.Image = UiHelper.ResizeIcon(icon, 16);
            btn.Padding = new Padding(8, 0, 8, 0);
            int tw = TextRenderer.MeasureText(text, bodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            int iw = icon is not null ? 22 : 0;
            btn.Width = Math.Max(minWidth, tw + iw + btn.Padding.Horizontal + 14);
            btn.Height = Math.Max(32, TextRenderer.MeasureText("Ág", bodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 12);
            return btn;
        }

        // Wrap input controls with a 2px PrimaryBlue border, removing the native TextBox/NumericUpDown border.
        Panel WrapInput(Control ctrl, bool multiline = false, int minHeight = 0, int? fixedWidth = null)
        {
            UiHelper.StyleInputControl(ctrl);
            ctrl.Font = bodyFont;

            var tb = ctrl as TextBox;
            var back = tb is { ReadOnly: true } ? ThemeColors.ContentBackground : ThemeColors.PanelBackground;

            var wrap = new Panel
            {
                BackColor = back,
                Padding = tb is not null ? new Padding(6, 5, 6, 5) : new Padding(3),
                Margin = new Padding(0, 2, 0, 2),
                Dock = fixedWidth.HasValue ? DockStyle.None : (multiline ? DockStyle.Fill : DockStyle.Top),
                AutoSize = false
            };
            ClassicThemeHelper.AttachPanelBorder(wrap, ThemeColors.PrimaryBlue, 2);

            if (tb is not null)
            {
                tb.BorderStyle = BorderStyle.None;
                tb.BackColor = back;
                tb.Dock = DockStyle.Fill;
                tb.Margin = new Padding(0);
                if (multiline)
                {
                    tb.ScrollBars = ScrollBars.Vertical;
                    int mh = Math.Max(68, minHeight);
                    wrap.MinimumSize = new Size(100, mh);
                    wrap.Height = mh;
                }
                else
                {
                    wrap.Height = tb.PreferredHeight + wrap.Padding.Vertical;
                }
            }
            else
            {
                if (ctrl is NumericUpDown nud)
                {
                    nud.BorderStyle = BorderStyle.None;
                    nud.BackColor = back;
                }
                ctrl.Dock = DockStyle.Fill;
                ctrl.Margin = new Padding(0);
                int ctrlH = Math.Max(ctrl.Height, ctrl.PreferredSize.Height);
                wrap.Height = Math.Max(30, ctrlH + wrap.Padding.Vertical);
            }

            if (fixedWidth.HasValue)
                wrap.Width = fixedWidth.Value;

            wrap.Controls.Add(ctrl);
            return wrap;
        }

        FlowLayoutPanel CreateFilterPair(string label, Control input, int inputWidth)
        {
            var pair = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 1, 14, 1),
                Padding = new Padding(0)
            };
            var lbl = CreateFieldLabel(label);
            lbl.Margin = new Padding(0, 7, 6, 3);
            var wrapped = WrapInput(input, fixedWidth: inputWidth);
            wrapped.Margin = new Padding(0, 2, 0, 2);
            pair.Controls.Add(lbl);
            pair.Controls.Add(wrapped);
            return pair;
        }

        // Classic tab strip with 16px icons and a 2px PrimaryBlue bottom indicator.
        (TableLayoutPanel Container, Action<int> SelectTab) CreateTabStrip(params (string Title, Image? Icon, Control Content)[] items)
        {
            var container = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = ThemeColors.ContentBackground,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            container.RowStyles.Add(new RowStyle(SizeType.Absolute, 2F));
            container.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var strip = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = ThemeColors.ContentBackground,
                Margin = new Padding(0),
                Padding = new Padding(0, 1, 0, 0)
            };

            var connector = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ThemeColors.PrimaryBlue,
                Margin = new Padding(0)
            };

            var host = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ThemeColors.ContentBackground,
                Padding = new Padding(0, 5, 0, 0),
                Margin = new Padding(0)
            };

            var buttons = new Button[items.Length];
            var pages = new Control[items.Length];
            var icons = new Image?[items.Length];
            var hovered = new bool[items.Length];
            int activeIdx = 0;

            void Switch(int index)
            {
                if (index < 0 || index >= items.Length) return;
                activeIdx = index;
                for (int i = 0; i < items.Length; i++)
                {
                    pages[i].Visible = i == index;
                    if (i == index) pages[i].BringToFront();
                    buttons[i].Invalidate();
                }
            }

            void SizeTabButton(Button btn, Image? img)
            {
                using var g = btn.IsHandleCreated ? btn.CreateGraphics() : null;
                int textW = g is not null
                    ? TextRenderer.MeasureText(g, btn.Text, tabFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width
                    : TextRenderer.MeasureText(btn.Text, tabFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                int iconW = img is not null ? img.Width + 7 : 0;
                btn.Width = textW + iconW + 24;
            }

            for (int i = 0; i < items.Length; i++)
            {
                int idx = i;
                var (title, icon, content) = items[i];
                icons[i] = icon is not null ? UiHelper.ResizeIcon(icon, 16) : null;

                var btn = new Button
                {
                    Text = title,
                    Font = tabFont,
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    UseMnemonic = false,
                    Height = tabBtnH,
                    Margin = new Padding(i == 0 ? 0 : 4, 0, 0, 0),
                    Padding = new Padding(0),
                    TabStop = true
                };
                btn.FlatAppearance.BorderSize = 0;
                SizeTabButton(btn, icons[idx]);
                btn.HandleCreated += (_, _) => SizeTabButton(btn, icons[idx]);
                btn.MouseEnter += (_, _) => { hovered[idx] = true; btn.Invalidate(); };
                btn.MouseLeave += (_, _) => { hovered[idx] = false; btn.Invalidate(); };
                btn.Click += (_, _) => Switch(idx);
                btn.Paint += (_, e) =>
                {
                    bool selected = idx == activeIdx;
                    var rect = btn.ClientRectangle;
                    if (selected)
                    {
                        ThemeColors.PaintVerticalGradient(e.Graphics, rect, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom);
                    }
                    else
                    {
                        using var fill = new SolidBrush(hovered[idx] ? ThemeColors.SoftBlueSurface : ThemeColors.GridHeaderBackground);
                        e.Graphics.FillRectangle(fill, rect);
                    }

                    using (var pen = new Pen(selected ? ThemeColors.DarkBlue : ThemeColors.PrimaryBlue, selected ? 2 : 1))
                    {
                        e.Graphics.DrawRectangle(pen, 0, 0, rect.Width - 1, rect.Height - 1);
                    }

                    int x = 10;
                    if (icons[idx] is Image img)
                    {
                        e.Graphics.DrawImage(img, x, (rect.Height - img.Height) / 2, img.Width, img.Height);
                        x += img.Width + 7;
                    }
                    var textRect = new Rectangle(x, 0, Math.Max(1, rect.Width - x - 8), rect.Height);
                    TextRenderer.DrawText(
                        e.Graphics,
                        btn.Text,
                        tabFont,
                        textRect,
                        selected ? Color.White : ThemeColors.DarkBlue,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                };

                buttons[i] = btn;
                strip.Controls.Add(btn);

                content.Dock = DockStyle.Fill;
                content.Visible = false;
                pages[i] = content;
                host.Controls.Add(content);
            }

            strip.SizeChanged += (_, _) => container.PerformLayout();
            container.Controls.Add(strip, 0, 0);
            container.Controls.Add(connector, 0, 1);
            container.Controls.Add(host, 0, 2);

            Switch(0);
            return (container, Switch);
        }

        void ConfigureClassicGrid(DataGridView grid)
        {
            DataGridViewHelper.ConfigureGrid(grid, readOnly: true, rowHeight: 30, headerHeight: 34);
            grid.ColumnHeadersDefaultCellStyle.Font = bodyBoldFont;
            grid.DefaultCellStyle.Font = bodyFont;
            grid.AlternatingRowsDefaultCellStyle.Font = bodyFont;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            grid.AlternatingRowsDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        }

        // Top action toolbar
        var btnRefresh = new Button { Text = "Làm mới", Image = AppIcons.Act_Refresh };
        var btnCallNext = new Button { Text = "Gọi BN tiếp theo", Image = AppIcons.Side_Appointments };
        var btnStartExam = new Button { Text = "Bắt đầu khám", Image = AppIcons.Act_Approve };
        var btnPatientHistory = new Button { Text = "Lịch sử khám & nội trú", Image = AppIcons.Act_View, UseMnemonic = false };

        btnRefresh.Click += async (_, _) => await RefreshAllTabsAsync();
        btnCallNext.Click += async (_, _) => await OnCallNextAsync();
        btnStartExam.Click += async (_, _) => await OnStartExamAsync();
        btnPatientHistory.Click += async (_, _) => await OnOpenPatientHistoryAsync();

        var actionBar = CreateActionToolbar(btnRefresh, btnCallNext, btnStartExam, btnPatientHistory);

        // Filter bar
        _cboDoctor = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Enabled = _session.IsAdmin || _session.IsDepartmentHead
        };
        _cboDoctor.SelectedIndexChanged += async (_, _) =>
        {
            if (_isInitializing) return;
            if (_cboDoctor.SelectedItem is DoctorListItemDto d)
            {
                _selectedDoctorId = d.Id;
                _selectedDoctorAccountId = d.AccountId > 0 ? d.AccountId : _session.AccountId;
                await RefreshAllTabsAsync();
            }
        };

        _cboRoom = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _dtpDate = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Today };
        _cboShift = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cboShift.Items.AddRange(["Cả ngày", "Ca Sáng", "Ca Chiều"]);
        _cboShift.SelectedIndex = 0;

        var filterFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(8, 3, 6, 3),
            Margin = new Padding(0)
        };
        filterFlow.Controls.Add(new PictureBox
        {
            Image = UiHelper.ResizeIcon(AppIcons.Act_Filter, 16),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Width = 22,
            Height = 32,
            Margin = new Padding(0, 2, 4, 2),
            BackColor = Color.Transparent
        });
        filterFlow.Controls.Add(CreateFilterPair("Bác sĩ:", _cboDoctor, 290));
        filterFlow.Controls.Add(CreateFilterPair("Phòng:", _cboRoom, 120));
        filterFlow.Controls.Add(CreateFilterPair("Ngày:", _dtpDate, 145));
        filterFlow.Controls.Add(CreateFilterPair("Ca:", _cboShift, 122));

        var filterBar = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 44,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(filterBar, ThemeColors.PrimaryBlue, 2);
        filterBar.Controls.Add(filterFlow);
        BindResponsiveHeight(filterBar, filterFlow);

        // Tab 0: Consultation and queue
        var tabConsult = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Padding = new Padding(0)
        };

        var splitConsult = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 8,
            BackColor = ThemeColors.ContentBackground
        };
        bool splitInitialized = false;
        void ApplySafeSplitter()
        {
            if (splitInitialized || splitConsult.Width <= 420 + 500 + splitConsult.SplitterWidth) return;
            splitConsult.Panel1MinSize = 400;
            splitConsult.Panel2MinSize = 480;
            splitConsult.SplitterDistance = Math.Clamp((int)(splitConsult.Width * 0.36), 440, 560);
            splitInitialized = true;
        }
        splitConsult.HandleCreated += (_, _) => ApplySafeSplitter();
        splitConsult.SizeChanged += (_, _) => ApplySafeSplitter();

        // Left column: Queue and vitals
        var leftStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0)
        };
        leftStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        leftStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        leftStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _gridQueue = new DataGridView { Dock = DockStyle.Fill };
        ConfigureClassicGrid(_gridQueue);
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STT", FillWeight = 46, MinimumWidth = 50, SortMode = DataGridViewColumnSortMode.NotSortable });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 96, MinimumWidth = 96, SortMode = DataGridViewColumnSortMode.NotSortable });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 128, MinimumWidth = 110, SortMode = DataGridViewColumnSortMode.NotSortable });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ưu tiên", FillWeight = 82, MinimumWidth = 82, SortMode = DataGridViewColumnSortMode.NotSortable });
        _gridQueue.SelectionChanged += async (_, _) => await OnQueueSelectedAsync();
        _gridQueue.CellClick += async (_, _) => await OnQueueSelectedAsync();

        var queueCard = CreateSectionBox("Hàng đợi khám bệnh", DataGridViewHelper.CreateBlueGridFrame(_gridQueue), fillBody: true, icon: AppIcons.Side_Appointments, margin: new Padding(0, 0, 0, 6));

        _lblVitals = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            MinimumSize = new Size(0, 68),
            Font = bodyFont,
            ForeColor = ThemeColors.Text,
            BackColor = ThemeColors.SoftBlueSurface,
            Padding = new Padding(8, 6, 8, 6),
            Text = "Chọn bệnh nhân trong hàng đợi để xem chỉ số sinh hiệu.",
            UseMnemonic = false
        };
        ClassicThemeHelper.AttachPanelBorder(_lblVitals, ThemeColors.PrimaryBlue, 1);
        var vitalsCard = CreateSectionBox("Sinh hiệu & Chỉ số ban đầu", _lblVitals, fillBody: false, icon: AppIcons.Kpi_Patients, margin: new Padding(0), bodyPadding: new Padding(6));

        leftStack.Controls.Add(queueCard, 0, 0);
        leftStack.Controls.Add(vitalsCard, 0, 1);
        splitConsult.Panel1.Controls.Add(leftStack);

        // Right column: Patient banner, sub-tabs, and save bar
        var rightWorkspace = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0)
        };
        rightWorkspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rightWorkspace.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightWorkspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rightWorkspace.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Single-line patient banner
        var patientBanner = new Panel
        {
            Dock = DockStyle.Top,
            Height = Math.Max(36, TextRenderer.MeasureText("Ág", bodyBoldFont).Height + 14),
            Padding = new Padding(10, 4, 10, 4),
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(patientBanner, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);
        ClassicThemeHelper.AttachPanelBorder(patientBanner, ThemeColors.PrimaryBlue, 2);
        var bannerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26F));
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        bannerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        bannerLayout.Controls.Add(new PictureBox
        {
            Image = UiHelper.ResizeIcon(AppIcons.Side_Staff, 18),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        _lblPatientBanner = new Label
        {
            Dock = DockStyle.Fill,
            Font = bodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = "Chưa chọn bệnh nhân — Vui lòng chọn bệnh nhân từ hàng đợi bên trái.",
            UseMnemonic = false
        };
        bannerLayout.Controls.Add(_lblPatientBanner, 1, 0);
        patientBanner.Controls.Add(bannerLayout);

        Panel CreateScrollFormHost(TableLayoutPanel form)
        {
            var host = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = ThemeColors.PanelBackground,
                Padding = new Padding(12, 10, 12, 8)
            };
            form.Dock = DockStyle.Top;
            form.AutoSize = true;
            form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            form.BackColor = ThemeColors.PanelBackground;
            host.Controls.Add(form);
            return host;
        }

        // Sub-tab 1: Clinical exam (AutoSize label column prevents wrapping)
        var clinicalForm = new TableLayoutPanel { ColumnCount = 2, RowCount = 3, Margin = new Padding(0) };
        clinicalForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        clinicalForm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        for (int r = 0; r < 3; r++) clinicalForm.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtSymptoms = new TextBox { Multiline = true, PlaceholderText = "Triệu chứng cơ năng, lý do đến khám..." };
        _txtClinical = new TextBox { Multiline = true, PlaceholderText = "Kết quả khám thực thể, tim phổi, bụng..." };
        _txtAllergies = new TextBox { PlaceholderText = "Tiền sử dị ứng thuốc / thức ăn (nếu có)..." };

        var symptomsWrap = WrapInput(_txtSymptoms, multiline: true, minHeight: 80);
        symptomsWrap.Margin = new Padding(0, 3, 4, 10);
        var clinicalWrap = WrapInput(_txtClinical, multiline: true, minHeight: 80);
        clinicalWrap.Margin = new Padding(0, 3, 4, 10);
        var allergiesWrap = WrapInput(_txtAllergies);
        allergiesWrap.Margin = new Padding(0, 3, 4, 4);

        clinicalForm.Controls.Add(CreateFieldLabel("Triệu chứng *:", topAlign: true), 0, 0);
        clinicalForm.Controls.Add(symptomsWrap, 1, 0);
        clinicalForm.Controls.Add(CreateFieldLabel("Khám lâm sàng:", topAlign: true), 0, 1);
        clinicalForm.Controls.Add(clinicalWrap, 1, 1);
        clinicalForm.Controls.Add(CreateFieldLabel("Tiền sử dị ứng:"), 0, 2);
        clinicalForm.Controls.Add(allergiesWrap, 1, 2);

        var clinicalCard = CreateFramedCard(CreateScrollFormHost(clinicalForm), new Padding(2));

        // Sub-tab 2: Diagnosis
        var diagForm = new TableLayoutPanel { ColumnCount = 4, RowCount = 3, Margin = new Padding(0) };
        diagForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        diagForm.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130F));
        diagForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        diagForm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        for (int r = 0; r < 3; r++) diagForm.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtIcd = new TextBox { PlaceholderText = "VD: J06.9" };
        _txtPrimaryDesc = new TextBox { PlaceholderText = "Chẩn đoán chính..." };
        _txtSecondaryDesc = new TextBox { PlaceholderText = "Chẩn đoán phụ / Bệnh kèm theo..." };
        _txtConclusion = new TextBox { Multiline = true, PlaceholderText = "Kết luận cuối cùng & Hướng xử trí..." };

        var icdWrap = WrapInput(_txtIcd);
        icdWrap.Margin = new Padding(0, 3, 6, 10);
        var primaryLabel = CreateFieldLabel("Chẩn đoán chính:");
        primaryLabel.Margin = new Padding(12, 4, 8, 4);
        var primaryWrap = WrapInput(_txtPrimaryDesc);
        primaryWrap.Margin = new Padding(0, 3, 4, 10);
        var secondaryWrap = WrapInput(_txtSecondaryDesc);
        secondaryWrap.Margin = new Padding(0, 3, 4, 10);
        var conclusionWrap = WrapInput(_txtConclusion, multiline: true, minHeight: 96);
        conclusionWrap.Margin = new Padding(0, 3, 4, 4);

        diagForm.Controls.Add(CreateFieldLabel("Mã ICD-10:"), 0, 0);
        diagForm.Controls.Add(icdWrap, 1, 0);
        diagForm.Controls.Add(primaryLabel, 2, 0);
        diagForm.Controls.Add(primaryWrap, 3, 0);
        diagForm.Controls.Add(CreateFieldLabel("Chẩn đoán phụ:"), 0, 1);
        diagForm.Controls.Add(secondaryWrap, 1, 1);
        diagForm.SetColumnSpan(secondaryWrap, 3);
        diagForm.Controls.Add(CreateFieldLabel("Kết luận / Xử trí:", topAlign: true), 0, 2);
        diagForm.Controls.Add(conclusionWrap, 1, 2);
        diagForm.SetColumnSpan(conclusionWrap, 3);

        var diagCard = CreateFramedCard(CreateScrollFormHost(diagForm), new Padding(2));

        // Sub-tab 3: Paraclinical orders
        var labBody = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8, 6, 8, 8),
            BackColor = ThemeColors.PanelBackground
        };
        labBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        labBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        labBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var labPicker = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 2,
            BackColor = ThemeColors.PanelBackground,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0)
        };
        labPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        labPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        labPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        labPicker.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        labPicker.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _cboLabService = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _txtLabNote = new TextBox { PlaceholderText = "Ghi chú chỉ định CLS..." };
        var btnAddLab = CreateFixedClassicButton("Chỉ định", ClassicButtonVariant.Primary, AppIcons.Act_Add, 110);
        btnAddLab.Anchor = AnchorStyles.Right;
        btnAddLab.Margin = new Padding(10, 2, 0, 2);
        btnAddLab.Click += (_, _) => OnAddLabOrder();

        var labSvcWrap = WrapInput(_cboLabService);
        labSvcWrap.Margin = new Padding(0, 2, 4, 6);
        var labNoteWrap = WrapInput(_txtLabNote);
        labNoteWrap.Margin = new Padding(0, 2, 0, 2);

        labPicker.Controls.Add(CreateFieldLabel("Dịch vụ CLS:"), 0, 0);
        labPicker.Controls.Add(labSvcWrap, 1, 0);
        labPicker.Controls.Add(btnAddLab, 2, 0);
        labPicker.Controls.Add(CreateFieldLabel("Ghi chú:"), 0, 1);
        labPicker.Controls.Add(labNoteWrap, 1, 1);
        labPicker.SetColumnSpan(labNoteWrap, 2);

        _gridLabPick = new DataGridView { Dock = DockStyle.Fill, MinimumSize = new Size(0, 90) };
        ConfigureClassicGrid(_gridLabPick);
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dịch vụ CLS", FillWeight = 120, MinimumWidth = 110 });
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đơn giá", FillWeight = 78, MinimumWidth = 88 });
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ghi chú", FillWeight = 90, MinimumWidth = 80 });

        labBody.Controls.Add(labPicker, 0, 0);
        labBody.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_gridLabPick), 0, 1);
        var labCard = CreateFramedCard(labBody, new Padding(2));

        // Sub-tab 4: Prescription
        var rxBody = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8, 6, 8, 8),
            BackColor = ThemeColors.PanelBackground
        };
        rxBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rxBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rxBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var rxPicker = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 5,
            RowCount = 3,
            BackColor = ThemeColors.PanelBackground,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0)
        };
        rxPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rxPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104F));
        rxPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int r = 0; r < 3; r++) rxPicker.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _cboMed = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _numMedQty = new NumericUpDown { Minimum = 1, Maximum = 999, Value = 10 };
        _txtMedDosage = new TextBox { PlaceholderText = "VD: Sáng 1 viên, Chiều 1 viên sau ăn..." };
        _txtRxNote = new TextBox { PlaceholderText = "Lời dặn chung của đơn thuốc..." };

        var btnAddRx = CreateFixedClassicButton("Thêm", ClassicButtonVariant.Success, AppIcons.Act_Add, 92);
        btnAddRx.Anchor = AnchorStyles.Right;
        btnAddRx.Margin = new Padding(10, 2, 0, 2);
        btnAddRx.Click += (_, _) => OnAddPrescriptionItem();

        var medWrap = WrapInput(_cboMed);
        medWrap.Margin = new Padding(0, 2, 6, 6);
        var qtyLabel = CreateFieldLabel("SL:");
        qtyLabel.Margin = new Padding(10, 4, 6, 4);
        var qtyWrap = WrapInput(_numMedQty);
        qtyWrap.Margin = new Padding(0, 2, 4, 6);
        var dosageWrap = WrapInput(_txtMedDosage);
        dosageWrap.Margin = new Padding(0, 2, 0, 6);
        var rxNoteWrap = WrapInput(_txtRxNote);
        rxNoteWrap.Margin = new Padding(0, 2, 0, 2);

        rxPicker.Controls.Add(CreateFieldLabel("Thuốc:"), 0, 0);
        rxPicker.Controls.Add(medWrap, 1, 0);
        rxPicker.Controls.Add(qtyLabel, 2, 0);
        rxPicker.Controls.Add(qtyWrap, 3, 0);
        rxPicker.Controls.Add(btnAddRx, 4, 0);
        rxPicker.Controls.Add(CreateFieldLabel("Liều dùng:"), 0, 1);
        rxPicker.Controls.Add(dosageWrap, 1, 1);
        rxPicker.SetColumnSpan(dosageWrap, 4);
        rxPicker.Controls.Add(CreateFieldLabel("Lời dặn:"), 0, 2);
        rxPicker.Controls.Add(rxNoteWrap, 1, 2);
        rxPicker.SetColumnSpan(rxNoteWrap, 4);

        _gridRxPick = new DataGridView { Dock = DockStyle.Fill, MinimumSize = new Size(0, 90) };
        ConfigureClassicGrid(_gridRxPick);
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thuốc", FillWeight = 120, MinimumWidth = 110 });
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SL", FillWeight = 40, MinimumWidth = 44 });
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Liều dùng", FillWeight = 105, MinimumWidth = 96 });

        rxBody.Controls.Add(rxPicker, 0, 0);
        rxBody.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_gridRxPick), 0, 1);
        var rxCard = CreateFramedCard(rxBody, new Padding(2));

        var (workTabStrip, _) = CreateTabStrip(
            ("1. Khám lâm sàng", AppIcons.Act_Edit, clinicalCard),
            ("2. Chẩn đoán", AppIcons.Act_Search, diagCard),
            ("3. Chỉ định CLS", AppIcons.Side_Services, labCard),
            ("4. Kê đơn thuốc", AppIcons.Side_Medications, rxCard));
        workTabStrip.Margin = new Padding(0, 0, 0, 6);

        // Bottom save action bar
        var bottomActionPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(10, 6, 10, 6),
            Margin = new Padding(0)
        };
        bottomActionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        bottomActionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottomActionPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ClassicThemeHelper.AttachPanelBorder(bottomActionPanel, ThemeColors.PrimaryBlue, 2);

        _lblConclusion = new Label
        {
            Dock = DockStyle.Fill,
            Font = bodyBoldFont,
            ForeColor = ThemeColors.MutedText,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = "Sẵn sàng lập bệnh án.",
            Margin = new Padding(0, 0, 10, 0),
            UseMnemonic = false
        };
        var saveBtnFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Anchor = AnchorStyles.Right,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        _btnHoldForLabs = CreateFixedClassicButton("Chờ KQ CLS", ClassicButtonVariant.Warning, AppIcons.Status_Warning, 130);
        _btnHoldForLabs.Margin = new Padding(0, 1, 8, 1);
        _btnHoldForLabs.Click += async (_, _) => await OnSaveMedicalRecordAsync(holdForLabs: true);

        _btnSaveRecord = CreateFixedClassicButton("Lưu & Hoàn tất", ClassicButtonVariant.Success, AppIcons.Act_Save, 155);
        _btnSaveRecord.Margin = new Padding(0, 1, 0, 1);
        _btnSaveRecord.Click += async (_, _) => await OnSaveMedicalRecordAsync(holdForLabs: false);

        saveBtnFlow.Controls.AddRange([_btnHoldForLabs, _btnSaveRecord]);
        bottomActionPanel.Controls.Add(_lblConclusion, 0, 0);
        bottomActionPanel.Controls.Add(saveBtnFlow, 1, 0);

        rightWorkspace.Controls.Add(patientBanner, 0, 0);
        rightWorkspace.Controls.Add(workTabStrip, 0, 1);
        rightWorkspace.Controls.Add(bottomActionPanel, 0, 2);
        splitConsult.Panel2.Controls.Add(rightWorkspace);

        tabConsult.Controls.Add(splitConsult);

        // Tab 1: Paraclinical orders and results (master-detail)
        var tabLabs = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Padding = new Padding(0)
        };

        Button CreateHeaderActionButton(string text, Image? icon)
        {
            var font = new Font("Segoe UI", 8.75F, FontStyle.Bold);
            int bh = Math.Max(28, TextRenderer.MeasureText("Ág", font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 10);
            var btn = new Button
            {
                Text = text,
                AutoSize = false,
                Font = font,
                ForeColor = ThemeColors.DarkBlue,
                BackColor = ThemeColors.RibbonLight,
                FlatStyle = FlatStyle.Flat,
                Image = icon is not null ? UiHelper.ResizeIcon(icon, 15) : null,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                UseMnemonic = false,
                Margin = new Padding(6, 0, 0, 0),
                Padding = new Padding(6, 0, 6, 0),
                Height = bh
            };
            btn.FlatAppearance.BorderColor = ThemeColors.DarkBlue;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = ThemeColors.PanelBackground;
            int tw = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            btn.Width = tw + (icon is not null ? 38 : 20);
            return btn;
        }

        // Place action buttons in the section header to save vertical space.
        var btnLabRefresh = CreateHeaderActionButton("Làm mới KQ", AppIcons.Act_Refresh);
        var btnPrintSlip = CreateHeaderActionButton("In phiếu chỉ định", AppIcons.Act_Export);
        btnLabRefresh.Click += async (_, _) => await RefreshAllTabsAsync();
        btnPrintSlip.Click += (_, _) => OnPrintLabSlip();

        var labHeaderActions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        labHeaderActions.Controls.Add(btnLabRefresh);
        labHeaderActions.Controls.Add(btnPrintSlip);

        var splitMasterDetail = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
            BackColor = ThemeColors.ContentBackground
        };
        bool labMasterSized = false;
        void ApplyMasterSplitter()
        {
            int h = splitMasterDetail.Height;
            if (h < 220) return;
            int min1 = Math.Min(110, h / 3);
            int min2 = Math.Min(160, h / 2);
            if (min1 + min2 + splitMasterDetail.SplitterWidth >= h) return;
            if (!labMasterSized)
            {
                labMasterSized = true;
                splitMasterDetail.Panel1MinSize = min1;
                splitMasterDetail.Panel2MinSize = min2;
                int target = Math.Clamp((int)(h * 0.28), 138, 162);
                splitMasterDetail.SplitterDistance = Math.Clamp(target, min1, h - min2 - splitMasterDetail.SplitterWidth);
            }
            else if (splitMasterDetail.SplitterDistance > h - min2 - splitMasterDetail.SplitterWidth)
            {
                splitMasterDetail.SplitterDistance = Math.Max(min1, h - min2 - splitMasterDetail.SplitterWidth);
            }
        }
        splitMasterDetail.SizeChanged += (_, _) => ApplyMasterSplitter();

        _gridLabOrders = new DataGridView { Dock = DockStyle.Fill };
        ConfigureClassicGrid(_gridLabOrders);
        var colCenter = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter };
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 125, MinimumWidth = 195 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 95, MinimumWidth = 120 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Số XN", FillWeight = 36, MinimumWidth = 54, DefaultCellStyle = colCenter });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đã có KQ", FillWeight = 46, MinimumWidth = 72, DefaultCellStyle = colCenter });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dịch vụ chỉ định", FillWeight = 160, MinimumWidth = 160 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái ca", FillWeight = 95, MinimumWidth = 148, DefaultCellStyle = colCenter });
        _gridLabOrders.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 5 || e.CellStyle == null) return;
            var text = e.Value?.ToString() ?? string.Empty;
            if (text.StartsWith("Đủ KQ", StringComparison.Ordinal))
            {
                e.CellStyle.ForeColor = ThemeColors.Success;
                e.CellStyle.Font = bodyBoldFont;
            }
            else if (text.StartsWith("Đang chờ", StringComparison.Ordinal))
            {
                e.CellStyle.ForeColor = ThemeColors.Warning;
                e.CellStyle.Font = bodyBoldFont;
            }
        };
        _gridLabOrders.SelectionChanged += async (_, _) => await OnLabCaseSelectedAsync();
        var labGridSection = CreateSectionBox("Danh sách ca chỉ định cận lâm sàng & Kết quả", DataGridViewHelper.CreateBlueGridFrame(_gridLabOrders), fillBody: true, icon: AppIcons.Side_Services, margin: new Padding(0), headerRight: labHeaderActions);
        splitMasterDetail.Panel1.Controls.Add(labGridSection);

        var splitLeftRight = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6,
            BackColor = ThemeColors.ContentBackground
        };
        bool labLrUserDragged = false;
        bool labLrApplying = false;
        splitLeftRight.SplitterMoved += (_, _) => { if (!labLrApplying) labLrUserDragged = true; };
        void ApplyLeftRightSplitter()
        {
            int w = splitLeftRight.Width;
            if (w < 680) return;
            int min1 = 300;
            int min2 = 360;
            int maxDist = w - min2 - splitLeftRight.SplitterWidth;
            if (maxDist < min1) return;
            labLrApplying = true;
            try
            {
                splitLeftRight.Panel1MinSize = 0;
                splitLeftRight.Panel2MinSize = 0;
                int desired = labLrUserDragged
                    ? Math.Clamp(splitLeftRight.SplitterDistance, min1, maxDist)
                    : Math.Clamp((int)(w * 0.43), min1, Math.Min(maxDist, 580));
                splitLeftRight.SplitterDistance = desired;
            }
            finally
            {
                labLrApplying = false;
            }
        }
        splitLeftRight.SizeChanged += (_, _) => ApplyLeftRightSplitter();

        _labResultsViewer = new LabResultsViewerControl { BackColor = ThemeColors.PanelBackground };
        var labResultsSection = CreateSectionBox("Kết quả cận lâm sàng", _labResultsViewer, fillBody: true, icon: AppIcons.Side_Services, margin: new Padding(0), bodyPadding: new Padding(2));
        splitLeftRight.Panel1.Controls.Add(labResultsSection);

        var pnlPostRight = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground, Padding = new Padding(8, 5, 8, 5) };

        var bannerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 26,
            BackColor = ThemeColors.StatusBarLight,
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(0)
        };
        ClassicThemeHelper.AttachPanelBorder(bannerPanel, ThemeColors.GridBorder, 1);
        _lblPostLabBanner = new Label
        {
            Text = "Chưa chọn ca chỉ định CLS",
            Dock = DockStyle.Fill,
            Font = bodyBoldFont,
            ForeColor = ThemeColors.MutedText,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };
        bannerPanel.Controls.Add(_lblPostLabBanner);

        // Pin finalize action bar to the bottom so it remains visible on shorter viewports.
        var postActionBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 42,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(0, 6, 0, 0)
        };
        postActionBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.GridBorder);
            e.Graphics.DrawLine(pen, 0, 1, postActionBar.Width, 1);
        };
        _chkPostReplaceRx = new CheckBox
        {
            Text = "Cập nhật thay đơn cũ",
            Checked = true,
            AutoSize = true,
            Font = bodyFont,
            ForeColor = ThemeColors.Text,
            Dock = DockStyle.Left,
            Padding = new Padding(0, 2, 0, 0),
            UseMnemonic = false
        };
        _btnCompleteAfterLab = CreateFixedClassicButton("Hoàn tất & Chốt ca khám", ClassicButtonVariant.Success, AppIcons.Act_Approve, 210);
        _btnCompleteAfterLab.Dock = DockStyle.Right;
        _btnCompleteAfterLab.Margin = new Padding(0);
        _btnCompleteAfterLab.Click += async (_, _) => await OnCompleteAfterLabsAsync();
        postActionBar.Controls.Add(_chkPostReplaceRx);
        postActionBar.Controls.Add(_btnCompleteAfterLab);

        // Scrollable host keeps the prescription grid at least 96px tall on short viewports.
        var pnlPostScroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };

        var postBody = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(0, 4, 2, 4),
            Margin = new Padding(0)
        };
        postBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        postBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        postBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        postBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        postBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        postBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Reuse WrapInput and CreateFieldLabel from Tab 0 for consistent borders and spacing.
        var postDiag = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, 4),
            Padding = new Padding(0)
        };
        postDiag.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        postDiag.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
        postDiag.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        postDiag.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64F));
        postDiag.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        postDiag.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtPostIcd = new TextBox { PlaceholderText = "VD: J06.9" };
        _txtPostPrimary = new TextBox { PlaceholderText = "Chẩn đoán chính..." };
        _txtPostSecondary = new TextBox { PlaceholderText = "Bệnh kèm theo..." };
        _txtPostConclusion = new TextBox { PlaceholderText = "Kết luận, hướng xử trí..." };

        var postIcdWrap = WrapInput(_txtPostIcd);
        postIcdWrap.Margin = new Padding(0, 2, 10, 4);
        var postPriWrap = WrapInput(_txtPostPrimary);
        postPriWrap.Margin = new Padding(0, 2, 0, 4);
        var postSecWrap = WrapInput(_txtPostSecondary);
        postSecWrap.Margin = new Padding(0, 2, 10, 2);
        var postConWrap = WrapInput(_txtPostConclusion);
        postConWrap.Margin = new Padding(0, 2, 0, 2);

        postDiag.Controls.Add(CreateFieldLabel("ICD-10 *:"), 0, 0);
        postDiag.Controls.Add(postIcdWrap, 1, 0);
        postDiag.Controls.Add(CreateFieldLabel("CĐ chính *:"), 2, 0);
        postDiag.Controls.Add(postPriWrap, 3, 0);
        postDiag.Controls.Add(CreateFieldLabel("CĐ phụ:"), 0, 1);
        postDiag.Controls.Add(postSecWrap, 1, 1);
        postDiag.Controls.Add(CreateFieldLabel("Kết luận:"), 2, 1);
        postDiag.Controls.Add(postConWrap, 3, 1);
        postBody.Controls.Add(postDiag, 0, 0);

        var postRxHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 2, 0, 2),
            Padding = new Padding(0)
        };
        postRxHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        postRxHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        postRxHeader.Controls.Add(new Label
        {
            Text = "Đơn thuốc sau CLS",
            AutoSize = true,
            Font = bodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(0),
            UseMnemonic = false
        }, 0, 0);
        postRxHeader.Controls.Add(new Label
        {
            Text = "(Tự nạp đơn sơ bộ · nháy đúp dòng để xóa)",
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Italic),
            ForeColor = ThemeColors.MutedText,
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = new Padding(8, 0, 0, 0),
            UseMnemonic = false
        }, 1, 0);
        postBody.Controls.Add(postRxHeader, 0, 1);

        var postRxBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 4),
            Padding = new Padding(0)
        };
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84F));
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _cboPostMed = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cboPostMed.SizeChanged += (_, _) => _cboPostMed.Invalidate();
        _numPostQty = new NumericUpDown { Minimum = 1, Maximum = 999, Value = 10 };
        _txtPostDosage = new TextBox { PlaceholderText = "Liều dùng (VD: Sáng 1v, Chiều 1v)..." };

        var postMedWrap = WrapInput(_cboPostMed);
        postMedWrap.Margin = new Padding(0, 2, 6, 2);
        var postQtyWrap = WrapInput(_numPostQty);
        postQtyWrap.Margin = new Padding(0, 2, 6, 2);
        var postDosageWrap = WrapInput(_txtPostDosage);
        postDosageWrap.Margin = new Padding(0, 2, 6, 2);
        var btnPostAddRx = CreateFixedClassicButton("Thêm", ClassicButtonVariant.Success, AppIcons.Act_Add, 84);
        btnPostAddRx.Anchor = AnchorStyles.Right;
        btnPostAddRx.Margin = new Padding(0, 1, 0, 1);
        btnPostAddRx.Click += (_, _) => OnAddPostPrescriptionItem();

        postRxBar.Controls.Add(postMedWrap, 0, 0);
        postRxBar.Controls.Add(postQtyWrap, 1, 0);
        postRxBar.Controls.Add(postDosageWrap, 2, 0);
        postRxBar.Controls.Add(btnPostAddRx, 3, 0);
        postBody.Controls.Add(postRxBar, 0, 2);

        _gridPostRx = new DataGridView { Dock = DockStyle.Fill, MinimumSize = new Size(0, 76) };
        ConfigureClassicGrid(_gridPostRx);
        _gridPostRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thuốc", FillWeight = 120, MinimumWidth = 110 });
        _gridPostRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SL", FillWeight = 36, MinimumWidth = 48, DefaultCellStyle = colCenter });
        _gridPostRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Liều dùng", FillWeight = 110, MinimumWidth = 100 });
        _gridPostRx.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _postRxItems.Count)
            {
                _postRxItems.RemoveAt(e.RowIndex);
                RebindPostRxGrid();
            }
        };
        var postRxFrame = DataGridViewHelper.CreateBlueGridFrame(_gridPostRx);
        postRxFrame.Dock = DockStyle.Fill;
        postRxFrame.MinimumSize = new Size(0, 76);
        postRxFrame.Margin = new Padding(0, 0, 0, 4);
        postBody.Controls.Add(postRxFrame, 0, 3);

        var postNoteRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 4, 0, 4),
            Padding = new Padding(0)
        };
        postNoteRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        postNoteRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _txtPostRxNote = new TextBox { PlaceholderText = "Lời dặn chung của đơn thuốc..." };
        var postRxNoteWrap = WrapInput(_txtPostRxNote);
        postRxNoteWrap.Margin = new Padding(0, 2, 0, 4);
        postNoteRow.Controls.Add(CreateFieldLabel("Lời dặn:"), 0, 0);
        postNoteRow.Controls.Add(postRxNoteWrap, 1, 0);
        postBody.Controls.Add(postNoteRow, 0, 4);

        void SyncPostBodyHeight()
        {
            int fixedRowsH =
                postDiag.PreferredSize.Height + postDiag.Margin.Vertical +
                postRxHeader.PreferredSize.Height + postRxHeader.Margin.Vertical +
                postRxBar.PreferredSize.Height + postRxBar.Margin.Vertical +
                postNoteRow.PreferredSize.Height + postNoteRow.Margin.Vertical +
                postBody.Padding.Vertical + 6;
            int minTotalH = fixedRowsH + 84;
            int avail = pnlPostScroll.ClientSize.Height;
            int target = Math.Max(minTotalH, avail);
            if (postBody.Height != target) postBody.Height = target;
            // Reserve space on the right when the vertical scrollbar is visible.
            int rightPad = target > avail ? 10 : 2;
            if (postBody.Padding.Right != rightPad)
                postBody.Padding = new Padding(0, 4, rightPad, 6);
        }
        pnlPostScroll.SizeChanged += (_, _) => SyncPostBodyHeight();
        pnlPostScroll.HandleCreated += (_, _) => SyncPostBodyHeight();
        pnlPostScroll.Controls.Add(postBody);

        pnlPostRight.Controls.Add(pnlPostScroll);
        pnlPostRight.Controls.Add(postActionBar);
        pnlPostRight.Controls.Add(bannerPanel);
        pnlPostScroll.BringToFront();

        var postSection = CreateSectionBox("Chẩn đoán cuối cùng & Kê đơn sau Cận lâm sàng", pnlPostRight, fillBody: true, icon: AppIcons.Side_Appointments, margin: new Padding(0));
        splitLeftRight.Panel2.Controls.Add(postSection);
        splitMasterDetail.Panel2.Controls.Add(splitLeftRight);

        tabLabs.Controls.Add(splitMasterDetail);

        // Main tab bar
        var (mainTabStrip, selectMainTab) = CreateTabStrip(
            ("1. Khám bệnh & Hàng đợi", AppIcons.Side_Appointments, tabConsult),
            ("2. Chỉ định & Kết quả CLS", AppIcons.Side_Services, tabLabs));
        mainTabStrip.Dock = DockStyle.Fill;
        mainTabStrip.Margin = new Padding(0);
        _mainTabHost = mainTabStrip;
        _selectMainTab = selectMainTab;

        // Bottom status bar
        var statusPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = Math.Max(28, TextRenderer.MeasureText("Ág", bodyBoldFont).Height + 8),
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(0)
        };
        UiHelper.AttachGradientBackground(statusPanel, ThemeColors.StatusBarLight, ThemeColors.StatusBarDark);
        ClassicThemeHelper.AttachPanelBorder(statusPanel, ThemeColors.PrimaryBlue, 1);
        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            Font = bodyFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            Text = "Đang tải...",
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };
        statusPanel.Controls.Add(_lblStatus);

        // Use Dock directly instead of an AutoSize TableLayoutPanel to avoid leftover gaps on initial resize.
        var gap1 = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = ThemeColors.ContentBackground };
        var gap2 = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = ThemeColors.ContentBackground };
        var gap3 = new Panel { Dock = DockStyle.Bottom, Height = 6, BackColor = ThemeColors.ContentBackground };
        Controls.Add(_mainTabHost);
        Controls.Add(gap3);
        Controls.Add(statusPanel);
        Controls.Add(gap2);
        Controls.Add(filterBar);
        Controls.Add(gap1);
        Controls.Add(actionBar);
        Load += async (_, _) => await InitializeAsync();
    }

    private Task InitializeAsync() => _dbGate.RunAsync(async () =>
    {
        _isInitializing = true;
        try
        {
            int scopedDeptId = 0;
            if (_session.IsAdmin)
            {
                _doctors = await _doctorService.GetDoctorsAsync();
            }
            else if (_session.IsDepartmentHead)
            {
                scopedDeptId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                if (scopedDeptId <= 0)
                {
                    _doctors = [];
                    _rooms = [];
                    _cboDoctor.DataSource = _doctors.ToList();
                    _cboRoom.DataSource = _rooms.ToList();
                    _cboDoctor.Enabled = false;
                    _cboRoom.Enabled = false;
                    _mainTabHost.Enabled = false;
                    _lblStatus.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách. Vui lòng liên hệ Admin.";
                    _lblStatus.ForeColor = ThemeColors.Danger;
                    return;
                }

                _doctors = await _headService.GetDoctorsInDepartmentAsync(scopedDeptId);
            }
            else
            {
                scopedDeptId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                var allDoctors = scopedDeptId > 0
                    ? await _headService.GetDoctorsInDepartmentAsync(scopedDeptId)
                    : await _doctorService.GetDoctorsAsync();
                _doctors = allDoctors.Where(d => d.AccountId == _session.AccountId).ToList();
            }

            _cboDoctor.DisplayMember = "FullName";
            _cboDoctor.ValueMember = "Id";
            _cboDoctor.DataSource = _doctors.ToList();

            var mine = _doctors.FirstOrDefault(d => d.AccountId == _session.AccountId) ?? _doctors.FirstOrDefault();
            if (mine != null)
            {
                _cboDoctor.SelectedItem = mine;
                _selectedDoctorId = mine.Id;
                _selectedDoctorAccountId = mine.AccountId > 0 ? mine.AccountId : _session.AccountId;
            }
            else
            {
                _selectedDoctorId = 0;
                _selectedDoctorAccountId = _session.AccountId;
            }

            var allRooms = await _catalogService.GetRoomsAsync();
            _rooms = _session.IsAdmin
                ? allRooms
                : (scopedDeptId > 0
                    ? allRooms.Where(r => r.DepartmentId == scopedDeptId).ToList()
                    : []);
            _cboRoom.DisplayMember = "RoomNumber";
            _cboRoom.ValueMember = "Id";
            _cboRoom.DataSource = _rooms.ToList();

            _services = await _catalogService.GetServicesAsync();
            _cboLabService.DisplayMember = "Name";
            _cboLabService.ValueMember = "Id";
            _cboLabService.DataSource = _services.Where(s => s.IsActive).ToList();

            _medications = await _catalogService.GetMedicationsAsync();
            _cboMed.DisplayMember = "Name";
            _cboMed.ValueMember = "Id";
            _cboMed.DataSource = _medications.Where(m => m.IsActive).ToList();
            _cboPostMed.DisplayMember = "Name";
            _cboPostMed.ValueMember = "Id";
            _cboPostMed.DataSource = _medications.Where(m => m.IsActive).ToList();

            await RefreshAllTabsCoreAsync();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi khởi tạo khám bệnh: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
        finally
        {
            _isInitializing = false;
        }
    });

    private Task RefreshAllTabsAsync() => _dbGate.RunAsync(RefreshAllTabsCoreAsync);

    private async Task RefreshAllTabsCoreAsync()
    {
        if (_selectedDoctorId <= 0) return;
        try
        {
            var date = DateOnly.FromDateTime(_dtpDate.Value);
            IReadOnlyList<QueuePatientDto> queue;
            if (_cboShift.SelectedIndex == 0)
            {
                var morning = await _doctorService.GetQueuePatientsAsync(_selectedDoctorId, date, ExamShift.Morning);
                var afternoon = await _doctorService.GetQueuePatientsAsync(_selectedDoctorId, date, ExamShift.Afternoon);
                queue = morning.Concat(afternoon)
                    .GroupBy(q => q.AppointmentId)
                    .Select(g => g.First())
                    .OrderByDescending(q => q.PriorityLevel)
                    .ThenBy(q => q.QueueNumber)
                    .ToList();
            }
            else
            {
                var shift = _cboShift.SelectedIndex == 1 ? ExamShift.Morning : ExamShift.Afternoon;
                queue = await _doctorService.GetQueuePatientsAsync(_selectedDoctorId, date, shift);
            }
            _suppressQueueSelection = true;
            try
            {
                _gridQueue.Rows.Clear();
                foreach (var q in queue)
                {
                    var row = new DataGridViewRow { Tag = q };
                    row.CreateCells(_gridQueue, q.QueueNumber ?? "—", q.AppointmentCode, q.PatientName, q.PriorityLevel);
                    _gridQueue.Rows.Add(row);
                }

                if (_gridQueue.Rows.Count > 0)
                {
                    _gridQueue.Rows[0].Selected = true;
                    _gridQueue.CurrentCell = _gridQueue.Rows[0].Cells[0];
                }
            }
            finally
            {
                _suppressQueueSelection = false;
            }

            _labOrders = await _doctorService.GetLabOrdersAsync(_selectedDoctorId);
            var activeCases = _labOrders
                .Where(o => o.AppointmentStatusId != (int)AppointmentStatusId.Completed)
                .GroupBy(o => o.MedicalRecordId)
                .Select(g => new
                {
                    MedicalRecordId = g.Key,
                    First = g.First(),
                    TotalCount = g.Count(),
                    DoneCount = g.Count(x => x.Status == LabOrderStatus.Completed),
                    ServicesSummary = string.Join(", ", g.Select(x => x.ServiceName))
                })
                .ToList();

            _suppressLabSelection = true;
            try
            {
                _gridLabOrders.Rows.Clear();
                foreach (var c in activeCases)
                {
                    string caseStatus = c.DoneCount == c.TotalCount
                        ? "Đủ KQ - Chờ kết luận"
                        : "Đang chờ Khoa CLS";
                    int idx = _gridLabOrders.Rows.Add(
                        c.First.AppointmentCode,
                        c.First.PatientName,
                        c.TotalCount,
                        $"{c.DoneCount}/{c.TotalCount}",
                        c.ServicesSummary,
                        caseStatus);
                    _gridLabOrders.Rows[idx].Tag = c.MedicalRecordId;
                }

                if (_gridLabOrders.Rows.Count > 0)
                {
                    _gridLabOrders.Rows[0].Selected = true;
                    _gridLabOrders.CurrentCell = _gridLabOrders.Rows[0].Cells[0];
                }
            }
            finally
            {
                _suppressLabSelection = false;
            }

            if (_gridLabOrders.Rows.Count > 0)
            {
                await OnLabCaseSelectedCoreAsync();
            }
            else
            {
                ClearLabCaseDetail();
            }

            if (_gridQueue.Rows.Count > 0)
            {
                await OnQueueSelectedCoreAsync();
            }
            else
            {
                _selectedAppointmentId = 0;
                _lblPatientBanner.Text = "Chưa chọn bệnh nhân";
                _lblVitals.Text = "Chọn bệnh nhân để xem sinh hiệu...";
            }

            _lblStatus.Text = $"Hàng đợi: {queue.Count} ca · Chỉ định CLS: {_labOrders.Count}.";
            _lblStatus.ForeColor = ThemeColors.Success;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải dữ liệu khám: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
    }

    private Task OnQueueSelectedAsync() => _dbGate.RunAsync(OnQueueSelectedCoreAsync);

    private async Task OnQueueSelectedCoreAsync()
    {
        if (_suppressQueueSelection) return;
        if (_gridQueue.CurrentRow?.Tag is not QueuePatientDto q) return;
        _selectedAppointmentId = q.AppointmentId;
        _lblPatientBanner.Text = $"Đang chọn: {q.PatientName} · Mã phiếu: {q.AppointmentCode} · STT: {q.QueueNumber ?? "—"}";

        var vitals = await _vitalSignsService.GetDetailAsync(_session.AccountId, q.AppointmentId);
        if (vitals.IsSuccess && vitals.Value != null)
        {
            var v = vitals.Value;
            _lblVitals.Text = $"SINH HIỆU (ĐD {v.RecordedByNurseName ?? "—"}):\n" +
                              $"• Mạch: {v.Pulse?.ToString() ?? "—"} l/p   |   Huyết áp: {v.SystolicBp}/{v.DiastolicBp} mmHg\n" +
                              $"• Nhiệt độ: {v.Temperature?.ToString("0.0") ?? "—"} °C   |   SpO2: {v.Spo2?.ToString() ?? "—"}%\n" +
                              $"• Cân nặng: {v.Weight?.ToString("0.0") ?? "—"} kg   |   Chiều cao: {v.Height?.ToString("0.0") ?? "—"} cm";
        }
        else
        {
            _lblVitals.Text = "Chưa ghi nhận sinh hiệu cho lượt khám này.";
        }
    }

    private async Task OnCallNextAsync()
    {
        if (_cboRoom.SelectedItem is not AdminRoomRow room) return;
        var res = await _queueService.CallNextPatientAsync(room.Id, _selectedDoctorAccountId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Gọi bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        MessageBox.Show(this, $"Đã gọi bệnh nhân tiếp theo (Appointment #{res.Value}) vào phòng {room.RoomNumber}.", "Gọi khám", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await RefreshAllTabsAsync();
    }

    private async Task OnStartExamAsync()
    {
        if (_selectedAppointmentId <= 0 && _gridQueue.CurrentRow?.Tag is QueuePatientDto current)
        {
            _selectedAppointmentId = current.AppointmentId;
        }
        if (_selectedAppointmentId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân trong hàng đợi.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var res = await _doctorService.StartConsultationAsync(_selectedDoctorAccountId, _selectedAppointmentId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể bắt đầu khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _lblStatus.Text = $"Đã bắt đầu khám cho lượt #{_selectedAppointmentId} (Đang khám).";
        _lblStatus.ForeColor = ThemeColors.PrimaryBlue;
        await RefreshAllTabsAsync();
    }

    private void UpdateSaveActionButtons()
    {
        bool hasLabs = _pendingLabs.Count > 0;
        _lblConclusion.Text = hasLabs
            ? "Kết luận sơ bộ (tạm thời khi chờ KQ XN)"
            : "Kết luận cuối cùng / Hướng xử trí";
        _btnHoldForLabs.Enabled = hasLabs;
        _btnSaveRecord.Enabled = !hasLabs;
    }

    private void OnAddLabOrder()
    {
        if (_cboLabService.SelectedItem is not AdminServiceRow svc) return;
        _pendingLabs.Add(new CreateLabOrderItemDto { ServiceId = svc.Id, Note = _txtLabNote.Text.Trim() });
        _gridLabPick.Rows.Add(svc.Name, $"{svc.Price:N0}", _txtLabNote.Text.Trim());
        _txtLabNote.Clear();
        UpdateSaveActionButtons();
    }

    private void OnAddPrescriptionItem()
    {
        if (_cboMed.SelectedItem is not AdminMedicationRow med) return;
        _pendingRx.Add(new CreatePrescriptionItemDto
        {
            MedicationId = med.Id,
            Quantity = (int)_numMedQty.Value,
            Dosage = _txtMedDosage.Text.Trim(),
            UsageInstructions = _txtMedDosage.Text.Trim()
        });
        _gridRxPick.Rows.Add(med.Name, (int)_numMedQty.Value, _txtMedDosage.Text.Trim());
        _txtMedDosage.Clear();
    }

    private Task OnSaveMedicalRecordAsync(bool holdForLabs) => _dbGate.RunAsync(async () =>
    {
        if (_selectedAppointmentId <= 0 || _selectedDoctorId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân đang khám.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(_txtSymptoms.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập triệu chứng lâm sàng.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        bool hasLabs = _pendingLabs.Count > 0;
        if (holdForLabs && !hasLabs)
        {
            MessageBox.Show(this, "Vui lòng thêm ít nhất 1 chỉ định cận lâm sàng trước khi tạm hoãn chờ kết quả xét nghiệm.", "Chưa có chỉ định CLS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!holdForLabs && hasLabs)
        {
            MessageBox.Show(this, "Đang có chỉ định cận lâm sàng. Vui lòng bấm 'Tạm hoãn chờ KQ XN' để chuyển bệnh nhân đi xét nghiệm; kết luận cuối cùng sẽ nhập sau khi có kết quả.", "Cần chờ kết quả XN", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            var conclusion = _txtConclusion.Text.Trim();
            if (holdForLabs && string.IsNullOrWhiteSpace(conclusion))
            {
                conclusion = "Chờ kết quả xét nghiệm (chẩn đoán sơ bộ)";
            }

            var req = new CreateMedicalRecordRequest
            {
                AppointmentId = _selectedAppointmentId,
                DoctorId = _selectedDoctorId,
                Symptoms = _txtSymptoms.Text.Trim(),
                ClinicalExamination = _txtClinical.Text.Trim(),
                Allergies = _txtAllergies.Text.Trim(),
                PrimaryDiagnosisCode = _txtIcd.Text.Trim(),
                PrimaryDiagnosisDesc = _txtPrimaryDesc.Text.Trim(),
                SecondaryDiagnosis = _txtSecondaryDesc.Text.Trim(),
                Conclusion = conclusion,
                PrescriptionNote = _txtRxNote.Text.Trim(),
                IpAddress = "127.0.0.1",
                LabOrders = [.. _pendingLabs],
                PrescriptionItems = [.. _pendingRx]
            };

            int recordId = await _doctorService.CreateMedicalRecordAsync(req);

            _pendingLabs.Clear();
            _pendingRx.Clear();
            _gridLabPick.Rows.Clear();
            _gridRxPick.Rows.Clear();
            _txtSymptoms.Clear();
            _txtClinical.Clear();
            _txtIcd.Clear();
            _txtPrimaryDesc.Clear();
            _txtSecondaryDesc.Clear();
            _txtConclusion.Clear();
            _txtRxNote.Clear();
            UpdateSaveActionButtons();

            MessageBox.Show(
                this,
                holdForLabs
                    ? $"Đã tạm hoãn ca khám (lưu chẩn đoán sơ bộ ở bệnh án #{recordId}) và tạo chỉ định CLS.\nVui lòng nhập kết quả xét nghiệm rồi chốt kết luận cuối cùng ở tab 'Chỉ định & Kết quả CLS'."
                    : $"Đã lưu bệnh án #{recordId} và hoàn tất ca khám!",
                holdForLabs ? "Đã tạm hoãn chờ KQ xét nghiệm" : "Lưu bệnh án thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            await RefreshAllTabsCoreAsync();
            if (holdForLabs) _selectMainTab(1);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi lưu bệnh án", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    });

    private void OnPrintLabSlip()
    {
        if (_gridLabOrders.CurrentRow?.Tag is not int recordId)
        {
            MessageBox.Show(this, "Vui lòng chọn một bệnh nhân để in phiếu chỉ định.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var ordersOfVisit = _labOrders.Where(o => o.MedicalRecordId == recordId).ToList();
        if (ordersOfVisit.Count == 0) return;
        var selected = ordersOfVisit[0];
        decimal total = ordersOfVisit.Sum(o => o.ServicePrice);
        string doctorName = (_cboDoctor.SelectedItem as DoctorListItemDto)?.FullName ?? _session.FullName;

        using var doc = new PrintDocument();
        doc.PrintPage += (_, e) =>
        {
            if (e.Graphics == null) return;
            using var fTitle = new Font("Segoe UI", 14F, FontStyle.Bold);
            using var fBold = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var fNorm = new Font("Segoe UI", 10F);

            float y = 40;
            e.Graphics.DrawString("PHIẾU CHỈ ĐỊNH CẬN LÂM SÀNG", fTitle, Brushes.Black, 60, y); y += 36;
            e.Graphics.DrawString($"Mã phiếu khám: {selected.AppointmentCode}    |    Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}", fNorm, Brushes.Black, 60, y); y += 24;
            e.Graphics.DrawString($"Bệnh nhân: {selected.PatientName} (Mã BN: {selected.PatientId})", fBold, Brushes.Black, 60, y); y += 24;
            e.Graphics.DrawString($"Bác sĩ chỉ định: {doctorName}", fNorm, Brushes.Black, 60, y); y += 32;

            e.Graphics.DrawString("Danh sách dịch vụ chỉ định:", fBold, Brushes.Black, 60, y); y += 24;
            foreach (var o in ordersOfVisit)
            {
                e.Graphics.DrawString($"• {o.ServiceName}  —  {o.ServicePrice:N0} VNĐ   {(string.IsNullOrWhiteSpace(o.Note) ? "" : $"({o.Note})")}", fNorm, Brushes.Black, 70, y);
                y += 22;
            }
            y += 14;
            e.Graphics.DrawString($"Tổng tiền dự kiến: {total:N0} VNĐ", fBold, Brushes.Black, 60, y);
            y += 28;
            e.Graphics.DrawString("Ghi chú: Vui lòng mang phiếu này sang quầy Thu ngân để đóng tạm ứng trước khi thực hiện CLS.", fNorm, Brushes.Gray, 60, y);
        };

        using var preview = new PrintPreviewDialog { Document = doc, Width = 800, Height = 600 };
        preview.ShowDialog(this);
    }

    private void ClearLabCaseDetail()
    {
        _selectedLabRecordId = 0;
        _labResultsViewer.BindLabOrders(null);
        _lblPostLabBanner.Text = "Chưa chọn ca chỉ định CLS";
        _lblPostLabBanner.ForeColor = ThemeColors.MutedText;
        _txtPostIcd.Clear();
        _txtPostPrimary.Clear();
        _txtPostSecondary.Clear();
        _txtPostConclusion.Clear();
        _txtPostRxNote.Clear();
        _postRxItems.Clear();
        RebindPostRxGrid();
        _btnCompleteAfterLab.Enabled = false;
    }

    private Task OnLabCaseSelectedAsync() => _dbGate.RunAsync(OnLabCaseSelectedCoreAsync);

    private async Task OnLabCaseSelectedCoreAsync()
    {
        if (_suppressLabSelection) return;
        if (_gridLabOrders.CurrentRow?.Tag is not int recordId)
        {
            ClearLabCaseDetail();
            return;
        }

        _selectedLabRecordId = recordId;
        var detail = await _doctorService.GetMedicalRecordDetailAsync(recordId);
        if (detail == null)
        {
            ClearLabCaseDetail();
            return;
        }

        _labResultsViewer.BindLabOrders(
            detail.LabOrders,
            $"{detail.PatientName} ({detail.AppointmentCode}) · {detail.LabOrders.Count} XN");

        bool allLabsDone = detail.LabOrders.All(l => l.Status == LabOrderStatus.Completed);
        int doneCount = detail.LabOrders.Count(l => l.Status == LabOrderStatus.Completed);
        _lblPostLabBanner.Text = allLabsDone
            ? $"Đủ KQ ({doneCount}/{detail.LabOrders.Count}) — Sẵn sàng chốt ca: {detail.PatientName}"
            : $"Chờ KQ CLS ({doneCount}/{detail.LabOrders.Count} XN xong) — {detail.PatientName}";
        _lblPostLabBanner.ForeColor = allLabsDone ? ThemeColors.Success : ThemeColors.Warning;
        _btnCompleteAfterLab.Enabled = allLabsDone && detail.AppointmentStatusId == (int)AppointmentStatusId.InProgress;

        _txtPostIcd.Text = detail.PrimaryDiagnosisCode ?? string.Empty;
        _txtPostPrimary.Text = detail.PrimaryDiagnosisDesc ?? string.Empty;
        _txtPostSecondary.Text = detail.SecondaryDiagnosis ?? string.Empty;
        _txtPostConclusion.Text = detail.Conclusion ?? string.Empty;
        _txtPostRxNote.Text = detail.PrescriptionNote ?? string.Empty;

        _postRxItems.Clear();
        foreach (var pi in detail.PrescriptionItems)
        {
            _postRxItems.Add(new CreatePrescriptionItemDto
            {
                MedicationId = pi.MedicationId,
                Quantity = pi.Quantity,
                Dosage = pi.Dosage,
                UsageInstructions = pi.UsageInstructions
            });
        }
        RebindPostRxGrid();
    }

    private void OnAddPostPrescriptionItem()
    {
        if (_cboPostMed.SelectedItem is not AdminMedicationRow med) return;
        _postRxItems.Add(new CreatePrescriptionItemDto
        {
            MedicationId = med.Id,
            Quantity = (int)_numPostQty.Value,
            Dosage = _txtPostDosage.Text.Trim(),
            UsageInstructions = _txtPostDosage.Text.Trim()
        });
        _txtPostDosage.Clear();
        RebindPostRxGrid();
    }

    private void RebindPostRxGrid()
    {
        _gridPostRx.Rows.Clear();
        foreach (var item in _postRxItems)
        {
            var medName = _medications.FirstOrDefault(m => m.Id == item.MedicationId)?.Name ?? $"Thuốc #{item.MedicationId}";
            _gridPostRx.Rows.Add(medName, item.Quantity, item.Dosage ?? "—");
        }
    }

    private Task OnCompleteAfterLabsAsync() => _dbGate.RunAsync(async () =>
    {
        if (_selectedLabRecordId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân để chốt ca khám.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(_txtPostIcd.Text) || string.IsNullOrWhiteSpace(_txtPostPrimary.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập đầy đủ mã ICD-10 và chẩn đoán chính.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var res = await _doctorService.CompleteRecordAfterLabsAsync(new CompleteRecordAfterLabsRequest
        {
            MedicalRecordId = _selectedLabRecordId,
            DoctorId = _selectedDoctorId,
            PrimaryDiagnosisCode = _txtPostIcd.Text.Trim(),
            PrimaryDiagnosisDesc = _txtPostPrimary.Text.Trim(),
            SecondaryDiagnosis = _txtPostSecondary.Text.Trim(),
            Conclusion = _txtPostConclusion.Text.Trim(),
            PrescriptionNote = _txtPostRxNote.Text.Trim(),
            ReplaceExistingPrescriptions = _chkPostReplaceRx.Checked,
            PrescriptionItems = _postRxItems.ToList(),
            IpAddress = "127.0.0.1"
        });

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể chốt ca khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MessageBox.Show(this, "Đã hoàn tất chẩn đoán cuối cùng và chốt ca khám! Hồ sơ đã chuyển sang mục 'Hồ sơ đã hoàn tất'.", "Hoàn tất", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await RefreshAllTabsCoreAsync();
    });

    private async Task OnOpenPatientHistoryAsync()
    {
        var appointmentId = _selectedAppointmentId;
        if (appointmentId <= 0 && _gridQueue.CurrentRow?.Tag is QueuePatientDto q)
            appointmentId = q.AppointmentId;

        if (appointmentId <= 0)
        {
            MessageBox.Show(
                this,
                "Vui lòng chọn một bệnh nhân trong hàng đợi để xem lịch sử khám & điều trị nội trú.",
                "Chưa chọn bệnh nhân",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        PatientClinicalHistoryDto? history = null;
        string? errorMsg = null;
        await _dbGate.RunAsync(async () =>
        {
            var res = await _doctorService.GetPatientClinicalHistoryByAppointmentAsync(appointmentId);
            if (!res.IsSuccess || res.Value == null)
                errorMsg = res.Error.Message ?? "Không thể tải lịch sử khám của bệnh nhân.";
            else
                history = res.Value;
        });
        if (errorMsg != null || history == null)
        {
            MessageBox.Show(
                this,
                errorMsg ?? "Không thể tải lịch sử khám của bệnh nhân.",
                "Lỗi tải hồ sơ",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new PatientClinicalHistoryDialog(history);
        dlg.ShowDialog(this);
    }
}
