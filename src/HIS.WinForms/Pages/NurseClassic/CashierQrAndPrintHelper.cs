using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using HIS.BLL.Services;
using QRCoder;
using System.Text;
using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.WinForms.Pages.NurseClassic;

internal static class CashierQrAndPrintHelper
{
    internal static byte[] RenderQr(CashierQrQuote quote)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(quote.Payload, QRCodeGenerator.ECCLevel.M);
        using var qr = new PngByteQRCode(data);
        // Keep four quiet modules on every edge and draw whole pixels per module.
        return qr.GetGraphic(Math.Max(1, 312 / data.ModuleMatrix.Count));
    }

    internal static async Task<string?> ConfirmTransferAsync(
        IWin32Window owner, CashierQrService? service, int actorId, CashierQrPurpose purpose,
        int recordId, int patientId, decimal amount, string patientName, string? reference = null)
    {
        if (service == null)
        {
            MessageBox.Show(owner, "Chưa cấu hình dịch vụ VietQR.");
            return null;
        }
        var result = await service.PrepareAsync(actorId, purpose, recordId, patientId, amount);
        if (!result.IsSuccess)
        {
            MessageBox.Show(owner, result.Error.Message, "Không thể tạo VietQR", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        var quote = result.Value!;
        using var stream = new MemoryStream(RenderQr(quote));
        using var image = Image.FromStream(stream);
        var title = purpose switch
        {
            CashierQrPurpose.OutpatientPayment => "Thanh toán ngoại trú",
            CashierQrPurpose.OutpatientDeposit => "Tạm ứng ngoại trú",
            CashierQrPurpose.InpatientDeposit => "Tạm ứng nội trú",
            _ => "Quyết toán nội trú"
        };
        using var amountFont = new Font("Segoe UI", 21, FontStyle.Bold);
        using var dialog = new Form
        {
            Text = $"VietQR · {title}",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96, 96),
            ClientSize = new Size(776, 496),
            Font = ClassicThemeHelper.BodyFont,
            BackColor = ThemeColors.ContentBackground
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(20, 0, 20, 0)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 352));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));

        static Label Caption(string text, Font font, Color color) => new()
        {
            Text = text, Font = font, ForeColor = color, UseMnemonic = false, AutoEllipsis = true,
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
        };

        var person = Caption(patientName, ClassicThemeHelper.TitleFont, ThemeColors.DarkBlue);
        var total = Caption($"{quote.Amount:N0} đ", amountFont, ThemeColors.PrimaryBlue);
        total.TextAlign = ContentAlignment.MiddleRight;
        layout.Controls.Add(person, 0, 0);
        layout.Controls.Add(total, 1, 0);

        // The image is centered at native resolution inside a square white panel.
        var qrFrame = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0, 0, 8, 0) };
        qrFrame.Controls.Add(new PictureBox
        {
            Dock = DockStyle.Fill, Image = image, SizeMode = PictureBoxSizeMode.CenterImage,
            AccessibleName = "VietQR chuyển khoản"
        });
        layout.Controls.Add(qrFrame, 0, 1);

        var details = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Color.White, ColumnCount = 1, RowCount = 8,
            Margin = new Padding(8, 0, 0, 0), Padding = new Padding(20, 12, 20, 12)
        };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Field(string label, string value, int row)
        {
            details.RowStyles.Add(new RowStyle(SizeType.Percent, 9));
            details.RowStyles.Add(new RowStyle(SizeType.Percent, 15));
            details.Controls.Add(Caption(label, ClassicThemeHelper.BodyFont, ThemeColors.MutedText), 0, row);
            details.Controls.Add(Caption(value, ClassicThemeHelper.GroupHeaderFont, ThemeColors.DarkBlue), 0, row + 1);
        }
        Field("Ngân hàng · Số tài khoản", $"{quote.Bank}   {quote.Account}", 0);
        Field("Người thụ hưởng", quote.Holder, 2);
        Field("Nội dung chuyển khoản", quote.Message, 4);
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 11));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 17));
        details.Controls.Add(Caption("Mã giao dịch ngân hàng", ClassicThemeHelper.BodyBoldFont, ThemeColors.Text), 0, 6);
        var input = new TextBox
        {
            Dock = DockStyle.Top, MaxLength = 30, Text = reference ?? "", Margin = new Padding(0, 4, 0, 0),
            PlaceholderText = "Nhập mã sau khi đối chiếu tiền về", AccessibleName = "Mã giao dịch ngân hàng"
        };
        details.Controls.Add(input, 0, 7);
        layout.Controls.Add(details, 1, 1);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
            Margin = Padding.Empty, Padding = new Padding(0, 16, 0, 0)
        };
        var confirm = new Button
        {
            Text = "Xác nhận đã nhận tiền", DialogResult = DialogResult.OK, Size = new Size(218, 40),
            Font = ClassicThemeHelper.BodyBoldFont, FlatStyle = FlatStyle.Flat, ForeColor = Color.White,
            Margin = Padding.Empty
        };
        confirm.FlatAppearance.BorderSize = 0;
        var cancel = new Button
        {
            Text = "Hủy", DialogResult = DialogResult.Cancel, Size = new Size(100, 40),
            Margin = new Padding(0, 0, 12, 0), BackColor = Color.White, FlatStyle = FlatStyle.Flat
        };
        cancel.FlatAppearance.BorderColor = ThemeColors.Divider;
        void UpdateConfirmation()
        {
            confirm.Enabled = !string.IsNullOrWhiteSpace(input.Text);
            confirm.BackColor = confirm.Enabled ? ThemeColors.PrimaryBlue : Color.FromArgb(218, 226, 236);
        }
        UpdateConfirmation();
        input.TextChanged += (_, _) => UpdateConfirmation();
        buttons.Controls.AddRange([confirm, cancel]);
        layout.Controls.Add(buttons, 0, 2);
        layout.SetColumnSpan(buttons, 2);
        dialog.Controls.Add(layout);
        dialog.CancelButton = cancel;
        return dialog.ShowDialog(owner) == DialogResult.OK ? input.Text.Trim() : null;
    }

    public static Control BuildOutpatientInvoiceSheetControl(InvoiceDetailDto detail, string cashierFallback)
    {
        int paperWidth = 760;
        int estimatedHeight = Math.Max(780, 560 + detail.Items.Count * 24 + (detail.PatientDeposits?.Count ?? 0) * 20);

        var scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.FromArgb(220, 226, 234),
            Padding = new Padding(16)
        };

        var paper = new Panel
        {
            Width = paperWidth,
            Height = estimatedHeight,
            BackColor = Color.White,
            Location = new Point(16, 12)
        };
        paper.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            DrawHospitalInvoiceDocument(e.Graphics, new Rectangle(24, 20, paperWidth - 48, estimatedHeight - 40), detail, cashierFallback);
            using var border = new Pen(Color.FromArgb(165, 175, 190), 1);
            e.Graphics.DrawRectangle(border, 0, 0, paper.Width - 1, paper.Height - 1);
        };

        scrollHost.Resize += (_, _) =>
        {
            paper.Left = Math.Max(16, (scrollHost.ClientSize.Width - paper.Width) / 2);
        };
        scrollHost.Controls.Add(paper);
        return scrollHost;
    }

    public static void DrawHospitalInvoiceDocument(Graphics g, Rectangle bounds, InvoiceDetailDto detail, string cashierFallback)
    {
        DrawPage(g, bounds, detail, cashierFallback, 0, detail.Items.Count);
    }

    private static void DrawPage(Graphics g, Rectangle bounds, InvoiceDetailDto detail, string cashierFallback,
        int start, int end)
    {
        float x = bounds.Left;
        float y = bounds.Top;
        float w = bounds.Width;

        using var fHospital = new Font("Times New Roman", 9.5F, FontStyle.Bold);
        using var fTitle = new Font("Times New Roman", 13F, FontStyle.Bold);
        using var fItalic = new Font("Times New Roman", 9.5F, FontStyle.Italic);
        using var fBold = new Font("Times New Roman", 9.5F, FontStyle.Bold);
        using var fBody = new Font("Times New Roman", 9.5F, FontStyle.Regular);
        using var fSmall = new Font("Times New Roman", 8.5F, FontStyle.Regular);
        using var fSmallBold = new Font("Times New Roman", 8.5F, FontStyle.Bold);
        using var black = new SolidBrush(Color.Black);
        using var pen = new Pen(Color.Black, 0.9F);
        using var lightPen = new Pen(Color.FromArgb(140, 140, 140), 0.7F);

        // 1. Top Header: Left Hospital | Center Barcode | Right Codes
        g.DrawString("BỆNH VIỆN ĐA KHOA TRUNG TÂM\nPHÒNG TÀI CHÍNH KẾ TOÁN", fHospital, black, x, y);

        // Barcode in center
        float bcX = x + w * 0.36f;
        float bcW = 140;
        int seed = detail.AppointmentCode.GetHashCode();
        for (int i = 0; i < 42; i++)
        {
            float barW = ((seed + i * 13) & 1) == 0 ? 1.5f : 2.8f;
            float bx = bcX + i * 3.2f;
            if (bx + barW < bcX + bcW)
                g.FillRectangle(black, bx, y + 2, barW, 24);
        }
        g.DrawString(detail.AppointmentCode, fSmallBold, black,
            new RectangleF(bcX, y + 27, bcW, 14), new StringFormat { Alignment = StringAlignment.Center });

        string rightHeader = $"Số hóa đơn: {detail.InvoiceNumber}\nMã giao dịch: {detail.TransactionCode ?? "-"}\nMã bệnh nhân: {detail.PatientCode}";
        g.DrawString(rightHeader, fSmall, black,
            new RectangleF(x + w * 0.62f, y, w * 0.38f, 44), new StringFormat { Alignment = StringAlignment.Far });

        y += 48;

        // 2. Main Document Title
        string mainTitle = detail.Status == InvoiceStatus.Paid
            ? "PHIẾU THU TIỀN KIÊM BẢNG KÊ CHI PHÍ KHÁM BỆNH, CHỮA BỆNH"
            : "BẢNG KÊ CHI PHÍ KHÁM BỆNH, CHỮA BỆNH NGOẠI TRÚ";
        g.DrawString(mainTitle, fTitle, black, new RectangleF(x, y, w, 22), new StringFormat { Alignment = StringAlignment.Center });
        y += 22;
        string subTitle = detail.Status == InvoiceStatus.Paid ? "(Liên 2: Giao cho người bệnh)" : "(Bản đối chiếu trước khi thu tiền)";
        g.DrawString(subTitle, fItalic, black, new RectangleF(x, y, w, 16), new StringFormat { Alignment = StringAlignment.Center });
        y += 22;

        // 3. Patient Administrative Info
        g.DrawString("Họ tên người bệnh: ", fBody, black, x, y);
        g.DrawString(detail.PatientName.ToUpperInvariant(), fBold, black, x + 112, y);
        g.DrawString($"Ngày sinh: {detail.DateOfBirth:dd/MM/yyyy}", fBody, black, x + w * 0.54f, y);
        g.DrawString($"Giới tính: {detail.Gender}", fBody, black, x + w * 0.80f, y);
        y += 18;

        g.DrawString($"Điện thoại: {detail.PatientPhone}   |   Địa chỉ: {detail.Address ?? "Không ghi nhận"}", fBody, black, x, y);
        y += 18;
        g.DrawString($"Khoa khám: {detail.DepartmentName}   |   Bác sĩ: {detail.DoctorName}   |   Chẩn đoán: {detail.Diagnosis ?? "-"}", fBody, black, x, y);
        y += 20;

        // BHYT Box Row
        g.DrawString("Số thẻ BHYT:", fBody, black, x, y + 3);
        var cardRect = new RectangleF(x + 82, y, 165, 20);
        g.DrawRectangle(pen, cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        g.DrawString(detail.HasInsurance ? (detail.InsuranceCardNumber ?? "-") : "Không áp dụng", fBold, black,
            cardRect, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });

        string validRange = detail.HasInsurance
            ? $"Giá trị từ {detail.InsuranceValidFrom:dd/MM/yyyy} đến {detail.InsuranceValidTo:dd/MM/yyyy}"
            : detail.InsuranceValidity switch
            {
                InsuranceCardValidity.Expired => $"Thẻ hết hạn ({detail.InsuranceValidTo:dd/MM/yyyy})",
                InsuranceCardValidity.NotYetValid => $"Chưa đến hạn ({detail.InsuranceValidFrom:dd/MM/yyyy})",
                InsuranceCardValidity.Inactive => "Thẻ ngừng hoạt động",
                _ => "Đối tượng viện phí 100%"
            };
        g.DrawString(validRange, fBody, black, x + 258, y + 3);

        g.DrawString("Mức hưởng:", fBody, black, x + w - 140, y + 3);
        var pctRect = new RectangleF(x + w - 68, y, 68, 20);
        g.DrawRectangle(pen, pctRect.X, pctRect.Y, pctRect.Width, pctRect.Height);
        g.DrawString(detail.HasInsurance ? $"{detail.CoveragePct:0} %" : "0 %", fBold, black,
            pctRect, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        y += 28;

        // 4. Itemized Medical Table
        float[] colW = [32, 90, w - 32 - 90 - 32 - 72 - 80 - 80 - 80, 32, 72, 80, 80, 80];
        string[] colHeaders = ["STT", "Loại dịch vụ", "Nội dung chi phí", "SL", "Đơn giá", "Quỹ BHYT trả", "BN phải trả", "Thành tiền"];
        float rowH = 22;

        float cx = x;
        g.FillRectangle(Brushes.WhiteSmoke, x, y, w, 26);
        g.DrawRectangle(pen, x, y, w, 26);
        for (int i = 0; i < colHeaders.Length; i++)
        {
            g.DrawRectangle(pen, cx, y, colW[i], 26);
            g.DrawString(colHeaders[i], fSmallBold, black, new RectangleF(cx + 2, y, colW[i] - 4, 26),
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            cx += colW[i];
        }
        y += 26;

        for (int idx = start; idx < end; idx++)
        {
            var item = detail.Items[idx];
            cx = x;
            string[] cells =
            [
                (idx + 1).ToString(),
                item.Category,
                item.Description,
                item.Quantity.ToString(),
                item.UnitPrice.ToString("N0"),
                item.CoveredAmount.ToString("N0"),
                item.PatientAmount.ToString("N0"),
                item.Total.ToString("N0")
            ];
            for (int c = 0; c < cells.Length; c++)
            {
                g.DrawRectangle(lightPen, cx, y, colW[c], rowH);
                var fmt = new StringFormat
                {
                    Alignment = c is 0 or 3 ? StringAlignment.Center : (c >= 4 ? StringAlignment.Far : StringAlignment.Near),
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = StringFormatFlags.NoWrap
                };
                g.DrawString(cells[c], fSmall, black, new RectangleF(cx + 4, y, colW[c] - 8, rowH), fmt);
                cx += colW[c];
            }
            y += rowH;
        }

        if (end < detail.Items.Count)
        {
            g.DrawString($"Còn tiếp • Dòng {start + 1}–{end} / {detail.Items.Count}", fItalic, black, x, y + 8);
            return;
        }
        // Totals Row in Table
        cx = x;
        float labelSpan = colW[0] + colW[1] + colW[2] + colW[3] + colW[4];
        g.DrawRectangle(pen, cx, y, labelSpan, rowH);
        g.DrawString("Tổng cộng", fBold, black, new RectangleF(cx + 4, y, labelSpan - 8, rowH),
            new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        cx += labelSpan;

        decimal[] sumCols = [detail.InsuranceCoveredAmount, detail.PatientAmount, detail.TotalAmount];
        for (int s = 0; s < 3; s++)
        {
            float cw = colW[5 + s];
            g.DrawRectangle(pen, cx, y, cw, rowH);
            g.DrawString(sumCols[s].ToString("N0"), fBold, black, new RectangleF(cx + 4, y, cw - 8, rowH),
                new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
            cx += cw;
        }
        y += rowH + 8;

        // 5. Deposit & Net Payable Summary Box (matching real hospital invoice)
        void DrawSummaryRow(string leftText, string rightValue, bool bold = false)
        {
            float leftW = w - 160;
            g.DrawRectangle(pen, x, y, leftW, 20);
            g.DrawRectangle(pen, x + leftW, y, 160, 20);
            var f = bold ? fBold : fBody;
            g.DrawString(leftText, f, black, new RectangleF(x + 6, y, leftW - 12, 20), new StringFormat { LineAlignment = StringAlignment.Center });
            g.DrawString(rightValue, f, black, new RectangleF(x + leftW + 4, y, 152, 20),
                new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
            y += 20;
        }

        decimal effectiveDeposit = detail.Status == InvoiceStatus.Paid ? detail.DepositDeducted : detail.AvailableDepositBalance;
        decimal netPayable = Math.Max(0m, detail.PatientAmount - effectiveDeposit - detail.AdditionalPaid);

        DrawSummaryRow(detail.Status == InvoiceStatus.Paid ? "Tạm ứng đã cấn trừ" : "Số dư tạm ứng", effectiveDeposit.ToString("N0"));
        DrawSummaryRow("Đã thu thêm", detail.AdditionalPaid.ToString("N0"));
        DrawSummaryRow("Đã hoàn trả", detail.RefundedAmount.ToString("N0"));
        DrawSummaryRow("Tổng số tiền người bệnh còn phải nộp", netPayable.ToString("N0"), true);
        y += 8;

        // Amount in words
        string words = NumberToVietnameseWords((long)Math.Round(netPayable, MidpointRounding.AwayFromZero));
        g.DrawString($"Còn phải nộp bằng chữ: ({words})", fItalic, black, x, y);
        y += 24;

        // 6. Signature & Stamp Section
        var dateText = detail.PaidAt is DateTime docTime ? $"{docTime:HH:mm:ss} Ngày {docTime:dd} tháng {docTime:MM} năm {docTime:yyyy}" : "Chưa có thời điểm thu";
        g.DrawString(dateText,
            fItalic, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 16), new StringFormat { Alignment = StringAlignment.Center });
        y += 18;

        g.DrawString("NGƯỜI NỘP / NGƯỜI NHẬN", fBold, black, new RectangleF(x, y, w * 0.45f, 18), new StringFormat { Alignment = StringAlignment.Center });
        g.DrawString("NGƯỜI LẬP BẢNG KÊ", fBold, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 18), new StringFormat { Alignment = StringAlignment.Center });
        y += 16;
        g.DrawString("(Ký, ghi rõ họ tên)", fItalic, black, new RectangleF(x, y, w * 0.45f, 16), new StringFormat { Alignment = StringAlignment.Center });
        g.DrawString("(Ký, ghi rõ họ tên)", fItalic, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 16), new StringFormat { Alignment = StringAlignment.Center });

        if (detail.Status == InvoiceStatus.Paid)
        {
            // Red hospital stamp "ĐÃ THU TIỀN"
            float stampX = x + w * 0.58f;
            float stampY = y + 18;
            using var stampPen = new Pen(Color.FromArgb(180, 40, 50), 1.4F);
            using var stampBrush = new SolidBrush(Color.FromArgb(180, 40, 50));
            g.DrawRectangle(stampPen, stampX, stampY, 175, 52);
            g.DrawString("PHÒNG TÀI CHÍNH KẾ TOÁN\nĐÃ THU TIỀN", fSmallBold, stampBrush,
                new RectangleF(stampX, stampY + 4, 175, 30), new StringFormat { Alignment = StringAlignment.Center });
            g.DrawString($"Thu ngân: {detail.CashierName ?? "Thiếu dữ liệu"}", fSmallBold, black,
                new RectangleF(stampX, stampY + 34, 175, 16), new StringFormat { Alignment = StringAlignment.Center });
        }
    }

    public static void PrintOutpatientMedicalInvoice(IWin32Window owner, InvoiceDetailDto detail, string cashierFallback)
    {
        using var doc = new PrintDocument();
        doc.DocumentName = $"HoaDon_{detail.InvoiceNumber}";
        doc.DefaultPageSettings.Margins = new Margins(42, 42, 50, 50);
        int start = 0;
        doc.BeginPrint += (_, _) => start = 0;

        doc.PrintPage += (_, e) =>
        {
            e.Graphics!.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = e.MarginBounds;
            float scale = Math.Min(1f, Math.Min(bounds.Width / 740f, bounds.Height / 640f));
            e.Graphics.TranslateTransform(bounds.Left, bounds.Top);
            e.Graphics.ScaleTransform(scale, scale);
            int height = (int)(bounds.Height / scale);
            int end = Math.Min(detail.Items.Count, start + Math.Max(1, (height - 560) / 22));
            DrawPage(e.Graphics, new Rectangle(0, 0, 740, height), detail, cashierFallback, start, end);
            start = end;
            e.HasMorePages = end < detail.Items.Count;
        };

        using var preview = new PrintPreviewDialog { Document = doc, Width = 920, Height = 740 };
        preview.ShowDialog(owner);
    }

    public static void PrintDeposit(IWin32Window owner, string code, string visit, string patient,
        decimal amount, string method, string cashier, DateTime paidAt)
    {
        using var doc = new PrintDocument { DocumentName = $"TamUng_{code}" };
        doc.PrintPage += (_, e) =>
        {
            using var heading = new Font("Segoe UI", 15, FontStyle.Bold);
            using var body = new Font("Segoe UI", 11);
            var bounds = e.MarginBounds;
            var g = e.Graphics!;
            g.DrawString($"PHIẾU THU TẠM ỨNG   {code}", heading, Brushes.Black, bounds);
            bounds.Y += 48;
            g.DrawString($"Hồ sơ: {visit}     •     {paidAt:dd/MM/yyyy HH:mm:ss}\nNgười bệnh: {patient}\n" +
                $"Số tiền: {amount:N0} đ   •   {method}\nBằng chữ: {NumberToVietnameseWords((long)amount)}\n" +
                $"Thu ngân: {cashier}\n\nNgười nộp tiền                                  Người thu tiền", body, Brushes.Black, bounds);
        };
        using var preview = new PrintPreviewDialog { Document = doc, Width = 880, Height = 680 };
        preview.ShowDialog(owner);
    }

    public static void PrintInpatientSettlement(IWin32Window owner, InpatientDischargeSettlementItemDto s, string cashierName)
    {
        using var doc = new PrintDocument();
        doc.DocumentName = $"QuyetToan_{s.AdmissionCode}";
        int offset = 0;
        doc.BeginPrint += (_, _) => offset = 0;

        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            var bounds = e.MarginBounds;
            float x = bounds.Left;
            float y = bounds.Top;
            float w = bounds.Width;
            using var fHospital = new Font("Times New Roman", 10.5F, FontStyle.Bold);
            using var fTitle = new Font("Times New Roman", 14F, FontStyle.Bold);
            using var fSection = new Font("Times New Roman", 9.5F, FontStyle.Bold);
            using var fBody = new Font("Times New Roman", 9.5F, FontStyle.Regular);
            var brush = Brushes.Black;
            using var pen = new Pen(Color.Gray, 1);

            g.DrawString("BỆNH VIỆN ĐA KHOA TRUNG TÂM", fHospital, brush, x, y);
            y += 22;
            g.DrawString("BẢNG KÊ QUYẾT TOÁN RA VIỆN NỘI TRÚ", fTitle, brush,
                new RectangleF(x, y, w, 26), new StringFormat { Alignment = StringAlignment.Center });
            y += 32;
            g.DrawLine(pen, x, y, x + w, y);
            y += 12;

            g.DrawString($"Mã nội trú: {s.AdmissionCode}   |   Họ tên BN: {s.PatientName}", fBody, brush, x, y);
            y += 20;
            g.DrawString($"Khoa điều trị: {s.DepartmentName}   |   Giường: {s.RoomBed}   |   Số ngày nằm viện: {s.DaysStayed} ngày", fBody, brush, x, y);
            y += 20;
            g.DrawString($"Nhập viện: {s.AdmissionDate:dd/MM/yyyy HH:mm}   |   Ra viện: {s.DischargeDate:dd/MM/yyyy HH:mm}", fBody, brush, x, y);
            y += 28;

            void DrawRow(string label, decimal amount, bool bold = false)
            {
                g.DrawRectangle(pen, x, y, w, 24);
                var font = bold ? fSection : fBody;
                g.DrawString(label, font, brush, new RectangleF(x + 8, y, w - 180, 24), new StringFormat { LineAlignment = StringAlignment.Center });
                g.DrawString($"{amount:N0} đ", font, brush, new RectangleF(x + w - 170, y, 162, 24),
                    new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
                y += 24;
            }

            var lines = s.BedLines ?? [];
            int limit = Math.Min(lines.Count, offset + Math.Max(1, (bounds.Height - 440) / 22));
            while (offset < limit)
            {
                g.DrawString(lines[offset++], fBody, brush, x, y);
                y += 22;
            }
            if (offset < lines.Count)
            {
                e.HasMorePages = true;
                return;
            }
            DrawRow("1. Tổng tiền giường", s.BedFee);
            DrawRow("2. Chi phí thuốc, xét nghiệm & dịch vụ phát sinh", s.OtherServicesFee);
            DrawRow("Tổng chi phí điều trị", s.GrossTotal, true);
            DrawRow($"Trừ BHYT chi trả ({s.BhytCoveragePct:0}%)", s.InsuranceCovered);
            DrawRow("Chi phí người bệnh phải trả", s.PatientObligation, true);
            DrawRow("Tổng đã tạm ứng", s.TotalDeposited);
            var label = s.IsSettled ? (s.NetPayableOrRefund < 0 ? "Đã hoàn trả" : "Đã thu thêm")
                : (s.NetPayableOrRefund < 0 ? "Cần hoàn trả" : "Cần thu thêm");
            DrawRow(label, Math.Abs(s.NetPayableOrRefund), true);
            if (s.SettledAt.HasValue)
                g.DrawString($"Đã quyết toán {s.SettledAt:dd/MM/yyyy HH:mm}", fBody, brush, x, y + 4);

            y += 30;
            g.DrawString("Người bệnh / Người nhà", fSection, brush, x + 50, y);
            g.DrawString($"Thu ngân ({cashierName})", fSection, brush, x + w - 210, y);
        };

        using var preview = new PrintPreviewDialog { Document = doc, Width = 880, Height = 680 };
        preview.ShowDialog(owner);
    }

    private static string NumberToVietnameseWords(long number)
    {
        if (number == 0) return "Không đồng";
        string[] units = ["", "nghìn", "triệu", "tỷ"];
        string[] digits = ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];

        var parts = new List<string>();
        int unitIdx = 0;
        long n = Math.Abs(number);

        while (n > 0)
        {
            int block = (int)(n % 1000);
            n /= 1000;
            if (block > 0)
            {
                var sb = new StringBuilder();
                int tram = block / 100;
                int chuc = (block % 100) / 10;
                int dv = block % 10;

                if (tram > 0 || n > 0)
                {
                    sb.Append(digits[tram]).Append(" trăm ");
                    if (chuc == 0 && dv > 0) sb.Append("lẻ ");
                }
                if (chuc > 1)
                {
                    sb.Append(digits[chuc]).Append(" mươi ");
                    if (dv == 1) sb.Append("mốt");
                    else if (dv == 5) sb.Append("lăm");
                    else if (dv > 0) sb.Append(digits[dv]);
                }
                else if (chuc == 1)
                {
                    sb.Append("mười ");
                    if (dv == 5) sb.Append("lăm");
                    else if (dv > 0) sb.Append(digits[dv]);
                }
                else if (dv > 0)
                {
                    sb.Append(digits[dv]);
                }

                string blockText = sb.ToString().Trim();
                if (!string.IsNullOrEmpty(units[unitIdx]))
                    blockText += " " + units[unitIdx];
                parts.Insert(0, blockText);
            }
            unitIdx++;
        }

        string joined = string.Join(" ", parts).Trim();
        return char.ToUpper(joined[0]) + joined[1..] + " đồng";
    }
}
