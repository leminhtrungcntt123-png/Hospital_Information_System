# Kiến trúc & Đặc tả Phân hệ Nội trú (`HIS-50`)

> Tài liệu tham chiếu nhanh (Single Source of Truth) cho phân hệ Nội trú. Đọc file này là nắm được toàn bộ **nghiệp vụ, phân vai, database, luồng màn hình Figma và ràng buộc dữ liệu** mà không cần đọc lại toàn bộ source code.

---

## 1. Luồng nghiệp vụ tổng thể (End-to-End 5 Vai trò)

```text
[Admin] Cấu hình Giường nội trú (phòng, mã giường, đơn giá/ngày) & Định mức tạm ứng theo Khoa/BHYT
   │
   ▼
[Lễ tân - R1] Tiếp đón bệnh nhân mới -> tạo hồ sơ hành chính (Patients) nếu chưa có
   │
   ├──► (Luồng 1 - ~85%) [BS Ngoại trú - D1] Khám ngoại trú -> bấm "Chỉ định nhập viện" -> tạo Phiếu chờ (B1)
   │
   └──► (Luồng 2 - ~15%) [Hẹn nhập viện / Chuyển tuyến / Cấp cứu] -> vào thẳng (B2)
   │
   ▼
[Điều dưỡng - B1/B2] Tiếp nhận & Xếp giường trống (Available -> Occupied), chọn BS theo Khoa & lịch trực
   │
   ▼
[Thu ngân - T1] Thu Tạm ứng nhập viện (gợi ý theo định mức Khoa/BHYT hoặc đề nghị bổ sung, lưu CashierId)
   │
   ▼
[BS & ĐD Nội trú - A1..A4, C1]
   • A1: BS ghi Tờ điều trị (nhiều lần/ngày theo dd/MM/yyyy HH:mm, chọn ICD-10 & thuốc từ Medications)
   • A2: BS xem/sửa Lịch sử Tờ điều trị từ lúc nhập viện đến hiện tại
   • A3: ĐD ghi & theo dõi Sinh hiệu nội trú theo thời gian
   • C1: BS & ĐD xem sơ đồ, chuyển giường và ghi lý do
   • A4: BS Chỉ định xuất viện (tóm tắt lâm sàng, hình thức ra viện, giải phóng giường -> Available)
   │
   ▼
[Thu ngân - T2] Quyết toán ra viện (Tiền giường theo ngày + Thuốc NT + CLS - BHYT - Đã tạm ứng -> Thu thêm / Hoàn lại)
```

---

## 2. Database Schema (4 Bảng Nội trú + Liên kết)

| Bảng mới (`HIS.DAL`) | Mục đích & Trường chính | Liên kết bảng sẵn có |
| :--- | :--- | :--- |
| `inpatient_beds` | `department_id`, `room_number`, `bed_code`, `daily_rate`, `status` (`Available`/`Occupied`/`Maintenance`), `is_active` | `departments` |
| `inpatient_admissions` | `admission_code`, `patient_id`, `department_id`, `bed_id`, `attending_doctor_id`, `source_appointment_id`, `admission_date`, `discharge_date`, `admission_reason`, `initial_diagnosis`, `discharge_diagnosis`, `discharge_summary`, `status` (`Admitted`/`Discharged`/`Transferred`) | `patients`, `departments`, `inpatient_beds`, `doctors`, `appointments` |
| `inpatient_records` | `admission_id`, `doctor_id`, `exam_date_time` (`HH:mm`), `symptoms`, `clinical_examination`, `primary_diagnosis_code`, `primary_diagnosis_desc`, `progress_notes`, `treatment_plan` | `inpatient_admissions`, `doctors` |
| `inpatient_vital_signs` | `admission_id`, `recorded_by_nurse_id`, `pulse`, `systolic_bp`, `diastolic_bp`, `temperature`, `respiratory_rate`, `spo2`, `weight`, `notes`, `recorded_at` | `inpatient_admissions`, `nurses` |

- **Lý do không dùng lại `medical_records` & `vital_signs`:** Cả 2 bảng cũ đều ràng buộc `appointment_id NOT NULL + UNIQUE` (1-1 với 1 lượt ngoại trú), không lưu được nhiều phiếu khám/sinh hiệu qua nhiều ngày nằm viện.
- **Thu ngân & Audit:** Dùng `payments` (`CashierId`, `PaidAt`, `PaymentType` = `Deposit`/`Payment`/`Refund`), `invoices`/`invoice_items`, và `access_logs` (mọi hành động xem/tạo/sửa hồ sơ nội trú đều ghi log).

---

## 3. Bản đồ Màn hình & Figma Reference

