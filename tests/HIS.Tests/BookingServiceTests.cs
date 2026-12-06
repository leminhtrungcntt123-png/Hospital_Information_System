using HIS.BLL.Options;
using HIS.BLL.Services;
using HIS.DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace HIS.Tests;

public class BookingServiceTests
{
    [Fact]
    public void WinFormsCoreServices_CanBeInstantiated_WithDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: "TestHisDb")
            .Options;

        using var context = new AppDbContext(options, TimeProvider.System);

        var receptionService = new ReceptionService(context, TimeProvider.System, Options.Create(new BookingOptions()));
        var reportService = new AdminReportService(context);
        var slotService = new SlotGenerationService(context, TimeProvider.System);

        Assert.NotNull(receptionService);
        Assert.NotNull(reportService);
        Assert.NotNull(slotService);
    }
}
