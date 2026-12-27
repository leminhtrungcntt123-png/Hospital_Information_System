# Thiết kế WinForms thu ngân ngoại trú — HIS-39 và HIS-40

**Bước 3 · Bản thiết kế để review.** [HIS-39](https://leminhtrungcntt1-1789994098096.atlassian.net/browse/HIS-39) phụ trách bảng kê và hiệu lực thẻ BHYT. [HIS-40](https://leminhtrungcntt1-1789994098096.atlassian.net/browse/HIS-40) phụ trách tạm ứng ngoại trú, xác nhận thanh toán, in hóa đơn và gửi email biên nhận. Dữ liệu BHYT lấy từ PostgreSQL của HIS. Luồng tạm ứng và quyết toán nội trú thuộc [HIS-57](https://leminhtrungcntt1-1789994098096.atlassian.net/browse/HIS-57).

## VietQR ngoại tuyến trên WinForms · HIS-40 và HIS-57

Thu ngân mở ca, chọn đúng lượt khám hoặc đợt nhập viện, chọn **Chuyển khoản** rồi bấm **Tạo VietQR**. HIS đọc tài khoản nhận tiền từ cấu hình Billing. QRCoder tạo ảnh tại máy. Mỗi mã gắn với ID của hồ sơ trong HIS, phiếu tạm ứng có thêm mã phân biệt từng lần tạo.

| Nghiệp vụ | Tiền trên QR | Tiền tố |
| --- | --- | --- |
| Ngoại trú đã hoàn tất khám | Bệnh nhân phải trả sau BHYT trừ toàn bộ số dư tạm ứng của lượt | TT NG |
| Tạm ứng ngoại trú | Số tiền nhập cho lượt đã chọn | TU NG |
| T1 nội trú | Số tiền nhập cho đợt đang điều trị | TU NT |
| T2 nội trú | Chênh lệch dương sau BHYT và tạm ứng của đợt có chỉ định xuất viện | TT NT |

Khi số dư vừa đủ, thu ngân chốt hóa đơn 0 đồng phát sinh. Nếu còn dư, quầy ngoại trú xác nhận hoàn tiền mặt khi chốt. T2 hỗ trợ hoàn tiền mặt hoặc chuyển khoản. Cả hai trường hợp đều ẩn QR thu tiền.

Thu ngân kiểm tra tiền về, nhập mã giao dịch và xác nhận. Hủy cửa sổ QR sẽ quay về màn thu. Khi số dư thay đổi, tải lại bảng kê để đối chiếu. Mã tham chiếu ngân hàng được kiểm tra trùng trong giao dịch PostgreSQL. Với bản báo cáo, dùng dữ liệu và mã giao dịch giả lập.

Kiểm tra nhanh bằng lượt có nghĩa vụ 300.000 đ, hai phiếu 50.000 đ và 75.000 đ. QR phải hiện 175.000 đ. Quét và so sánh nội dung với dòng dưới ảnh, hủy rồi kiểm tra lịch sử, sau đó tạo lại và xác nhận một lần.

## 1. Hiện trạng ban đầu trên nhánh `feature/HIS-50-inpatient-records`

Đối chiếu mã nguồn tại `195448e`, mô tả và AC trên Jira, cấu hình EF Core và model snapshot. Các wireframe trong tài liệu là bản để review trước khi dựng Figma. Việc xác minh schema và dữ liệu trên PostgreSQL đang chạy thuộc bước triển khai.

| Hạng mục | Đã có trong repo | Phần cần hoàn thiện |
| --- | --- | --- |
| Màn hình ngoại trú | `NurseNavigation` mở `NurseCashierPage` từ mục **Thu ngân Ngoại trú & BHYT**. Trang có tìm kiếm, lọc trạng thái, danh sách lượt khám, bảng kê, mở/đóng ca và thanh toán. | Tái sử dụng trang. Gộp điểm vào thanh toán, giảm số cột danh sách, cố định thanh thao tác. Ô tìm đang gợi ý mã hóa đơn, trong khi `GetPendingInvoicesAsync` chưa lọc theo mã đó. |
| Bảng kê | `GetInvoiceDetailAsync` trả từng dòng công khám, thuốc, dịch vụ và tiền BHYT/người bệnh trả. BLL làm tròn phần BHYT theo dòng đến đồng, `MidpointRounding.AwayFromZero`, rồi cộng tổng. | Dùng cùng phép tính BLL khi tải bảng kê và khi xác nhận thu. Phát hiện thay đổi bảng kê trước khi ghi giao dịch. |
| Hiệu lực BHYT | BLL chọn thẻ `IsActive` của bệnh nhân có `ValidFrom ≤ ExamDate ≤ ValidTo`. `ExamDate` lấy từ giờ bắt đầu slot, hoặc `Appointment.CreatedAt` nếu thiếu slot. DTO có ngày hiệu lực của thẻ được chọn. | Trả thêm trạng thái và kỳ hiệu lực của thẻ chưa tới hạn hoặc đã hết hạn. Hiện các trường hợp này cùng hiển thị **Không áp dụng BHYT**. Dùng cùng quy tắc chọn thẻ cho danh sách, chi tiết và checkout. |
| Thanh toán và ca thu | `CheckoutInvoiceAsync` có transaction, khóa lượt khám trên PostgreSQL, kiểm tra ca mở, tạo/cập nhật hóa đơn, ghi khoản thu dương và `SETTLE_INVOICE`. Request hỗ trợ `IdempotencyKey` và `RequireCompletedVisit`, nhưng trang WinForms hiện dùng giá trị mặc định. Ca được lưu trong `access_logs` với `EntityName = cashier_shifts`. | Truyền khóa theo lần xác nhận, kiểm tra quyền và ca từ phiên hiện hành, yêu cầu khám hoàn tất theo quy tắc được duyệt. Dùng `InvoiceId` trả về để tải hóa đơn đã lưu. Hiện thông báo thành công lấy mã từ chi tiết cũ và có thể hiển thị **Chưa lập**. |
| Tạm ứng ngoại trú | `IBillingService` có lập phiếu, tra số dư, hoàn tiền và checkout nhận một `DepositId`. `SettleDischargeAsync` có logic dùng nhiều phiếu nhưng truy vấn theo bệnh nhân. `NurseCashierPage` chưa có thao tác tạm ứng. | Bổ sung UI và giới hạn phiếu theo lượt khám và phạm vi ngoại trú. Kiểm tra ranh giới khi lượt khám được dùng làm nguồn nhập viện. |
| Hóa đơn và in | `Invoice` lưu tổng tiền, tổng BHYT, tiền bệnh nhân trả và tỷ lệ áp dụng. `InvoiceItem` lưu loại, diễn giải và thành tiền. WinForms có mẫu `PrintDocument` / `PrintPreviewDialog` ở trang khám và cận lâm sàng. | Thêm xem trước/in/in lại trên trang thu ngân. `GetInvoiceDetailAsync` dựng lại dòng từ bệnh án và giá danh mục, kể cả khi đã có hóa đơn. Bản in và email cần đọc dữ liệu chốt lúc thu. |
| Email biên nhận | WinForms đã gọi `AddHisBusiness`, nơi đăng ký `IEmailSender` và cấu hình SMTP. Web có mẫu HTML và `PaymentReceiptEmailQueue` được đăng ký bằng hosted service. Mã JS thu ngân Web trên nhánh này là màn hình giữ chỗ. | Tái sử dụng mẫu HTML ở tầng dùng chung. Gửi từ WinForms sau khi lưu. Đường gửi dành cho thu ngân cần trả kết quả thật vì `NotificationService.SendEmailNotificationAsync` hiện bắt lỗi SMTP và vẫn trả thành công. |

## 2. Luồng thao tác

```mermaid
flowchart LR
    A[Chọn lượt khám] --> B[Bảng kê và hiệu lực BHYT]
    A --> J[Lập phiếu hoặc tra số dư tạm ứng ngoại trú]
    J --> B
    B --> C{Có quyền thu, ca mở và lượt đủ điều kiện?}
    C -- Chưa --> D[Hiện lý do và thao tác phù hợp]
    D --> B
    C -- Có --> E[Xác nhận cấn trừ và số thu thêm hoặc hoàn]
    E --> F[Kiểm tra lại và lưu giao dịch]
    F -- Bảng kê thay đổi --> B
    F -- Đã lưu --> G[Hiển thị hóa đơn đã lưu]
    G --> H[Xem trước và in]
    G --> I[Gửi email biên nhận]
    H -- Lỗi in --> G
    I -- Lỗi gửi --> G
```

### Khung A — Danh sách lượt khám và bảng kê

Giữ điều hướng **Top Nav → Sidebar → Thu ngân Ngoại trú & BHYT**. Dùng `ClassicPageShell`, `ThemeColors`, kiểu chữ Segoe UI, màu chính `#1B6EC2`, nền nội dung `#EEF2F7`, nền sidebar `#F2F4F8` và viền `#78808A`. Thanh trạng thái ca và hành động chính cố định. Chỉ cuộn trong danh sách và bảng kê. Bố cục tham chiếu ở tỷ lệ 40/60, co theo kích thước cửa sổ và DPI.

```text
Thu ngân ngoại trú & BHYT             Ca #12 · Đang mở     [Đóng ca] [Làm mới]
┌──────────────────────────────────┬───────────────────────────────────────────────────────┐
│ Tìm mã lượt, mã HĐ, tên hoặc SĐT   │ Nguyễn Minh An · HIS-00042 · 23/12/2026               │
│ [Chờ thu ▾]              [Tìm]   │ BHYT còn hiệu lực · 01/01/2026 – 31/12/2026 · 80%     │
│                                  │ Thẻ ••••1234  [Chi tiết BHYT]                          │
│ Mã lượt │ Bệnh nhân │ Trạng thái │                                                       │
│ 00042  >│ Nguyễn…   │ Chờ thu    │ Diễn giải   │ SL  │ Thành tiền │ BHYT   │ BN trả    │
│ 00043   │ Trần…     │ Đã thu     │ Công khám   │ 1   │ 150.000    │ 120.000│ 30.000    │
│                                  │ Cận lâm sàng│ 1   │ 100.000    │  80.000│ 20.000    │
│                                  │ Thuốc       │ 2   │  50.000    │  40.000│ 10.000    │
├──────────────────────────────────┴───────────────────────────────────────────────────────┤
│ Tổng 300.000 đ      BHYT 240.000 đ      Còn phải thu 60.000 đ           [Thanh toán]     │
└──────────────────────────────────────────────────────────────────────────────────────────┘
```

- Bộ lọc **Chờ thu / Đã thu / Tất cả**. Bổ sung lọc đúng mã hóa đơn `HD-…` trong BLL để thu ngân tìm lại bản đã lưu. Tên bệnh nhân, ngày khám và khoa đầy đủ hiển thị ở panel phải.
- Chọn dòng bằng chuột hoặc phím mũi tên sẽ tải chi tiết qua `CellClick` và `SelectionChanged`. Gộp hai sự kiện cho cùng `AppointmentId`. Khi chọn nhanh nhiều dòng, chỉ cập nhật kết quả thuộc dòng hiện tại. Tắt thao tác thu trong lúc tải hoặc khi tải lỗi.
- **Chi tiết BHYT** hiển thị trạng thái bằng chữ, kỳ hiệu lực, ngày dùng để xét và tỷ lệ áp dụng. Khi có thẻ nhưng không đủ điều kiện, hiển thị lý do và tiền BHYT bằng 0. Nếu bệnh nhân không có thẻ trong HIS, hiển thị **Chưa có thẻ**. Thẻ đã ngừng sử dụng hiển thị **Thẻ không hoạt động** khi chỉ còn thẻ lưu lịch sử.
- Hóa đơn đã thanh toán dùng cùng panel ở chế độ chỉ đọc, lấy số tiền đã chốt và hiển thị **Xem trước / In hóa đơn / Gửi biên nhận**. Sau checkout, lọc **Chờ thu** có thể loại dòng vừa thanh toán, nên mở ngay khung C theo ID trả về trước khi làm mới danh sách.

### Khung B — Xác nhận thanh toán

```text
Xác nhận thu viện phí
Nguyễn Minh An · HIS-00042 · Ca #12
Còn phải thu                  60.000 đ
Phương thức                   (●) Tiền mặt   ( ) Chuyển khoản
Mã giao dịch                  [                         ]  Khi chọn chuyển khoản
Ghi chú                       [                         ]  Tùy chọn
                                      [Quay lại] [Xác nhận thu]
```

- Lấy người thu từ phiên đăng nhập. UI kiểm tra quyền `Cashier` và ca đang mở. BLL xác minh lại quyền, ca và trạng thái lượt trước khi ghi. Bác sĩ dùng luồng khám riêng. Việc dùng tài khoản điều dưỡng có quyền `Cashier` hay chỉ `ketoan` để thu cần PO chốt theo phân quyền hiện tại.
- Phương thức giữ theo phạm vi đang có là tiền mặt và chuyển khoản tại quầy. Với chuyển khoản, thu ngân đối chiếu giao dịch đã nhận và nhập mã tham chiếu theo quy tắc đã duyệt.
- Khi xác nhận, khóa nút và giữ một `IdempotencyKey` cho lần thu. Nếu mất kết nối sau khi gửi, tải lại hóa đơn theo lượt khám hoặc thử lại cùng khóa khi kết quả chưa rõ. Nếu quầy khác đã thu, hiển thị hóa đơn đã lưu. Nếu tiền, dòng phí hoặc thẻ áp dụng đã đổi, quay về bảng kê mới và yêu cầu xác nhận lại.
- Nếu số phải trả là 0, đề xuất **Xác nhận hoàn tất** để chốt hóa đơn với số tiền bằng 0. Ràng buộc hiện tại chỉ cho phép `Payment.Amount > 0`, nên trường hợp này ghi hóa đơn và nhật ký theo luồng BLL, không tạo khoản thu 0 đồng.

### Khung C — Hóa đơn đã lưu, in và gửi biên nhận

```text
Đã thanh toán · HD-000042 · PT-00000099
Nguyễn Minh An · HIS-00042 · 23/12/2026 10:15 · Tiền mặt · 60.000 đ
[Xem trước] [In hóa đơn]

Email biên nhận   [ an@example.test                  ] [Gửi biên nhận]
Trạng thái       Chưa gửi
                                                       [Về danh sách]
```

- **In:** `Xem trước` mở `PrintPreviewDialog`; `In hóa đơn` chọn máy in. Mẫu tài chính gồm mã hóa đơn, mã lượt, thời điểm, đơn vị, người thu, các dòng phí, tổng BHYT, số người bệnh trả và phương thức. In lại từ cùng hóa đơn khi đổi máy in hoặc sau khi mở lại ứng dụng. Hủy hộp thoại in quay về hóa đơn; lỗi in hiển thị ở khung C.
- **Email:** gợi ý `PatientEmail` nếu có, cho sửa và yêu cầu thu ngân xác nhận địa chỉ trước khi gửi. Các trạng thái UI gồm **Chưa gửi**, **Đang gửi**, **Đã gửi tới máy chủ email**, **Gửi thất bại** và **Chưa cấu hình email**. Nếu kết quả gửi chưa xác định do timeout, hiển thị **Chưa xác định** để thu ngân cân nhắc trước khi gửi lại. Email chỉ chứa dữ liệu biên nhận tài chính, dùng hộp thư kiểm thử khi demo.
- Thử in hoặc gửi lại dùng `InvoiceId` đã chốt, độc lập với xác nhận thu. Trạng thái email của bản demo được phản hồi trong phiên hiện tại. Lịch sử gửi qua nhiều phiên hoặc tự động thử lại là quyết định riêng nếu PO yêu cầu.

### Khung D — Tạm ứng ngoại trú (HIS-40)

Khung A có mục **Tạm ứng của lượt khám** với nút **Thu tạm ứng** và **Lịch sử tạm ứng**. Khung B xác nhận số cấn trừ theo từng phiếu, khoản thu thêm hoặc khoản dư. Khung C hiển thị số tiền đã chốt, các phiếu đã dùng và trạng thái hoàn dư.

```text
Tạm ứng ngoại trú · Nguyễn Minh An · HIS-00042
Đã thu 100.000 đ   Đã cấn trừ 0 đ   Đã hoàn 0 đ   Còn khả dụng 100.000 đ

Mã phiếu   │ Ngày thu   │ Đã thu  │ Đã dùng │ Đã hoàn │ Còn lại │ Hình thức
TU-000101  │ 23/12/2026 │ 100.000 │       0 │       0 │ 100.000 │ Tiền mặt

[Thu tạm ứng] [Xem phiếu] [Hoàn số dư] [Về bảng kê]
```

1. **Lập phiếu.** Thu ngân có quyền và ca mở chọn lượt ngoại trú đã tiếp nhận, nhập số tiền dương, phương thức, mã tham chiếu nếu chuyển khoản và ghi chú nếu cần. BLL kiểm tra đúng bệnh nhân, lượt khám và điều kiện thu. Ghi `PaymentType.Deposit` với người thu, thời điểm và mã `TU-…`. Có thể lập phiếu bổ sung khi lượt còn đủ điều kiện và hóa đơn chưa chốt.
2. **Tra số dư.** Tìm bằng mã lượt hoặc mã phiếu. Nếu tra từ thông tin bệnh nhân, chọn lượt cụ thể trước khi xem số dư. Hiện theo từng phiếu và tổng của lượt với công thức `Còn lại = Đã thu − Đã cấn trừ − Đã hoàn`.
3. **Cấn trừ khi chốt bảng kê.** Lấy phần bệnh nhân phải trả sau BHYT từ HIS-39. Đề xuất dùng phiếu còn số dư theo thứ tự thu cũ trước (`PaidAt`, rồi `Id`) và hiển thị phân bổ để thu ngân xác nhận. Khi ghi, khóa lượt và phiếu liên quan, kiểm tra lại số tiền và lưu phân bổ cùng hóa đơn. Nếu số dư hoặc bảng kê thay đổi, tải lại và yêu cầu xác nhận lại.
4. **Thu thêm hoặc hoàn.** Thiếu thì ghi `Payment` cho phần thiếu. Vừa đủ thì chốt hóa đơn và nhật ký cấn trừ, không tạo giao dịch 0 đồng. Dư thì hiện số tiền theo từng phiếu. Khi thực hoàn tại quầy, xác nhận số tiền, lý do, phương thức và mã tham chiếu nếu chuyển khoản, rồi ghi `Refund` gắn phiếu gốc. Phần chưa thực hoàn hiển thị **Còn dư chờ hoàn** và có thể xử lý từ lịch sử. Nếu hủy lượt trước khi chốt, cho hoàn phần còn khả dụng trên phiếu với lý do.
5. **Chứng từ và thao tác lặp.** Hóa đơn và biên nhận tách phần bệnh nhân phải trả, đã cấn trừ, thực thu thêm và thực hoàn. Lập phiếu, chốt và hoàn dùng khóa chống ghi trùng theo từng thao tác. Nếu mất kết nối, tra kết quả trước khi thử lại cùng khóa. Chỉ ghi nhận hoàn khi thu ngân xác nhận khoản tiền đã thực hoàn.

Ví dụ với số bệnh nhân phải trả **300.000 đ**. Phiếu khả dụng **200.000 đ** thì thu thêm 100.000 đ. Có **300.000 đ** thì cấn trừ đủ. Có **350.000 đ** thì cấn trừ 300.000 đ và xử lý hoàn 50.000 đ theo phiếu còn dư.

#### Tách tạm ứng ngoại trú và nội trú

| | Ngoại trú · HIS-40 | Nội trú · HIS-57 |
| --- | --- | --- |
| Đối tượng | `AppointmentId` + phạm vi ngoại trú | Đợt điều trị + phạm vi nội trú |
| Màn hình | **Thu ngân Ngoại trú & BHYT** | **Thu ngân Nội trú** · T1/T2 |
| Phiếu được sử dụng | Phiếu ngoại trú của đúng lượt khám | Phiếu nội trú của đúng đợt nằm viện |

Cùng bệnh nhân có thể có nhiều lượt và lượt ngoại trú có thể là nguồn nhập viện. Khi tra, cấn trừ hoặc hoàn phải xác minh cả loại phiếu lẫn ID lượt/đợt liên kết tại BLL. Đề xuất dùng dấu phân loại có cấu trúc, xác minh cách lưu hiện có trước khi chốt migration. Phiếu cũ chưa xác định được phạm vi cần đối chiếu trước khi dùng. `PatientId`, thời điểm thu và `SourceAppointmentId` riêng lẻ không đủ để phân loại. Kiểm thử cả hai chiều để quầy ngoại trú và nội trú không lấy nhầm phiếu của nhau.

## 3. Hợp đồng giữa WinForms và BLL

| Thao tác | Hiện có | Thiết kế đề xuất |
| --- | --- | --- |
| Danh sách | `GetPendingInvoicesAsync(search, invoiceStatus)` | Giữ hợp đồng, hỗ trợ tìm mã hóa đơn. Bảo toàn thứ tự lọc và giới hạn hiện có. |
| Xem trước thu | `GetInvoiceDetailAsync(appointmentId)` → `Result<InvoiceDetailDto>` | Bổ sung trạng thái BHYT tại ngày khám, kỳ hiệu lực, thông tin thẻ hiển thị và thẻ thực sự áp dụng. Giữ `HasInsurance` mang nghĩa có thẻ được áp dụng cho các caller hiện hữu. BLL sinh dấu nhận diện bảng kê từ các dòng phí, tổng và thẻ áp dụng để checkout so lại. |
| Chốt hóa đơn | `CheckoutInvoiceAsync(CheckoutInvoiceRequest)` → `Result<int>` | Tái sử dụng `AppointmentId`, `Method`, `ReferenceCode`, `Note`, `CashierAccountId`, `IdempotencyKey`, `RequireCompletedVisit`. Thêm dấu nhận diện bảng kê dạng tương thích ngược nếu caller Web cũ vẫn cần dùng. Kiểm tra lại bên trong transaction. Kết quả lặp cùng khóa chỉ hợp lệ khi khớp lượt khám, người thu và yêu cầu gốc. Nếu cùng lúc có hai ca thu, khóa lượt khám và kiểm tra hóa đơn đã chốt sau khi lấy khóa. |
| Đọc chứng từ | `GetInvoiceDetailAsync` hiện trả dữ liệu dựng lại theo lượt | Bổ sung phép đọc bản chốt theo `InvoiceId`, với số tiền đã lưu và các giao dịch đã ghi. UI, in và email dùng chung dữ liệu này. Với hóa đơn cũ thiếu SL/đơn giá/BHYT theo dòng, dùng các trường lịch sử có sẵn, giữ nguyên tổng đã lưu và ẩn dữ liệu từng dòng không thể khôi phục. |
| Gửi biên nhận | `IEmailSender` và mẫu `BuildReceiptEmailHtml` | Dịch vụ BLL dùng chung nhận `InvoiceId`, người thao tác và địa chỉ nhận. Đọc chứng từ đã chốt, định dạng HTML, gọi transport và trả kết quả gửi thực tế. WinForms dùng DI hiện tại. Hàng đợi Web có thể tái sử dụng phần định dạng, theo kiểm thử hồi quy. |
| Tạm ứng ngoại trú | `CreateDepositAsync`, `GetPatientDepositSummaryAsync`, `RefundDepositAsync` và `CheckoutInvoiceAsync` | Tái sử dụng phép tính số dư và ghi giao dịch. Đường gọi của quầy ngoại trú yêu cầu `AppointmentId` và loại phiếu. Bổ sung trả phân bổ theo phiếu và ghi nguyên tử lúc chốt. Hàm gom phiếu theo bệnh nhân cần được giới hạn phạm vi trước khi dùng cho luồng này. |

Chiều gọi sử dụng `NurseCashierPage → IBillingService/ICashierShiftService → AppDbContext → PostgreSQL`. Nhánh in đi từ WinForms tới `PrintDocument`. Nhánh email đi qua dịch vụ biên nhận và `IEmailSender`. API ở đây là hợp đồng service nội bộ để WinForms gọi trực tiếp.

### Quy tắc tính và chọn thẻ đề xuất

1. Dùng ngày khám theo BLL hiện tại và giới hạn ngày hiệu lực bao gồm cả hai đầu. Khi nhiều thẻ cùng hiệu lực, đề xuất ưu tiên `ValidFrom` gần nhất, rồi `Id` giảm dần để có kết quả ổn định. Áp dụng đúng một kết quả chọn thẻ cho tính tiền và lưu `InsuranceCardId`.
2. Khi không có thẻ đủ điều kiện, ưu tiên hiển thị thẻ đang hoạt động đã hết hạn gần nhất. Nếu không có, hiển thị thẻ đang hoạt động sắp tới hạn gần nhất. Khi chỉ có thẻ lưu lịch sử, hiển thị kỳ hiệu lực kèm trạng thái không hoạt động. Đây là thẻ để tra cứu, phần BHYT áp dụng vẫn bằng 0.
3. Lấy tỷ lệ từ quy tắc hiện hành trong `GetBaseCoveragePct`, gồm cấu hình tuyến của HIS. Tổng từng dòng bằng `SL × Đơn giá`. Phần BHYT được làm tròn theo dòng như BLL hiện tại. Tổng bệnh nhân trả bằng tổng tiền trừ phần BHYT. Tiền thực thu được lấy từ giao dịch đã lưu, có thể khác số bệnh nhân trả khi dữ liệu nghiệp vụ đã có khoản cấn trừ.

## 4. ERD logic và dữ liệu đã chốt

```mermaid
erDiagram
    PATIENTS ||--o{ APPOINTMENTS : books
    PATIENTS ||--o{ INSURANCE_CARDS : holds
    PATIENTS ||--o{ INVOICES : billed
    INSURANCE_PLANS ||--o{ INSURANCE_CARDS : defines
    APPOINTMENTS ||--o| INVOICES : generates
    INSURANCE_CARDS o|--o{ INVOICES : applied
    INSURANCE_PLANS o|--o{ INVOICES : applied
    INVOICES ||--o{ INVOICE_ITEMS : itemizes
    INVOICES ||--o{ PAYMENTS : records
    ACCOUNTS o|--o{ PAYMENTS : collects
    ACCOUNTS o|--o{ ACCESS_LOGS : acts
```

- **Có trong EF Core:** `invoices` lưu một hóa đơn theo lượt khám, FK thẻ/gói BHYT tùy chọn và các tổng đã chốt. `invoice_items` lưu `category`, `description`, `amount`. `payments` lưu phương thức, số tiền và người thu. Ca thu và nhật ký quyết toán được biểu diễn trong `access_logs`, không có FK ca riêng trong `payments`.
- **Phương án cho chứng từ mới:** Nếu mẫu in cần SL, đơn giá và tiền BHYT theo từng dòng, đề xuất snapshot các trường này trên `invoice_items` ngay khi checkout chốt hóa đơn. Dùng cột nullable cho chứng từ cũ. Đồng bộ chi tiết khi chốt cả hóa đơn mới và hóa đơn đã tạo trước để tổng và dòng cùng nguồn. Nếu PO chọn mẫu chỉ có thành tiền theo dòng và tổng BHYT, tận dụng schema đang có. Kiểm tra schema thực tế và migration drift trước khi quyết định migration.
- `Payment.ReceiptEmail` đang được BLL dùng để lưu metadata cho một số giao dịch, gồm mã tham chiếu và khóa lặp. Địa chỉ gửi lại lấy từ yêu cầu đã xác nhận hoặc giải pháp lưu trạng thái gửi được duyệt riêng.

## 5. Kịch bản mang sang bước review

| Kịch bản | Kết quả kỳ vọng |
| --- | --- |
| Thẻ còn hiệu lực, đúng ngày bắt đầu hoặc ngày hết hạn | Hiện kỳ hiệu lực và tính đúng phần BHYT theo bảng kê. |
| Thẻ hết hạn, chưa đến hạn, ngừng hoạt động hoặc chưa có thẻ | Hiện đúng từng trạng thái. Phần BHYT áp dụng bằng 0. |
| Ca đóng, thiếu quyền, lượt chưa hoàn tất hoặc hai quầy cùng thu | Thao tác hiển thị đúng lý do. BLL từ chối yêu cầu không đủ điều kiện và chỉ một giao dịch được ghi cho cùng lần thu. |
| Giá đổi giữa lúc xem và xác nhận | Hệ thống tải bảng kê mới để xác nhận lại. |
| Hóa đơn đã chốt, giá danh mục thay đổi sau đó | Xem, in lại và gửi email dùng mã và số tiền lịch sử. |
| Hóa đơn 0 đồng hoặc chứng từ cũ thiếu thông tin cấp dòng | Hoàn tất và hiển thị theo dữ liệu có thể xác minh, giữ nguyên số tiền đã ghi. |
| Máy in lỗi, SMTP lỗi, SMTP tắt hoặc địa chỉ sai | Hóa đơn vẫn truy cập được, trạng thái lỗi đúng với thao tác và có đường thử lại. |
| Tạm ứng thiếu, đủ, dư hoặc có nhiều phiếu | Phân bổ đúng phiếu, số dư sau thao tác chính xác. Chỉ ghi khoản thực thu/hoàn dương; phần chưa hoàn vẫn tra được. |
| Hai lượt ngoại trú cùng bệnh nhân hoặc lượt ngoại trú chuyển nội trú | Mỗi quầy chỉ tra, cấn trừ và hoàn phiếu đúng loại, đúng lượt/đợt. Phiếu không rõ phạm vi cần đối chiếu. |
| Lập phiếu, chốt hoặc hoàn bị gửi lặp; hủy lượt | Mỗi thao tác chỉ ghi một lần. Khi hủy, hoàn tối đa phần khả dụng và lưu lý do. |

**Nội dung cần PO/nhóm duyệt ở bước 4** gồm ngày xét hạn và thứ tự chọn thẻ, quyền thu giữa `ketoan` và điều dưỡng, thời điểm chốt lượt khám, mã tham chiếu chuyển khoản, xử lý hóa đơn 0 đồng, chi tiết cần trên mẫu in và yêu cầu lưu lịch sử gửi email.

## Ghi chú quản lý phạm vi

- **HIS-39:** Bảng kê và BHYT, cung cấp số bệnh nhân phải trả cho HIS-40.
- **HIS-40:** Luồng tạm ứng ngoại trú đã được bổ sung vào thiết kế bước 3, gồm lập phiếu, tra số dư, cấn trừ, thu thêm/hoàn dư và chứng từ. Ở bước 4, chốt điều kiện lập phiếu, thứ tự phân bổ, cách nhận diện phiếu cũ và dữ liệu phân loại cần lưu.
- **HIS-57/HIS-58:** T1/T2 và định mức tạm ứng nội trú. Kịch bản giao thoa hai luồng được kiểm thử trong HIS-40. Thay đổi nghiệp vụ T1/T2 được quản lý ở ticket nội trú tương ứng.

## Mã nguồn và quy ước tham chiếu

- [NurseNavigation](../../src/HIS.WinForms/Navigation/NurseNavigation.cs) · [NurseCashierPage](../../src/HIS.WinForms/Pages/NurseClassic/NurseCashierPage.cs) · [RolePermissions](../../src/HIS.BLL/Security/RolePermissions.cs)
- [IBillingService](../../src/HIS.BLL/Interfaces/IBillingService.cs) · [BillingService](../../src/HIS.BLL/Services/BillingService.cs) · [BillingDtos](../../src/HIS.BLL/DTOs/BillingDtos.cs) · [CashierShiftService](../../src/HIS.BLL/Services/CashierShiftService.cs)
- [Invoice EF config](../../src/HIS.DAL/Configurations/InvoiceConfiguration.cs) · [InvoiceItem EF config](../../src/HIS.DAL/Configurations/InvoiceItemConfiguration.cs) · [InsuranceCard EF config](../../src/HIS.DAL/Configurations/InsuranceCardConfiguration.cs) · [EF snapshot](../../src/HIS.DAL/Migrations/AppDbContextModelSnapshot.cs)
- [Mẫu in WinForms](../../src/HIS.WinForms/Pages/ParaclinicalPage.cs) · [PaymentReceiptEmailQueue](../../src/HIS.Web/Workers/PaymentReceiptEmailQueue.cs) · [NotificationService](../../src/HIS.BLL/Services/NotificationService.cs) · [PaymentReceiptEmailTests](../../tests/HIS.Tests/Unit/PaymentReceiptEmailTests.cs)
- [Quy tắc nghiệp vụ](business-rules.md) · [Chuẩn UI WinForms](winforms-ui-standards.md) · [Kiến trúc nội trú](inpatient-architecture.md)
