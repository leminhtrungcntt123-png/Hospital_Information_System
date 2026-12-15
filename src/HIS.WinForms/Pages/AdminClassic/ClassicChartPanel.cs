using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed record ChartSeriesPoint(string Label, decimal Value);

public enum ClassicChartKind
{
    Bar,
    Pie
}

/// <summary>
/// Panel vẽ biểu đồ cột / tròn bằng GDI+ theo bảng màu DevExpress Classic.
/// </summary>
public sealed class ClassicChartPanel : Panel
{
    private static readonly Color[] PiePalette =
    {
        ThemeColors.PrimaryBlue,
        ThemeColors.Warning,
        ThemeColors.Success,
        ThemeColors.ChartPurple,
        ThemeColors.DarkBlue
    };

    private IReadOnlyList<ChartSeriesPoint> _points = Array.Empty<ChartSeriesPoint>();
    private ClassicChartKind _kind = ClassicChartKind.Bar;
    private string _emptyText = "Chưa có dữ liệu biểu đồ";

    public ClassicChartPanel(ClassicChartKind kind)
    {
        _kind = kind;
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.PanelBackground;
        DoubleBuffered = true;
        Resize += (_, _) => Invalidate();
    }

    public void SetData(IReadOnlyList<ChartSeriesPoint> points, ClassicChartKind? kind = null, string? emptyText = null)
    {
        _points = points;
        if (kind.HasValue)
        {
            _kind = kind.Value;
        }
        if (emptyText != null)
        {
            _emptyText = emptyText;
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ThemeColors.PanelBackground);

        if (_points.Count == 0 || _points.All(p => p.Value <= 0))
        {
            using var brush = new SolidBrush(ThemeColors.MutedText);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(_emptyText, ClassicThemeHelper.BodyFont, brush, ClientRectangle, sf);
            return;
        }

        if (_kind == ClassicChartKind.Bar)
        {
            DrawBarChart(g);
        }
        else
        {
            DrawPieChart(g);
        }
    }

    private void DrawBarChart(Graphics g)
    {
        var area = new Rectangle(48, 18, Math.Max(40, Width - 64), Math.Max(40, Height - 48));
        decimal maxVal = Math.Max(1m, _points.Max(p => p.Value));

        using var gridPen = new Pen(ThemeColors.GridBorder, 1);
        using var axisPen = new Pen(ThemeColors.Border, 1.5f);
        using var textBrush = new SolidBrush(ThemeColors.MutedText);
        using var valBrush = new SolidBrush(ThemeColors.DarkBlue);
        using var barBrush = new SolidBrush(ThemeColors.PrimaryBlue);
        using var smallFont = new Font("Segoe UI", 8.5F, FontStyle.Regular);
        using var boldFont = new Font("Segoe UI", 8.5F, FontStyle.Bold);

        // Đường lưới ngang
        for (int i = 0; i <= 4; i++)
        {
            int y = area.Bottom - (int)(area.Height * (i / 4.0));
            g.DrawLine(gridPen, area.Left, y, area.Right, y);
            decimal tick = maxVal * i / 4m;
            string tickText = tick >= 1_000_000m ? $"{tick / 1_000_000m:0.#}M" : tick >= 1_000m ? $"{tick / 1_000m:0.#}K" : $"{tick:0}";
            g.DrawString(tickText, smallFont, textBrush, 4, y - 7);
        }

        g.DrawLine(axisPen, area.Left, area.Top, area.Left, area.Bottom);
        g.DrawLine(axisPen, area.Left, area.Bottom, area.Right, area.Bottom);

        int count = _points.Count;
        float slotWidth = area.Width / (float)count;
        float barWidth = Math.Min(42f, Math.Max(12f, slotWidth * 0.56f));

        for (int i = 0; i < count; i++)
        {
            var pt = _points[i];
            float ratio = (float)(pt.Value / maxVal);
            float barH = Math.Max(2f, area.Height * ratio);
            float x = area.Left + i * slotWidth + (slotWidth - barWidth) / 2f;
            float y = area.Bottom - barH;

            g.FillRectangle(barBrush, x, y, barWidth, barH);

            string shortVal = pt.Value >= 1_000_000m ? $"{pt.Value / 1_000_000m:0.#}M" : pt.Value >= 1_000m ? $"{pt.Value / 1_000m:0.#}K" : $"{pt.Value:0}";
            var valSize = g.MeasureString(shortVal, boldFont);
            if (y - valSize.Height >= 2)
            {
                g.DrawString(shortVal, boldFont, valBrush, x + (barWidth - valSize.Width) / 2f, y - valSize.Height - 1);
            }

            var lblSize = g.MeasureString(pt.Label, smallFont);
            g.DrawString(pt.Label, smallFont, textBrush, x + (barWidth - lblSize.Width) / 2f, area.Bottom + 4);
        }
    }

    private void DrawPieChart(Graphics g)
    {
        decimal total = _points.Sum(p => Math.Max(0m, p.Value));
        if (total <= 0)
        {
            return;
        }

        int diameter = Math.Max(60, Math.Min(Height - 24, (int)(Width * 0.45) - 16));
        var pieRect = new Rectangle(14, (Height - diameter) / 2, diameter, diameter);
        int legendX = pieRect.Right + 16;
        int legendY = 16;

        using var smallFont = new Font("Segoe UI", 8.5F, FontStyle.Regular);
        using var textBrush = new SolidBrush(ThemeColors.Text);
        using var borderPen = new Pen(ThemeColors.PanelBackground, 2f);

        float startAngle = -90f;
        for (int i = 0; i < _points.Count; i++)
        {
            var pt = _points[i];
            if (pt.Value <= 0)
            {
                continue;
            }

            float sweep = (float)(pt.Value / total) * 360f;
            var color = PiePalette[i % PiePalette.Length];
            using var sliceBrush = new SolidBrush(color);

            g.FillPie(sliceBrush, pieRect, startAngle, sweep);
            g.DrawPie(borderPen, pieRect, startAngle, sweep);
            startAngle += sweep;

            if (legendY + 18 < Height - 6 && legendX + 40 < Width)
            {
                g.FillRectangle(sliceBrush, legendX, legendY + 2, 12, 12);
                double pct = (double)(pt.Value / total) * 100.0;
                string legendText = $"{pt.Label} ({pct:0.#}%)";
                var legendRect = new RectangleF(legendX + 18, legendY, Math.Max(20, Width - legendX - 24), 18);
                using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                g.DrawString(legendText, smallFont, textBrush, legendRect, sf);
                legendY += 20;
            }
        }
    }
}
