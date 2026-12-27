using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.WinForms.Controls;

/// <summary>
/// Tạo và đổ dữ liệu cho lưới Thời khóa biểu tuần (Thứ 2 -> Chủ nhật)
/// dạng thẻ chia nhỏ theo từng bác sĩ/nhân sự trực.
/// </summary>
public static class WeeklyTimetableGridHelper
{
    private static readonly string[] DayLabels =
        ["Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7", "Chủ nhật"];

    public static DateOnly GetMondayOfWeek(DateTime date)
    {
        int diff = ((int)date.DayOfWeek + 6) % 7;
        return DateOnly.FromDateTime(date.Date.AddDays(-diff));
    }

    public static void BindShiftTimetable(
        WeeklyTimetableBoard board,
        DateOnly weekStart,
        IReadOnlyList<DepartmentScheduleItemDto> schedules,
        IReadOnlyList<DepartmentDutyShiftDto>? nightDuties = null,
        ShiftTimesDto? shiftTimes = null)
    {
        var mStart = shiftTimes?.MorningStart ?? new TimeOnly(7, 30);
        var mEnd = shiftTimes?.MorningEnd ?? new TimeOnly(11, 30);
        var aStart = shiftTimes?.AfternoonStart ?? new TimeOnly(13, 30);
        var aEnd = shiftTimes?.AfternoonEnd ?? new TimeOnly(17, 0);

        var rows = new List<TimetableRowSpec>
        {
            BuildShiftRow($"Ca Sáng\n{mStart:HH:mm} – {mEnd:HH:mm}", weekStart, schedules, ExamShift.Morning),
            BuildShiftRow($"Ca Chiều\n{aStart:HH:mm} – {aEnd:HH:mm}", weekStart, schedules, ExamShift.Afternoon)
        };

        if (nightDuties != null)
        {
            rows.Add(BuildDutyRow("Trực đêm\n19:00 – 07:00", weekStart, nightDuties));
        }

        board.Render(DayLabels, weekStart, rows);
    }

    public static void BindNightDutyTimetable(
        WeeklyTimetableBoard board,
        DateOnly weekStart,
        IReadOnlyList<DepartmentDutyShiftDto> duties)
    {
        static bool IsDoctorRole(string? roleName) =>
            !string.IsNullOrWhiteSpace(roleName) &&
            (roleName.Contains("Bác sĩ", StringComparison.OrdinalIgnoreCase) ||
             roleName.Contains("Trưởng khoa", StringComparison.OrdinalIgnoreCase) ||
             roleName.Contains("BS", StringComparison.OrdinalIgnoreCase));

        var rows = new List<TimetableRowSpec>
        {
            BuildDutyRow("Bác sĩ trực đêm\n19:00 – 07:00", weekStart, duties.Where(d => IsDoctorRole(d.RoleName)).ToList()),
            BuildDutyRow("Điều dưỡng trực đêm\n19:00 – 07:00", weekStart, duties.Where(d => !IsDoctorRole(d.RoleName)).ToList())
        };

        board.Render(DayLabels, weekStart, rows);
    }

    private static TimetableRowSpec BuildShiftRow(
        string rowLabel,
        DateOnly weekStart,
        IReadOnlyList<DepartmentScheduleItemDto> schedules,
        ExamShift shift)
    {
        var cells = new List<IReadOnlyList<TimetableCardItem>>(7);
        for (int d = 0; d < 7; d++)
        {
            var day = weekStart.AddDays(d);
            var cards = schedules
                .Where(s => s.WorkDate == day
                         && s.Shift == shift
                         && s.Status != DoctorScheduleStatus.Rejected
                         && s.Status != DoctorScheduleStatus.Cancelled)
                .OrderBy(s => s.RoomNumber)
                .ThenBy(s => s.DoctorName)
                .Select(s =>
                {
                    string room = string.IsNullOrWhiteSpace(s.RoomNumber) ? "Chưa gán phòng" : s.RoomNumber;
                    var (tone, subText) = s.Status switch
                    {
                        DoctorScheduleStatus.Bidding => (TimetableCardTone.Pending, $"Chờ duyệt · {room}"),
                        DoctorScheduleStatus.Reallocated => (TimetableCardTone.Info, $"Điều chuyển · {room}"),
                        _ => (TimetableCardTone.Approved, room)
                    };
                    return new TimetableCardItem(s.DoctorName, subText, tone, day, shift, s);
                })
                .ToList();
            cells.Add(cards);
        }

        return new TimetableRowSpec(rowLabel, shift, cells);
    }

