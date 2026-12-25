using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Dialogs;

/// <summary>
/// Hộp thoại chỉ đọc cho Bác sĩ xem toàn bộ lịch sử khám ngoại trú và điều trị nội trú
/// theo bố cục 2 cột + tab ngang chuyên khoa (tham chiếu chuẩn BacSi.dc.html).
/// </summary>
public sealed class PatientClinicalHistoryDialog : Form
{
    private sealed record VisitItem(
        bool IsInpatient,
        DateTime SortDate,
        string TypeDateLabel,
        string Title,
        string Subtitle,
        bool HasAlert,
        PatientInpatientHistoryItemDto? Inpatient,
        PatientMedicalRecordItemDto? Outpatient);

    private readonly PatientClinicalHistoryDto _history;
    private readonly List<VisitItem> _allVisits;
    private List<VisitItem> _filteredVisits;

    private VisitItem? _selectedVisit;
    private string _activeTab = "tong";
    private int _selectedRoundIndex;

    private readonly FlowLayoutPanel _visitListFlow;
    private readonly Label _lblVisitCount;
    private readonly FlowLayoutPanel _subTabBar;
    private readonly Panel _contentHost;

    // Exact palette from BacSi.dc.html
    private static readonly Color BgCanvas = Color.FromArgb(241, 244, 247);      // #F1F4F7
    private static readonly Color Surface = Color.White;                          // #FFFFFF
    private static readonly Color BorderLine = Color.FromArgb(213, 221, 229);     // #D5DDE5
    private static readonly Color RowDivider = Color.FromArgb(230, 235, 240);     // #E6EBF0
    private static readonly Color TextPrimary = Color.FromArgb(16, 38, 63);       // #10263F
    private static readonly Color TextMuted = Color.FromArgb(74, 91, 109);        // #4A5B6D
    private static readonly Color TealPrimary = Color.FromArgb(0, 109, 138);      // #006D8A
    private static readonly Color TealActiveBg = Color.FromArgb(232, 244, 247);   // #E8F4F7
    private static readonly Color TableHeadBg = Color.FromArgb(232, 241, 245);    // #E8F1F5
    private static readonly Color AlertBg = Color.FromArgb(253, 236, 236);        // #FDECEC
    private static readonly Color AlertBorder = Color.FromArgb(198, 40, 40);      // #C62828
    private static readonly Color AlertText = Color.FromArgb(142, 22, 22);        // #8E1616
    private static readonly Color DangerText = Color.FromArgb(166, 27, 27);       // #A61B1B
    private static readonly Color WarnText = Color.FromArgb(122, 75, 0);          // #7A4B00
    private static readonly Color OkBg = Color.FromArgb(236, 250, 242);
    private static readonly Color OkBorder = Color.FromArgb(134, 217, 168);
    private static readonly Color OkText = Color.FromArgb(20, 108, 67);

