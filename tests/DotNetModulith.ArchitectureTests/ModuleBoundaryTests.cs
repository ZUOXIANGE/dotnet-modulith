using ArchUnitNET.Fluent;
using ArchUnitNET.xUnitV3;
using FluentAssertions;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace DotNetModulith.ArchitectureTests;

/// <summary>
/// 模块边界规则：模块之间只能通过共享内核（Abstractions）与对方公开命名空间（Api/Application）通信，
/// 不得直接触碰其他模块的 Domain 或 Infrastructure
/// </summary>
public class ModuleBoundaryTests
{
    /// <summary>
    /// 参数化数据源，逐模块展开用例便于定位违规模块
    /// </summary>
    public static TheoryData<string> ModuleNameData
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var name in ArchTest.ModuleNames)
                data.Add(name);

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ModuleNameData))]
    public void Module_ShouldNotDependOnOtherModulesDomain(string module) => CheckCrossModuleLayer(module, "Domain");

    [Theory]
    [MemberData(nameof(ModuleNameData))]
    public void Module_ShouldNotDependOnOtherModulesInfrastructure(string module) => CheckCrossModuleLayer(module, "Infrastructure");

    [Theory]
    [MemberData(nameof(ModuleNameData))]
    public void Module_ShouldNotDependOnHostAssemblies(string module)
    {
        var hostReferences = ArchTest.GetModuleAssembly(module)
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(name => name is not null && ArchTest.HostAssemblyNames.Contains(name))
            .ToArray();

        hostReferences.Should().BeEmpty(
            $"{module} 是被宿主装载的库，依赖宿主程序集会把单向依赖变成环");
    }

    [Fact]
    public void NotificationsModule_ShouldNotDependOnAnyOtherModule()
    {
        var source = Types().That().ResideInNamespaceOrBelow(ArchTest.ModuleRoot("Notifications"));
        var target = Types().That().ResideInNamespaceMatching(OtherModulePattern("Notifications"));

        ArchTest.EnsureMatches(source, "Notifications 模块类型");
        ArchTest.EnsureMatches(target, "Notifications 之外的其他模块类型");

        source.Should().NotDependOnAny(target)
            .Because("Notifications 是纯消费方，只依赖共享内核事件契约，不参与任何业务模块协作")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void UsersModule_ShouldOnlyDependOnStorageModule()
    {
        // Users 是认证鉴权模块，除头像所需的 Storage 公开接口外不得耦合任何业务模块
        var source = Types().That().ResideInNamespaceOrBelow(ArchTest.ModuleRoot("Users"));
        var target = Types().That().ResideInNamespaceMatching(
            @"^DotNetModulith\.Modules\.(?!Users(\.|$))(?!Storage(\.|$))[^.]+(\..*)?$");

        ArchTest.EnsureMatches(source, "Users 模块类型");
        ArchTest.EnsureMatches(target, "Users 与 Storage 之外的其他模块类型");

        source.Should().NotDependOnAny(target)
            .Because("Users 负责认证鉴权，除头像所需的 Storage 公开接口外保持自包含，才能避免业务模块反向污染登录链路")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void KnownBoundaryExceptions_ShouldOnlyNameExistingModules()
    {
        var unknown = KnownBoundaryExceptions.All
            .Where(e => !ArchTest.ModuleNames.Contains(e.Source) || !ArchTest.ModuleNames.Contains(e.Target))
            .Select(e => $"{e.Source} → {e.Target}.{e.Layer}")
            .ToArray();

        unknown.Should().BeEmpty("豁免清单中出现未知模块通常意味着模块改名后清单没同步");
    }

    [Fact]
    public void KnownBoundaryExceptions_ShouldStillBeViolated()
    {
        var stale = KnownBoundaryExceptions.All
            .Where(exception => !Violates(exception.Source, exception.Target, exception.Layer))
            .Select(exception => $"{exception.Source} → {exception.Target}.{exception.Layer}")
            .ToArray();

        stale.Should().BeEmpty("豁免项已不再违规说明债务清偿完成，必须从清单中删除，否则清单会变成永久后门");
    }

    /// <summary>
    /// 逐目标模块校验跨模块依赖，跳过已登记豁免，并聚合全部违规后再断言
    /// </summary>
    /// <param name="module">被测模块名称</param>
    /// <param name="layer">被禁止触碰的目标层</param>
    private static void CheckCrossModuleLayer(string module, string layer)
    {
        var source = Types().That().ResideInNamespaceOrBelow(ArchTest.ModuleRoot(module));
        ArchTest.EnsureMatches(source, $"{module} 模块类型");

        var failures = new List<string>();

        foreach (var other in ArchTest.ModuleNames.Where(name => name != module))
        {
            if (KnownBoundaryExceptions.Find(module, other, layer) is not null)
                continue;

            try
            {
                RuleFor(module, other, layer).Check(ArchTest.Architecture);
            }
            catch (Exception ex)
            {
                failures.Add($"→ {other}.{layer}{Environment.NewLine}{ex.Message}");
            }
        }

        failures.Should().BeEmpty(
            $"{module} 模块存在跨模块内部层依赖；确需保留的耦合必须登记到 {nameof(KnownBoundaryExceptions)} 并写明原因");
    }

    private static bool Violates(string module, string other, string layer)
    {
        try
        {
            RuleFor(module, other, layer).Check(ArchTest.Architecture);
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }

    private static IArchRule RuleFor(string module, string other, string layer) => Types().That()
        .ResideInNamespaceOrBelow(ArchTest.ModuleRoot(module))
        .Should().NotDependOnAny(Types().That().ResideInNamespaceOrBelow($"{ArchTest.ModuleRoot(other)}.{layer}"))
        .Because($"{module} 不得依赖 {other}.{layer}，跨模块协作只能经由对方公开的 Api/Application 接口或集成事件")
        .WithoutRequiringPositiveResults();

    /// <summary>
    /// 生成「除指定模块外，其他模块全部命名空间」的正则模式
    /// </summary>
    /// <param name="module">需要排除的模块名称</param>
    /// <returns>正则模式</returns>
    private static string OtherModulePattern(string module) =>
        $@"^DotNetModulith\.Modules\.(?!{module}(\.|$))[^.]+(\..*)?$";
}

/// <summary>
/// 已知模块边界豁免清单。
/// 每条豁免都必须在 <see cref="ModuleBoundaryTests.KnownBoundaryExceptions_ShouldStillBeViolated"/> 中仍然违规，
/// 否则测试会要求删除，从而保证清单只减不增
/// </summary>
internal static class KnownBoundaryExceptions
{
    /// <summary>
    /// 全部已登记豁免
    /// </summary>
    public static readonly BoundaryException[] All =
    [
        new("Reports", "Books", "Infrastructure",
            "报表模块以只读方式聚合借阅/图书/罚款/会员数据，历史实现直接复用各模块 DbContext；" +
            "待各模块暴露报典型只读查询接口后删除"),
        new("Reports", "Books", "Domain",
            "同上：热门图书与逾期报表直接读取 BookEntity 补齐书名/ISBN/作者"),
        new("Reports", "Borrowing", "Infrastructure",
            "同上：ReportService 直接读取 BorrowingDbContext 统计借阅与逾期"),
        new("Reports", "Borrowing", "Domain",
            "同上：统计依赖 BorrowingStatus 状态枚举，重构时应由 Borrowing 模块在查询接口内部完成状态过滤"),
        new("Reports", "Fines", "Infrastructure",
            "同上：ReportService 直接读取 FinesDbContext 汇总未缴罚款"),
        new("Reports", "Fines", "Domain",
            "同上：统计依赖 FineStatus 状态枚举"),
        new("Reports", "Members", "Infrastructure",
            "同上：逾期报表直接读取 MembersDbContext 补齐会员姓名"),
        new("Reports", "Members", "Domain",
            "同上：逾期报表直接读取 MemberEntity 取会员姓名"),
    ];

    /// <summary>
    /// 查找匹配的豁免项
    /// </summary>
    /// <param name="source">源模块</param>
    /// <param name="target">目标模块</param>
    /// <param name="layer">目标层</param>
    /// <returns>命中的豁免项，未登记返回 null</returns>
    public static BoundaryException? Find(string source, string target, string layer) =>
        All.FirstOrDefault(e =>
            string.Equals(e.Source, source, StringComparison.Ordinal) &&
            string.Equals(e.Target, target, StringComparison.Ordinal) &&
            string.Equals(e.Layer, layer, StringComparison.Ordinal));
}

/// <summary>
/// 模块边界豁免项
/// </summary>
/// <param name="Source">发起依赖的模块</param>
/// <param name="Target">被依赖的模块</param>
/// <param name="Layer">被依赖的内部层，Domain 或 Infrastructure</param>
/// <param name="Reason">保留该耦合的原因与清除条件</param>
internal sealed record BoundaryException(string Source, string Target, string Layer, string Reason);
