# Business Knowledge — Hospital Information System (HIS)

## 1. Role Permission Matrix
| Role | Code | Clinical Scope | Financial Scope | Admin / Supervision |
| :--- | :--- | :--- | :--- | :--- |
| Quản trị viên | `ADMIN` | Read/Overview | Reports | Full system, Staff, Departments, Catalog, Audit Logs |
| Trưởng khoa | `DEPARTMENT_HEAD` | View dept medical records (Outpatient + Inpatient) | — | Scheduling, Shift Bidding, Leave approval |
| Bác sĩ | `DOCTOR` | Outpatient exam, Inpatient records, Lab/Prescription orders, **Discharge Order (`Chỉ định xuất viện`)** | **None** (never display or collect fees on doctor UI) | — |
| Điều dưỡng | `NURSE` | Reception, Vital signs (Outpatient & Inpatient), Bed status | — | — |
| Thu ngân | `CASHIER` (ví dụ `ketoan`) | — | Deposits, Invoices, Bed-fee settlement, VietQR, Refunds | — |
| Bệnh nhân | `PATIENT` | Web Portal only (Booking, View own records) | View own bills | — |

## 2. Core Clinical Workflows
### Outpatient Flow (`Khám ngoại trú`)
`Pending` → `Confirmed` → `CheckedIn` (Reception) → `ReadyForDoctor` (Nurse records `VitalSigns`) → `InProgress` (Doctor creates `MedicalRecord` / `LabOrder` / `Prescription`) → `Completed`.

### Inpatient Flow (`Khám & Điều trị nội trú`)
1. **Admission (`Tiếp nhận nội trú`):** Admit a `Patient` directly OR transfer from an Outpatient `Appointment` (`SourceAppointmentId`) into an `Available` `InpatientBed` → bed transitions to `Occupied`, `AccessLog` recorded.
2. **Daily Examination & Progress (`Lưu hồ sơ khám nội trú`):** Doctor creates/updates `InpatientRecord` entries (symptoms, clinical exam, ICD-10 code, diagnosis, progress notes, treatment plan) with `AccessLog`.
3. **Nursing Care (`Sinh hiệu nội trú`):** Nurse records `InpatientVitalSign` entries over time.
4. **Discharge Order (`Chỉ định xuất viện`):** Doctor enters discharge diagnosis & summary → admission status becomes `Discharged`, bed transitions back to `Available`. Bed-day calculation (`daysStayed × DailyRate`) happens in BLL and is surfaced to **Billing/Cashier**, not on the Doctor's UI.
5. **Inpatient Billing & Cashier (`Thu ngân Nội trú` — T1 & T2):**
   - **T1 — Thu tạm ứng nhập viện (`Deposit`):** After Nurse admits patient (B1/B2), Cashier collects an initial deposit (`PaymentType.Deposit`, Cash or VietQR/BankTransfer) linked to the patient's active admission (`InpatientAdmission`). Emergency cases can admit first and deposit later.
   - **T2 — Quyết toán ra viện (`Discharge Settlement`):** After Doctor issues `Chỉ định xuất viện` (A4), Cashier reviews itemized charges (`Tiền giường theo ngày = daysStayed × DailyRate` + `Dịch vụ CLS` + `Thuốc nội trú`), applies BHYT coverage (`CoveragePctApplied`), deducts `Tổng đã tạm ứng`, and settles the difference:
     - `Còn phải thu > 0`: Thu thêm (`PaymentType.Payment`).
     - `Hoàn lại > 0` (tạm ứng dư): Hoàn tiền thừa (`PaymentType.Refund`).
     - **Requires active Cashier Shift (`ICashierShiftService`).**

### Quy tắc đối soát thu ngân

- **TC-04:** Tài khoản có role `CASHIER` chỉ truy cập mô-đun thu ngân. Sidebar có **Thu ngân Ngoại trú & BHYT** và **Thu ngân Nội trú**. Tiếp đón, Người khám, Điều trị và Quản trị thuộc các vai trò khác.
- Tầng nghiệp vụ xác minh tài khoản đang hoạt động và có role `CASHIER` khi mở/đóng ca, thu viện phí, ghi tạm ứng, quyết toán hoặc hoàn tiền. Ca đã mở từ dữ liệu cũ không cấp quyền thu tiền cho điều dưỡng.
- Phiếu nội trú được ghi dưới hóa đơn riêng của đợt nằm viện và nhận diện bằng tag đầu nội dung `[NT:<AdmissionCode>]`. Bảng kê T1/T2 dùng đúng tag và bệnh nhân. Tạm ứng từ lượt khám nguồn thuộc luồng ngoại trú.
- Một lần bấm thu tạm ứng có một `OperationId`. Khi thử lại cùng thao tác, WinForms gửi cùng mã. Các lần thu bổ sung có chủ đích dùng mã mới. Khóa đợt nội trú trong transaction để tuần tự hóa cả thao tác từ nhiều cửa sổ.
- T2 vừa đủ chốt hóa đơn `Paid` và ghi nhật ký quyết toán mà không tạo `Payment` 0 đồng. Cả hóa đơn đã chốt và dấu quyết toán trên dữ liệu cũ đều dùng để chặn chốt lại.
- Tiền mặt dự kiến được tính cả khi ca còn mở. Khi đóng ca, thu ngân nhập số kiểm đếm thực tế. BLL tính lại tiền dự kiến tại thời điểm đóng và lưu chênh lệch.
- Khi xác minh cài mới, tạo PostgreSQL trống bằng `MigrateAsync`. `EnsureCreatedAsync` chỉ dùng để đối chiếu model, vì có thể che cột thiếu trong chuỗi migration. Migration `RestoreCashierSchemaColumns` khôi phục các cột bị thiếu cho đường chạy thu ngân, gồm `patients.allergies` và dữ liệu nhật ký ca. Các phần lệch còn lại ở lịch làm việc và danh mục phòng cần migration riêng.

## 3. Why Inpatient Uses 4 Dedicated Tables (`HIS-50` / `HIS-52`)
- `medical_records` and `vital_signs` in the base schema have `NOT NULL` + `UNIQUE` constraints on `appointment_id` (strictly 1-to-1 with a single Outpatient visit).
- Inpatient care requires 4 dedicated tables:
  1. `inpatient_beds`: Tracks room/bed codes, `DailyRate`, and `BedStatus` (`Available`, `Occupied`, `Maintenance`).
  2. `inpatient_admissions`: Tracks admission/discharge dates, attending doctor, source outpatient `AppointmentId`, and admission/discharge diagnoses.
  3. `inpatient_records`: Stores **multiple** daily progress notes (`Tờ điều trị`) per admission over time.
  4. `inpatient_vital_signs`: Stores **multiple** nurse-recorded vital-sign checks per admission over time.

## 4. Jira `HIS-50` Breakdown & Acceptance Criteria
- **Story:** `HIS-50` (*Xử lý quy trình lưu hồ sơ khám nội trú cho bệnh nhân*, Epic `HIS-11`).
- **Subtasks:** `HIS-52` (DB/DAL), `HIS-53` (BLL), `HIS-54` (WinForms Doctor), `HIS-55` (WinForms Nurse & Dashboard), `HIS-56` (3-layer Test & GitHub PR).
- **Key AC:** Admit/transfer to `Available` bed (`Occupied` + `AccessLog`) → Create/update multiple `InpatientRecord` entries (`AccessLog`) → Record `InpatientVitalSign` + live Dashboard bed occupancy → Doctor issues `Chỉ định xuất viện` (frees bed, no billing UI) → `DepartmentMedicalRecordsPage` shows both Outpatient & Inpatient records.
