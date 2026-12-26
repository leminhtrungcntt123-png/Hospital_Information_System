using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Net.Http;
using System.Text;
using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.WinForms.Pages.NurseClassic;

internal static class VietQrConfig
{
    // Có thể thay bằng thông tin ngân hàng / mã QR thật của bệnh viện sau
    public static string BankId { get; set; } = "MB";
    public static string AccountNo { get; set; } = "0123456789";
    public static string AccountName { get; set; } = "BENH VIEN DA KHOA TRUNG TAM";
    public static string Template { get; set; } = "compact2";
}

internal static class CashierQrAndPrintHelper
{
    private static readonly HttpClient QrHttpClient = new() { Timeout = TimeSpan.FromSeconds(4) };

    public static string BuildVietQrUrl(decimal amount, string transferContent)
    {
        long rounded = Math.Max(0, (long)Math.Round(amount, MidpointRounding.AwayFromZero));
        string info = Uri.EscapeDataString(transferContent);
        string name = Uri.EscapeDataString(VietQrConfig.AccountName);
        return $"https://img.vietqr.io/image/{VietQrConfig.BankId}-{VietQrConfig.AccountNo}-{VietQrConfig.Template}.png?amount={rounded}&addInfo={info}&accountName={name}";
    }

    public static async Task LoadQrIntoPictureBoxAsync(PictureBox pic, decimal amount, string transferContent)
    {
        if (pic.IsDisposed || pic.Disposing) return;
        DrawFallbackQr(pic, amount, transferContent, "Đang tải mã VietQR...");

        try
        {
            string url = BuildVietQrUrl(amount, transferContent);
            using var resp = await QrHttpClient.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                if (!pic.IsDisposed)
                    DrawFallbackQr(pic, amount, transferContent, "VietQR — Chuyển khoản");
                return;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync();
            using var img = Image.FromStream(stream);
            var clone = new Bitmap(img);
            if (pic.IsDisposed || pic.Disposing)
            {
                clone.Dispose();
                return;
            }

            var old = pic.Image;
            pic.Image = clone;
            old?.Dispose();
        }
        catch
        {
            if (!pic.IsDisposed && !pic.Disposing)
                DrawFallbackQr(pic, amount, transferContent, "VietQR — Chuyển khoản");
        }
    }

