using System.Drawing;
using System.Windows.Forms;

namespace HIS.WinForms.Controls;

internal static class UiHelpers
{
    internal static Button CreateButton(string text, Color backColor, Color foreColor, int width = 130, int height = 34)
    {
        var btn = new Button
        {
            Text = text,
            Size = new Size(width, height),
            BackColor = backColor,
            ForeColor = foreColor,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0)
        };
        btn.FlatAppearance.BorderSize = backColor == Theme.Surface ? 1 : 0;
        if (backColor == Theme.Surface)
        {
            btn.FlatAppearance.BorderColor = Theme.Line;
        }
        return btn;
    }

    internal static Panel CreatePageHeader(string title, string subtitle)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 68,
            BackColor = Theme.Canvas
        };

        var lblTitle = new Label
        {
            Text = title,
            AutoSize = true,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = Theme.Navy,
            Location = new Point(0, 2),
            UseMnemonic = false
        };

        var lblSub = new Label
        {
            Text = subtitle,
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = Theme.Muted,
            Location = new Point(2, 38),
            UseMnemonic = false
        };

        panel.Controls.Add(lblTitle);
        panel.Controls.Add(lblSub);
        return panel;
    }

    internal static DataGridView CreateGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            BackgroundColor = Theme.Surface,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            GridColor = Theme.Canvas,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ReadOnly = true,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            EnableHeadersVisualStyles = false,
            Font = new Font("Segoe UI", 9F)
        };

        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(245, 247, 250),
            ForeColor = Theme.Navy,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Alignment = DataGridViewContentAlignment.MiddleLeft
        };
        grid.ColumnHeadersHeight = 36;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            SelectionBackColor = Theme.BlueSoft,
            SelectionForeColor = Theme.Navy
        };
        grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(250, 251, 253),
            ForeColor = Theme.Text,
            SelectionBackColor = Theme.BlueSoft,
            SelectionForeColor = Theme.Navy
        };
        grid.RowTemplate.Height = 36;
        return grid;
    }
}

public sealed class UiDbGate
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly AsyncLocal<int> _depth = new();

    public async Task RunAsync(Func<Task> action)
    {
        if (_depth.Value > 0)
        {
            await action();
            return;
        }

        await _gate.WaitAsync();
        _depth.Value++;
        try
        {
            await action();
        }
        finally
        {
            _depth.Value--;
            _gate.Release();
        }
    }
}
