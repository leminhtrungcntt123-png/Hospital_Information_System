# Task 51 — Tổng hợp lỗi & hạng mục cần sửa (Từ UAT đợt 1 đến hiện tại)

Tài liệu này ghi nhận toàn bộ các lỗi còn tồn đọng và các hạng mục cần bổ sung/hoàn thiện từ lúc bắt đầu test UAT tới hiện tại (chưa sửa code, chờ rà soát xong rồi fix tập trung một lần).

---

## 1. Lỗi Database / Schema Sync (`his_db` thiếu cột & bảng so với EF Model)

### 1.1. Lỗi `42703: column m.emergency_intervention does not exist` trên `Thu ngân Ngoại trú & BHYT`
- **Triệu chứng:** Khi đăng nhập `ketoan` vào `Thu ngân Ngoại trú & BHYT` (`NurseCashierPage`), danh sách lượt khám trống (`Tổng số: 0`) và góc dưới phải báo:
  `Lỗi: 42703: column m.emergency_intervention does not exist`
- **Nguyên nhân:**
  - `BillingService.GetPendingInvoicesAsync` truy vấn `Appointments.Include(a => a.MedicalRecord)`.
  - Model `MedicalRecord` (`src/HIS.Domain/MedicalRecord.cs`) có 4 cột cấp cứu (`is_emergency`, `emergency_triage_level`, `emergency_intervention`, `emergency_outcome`) và navigation `SurgeryRecords` (`surgery_records`), được tạo trong migration `20261219153702_AddEmergencyAndSurgeryRecords.cs` (từ Jira `HIS-51`).
  - Trong PostgreSQL `his_db` hiện tại, bảng `__EFMigrationsHistory` mới chỉ có 4 migration đến `20261217051228_AddInpatientModule`, nên bảng `medical_records` thiếu 4 cột trên và thiếu bảng `surgery_records`.
- **Hướng xử lý (SQL chạy bổ sung trên pgAdmin + đồng bộ vào script seed/restore):**
  - Thêm 4 cột vào `medical_records`: `is_emergency`, `emergency_triage_level`, `emergency_intervention`, `emergency_outcome`.
  - Tạo bảng `surgery_records` (nếu chưa có) theo `20261219153702_AddEmergencyAndSurgeryRecords.cs`.
  - Kiểm tra lại `20261223153000_RestoreCashierSchemaColumns.cs` và `inpatient_test_seed.sql` để đảm bảo người khác chạy DB mới từ `full_schema.sql` cũng không bị thiếu cột/bảng (`roles` `CASHIER`, `departments.department_type`, `lab_results.result_file_path`, `lab_test_parameters`, `lab_result_items`, 4 cột cấp cứu + `surgery_records`).

---

## 2. Chức năng Thu ngân Ngoại trú & BHYT (`NurseCashierPage.cs` + `BillingService.cs`)

### 2.1. Bổ sung Tab **Tạm ứng Ngoại trú & Hoàn dư**
- **Vấn đề:** Bệnh nhân ngoại trú làm xét nghiệm chi phí cao hoặc tiểu phẫu/phẫu thuật cần đóng tạm ứng trước khi thực hiện và cấn trừ/hoàn dư khi thanh toán. Hiện `IBillingService` đã có các hàm (`CreateDepositAsync`, `GetDepositsAsync`, `RefundDepositAsync`, `RefundAllPatientDepositsAsync`, `QuickLookupPatientDepositsAsync`), nhưng `NurseCashierPage` chưa có UI để thu/hoàn tạm ứng ngoại trú.
- **Cần làm:**
  - Thêm tab/phân khu **Tạm ứng Ngoại trú & Hoàn dư** trong `NurseCashierPage` (tách phạm vi phiếu tạm ứng ngoại trú theo lượt khám, tránh lẫn với tạm ứng nội trú `NT-...`).
  - Cho phép chọn/cấn trừ phiếu tạm ứng khi bấm thanh toán lượt khám ngoại trú.

