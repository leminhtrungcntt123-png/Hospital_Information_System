# HIS-39 / HIS-40 | Kế hoạch sửa thanh toán WinForms

Đã sửa và kiểm thử tự động, chờ duyệt giao diện. Phạm vi gồm thu ngân ngoại trú, tạm ứng nội trú T1, quyết toán T2 và ca thu ngân. BHYT chỉ tra cứu trong HIS. Bốn luồng QR đã được người dùng kiểm tra riêng.

## Kết quả sau khi sửa

- Đã chạy đủ TC-01–36 và TC-37–42, đạt 42/42 trên PostgreSQL riêng có 10 migration. HIS.Tests đạt 145/145. Bộ test lưu tại `tests/HIS.CashierVerification`. Xem hướng dẫn trong README của bộ test.
- P0 đã kiểm tra lại số dư sau khi khóa, chặn hoàn vượt số dư, hoàn sau cấn và đóng lại ca. Bảng kê bỏ chỉ định NotPerformed, giữ cách tính hiện tại cho Pending và InProgress.
- P1 đã dùng tiền giường ghi nhận trên hóa đơn xuất viện khi có, chặn hoàn chuyển khoản thiếu mã, lưu chi tiết và đọc thời điểm, người chốt từ SETTLE_INVOICE. Không cần migration mới. Chứng từ cũ thiếu dữ liệu dùng dòng gộp từ số đã lưu. Không tự tính lại giá lịch sử.
- T1 gợi ý phần còn thiếu và hỗ trợ in phiếu đã chọn. T2 phân biệt đã thu, đã hoàn với khoản chờ xử lý. Ngoại trú có hoàn một phần, chọn tiền mặt hoặc chuyển khoản, in phiếu, phân trang hóa đơn, xác nhận địa chỉ nhận email và hiển thị số tiền cấn trừ, thu thêm, đã hoàn.
- TC-37 kiểm tra hoàn một phần, gửi lại yêu cầu và mã tham chiếu trùng. TC-38 kiểm tra mã hoàn và thông tin người chốt trên T2. TC-39–42 dùng hai DbContext chạy đồng thời cho hoàn/hoàn, hoàn/cấn, thu/đóng ca và đóng/đóng.
- Còn cần UAT trên màn hình và máy in thực, xác nhận email bằng SMTP thử, kiểm tra nguồn dữ liệu thuốc/dịch vụ và đổi giường trong hồ sơ nội trú thực tế của bài tập. T2 cộng các dòng đã có trên hóa đơn nội trú. Không suy diễn tiền thuốc từ ghi chú điều trị. Chưa chạy nâng cấp trên bản sao DB cũ trong lượt này.

### Hồ sơ UAT của phiên demo

| Hồ sơ | Thao tác | Kỳ vọng |
|---|---|---|
| VISIT-1 | Mở tạm ứng ngoại trú, hoàn 20.000 từ 50.000 | Số dư 30.000. Khi thanh toán 300.000 thì thu thêm 270.000 |
| VISIT-2 | Xem hóa đơn đã cấn đủ 150.000 | Đúng thời gian và ketoan, không còn nợ |
| NT-002 | T1 xem phiếu 100.000, thu bổ sung và in từng phiếu | Lịch sử giữ cả hai phiếu và gợi ý phần thiếu |
| NT-001 | T2 so 500.000 tạm ứng với 300.000 tiền giường | Hoàn 200.000, chuyển khoản cần mã, xem lại hiển thị đã hoàn |

Dữ liệu demo riêng và thời gian giả lập. Không gửi tiền hoặc email thật. Chưa đánh dấu Done.

## Bằng chứng trước khi sửa

Bản làm việc trên nền 3a47a04 có thay đổi chưa commit. Bộ kiểm tra bổ sung gọi lớp nghiệp vụ trên PostgreSQL riêng, áp dụng 10 migration và tách dữ liệu theo ca. Cả 8 ca đều khác kỳ vọng. Các ca hai phiên dùng cùng tài khoản, hai DbContext thao tác lần lượt với dữ liệu cũ, chưa mô phỏng hai giao dịch chạy đồng thời. Chưa kiểm tra máy in, hộp thư hay giao dịch ngân hàng. Số tiền tính bằng đồng.

