-- Dữ liệu mẫu để test toàn bộ quy trình Nội trú & Hồ sơ khám nội trú (chạy lặp lại an toàn).
-- Cách chạy: Mở Query Tool trong pgAdmin / DBeaver trên database his_db và Execute (F5),
-- hoặc chạy bằng psql: psql -h localhost -p 5432 -U postgres -d his_db -f src/HIS.DAL/Seed/inpatient_test_seed.sql
--
-- Mật khẩu chung cho tất cả tài khoản test: Password123!
--   - admin      (Quản trị viên)
--   - head_noi   (Trưởng khoa Nội tổng hợp)
--   - bs_nam     (Bác sĩ Nội tổng hợp)
--   - bs_minh    (Bác sĩ Ngoại tổng quát)
--   - dd_lan     (Điều dưỡng Nội tổng hợp)

BEGIN;
SET client_encoding = 'UTF8';

CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- 0. Tương thích schema cũ từ full_schema.sql (chạy an toàn trên cả DB mới lẫn DB cũ)
ALTER TABLE appointments ADD COLUMN IF NOT EXISTS contact_email VARCHAR(100);

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'doctor_schedules' AND column_name = 'day_of_week'
    ) THEN
        ALTER TABLE doctor_schedules ALTER COLUMN day_of_week DROP NOT NULL;
    END IF;

    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'doctor_schedules' AND column_name = 'effective_from'
    ) THEN
        ALTER TABLE doctor_schedules ALTER COLUMN effective_from DROP NOT NULL;
    END IF;
END $$;

-- 1. Khoa điều trị
INSERT INTO departments (name, description)
SELECT v.name, v.description
FROM (VALUES
    ('Nội tổng hợp',   'Khám và điều trị nội trú các bệnh lý nội khoa'),
    ('Ngoại tổng quát', 'Khám, phẫu thuật và điều trị hậu phẫu ngoại khoa'),
    ('Tim mạch',       'Theo dõi và điều trị chuyên sâu bệnh lý tim mạch')
) AS v(name, description)
WHERE NOT EXISTS (SELECT 1 FROM departments d WHERE d.name = v.name);

-- 2. Phòng khám (dùng cho lượt khám ngoại trú mẫu để test chuyển Ngoại trú -> Nội trú)
INSERT INTO clinic_rooms (department_id, room_name, room_number)
SELECT d.id, v.room_name, v.room_number
FROM (VALUES
    ('Nội tổng hợp',   'Phòng khám Nội 101',   'P101'),
    ('Ngoại tổng quát', 'Phòng khám Ngoại 201', 'P201'),
    ('Tim mạch',       'Phòng khám Tim mạch 301', 'P301')
) AS v(dept_name, room_name, room_number)
JOIN departments d ON d.name = v.dept_name
WHERE NOT EXISTS (
    SELECT 1 FROM clinic_rooms r WHERE r.department_id = d.id AND r.room_number = v.room_number
);

-- 3. Tài khoản đăng nhập (mật khẩu: Password123!)
INSERT INTO accounts (username, email, password_hash, role_id, is_active, created_at, updated_at)
SELECT v.username, v.email, crypt('Password123!', gen_salt('bf', 11)), r.id, TRUE, now(), now()
FROM (VALUES
    ('admin',    'admin@his.local',    'ADMIN'),
    ('head_noi', 'head_noi@his.local', 'DEPARTMENT_HEAD'),
    ('bs_nam',   'bs_nam@his.local',   'DOCTOR'),
    ('bs_minh',  'bs_minh@his.local',  'DOCTOR'),
    ('dd_lan',   'dd_lan@his.local',   'NURSE')
) AS v(username, email, role_code)
JOIN roles r ON r.code = v.role_code
WHERE NOT EXISTS (SELECT 1 FROM accounts a WHERE a.username = v.username);

-- 4. Trưởng khoa, Bác sĩ, Điều dưỡng
INSERT INTO department_heads (account_id, department_id, full_name)
SELECT a.id, d.id, 'TS.BS Phạm Thu Hằng'
FROM accounts a
JOIN departments d ON d.name = 'Nội tổng hợp'
WHERE a.username = 'head_noi'
  AND NOT EXISTS (SELECT 1 FROM department_heads dh WHERE dh.account_id = a.id);