### Tài liệu Figma chính: `https://www.figma.com/design/cRJ1YcOglul95yFd19o0AI`
| Mã | Màn hình | Vai trò sử dụng | Node ID / Ghi chú thiết kế |
| :--- | :--- | :--- | :--- |
| **R1** | Tiếp đón & Tạo hồ sơ BN mới (`NurseReceptionPage` + `WalkInReceptionDialog`) | Lễ tân / Điều dưỡng | `23:2` — Tạo hồ sơ `Patients` trước khi qua B2 |
| **D1** | Khám ngoại trú → `Chỉ định nhập viện` (`DoctorConsultationPage`) | Bác sĩ ngoại trú | `22:2` — Tạo phiếu chờ nhập viện đẩy sang B1 |
| **B1** | Tiếp nhận BN chờ chuyển từ Ngoại trú | Điều dưỡng | `20:2` — Chỉ hiện ca có phiếu chỉ định từ D1, lọc BS theo khoa & lịch trực |
| **B2** | Tiếp nhận nhập viện trực tiếp (*Hẹn / Chuyển tuyến / Cấp cứu*) | Điều dưỡng | `20:135` — Tra cứu `Patients`, chọn nguồn vào & số giấy chuyển tuyến |
| **A1** | Ghi Tờ điều trị (phiếu khám theo ngày giờ) | Bác sĩ | `14:2` — Bộ lọc nằm trong cột trái (cuộn ngang), BS khóa theo tài khoản, `HH:mm`, chọn ICD-10 & thuốc `Medications` |
| **A2** | Lịch sử Tờ điều trị | Bác sĩ | `14:214` — Xem/sửa toàn bộ phiếu từ lúc nhập viện đến hiện tại |
| **A3** | Theo dõi Sinh hiệu nội trú | Điều dưỡng / Bác sĩ xem | `14:411` — Chỉ cho BN đang chọn, ĐD khóa theo tài khoản |
| **A4** | Chỉ định xuất viện | Bác sĩ | `14:641` — Tóm tắt lâm sàng + Hình thức ra viện + Giải phóng giường (không thu tiền) |
| **C1** | Sơ đồ và chuyển giường | Bác sĩ / Điều dưỡng | `20:274` — Xem công suất và chọn giường trống ở khoa lâm sàng đích |
| **T1** | Thu Tạm ứng nhập viện | Thu ngân (`ketoan`) | `30:2` — Gợi ý định mức tạm ứng theo Khoa/BHYT, VietQR/Tiền mặt, lưu `CashierId` & lịch sử |
| **T2** | Quyết toán ra viện Nội trú | Thu ngân (`ketoan`) | `30:141` — Bảng kê tiền giường/thuốc/CLS − BHYT − Đã tạm ứng → Thu thêm / Hoàn trả |
| **Admin** | Quản lý Giường nội trú & Định mức tạm ứng | Quản trị viên (`ADMIN`) | Tích hợp vào `AdminNavigation` (*Tổ chức & Nhân sự* + *Danh mục & Tài chính*) |

---

## 4. Quy tắc Ràng buộc Cốt lõi (Bắt buộc tuân thủ khi Code)
1. **Navigation:** Giữ đúng `navnoitru.png` (Top Ribbon `Trang chủ | Đổi mật khẩu | User | Đăng xuất` + Left Accordion Sidebar `#FFD699` active).
2. **Khóa người thực hiện:** Bác sĩ khám (A1), Điều dưỡng đo sinh hiệu (A3), Thu ngân thu/hoàn tiền (T1, T2) đều tự động lấy từ tài khoản đang đăng nhập (`UserSession.AccountId`), không cho chọn tên người khác.
3. **Ràng buộc thời gian:** `AdmissionDate <= ExamDateTime <= Now` (với A1) và `DischargeDate >= AdmissionDate` (với A4).
4. **Tách bạch Lâm sàng vs Tài chính:** A4 hiển thị thời gian từng chặng, C1 hiển thị đơn giá trong hộp thoại chuyển giường, mọi thu/hoàn tiền ở T1/T2 bắt buộc phải có **Ca thu ngân đang mở (`ICashierShiftService`)**.


## Ngày giường nội trú

- Bảng `inpatient_bed_history` lưu thời gian, nhãn giường và đơn giá khi nhận giường. C1 tạm tính khi chuyển. A4 xác định số ngày tính phí, ghi từng chặng vào hóa đơn trong giao dịch ra viện. T2 và cổng bệnh nhân đọc số tiền đã lưu.
- Đợt điều trị tối đa 4 giờ tính 0. Trên 4 giờ và dưới 24 giờ tính 1 ngày kể cả qua đêm. Từ 24 giờ tính theo chênh lệch ngày lịch. Tử vong, nặng xin về, nặng chuyển viện và chuyển viện sau cấp cứu tính thêm ngày cuối.
- Hai khoa chia đôi ngày. Từ ba khoa lấy trung bình mức thấp nhất và cao nhất trong các khoa trên 4 giờ. Nếu chỉ một khoa đủ điều kiện thì lấy giá khoa đó.
- Quy ước riêng của đồ án khi không khoa nào trong ít nhất ba khoa vượt 4 giờ là tính thời lượng từng chặng nhân đơn giá ngày chia 24 giờ, làm tròn đến đồng theo chặng. Tổng đợt tối đa 4 giờ vẫn miễn tiền giường.
- Cùng khoa gộp các chặng cùng giá. Nếu nhiều mức giá, hai mức có tổng thời gian dài nhất mỗi mức tính nửa ngày. Khi qua nhiều khoa, mỗi khoa lấy mức của chặng dài nhất.
- Hồ sơ cũ đang điều trị đã ghi tiền giường trước đợt cập nhật cần đối soát để tránh thu trùng. Các hóa đơn cũ đã chốt giữ nguyên số tiền.
