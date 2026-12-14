using ArchUnitNET.xUnitV3;
using FluentAssertions;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace DotNetModulith.ArchitectureTests;

/// <summary>
/// 分层依赖规则：强制 DDD 依赖方向（Api → Application → Domain ← Infrastructure）
/// 以及共享内核、模块化内核的单向依赖
/// </summary>
public class LayeringTests
{
    private const string AllDomains = @"^DotNetModulith\.Modules\.[^.]+\.Domain(\..*)?$";
    private const string AllApplications = @"^DotNetModulith\.Modules\.[^.]+\.Application(\..*)?$";
    private const string AllInfrastructures = @"^DotNetModulith\.Modules\.[^.]+\.Infrastructure(\..*)?$";
    private const string AllApis = @"^DotNetModulith\.Modules\.[^.]+\.Api(\..*)?$";
    private const string AllApiContracts = @"^DotNetModulith\.Modules\.[^.]+\.Api\.Contracts(\..*)?$";
    private const string PersistenceAndMessaging = @"^(Microsoft\.EntityFrameworkCore|DotNetCore\.CAP|TickerQ|ZiggyCreatures)(\..*)?$";

    [Fact]
    public void Domain_ShouldNotDependOnApplication()
    {
        var source = Types().That().ResideInNamespaceMatching(AllDomains);
        var target = Types().That().ResideInNamespaceMatching(AllApplications);

        ArchTest.EnsureMatches(source, "各模块 Domain 层类型");
        ArchTest.EnsureMatches(target, "各模块 Application 层类型");

        source.Should().NotDependOnAny(target)
            .Because("领域层不得反向依赖应用层，否则用例编排会污染领域模型")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void Domain_ShouldNotDependOnInfrastructure()
    {
        var source = Types().That().ResideInNamespaceMatching(AllDomains);
        var target = Types().That().ResideInNamespaceMatching(AllInfrastructures);

        ArchTest.EnsureMatches(source, "各模块 Domain 层类型");
        ArchTest.EnsureMatches(target, "各模块 Infrastructure 层类型");

        source.Should().NotDependOnAny(target)
            .Because("领域层必须与持久化实现解耦，只能定义仓储契约")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void Domain_ShouldNotDependOnApi()
    {
        var source = Types().That().ResideInNamespaceMatching(AllDomains);
        var target = Types().That().ResideInNamespaceMatching(AllApis);

        ArchTest.EnsureMatches(source, "各模块 Domain 层类型");
        ArchTest.EnsureMatches(target, "各模块 Api 层类型");

        source.Should().NotDependOnAny(target)
            .Because("领域层不得依赖传输契约（Request/Response/Controller）")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void Domain_ShouldNotDependOnModulithCore()
    {
        var source = Types().That().ResideInNamespaceMatching(AllDomains);
        var target = Types().That().ResideInNamespaceOrBelow(ArchTest.CoreRoot);

        ArchTest.EnsureMatches(source, "各模块 Domain 层类型");
        ArchTest.EnsureMatches(target, "ModulithCore 类型");

        source.Should().NotDependOnAny(target)
            .Because("领域层只允许依赖共享内核 Abstractions，模块化内核属于宿主编排关注点")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void Domain_ShouldNotDependOnPersistenceOrMessagingPackages()
    {
        var source = Types().That().ResideInNamespaceMatching(AllDomains);
        var forbidden = Types().That().ResideInNamespaceMatching(PersistenceAndMessaging);

        ArchTest.EnsureMatches(source, "各模块 Domain 层类型");
        ArchTest.EnsureMatches(forbidden, "持久化/消息框架类型（EF Core、CAP、TickerQ、FusionCache）");

        source.Should().NotDependOnAny(forbidden)
            .Because("领域模型必须保持持久化与消息无感知，EF Core 映射应放在 Infrastructure/Configurations")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void Application_ShouldNotDependOnApiContracts()
    {
        var source = Types().That().ResideInNamespaceMatching(AllApplications);
        var target = Types().That().ResideInNamespaceMatching(AllApiContracts);

        ArchTest.EnsureMatches(source, "各模块 Application 层类型");
        ArchTest.EnsureMatches(target, "各模块 Api.Contracts 类型");

        source.Should().NotDependOnAny(target)
            .Because("应用层只处理用例输入输出模型，传输契约的转换属于 Api/Mappings 职责")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void Infrastructure_ShouldNotDependOnApiContracts()
    {
        var source = Types().That().ResideInNamespaceMatching(AllInfrastructures);
        var target = Types().That().ResideInNamespaceMatching(AllApiContracts);

        ArchTest.EnsureMatches(source, "各模块 Infrastructure 层类型");
        ArchTest.EnsureMatches(target, "各模块 Api.Contracts 类型");

        source.Should().NotDependOnAny(target)
            .Because("基础设施层实现领域契约，不得感知 HTTP 传输模型")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void ApiLayer_ShouldNotDependOnInfrastructure()
    {
        var source = Types().That().ResideInNamespaceMatching(AllApis);
        var target = Types().That().ResideInNamespaceMatching(AllInfrastructures);

        ArchTest.EnsureMatches(source, "各模块 Api 层类型");
        ArchTest.EnsureMatches(target, "各模块 Infrastructure 层类型");

        source.Should().NotDependOnAny(target)
            .Because("控制器只能通过应用服务访问数据，直接触达 DbContext 会绕过用例层的事务与校验")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void Abstractions_ShouldNotDependOnModulesOrCore()
    {
        var source = Types().That().ResideInNamespaceOrBelow(ArchTest.AbstractionsRoot);
        var forbidden = Types().That().ResideInNamespaceOrBelow(ArchTest.ModulesRoot)
            .Or().ResideInNamespaceOrBelow(ArchTest.CoreRoot);

        ArchTest.EnsureMatches(source, "共享内核类型");
        ArchTest.EnsureMatches(forbidden, "模块与模块化内核类型");

        source.Should().NotDependOnAny(forbidden)
            .Because("共享内核处于依赖最底层并被所有模块引用，任何反向依赖都会造成编译期循环")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }

    [Fact]
    public void ModulithCore_ShouldNotDependOnModules()
    {
        var source = Types().That().ResideInNamespaceOrBelow(ArchTest.CoreRoot);
        var target = Types().That().ResideInNamespaceOrBelow(ArchTest.ModulesRoot);

        ArchTest.EnsureMatches(source, "模块化内核类型");
        ArchTest.EnsureMatches(target, "各业务模块类型");

        source.Should().NotDependOnAny(target)
            .Because("模块化内核只负责元数据与依赖图编排，不得耦合具体业务模块")
            .WithoutRequiringPositiveResults()
            .Check(ArchTest.Architecture);
    }
}
