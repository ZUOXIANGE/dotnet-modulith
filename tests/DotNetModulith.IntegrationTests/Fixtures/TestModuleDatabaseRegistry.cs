using DotNetModulith.Modules.Books.Infrastructure;
using DotNetModulith.Modules.Borrowing.Infrastructure;
using DotNetModulith.Modules.Fines.Infrastructure;
using DotNetModulith.Modules.Members.Infrastructure;
using DotNetModulith.Modules.Notifications.Infrastructure;
using DotNetModulith.Modules.Reservation.Infrastructure;
using DotNetModulith.Modules.Storage.Infrastructure;
using DotNetModulith.Modules.Users.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DotNetModulith.IntegrationTests.Fixtures;

internal static class TestModuleDatabaseRegistry
{
    /// <summary>
    /// 全部业务模块的 DbContext 注册信息。
    /// 集成测试需要为每个模块建表并可被 Respawn 清理，因此必须与生产模块清单保持一致。
    /// </summary>
    public static IReadOnlyList<ModuleDatabaseRegistration> BusinessModules { get; } =
    [
        ModuleDatabaseRegistration.Create<BooksDbContext>("books"),
        ModuleDatabaseRegistration.Create<MembersDbContext>("members"),
        ModuleDatabaseRegistration.Create<BorrowingDbContext>("borrowing"),
        ModuleDatabaseRegistration.Create<ReservationDbContext>("reservation"),
        ModuleDatabaseRegistration.Create<FinesDbContext>("fines"),
        ModuleDatabaseRegistration.Create<NotificationsDbContext>("notifications"),
        ModuleDatabaseRegistration.Create<StorageDbContext>("storage"),
        ModuleDatabaseRegistration.Create<UsersDbContext>("users")
    ];
}

internal sealed record ModuleDatabaseRegistration(
    string Schema,
    Func<string, DbContext> CreateDbContext,
    Action<IServiceCollection, string> ReplaceDbContext)
{
    public static ModuleDatabaseRegistration Create<TDbContext>(string schema)
        where TDbContext : DbContext
        => new(
            schema,
            connectionString => (DbContext)Activator.CreateInstance(
                typeof(TDbContext),
                new DbContextOptionsBuilder<TDbContext>()
                    .UseNpgsql(connectionString)
                    .Options)!,
            (services, connectionString) =>
            {
                var descriptor = services.FirstOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<TDbContext>));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<TDbContext>(options => options.UseNpgsql(connectionString));
            });
}
