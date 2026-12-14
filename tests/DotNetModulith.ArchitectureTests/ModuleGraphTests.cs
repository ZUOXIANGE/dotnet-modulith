using System.Reflection;
using DotNetModulith.Abstractions.Events;
using DotNetModulith.ModulithCore;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.ArchitectureTests;

/// <summary>
/// 模块图规则：把 IModule 的元数据声明与真实的程序集、集成事件、CAP 订阅者三方对齐，
/// 防止声明与实现漂移导致模块装载顺序或事件路由出错
/// </summary>
public class ModuleGraphTests
{
    private static readonly IReadOnlyList<ModuleDescriptor> RealDescriptors = BuildRealDescriptors();

    private static readonly ModuleRegistry RealRegistry = new(RealDescriptors);

    private static readonly Dictionary<string, Type> IntegrationEventTypes = ArchTest
        .SafeGetTypes(ArchTest.AbstractionsAssembly)
        .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IIntegrationEvent).IsAssignableFrom(t))
        .ToDictionary(t => t.Name, StringComparer.Ordinal);

    [Fact]
    public void RealModuleGraph_ShouldContainAllModules()
    {
        RealRegistry.Modules.Select(m => m.Name)
            .Should().BeEquivalentTo(ArchTest.ModuleNames);
    }

    [Fact]
    public void RealModuleGraph_ShouldHaveNoCircularDependency()
    {
        RealRegistry.HasCircularDependency().Should().BeFalse(
            "模块间同步调用必须单向，双向通信至少要有一侧退化为事件驱动");
    }

    [Fact]
    public void RealModuleGraph_ShouldOrderDependenciesBeforeDependents()
    {
        var order = RealRegistry.GetTopologicalOrder();
        var indexOf = order.Select((module, index) => (module.Name, index))
            .ToDictionary(x => x.Name, x => x.index);

        var violations = new List<string>();

        foreach (var module in RealRegistry.Modules)
        {
            foreach (var dependency in module.Dependencies)
            {
                if (indexOf[dependency] >= indexOf[module.Name])
                {
                    violations.Add($"{dependency}（第 {indexOf[dependency]} 位）应早于 {module.Name}（第 {indexOf[module.Name]} 位）初始化");
                }
            }
        }

        violations.Should().BeEmpty("拓扑序的语义是「依赖先于依赖方」，装载顺序反过来会让依赖注入解析到未注册的服务");
    }

    [Fact]
    public void DeclaredEvents_ShouldResolveToIntegrationEventContracts()
    {
        var declared = RealRegistry.Modules
            .SelectMany(module => module.PublishedEvents.Select(name => (Module: module.Name, Event: name)))
            .Concat(RealRegistry.Modules.SelectMany(module => module.SubscribedEvents.Select(name => (Module: module.Name, Event: name))))
            .ToArray();

        var unresolved = declared
            .Where(x => !IntegrationEventTypes.ContainsKey(x.Event))
            .Select(x => $"{x.Module} 声明了 {x.Event}，但 Abstractions.Events 中不存在该集成事件类型")
            .Distinct()
            .ToArray();
        unresolved.Should().BeEmpty("事件名使用 nameof，声明与契约类型必须一一对应");

        var duplicatePublishers = RealRegistry.Modules
            .SelectMany(module => module.PublishedEvents.Select(name => (Module: module.Name, Event: name)))
            .GroupBy(x => x.Event)
            .Where(group => group.Select(x => x.Module).Distinct().Count() > 1)
            .Select(group => $"{group.Key} 被多个模块声明为发布方：{string.Join(", ", group.Select(x => x.Module).Distinct())}")
            .ToArray();
        duplicatePublishers.Should().BeEmpty("一个集成事件只能有一个发布模块，否则事件语义与重试归属都会混乱");
    }

    [Fact]
    public void DeclaredSubscribedEvents_ShouldMatchCapHandlers()
    {
        var problems = new List<string>();

        foreach (var descriptor in RealDescriptors)
        {
            var declared = descriptor.SubscribedEvents.OrderBy(name => name, StringComparer.Ordinal).ToArray();

            var handled = ArchTest.SafeGetTypes(descriptor.Assembly)
                .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(DotNetCore.CAP.ICapSubscribe).IsAssignableFrom(t))
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Select(m => m.GetCustomAttributesData()
                    .FirstOrDefault(a => a.AttributeType.FullName == "DotNetCore.CAP.CapSubscribeAttribute"))
                .Where(a => a is not null)
                .Select(a => a!.ConstructorArguments.FirstOrDefault().Value as string)
                .Where(name => name is not null)
                .Select(name => name!)
                .Distinct()
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            if (!declared.SequenceEqual(handled, StringComparer.Ordinal))
            {
                problems.Add(
                    $"{descriptor.Name} 的 SubscribedEvents=[{string.Join(", ", declared)}] " +
                    $"与 [CapSubscribe] 实际处理=[{string.Join(", ", handled)}] 不一致");
            }
        }

        problems.Should().BeEmpty("SubscribedEvents 用于描述模块契约，必须与订阅者真实处理的事件集合一致");
    }

    [Fact]
    public void ModuleBoundaries_ShouldNotHaveUndeclaredDependencies()
    {
        var violations = new ModuleBoundaryVerifier(RealRegistry).VerifyBoundaries();

        violations.Select(v => $"{v.SourceModule} → {v.TargetModule}：{v.SourceType} 引用 {v.ReferencedType}")
            .Should().BeEmpty("模块引用了其他模块就必须在 IModule.Dependencies 中显式声明，否则依赖图与初始化顺序不可信");
    }

    [Fact]
    public void ModuleRegistry_ShouldDetectCircularDependencies()
    {
        var registry = new ModuleRegistry(
        [
            new ModuleDescriptor("A", "Ns.A", typeof(object).Assembly, ["B"]),
            new ModuleDescriptor("B", "Ns.B", typeof(object).Assembly, ["C"]),
            new ModuleDescriptor("C", "Ns.C", typeof(object).Assembly, ["A"]),
        ]);

        registry.HasCircularDependency().Should().BeTrue();
    }

    [Fact]
    public void ModuleRegistry_ShouldProduceTopologicalOrder()
    {
        var registry = new ModuleRegistry(
        [
            new ModuleDescriptor("Books", "Ns.Books", typeof(object).Assembly),
            new ModuleDescriptor("Members", "Ns.Members", typeof(object).Assembly),
            new ModuleDescriptor("Borrowing", "Ns.Borrowing", typeof(object).Assembly, ["Books", "Members"]),
            new ModuleDescriptor("Fines", "Ns.Fines", typeof(object).Assembly, ["Borrowing"]),
        ]);

        var order = registry.GetTopologicalOrder().Select(m => m.Name).ToList();

        order.Should().HaveCount(4);
        order.IndexOf("Borrowing").Should().BeGreaterThan(order.IndexOf("Books"))
            .And.BeGreaterThan(order.IndexOf("Members"));
        order.IndexOf("Fines").Should().BeGreaterThan(order.IndexOf("Borrowing"));
    }

    [Fact]
    public void ModuleDependencyGraph_ShouldGenerateMermaidAndPlantUml()
    {
        var registry = new ModuleRegistry(
        [
            new ModuleDescriptor("Books", "Ns.Books", typeof(object).Assembly),
            new ModuleDescriptor("Members", "Ns.Members", typeof(object).Assembly, ["Books"]),
        ]);

        var graph = registry.BuildDependencyGraph();

        graph.ToMermaid().Should().Contain("Members --> Books");
        graph.ToPlantUml().Should().Contain("Members --> Books");
    }

    /// <summary>
    /// 从真实模块程序集构造描述符，替代此前的硬编码假模块
    /// </summary>
    /// <returns>真实模块描述符集合</returns>
    private static IReadOnlyList<ModuleDescriptor> BuildRealDescriptors() =>
    [
        .. ArchTest.ModuleAssemblies.Select(assembly =>
        {
            var moduleType = ArchTest.SafeGetTypes(assembly)
                .Single(t => t is { IsClass: true, IsAbstract: false } && typeof(IModule).IsAssignableFrom(t));

            var module = (IModule)Activator.CreateInstance(moduleType)!;

            return new ModuleDescriptor(
                module.Name,
                module.BaseNamespace,
                assembly,
                module.Dependencies,
                namedInterfaces: null,
                module.PublishedEvents,
                module.SubscribedEvents);
        }),
    ];
}
