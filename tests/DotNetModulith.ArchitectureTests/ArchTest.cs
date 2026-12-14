using System.Reflection;
using System.Runtime.CompilerServices;
using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using FluentAssertions;
using Assembly = System.Reflection.Assembly;
using Type = System.Type;

namespace DotNetModulith.ArchitectureTests;

/// <summary>
/// 架构测试共享上下文：集中收录所有业务模块程序集，供 ArchUnitNET 规则与反射式约定测试复用
/// </summary>
internal static class ArchTest
{
    /// <summary>
    /// 模块命名空间根
    /// </summary>
    public const string ModulesRoot = "DotNetModulith.Modules";

    /// <summary>
    /// 共享内核命名空间根
    /// </summary>
    public const string AbstractionsRoot = "DotNetModulith.Abstractions";

    /// <summary>
    /// 模块化内核命名空间根
    /// </summary>
    public const string CoreRoot = "DotNetModulith.ModulithCore";

    /// <summary>
    /// 不允许被业务模块引用的宿主程序集
    /// </summary>
    public static readonly string[] HostAssemblyNames =
    [
        "DotNetModulith.Api",
        "DotNetModulith.AppHost",
        "DotNetModulith.JobHost",
        "DotNetModulith.MigrationService",
        "DotNetModulith.ServiceDefaults",
    ];

    /// <summary>
    /// 全部业务模块名称，与 <c>src/DotNetModulith.Modules.*</c> 一一对应
    /// </summary>
    public static readonly string[] ModuleNames =
    [
        "Books",
        "Borrowing",
        "Fines",
        "Members",
        "Notifications",
        "Reports",
        "Reservation",
        "Storage",
        "Users",
    ];

    /// <summary>
    /// 全部业务模块程序集
    /// </summary>
    public static readonly Assembly[] ModuleAssemblies =
    [
        typeof(Modules.Books.BooksModule).Assembly,
        typeof(Modules.Borrowing.BorrowingModule).Assembly,
        typeof(Modules.Fines.FinesModule).Assembly,
        typeof(Modules.Members.MembersModule).Assembly,
        typeof(Modules.Notifications.NotificationsModule).Assembly,
        typeof(Modules.Reports.ReportsModule).Assembly,
        typeof(Modules.Reservation.ReservationModule).Assembly,
        typeof(Modules.Storage.StorageModule).Assembly,
        typeof(Modules.Users.UsersModule).Assembly,
    ];

    /// <summary>
    /// 共享内核程序集
    /// </summary>
    public static readonly Assembly AbstractionsAssembly = typeof(Abstractions.Results.ApiResponse).Assembly;

    /// <summary>
    /// 模块化内核程序集
    /// </summary>
    public static readonly Assembly CoreAssembly = typeof(ModulithCore.IModule).Assembly;

    /// <summary>
    /// EF Core 程序集，用于校验领域层持久化无感知
    /// </summary>
    public static readonly Assembly EfCoreAssembly = typeof(Microsoft.EntityFrameworkCore.DbContext).Assembly;

    /// <summary>
    /// CAP 消息框架程序集，用于校验领域层消息无感知
    /// </summary>
    public static readonly Assembly CapAssembly = typeof(DotNetCore.CAP.ICapPublisher).Assembly;

    /// <summary>
    /// 覆盖全部模块、内核与关键框架的 ArchUnitNET 架构对象，构建一次全局复用。
    /// 必须显式加载框架程序集，否则针对第三方命名空间的规则会因目标类型不存在而静默失效
    /// </summary>
    public static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies([.. ModuleAssemblies, AbstractionsAssembly, CoreAssembly, EfCoreAssembly, CapAssembly])
        .Build();

    /// <summary>
    /// 返回模块命名空间根，例如 <c>DotNetModulith.Modules.Books</c>
    /// </summary>
    /// <param name="module">模块名称</param>
    /// <returns>模块命名空间根</returns>
    public static string ModuleRoot(string module) => $"{ModulesRoot}.{module}";

    /// <summary>
    /// 按模块名称取得其程序集
    /// </summary>
    /// <param name="module">模块名称</param>
    /// <returns>模块程序集</returns>
    public static Assembly GetModuleAssembly(string module) =>
        ModuleAssemblies.Single(a => a.GetName().Name == $"{ModulesRoot}.{module}");

    /// <summary>
    /// 取得模块程序集中可用的类型，忽略编译器生成类型与加载失败的类型
    /// </summary>
    /// <param name="module">模块名称</param>
    /// <returns>模块声明的业务类型</returns>
    public static IEnumerable<Type> GetModuleTypes(string module) => SafeGetTypes(GetModuleAssembly(module));

    /// <summary>
    /// 取得全部模块声明的业务类型
    /// </summary>
    /// <returns>全部模块业务类型</returns>
    public static IEnumerable<Type> GetAllModuleTypes() => ModuleAssemblies.SelectMany(SafeGetTypes);

    /// <summary>
    /// 安全加载程序集类型，避免单个可选依赖缺失导致整个规则集失败
    /// </summary>
    /// <param name="assembly">目标程序集</param>
    /// <returns>可读取到的类型集合</returns>
    public static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = [.. ex.Types.Where(t => t is not null).Cast<Type>()];
        }

        return types.Where(t =>
            t is { Namespace: not null } &&
            !t.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false));
    }

    /// <summary>
    /// 判断类型是否位于指定命名空间根之下
    /// </summary>
    /// <param name="type">待判断类型</param>
    /// <param name="root">命名空间根</param>
    /// <returns>位于该命名空间下返回 true</returns>
    public static bool InNamespace(Type type, string root) =>
        type.Namespace is not null &&
        (type.Namespace == root || type.Namespace.StartsWith(root + ".", StringComparison.Ordinal));

    /// <summary>
    /// 断言命名空间选择器确实命中了类型，防止规则因选择器写错而静默空转
    /// </summary>
    /// <param name="provider">类型选择器</param>
    /// <param name="description">选择器描述</param>
    /// <param name="minimum">最少命中数量</param>
    public static void EnsureMatches(IObjectProvider<IType> provider, string description, int minimum = 1)
    {
        var matched = provider.GetObjects(Architecture).Count();
        matched.Should().BeGreaterThanOrEqualTo(
            minimum,
            $"架构规则的选择器必须命中至少 {minimum} 个类型，否则该规则等于没有生效；当前命中 {description} 共 {matched} 个");
    }
}
