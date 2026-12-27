using System.Reflection;
using HospitalAI.Shared.Kernel;
using Mono.Cecil;
using NetArchTest.Rules;

namespace HospitalAI.ArchitectureTests;

public class ArchitectureTests
{
    private static readonly string[] Layers = ["Domain", "Application", "Infrastructure", "Presentation"];

    private static readonly Dictionary<string, string[]> ForbiddenLayers = new Dictionary<string, string[]>
    {
        ["Domain"] = ["Application", "Infrastructure", "Presentation"],
        ["Application"] = ["Infrastructure", "Presentation"],
        ["Infrastructure"] = ["Presentation"],
        ["Presentation"] = ["Infrastructure"],
    };

    private static readonly Lazy<IReadOnlyList<Assembly>> ModuleAssemblies = new(() =>
        [.. Directory.GetFiles(AppContext.BaseDirectory, "HospitalAI.Modules.*.dll")
            .Where(path => !Path.GetFileName(path).EndsWith("Tests.dll", StringComparison.Ordinal))
            .Select(Assembly.LoadFrom)]);

    public static TheoryData<string> ModuleData()
    {
        var data = new TheoryData<string>();
        foreach (var module in ModuleNames())
        {
            data.Add(module);
        }

        return data;
    }

    private static string[] ModuleNames() =>
        [.. ModuleAssemblies.Value.Select(ModuleOf).Distinct().OrderBy(n => n)];

    public static TheoryData<string, string> ModuleLayerPairs()
    {
        var data = new TheoryData<string, string>();
        foreach (var module in ModuleNames())
        {
            foreach (var layer in Layers)
            {
                data.Add(module, layer);
            }
        }

        return data;
    }

    [Fact]
    public void Every_module_has_all_four_layers_and_contracts()
    {
        var names = ModuleAssemblies.Value.Select(a => a.GetName().Name).ToHashSet();

        foreach (var module in ModuleNames())
        {
            foreach (var layer in Layers.Append("Contracts"))
            {
                Assert.Contains($"HospitalAI.Modules.{module}.{layer}", names);
            }
        }
    }

    [Theory]
    [MemberData(nameof(ModuleLayerPairs))]
    public void Layers_reference_only_inward(string module, string layer)
    {
        var assembly = LayerAssembly(module, layer);
        var forbidden = ForbiddenLayers[layer].Select(f => $"HospitalAI.Modules.{module}.{f}").ToArray();

        Assert.Empty(FailingTypes(assembly, forbidden));
    }

    [Theory]
    [MemberData(nameof(ModuleLayerPairs))]
    public void Modules_reference_each_other_only_through_contracts(string module, string layer)
    {
        var assembly = LayerAssembly(module, layer);
        var forbidden = ModuleNames()
            .Where(other => other != module)
            .SelectMany(other => Layers.Select(l => $"HospitalAI.Modules.{other}.{l}"))
            .ToArray();

        Assert.Empty(FailingTypes(assembly, forbidden));
    }

    [Theory]
    [MemberData(nameof(ModuleData))]
    public void Domain_and_kernel_are_free_of_ef_and_aspnet(string module)
    {
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore"];

        Assert.Empty(FailingTypes(LayerAssembly(module, "Domain"), forbidden));
        Assert.Empty(FailingTypes(typeof(Entity).Assembly, forbidden));
    }

    [Theory]
    [MemberData(nameof(ModuleData))]
    public void Application_is_free_of_ef_and_aspnet(string module)
    {
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore"];

        Assert.Empty(FailingTypes(LayerAssembly(module, "Application"), forbidden));
    }

    [Theory]
    [MemberData(nameof(ModuleData))]
    public void Commands_return_an_id_or_nothing(string module)
    {
        var assembly = LayerAssembly(module, "Application");
        var allowed = new[] { typeof(Guid), typeof(int), typeof(long) };

        var violations = assembly.GetTypes()
            .SelectMany(t => t.GetInterfaces().Select(i => (Type: t, Interface: i)))
            .Where(x => x.Interface.IsGenericType && x.Interface.GetGenericTypeDefinition() == typeof(ICommandHandler<,>))
            .Where(x => !allowed.Contains(x.Interface.GetGenericArguments()[1]))
            .Select(x => x.Type.FullName)
            .ToList();

        Assert.Empty(violations);
    }