| Mã | Mức | Tình huống và kết quả quan sát | Điều kiện nghiệm thu |
|---|---|---|---|
| TC-31 | P0 | Ngoại trú, phiên B hoàn hết phiếu 100.000. Phiên A vẫn hoàn được, tổng hoàn 200.000. | Tổng hoàn 100.000, chỉ một phiếu hoàn. Phiên A nhận thông báo hết số dư và tải lại. |
| TC-36 | P0 | B cấn hết 100.000 khi thanh toán, A vẫn hoàn được 100.000. | Từ chối, số dư bằng 0, không có phiếu hoàn hoặc biến động quỹ mới. |
| TC-34 | P0 | B đóng ca với 0, A đóng lại cùng ca với 100.000 thành công. | Chỉ lần đầu thành công. Giữ nguyên số kiểm đếm, thời điểm, người chốt và nhật ký lần đầu. |
| TC-29 | P0 | Ngoại trú vẫn báo và thu 300.000 gồm 100.000 xét nghiệm đánh dấu NotPerformed. | Với quy tắc miễn thu dịch vụ không thực hiện, tiền khám 150.000 và thuốc 50.000 cho tổng 200.000 trên bảng kê, QR, giao dịch và biên nhận. |
| TC-33 | P1 | Sau xuất viện, đổi giá giường một ngày từ 300.000 lên 400.000, tạm ứng 100.000. T2 tải lại vẫn báo thu 300.000 và chốt trả QUOTE_CHANGED. | Dùng giá đã ghi lúc xuất viện, hiển thị và thu 200.000. Vẫn chặn nếu số dư thực sự thay đổi sau khi xem. |
| TC-30 | P1 | Đổi giá thuốc sau thanh toán, chi tiết đọc lại cộng thành 350.000 trong khi hóa đơn lưu 300.000. | Chi tiết, bản in lại và email giữ tổng 300.000 cùng đơn giá, số lượng và phần BHYT ban đầu. |
| TC-35 | P1 | Cấn đủ 300.000, chi tiết lấy ngày tạo 20/12 thay vì ngày chốt 23/12, thiếu thu ngân. | Hiện đúng thời điểm chốt và ketoan, không tạo giao dịch tiền 0. |
| TC-32 | P1 | T2 nhận hoàn chuyển khoản 200.000 không có mã tham chiếu sau khi ứng 500.000 và tính giường 300.000. | Đề xuất yêu cầu mã như ngoại trú. Thiếu mã thì không ghi Refund, có mã thì lưu đúng một lần, không tính vào quỹ tiền mặt. |

## Thứ tự triển khai

### 1. Bảo vệ số dư và chốt ca

- Đưa TC-31, 36, 34 vào bộ integration test trước khi sửa. Xem BillingService.RefundDepositAsync, LockDepositPaymentByIdAsync, SettleDischargeAsync và CashierShiftService.CloseShiftAsync. Giả thuyết cần xác minh là EF trả về đối tượng đã theo dõi dù truy vấn đã khóa hàng.
- Dùng DbContext ngắn cho từng giao dịch hoặc đọc lại trạng thái sau khóa. Thống nhất thứ tự khóa ca → hồ sơ/hóa đơn → phiếu theo ID. Kiểm tra đúng lượt ngoại trú hoặc đợt nội trú. Trong cùng transaction, chỉ ghi khi tổng đã cấn cộng tổng đã hoàn không vượt giá trị phiếu và ca còn mở.
- Đóng ca có điều kiện theo trạng thái đang mở, kiểm tra số dòng cập nhật. Gắn mã thao tác duy nhất để gửi lại không ghi hai lần, vẫn cho phép hai lần nộp bổ sung hợp lệ cùng số tiền. WinForms khóa nút khi chờ, tải lại số dư khi xung đột.
- Chạy hai phiên song song cho hoàn/hoàn, hoàn/cấn, thu/đóng ca và đóng/đóng. Kiểm tra số dòng Payments, nhật ký, số dư, tiền mặt dự kiến và việc hoàn tác khi lỗi giữa chừng.

