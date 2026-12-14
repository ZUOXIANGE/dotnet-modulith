using System.Reflection;
using DotNetModulith.Abstractions.Events;
using DotNetModulith.ModulithCore;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.ArchitectureTests;

/// <summary>
/// 命名与结构约定规则：把 docs/development-standards.md 与 docs/module-communication.md
/// 里靠口头传承的约定固化为可执行断言
/// </summary>
public class ConventionTests
{
    private const string RequestNamespace = ".Api.Contracts.Requests";
    private const string ResponseNamespace = ".Api.Contracts.Responses";
    private const string ControllerNamespace = ".Api.Controllers";
    private const string SubscriberNamespace = ".Subscribers";

    [Fact]
    public void Entities_ShouldResideInDomainNamespace()
    {
        var offenders = ArchTest.GetAllModuleTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("Entity", StringComparison.Ordinal))
            .Where(t => !ArchTest.InNamespace(t, $"{ModuleOf(t)}.Domain"))
            .Select(t => $"{t.FullName} → {t.Namespace}")
            .ToArray();

        offenders.Should().BeEmpty("数据库实体统一 *Entity 后缀，且必须落在模块的 Domain 目录下");
    }

    [Fact]
    public void DbContexts_ShouldResideInInfrastructureNamespace()
    {
        var offenders = ArchTest.GetAllModuleTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("DbContext", StringComparison.Ordinal))
            .Where(t => !ArchTest.InNamespace(t, $"{ModuleOf(t)}.Infrastructure"))
            .Select(t => $"{t.FullName} → {t.Namespace}")
            .ToArray();

        offenders.Should().BeEmpty("每个模块一个 DbContext，必须位于 Infrastructure 目录");
    }

    [Fact]
    public void Controllers_ShouldFollowApiConventions()
    {
        var controllers = ArchTest.GetAllModuleTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("Controller", StringComparison.Ordinal))
            .ToArray();

        controllers.Should().NotBeEmpty("模块化单体的 Api 层由控制器暴露 HTTP 契约");

        controllers.Should().OnlyContain(
            t => ArchTest.InNamespace(t, $"{ModuleOf(t)}.Api.Controllers"),
            "控制器必须位于模块的 Api/Controllers 目录");

        var withoutApiController = controllers
            .Where(t => !HasAttribute(t, "Microsoft.AspNetCore.Mvc.ApiControllerAttribute"))
            .Select(t => t.FullName)
            .ToArray();
        withoutApiController.Should().BeEmpty("控制器必须标注 [ApiController]");

        var routes = controllers.ToDictionary(t => t.FullName ?? t.Name, RouteTemplateOf);
        var invalidRoutes = routes
            .Where(kv => kv.Value is null || !kv.Value.StartsWith("api/", StringComparison.Ordinal))
            .Select(kv => $"{kv.Key} → {kv.Value ?? "(未声明 Route)"}")
            .ToArray();
        invalidRoutes.Should().BeEmpty("所有控制器路由必须以 api/ 开头，保证网关与前端代理前缀一致");
    }

    [Fact]
    public void Controllers_ShouldNotExposeEntitiesOrDbContext()
    {
        var controllers = ArchTest.GetAllModuleTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("Controller", StringComparison.Ordinal))
            .ToArray();

        var entityLeaks = controllers
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName)
                .SelectMany(m => m.GetParameters().Select(p => p.ParameterType)
                    .Prepend(m.ReturnType)
                    .Where(type => TypeChainContains(type, nameEndsWith: "Entity"))
                    .Select(type => $"{t.Name}.{m.Name} → {type.Name}")))
            .ToArray();
        entityLeaks.Should().BeEmpty("控制器不得直接暴露领域实体，必须转换为 *Response / *Request");

        var dbContextLeaks = controllers
            .Where(t => t.GetConstructors()
                .SelectMany(c => c.GetParameters())
                .Any(p => TypeChainContains(p.ParameterType, nameEndsWith: "DbContext")))
            .Select(t => t.FullName)
            .ToArray();
        dbContextLeaks.Should().BeEmpty("控制器不得注入 DbContext，必须通过应用服务访问数据");
    }

    [Fact]
    public void TransportContracts_ShouldResideInContractsNamespace()
    {
        var moduleTypes = ArchTest.GetAllModuleTypes().Where(t => t.IsClass).ToArray();

        var misplacedRequests = moduleTypes
            .Where(t => t.Name.EndsWith("Request", StringComparison.Ordinal))
            .Where(t => !ArchTest.InNamespace(t, $"{ModuleOf(t)}{RequestNamespace}"))
            .Select(t => $"{t.FullName} → {t.Namespace}")
            .ToArray();
        misplacedRequests.Should().BeEmpty($"*Request 必须位于模块的 {RequestNamespace.TrimStart('.')} 目录");

        var misplacedResponses = moduleTypes
            .Where(t => t.Name.EndsWith("Response", StringComparison.Ordinal))
            .Where(t => !ArchTest.InNamespace(t, $"{ModuleOf(t)}{ResponseNamespace}"))
            .Select(t => $"{t.FullName} → {t.Namespace}")
            .ToArray();
        misplacedResponses.Should().BeEmpty($"*Response 必须位于模块的 {ResponseNamespace.TrimStart('.')} 目录");
    }

    [Fact]
    public void Mappers_ShouldResideInMappingsNamespace()
    {
        // Mapperly 的 [Mapper] 标记在编译期即被消解，元数据中不可见，因此按 *Mapper 命名约定识别
        // 注意：静态类在元数据中是 abstract+sealed，不能排除 IsAbstract
        var mappers = ArchTest.GetAllModuleTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("Mapper", StringComparison.Ordinal))
            .ToArray();

        mappers.Should().NotBeEmpty("DTO 与用例模型之间的转换统一由 Mapperly 编译期生成");

        var misplaced = mappers
            .Where(t => t.Namespace is null || !t.Namespace.Contains(".Mappings", StringComparison.Ordinal))
            .Select(t => $"{t.FullName} → {t.Namespace}")
            .ToArray();
        misplaced.Should().BeEmpty("*Mapper 类型必须位于 Api/Mappings 或 Application/Mappings 目录");
    }

    [Fact]
    public void IntegrationEvents_ShouldFollowContractConventions()
    {
        var events = ArchTest.SafeGetTypes(ArchTest.AbstractionsAssembly)
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IIntegrationEvent).IsAssignableFrom(t))
            .ToArray();

        events.Should().NotBeEmpty("集成事件是模块间唯一的异步契约载体");

        var misplaced = events
            .Where(t => t.Namespace != "DotNetModulith.Abstractions.Events")
            .Select(t => $"{t.FullName} → {t.Namespace}")
            .ToArray();
        misplaced.Should().BeEmpty("集成事件必须集中在 DotNetModulith.Abstractions.Events，便于跨模块检索与版本管理");

        var badNames = events
            .Where(t => !t.Name.EndsWith("IntegrationEvent", StringComparison.Ordinal))
            .Select(t => t.FullName)
            .ToArray();
        badNames.Should().BeEmpty("集成事件统一 *IntegrationEvent 后缀，EventType 由类型名推导");

        var inheritable = events.Where(t => !t.IsSealed).Select(t => t.FullName).ToArray();
        inheritable.Should().BeEmpty("集成事件是跨模块契约，必须 sealed 防止被继承扩展");
    }

    [Fact]
    public void CapSubscribers_ShouldDeclareExplicitGroup()
    {
        var subscribers = ArchTest.GetAllModuleTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(DotNetCore.CAP.ICapSubscribe).IsAssignableFrom(t))
            .ToArray();

        subscribers.Should().NotBeEmpty("事件驱动链路由 CAP 订阅者承载");

        var misplaced = subscribers
            .Where(t => t.Namespace is null || !t.Namespace.Contains(SubscriberNamespace, StringComparison.Ordinal))
            .Select(t => $"{t.FullName} → {t.Namespace}")
            .ToArray();
        misplaced.Should().BeEmpty("订阅者统一放在 Application/Subscribers 目录");

        var problems = new List<string>();

        foreach (var subscriber in subscribers)
        {
            var handlers = subscriber
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(m => (Method: m, Attribute: FindCapSubscribe(m)))
                .Where(x => x.Attribute is not null)
                .ToArray();

            if (handlers.Length == 0)
                problems.Add($"{subscriber.Name} 实现了 ICapSubscribe 但没有 [CapSubscribe] 处理方法");
        }

        problems.Should().BeEmpty("订阅者必须至少声明一个 [CapSubscribe] 处理方法");

        var groupProblems = new List<string>();

        foreach (var subscriber in subscribers)
        {
            var expectedGroup = ModuleOf(subscriber).Split('.').Last().ToLowerInvariant();

            foreach (var method in subscriber.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var attribute = FindCapSubscribe(method);
                if (attribute is null)
                    continue;

                var group = attribute.NamedArguments
                    .Where(a => a.MemberName == "Group")
                    .Select(a => a.TypedValue.Value as string)
                    .FirstOrDefault();

                if (string.IsNullOrWhiteSpace(group))
                    groupProblems.Add($"{subscriber.Name}.{method.Name} 未声明 Group");
                else if (!string.Equals(group, expectedGroup, StringComparison.Ordinal))
                    groupProblems.Add($"{subscriber.Name}.{method.Name} Group=\"{group}\"，按模块约定应为 \"{expectedGroup}\"");
            }
        }

        groupProblems.Should().BeEmpty(
            "订阅者必须显式声明 Group：缺省会全部落到 CapOptions.DefaultGroupName，同事件多模块订阅将变成竞争消费导致消息随机丢失");
    }

    [Fact]
    public void Modules_ShouldBeSelfDescribingAndConsistent()
    {
        ArchTest.ModuleAssemblies.Should().HaveCount(ArchTest.ModuleNames.Length);

        var problems = new List<string>();

        foreach (var assembly in ArchTest.ModuleAssemblies)
        {
            var assemblyName = assembly.GetName().Name ?? string.Empty;
            var expectedModule = assemblyName.Replace($"{ArchTest.ModulesRoot}.", string.Empty, StringComparison.Ordinal);

            var moduleTypes = ArchTest.SafeGetTypes(assembly)
                .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IModule).IsAssignableFrom(t))
                .ToArray();

            if (moduleTypes.Length != 1)
            {
                problems.Add($"{assemblyName} 应恰好包含 1 个 IModule 实现，实际 {moduleTypes.Length} 个");
                continue;
            }

            var moduleType = moduleTypes[0];
            var module = (IModule)Activator.CreateInstance(moduleType)!;

            if (!moduleType.IsPublic || !moduleType.IsSealed)
                problems.Add($"{moduleType.Name} 必须是 public sealed");

            if (!string.Equals(module.Name, expectedModule, StringComparison.Ordinal))
                problems.Add($"{moduleType.Name}.Name=\"{module.Name}\"，应与程序集段落 \"{expectedModule}\" 一致");

            if (!string.Equals(module.BaseNamespace, $"{ArchTest.ModulesRoot}.{expectedModule}", StringComparison.Ordinal))
                problems.Add($"{moduleType.Name}.BaseNamespace=\"{module.BaseNamespace}\"，应为 \"{ArchTest.ModulesRoot}.{expectedModule}\"");

            var referencedModules = assembly.GetReferencedAssemblies()
                .Select(a => a.Name)
                .Where(name => name is not null && name.StartsWith($"{ArchTest.ModulesRoot}.", StringComparison.Ordinal))
                .Select(name => name!.Replace($"{ArchTest.ModulesRoot}.", string.Empty, StringComparison.Ordinal))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            var declared = module.Dependencies.OrderBy(name => name, StringComparer.Ordinal).ToArray();

            if (!referencedModules.SequenceEqual(declared, StringComparer.Ordinal))
            {
                problems.Add(
                    $"{module.Name} 的 Dependencies=[{string.Join(", ", declared)}] 与程序集实际引用 " +
                    $"[{string.Join(", ", referencedModules)}] 不一致");
            }
        }

        problems.Should().BeEmpty("模块元数据是依赖图与拓扑排序的唯一来源，必须与程序集引用严格一致");
    }

    /// <summary>
    /// 从类型命名空间推导所属模块命名空间根
    /// </summary>
    /// <param name="type">模块内类型</param>
    /// <returns>模块命名空间根</returns>
    private static string ModuleOf(Type type)
    {
        var ns = type.Namespace ?? string.Empty;
        var segments = ns.Split('.');
        return segments.Length >= 3 ? string.Join('.', segments.Take(3)) : ns;
    }

    private static bool HasAttribute(MemberInfo member, string attributeFullName) =>
        member.GetCustomAttributesData().Any(a => a.AttributeType.FullName == attributeFullName);

    private static string? RouteTemplateOf(Type controller) =>
        controller.GetCustomAttributesData()
            .Where(a => a.AttributeType.FullName == "Microsoft.AspNetCore.Mvc.RouteAttribute")
            .Select(a => a.ConstructorArguments.FirstOrDefault().Value as string)
            .FirstOrDefault();

    private static CustomAttributeData? FindCapSubscribe(MethodInfo method) =>
        method.GetCustomAttributesData()
            .FirstOrDefault(a => a.AttributeType.FullName == "DotNetCore.CAP.CapSubscribeAttribute");

    /// <summary>
    /// 判断类型自身或其泛型实参链上是否存在指定后缀的类型
    /// </summary>
    /// <param name="type">待检查类型</param>
    /// <param name="nameEndsWith">类型名后缀</param>
    /// <returns>命中返回 true</returns>
    private static bool TypeChainContains(Type type, string nameEndsWith)
    {
        if (type.Name.EndsWith(nameEndsWith, StringComparison.Ordinal))
            return true;

        if (!type.IsGenericType)
            return false;

        return type.GetGenericArguments().Any(arg => TypeChainContains(arg, nameEndsWith));
    }
}
