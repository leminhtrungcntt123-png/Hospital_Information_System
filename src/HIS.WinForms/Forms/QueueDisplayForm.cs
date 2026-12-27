using System.Drawing;
using System.Media;
using System.Windows.Forms;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Forms;

/// <summary>
/// Màn hình hiển thị hàng đợi phòng khám (TV Phòng chờ) theo phong cách Windows Blue Classic.
/// Sử dụng IServiceScopeFactory để tạo DI Scope độc lập trên mỗi chu kỳ Timer, tránh xung đột AppDbContext.
/// </summary>
public sealed class QueueDisplayForm : Form
{
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly int? _initialDepartmentId;
    private readonly int? _initialRoomId;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    private readonly System.Windows.Forms.Timer _refreshTimer = new();
    private readonly System.Windows.Forms.Timer _clockTimer = new();
    private readonly System.Windows.Forms.Timer _flashTimer = new();

    private IReadOnlyList<QueueRoomOptionDto> _allRooms = [];
    private List<QueueRoomOptionDto> _filteredRooms = [];
    private int? _lastCalledAppointmentId;
    private int _lastRecallCount;
    private int _flashTicksRemaining;
    private bool _isFullscreen;
    private FormWindowState _prevWindowState;
    private FormBorderStyle _prevBorderStyle;
    private Rectangle _prevBounds;
    private bool _suppressSelectionEvents;

    private ComboBox _cboDepartment = null!;
    private ComboBox _cboRoom = null!;
    private CheckBox _chkCodeOnly = null!;
    private CheckBox _chkSound = null!;
    private Button _btnFullscreen = null!;
    private Label _lblClock = null!;

    private Panel _heroCard = null!;
    private Panel _heroBody = null!;
    private Label _lblHeroRoom = null!;
    private Label _lblHeroQueueNo = null!;
    private Label _lblHeroPatientName = null!;
    private Label _lblHeroBadges = null!;
    private Label _lblHeroDoctor = null!;
    private Label _lblHeroStatus = null!;

    private DataGridView _dgvBranchA = null!;
    private DataGridView _dgvBranchB = null!;
    private Label _lblBranchAHeader = null!;
    private Label _lblBranchBHeader = null!;
    private Label _lblRuleFooter = null!;
    private Label _lblRefreshFooter = null!;

    /// <summary>
    /// Parameterless constructor phục vụ WinForms Designer.
    /// </summary>
    public QueueDisplayForm() : this(null, null, null)
    {
    }