    private static TimetableRowSpec BuildDutyRow(
        string rowLabel,
        DateOnly weekStart,
        IReadOnlyList<DepartmentDutyShiftDto> duties)
    {
        var cells = new List<IReadOnlyList<TimetableCardItem>>(7);
        for (int d = 0; d < 7; d++)
        {
            var day = weekStart.AddDays(d);
            var cards = duties
                .Where(ds => DateOnly.FromDateTime(ds.StartTime) == day)
                .OrderBy(ds => ds.StaffName)
                .Select(ds =>
                {
                    string time = $"{ds.StartTime:HH:mm}–{ds.EndTime:HH:mm}";
                    string sub = string.IsNullOrWhiteSpace(ds.Note) ? time : $"{time} · {ds.Note}";
                    return new TimetableCardItem(ds.StaffName, sub, TimetableCardTone.Info, day, null, ds);
                })
                .ToList();
            cells.Add(cards);
        }

        return new TimetableRowSpec(rowLabel, null, cells);
    }
}

public enum TimetableCardTone
{
    Approved,
    Pending,
    Info
}

public sealed record TimetableCardItem(
    string Title,
    string Subtitle,
    TimetableCardTone Tone,
    DateOnly Day,
    ExamShift? Shift,
    object? Tag);

public sealed record TimetableRowSpec(
    string RowLabel,
    ExamShift? Shift,
    IReadOnlyList<IReadOnlyList<TimetableCardItem>> DayCells);

/// <summary>
/// Lưới Thời khóa biểu tuần dùng TableLayoutPanel, mỗi bác sĩ/ca trực là một thẻ riêng biệt có thể click chọn.
/// </summary>
public sealed class WeeklyTimetableBoard : Panel
{
    private static readonly Font HeaderFont = new("Segoe UI", 9.5F, FontStyle.Bold);
    private static readonly Font ShiftFont = new("Segoe UI", 9F, FontStyle.Bold);
    private static readonly Font CardTitleFont = new("Segoe UI", 8.5F, FontStyle.Bold);
    private static readonly Font CardSubFont = new("Segoe UI", 8F, FontStyle.Regular);

    private readonly TableLayoutPanel _table;
    private Panel? _selectedCard;
    private readonly int _headerHeight;
    private readonly int _shiftColWidth;
    private readonly int _cardTitleHeight;
    private readonly int _cardHeight;
    private readonly int _minRowHeight;

    public event Action<TimetableCardItem>? CardClicked;
    public event Action<TimetableCardItem>? CardDoubleClicked;

    public WeeklyTimetableBoard()
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;

        // Measure heights/widths dynamically so text never clips at 125%-150% DPI
        int twoLineHeader = TextRenderer.MeasureText("Thứ 2\n21/12", HeaderFont).Height;
        _headerHeight = Math.Max(46, twoLineHeader + 14);
        int shiftTextW = Math.Max(
            TextRenderer.MeasureText("Điều dưỡng trực đêm", ShiftFont).Width,
            TextRenderer.MeasureText("19:00 – 07:00", ShiftFont).Width);
        _shiftColWidth = Math.Max(136, shiftTextW + 18);

        _cardTitleHeight = TextRenderer.MeasureText("Ág", CardTitleFont).Height + 2;
        int cardSubHeight = TextRenderer.MeasureText("Ág", CardSubFont).Height + 2;
        _cardHeight = Math.Max(44, _cardTitleHeight + cardSubHeight + 8);
        _minRowHeight = Math.Max(62, _cardHeight + 12);

