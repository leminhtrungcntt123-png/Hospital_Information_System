# Kiểm thử thu ngân trên Windows

Chạy độc lập với HIS.Tests vì bộ này dựng control WinForms thật và dùng PostgreSQL. Cần .NET 10 SDK, phiên Windows có desktop và PostgreSQL thử cục bộ tại 127.0.0.1 cổng 55439. Tài khoản thử cashier_audit cần quyền tạo database. Đặt biến môi trường HIS_CASHIER_AUDIT_PASSWORD_FILE trỏ đến file mật khẩu trên máy, ngoài Git.

Từ thư mục gốc dự án chạy

```powershell
dotnet run --project tests/HIS.CashierVerification
```

Thêm `-- --extra` để chỉ chạy TC-37 đến TC-42. Mỗi lượt tạo một database thử tên ngẫu nhiên, áp dụng migration và đặt lại dữ liệu mẫu giữa các ca. Cuối lượt chương trình xóa đúng database vừa tạo. Nếu tiến trình bị ngắt, database thử có thể còn trên máy. Bộ test không đọc kết nối chính của HIS. Tài khoản đăng nhập, bệnh nhân và thông tin QR đều là dữ liệu giả.

| Ca | Nội dung |
|---|---|
| 01–04 | Ca làm việc, tiền mặt dự kiến, quyền CASHIER và NURSE |
| 05–09 | Viện phí ngoại trú, BHYT nội bộ, chuyển khoản, tìm kiếm |
| 10–14 | Định mức, lịch sử và trạng thái tạm ứng nội trú, điều kiện xuất viện |
| 15–21 | Thu thêm, hoàn dư, cấn đủ, chống trùng, tách lượt, nhật ký |
| 22–28 | VietQR offline, kiểm tra số tiền, chuyển khoản trùng mã, hủy cửa sổ |
| 29–36 | Dịch vụ không thực hiện, giá cũ, hoàn vượt số dư, mã hoàn, giá giường, đóng ca, thông tin thu ngân |
| 37–42 | Hoàn một phần, gửi lại, chứng từ T2, hai phiên đồng thời |

Kết quả PASS xác nhận các điều kiện trong Program.cs. Cần kiểm tra thủ công bố cục máy in, email SMTP và trải nghiệm thao tác. Không chuyển tiền thật để thử QR.
