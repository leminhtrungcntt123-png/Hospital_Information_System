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

    public static async Task LoadQrIntoPictureBoxAsync(PictureBox pic, decimal amount, string transferContent, CancellationToken ct = default)
    {
        if (pic.IsDisposed || pic.Disposing) return;
        DrawFallbackQr(pic, amount, transferContent, "Đang tải mã VietQR...");

        try
        {
            string url = BuildVietQrUrl(amount, transferContent);
            using var resp = await QrHttpClient.GetAsync(url, ct);
            ct.ThrowIfCancellationRequested();
            if (!resp.IsSuccessStatusCode)
            {
                if (!pic.IsDisposed)
                    DrawFallbackQr(pic, amount, transferContent, "VietQR (Chế độ ngoại tuyến)");
                return;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            ct.ThrowIfCancellationRequested();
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
            if (!ct.IsCancellationRequested && !pic.IsDisposed && !pic.Disposing)
                DrawFallbackQr(pic, amount, transferContent, "VietQR (Chế độ ngoại tuyến)");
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

        using var titleFont = new Font("Segoe UI", 10F, FontStyle.Bold);
        using var textFont = new Font("Segoe UI", 8.5F, FontStyle.Regular);
        using var blueBrush = new SolidBrush(Color.FromArgb(27, 110, 194));
        using var darkBrush = new SolidBrush(Color.FromArgb(30, 41, 59));

        g.DrawString(caption, titleFont, blueBrush, new RectangleF(8, 10, w - 16, 24),
            new StringFormat { Alignment = StringAlignment.Center });

        int boxSize = 110;
        int startX = (w - boxSize) / 2;
        int startY = 40;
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

        for (int idx = 0; idx < detail.Items.Count; idx++)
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

    public static void PrintInpatientSettlement(IWin32Window owner, InpatientDischargeSettlementItemDto s, string cashierName)
    {
        using var doc = new PrintDocument();
        doc.DocumentName = $"QuyetToan_{s.AdmissionCode}";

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
            using var brush = Brushes.Black;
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

            DrawRow($"1. Tiền giường ({s.DaysStayed} ngày x {s.DailyRate:N0} đ)", s.BedFee);
            DrawRow("2. Chi phí thuốc, xét nghiệm & dịch vụ phát sinh", s.OtherServicesFee);
            DrawRow("Tổng chi phí điều trị", s.GrossTotal, true);
            DrawRow($"Trừ BHYT chi trả ({s.BhytCoveragePct:0}%)", s.InsuranceCovered);
            DrawRow("Chi phí người bệnh phải trả", s.PatientObligation, true);
            DrawRow("Tổng đã tạm ứng", s.TotalDeposited);
            DrawRow(s.NetPayableOrRefund >= 0 ? "Số tiền còn phải thu thêm" : "Số tiền hoàn trả người bệnh", Math.Abs(s.NetPayableOrRefund), true);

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