### 2.2. Thiết kế lại giao diện & luồng thu tiền (`NurseCashierPage`) theo góp ý thực tế
- **Bỏ hẳn khung phải (`Bảng kê chi tiết & Thu tiền`), dùng 1 danh sách toàn chiều rộng + chia Tab rõ ràng:**
  - **Tab 1 — `Chờ thanh toán`:** Chỉ hiển thị danh sách lượt khám đang chờ thu tiền (toàn chiều rộng màn hình), gồm các cột nhận diện để thu ngân gọi bệnh nhân: `Mã lượt`, `Họ tên`, `Ngày sinh`, `SĐT`, `Khoa`, `Ngày khám`, `Trạng thái`.
  - **Tab 2 — `Lịch sử thanh toán` (thêm mới):** Hiển thị các lượt đã xác nhận thanh toán xong (`Mã HĐ`, `Mã lượt`, `Họ tên`, `Ngày sinh`, `Tổng tiền`, `BHYT trả`, `Thực thu`, `Hình thức`, `Thời gian thu`, `Thu ngân`), hỗ trợ xem lại chi tiết, **`Xuất hóa đơn`** (in/in lại hóa đơn y tế chuẩn) và gửi email biên lai.
  - *(Kết hợp Tab 3 — `Tạm ứng Ngoại trú & Hoàn dư` ở mục 2.1).*
- **Luồng thao tác trên Tab `Chờ thanh toán`:**
  1. **Chọn bệnh nhân** trong danh sách.
  2. Bấm nút **`Xem chi phí` / `Chi tiết hóa đơn`**: Mở popup/hộp thoại hiển thị **toàn bộ chi phí** (Công khám, Cận lâm sàng/Xét nghiệm, Thuốc, SL, Đơn giá, BHYT trả, BN trả, Tổng cộng) để thu ngân đối chiếu hoặc trả lời khi bệnh nhân hỏi, sau đó đóng quay lại danh sách.
  3. Bấm nút **`Thanh toán`**: Mở popup thanh toán cho bệnh nhân đang chọn:
     - Chọn hình thức **`Tiền mặt`** (nhập tiền khách đưa → tự tính tiền thừa; chặn nếu thiếu/âm/chữ/để trống) hoặc **`Chuyển khoản`**.
     - Nếu chọn **`Chuyển khoản`**: Hiển thị/bấm **Show mã QR** với đúng số tiền tự động và nội dung chuyển khoản (tách sẵn cấu hình tài khoản/mã QR để gắn mã bạn cung cấp sau).
     - Khi đã xác nhận nhận đủ tiền → bấm **`Xác nhận thanh toán`**.
  4. **Sau khi xác nhận thanh toán:** Bệnh nhân đó **ẩn khỏi danh sách `Chờ thanh toán` luôn** và chuyển sang tab **`Lịch sử thanh toán`**, kèm tùy chọn **`Xuất hóa đơn`** chuẩn y tế ngay lúc đó.
- **Mẫu `Xuất hóa đơn` chuẩn y tế thật:**
  - Hiển thị đầy đủ: Tên cơ sở y tế, Mã hóa đơn & Ngày giờ lập, Thông tin bệnh nhân (Họ tên, Ngày sinh, SĐT, Mã thẻ BHYT nếu có), Bảng kê chi tiết từng nhóm (**Công khám**, **Cận lâm sàng / Xét nghiệm**, **Thuốc & Vật tư** kèm SL, Đơn giá, Thành tiền, BHYT trả, BN trả), Tổng cộng, Đã tạm ứng (nếu có), Thực thu/Hoàn lại, Thu ngân & Chữ ký.
- **Các hạng mục kỹ thuật đi kèm theo Test Case:**
  - Tìm kiếm theo mã hóa đơn `HD-...` trong `GetPendingInvoicesAsync`.
  - Hiển thị rõ trạng thái thẻ BHYT (`Còn hiệu lực`, `Chưa đến hạn`, `Đã hết hạn`, `Ngừng hoạt động`, `Chưa có thẻ`) và áp dụng đúng 0đ BHYT khi không hợp lệ.
  - Đồng nhất phép làm tròn BHYT theo dòng tại BLL khi xem chi tiết và khi checkout; cảnh báo nếu bảng kê thay đổi trước lúc thu.
  - Truyền `IdempotencyKey` chống bấm đúp/gửi lặp và hiển thị đúng mã hóa đơn thật vừa lưu.
  - Gửi Email biên lai thật qua `_emailSender` (trả về lỗi SMTP rõ ràng nếu gửi thất bại để thử lại).

