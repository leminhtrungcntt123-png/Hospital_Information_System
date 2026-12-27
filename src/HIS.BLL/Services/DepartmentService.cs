using HIS.BLL.DTOs;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Services;

public class DepartmentService : IDepartmentService
{
    private readonly AppDbContext _context;

    public DepartmentService(AppDbContext context)
    {
        _context = context;
    }

    // Lấy danh sách chuyên khoa phòng sắp xếp theo tên
    public async Task<IReadOnlyList<DepartmentListItemDto>> GetDepartmentsAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Departments
            .AsNoTracking()
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentListItemDto(
                d.Id,
                d.Name,
                d.Description ?? ""))
            .ToListAsync(cancellationToken);
    }

    // Lấy danh sách chuyên khoa lâm sàng có bác sĩ và phòng khám đang hoạt động để đặt lịch trực tuyến
    public async Task<IReadOnlyList<DepartmentListItemDto>> GetBookableClinicalDepartmentsAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Departments
            .AsNoTracking()
            .Where(d => d.DepartmentType == DepartmentType.Clinical
                && d.Doctors.Any(doc => doc.Account.IsActive && doc.Account.Role.Code == "DOCTOR")
                && d.Rooms.Any(r => r.IsActive))
            .OrderBy(d => d.Name)
            .ThenBy(d => d.Id)
            .Select(d => new DepartmentListItemDto(
                d.Id,
                d.Name,
                d.Description ?? ""))
            .ToListAsync(cancellationToken);
    }

    // Lấy danh sách phòng khám theo chuyên khoa
    public async Task<IReadOnlyList<ClinicRoomDto>> GetRoomsByDepartmentAsync(int departmentId, CancellationToken cancellationToken = default)
    {
        var query = _context.ClinicRooms
            .AsNoTracking()
            .Where(r => r.IsActive);

        if (departmentId > 0)
        {
            query = query.Where(r => r.DepartmentId == departmentId);
        }

        return await query
            .OrderBy(r => r.RoomNumber)
            .Select(r => new ClinicRoomDto(
                r.Id,
                r.DepartmentId,
                r.RoomName,
                r.RoomNumber))
            .ToListAsync(cancellationToken);
    }

    // Thêm mới chuyên khoa phòng
    public async Task<DepartmentListItemDto> CreateDepartmentAsync(string name, string? description, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Tên khoa/phòng không được để trống.", nameof(name));

        var trimmedName = name.Trim();
        if (trimmedName.Length > 100 || description?.Trim().Length > 255)
            throw new ArgumentException("Tên phòng ban tối đa 100 ký tự, mô tả tối đa 255 ký tự.");
        if (await _context.Departments.AnyAsync(d => d.Name == trimmedName, cancellationToken))
            throw new InvalidOperationException($"Khoa/phòng '{trimmedName}' đã tồn tại.");

        var dept = new Department
        {
            Name = trimmedName,
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim()
        };

        _context.Departments.Add(dept);
        await _context.SaveChangesAsync(cancellationToken);

        return new DepartmentListItemDto(dept.Id, dept.Name, dept.Description ?? "");
    }

    // Cập nhật thông tin chuyên khoa phòng
    public async Task<DepartmentListItemDto> UpdateDepartmentAsync(int id, string name, string? description, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Tên khoa/phòng không được để trống.", nameof(name));

        var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Id == id, cancellationToken)
            ?? throw new InvalidOperationException($"Không tìm thấy khoa/phòng có mã {id}.");

        var trimmedName = name.Trim();
        if (await _context.Departments.AnyAsync(d => d.Id != id && d.Name == trimmedName, cancellationToken))
            throw new InvalidOperationException($"Khoa/phòng '{trimmedName}' đã tồn tại.");

        dept.Name = trimmedName;
        dept.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        await _context.SaveChangesAsync(cancellationToken);

        return new DepartmentListItemDto(dept.Id, dept.Name, dept.Description ?? "");
    }

    // Xóa chuyên khoa phòng
    public async Task<bool> DeleteDepartmentAsync(int id, CancellationToken cancellationToken = default)
    {
        var dept = await _context.Departments
            .Include(d => d.Doctors)
            .Include(d => d.Rooms)
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        if (dept == null) return false;

        if (dept.Doctors.Any() || dept.Rooms.Any())
            throw new InvalidOperationException("Không thể xóa khoa đang có bác sĩ hoặc phòng khám liên kết.");

        _context.Departments.Remove(dept);
        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }
}