    public QueueDisplayForm(
        IServiceScopeFactory? scopeFactory,
        int? initialDepartmentId = null,
        int? initialRoomId = null)
    {
        _scopeFactory = scopeFactory;
        _initialDepartmentId = initialDepartmentId;
        _initialRoomId = initialRoomId;

        Text = "Màn hình hàng đợi khám bệnh — Bệnh viện Đa khoa MediCare";
        Size = new Size(1280, 780);
        MinimumSize = new Size(1024, 660);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;
        KeyPreview = true;
        DoubleBuffered = true;

        BuildLayout();
        WireEvents();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 246F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));

        // 0. Top Banner (Windows Blue Classic Gradient)
        var topBanner = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 6, 14, 6),
            BackColor = ThemeColors.TopNavBackground
        };
        UiHelper.AttachGradientBackground(topBanner, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.PrimaryBlue);

        var topGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 74F));
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
        topGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
        topGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var lblBrand = new Label
        {
            Text = "BỆNH VIỆN ĐA KHOA MEDICARE  ·  MÀN HÌNH HÀNG ĐỢI KHÁM BỆNH",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        _lblClock = new Label
        {
            Text = DateTime.Now.ToString("HH:mm:ss  ·  dd/MM/yyyy"),
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Color.FromArgb(255, 240, 196),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleRight,
            UseMnemonic = false
        };

        var controlsBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 4, 0, 0),
            Margin = new Padding(0)
        };

        var lblDept = CreateTopLabel("Khoa:");
        _cboDepartment = new ComboBox
        {
            Width = 200,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 10F, FontStyle.Regular),
            Margin = new Padding(4, 2, 12, 2)
        };

        var lblRoom = CreateTopLabel("Phòng:");
        _cboRoom = new ComboBox
        {
            Width = 270,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 10F, FontStyle.Regular),
            Margin = new Padding(4, 2, 14, 2)
        };

        _chkCodeOnly = new CheckBox
        {
            Text = "Chỉ hiện mã số (Ẩn tên)",
            AutoSize = true,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Margin = new Padding(4, 5, 12, 2)
        };

        _chkSound = new CheckBox
        {
            Text = "Âm thanh gọi số",
            AutoSize = true,
            Checked = true,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Margin = new Padding(0, 5, 12, 2)
        };

        _btnFullscreen = ClassicPageShell.CreateClassicButton("Toàn màn hình (F11)", 165, ClassicButtonVariant.Default);
        _btnFullscreen.UseMnemonic = false;
        _btnFullscreen.Height = 34;
        _btnFullscreen.Margin = new Padding(0, 0, 0, 0);

        controlsBar.Controls.AddRange([lblDept, _cboDepartment, lblRoom, _cboRoom, _chkCodeOnly, _chkSound, _btnFullscreen]);

        topGrid.Controls.Add(lblBrand, 0, 0);
        topGrid.Controls.Add(_lblClock, 1, 0);
        topGrid.Controls.Add(controlsBar, 0, 1);
        topGrid.SetColumnSpan(controlsBar, 2);
        topBanner.Controls.Add(topGrid);

        // 1. Hero Card ("ĐANG MỜI BỆNH NHÂN VÀO PHÒNG KHÁM")
        var heroWrapper = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 6),
            BackColor = ThemeColors.ContentBackground
        };

        _heroCard = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(2),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(_heroCard, ThemeColors.PrimaryBlue, 2);

        var heroHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(14, 0, 14, 0),
            BackColor = ThemeColors.DarkBlue
        };
        UiHelper.AttachGradientBackground(heroHeader, ThemeColors.PrimaryBlue, ThemeColors.DarkBlue, ThemeColors.DarkBlue);

        var heroHeaderGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        heroHeaderGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70F));
        heroHeaderGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
        heroHeaderGrid.Controls.Add(new Label
        {
            Text = "ĐANG MỜI BỆNH NHÂN VÀO PHÒNG KHÁM",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12.5F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        _lblHeroRoom = new Label
        {
            Text = "PHÒNG --",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(255, 227, 163),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleRight,
            UseMnemonic = false
        };
        heroHeaderGrid.Controls.Add(_lblHeroRoom, 1, 0);
        heroHeader.Controls.Add(heroHeaderGrid);

        _heroBody = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 10, 18, 10),
            BackColor = ThemeColors.PanelBackground
        };

        var heroBodyGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        heroBodyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320F));
        heroBodyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var numberBox = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 20, 0),
            BackColor = ThemeColors.SoftBlueSurface
        };
        ClassicThemeHelper.AttachPanelBorder(numberBox, ThemeColors.PrimaryBlue, 2);

        _lblHeroQueueNo = new Label
        {
            Text = "---",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 56F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter
        };
        numberBox.Controls.Add(_lblHeroQueueNo);

        var infoStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        infoStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
        infoStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
        infoStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        infoStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        _lblHeroPatientName = new Label
        {
            Text = "CHƯA CÓ BỆNH NHÂN ĐANG GỌI",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 24F, FontStyle.Bold),
            ForeColor = ThemeColors.Text,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        _lblHeroBadges = new Label
        {
            Text = "Sẵn sàng mời lượt tiếp theo theo quy tắc 5 tầng",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            ForeColor = ThemeColors.PrimaryBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        _lblHeroDoctor = new Label
        {
            Text = "Bác sĩ phụ trách: —",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11.5F, FontStyle.Regular),
            ForeColor = ThemeColors.MutedText,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        _lblHeroStatus = new Label
        {
            Text = "Trạng thái: Đang chờ gọi số",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = ThemeColors.Success,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        infoStack.Controls.Add(_lblHeroPatientName, 0, 0);
        infoStack.Controls.Add(_lblHeroBadges, 0, 1);
        infoStack.Controls.Add(_lblHeroDoctor, 0, 2);
        infoStack.Controls.Add(_lblHeroStatus, 0, 3);

        heroBodyGrid.Controls.Add(numberBox, 0, 0);
        heroBodyGrid.Controls.Add(infoStack, 1, 0);
        _heroBody.Controls.Add(heroBodyGrid);

        _heroCard.Controls.Add(_heroBody);
        _heroCard.Controls.Add(heroHeader);
        _heroBody.BringToFront();
        heroWrapper.Controls.Add(_heroCard);

        // 2. Two-Column Queue Tables (Branch A vs Branch B + Result Review)
        var boardsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(12, 4, 12, 8),
            BackColor = ThemeColors.ContentBackground
        };
        boardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        boardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        boardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var panelA = BuildBranchPanel(
            "NHÁNH A  ·  ĐẶT LỊCH TRƯỚC (ONLINE)",
            ThemeColors.TopNavGradientTop,
            ThemeColors.TopNavGradientBottom,
            out _lblBranchAHeader,
            out _dgvBranchA,
            isBranchA: true);
        panelA.Margin = new Padding(0, 0, 6, 0);

        var panelB = BuildBranchPanel(
            "NHÁNH B  ·  TRỰC TIẾP / KHÁC & ĐỌC KQ CLS",
            ThemeColors.PrimaryBlue,
            ThemeColors.DarkBlue,
            out _lblBranchBHeader,
            out _dgvBranchB,
            isBranchA: false);
        panelB.Margin = new Padding(6, 0, 0, 0);

        boardsGrid.Controls.Add(panelA, 0, 0);
        boardsGrid.Controls.Add(panelB, 1, 0);

        // 3. Status Bar Footer
        var footer = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 4, 12, 4),
            BackColor = ThemeColors.StatusBarLight
        };
        UiHelper.AttachGradientBackground(footer, ThemeColors.StatusBarLight, ThemeColors.StatusBarDark, ThemeColors.GridBorder);

        var footerGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 78F));
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));

        _lblRuleFooter = new Label
        {
            Text = "QUY TẮC: Cấp cứu -> Ưu tiên Luật KBCB 2023 (Trẻ <6T, ≥75T, Thai phụ, Khuyết tật, Người có công) -> 2 Đặt trước (A) : 1 Trực tiếp (B) -> Chờ ≥45p -> Đọc KQ CLS",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        _lblRefreshFooter = new Label
        {
            Text = "Tự động cập nhật mỗi 4s",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleRight,
            UseMnemonic = false
        };

        footerGrid.Controls.Add(_lblRuleFooter, 0, 0);
        footerGrid.Controls.Add(_lblRefreshFooter, 1, 0);
        footer.Controls.Add(footerGrid);

        root.Controls.Add(topBanner, 0, 0);
        root.Controls.Add(heroWrapper, 0, 1);
        root.Controls.Add(boardsGrid, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private static Label CreateTopLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Color.White,
        BackColor = Color.Transparent,
        Font = new Font("Segoe UI", 10F, FontStyle.Bold),
        Margin = new Padding(0, 6, 2, 2)
    };

    private static Panel BuildBranchPanel(
        string title,
        Color gradTop,
        Color gradBottom,
        out Label headerLabel,
        out DataGridView grid,
        bool isBranchA)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(2),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(12, 0, 12, 0),
            BackColor = gradBottom
        };
        UiHelper.AttachGradientBackground(header, gradTop, gradBottom, ThemeColors.PrimaryBlue);

        headerLabel = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        header.Controls.Add(headerLabel);

        grid = ClassicPageShell.CreateClassicGrid();
        grid.DefaultCellStyle.Font = new Font("Segoe UI", 11.5F, FontStyle.Regular);
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        grid.RowTemplate.Height = 38;
        grid.ColumnHeadersHeight = 38;
        grid.AllowUserToResizeRows = false;
        grid.MultiSelect = false;
        grid.ReadOnly = true;

        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Order", HeaderText = "#Gọi", Width = 62 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "QueueNo", HeaderText = "STT", Width = 86 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Patient", HeaderText = "Bệnh nhân", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "TimeInfo",
            HeaderText = isBranchA ? "Giờ hẹn" : "Chờ",
            Width = 84
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Note", HeaderText = "Ghi chú", Width = 145 });

        var body = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            BackColor = ThemeColors.PanelBackground
        };
        body.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(grid));

        card.Controls.Add(body);
        card.Controls.Add(header);
        body.BringToFront();
        return card;
    }

    private void WireEvents()
    {
        _cboDepartment.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressSelectionEvents) return;
            PopulateRoomsForSelectedDepartment();
            await RefreshBoardSafeAsync();
        };

        _cboRoom.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressSelectionEvents) return;
            _lastCalledAppointmentId = null;
            _lastRecallCount = 0;
            await RefreshBoardSafeAsync();
        };

        _chkCodeOnly.CheckedChanged += async (_, _) => await RefreshBoardSafeAsync();
        _btnFullscreen.Click += (_, _) => ToggleFullscreen();

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F11)
            {
                e.Handled = true;
                ToggleFullscreen();
            }
            else if (e.KeyCode == Keys.Escape && _isFullscreen)
            {
                e.Handled = true;
                ToggleFullscreen();
            }
        };

        _clockTimer.Interval = 1000;
        _clockTimer.Tick += (_, _) => _lblClock.Text = DateTime.Now.ToString("HH:mm:ss  ·  dd/MM/yyyy");

        _refreshTimer.Interval = 4000;
        _refreshTimer.Tick += async (_, _) => await RefreshBoardSafeAsync();

        _flashTimer.Interval = 350;
        _flashTimer.Tick += (_, _) =>
        {
            if (_flashTicksRemaining <= 0)
            {
                _flashTimer.Stop();
                _heroBody.BackColor = ThemeColors.PanelBackground;
                return;
            }

            _heroBody.BackColor = _flashTicksRemaining % 2 == 1
                ? ThemeColors.GridHoverRow
                : ThemeColors.PanelBackground;
            _flashTicksRemaining--;
        };

        Load += async (_, _) =>
        {
            _clockTimer.Start();
            await LoadRoomsAsync();
            await RefreshBoardSafeAsync();
            _refreshTimer.Start();
        };

        FormClosing += (_, _) =>
        {
            _refreshTimer.Stop();
            _clockTimer.Stop();
            _flashTimer.Stop();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refreshTimer.Dispose();
            _clockTimer.Dispose();
            _flashTimer.Dispose();
            _refreshGate.Dispose();
        }
        base.Dispose(disposing);
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _prevWindowState = WindowState;
            _prevBorderStyle = FormBorderStyle;
            _prevBounds = Bounds;

            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            _isFullscreen = true;
            _btnFullscreen.Text = "Thoát F11";
        }
        else
        {
            FormBorderStyle = _prevBorderStyle;
            WindowState = _prevWindowState;
            if (WindowState == FormWindowState.Normal)
            {
                Bounds = _prevBounds;
            }
            _isFullscreen = false;
            _btnFullscreen.Text = "Toàn màn hình (F11)";
        }
    }

    private async Task LoadRoomsAsync()
    {
        if (_scopeFactory == null) return;

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var queueService = scope.ServiceProvider.GetRequiredService<IQueueService>();
            _allRooms = await queueService.GetActiveQueueRoomsAsync();
        }
        catch (Exception ex)
        {
            _lblRefreshFooter.Text = $"Lỗi tải phòng: {ex.Message}";
            return;
        }

        if (IsDisposed || Disposing) return;

        _suppressSelectionEvents = true;
        try
        {
            _cboDepartment.Items.Clear();
            var departments = _allRooms
                .Select(r => (r.DepartmentId, r.DepartmentName))
                .Distinct()
                .OrderBy(d => d.DepartmentName)
                .ToList();

            _cboDepartment.Items.Add(new DepartmentChoice(0, "Tất cả các khoa"));
            foreach (var d in departments)
            {
                _cboDepartment.Items.Add(new DepartmentChoice(d.DepartmentId, d.DepartmentName));
            }

            int deptIndex = 0;
            if (_initialDepartmentId.HasValue && _initialDepartmentId.Value > 0)
            {
                for (int i = 0; i < _cboDepartment.Items.Count; i++)
                {
                    if (_cboDepartment.Items[i] is DepartmentChoice dc && dc.DepartmentId == _initialDepartmentId.Value)
                    {
                        deptIndex = i;
                        break;
                    }
                }
            }

            if (_cboDepartment.Items.Count > 0)
            {
                _cboDepartment.SelectedIndex = deptIndex;
            }

            PopulateRoomsForSelectedDepartment(_initialRoomId);
        }
        finally
        {
            _suppressSelectionEvents = false;
        }
    }

    private void PopulateRoomsForSelectedDepartment(int? preferRoomId = null)
    {
        int selectedDeptId = _cboDepartment.SelectedItem is DepartmentChoice dc ? dc.DepartmentId : 0;
        _filteredRooms = selectedDeptId > 0
            ? _allRooms.Where(r => r.DepartmentId == selectedDeptId).ToList()
            : _allRooms.ToList();

        _cboRoom.Items.Clear();
        int roomIndex = 0;
        for (int i = 0; i < _filteredRooms.Count; i++)
        {
            var r = _filteredRooms[i];
            var docSuffix = string.IsNullOrWhiteSpace(r.DoctorName) ? "" : $" - {r.DoctorName}";
            _cboRoom.Items.Add($"{r.RoomNumber} ({r.RoomName}){docSuffix}");
            if (preferRoomId.HasValue && r.RoomId == preferRoomId.Value)
            {
                roomIndex = i;
            }
        }

        if (_cboRoom.Items.Count > 0)
        {
            _cboRoom.SelectedIndex = roomIndex;
        }
    }

    private async Task RefreshBoardSafeAsync()
    {
        if (_scopeFactory == null || IsDisposed || Disposing) return;
        if (_cboRoom.SelectedIndex < 0 || _cboRoom.SelectedIndex >= _filteredRooms.Count) return;

        if (!await _refreshGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            var roomId = _filteredRooms[_cboRoom.SelectedIndex].RoomId;
            bool codeOnly = _chkCodeOnly.Checked;

            await using var scope = _scopeFactory.CreateAsyncScope();
            var queueService = scope.ServiceProvider.GetRequiredService<IQueueService>();
            var res = await queueService.GetQueueBoardAsync(roomId, null, null, codeOnly);

            if (IsDisposed || Disposing) return;

            if (!res.IsSuccess || res.Value == null)
            {
                _lblRefreshFooter.Text = res.Error.Message;
                return;
            }

            RenderBoard(res.Value);
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing)
            {
                _lblRefreshFooter.Text = $"Mất kết nối tạm thời: {ex.Message}";
            }
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private void RenderBoard(QueueBoardDto board)
    {
        _lblHeroRoom.Text = $"PHÒNG {board.RoomNumber} · {board.DepartmentName.ToUpperInvariant()}";

        if (board.CurrentlyCalled != null)
        {
            var c = board.CurrentlyCalled;
            _lblHeroQueueNo.Text = c.QueueNumber;
            _lblHeroPatientName.Text = string.IsNullOrWhiteSpace(c.MaskedPatientName)
                ? $"SỐ THỨ TỰ {c.QueueNumber}"
                : c.MaskedPatientName;

            var branchBadge = c.BookingChannel == BookingChannel.Web
                ? "[ĐẶT LỊCH TRƯỚC · NHÁNH A]"
                : "[KHÁM TRỰC TIẾP · NHÁNH B]";
            var priorityBadge = c.PriorityLevel > 0
                ? $"  [{QueuePriorityRules.FormatPriorityLabel(c.PriorityLevel, c.PriorityReason).ToUpperInvariant()}]"
                : "";
            _lblHeroBadges.Text = branchBadge + priorityBadge;
            _lblHeroBadges.ForeColor = c.PriorityLevel >= 2 ? ThemeColors.Danger : ThemeColors.PrimaryBlue;

            _lblHeroDoctor.Text = $"Bác sĩ phụ trách: {board.DoctorName}  ·  {board.DepartmentName}";
            var recallPart = c.RecallCount > 0 ? $" (Gọi lại lần {c.RecallCount} · {c.CalledAt:HH:mm:ss})" : $" ({c.CalledAt:HH:mm:ss})";
            _lblHeroStatus.Text = $"Trạng thái: ĐANG MỜI VÀO PHÒNG KHÁM{recallPart}";
            _lblHeroStatus.ForeColor = ThemeColors.Success;

            bool isNewCallOrRecall = _lastCalledAppointmentId != c.AppointmentId || c.RecallCount > _lastRecallCount;
            if (isNewCallOrRecall)
            {
                _lastCalledAppointmentId = c.AppointmentId;
                _lastRecallCount = c.RecallCount;
                TriggerCallAlert();
            }
        }
        else
        {
            _lblHeroQueueNo.Text = "---";
            _lblHeroPatientName.Text = "CHƯA CÓ BỆNH NHÂN ĐANG MỜI";
            _lblHeroBadges.Text = $"Còn {board.WaitingCount} bệnh nhân đang chờ gọi tại phòng {board.RoomNumber}";
            _lblHeroBadges.ForeColor = ThemeColors.MutedText;
            _lblHeroDoctor.Text = $"Bác sĩ phụ trách: {board.DoctorName}  ·  {board.DepartmentName}";
            _lblHeroStatus.Text = "Trạng thái: Sẵn sàng mời lượt tiếp theo";
            _lblHeroStatus.ForeColor = ThemeColors.PrimaryBlue;
            _lastCalledAppointmentId = null;
            _lastRecallCount = 0;
        }

        // Branch A grid
        _lblBranchAHeader.Text = $"NHÁNH A  ·  ĐẶT LỊCH TRƯỚC ({board.BranchAItems.Count})";
        _dgvBranchA.Rows.Clear();
        foreach (var item in board.BranchAItems)
        {
            string note = item.PriorityLevel > 0
                ? $"[ƯT-{item.PriorityLevel}] {item.PriorityReason ?? ""}".Trim()
                : item.TierLabel;
            int idx = _dgvBranchA.Rows.Add(
                $"#{item.Order}",
                item.QueueNumber,
                string.IsNullOrWhiteSpace(item.MaskedPatientName) ? $"Mã {item.QueueNumber}" : item.MaskedPatientName,
                item.SlotStart?.ToString("HH:mm") ?? "-",
                note);

            var row = _dgvBranchA.Rows[idx];
            row.Cells["QueueNo"].Style.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            row.Cells["QueueNo"].Style.ForeColor = ThemeColors.PrimaryBlue;
            if (item.PriorityLevel > 0)
            {
                row.Cells["Note"].Style.ForeColor = ThemeColors.Danger;
                row.Cells["Note"].Style.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            }
        }

        // Branch B + Result Review grid
        var rightItems = board.BranchBItems
            .Concat(board.ResultReviewItems)
            .OrderBy(i => i.Order)
            .ToList();

        _lblBranchBHeader.Text = $"NHÁNH B  ·  TRỰC TIẾP / KHÁC & ĐỌC KQ CLS ({rightItems.Count})";
        _dgvBranchB.Rows.Clear();
        foreach (var item in rightItems)
        {
            string note = item.QueueStage == QueueStage.ReadyForResultReview
                ? "[ĐỌC KQ CLS]"
                : item.IsAgingTriggered ? "[CHỜ LÂU ≥45p]"
                : item.IsLateArrival ? "[Trễ >15p -> B]"
                : item.IsReinserted ? "[Chèn lại]"
                : item.PriorityLevel > 0 ? $"[ƯT-{item.PriorityLevel}] {item.PriorityReason ?? ""}".Trim()
                : "Trực tiếp";

            int idx = _dgvBranchB.Rows.Add(
                $"#{item.Order}",
                item.QueueNumber,
                string.IsNullOrWhiteSpace(item.MaskedPatientName) ? $"Mã {item.QueueNumber}" : item.MaskedPatientName,
                $"{item.WaitingMinutes}p",
                note);

            var row = _dgvBranchB.Rows[idx];
            row.Cells["QueueNo"].Style.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            row.Cells["QueueNo"].Style.ForeColor = ThemeColors.DarkBlue;

            if (item.IsAgingTriggered || item.PriorityLevel >= 2)
            {
                row.Cells["TimeInfo"].Style.ForeColor = ThemeColors.Danger;
                row.Cells["TimeInfo"].Style.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
                row.Cells["Note"].Style.ForeColor = ThemeColors.Danger;
                row.Cells["Note"].Style.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            }
            else if (item.IsAgingWarning)
            {
                row.Cells["TimeInfo"].Style.ForeColor = ThemeColors.Warning;
                row.Cells["TimeInfo"].Style.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            }
            else if (item.QueueStage == QueueStage.ReadyForResultReview)
            {
                row.Cells["Note"].Style.ForeColor = ThemeColors.ChartPurple;
                row.Cells["Note"].Style.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            }
        }

        _lblRuleFooter.Text = board.RuleSummary;
        _lblRefreshFooter.Text = $"Gọi nhỡ: {board.SkippedItems.Count}  ·  Cập nhật {board.RefreshedAt:HH:mm:ss}";
    }

    private void TriggerCallAlert()
    {
        if (_chkSound.Checked)
        {
            try
            {
                SystemSounds.Exclamation.Play();
            }
            catch
            {
                // Bỏ qua nếu môi trường không có thiết bị âm thanh
            }
        }

        _flashTicksRemaining = 6;
        _flashTimer.Start();
    }

    private sealed record DepartmentChoice(int DepartmentId, string Name)
    {
        public override string ToString() => Name;
    }
}