---

## 3. Chức năng Thu ngân Nội trú (`InpatientCashierPage.cs` + `InpatientService.cs`)

### 3.1. Giao diện & Bảng dữ liệu
- **Bảng lịch sử phiếu thu tạm ứng (`_gridDepositHistory` - Audit Trail):** Các cột `ThoiGian`, `SoTien`, `PhuongThuc`, `ThuNgan` đang bị hẹp, làm cắt chữ (ví dụ `1,000,0...`, `25/12/20...`). Cần chỉnh độ rộng cột/AutoSizeColumnsMode và cho phép kéo ngang xem đầy đủ.
- **Bộ lọc trạng thái bên cạnh ô tìm kiếm Tab 1 (T1):** Nên bổ sung dropdown lọc nhanh `Tất cả đang nằm viện` / `Chưa tạm ứng` / `Thiếu định mức` / `Đã tạm ứng đủ` để thu ngân lọc nhanh danh sách bệnh nhân nội trú.

### 3.2. Nghiệp vụ & Tính năng bổ sung
- **Tiền khách đưa / Tiền thừa, VietQR động, In phiếu thu tạm ứng & In bảng kê quyết toán ra viện:** Bổ sung tương tự ngoại trú cho cả Tab 1 (Thu tạm ứng) và Tab 2 (Quyết toán ra viện).
- **Thay khung hóa đơn T2 (`InpatientCashierPage`) bằng mẫu hóa đơn bệnh viện thật:**
  - Hiện tại khung phải Tab 2 đang dùng `Label` chữ Consolas (`_lblT2Breakdown`) bị cắt mất dòng 6 (`Đã đóng tạm ứng nội trú`), nút `Xác nhận quyết toán & Hoàn tất` bị mất dấu `&`.
  - Đã dựng sẵn `BuildInpatientInvoiceSheetControl` & `DrawInpatientHospitalInvoiceDocument` trong `CashierQrAndPrintHelper.cs`; cần gắn thay vào khung phải Tab 2 của `InpatientCashierPage.cs` và bật `UseMnemonic = false` cho `CreateClassicButton`.
- **Liên kết tiền thuốc từ hồ sơ điều trị nội trú:** Hiện `InpatientRecord.TreatmentPlan` lưu ghi chú tự do nên chưa tự động sinh thành dòng chi phí (`InvoiceItem`) khi quyết toán ra viện trừ khi bác sĩ chỉ định dịch vụ/thuốc riêng. Cần rà soát luồng tính phí thuốc/vật tư nội trú khi quyết toán.

---

## 4. Cleanup Code cũ & Seed Database

- **`src/HIS.WinForms/MainForm.cs` (dòng 234–237):** Nút `btnNavPharmacy` ở shell cũ vẫn đang gọi `ShowPlaceholder("cashier", ...)` (tuy role `CASHIER` và `NURSE` hiện dùng Classic shell riêng nhưng cần dọn sạch để tránh nhầm lẫn).
- **`src/HIS.DAL/Seed/inpatient_test_seed.sql`:**
  - Từng tạo khoa trùng (`Nội tổng hợp` vs `Khoa Nội tổng quát`). Cần rà soát để seed idempotent sạch sẽ.
  - Bổ sung tạo role `CASHIER` và gán tài khoản `ketoan` vào `CASHIER` trong seed chuẩn để chạy mới không bị vào nhầm trang Điều dưỡng.

---

## 5. Kiểm thử tự động Lớp 2 (FlaUI-MCP)

- Đã cài đặt xong `FlaUI-MCP` (`flaui` MCP server đã kết nối).
- **Chờ hoàn tất fix các mục 1–4 ở trên**, sau đó chạy kịch bản test tự động E2E trên giao diện WinForms (từ mở ca → tìm kiếm → tạm ứng → thanh toán tiền mặt/BHYT/QR → quyết toán nội trú → đóng ca) và cập nhật kết quả lên Jira/PR.