INSERT INTO doctors (account_id, department_id, full_name, specialty, license_number, avg_consultation_minutes)
SELECT a.id, d.id, v.full_name, v.specialty, v.license_number, 20
FROM (VALUES
    ('bs_nam',  'Nội tổng hợp',   'BS.CKI Nguyễn Hoàng Nam', 'Nội tổng hợp',   'CCHN-NT-001'),
    ('bs_minh', 'Ngoại tổng quát', 'BS.CKII Lê Quang Minh',  'Ngoại tổng quát', 'CCHN-NG-002')
) AS v(username, dept_name, full_name, specialty, license_number)
JOIN accounts a ON a.username = v.username
JOIN departments d ON d.name = v.dept_name
WHERE NOT EXISTS (SELECT 1 FROM doctors doc WHERE doc.account_id = a.id);

INSERT INTO nurses (account_id, department_id, full_name)
SELECT a.id, d.id, 'ĐD. Trần Thị Lan'
FROM accounts a
JOIN departments d ON d.name = 'Nội tổng hợp'
WHERE a.username = 'dd_lan'
  AND NOT EXISTS (SELECT 1 FROM nurses n WHERE n.account_id = a.id);

-- 5. Bệnh nhân mẫu
INSERT INTO patients (full_name, date_of_birth, gender, national_id, phone_number, address, created_at)
SELECT v.full_name, v.dob, v.gender, v.national_id, v.phone, v.address, now()
FROM (VALUES
    ('Nguyễn Văn An',  DATE '1985-04-12', 'MALE',   '001085000101', '0901000101', 'Hà Nội'),
    ('Trần Thị Bình',  DATE '1992-09-20', 'FEMALE', '001192000102', '0901000102', 'Hà Nội'),
    ('Lê Hoàng Minh',  DATE '1978-11-05', 'MALE',   '001078000103', '0901000103', 'Hải Phòng'),
    ('Phạm Thị Hoa',   DATE '1996-02-18', 'FEMALE', '001196000104', '0901000104', 'Nam Định')
) AS v(full_name, dob, gender, national_id, phone, address)
WHERE NOT EXISTS (SELECT 1 FROM patients p WHERE p.national_id = v.national_id);

-- 6. Giường nội trú (6 giường thuộc 3 khoa)
INSERT INTO inpatient_beds (department_id, room_number, bed_code, daily_rate, status, is_active)
SELECT d.id, v.room_number, v.bed_code, v.daily_rate, v.status, TRUE
FROM (VALUES
    ('Nội tổng hợp',   'P201', 'G01', 300000, 'Occupied'),
    ('Nội tổng hợp',   'P201', 'G02', 300000, 'Available'),
    ('Nội tổng hợp',   'P202', 'G03', 350000, 'Available'),
    ('Ngoại tổng quát', 'P301', 'G01', 400000, 'Available'),
    ('Ngoại tổng quát', 'P301', 'G02', 400000, 'Available'),
    ('Tim mạch',       'P401', 'G01', 450000, 'Available')
) AS v(dept_name, room_number, bed_code, daily_rate, status)
JOIN departments d ON d.name = v.dept_name
WHERE NOT EXISTS (
    SELECT 1 FROM inpatient_beds b WHERE b.department_id = d.id AND b.bed_code = v.bed_code
);

-- 7. 1 lượt khám ngoại trú đã hoàn tất cho "Trần Thị Bình" (để test chức năng Chuyển Ngoại trú -> Nội trú)
INSERT INTO appointments (appointment_code, patient_id, doctor_id, department_id, room_id, status_id, booking_channel, visit_type, reason, created_at, updated_at)
SELECT 'KB-20261217-0001', p.id, doc.id, d.id, r.id, 6, 'ON_SITE', 'WALK_IN', 'Đau bụng kéo dài, cần theo dõi thêm', now() - interval '2 hours', now()
FROM patients p
JOIN departments d ON d.name = 'Nội tổng hợp'
JOIN clinic_rooms r ON r.department_id = d.id AND r.room_number = 'P101'
CROSS JOIN LATERAL (
    SELECT id FROM doctors ORDER BY (department_id = d.id) DESC, id LIMIT 1
) doc
WHERE p.national_id = '001192000102'
  AND NOT EXISTS (SELECT 1 FROM appointments a WHERE a.appointment_code = 'KB-20261217-0001')