    private static void DrawFallbackQr(PictureBox pic, decimal amount, string transferContent, string caption)
    {
        int w = Math.Max(220, pic.Width);
        int h = Math.Max(220, pic.Height);
        var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        using var borderPen = new Pen(Color.FromArgb(27, 110, 194), 2);
        g.DrawRectangle(borderPen, 2, 2, w - 5, h - 5);

        using var titleFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        using var textFont = new Font("Segoe UI", 8.2F, FontStyle.Regular);
        using var blueBrush = new SolidBrush(Color.FromArgb(27, 110, 194));
        using var darkBrush = new SolidBrush(Color.FromArgb(30, 41, 59));

        g.DrawString(caption, titleFont, blueBrush, new RectangleF(8, 8, w - 16, 22),
            new StringFormat { Alignment = StringAlignment.Center });

        int boxSize = 100;
        int startX = (w - boxSize) / 2;
        int startY = 34;
        int cell = 5;
        int n = boxSize / cell;
        int hash = transferContent.GetHashCode();
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                bool isFinder = (r < 5 && c < 5) || (r < 5 && c >= n - 5) || (r >= n - 5 && c < 5);
                bool bit = isFinder || (((r * 31 + c * 17 + hash) & 3) == 0);
                if (bit)
                    g.FillRectangle(darkBrush, startX + c * cell, startY + r * cell, cell - 1, cell - 1);
            }
        }

        string info = $"NH: {VietQrConfig.BankId} · STK: {VietQrConfig.AccountNo}\nSố tiền: {amount:N0} đ\nND: {transferContent}";
        g.DrawString(info, textFont, darkBrush, new RectangleF(8, startY + boxSize + 8, w - 16, h - startY - boxSize - 12),
            new StringFormat { Alignment = StringAlignment.Center });

        var old = pic.Image;
        pic.Image = bmp;
        old?.Dispose();
    }

    public static Control BuildOutpatientInvoiceSheetControl(InvoiceDetailDto detail, string cashierFallback)
    {
        int paperWidth = 820;
        int estimatedHeight = Math.Max(800, 620 + detail.Items.Count * 40 + (detail.PatientDeposits?.Count ?? 0) * 24);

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
        g.DrawString("BỆNH VIỆN ĐA KHOA TRUNG TÂM\nPHÒNG TÀI CHÍNH KẾ TOÁN", fHospital, black,
            new RectangleF(x, y, w * 0.35f, 44));

        // Barcode in center (wide enough for 21+ char appointment codes)
        float bcW = 185;
        float bcX = x + (w - bcW) * 0.46f;
        int seed = detail.AppointmentCode.GetHashCode();
        for (int i = 0; i < 52; i++)
        {
            float barW = ((seed + i * 13) & 1) == 0 ? 1.5f : 2.6f;
            float bx = bcX + 8 + i * 3.2f;
            if (bx + barW < bcX + bcW - 8)
                g.FillRectangle(black, bx, y + 2, barW, 24);
        }
        using var fCode = new Font("Times New Roman", 8F, FontStyle.Bold);
        g.DrawString(detail.AppointmentCode, fCode, black,
            new RectangleF(bcX, y + 27, bcW, 15), new StringFormat { Alignment = StringAlignment.Center });

        string rightHeader = $"Số hóa đơn: {detail.InvoiceNumber}\nMã giao dịch: {detail.TransactionCode ?? "-"}\nMã bệnh nhân: {detail.PatientCode}";
        g.DrawString(rightHeader, fSmall, black,
            new RectangleF(x + w * 0.67f, y, w * 0.33f, 46), new StringFormat { Alignment = StringAlignment.Far });

        y += 50;
        g.DrawLine(lightPen, x, y, x + w, y);
        y += 8;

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
        string namePrefix = "Họ tên người bệnh: ";
        float namePrefixW = g.MeasureString(namePrefix, fBody).Width;
        g.DrawString(namePrefix, fBody, black, x, y);
        g.DrawString(detail.PatientName.ToUpperInvariant(), fBold, black, x + namePrefixW + 4, y);
        g.DrawString($"Ngày sinh: {detail.DateOfBirth:dd/MM/yyyy}", fBody, black, x + w * 0.56f, y);
        g.DrawString($"Giới tính: {detail.Gender}", fBody, black, x + w * 0.81f, y);
        y += 20;

        g.DrawString($"Điện thoại: {detail.PatientPhone}   |   Địa chỉ: {(string.IsNullOrWhiteSpace(detail.Address) ? "Không ghi nhận" : detail.Address)}", fBody, black, x, y);
        y += 19;
        g.DrawString($"Khoa khám: {detail.DepartmentName}   |   Bác sĩ khám: {detail.DoctorName}", fBody, black, x, y);
        y += 19;
        if (!string.IsNullOrWhiteSpace(detail.Diagnosis))
        {
            g.DrawString($"Chẩn đoán: {detail.Diagnosis}", fBody, black, new RectangleF(x, y, w, 20));
            y += 20;
        }
        y += 4;

        // BHYT Box Row
        string bhytPrefix = "Số thẻ BHYT: ";
        float bhytPrefixW = g.MeasureString(bhytPrefix, fBody).Width;
        g.DrawString(bhytPrefix, fBody, black, x, y + 3);
        var cardRect = new RectangleF(x + bhytPrefixW + 6, y, 165, 22);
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
        g.DrawString(validRange, fBody, black, cardRect.Right + 12, y + 3);

        string pctLabel = "Mức hưởng: ";
        float pctLabelW = g.MeasureString(pctLabel, fBody).Width;
        var pctRect = new RectangleF(x + w - 72, y, 72, 22);
        g.DrawString(pctLabel, fBody, black, pctRect.Left - pctLabelW - 4, y + 3);
        g.DrawRectangle(pen, pctRect.X, pctRect.Y, pctRect.Width, pctRect.Height);
        g.DrawString(detail.HasInsurance ? $"{detail.CoveragePct:0} %" : "0 %", fBold, black,
            pctRect, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        y += 30;

        // 4. Itemized Medical Table (dynamic word-wrap height, NO ellipsis "...")
        float[] colW = [36, 118, w - 36 - 118 - 34 - 76 - 88 - 88 - 88, 34, 76, 88, 88, 88];
        string[] colHeaders = ["STT", "Loại dịch vụ", "Nội dung chi phí", "SL", "Đơn giá", "Quỹ BHYT\nchi trả", "BN phải\ntrả", "Thành tiền"];
        float headerH = 34;

        float cx = x;
        using var headerFill = new SolidBrush(Color.FromArgb(242, 246, 251));
        g.FillRectangle(headerFill, x, y, w, headerH);
        g.DrawRectangle(pen, x, y, w, headerH);
        for (int i = 0; i < colHeaders.Length; i++)
        {
            g.DrawRectangle(pen, cx, y, colW[i], headerH);
            g.DrawString(colHeaders[i], fSmallBold, black, new RectangleF(cx + 3, y + 2, colW[i] - 6, headerH - 4),
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            cx += colW[i];
        }
        y += headerH;

        for (int idx = 0; idx < detail.Items.Count; idx++)
        {
            var item = detail.Items[idx];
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

            // Measure wrapped height so long text wraps onto multiple lines instead of "..."
            float actualRowH = 26f;
            for (int c = 1; c <= 2; c++)
            {
                float measured = g.MeasureString(cells[c], fSmall, new SizeF(colW[c] - 8, 200)).Height + 10f;
                if (measured > actualRowH) actualRowH = measured;
            }

            cx = x;
            for (int c = 0; c < cells.Length; c++)
            {
                g.DrawRectangle(lightPen, cx, y, colW[c], actualRowH);
                var fmt = new StringFormat
                {
                    Alignment = c is 0 or 3 ? StringAlignment.Center : (c >= 4 ? StringAlignment.Far : StringAlignment.Near),
                    LineAlignment = StringAlignment.Center
                };
                g.DrawString(cells[c], fSmall, black, new RectangleF(cx + 4, y + 2, colW[c] - 8, actualRowH - 4), fmt);
                cx += colW[c];
            }
            y += actualRowH;
        }

        // Totals Row in Table
        float totRowH = 26f;
        cx = x;
        float labelSpan = colW[0] + colW[1] + colW[2] + colW[3] + colW[4];
        g.DrawRectangle(pen, cx, y, labelSpan, totRowH);
        g.DrawString("Tổng cộng", fBold, black, new RectangleF(cx + 4, y, labelSpan - 8, totRowH),
            new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        cx += labelSpan;

        decimal[] sumCols = [detail.InsuranceCoveredAmount, detail.PatientAmount, detail.TotalAmount];
        for (int s = 0; s < 3; s++)
        {
            float cw = colW[5 + s];
            g.DrawRectangle(pen, cx, y, cw, totRowH);
            g.DrawString(sumCols[s].ToString("N0"), fBold, black, new RectangleF(cx + 4, y, cw - 8, totRowH),
                new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
            cx += cw;
        }
        y += totRowH + 8;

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
        decimal netPayable = Math.Max(0m, detail.PatientAmount - effectiveDeposit);

        DrawSummaryRow("Tổng số tiền đã tạm ứng trong đợt khám", effectiveDeposit.ToString("N0"));
        DrawSummaryRow("Tổng số tiền người bệnh còn phải nộp", netPayable.ToString("N0"), true);
        y += 8;

        // Amount in words
        string words = NumberToVietnameseWords((long)Math.Round(netPayable > 0 ? netPayable : detail.PatientAmount, MidpointRounding.AwayFromZero));
        g.DrawString($"Số tiền bằng chữ: ({words})", fItalic, black, x, y);
        y += 24;

        // 6. Signature & Stamp Section
        DateTime docTime = detail.PaidAt ?? DateTime.Now;
        g.DrawString($"{docTime:HH:mm:ss} Ngày {docTime:dd} tháng {docTime:MM} năm {docTime:yyyy}",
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
            g.DrawString($"Thu ngân: {detail.CashierName ?? cashierFallback}", fSmallBold, black,
                new RectangleF(stampX, stampY + 34, 175, 16), new StringFormat { Alignment = StringAlignment.Center });
        }
    }

    public static void PrintOutpatientMedicalInvoice(IWin32Window owner, InvoiceDetailDto detail, string cashierFallback)
    {
        using var doc = new PrintDocument();
        doc.DocumentName = $"HoaDon_{detail.InvoiceNumber}";

        doc.PrintPage += (_, e) =>
        {
            e.Graphics!.SmoothingMode = SmoothingMode.AntiAlias;
            DrawHospitalInvoiceDocument(e.Graphics, e.MarginBounds, detail, cashierFallback);
            e.HasMorePages = false;
        };

        using var preview = new PrintPreviewDialog { Document = doc, Width = 920, Height = 740 };
        preview.ShowDialog(owner);
    }

    public static Control BuildInpatientInvoiceSheetControl(
        InpatientDischargeSettlementItemDto s,
        IReadOnlyList<InpatientDepositHistoryItemDto> deposits,
        string cashierName,
        IReadOnlyList<InpatientChargeItemDto>? charges = null)
    {
        int paperWidth = 820;
        int extraItems = charges?.Count ?? 1;
        int estimatedHeight = Math.Max(760, 580 + extraItems * 36 + deposits.Count * 22);

        var scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.FromArgb(220, 226, 234),
            Padding = new Padding(10)
        };

        var paper = new Panel
        {
            Width = paperWidth,
            Height = estimatedHeight,
            BackColor = Color.White,
            Location = new Point(10, 8)
        };
        paper.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            DrawInpatientHospitalInvoiceDocument(
                e.Graphics,
                new Rectangle(20, 16, paperWidth - 40, estimatedHeight - 32),
                s,
                deposits,
                cashierName,
                charges);
            using var border = new Pen(Color.FromArgb(165, 175, 190), 1);
            e.Graphics.DrawRectangle(border, 0, 0, paper.Width - 1, paper.Height - 1);
        };

        scrollHost.Resize += (_, _) =>
        {
            paper.Left = Math.Max(10, (scrollHost.ClientSize.Width - paper.Width) / 2);
        };
        scrollHost.Controls.Add(paper);
        return scrollHost;
    }

    public static void DrawInpatientHospitalInvoiceDocument(
        Graphics g,
        Rectangle bounds,
        InpatientDischargeSettlementItemDto s,
        IReadOnlyList<InpatientDepositHistoryItemDto> deposits,
        string cashierName,
        IReadOnlyList<InpatientChargeItemDto>? charges = null)
    {
        float x = bounds.Left;
        float y = bounds.Top;
        float w = bounds.Width;

        using var fHospital = new Font("Times New Roman", 9.5F, FontStyle.Bold);
        using var fTitle = new Font("Times New Roman", 12.5F, FontStyle.Bold);
        using var fItalic = new Font("Times New Roman", 9.2F, FontStyle.Italic);
        using var fBold = new Font("Times New Roman", 9.2F, FontStyle.Bold);
        using var fBody = new Font("Times New Roman", 9.2F, FontStyle.Regular);
        using var fSmall = new Font("Times New Roman", 8.4F, FontStyle.Regular);
        using var fSmallBold = new Font("Times New Roman", 8.4F, FontStyle.Bold);
        using var black = new SolidBrush(Color.Black);
        using var pen = new Pen(Color.Black, 0.9F);
        using var lightPen = new Pen(Color.FromArgb(140, 140, 140), 0.7F);

        // 1. Header: Hospital | Barcode | Metadata
        g.DrawString("BỆNH VIỆN ĐA KHOA TRUNG TÂM\nPHÒNG TÀI CHÍNH KẾ TOÁN", fHospital, black,
            new RectangleF(x, y, w * 0.35f, 44));

        float bcW = 185;
        float bcX = x + (w - bcW) * 0.46f;
        int seed = s.AdmissionCode.GetHashCode();
        for (int i = 0; i < 52; i++)
        {
            float barW = ((seed + i * 13) & 1) == 0 ? 1.5f : 2.6f;
            float bx = bcX + 8 + i * 3.2f;
            if (bx + barW < bcX + bcW - 8)
                g.FillRectangle(black, bx, y + 2, barW, 24);
        }
        using var fCode = new Font("Times New Roman", 8F, FontStyle.Bold);
        g.DrawString(s.AdmissionCode, fCode, black,
            new RectangleF(bcX, y + 27, bcW, 15), new StringFormat { Alignment = StringAlignment.Center });

        string rightHeader = $"Mẫu: Nội trú / T2\nMã điều trị: {s.AdmissionCode}\nKhoa: {s.DepartmentName}";
        g.DrawString(rightHeader, fSmall, black,
            new RectangleF(x + w * 0.67f, y, w * 0.33f, 46), new StringFormat { Alignment = StringAlignment.Far });

        y += 50;
        g.DrawLine(lightPen, x, y, x + w, y);
        y += 8;

        // 2. Title
        string mainTitle = s.IsSettled
            ? "PHIẾU THU TIỀN KIÊM BẢNG KÊ CHI PHÍ KHÁM BỆNH, CHỮA BỆNH"
            : "BẢNG KÊ CHI PHÍ ĐIỀU TRỊ NỘI TRÚ (CHỜ QUYẾT TOÁN)";
        g.DrawString(mainTitle, fTitle, black, new RectangleF(x, y, w, 20), new StringFormat { Alignment = StringAlignment.Center });
        y += 20;
        g.DrawString(s.IsSettled ? "(Liên 2: Giao cho người bệnh)" : "(Bản đối chiếu trước khi quyết toán ra viện)",
            fItalic, black, new RectangleF(x, y, w, 16), new StringFormat { Alignment = StringAlignment.Center });
        y += 22;

        // 3. Patient & Admission Info
        string inpNamePrefix = "Họ tên người bệnh: ";
        float inpNameW = g.MeasureString(inpNamePrefix, fBody).Width;
        g.DrawString(inpNamePrefix, fBody, black, x, y);
        g.DrawString(s.PatientName.ToUpperInvariant(), fBold, black, x + inpNameW + 4, y);
        g.DrawString($"Phòng / Giường: {s.RoomBed}", fBody, black, x + w * 0.60f, y);
        y += 19;
        g.DrawString($"Thời gian nằm viện: {s.AdmissionDate:dd/MM/yyyy HH:mm}  →  {s.DischargeDate:dd/MM/yyyy HH:mm} ({s.DaysStayed} ngày)",
            fBody, black, x, y);
        y += 22;

        // BHYT Box
        string inpBhytPrefix = "Đối tượng BHYT: ";
        float inpBhytW = g.MeasureString(inpBhytPrefix, fBody).Width;
        g.DrawString(inpBhytPrefix, fBody, black, x, y + 3);
        var cardRect = new RectangleF(x + inpBhytW + 6, y, 160, 22);
        g.DrawRectangle(pen, cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        g.DrawString(s.BhytCoveragePct > 0 ? "Áp dụng BHYT" : "Viện phí (100%)", fBold, black,
            cardRect, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });

        string inpPctLabel = "Mức hưởng: ";
        float inpPctW = g.MeasureString(inpPctLabel, fBody).Width;
        var pctRect = new RectangleF(x + w - 72, y, 72, 22);
        g.DrawString(inpPctLabel, fBody, black, pctRect.Left - inpPctW - 4, y + 3);
        g.DrawRectangle(pen, pctRect.X, pctRect.Y, pctRect.Width, pctRect.Height);
        g.DrawString($"{s.BhytCoveragePct:0.00} %", fBold, black,
            pctRect, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        y += 30;

        // 4. Service Breakdown Table (matching real Bạch Mai sample, dynamic wrap, NO "...")
        float[] colW = [w - 360, 95, 85, 95, 85];
        string[] headers = ["Loại dịch vụ", "Quỹ BHYT\nchi trả", "Nguồn khác", "BN chi trả\n(1)", "Tổng cộng"];
        float headerH = 34;

        float cx = x;
        using var headerFill = new SolidBrush(Color.FromArgb(242, 246, 251));
        g.FillRectangle(headerFill, x, y, w, headerH);
        for (int i = 0; i < headers.Length; i++)
        {
            g.DrawRectangle(pen, cx, y, colW[i], headerH);
            g.DrawString(headers[i], fSmallBold, black, new RectangleF(cx + 3, y + 2, colW[i] - 6, headerH - 4),
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            cx += colW[i];
        }
        y += headerH;

        decimal bedBhyt = s.GrossTotal > 0 ? Math.Round(s.InsuranceCovered * (s.BedFee / s.GrossTotal), 0, MidpointRounding.AwayFromZero) : 0m;
        decimal bedPatient = Math.Max(0m, s.BedFee - bedBhyt);

        var rows = new List<(string Name, decimal Bhyt, decimal Other, decimal Pat, decimal Tot)>
        {
            ($"Giường điều trị ({s.DaysStayed} ngày x {s.DailyRate:N0} đ)", bedBhyt, 0m, bedPatient, s.BedFee)
        };

        if (charges != null && charges.Count > 0)
        {
            decimal usedBhyt = bedBhyt;
            for (int idx = 0; idx < charges.Count; idx++)
            {
                var ch = charges[idx];
                decimal itemBhyt = idx == charges.Count - 1
                    ? Math.Max(0m, s.InsuranceCovered - usedBhyt)
                    : (s.GrossTotal > 0 ? Math.Round(s.InsuranceCovered * (ch.Amount / s.GrossTotal), 0, MidpointRounding.AwayFromZero) : 0m);
                usedBhyt += itemBhyt;
                rows.Add(($"[{ch.CategoryLabel}] {ch.Description}", itemBhyt, 0m, Math.Max(0m, ch.Amount - itemBhyt), ch.Amount));
            }
        }
        else
        {
            decimal otherBhyt = Math.Max(0m, s.InsuranceCovered - bedBhyt);
            decimal otherPatient = Math.Max(0m, s.OtherServicesFee - otherBhyt);
            rows.Add(("Dịch vụ CLS, Thuốc & Vật tư phát sinh", otherBhyt, 0m, otherPatient, s.OtherServicesFee));
        }

        foreach (var r in rows)
        {
            float actualRowH = Math.Max(26f, g.MeasureString(r.Name, fSmall, new SizeF(colW[0] - 10, 120)).Height + 10f);
            cx = x;
            string[] cells = [r.Name, r.Bhyt.ToString("N0"), r.Other.ToString("N0"), r.Pat.ToString("N0"), r.Tot.ToString("N0")];
            for (int c = 0; c < cells.Length; c++)
            {
                g.DrawRectangle(lightPen, cx, y, colW[c], actualRowH);
                var fmt = new StringFormat
                {
                    Alignment = c == 0 ? StringAlignment.Near : StringAlignment.Far,
                    LineAlignment = StringAlignment.Center
                };
                g.DrawString(cells[c], fSmall, black, new RectangleF(cx + 5, y + 2, colW[c] - 10, actualRowH - 4), fmt);
                cx += colW[c];
            }
            y += actualRowH;
        }

        // Totals Row
        float totRowH = 26f;
        cx = x;
        string[] totCells = ["Tổng", s.InsuranceCovered.ToString("N0"), "0", s.PatientObligation.ToString("N0"), s.GrossTotal.ToString("N0")];
        for (int c = 0; c < totCells.Length; c++)
        {
            g.DrawRectangle(pen, cx, y, colW[c], totRowH);
            var fmt = new StringFormat
            {
                Alignment = c == 0 ? StringAlignment.Center : StringAlignment.Far,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString(totCells[c], fBold, black, new RectangleF(cx + 5, y, colW[c] - 10, totRowH), fmt);
            cx += colW[c];
        }
        y += totRowH + 6;

        // 5. Deposit & Net Settlement Box
        void DrawBoxLine(string leftText, string rightValue, bool bold = false)
        {
            float leftW = w - 150;
            g.DrawRectangle(pen, x, y, leftW, 20);
            g.DrawRectangle(pen, x + leftW, y, 150, 20);
            var f = bold ? fBold : fBody;
            g.DrawString(leftText, f, black, new RectangleF(x + 6, y, leftW - 12, 20), new StringFormat { LineAlignment = StringAlignment.Center });
            g.DrawString(rightValue, f, black, new RectangleF(x + leftW + 4, y, 142, 20),
                new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
            y += 20;
        }

        DrawBoxLine("Tổng chi phí điều trị người bệnh phải trả", s.PatientObligation.ToString("N0"), true);
        y += 4;
        DrawBoxLine("Tổng số tiền tạm ứng trong đợt điều trị", s.TotalDeposited.ToString("N0"), true);
        foreach (var dep in deposits)
        {
            DrawBoxLine($"  {dep.PaidAt:dd/MM/yyyy HH:mm} ({dep.CashierName})", dep.Amount.ToString("N0"));
        }
        y += 4;

        string netLabel = s.NetPayableOrRefund > 0
            ? "Tổng số tiền người bệnh còn phải nộp thêm"
            : (s.NetPayableOrRefund < 0 ? "Tổng số tiền bệnh nhân nhận lại" : "Số tiền quyết toán chênh lệch (Đã đủ)");
        DrawBoxLine(netLabel, Math.Abs(s.NetPayableOrRefund).ToString("N0"), true);
        y += 8;

        long absNet = (long)Math.Round(Math.Abs(s.NetPayableOrRefund), MidpointRounding.AwayFromZero);
        g.DrawString($"Số tiền bằng chữ: ({NumberToVietnameseWords(absNet)})", fItalic, black, x, y);
        y += 24;

        // 6. Signatures & Stamp
        DateTime docTime = DateTime.Now;
        g.DrawString($"{docTime:HH:mm:ss} Ngày {docTime:dd} tháng {docTime:MM} năm {docTime:yyyy}",
            fItalic, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 16), new StringFormat { Alignment = StringAlignment.Center });
        y += 18;
        g.DrawString("NGƯỜI NHẬN / NGƯỜI NỘP", fBold, black, new RectangleF(x, y, w * 0.45f, 18), new StringFormat { Alignment = StringAlignment.Center });
        g.DrawString("NGƯỜI LẬP BẢNG KÊ", fBold, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 18), new StringFormat { Alignment = StringAlignment.Center });
        y += 16;
        g.DrawString("(Ký, ghi rõ họ tên)", fItalic, black, new RectangleF(x, y, w * 0.45f, 16), new StringFormat { Alignment = StringAlignment.Center });
        g.DrawString("(Ký, ghi rõ họ tên)", fItalic, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 16), new StringFormat { Alignment = StringAlignment.Center });

        if (s.IsSettled)
        {
            float stampX = x + w * 0.56f;
            float stampY = y + 18;
            using var stampPen = new Pen(Color.FromArgb(180, 40, 50), 1.4F);
            using var stampBrush = new SolidBrush(Color.FromArgb(180, 40, 50));
            g.DrawRectangle(stampPen, stampX, stampY, 175, 52);
            g.DrawString("PHÒNG TÀI CHÍNH KẾ TOÁN\nĐÃ QUYẾT TOÁN", fSmallBold, stampBrush,
                new RectangleF(stampX, stampY + 4, 175, 30), new StringFormat { Alignment = StringAlignment.Center });
            g.DrawString($"Thu ngân: {cashierName}", fSmallBold, black,
                new RectangleF(stampX, stampY + 34, 175, 16), new StringFormat { Alignment = StringAlignment.Center });
        }
    }

    public static void PrintInpatientSettlement(IWin32Window owner, InpatientDischargeSettlementItemDto s, string cashierName) =>
        PrintInpatientSettlement(owner, s, [], cashierName);

    public static void PrintInpatientSettlement(
        IWin32Window owner,
        InpatientDischargeSettlementItemDto s,
        IReadOnlyList<InpatientDepositHistoryItemDto> deposits,
        string cashierName,
        IReadOnlyList<InpatientChargeItemDto>? charges = null)
    {
        using var doc = new PrintDocument();
        doc.DocumentName = $"QuyetToan_{s.AdmissionCode}";

        doc.PrintPage += (_, e) =>
        {
            e.Graphics!.SmoothingMode = SmoothingMode.AntiAlias;
            DrawInpatientHospitalInvoiceDocument(e.Graphics, e.MarginBounds, s, deposits, cashierName, charges);
            e.HasMorePages = false;
        };

        using var preview = new PrintPreviewDialog { Document = doc, Width = 900, Height = 720 };
        preview.ShowDialog(owner);
    }

    public static void PrintDepositReceipt(
        IWin32Window owner,
        string receiptCode,
        string referenceCode,
        string patientName,
        string scopeLabel,
        decimal amount,
        string paymentMethod,
        string cashierName,
        DateTime paidAt,
        string? note)
    {
        using var doc = new PrintDocument();
        doc.DocumentName = $"PhieuThuTamUng_{receiptCode}";

        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var b = e.MarginBounds;
            float x = b.Left, y = b.Top, w = b.Width;

            using var fHospital = new Font("Times New Roman", 10F, FontStyle.Bold);
            using var fTitle = new Font("Times New Roman", 14F, FontStyle.Bold);
            using var fItalic = new Font("Times New Roman", 9.5F, FontStyle.Italic);
            using var fBold = new Font("Times New Roman", 10F, FontStyle.Bold);
            using var fBody = new Font("Times New Roman", 10F, FontStyle.Regular);
            using var fSmall = new Font("Times New Roman", 8.5F, FontStyle.Regular);
            using var fSmallBold = new Font("Times New Roman", 8.5F, FontStyle.Bold);
            using var black = new SolidBrush(Color.Black);
            using var pen = new Pen(Color.Black, 0.9F);
            using var lightPen = new Pen(Color.Gray, 0.7F);

            // Header
            g.DrawString("BỆNH VIỆN ĐA KHOA TRUNG TÂM\nPHÒNG TÀI CHÍNH KẾ TOÁN", fHospital, black, new RectangleF(x, y, w * 0.45f, 44));
            g.DrawString($"Số phiếu: {receiptCode}\nMã hồ sơ / lượt: {referenceCode}\nNgày thu: {paidAt:dd/MM/yyyy HH:mm}", fSmall, black,
                new RectangleF(x + w * 0.55f, y, w * 0.45f, 46), new StringFormat { Alignment = StringAlignment.Far });
            y += 50;
            g.DrawLine(lightPen, x, y, x + w, y);
            y += 12;

            // Title
            g.DrawString("PHIẾU THU TIỀN TẠM ỨNG VIỆN PHÍ", fTitle, black,
                new RectangleF(x, y, w, 24), new StringFormat { Alignment = StringAlignment.Center });
            y += 24;
            g.DrawString("(Liên 2: Giao cho người nộp tiền — Giữ lại để đối chiếu khi quyết toán)", fItalic, black,
                new RectangleF(x, y, w, 18), new StringFormat { Alignment = StringAlignment.Center });
            y += 28;

            // Details Box
            void DrawLine(string label, string val, bool boldVal = false)
            {
                float lw = g.MeasureString(label, fBody).Width;
                g.DrawString(label, fBody, black, x, y);
                g.DrawString(val, boldVal ? fBold : fBody, black, new RectangleF(x + lw + 6, y, w - lw - 6, 40));
                y += 24;
            }

            DrawLine("Họ tên người bệnh: ", patientName.ToUpperInvariant(), true);
            DrawLine("Phạm vi / Khoa: ", scopeLabel);
            DrawLine("Lý do nộp: ", string.IsNullOrWhiteSpace(note) ? "Thu tiền tạm ứng viện phí" : note);
            DrawLine("Hình thức thanh toán: ", paymentMethod);
            y += 6;

            // Highlighted Amount Box
            g.FillRectangle(Brushes.WhiteSmoke, x, y, w, 34);
            g.DrawRectangle(pen, x, y, w, 34);
            g.DrawString($"SỐ TIỀN TẠM ỨNG:   {amount:N0} VNĐ", fBold, black,
                new RectangleF(x + 10, y, w - 20, 34), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            y += 42;

            string words = NumberToVietnameseWords((long)Math.Round(amount, MidpointRounding.AwayFromZero));
            g.DrawString($"Bằng chữ: ({words})", fItalic, black, x, y);
            y += 30;

            // Signatures & Stamp
            g.DrawString($"{paidAt:HH:mm:ss} Ngày {paidAt:dd} tháng {paidAt:MM} năm {paidAt:yyyy}",
                fItalic, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 18), new StringFormat { Alignment = StringAlignment.Center });
            y += 20;
            g.DrawString("NGƯỜI NỘP TIỀN", fBold, black, new RectangleF(x, y, w * 0.45f, 18), new StringFormat { Alignment = StringAlignment.Center });
            g.DrawString("THU NGÂN / KẾ TOÁN", fBold, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 18), new StringFormat { Alignment = StringAlignment.Center });
            y += 18;
            g.DrawString("(Ký, ghi rõ họ tên)", fItalic, black, new RectangleF(x, y, w * 0.45f, 16), new StringFormat { Alignment = StringAlignment.Center });
            g.DrawString("(Ký, đóng dấu)", fItalic, black, new RectangleF(x + w * 0.50f, y, w * 0.50f, 16), new StringFormat { Alignment = StringAlignment.Center });

            float stampX = x + w * 0.58f;
            float stampY = y + 20;
            using var stampPen = new Pen(Color.FromArgb(180, 40, 50), 1.4F);
            using var stampBrush = new SolidBrush(Color.FromArgb(180, 40, 50));
            g.DrawRectangle(stampPen, stampX, stampY, 180, 52);
            g.DrawString("PHÒNG TÀI CHÍNH KẾ TOÁN\nĐÃ THU TẠM ỨNG", fSmallBold, stampBrush,
                new RectangleF(stampX, stampY + 4, 180, 30), new StringFormat { Alignment = StringAlignment.Center });
            g.DrawString($"Thu ngân: {cashierName}", fSmallBold, black,
                new RectangleF(stampX, stampY + 34, 180, 16), new StringFormat { Alignment = StringAlignment.Center });

            e.HasMorePages = false;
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
