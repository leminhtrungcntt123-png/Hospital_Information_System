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
