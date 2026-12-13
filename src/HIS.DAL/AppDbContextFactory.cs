using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace HIS.DAL;

public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        var config = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddJsonFile(Path.Combine("src", "HIS.DAL", "appsettings.Development.json"), optional: true)
            .AddJsonFile(Path.Combine("src", "HIS.WinForms", "appsettings.json"), optional: true)
            .AddJsonFile(Path.Combine("src", "HIS.WinForms", "appsettings.Development.json"), optional: true)
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true)
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Development.json"), optional: true)
            .Build();

        var rawConnectionString = config.GetConnectionString("HisDb")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__HisDb")
            ?? Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? throw new InvalidOperationException("Connection string 'HisDb' not found in configuration or environment variables.");

        var connectionString = DataAccessServiceCollectionExtensions.NormalizeConnectionString(rawConnectionString);

        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

        return new AppDbContext(optionsBuilder.Options, TimeProvider.System);
    }
}