### 2. Thống nhất số phải thu

- BillingService.BuildInvoiceLineItems dùng cùng quy tắc lọc khi xem, tính BHYT, tạo QR và chốt. Xác nhận với PO cách xử lý NotPerformed, Pending và InProgress trước khi áp dụng. Nếu dịch vụ đổi trạng thái trong lúc mở QR, hủy báo giá cũ và yêu cầu xác nhận lại. Lập danh sách hóa đơn cũ cần đối soát, không tự sửa phiếu đã thu.
- InpatientService dùng chung dữ liệu chi phí đã lưu khi xuất viện cho cả xem và chốt T2. Kiểm tra thêm đổi giường, thuốc và cận lâm sàng có lên đúng một lần theo đợt. Nếu thiếu dữ liệu đã chốt thì cảnh báo rõ để đối soát.
- Thống nhất quy tắc mã hoàn chuyển khoản T2 với PO, kiểm tra ở cả WinForms và BLL. Hoàn tiền không tạo QR thu vào tài khoản bệnh viện.

### 3. Giữ nguyên chứng từ đã chốt

- BillingService.GetInvoiceDetailAsync đọc các dòng chi phí đã lưu. Rà schema hiện có trước khi thêm migration cho đơn giá, quyền lợi BHYT, thời điểm và người chốt. Lưu cả trường hợp cấn đủ. Với dữ liệu cũ chỉ khôi phục từ chứng từ hoặc nhật ký xác định được, đánh dấu thiếu dữ liệu nếu không đủ căn cứ.
- Dùng chung dữ liệu cho CashierQrAndPrintHelper, NurseCashierPage và InpatientCashierPage. Phân biệt tổng chi phí, BHYT, người bệnh chịu, đã cấn, thực thu, đã hoàn và còn nợ. Sau khi chốt, còn nợ bằng 0. In đúng thu ngân và số tiền bằng chữ.

### 4. Điểm cần kiểm tra trực tiếp trên WinForms

Các mục sau mới rà qua mã, chưa tính vào 8 ca trên.

- T1 khi đã đủ định mức vẫn có thể gợi ý lại toàn bộ mức thu. Đề xuất mặc định phần thiếu, cho nhập bổ sung chủ động và hỗ trợ in lại từng phiếu.
- Thử in bảng kê dài nhiều trang, kiểm tra mất dòng, tên thu ngân T2, xem trước địa chỉ nhận email và nội dung biên nhận khi cấn đủ hoặc hoàn dư.
- Ngoại trú hiện ưu tiên hoàn toàn bộ phần còn lại bằng tiền mặt trên giao diện. Chốt nhu cầu hoàn một phần và chuyển khoản trước khi mở thêm tùy chọn.

## Điều kiện bàn giao

1. Kiểm tra migration trên DB mới và bản sao DB cũ, gồm bảng system_configurations từng thiếu ở môi trường chạy chính. Không reset dữ liệu đang dùng.
2. Chạy xUnit và TC-01–36, kèm các ca song song. Lưu kết quả theo mã, số dư trước/sau và nhật ký đã ẩn dữ liệu cá nhân.
3. UAT bằng ketoan trên hai phiên. Thử cả tiền mặt và chuyển khoản, T1 nộp nhiều lần, T2 thu thêm/vừa đủ/hoàn dư, ngoại trú có và không BHYT. Kiểm tra lại QR của bốn luồng khi số phải thu đổi, hủy QR không ghi tiền. Quét thử không cần chuyển tiền thật.
4. Chỉ đề nghị hoàn tất khi P0/P1 đã qua kiểm thử theo quy tắc được duyệt, quỹ và chứng từ khớp, người dùng duyệt giao diện. Không thay đổi HIS-13.