    public PatientClinicalHistoryDialog(PatientClinicalHistoryDto history)
    {
        _history = history;
        _allVisits = BuildUnifiedVisits(history);
        _filteredVisits = new List<VisitItem>(_allVisits);
        _selectedVisit = _filteredVisits.FirstOrDefault();

        Text = $"Bác sĩ xem hồ sơ bệnh nhân — {history.PatientName} ({history.PatientCode})";
        Width = 1220;
        Height = 760;
        MinimumSize = new Size(960, 620);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        BackColor = BgCanvas;
        ForeColor = TextPrimary;
        Font = new Font("Segoe UI", 9.75f);

        // Root: Header (Top) + Body (Fill) + Footer (Bottom)
        var header = BuildHeader(history);
        var footer = BuildFooter();

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = BgCanvas,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 275));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Left Sidebar (Unified timeline of Inpatient + Outpatient visits)
        var sidebar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Surface,
            Padding = new Padding(14, 14, 14, 14),
            Margin = new Padding(0)
        };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderLine, 1);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var sidebarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Surface
        };
        sidebarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _lblVisitCount = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = TextPrimary,
            Text = $"Lịch sử khám ({_allVisits.Count})",
            TextAlign = ContentAlignment.MiddleLeft
        };

        var txtSearch = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Tìm ngày, khoa, chẩn đoán...",
            Font = new Font("Segoe UI", 9f),
            Margin = new Padding(0, 3, 0, 6)
        };
        txtSearch.TextChanged += (_, _) => FilterVisits(txtSearch.Text);

        _visitListFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Surface,
            Padding = new Padding(0, 4, 2, 4)
        };

        sidebarLayout.Controls.Add(_lblVisitCount, 0, 0);
        sidebarLayout.Controls.Add(txtSearch, 0, 1);
        sidebarLayout.Controls.Add(_visitListFlow, 0, 2);
        sidebar.Controls.Add(sidebarLayout);

        // Right Workspace: Horizontal Underline Sub-Tabs + Scrollable Content Host
        var rightWorkspace = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = BgCanvas,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        rightWorkspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rightWorkspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        rightWorkspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabBarWrap = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgCanvas,
            Padding = new Padding(20, 6, 20, 0),
            Margin = new Padding(0)
        };
        tabBarWrap.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderLine, 1);
            e.Graphics.DrawLine(pen, 0, tabBarWrap.Height - 1, tabBarWrap.Width, tabBarWrap.Height - 1);
        };

        _subTabBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        tabBarWrap.Controls.Add(_subTabBar);

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = BgCanvas,
            Padding = new Padding(22, 18, 22, 18),
            Margin = new Padding(0)
        };

        rightWorkspace.Controls.Add(tabBarWrap, 0, 0);
        rightWorkspace.Controls.Add(_contentHost, 0, 1);

        body.Controls.Add(sidebar, 0, 0);
        body.Controls.Add(rightWorkspace, 1, 0);

        Controls.Add(body);
        Controls.Add(header);
        Controls.Add(footer);

        RenderVisitCards();
        RenderSubTabsAndContent();
    }

    private static List<VisitItem> BuildUnifiedVisits(PatientClinicalHistoryDto h)
    {
        var list = new List<VisitItem>();

        foreach (var a in h.InpatientAdmissions)
        {
            string dateRange = a.DischargeDate.HasValue && a.DischargeDate.Value.Date != a.AdmissionDate.Date
                ? $"{a.AdmissionDate:dd}–{a.DischargeDate.Value:dd/MM/yyyy}"
                : a.AdmissionDate.ToString("dd/MM/yyyy");
            string title = !string.IsNullOrWhiteSpace(a.DischargeDiagnosis) ? a.DischargeDiagnosis : a.InitialDiagnosis;
            if (string.IsNullOrWhiteSpace(title)) title = a.AdmissionCode;

            list.Add(new VisitItem(
                true,
                a.AdmissionDate,
                $"NỘI TRÚ · {dateRange}",
                title,
                $"{a.DepartmentName} · {a.StatusLabel}",
                false,
                a,
                null));
        }

        foreach (var r in h.OutpatientRecords)
        {
            string title = !string.IsNullOrWhiteSpace(r.PrimaryDiagnosisDesc)
                ? (string.IsNullOrWhiteSpace(r.PrimaryDiagnosisCode) ? r.PrimaryDiagnosisDesc : $"[{r.PrimaryDiagnosisCode}] {r.PrimaryDiagnosisDesc}")
                : (r.Conclusion ?? r.AppointmentCode);

            var alerts = new List<string>();
            if (r.VitalSigns?.Spo2 is < 90) alerts.Add($"SpO2 {r.VitalSigns.Spo2}%");
            else if (r.VitalSigns?.SystolicBp >= 140 || r.VitalSigns?.DiastolicBp >= 90) alerts.Add($"HA {r.VitalSigns.SystolicBp}/{r.VitalSigns.DiastolicBp}");
            int pendingLabs = r.LabOrders.Count(l => l.Status != "Đã có kết quả");
            if (pendingLabs > 0) alerts.Add($"chờ {pendingLabs} kết quả");

            bool hasAlert = alerts.Count > 0;
            string sub = hasAlert ? string.Join(" · ", alerts) : $"{r.DepartmentName} · {r.DoctorName}";

            list.Add(new VisitItem(
                false,
                r.ExamDate,
                $"NGOẠI TRÚ · {r.ExamDate:dd/MM/yyyy}",
                title,
                sub,
                hasAlert,
                null,
                r));
        }

        return list.OrderByDescending(v => v.SortDate).ToList();
    }

    private Panel BuildHeader(PatientClinicalHistoryDto h)
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = Surface,
            Padding = new Padding(22, 12, 22, 12)
        };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderLine, 1);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        int age = DateTime.Today.Year - h.DateOfBirth.Year;
        if (h.DateOfBirth > DateOnly.FromDateTime(DateTime.Today.AddYears(-age))) age--;

        var leftInfo = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
        leftInfo.Controls.Add(new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = TextMuted,
            Text = $"{h.Gender} · {Math.Max(0, age)} tuổi ({h.DateOfBirth:dd/MM/yyyy}) · SĐT {h.PhoneNumber} · Chỉ đọc"
        });
        leftInfo.Controls.Add(new Label
        {
            Dock = DockStyle.Top,
            Height = 30,
            Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
            ForeColor = TextPrimary,
            Text = $"{h.PatientName} · {h.PatientCode}"
        });

        var cleanAllergy = (h.Allergies ?? string.Empty).Trim();
        var low = cleanAllergy.ToLowerInvariant();
        bool hasAllergy = !string.IsNullOrWhiteSpace(cleanAllergy)
            && low is not ("không" or "khong" or "no" or "none" or "không có" or "không ghi nhận" or "chưa ghi nhận" or "-" or "—");

        var allergyBox = new Panel
        {
            Dock = DockStyle.Right,
            Width = hasAllergy ? 310 : 255,
            BackColor = hasAllergy ? AlertBg : OkBg,
            Padding = new Padding(14, 7, 14, 7),
            Margin = new Padding(16, 0, 0, 0)
        };
        ClassicThemeHelper.AttachPanelBorder(allergyBox, hasAllergy ? AlertBorder : OkBorder, hasAllergy ? 2 : 1);

        allergyBox.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9f, hasAllergy ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = hasAllergy ? AlertText : OkText,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            Text = hasAllergy
                ? $"DỊ ỨNG: {cleanAllergy.ToUpperInvariant()}"
                : "✓ Không ghi nhận dị ứng thuốc / thức ăn"
        });

        header.Controls.Add(leftInfo);
        header.Controls.Add(allergyBox);
        return header;
    }

    private Panel BuildFooter()
    {
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            BackColor = Surface,
            Padding = new Padding(22, 10, 22, 10)
        };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderLine, 1);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        footer.Controls.Add(new Label
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.75f),
            ForeColor = TextMuted,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(0, 9, 0, 0),
            Text = "Hồ sơ chỉ đọc · Đồng bộ trực tiếp từ hệ thống HIS"
        });

        var btnClose = new Button
        {
            Dock = DockStyle.Right,
            Width = 116,
            Height = 36,
            Text = "Đóng",
            FlatStyle = FlatStyle.Flat,
            BackColor = TealPrimary,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.75f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Click += (_, _) => Close();
        footer.Controls.Add(btnClose);
        return footer;
    }

    private void FilterVisits(string keyword)
    {
        var kw = (keyword ?? string.Empty).Trim();
        _filteredVisits = string.IsNullOrWhiteSpace(kw)
            ? new List<VisitItem>(_allVisits)
            : _allVisits.Where(v =>
                v.TypeDateLabel.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                v.Title.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                v.Subtitle.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        _lblVisitCount.Text = $"Lịch sử khám ({_filteredVisits.Count}/{_allVisits.Count})";
        if (_selectedVisit == null || !_filteredVisits.Contains(_selectedVisit))
        {
            _selectedVisit = _filteredVisits.FirstOrDefault();
            _activeTab = "tong";
            _selectedRoundIndex = 0;
        }
        RenderVisitCards();
        RenderSubTabsAndContent();
    }

    private void RenderVisitCards()
    {
        _visitListFlow.SuspendLayout();
        _visitListFlow.Controls.Clear();

        if (_filteredVisits.Count == 0)
        {
            _visitListFlow.Controls.Add(new Label
            {
                AutoSize = true,
                ForeColor = TextMuted,
                Padding = new Padding(4, 12, 4, 4),
                Text = "Không có đợt khám nào."
            });
            _visitListFlow.ResumeLayout();
            return;
        }

        foreach (var v in _filteredVisits)
        {
            bool isSelected = ReferenceEquals(v, _selectedVisit);
            var card = new Panel
            {
                Width = 236,
                AutoSize = true,
                MinimumSize = new Size(236, 74),
                BackColor = isSelected ? TealActiveBg : Surface,
                Padding = new Padding(11, 9, 11, 9),
                Margin = new Padding(0, 0, 0, 9),
                Cursor = Cursors.Hand
            };
            ClassicThemeHelper.AttachPanelBorder(card, isSelected ? TealPrimary : BorderLine, isSelected ? 2 : 1);

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var lblType = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(212, 0),
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                ForeColor = TealPrimary,
                UseMnemonic = false,
                Text = v.TypeDateLabel,
                Cursor = Cursors.Hand
            };
            var lblTitle = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(212, 0),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                UseMnemonic = false,
                Padding = new Padding(0, 2, 0, 2),
                Text = v.Title,
                Cursor = Cursors.Hand
            };
            var lblSub = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(212, 0),
                Font = new Font("Segoe UI", 8.5f, v.HasAlert ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = v.HasAlert ? DangerText : TextMuted,
                UseMnemonic = false,
                Text = v.Subtitle,
                Cursor = Cursors.Hand
            };

            void SelectThis(object? s, EventArgs e)
            {
                _selectedVisit = v;
                _activeTab = "tong";
                _selectedRoundIndex = 0;
                RenderVisitCards();
                RenderSubTabsAndContent();
            }

            card.Click += SelectThis;
            stack.Click += SelectThis;
            lblType.Click += SelectThis;
            lblTitle.Click += SelectThis;
            lblSub.Click += SelectThis;

            stack.Controls.Add(lblType, 0, 0);
            stack.Controls.Add(lblTitle, 0, 1);
            stack.Controls.Add(lblSub, 0, 2);
            card.Controls.Add(stack);
            _visitListFlow.Controls.Add(card);
        }

        _visitListFlow.ResumeLayout();
    }

    private void RenderSubTabsAndContent()
    {
        _subTabBar.SuspendLayout();
        _subTabBar.Controls.Clear();

        if (_selectedVisit == null)
        {
            _subTabBar.ResumeLayout();
            _contentHost.Controls.Clear();
            _contentHost.Controls.Add(new Label
            {
                AutoSize = true,
                ForeColor = TextMuted,
                Text = "Bệnh nhân chưa có hồ sơ khám hoặc điều trị nội trú nào."
            });
            return;
        }

        var tabs = _selectedVisit.IsInpatient
            ? new (string Id, string Label)[]
            {
                ("tong", "Tổng quan"),
                ("dien", "Diễn biến"),
                ("sinh", "Sinh hiệu"),
                ("thuoc", "Thuốc & CLS"),
                ("phi", "Viện phí")
            }
            : new (string Id, string Label)[]
            {
                ("tong", "Tổng quan"),
                ("sinh", "Sinh hiệu"),
                ("thuoc", "Thuốc & CLS"),
                ("phi", "Viện phí")
            };

        if (!tabs.Any(t => t.Id == _activeTab))
            _activeTab = "tong";

        foreach (var (id, label) in tabs)
        {
            bool isOn = id == _activeTab;
            var btn = new Button
            {
                AutoSize = true,
                MinimumSize = new Size(92, 42),
                Height = 42,
                Text = label,
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = isOn ? TealPrimary : TextMuted,
                Font = new Font("Segoe UI", 9.75f, FontStyle.Bold),
                Padding = new Padding(10, 0, 10, 0),
                Margin = new Padding(0, 0, 6, 0),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(230, 238, 242);
            btn.Paint += (s, e) =>
            {
                if (isOn)
                {
                    using var brush = new SolidBrush(TealPrimary);
                    e.Graphics.FillRectangle(brush, 4, btn.Height - 3, btn.Width - 8, 3);
                }
            };
            btn.Click += (_, _) =>
            {
                _activeTab = id;
                RenderSubTabsAndContent();
            };
            _subTabBar.Controls.Add(btn);
        }

        _subTabBar.ResumeLayout();
        RenderActiveTabBody();
    }

    private void RenderActiveTabBody()
    {
        _contentHost.SuspendLayout();
        _contentHost.Controls.Clear();

        if (_selectedVisit == null)
        {
            _contentHost.ResumeLayout();
            return;
        }

        Control content;
        if (_selectedVisit.IsInpatient && _selectedVisit.Inpatient != null)
        {
            var adm = _selectedVisit.Inpatient;
            content = _activeTab switch
            {
                "dien" => BuildInpatientRoundsView(adm),
                "sinh" => BuildInpatientVitalsView(adm),
                "thuoc" => BuildInpatientMedsView(adm),
                "phi" => BuildInpatientBillingView(adm),
                _ => BuildInpatientOverviewView(adm)
            };
        }
        else if (_selectedVisit.Outpatient != null)
        {
            var rec = _selectedVisit.Outpatient;
            content = _activeTab switch
            {
                "sinh" => BuildOutpatientVitalsView(rec),
                "thuoc" => BuildOutpatientMedsAndLabsView(rec),
                "phi" => BuildOutpatientBillingView(rec),
                _ => BuildOutpatientOverviewView(rec)
            };
        }
        else
        {
            content = new Label { AutoSize = true, Text = "Không có dữ liệu." };
        }

        content.Dock = DockStyle.Top;
        _contentHost.Controls.Add(content);
        _contentHost.ResumeLayout();
        _contentHost.AutoScrollPosition = new Point(0, 0);
    }

    // ==================== CARD & TABLE HELPERS ====================

    private static Panel CreateCard(Control inner, Padding? padding = null)
    {
        var card = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Surface,
            Padding = padding ?? new Padding(20, 16, 20, 18),
            Margin = new Padding(0, 0, 0, 14)
        };
        ClassicThemeHelper.AttachPanelBorder(card, BorderLine, 1);
        inner.Dock = DockStyle.Top;
        card.Controls.Add(inner);
        return card;
    }

    private static TableLayoutPanel CreateKeyValueTable(params (string Label, string Value, bool BoldValue, Color? ValueColor)[] rows)
    {
        var tbl = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            BackColor = Surface,
            Margin = new Padding(0)
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        for (int i = 0; i < rows.Length; i++)
        {
            tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tbl.Controls.Add(new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                UseMnemonic = false,
                Padding = new Padding(0, 5, 12, 5),
                Text = rows[i].Label
            }, 0, i);
            tbl.Controls.Add(new Label
            {
                AutoSize = true,
                MaximumSize = new Size(680, 0),
                Font = new Font("Segoe UI", 9.5f, rows[i].BoldValue ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = rows[i].ValueColor ?? TextPrimary,
                UseMnemonic = false,
                Padding = new Padding(0, 5, 0, 5),
                Text = string.IsNullOrWhiteSpace(rows[i].Value) ? "—" : rows[i].Value
            }, 1, i);
        }
        return tbl;
    }

    private static DataGridView CreateCleanTable()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Top,
            AutoGenerateColumns = false,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            TabStop = false,
            BackgroundColor = Surface,
            BorderStyle = BorderStyle.None,
            GridColor = RowDivider,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            EnableHeadersVisualStyles = false,
            Font = new Font("Segoe UI", 9.5f)
        };
        g.ColumnHeadersDefaultCellStyle.BackColor = TableHeadBg;
        g.ColumnHeadersDefaultCellStyle.ForeColor = TextPrimary;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = TableHeadBg;
        g.ColumnHeadersDefaultCellStyle.SelectionForeColor = TextPrimary;
        g.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9.25f, FontStyle.Bold);
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(10, 9, 10, 9);
        g.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        g.DefaultCellStyle.SelectionBackColor = TealActiveBg;
        g.DefaultCellStyle.SelectionForeColor = TextPrimary;
        g.DefaultCellStyle.Padding = new Padding(10, 8, 10, 8);
        g.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        return g;
    }

    private static void AddTableCol(DataGridView g, string prop, string header, float weight = 100f, DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft, int minWidth = 60)
    {
        g.Columns.Add(new DataGridViewTextBoxColumn
        {
            DataPropertyName = prop,
            HeaderText = header,
            FillWeight = weight,
            MinimumWidth = minWidth,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = align, WrapMode = DataGridViewTriState.True }
        });
    }

    // ==================== INPATIENT TABS ====================

    private Control BuildInpatientOverviewView(PatientInpatientHistoryItemDto a)
    {
        var summaryRaw = (a.DischargeSummary ?? string.Empty).Trim();
        var cleanSummary = summaryRaw.StartsWith("[Hình thức:", StringComparison.OrdinalIgnoreCase)
            ? summaryRaw[(summaryRaw.IndexOf(']') + 1)..].Trim()
            : summaryRaw;

        return CreateCard(CreateKeyValueTable(
            ("Mã hồ sơ", a.AdmissionCode, true, TealPrimary),
            ("Khoa / giường", $"{a.DepartmentName} · {a.RoomBed} · {a.AttendingDoctorName}", false, null),
            ("Nằm viện", $"{a.AdmissionDate:dd/MM/yyyy HH:mm} → {(a.DischargeDate.HasValue ? a.DischargeDate.Value.ToString("dd/MM/yyyy HH:mm") : "Đang điều trị")}", false, null),
            ("Trạng thái", a.StatusLabel, true, a.StatusLabel == "Đã xuất viện" ? OkText : WarnText),
            ("Chẩn đoán vào", a.InitialDiagnosis, false, null),
            ("Chẩn đoán ra", a.DischargeDiagnosis ?? "Chưa cập nhật", true, null),
            ("Tình trạng & lời dặn", string.IsNullOrWhiteSpace(cleanSummary) ? "Chưa có tóm tắt ra viện" : cleanSummary, false, null)
        ));
    }

    private Control BuildInpatientRoundsView(PatientInpatientHistoryItemDto a)
    {
        var sorted = a.DailyRecords.OrderBy(r => r.ExamDateTime).ToList();
        if (sorted.Count == 0)
            return CreateCard(new Label { AutoSize = true, ForeColor = TextMuted, Text = "Chưa có lượt thăm khám nội trú nào." });

        if (_selectedRoundIndex < 0 || _selectedRoundIndex >= sorted.Count)
            _selectedRoundIndex = sorted.Count - 1;

        var dayMap = new Dictionary<DateOnly, int>();
        var roundLabels = new List<(int Index, string TimeLabel, string Doctor, string ShortText, PatientInpatientHistoryRecordDto Rec)>();
        for (int i = 0; i < sorted.Count; i++)
        {
            var r = sorted[i];
            var d = DateOnly.FromDateTime(r.ExamDateTime);
            if (!dayMap.TryGetValue(d, out int dayNum))
            {
                dayNum = dayMap.Count + 1;
                dayMap[d] = dayNum;
            }
            string shortText = !string.IsNullOrWhiteSpace(r.ProgressNotes)
                ? r.ProgressNotes
                : (r.Diagnosis ?? "Lượt thăm khám nội trú");
            if (shortText.Length > 72) shortText = shortText[..72] + "…";
            roundLabels.Add((i, $"Ngày {dayNum} · {r.ExamDateTime:dd/MM HH:mm}", r.DoctorName, shortText, r));
        }

        var wrap = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = BgCanvas
        };
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Top card: clickable rounds list
        var listPanel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Surface,
            Margin = new Padding(0)
        };
        listPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        for (int i = 0; i < roundLabels.Count; i++)
        {
            var item = roundLabels[i];
            bool isOn = item.Index == _selectedRoundIndex;
            var rowPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 3,
                BackColor = isOn ? TealActiveBg : Surface,
                Padding = new Padding(14, 10, 14, 10),
                Margin = new Padding(0),
                Cursor = Cursors.Hand
            };
            rowPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
            rowPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
            rowPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rowPanel.Paint += (_, e) =>
            {
                using var pen = new Pen(RowDivider, 1);
                e.Graphics.DrawLine(pen, 0, rowPanel.Height - 1, rowPanel.Width, rowPanel.Height - 1);
            };

            var l1 = new Label { AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = isOn ? TealPrimary : TextPrimary, Text = item.TimeLabel, UseMnemonic = false, Cursor = Cursors.Hand };
            var l2 = new Label { AutoSize = true, Font = new Font("Segoe UI", 9.5f), ForeColor = TextPrimary, Text = item.Doctor, UseMnemonic = false, Cursor = Cursors.Hand };
            var l3 = new Label { AutoSize = true, Font = new Font("Segoe UI", 9.5f), ForeColor = TextMuted, Text = item.ShortText, UseMnemonic = false, Cursor = Cursors.Hand };

            int capturedIdx = item.Index;
            void PickRound(object? s, EventArgs e)
            {
                _selectedRoundIndex = capturedIdx;
                RenderActiveTabBody();
            }

            rowPanel.Click += PickRound;
            l1.Click += PickRound;
            l2.Click += PickRound;
            l3.Click += PickRound;

            rowPanel.Controls.Add(l1, 0, 0);
            rowPanel.Controls.Add(l2, 1, 0);
            rowPanel.Controls.Add(l3, 2, 0);
            listPanel.Controls.Add(rowPanel, 0, i);
        }

        var topCard = CreateCard(listPanel, new Padding(0));
        wrap.Controls.Add(topCard, 0, 0);

        // Bottom card: selected round full clinical detail
        var cur = sorted[_selectedRoundIndex];
        var detailCard = CreateCard(CreateKeyValueTable(
            ("Chẩn đoán", cur.Diagnosis ?? "—", true, null),
            ("Triệu chứng", cur.Symptoms ?? "Không ghi nhận", false, null),
            ("Khám lâm sàng", cur.ClinicalExamination ?? "Không ghi nhận", false, null),
            ("Diễn biến", cur.ProgressNotes ?? "—", false, null),
            ("Y lệnh", cur.TreatmentPlan ?? "Không có y lệnh bổ sung", false, TealPrimary)
        ));
        wrap.Controls.Add(detailCard, 0, 1);
        return wrap;
    }

    private Control BuildInpatientVitalsView(PatientInpatientHistoryItemDto a)
    {
        var vitals = a.VitalSigns ?? Array.Empty<PatientInpatientVitalSignDto>();
        if (vitals.Count == 0)
            return CreateCard(new Label { AutoSize = true, ForeColor = TextMuted, Text = "Chưa có dữ liệu sinh hiệu theo dõi trong đợt điều trị này." });

        var g = CreateCleanTable();
        AddTableCol(g, "ThoiGian", "Thời gian", 110, minWidth: 100);
        AddTableCol(g, "Mach", "Mạch", 65, minWidth: 60);
        AddTableCol(g, "HuyetAp", "Huyết áp", 78, minWidth: 72);
        AddTableCol(g, "NhietDo", "Nhiệt độ", 75, minWidth: 70);
        AddTableCol(g, "NhipTho", "Nhịp thở", 72, minWidth: 68);
        AddTableCol(g, "SpO2", "SpO2", 62, minWidth: 56);
        AddTableCol(g, "CanNang", "Cân nặng", 72, minWidth: 68);
        AddTableCol(g, "GhiChu", "Ghi chú / Người đo", 160, minWidth: 120);

        g.DataSource = vitals.Select(v => new
        {
            ThoiGian = v.RecordedAt.ToString("dd/MM HH:mm"),
            Mach = v.Pulse.HasValue ? $"{v.Pulse}" : "—",
            HuyetAp = v.SystolicBp.HasValue && v.DiastolicBp.HasValue ? $"{v.SystolicBp}/{v.DiastolicBp}" : "—",
            NhietDo = v.Temperature.HasValue ? $"{v.Temperature:0.0} °C" : "—",
            NhipTho = v.RespiratoryRate.HasValue ? $"{v.RespiratoryRate}" : "—",
            SpO2 = v.Spo2.HasValue ? $"{v.Spo2}%" : "—",
            CanNang = v.Weight.HasValue ? $"{v.Weight:0.#} kg" : "—",
            GhiChu = string.IsNullOrWhiteSpace(v.Notes) ? v.RecordedBy : $"{v.Notes} ({v.RecordedBy})"
        }).ToList();

        g.RowPrePaint += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= vitals.Count) return;
            var v = vitals[e.RowIndex];
            bool bad = v.Spo2 is < 95 || v.Temperature is >= 38.0m || v.Pulse is > 100 or < 60 || v.SystolicBp >= 140 || v.DiastolicBp >= 90;
            if (bad)
            {
                g.Rows[e.RowIndex].DefaultCellStyle.ForeColor = DangerText;
                g.Rows[e.RowIndex].DefaultCellStyle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            }
        };

        g.Height = Math.Min(360, 48 + vitals.Count * 42);
        return CreateCard(g, new Padding(0));
    }

    private Control BuildInpatientMedsView(PatientInpatientHistoryItemDto a)
    {
        var charges = a.BillingSummary?.ChargeLines
            .Where(c => c.Category != "Tiền giường")
            .ToList() ?? new List<PatientInpatientChargeLineDto>();

        if (charges.Count == 0)
            return CreateCard(new Label { AutoSize = true, ForeColor = TextMuted, Text = "Chưa có thuốc nội trú hoặc chỉ định CLS phát sinh riêng trong đợt nằm viện này (xem thêm y lệnh trong tab Diễn biến)." });

        var g = CreateCleanTable();
        AddTableCol(g, "Nhom", "Nhóm", 110, minWidth: 95);
        AddTableCol(g, "NoiDung", "Tên thuốc / Dịch vụ CLS", 260, minWidth: 180);
        AddTableCol(g, "SL", "SL", 55, DataGridViewContentAlignment.MiddleRight, minWidth: 45);
        AddTableCol(g, "ThanhTien", "Thành tiền", 100, DataGridViewContentAlignment.MiddleRight, minWidth: 90);

        g.DataSource = charges.Select(c => new
        {
            Nhom = c.Category,
            NoiDung = c.Description,
            SL = c.Quantity,
            ThanhTien = $"{c.Amount:N0}đ"
        }).ToList();
        g.Height = Math.Min(340, 48 + charges.Count * 38);
        return CreateCard(g, new Padding(0));
    }

    private Control BuildInpatientBillingView(PatientInpatientHistoryItemDto a)
    {
        var b = a.BillingSummary;
        if (b == null)
            return CreateCard(new Label { AutoSize = true, ForeColor = TextMuted, Text = "Chưa có thông tin viện phí cho đợt điều trị này." });

        var rows = new List<(string Left, string Right, bool Bold, Color? RightColor)>
        {
            ($"Hóa đơn {b.InvoiceNumber ?? "Chưa chốt"}", b.PaymentStatusLabel, true, b.PaymentStatusLabel == "Đã quyết toán" ? OkText : WarnText)
        };

        foreach (var c in b.ChargeLines)
            rows.Add((c.Description, $"{c.Amount:N0}đ", false, null));

        if (b.InsuranceCovered > 0)
            rows.Add(("Quỹ BHYT chi trả", $"-{b.InsuranceCovered:N0}đ", false, OkText));

        rows.Add(("Tổng, người bệnh trả", $"{b.PatientPayable:N0}đ", true, null));
        rows.Add(("Đã tạm ứng", $"{b.TotalDeposited:N0}đ", false, null));

        if (b.BalanceDue < 0)
            rows.Add(("Dự kiến hoàn trả bệnh nhân", $"{Math.Abs(b.BalanceDue):N0}đ", true, OkText));
        else if (b.BalanceDue > 0)
            rows.Add(("Còn phải thanh toán", $"{b.BalanceDue:N0}đ", true, DangerText));
        else
            rows.Add(("Số dư sau quyết toán", "0đ", true, OkText));

        return CreateCard(BuildTwoColumnLedger(rows));
    }

    // ==================== OUTPATIENT TABS ====================

    private Control BuildOutpatientOverviewView(PatientMedicalRecordItemDto r)
    {
        string diag = string.IsNullOrWhiteSpace(r.PrimaryDiagnosisCode)
            ? (r.PrimaryDiagnosisDesc ?? "Chưa cập nhật")
            : $"[{r.PrimaryDiagnosisCode}] {r.PrimaryDiagnosisDesc}";

        return CreateCard(CreateKeyValueTable(
            ("Mã hồ sơ", r.AppointmentCode, true, TealPrimary),
            ("Thời gian / khoa", $"{r.ExamDate:dd/MM/yyyy HH:mm} · {r.DepartmentName} {r.RoomNumber} · {r.DoctorName}", false, null),
            ("Lý do khám", r.VisitReason ?? "—", false, null),
            ("Triệu chứng", r.Symptoms ?? "Không ghi nhận", false, null),
            ("Khám lâm sàng", r.ClinicalExamination ?? "Không ghi nhận", false, null),
            ("Chẩn đoán chính", diag, true, null),
            ("Chẩn đoán phụ", r.SecondaryDiagnosis ?? "Không có", false, null),
            ("Kết luận", r.Conclusion ?? "Không có", false, null),
            ("Tái khám", r.FollowUpDate.HasValue ? r.FollowUpDate.Value.ToString("dd/MM/yyyy") : "Chưa hẹn ngày", r.FollowUpDate.HasValue, r.FollowUpDate.HasValue ? TealPrimary : null)
        ));
    }

    private Control BuildOutpatientVitalsView(PatientMedicalRecordItemDto r)
    {
        if (r.VitalSigns == null)
            return CreateCard(new Label { AutoSize = true, ForeColor = TextMuted, Text = "Chưa ghi nhận sinh hiệu trong lượt khám này." });

        var v = r.VitalSigns;
        var alerts = new List<string>();
        if (v.Spo2 is < 90) alerts.Add("SpO2 rất thấp");
        else if (v.Spo2 is < 95) alerts.Add("SpO2 thấp");
        if (v.Pulse is > 100) alerts.Add("mạch cao");
        else if (v.Pulse is < 60) alerts.Add("mạch thấp");
        if (v.RespiratoryRate is > 20) alerts.Add("nhịp thở cao");
        if (v.SystolicBp >= 140) alerts.Add("huyết áp tâm thu cao");
        if (v.DiastolicBp >= 90) alerts.Add("huyết áp tâm trương cao");
        if (v.Temperature is >= 37.5m) alerts.Add("nhiệt độ cao");

        bool hasAlert = alerts.Count > 0;

        var g = CreateCleanTable();
        AddTableCol(g, "ThoiGian", "Thời gian", 110, minWidth: 100);
        AddTableCol(g, "Mach", "Mạch", 70, minWidth: 62);
        AddTableCol(g, "HuyetAp", "Huyết áp", 80, minWidth: 74);
        AddTableCol(g, "NhietDo", "Nhiệt độ", 80, minWidth: 74);
        AddTableCol(g, "NhipTho", "Nhịp thở", 75, minWidth: 70);
        AddTableCol(g, "SpO2", "SpO2", 65, minWidth: 58);
        AddTableCol(g, "CanNang", "Cân nặng", 80, minWidth: 74);

        g.DataSource = new[]
        {
            new
            {
                ThoiGian = r.ExamDate.ToString("dd/MM HH:mm"),
                Mach = v.Pulse.HasValue ? $"{v.Pulse}" : "—",
                HuyetAp = v.SystolicBp.HasValue && v.DiastolicBp.HasValue ? $"{v.SystolicBp}/{v.DiastolicBp}" : "—",
                NhietDo = v.Temperature.HasValue ? $"{v.Temperature:0.0} °C" : "—",
                NhipTho = v.RespiratoryRate.HasValue ? $"{v.RespiratoryRate}" : "—",
                SpO2 = v.Spo2.HasValue ? $"{v.Spo2}%" : "—",
                CanNang = v.Weight.HasValue ? $"{v.Weight:0.#} kg" : "—"
            }
        };
        if (hasAlert)
        {
            g.DefaultCellStyle.ForeColor = DangerText;
            g.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        }
        g.Height = 90;

        var wrap = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = BgCanvas
        };
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        wrap.Controls.Add(CreateCard(g, new Padding(0)), 0, 0);
        wrap.Controls.Add(new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI", 9.25f, hasAlert ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = hasAlert ? DangerText : OkText,
            Padding = new Padding(4, 2, 0, 0),
            Text = hasAlert ? $"Bất thường: {string.Join("; ", alerts)}." : "Các chỉ số sinh hiệu trong giới hạn bình thường."
        }, 0, 1);

        return wrap;
    }

    private Control BuildOutpatientMedsAndLabsView(PatientMedicalRecordItemDto r)
    {
        var wrap = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = BgCanvas
        };
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Card 1: Đơn thuốc
        var rxItems = r.Prescriptions.SelectMany(p => p.Items).ToList();
        if (rxItems.Count == 0)
        {
            wrap.Controls.Add(CreateCard(new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Text = "Đơn thuốc: không kê đơn"
            }), 0, 0);
        }
        else
        {
            var g = CreateCleanTable();
            AddTableCol(g, "Thuoc", "Tên thuốc", 180, minWidth: 130);
            AddTableCol(g, "SL", "SL", 65, minWidth: 55);
            AddTableCol(g, "Lieu", "Liều dùng", 120, minWidth: 95);
            AddTableCol(g, "Ngay", "Số ngày", 70, minWidth: 65);
            AddTableCol(g, "CachDung", "Cách dùng", 170, minWidth: 130);
            g.DataSource = rxItems.Select(i => new
            {
                Thuoc = i.MedicationName,
                SL = $"{i.Quantity} {i.Unit}".Trim(),
                Lieu = i.Dosage ?? "—",
                Ngay = i.DurationDays.HasValue ? $"{i.DurationDays} ngày" : "—",
                CachDung = i.UsageInstructions ?? "—"
            }).ToList();
            g.Height = Math.Min(260, 48 + rxItems.Count * 38);
            wrap.Controls.Add(CreateCard(g, new Padding(0)), 0, 0);
        }

        // Card 2: Cận lâm sàng
        if (r.LabOrders.Count == 0)
        {
            wrap.Controls.Add(CreateCard(new Label
            {
                AutoSize = true,
                ForeColor = TextMuted,
                Text = "Cận lâm sàng: không có chỉ định"
            }), 0, 1);
        }
        else
        {
            var labStack = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                BackColor = Surface,
                Margin = new Padding(0)
            };
            labStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < r.LabOrders.Count; i++)
            {
                var l = r.LabOrders[i];
                bool isDone = l.Status == "Đã có kết quả";
                var text = $"{l.ServiceName}  ·  [{l.Status}]";
                if (!string.IsNullOrWhiteSpace(l.Result)) text += $"\r\nKết luận: {l.Result}";
                if (l.ResultItems != null && l.ResultItems.Count > 0)
                {
                    foreach (var pt in l.ResultItems)
                        text += $"\r\n  • {pt.ParameterName}: {pt.Value} {pt.Unit} (Tham chiếu: {pt.ReferenceRange ?? "—"}){(pt.IsAbnormal ? " [BẤT THƯỜNG]" : "")}";
                }

                var lbl = new Label
                {
                    AutoSize = true,
                    MaximumSize = new Size(820, 0),
                    Font = new Font("Segoe UI", 9.5f, isDone ? FontStyle.Regular : FontStyle.Bold),
                    ForeColor = isDone ? TextPrimary : WarnText,
                    UseMnemonic = false,
                    Padding = new Padding(0, i == 0 ? 0 : 10, 0, 10),
                    Text = text
                };
                labStack.Controls.Add(lbl, 0, i);
            }
            wrap.Controls.Add(CreateCard(labStack), 0, 1);
        }

        return wrap;
    }

    private Control BuildOutpatientBillingView(PatientMedicalRecordItemDto r)
    {
        var b = r.BillingSummary;
        if (b == null)
            return CreateCard(new Label { AutoSize = true, ForeColor = TextMuted, Text = "Chưa phát sinh hóa đơn cho lượt khám này." });

        var rows = new List<(string Left, string Right, bool Bold, Color? RightColor)>
        {
            ($"Hóa đơn {b.InvoiceNumber}", b.PaymentStatusLabel, true, b.PaymentStatusLabel == "Đã thanh toán" ? OkText : WarnText)
        };

        foreach (var it in b.Items)
            rows.Add(($"[{it.Category}] {it.Description}", $"{it.Amount:N0}đ", false, null));

        if (b.InsuranceCovered > 0)
            rows.Add(("Quỹ BHYT chi trả", $"-{b.InsuranceCovered:N0}đ", false, OkText));

        rows.Add(("Tổng, người bệnh trả", $"{b.PatientPayable:N0}đ", true, null));
        rows.Add(("Đã thanh toán", $"{b.TotalPaid:N0}đ", true, OkText));

        return CreateCard(BuildTwoColumnLedger(rows));
    }

    private static TableLayoutPanel BuildTwoColumnLedger(List<(string Left, string Right, bool Bold, Color? RightColor)> rows)
    {
        var tbl = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            BackColor = Surface,
            Margin = new Padding(0)
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));

        for (int i = 0; i < rows.Count; i++)
        {
            tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tbl.Controls.Add(new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f, rows[i].Bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = TextPrimary,
                UseMnemonic = false,
                Padding = new Padding(0, 6, 12, 6),
                Text = rows[i].Left
            }, 0, i);
            tbl.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Segoe UI", 9.5f, rows[i].Bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = rows[i].RightColor ?? TextPrimary,
                UseMnemonic = false,
                Padding = new Padding(0, 6, 0, 6),
                Text = rows[i].Right
            }, 1, i);
        }
        return tbl;
    }
}