LIMIT 1;

INSERT INTO medical_records (appointment_id, doctor_id, symptoms, clinical_examination, primary_diagnosis_code, primary_diagnosis_desc, conclusion, created_at, updated_at)
SELECT a.id, a.doctor_id, 'Đau vùng thượng vị, buồn nôn', 'Ấn đau nhẹ thượng vị, không phản ứng thành bụng', 'K29.7', 'Viêm dạ dày cấp', 'Đề nghị nhập viện theo dõi nội trú', now() - interval '1 hour', now()
FROM appointments a
WHERE a.appointment_code = 'KB-20261217-0001'
  AND NOT EXISTS (SELECT 1 FROM medical_records mr WHERE mr.appointment_id = a.id);

-- 8. 1 đợt nhập viện mẫu đang điều trị cho "Nguyễn Văn An" (kèm 1 phiếu khám nội trú + 1 sinh hiệu)
INSERT INTO inpatient_admissions (admission_code, patient_id, department_id, bed_id, attending_doctor_id, admission_date, admission_reason, initial_diagnosis, status, created_at, updated_at)
SELECT 'NT-20261217-0001', p.id, d.id, b.id, doc.id, now() - interval '1 day', 'Sốt cao liên tục 3 ngày, ho đờm', 'Viêm phổi cộng đồng (J18.9)', 'Admitted', now() - interval '1 day', now()
FROM patients p
JOIN departments d ON d.name = 'Nội tổng hợp'
JOIN inpatient_beds b ON b.department_id = d.id AND b.bed_code = 'G01'
CROSS JOIN LATERAL (
    SELECT id FROM doctors ORDER BY (department_id = d.id) DESC, id LIMIT 1
) doc
WHERE p.national_id = '001085000101'
  AND NOT EXISTS (SELECT 1 FROM inpatient_admissions ia WHERE ia.admission_code = 'NT-20261217-0001')
LIMIT 1;

INSERT INTO inpatient_records (admission_id, doctor_id, exam_date_time, symptoms, clinical_examination, primary_diagnosis_code, primary_diagnosis_desc, progress_notes, treatment_plan, recorded_at, updated_at)
SELECT ia.id, ia.attending_doctor_id, now() - interval '12 hours', 'Sốt 38.5°C, ho khạc đờm vàng', 'Phổi nghe ran ẩm đáy phổi phải, tim đều', 'J18.9', 'Viêm phổi cộng đồng', 'Ngày 1: Bệnh nhân tỉnh, tiếp xúc tốt, còn sốt nhẹ về chiều', 'Truyền kháng sinh tĩnh mạch, hạ sốt, theo dõi SpO2 mỗi 6 giờ', now() - interval '12 hours', now()
FROM inpatient_admissions ia
WHERE ia.admission_code = 'NT-20261217-0001'
  AND NOT EXISTS (SELECT 1 FROM inpatient_records ir WHERE ir.admission_id = ia.id);

INSERT INTO inpatient_vital_signs (admission_id, recorded_by_nurse_id, pulse, systolic_bp, diastolic_bp, temperature, respiratory_rate, spo2, weight, notes, recorded_at)
SELECT ia.id, n.id, 88, 120, 80, 37.8, 20, 97, 65.0, 'Sinh hiệu ổn định, tiếp tục theo dõi nhiệt độ', now() - interval '6 hours'
FROM inpatient_admissions ia
CROSS JOIN LATERAL (
    SELECT id FROM nurses ORDER BY (department_id = ia.department_id) DESC, id LIMIT 1
) n
WHERE ia.admission_code = 'NT-20261217-0001'
  AND NOT EXISTS (SELECT 1 FROM inpatient_vital_signs iv WHERE iv.admission_id = ia.id)
LIMIT 1;

COMMIT;