    [Theory]
    [MemberData(nameof(ModuleData))]
    public void Query_handlers_read_only_through_read_models(string module)
    {
        var assembly = LayerAssembly(module, "Application");

        var result = Types.InAssembly(assembly)
            .That().ImplementInterface(typeof(IQueryHandler<,>))
            .ShouldNot().HaveDependencyOnAny(WriteSideNames(assembly))
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(ModuleData))]
    public void Command_handlers_write_only_through_repositories(string module)
    {
        var assembly = LayerAssembly(module, "Application");

        var result = Types.InAssembly(assembly)
            .That().ImplementInterface(typeof(ICommandHandler<>)).Or().ImplementInterface(typeof(ICommandHandler<,>))
            .ShouldNot().HaveDependencyOnAny(ReadModelNames(assembly))
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(ModuleData))]
    public void Read_models_do_not_track_entities(string module)
    {
        var assembly = LayerAssembly(module, "Infrastructure");

        var trackingReads = assembly.GetTypes()
            .Where(t => t.Name.EndsWith("ReadModel", StringComparison.Ordinal))
            .Where(t => !UsesAsNoTracking(t))
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(trackingReads);
    }

    [Fact]
    public void The_module_set_covers_every_module()
    {
        Assert.Equal(["Clinical", "Copilot", "Identity", "Patients"], ModuleNames());
    }

    [Theory]
    [MemberData(nameof(ModuleData))]
    public void Contracts_depend_on_no_layer_of_their_module(string module)
    {
        var forbidden = Layers.Select(l => $"HospitalAI.Modules.{module}.{l}").ToArray();

        Assert.Empty(FailingTypes(LayerAssembly(module, "Contracts"), forbidden));
    }

    [Fact]
    public void A_domain_type_that_references_ef_fails_the_rule_and_is_named()
    {
        var fixtures = typeof(ArchitectureTests).Assembly;

        var failing = Types.InAssembly(fixtures)
            .That().ResideInNamespace("HospitalAI.ArchitectureTests.Fixtures")
            .ShouldNot().HaveDependencyOn("Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.False(failing.IsSuccessful);
        Assert.Contains("HospitalAI.ArchitectureTests.Fixtures.ViolatingContext", Describe(failing));
    }

    private static string ModuleOf(Assembly assembly) => assembly.GetName().Name!.Split('.')[2];

    private static Assembly LayerAssembly(string module, string layer) =>
        ModuleAssemblies.Value.Single(a => a.GetName().Name == $"HospitalAI.Modules.{module}.{layer}");

    private static string[] FailingTypes(Assembly assembly, string[] forbiddenNamespaces)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbiddenNamespaces).GetResult();
        return result.FailingTypeNames?.ToArray() ?? [];
    }

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        string.Join(", ", result.FailingTypeNames ?? []);

    private static string[] WriteSideNames(Assembly application) =>
        application.GetTypes().Where(t => t.IsInterface && t.Name.EndsWith("Repository", StringComparison.Ordinal))
            .Select(t => t.FullName!).ToArray();

    private static string[] ReadModelNames(Assembly application) =>
        application.GetTypes().Where(t => t.IsInterface && t.Name.EndsWith("ReadModel", StringComparison.Ordinal))
            .Select(t => t.FullName!).ToArray();

    private static bool UsesAsNoTracking(Type type)
    {
        var module = ModuleDefinition.ReadModule(type.Assembly.Location);
        var definition = module.GetType(type.FullName!.Replace('+', '/'));
        return new[] { definition }.Concat(definition.NestedTypes).SelectMany(d => d.Methods)
            .Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference { Name: "AsNoTracking" });
    }
}
