using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HIS.BLL.Services;

public sealed class HospitalCatalogService(AppDbContext db) : IHospitalCatalogService
{
    // 1. Quản lý buồng / phòng khám
    public async Task<IReadOnlyList<AdminRoomRow>> GetRoomsAsync(int? departmentId = null, CancellationToken ct = default)
    {
        var query = db.ClinicRooms.AsNoTracking().Include(r => r.Department).AsQueryable();

        if (departmentId.HasValue && departmentId.Value > 0)
        {
            query = query.Where(r => r.DepartmentId == departmentId.Value);
        }

        return await query
            .OrderBy(r => r.Department.Name)
            .ThenBy(r => r.RoomNumber)
            .Select(r => new AdminRoomRow(
                r.Id,
                r.DepartmentId,
                r.Department.Name,
                r.RoomName,
                r.RoomNumber,
                r.Schedules.Count))
            .ToListAsync(ct);
    }

    public async Task<int> CreateRoomAsync(CreateRoomRequest request, CancellationToken ct = default)
    {
        var deptExists = await db.Departments.AnyAsync(d => d.Id == request.DepartmentId, ct);
        if (!deptExists)
            throw new AdminOperationException("Khoa chuyên môn không tồn tại.");

        var trimmedName = request.RoomName.Trim();
        var trimmedNumber = request.RoomNumber.Trim();

        var duplicate = await db.ClinicRooms.AnyAsync(
            r => r.DepartmentId == request.DepartmentId && (r.RoomNumber == trimmedNumber || r.RoomName == trimmedName), ct);
        if (duplicate)
            throw new AdminOperationException($"Phòng khám với tên '{trimmedName}' hoặc số phòng '{trimmedNumber}' đã tồn tại trong khoa này.");

        var room = new ClinicRoom
        {
            DepartmentId = request.DepartmentId,
            RoomName = trimmedName,
            RoomNumber = trimmedNumber
        };

        db.ClinicRooms.Add(room);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new AdminOperationException($"Phòng khám với tên '{trimmedName}' hoặc số phòng '{trimmedNumber}' đã tồn tại trong khoa này.");
        }
        return room.Id;
    }

    public async Task<int> UpdateRoomAsync(int roomId, CreateRoomRequest request, CancellationToken ct = default)
    {
        var room = await db.ClinicRooms.FirstOrDefaultAsync(r => r.Id == roomId, ct);
        if (room == null)
            throw new AdminOperationException("Phòng khám không tồn tại.");

        var deptExists = await db.Departments.AnyAsync(d => d.Id == request.DepartmentId, ct);
        if (!deptExists)
            throw new AdminOperationException("Khoa chuyên môn không tồn tại.");

        if (room.DepartmentId != request.DepartmentId
            && await db.DoctorSchedules.AnyAsync(s => s.RoomId == roomId, ct))
            throw new AdminOperationException("Không thể chuyển phòng khám sang khoa khác khi phòng đang có lịch phân công.");

        var trimmedName = request.RoomName.Trim();
        var trimmedNumber = request.RoomNumber.Trim();

        var duplicate = await db.ClinicRooms.AnyAsync(
            r => r.Id != roomId && r.DepartmentId == request.DepartmentId
                && (r.RoomNumber == trimmedNumber || r.RoomName == trimmedName), ct);
        if (duplicate)
            throw new AdminOperationException($"Phòng khám với tên '{trimmedName}' hoặc số phòng '{trimmedNumber}' đã tồn tại trong khoa này.");

        room.DepartmentId = request.DepartmentId;
        room.RoomName = trimmedName;
        room.RoomNumber = trimmedNumber;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new AdminOperationException($"Phòng khám với tên '{trimmedName}' hoặc số phòng '{trimmedNumber}' đã tồn tại trong khoa này.");
        }
        return room.Id;
    }

    public async Task<bool> DeleteRoomAsync(int roomId, CancellationToken ct = default)
    {
        var room = await db.ClinicRooms.FirstOrDefaultAsync(r => r.Id == roomId, ct);
        if (room == null)
            return false;

        if (await db.Appointments.AnyAsync(a => a.RoomId == roomId, ct))
            throw new AdminOperationException("Không thể xóa phòng khám đã có lịch hẹn hoặc hồ sơ bệnh nhân tiếp nhận.");

        if (await db.DoctorSchedules.AnyAsync(s => s.RoomId == roomId, ct))
            throw new AdminOperationException("Không thể xóa phòng khám đang có lịch trực hoặc phân công ca khám.");

        if (await db.QueueCounters.AnyAsync(q => q.RoomId == roomId, ct))
            throw new AdminOperationException("Không thể xóa phòng khám đã phát số thứ tự hàng đợi.");

        db.ClinicRooms.Remove(room);
        await db.SaveChangesAsync(ct);
        return true;
    }

    // 2. Loại dịch vụ & Dịch vụ kỹ thuật
    public async Task<IReadOnlyList<AdminOption>> GetServiceTypesAsync(CancellationToken ct = default)
    {
        return await db.ServiceTypes.AsNoTracking()
            .OrderBy(st => st.Id)
            .Select(st => new AdminOption(st.Id, st.Name))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AdminServiceRow>> GetServicesAsync(int? serviceTypeId = null, CancellationToken ct = default)
    {
        var query = db.Services.AsNoTracking().Include(s => s.ServiceType).AsQueryable();

        if (serviceTypeId.HasValue && serviceTypeId.Value > 0)
        {
            query = query.Where(s => s.ServiceTypeId == serviceTypeId.Value);
        }

        return await query
            .OrderBy(s => s.ServiceTypeId)
            .ThenBy(s => s.Name)
            .Select(s => new AdminServiceRow(
                s.Id,
                s.ServiceTypeId,
                s.ServiceType.Name,
                s.Name,
                s.Price,
                s.IsActive))
            .ToListAsync(ct);
    }

    public async Task<int> UpsertServiceAsync(UpsertServiceRequest request, CancellationToken ct = default)
    {
        var trimmedName = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            throw new AdminOperationException("Tên dịch vụ không được để trống.");

        if (request.Price < 0)
            throw new AdminOperationException("Đơn giá dịch vụ không được âm.");

        var typeExists = await db.ServiceTypes.AnyAsync(st => st.Id == request.ServiceTypeId, ct);
        if (!typeExists)
            throw new AdminOperationException("Loại dịch vụ kỹ thuật không hợp lệ.");

        if (request.Id.HasValue && request.Id.Value > 0)
        {
            var existing = await db.Services.FirstOrDefaultAsync(s => s.Id == request.Id.Value, ct)
                ?? throw new AdminOperationException("Không tìm thấy dịch vụ kỹ thuật cần cập nhật.");

            var nameConflict = await db.Services.AnyAsync(s => s.Id != request.Id.Value && s.Name == trimmedName, ct);
            if (nameConflict)
                throw new AdminOperationException($"Dịch vụ y tế tên '{trimmedName}' đã tồn tại trong hệ thống.");

            existing.ServiceTypeId = request.ServiceTypeId;
            existing.Name = trimmedName;
            existing.Price = request.Price;
            existing.IsActive = request.IsActive;

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw MapServiceDbException(ex, trimmedName);
            }
            return existing.Id;
        }
        else
        {
            var nameConflict = await db.Services.AnyAsync(s => s.Name == trimmedName, ct);
            if (nameConflict)
                throw new AdminOperationException($"Dịch vụ y tế tên '{trimmedName}' đã tồn tại trong hệ thống.");

            var service = new Service
            {
                ServiceTypeId = request.ServiceTypeId,
                Name = trimmedName,
                Price = request.Price,
                IsActive = request.IsActive
            };

            db.Services.Add(service);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw MapServiceDbException(ex, trimmedName);
            }
            return service.Id;
        }
    }

    private static AdminOperationException MapServiceDbException(DbUpdateException ex, string name)
    {
        if (ex.InnerException is PostgresException pgEx)
        {
            if (pgEx.SqlState == PostgresErrorCodes.CheckViolation)
                return new AdminOperationException("Đơn giá dịch vụ không được âm.");
            if (pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
                return new AdminOperationException($"Dịch vụ y tế tên '{name}' đã tồn tại trong hệ thống.");
        }

        return new AdminOperationException("Không thể lưu dịch vụ kỹ thuật do vi phạm ràng buộc dữ liệu.");
    }

    // 3. Danh mục thuốc
    public async Task<IReadOnlyList<AdminMedicationRow>> GetMedicationsAsync(CancellationToken ct = default)
    {
        return await db.Medications.AsNoTracking()
            .OrderBy(m => m.Name)
            .Select(m => new AdminMedicationRow(
                m.Id,
                m.Name,
                m.ActiveIngredient,
                m.Strength,
                m.Unit,
                m.Price,
                m.IsActive))
            .ToListAsync(ct);
    }

    public async Task<int> UpsertMedicationAsync(UpsertMedicationRequest request, CancellationToken ct = default)
    {
        var trimmedName = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            throw new AdminOperationException("Tên thuốc không được để trống.");

        var trimmedUnit = request.Unit?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedUnit))
            throw new AdminOperationException("Đơn vị tính không được để trống.");

        if (request.Price < 0)
            throw new AdminOperationException("Đơn giá thuốc không được âm.");

        var activeIngredient = string.IsNullOrWhiteSpace(request.ActiveIngredient) ? null : request.ActiveIngredient.Trim();
        var strength = string.IsNullOrWhiteSpace(request.Strength) ? null : request.Strength.Trim();

        if (request.Id.HasValue && request.Id.Value > 0)
        {
            var existing = await db.Medications.FirstOrDefaultAsync(m => m.Id == request.Id.Value, ct)
                ?? throw new AdminOperationException("Không tìm thấy thuốc cần cập nhật.");

            var nameConflict = await db.Medications.AnyAsync(m => m.Id != request.Id.Value && m.Name == trimmedName && m.Strength == strength, ct);
            if (nameConflict)
                throw new AdminOperationException($"Thuốc '{trimmedName}' với hàm lượng '{strength}' đã tồn tại.");

            existing.Name = trimmedName;
            existing.ActiveIngredient = activeIngredient;
            existing.Strength = strength;
            existing.Unit = trimmedUnit;
            existing.Price = request.Price;
            existing.IsActive = request.IsActive;

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw MapMedicationDbException(ex, trimmedName, strength);
            }
            return existing.Id;
        }
        else
        {
            var nameConflict = await db.Medications.AnyAsync(m => m.Name == trimmedName && m.Strength == strength, ct);
            if (nameConflict)
                throw new AdminOperationException($"Thuốc '{trimmedName}' với hàm lượng '{strength}' đã tồn tại.");

            var medication = new Medication
            {
                Name = trimmedName,
                ActiveIngredient = activeIngredient,
                Strength = strength,
                Unit = trimmedUnit,
                Price = request.Price,
                IsActive = request.IsActive
            };

            db.Medications.Add(medication);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw MapMedicationDbException(ex, trimmedName, strength);
            }
            return medication.Id;
        }
    }

    private static AdminOperationException MapMedicationDbException(DbUpdateException ex, string name, string? strength)
    {
        if (ex.InnerException is PostgresException pgEx)
        {
            if (pgEx.SqlState == PostgresErrorCodes.CheckViolation)
                return new AdminOperationException("Đơn giá thuốc không được âm.");
            if (pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
                return new AdminOperationException($"Thuốc '{name}' với hàm lượng '{strength}' đã tồn tại.");
        }

        return new AdminOperationException("Không thể lưu thông tin thuốc do vi phạm ràng buộc dữ liệu.");
    }
}