---

## 6. Lỗi & Ràng buộc phát hiện khi UAT luồng Khám → Nhập viện (25/12/2026)

- **Chưa hoàn tất khám ngoại trú đã cho chỉ định nhập viện (`DoctorConsultationPage` + `InpatientService.CreateOutpatientAdmissionOrderAsync`):**
  - Hiện tại bác sĩ bấm `Chỉ định nhập viện` được ngay cả khi chưa lưu bệnh án ngoại trú (`MedicalRecord == null` hoặc `StatusId != Completed`), và `TransferOutpatientToInpatientAsync` vẫn có fallback chuỗi `"Theo dõi điều trị nội trú"`.
  - **Cần sửa:** Bắt buộc bác sĩ phải nhập đầy đủ bệnh án và lưu hoàn tất khám ngoại trú trước khi chỉ định nhập viện; **không tự động sinh chẩn đoán sơ bộ** (nếu chưa có thì yêu cầu nhập).
- **Cho phép chỉ định nhập viện nhiều khoa liên tục trên cùng một lượt khám (`InpatientService.CreateOutpatientAdmissionOrderAsync`):**
  - Hiện tại hàm chỉ kiểm tra bệnh nhân chưa có `InpatientAdmission` trạng thái `Admitted`, nhưng chưa chặn khi `appointment.Reason` đã có `[ADMIT_ORDER]` đang chờ điều dưỡng tiếp nhận (`B1`). Do đó bác sĩ bấm chỉ định vào Khoa A xong vẫn bấm tiếp vào Khoa B được (ghi đè tag).
  - **Cần sửa:** Nếu lượt khám đang có phiếu chỉ định nhập viện chờ xử lý (`[ADMIT_ORDER]`), chặn không cho tạo thêm chỉ định trùng sang khoa khác (hoặc yêu cầu hủy chỉ định cũ ở Điều dưỡng/Bác sĩ trước).
- **Walk-in giờ nghỉ trưa (`ReceptionService.cs`, dòng 115–116 & 254–255):**
  - Khi bệnh nhân đến vào khung giờ chuyển ca/nghỉ trưa (`11:30–13:30`), `Đăng ký Walk-in` báo `0 ca đang tiếp nhận` dù ca chiều cùng ngày đã được duyệt. Cân nhắc nới điều kiện hiển thị/nhận đăng ký cho ca cùng ngày có `EndTime >= Now` nếu PO đồng ý.
- **Quyền đo Sinh hiệu nội trú & Bảng sinh hiệu (`InpatientTreatmentPage.cs`):**
  - Bình thường Điều dưỡng thực hiện, nhưng **Bác sĩ vẫn có quyền đo & lưu sinh hiệu** ở Tab `3. Theo dõi Sinh hiệu` (bật `_canRecordVitals = true` cho role Bác sĩ thay vì chỉ xem).
  - Nới rộng các cột bảng lịch sử sinh hiệu (`Huyết áp`, `SpO2`, `Cân nặng`) để không bị cắt chữ (`Huyết...`, `S...`, `Cân...`).
  - Nên hiển thị thêm 1 dòng tóm tắt *"Sinh hiệu gần nhất"* ngay ở đầu Tab `1. Ghi Tờ điều trị` để bác sĩ xem nhanh khi kê y lệnh.
- **Chỉ định Cận lâm sàng (Nội soi, X-quang, Siêu âm, Xét nghiệm) & Chi phí thuốc nội trú (`InpatientTreatmentPage` + `InpatientService` + `ParaclinicalPage`):**
  - Hiện tại màn hình điều trị nội trú chưa có phần chỉ định dịch vụ CLS (`LabOrder`) và phần thuốc mới chỉ ghi text vào `TreatmentPlan` (chưa tính tiền).
  - **Cần bổ sung:** Cho phép bác sĩ chỉ định dịch vụ CLS (nội soi, X-quang, xét nghiệm...) và kê thuốc có số lượng trong quá trình nằm viện → đẩy sang `ParaclinicalPage` để KTV thực hiện & trả kết quả về hồ sơ nội trú, đồng thời tự động ghi nhận `InvoiceItem` vào hóa đơn nội trú `DEP-NT-...` để **Tab T2 Quyết toán Ra viện** cộng đủ tiền giường + dịch vụ CLS + thuốc.