        _table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 8,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.Single,
            BackColor = Color.FromArgb(212, 222, 236),
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, _shiftColWidth));
        for (int i = 0; i < 7; i++)
        {
            _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 7F));
        }

        Controls.Add(_table);
    }

    public void Render(string[] dayLabels, DateOnly weekStart, IReadOnlyList<TimetableRowSpec> rows)
    {
        SuspendLayout();
        _table.SuspendLayout();
        try
        {
            _selectedCard = null;
            while (_table.Controls.Count > 0)
            {
                var c = _table.Controls[0];
                _table.Controls.RemoveAt(0);
                c.Dispose();
            }

            _table.RowStyles.Clear();
            _table.RowCount = rows.Count + 1;

            // Header row
            _table.RowStyles.Add(new RowStyle(SizeType.Absolute, _headerHeight));
            _table.Controls.Add(CreateHeaderCell("Ca trực"), 0, 0);
            for (int d = 0; d < 7; d++)
            {
                var day = weekStart.AddDays(d);
                _table.Controls.Add(CreateHeaderCell($"{dayLabels[d]}\n{day:dd/MM}"), d + 1, 0);
            }

            // Data rows
            for (int r = 0; r < rows.Count; r++)
            {
                var rowSpec = rows[r];
                _table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _table.Controls.Add(CreateShiftLabelCell(rowSpec.RowLabel), 0, r + 1);

                for (int d = 0; d < 7; d++)
                {
                    var cards = rowSpec.DayCells[d];
                    _table.Controls.Add(CreateDayCell(cards), d + 1, r + 1);
                }
            }
        }
        finally
        {
            _table.ResumeLayout(true);
            ResumeLayout(true);
        }
    }

    private static Label CreateHeaderCell(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        Margin = new Padding(0),
        BackColor = ThemeColors.PrimaryBlue,
        ForeColor = Color.White,
        Font = HeaderFont,
        TextAlign = ContentAlignment.MiddleCenter
    };

    private Label CreateShiftLabelCell(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        Margin = new Padding(0),
        MinimumSize = new Size(0, _minRowHeight),
        BackColor = ThemeColors.SoftBlueSurface,
        ForeColor = ThemeColors.DarkBlue,
        Font = ShiftFont,
        TextAlign = ContentAlignment.MiddleCenter,
        Padding = new Padding(6, 4, 6, 4)
    };

    private Control CreateDayCell(IReadOnlyList<TimetableCardItem> cards)
    {
        if (cards.Count == 0)
        {
            return new Label
            {
                Text = "—",
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                MinimumSize = new Size(0, _minRowHeight),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 9F),
                TextAlign = ContentAlignment.MiddleCenter
            };
        }

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, _minRowHeight),
            BackColor = Color.White,
            Margin = new Padding(0),
            Padding = new Padding(4, 4, 4, 2)
        };

        foreach (var item in cards)
        {
            var card = CreateCardControl(item);
            flow.Controls.Add(card);
        }

        flow.SizeChanged += (_, _) =>
        {
            int targetW = Math.Max(80, flow.ClientSize.Width - 10);
            foreach (Control ctrl in flow.Controls)
            {
                if (ctrl.Width != targetW)
                    ctrl.Width = targetW;
            }
        };

        return flow;
    }

    private Panel CreateCardControl(TimetableCardItem item)
    {
        var (bg, border, titleColor, subColor) = GetToneColors(item.Tone);

        var card = new Panel
        {
            Width = 135,
            Height = _cardHeight,
            Margin = new Padding(0, 0, 0, 4),
            Padding = new Padding(6, 3, 6, 3),
            BackColor = bg,
            Cursor = Cursors.Hand,
            Tag = item
        };

        card.Paint += (_, e) =>
        {
            bool isSel = ReferenceEquals(_selectedCard, card);
            using var pen = new Pen(isSel ? Color.FromArgb(217, 119, 6) : border, isSel ? 2f : 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        var lblTitle = new Label
        {
            Text = item.Title,
            Dock = DockStyle.Top,
            Height = _cardTitleHeight,
            Font = CardTitleFont,
            ForeColor = titleColor,
            AutoEllipsis = true,
            UseMnemonic = false,
            Cursor = Cursors.Hand
        };

        var lblSub = new Label
        {
            Text = item.Subtitle,
            Dock = DockStyle.Fill,
            Font = CardSubFont,
            ForeColor = subColor,
            AutoEllipsis = true,
            UseMnemonic = false,
            Cursor = Cursors.Hand
        };

        void OnClick(object? _, EventArgs __)
        {
            var prev = _selectedCard;
            _selectedCard = card;
            prev?.Invalidate();
            card.Invalidate();
            CardClicked?.Invoke(item);
        }

        void OnDoubleClick(object? _, EventArgs __)
        {
            OnClick(null, EventArgs.Empty);
            CardDoubleClicked?.Invoke(item);
        }

        card.Click += OnClick;
        lblTitle.Click += OnClick;
        lblSub.Click += OnClick;
        card.DoubleClick += OnDoubleClick;
        lblTitle.DoubleClick += OnDoubleClick;
        lblSub.DoubleClick += OnDoubleClick;

        card.Controls.Add(lblSub);
        card.Controls.Add(lblTitle);
        return card;
    }

    private static (Color Bg, Color Border, Color Title, Color Sub) GetToneColors(TimetableCardTone tone) => tone switch
    {
        TimetableCardTone.Pending => (
            Color.FromArgb(254, 249, 231),
            Color.FromArgb(245, 194, 66),
            Color.FromArgb(120, 53, 15),
            Color.FromArgb(161, 98, 7)),
        TimetableCardTone.Info => (
            Color.FromArgb(239, 246, 255),
            Color.FromArgb(147, 197, 253),
            Color.FromArgb(30, 58, 138),
            Color.FromArgb(37, 99, 235)),
        _ => (
            Color.FromArgb(236, 253, 245),
            Color.FromArgb(134, 239, 172),
            Color.FromArgb(20, 83, 45),
            Color.FromArgb(22, 101, 52))
    };
}

/// <summary>
/// Khung chứa hỗ trợ chuyển đổi nhanh giữa Lưới Thời khóa biểu tuần (mặc định)
/// và Bảng danh sách chi tiết, kèm thanh chuyển tuần (&lt; Tuần trước / Tuần sau &gt;).
/// </summary>
public sealed class TimetableHostPanel : Panel
{
    private readonly DataGridView _listGrid;
    private readonly Action<DateOnly, WeeklyTimetableBoard> _bindTimetable;
    private readonly Label _lblWeek;
    private readonly Button _btnToggle;
    private readonly Control _gridFrame;
    private DateOnly _weekStart;
    private bool _isTimetableMode = true;

    public WeeklyTimetableBoard TimetableBoard { get; }

    public TimetableHostPanel(DataGridView listGrid, Action<DateOnly, WeeklyTimetableBoard> bindTimetable)
    {
        _listGrid = listGrid;
        _bindTimetable = bindTimetable;
        _weekStart = WeeklyTimetableGridHelper.GetMondayOfWeek(DateTime.Today);
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;

        var navFont = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        var weekFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        int btnH = Math.Max(28, TextRenderer.MeasureText("Ág", navFont).Height + 10);
        int barH = btnH + 10;

        var barWrap = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = barH,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.SoftBlueSurface,
            Padding = new Padding(6, 4, 6, 4),
            Margin = new Padding(0)
        };
        barWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barWrap.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        UiHelper.AttachGradientBackground(barWrap, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);

        var leftNav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        var btnPrev = CreateNavBtn("◀ Tuần trước", navFont, btnH);
        _lblWeek = new Label
        {
            AutoSize = false,
            Width = Math.Max(230, TextRenderer.MeasureText("Tuần 00/00 – 00/00/0000", weekFont).Width + 20),
            Height = btnH,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = weekFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            Margin = new Padding(4, 0, 4, 0)
        };
        var btnNext = CreateNavBtn("Tuần sau ▶", navFont, btnH);
        var btnToday = CreateNavBtn("Tuần này", navFont, btnH);

        int toggleW = Math.Max(
            TextRenderer.MeasureText("Xem danh sách", navFont).Width,
            TextRenderer.MeasureText("Xem lưới tuần", navFont).Width) + 26;
        _btnToggle = CreateNavBtn("Xem danh sách", navFont, btnH, toggleW);
        _btnToggle.BackColor = ThemeColors.PrimaryBlue;
        _btnToggle.ForeColor = Color.White;
        _btnToggle.FlatAppearance.BorderColor = ThemeColors.DarkBlue;
        _btnToggle.Margin = new Padding(8, 0, 0, 0);

        btnPrev.Click += (_, _) => { _weekStart = _weekStart.AddDays(-7); RefreshTimetable(); };
        btnNext.Click += (_, _) => { _weekStart = _weekStart.AddDays(7); RefreshTimetable(); };
        btnToday.Click += (_, _) => { _weekStart = WeeklyTimetableGridHelper.GetMondayOfWeek(DateTime.Today); RefreshTimetable(); };
        _btnToggle.Click += (_, _) => SetMode(!_isTimetableMode);

        leftNav.Controls.AddRange([btnPrev, _lblWeek, btnNext, btnToday]);
        barWrap.Controls.Add(leftNav, 0, 0);
        barWrap.Controls.Add(_btnToggle, 1, 0);

        TimetableBoard = new WeeklyTimetableBoard { Visible = true, BorderStyle = BorderStyle.None };
        _gridFrame = DataGridViewHelper.CreateBlueGridFrame(_listGrid);
        _gridFrame.Dock = DockStyle.Fill;
        _gridFrame.Visible = false;

        var contentGap = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = ThemeColors.PrimaryBlue };
        Controls.Add(TimetableBoard);
        Controls.Add(_gridFrame);
        Controls.Add(contentGap);
        Controls.Add(barWrap);

        UpdateWeekLabel();
    }

    public void RefreshTimetable(DateOnly? preferredWeekStart = null)
    {
        if (preferredWeekStart.HasValue)
            _weekStart = preferredWeekStart.Value;
        UpdateWeekLabel();
        _bindTimetable(_weekStart, TimetableBoard);
    }

    public void SetMode(bool timetableMode)
    {
        _isTimetableMode = timetableMode;
        TimetableBoard.Visible = timetableMode;
        _gridFrame.Visible = !timetableMode;
        _btnToggle.Text = timetableMode ? "Xem danh sách" : "Xem lưới tuần";
    }

    private void UpdateWeekLabel()
    {
        var end = _weekStart.AddDays(6);
        _lblWeek.Text = $"Tuần {_weekStart:dd/MM} – {end:dd/MM/yyyy}";
    }

    private static Button CreateNavBtn(string text, Font font, int height, int? explicitWidth = null)
    {
        int w = explicitWidth ?? Math.Max(88, TextRenderer.MeasureText(text, font).Width + 20);
        var btn = new Button
        {
            Text = text,
            Width = w,
            Height = height,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = ThemeColors.DarkBlue,
            Font = font,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 4, 0),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = ThemeColors.PrimaryBlue;
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }
}
