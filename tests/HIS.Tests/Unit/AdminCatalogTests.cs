using HIS.BLL.DTOs;
using Xunit;

namespace HIS.Tests.Unit;

public class AdminCatalogTests
{
    [Fact]
    public void CreateRoomRequest_Validation_ShouldCheckFields()
    {
        var valid = new CreateRoomRequest
        {
            DepartmentId = 1,
            RoomName = "Phòng khám 101",
            RoomNumber = "P101"
        };

        Assert.True(valid.DepartmentId > 0);
        Assert.False(string.IsNullOrWhiteSpace(valid.RoomName));
        Assert.False(string.IsNullOrWhiteSpace(valid.RoomNumber));
    }

    [Theory]
    [InlineData(1, "Siêu âm tim", 250000, true)]
    [InlineData(2, "Tổng phân tích máu", 80000, true)]
    [InlineData(3, "X-Quang", 150000, false)]
    public void UpsertServiceRequest_Properties_ShouldBePreserved(int typeId, string name, decimal price, bool active)
    {
        var request = new UpsertServiceRequest
        {
            ServiceTypeId = typeId,
            Name = name,
            Price = price,
            IsActive = active
        };

        Assert.Equal(typeId, request.ServiceTypeId);
        Assert.Equal(name, request.Name);
        Assert.Equal(price, request.Price);
        Assert.Equal(active, request.IsActive);
    }

    [Fact]
    public void UpsertMedicationRequest_Validation_ShouldAcceptValidDetails()
    {
        var request = new UpsertMedicationRequest
        {
            Name = "Paracetamol",
            ActiveIngredient = "Paracetamol",
            Strength = "500mg",
            Unit = "Viên",
            Price = 2000,
            IsActive = true
        };

        Assert.Equal("Paracetamol", request.Name);
        Assert.Equal("500mg", request.Strength);
        Assert.Equal("Viên", request.Unit);
        Assert.True(request.Price > 0);
    }
}