- **Thủ tục & In Giấy chuyển tuyến khi chọn `Hình thức ra viện: Chuyển viện` (`InpatientTreatmentPage` Tab 4):**
  - Hiện tại chọn `Chuyển viện` mới chỉ gắn nhãn `[Hình thức: Chuyển viện]` vào `DischargeSummary`.
  - **Cần bổ sung:** Khi chọn `Chuyển viện`, hiển thị thêm các trường: **Cơ sở y tế chuyển đến**, **Lý do chuyển viện**, **Phương tiện vận chuyển / Người hộ tống**, kèm nút **In Giấy chuyển tuyến** (và vẫn qua Thu ngân T2 quyết toán viện phí đến lúc chuyển viện).

---

## 7. Lỗi hiển thị Hóa đơn, Popup Thanh toán & QR Nội trú (từ ảnh UAT 25/12/2026)

1. **Popup `Thanh toán viện phí` (`NurseCashierPage.ShowPaymentDialogAsync`):**
   - Banner xanh trên cùng bị cắt mất dòng 3 (`SỐ TIỀN CẦN THU: ...`).
   - Khung QR bị cắt chữ (`VietQR (Chế độ ngoại tuy...`), mép dưới QR bị lẹm, nút **`Xác nhận thanh toán`** bị cắt chữ thành `Xác nhận thanh`.
   - **Cần sửa:** Tăng kích thước form (hoặc `AutoSize` / co giãn theo chiều cao khi bật QR), dùng `AutoSize = true` cho nút và `infoBanner` đủ chiều cao để không cắt bất kỳ dòng nào.

2. **Mẫu Hóa đơn / Bảng kê (`CashierQrAndPrintHelper.DrawHospitalInvoiceDocument` & `DrawInpatientHospitalInvoiceDocument`):**
   - Chữ `"BỆNH VIỆN ĐA KHOA TRUNG TÂM"` bị đè lên phần mã vạch; `"Họ tên người bện..."` đè lên tên bệnh nhân; `"Số thẻ BHYT:"` đè lên khung `Không áp dụng`.
   - Cột `STT` bị rớt 2 dòng (`ST/T`), cột `Loại dịch vụ` bị cắt (`Thuốc kê...`), `Quỹ BHYT trả` và `BN phải trả` bị sát/rớt dòng.
   - **Cần sửa:** Tăng chiều rộng tờ phiếu (`860px`), đo vị trí bằng `Graphics.MeasureString` trước khi vẽ giá trị/khung để tuyệt đối không đè chữ; nới rộng các cột bảng (`STT`, `Loại dịch vụ`, `Quỹ BHYT trả`, `BN phải trả`) và căn chỉnh lại bố cục chuẩn bệnh viện (cả Ngoại trú và Nội trú).

3. **Thu ngân Nội trú — Hiển thị QR & Giao diện T1/T2 (`InpatientCashierPage.cs`):**
   - Chọn `Chuyển khoản / VietQR` ở Tab **T1 (Thu tạm ứng)** và Tab **T2 (Quyết toán ra viện)** hiện **chưa show mã QR** giống bên Ngoại trú.
   - Bảng `Lịch sử phiếu thu tạm ứng (Audit Trail)` và danh sách trái vẫn bị cắt chữ (`23/12/2026...`, `2,000,000...`, `[NT:...] Tạ...`).
   - **Cần sửa:**
     - Đồng bộ luồng **Show mã VietQR** (tự điền đúng số tiền & nội dung chuyển khoản) khi chọn `Chuyển khoản / VietQR` ở cả **T1 (Thu tạm ứng)** và **T2 (Quyết toán ra viện)**.
     - Nới rộng cột bảng Audit Trail & bảng trái, đồng thời đưa mẫu hóa đơn chuẩn bệnh viện vào T2 (kèm in phiếu thu tạm ứng & bảng kê quyết toán).
