using System.Reflection;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static ArchUnitNET.Fluent.Slices.SliceRuleDefinition;
using Assembly = System.Reflection.Assembly;

namespace GymOneFitness.ArchitectureTests;

public sealed class ModuleTests
{
    private static readonly Assembly[] Modules = typeof(ModuleTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "Modules").Value!
        .Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(Assembly.Load)
        .ToArray();

    private static readonly Architecture Model = new ArchLoader().LoadAssemblies(Modules).Build();

    private static IArchRule DomainRule(string module)
    {
        // Include referenced types so framework and provider assemblies need not be loaded.
        var forbidden = Types(includeReferenced: true).That()
            .DoNotResideInNamespaceOrBelow("System")
            .And().DoNotResideInNamespaceOrBelow($"{module}.Domain");
        return Types().That().ResideInNamespaceOrBelow($"{module}.Domain")
            .Should().NotDependOnAny(forbidden);
    }

    private static IArchRule ModuleNamespaceRule(Assembly module)
    {
        var root = module.GetName().Name!;
        return Types().That().ResideInAssembly(module)
            .Should().ResideInNamespaceMatching($@"^{Regex.Escape(root)}(\.|$)");
    }

    private static void Check(IArchRule rule)
    {
        var results = rule.Evaluate(Model).ToArray();
        Assert.NotEmpty(results);
        Assert.All(results, result => Assert.True(result.Passed, result.Description));
    }

    [Fact]
    public void ModuleTypesResideUnderModuleRootNamespace()
    {
        Assert.NotEmpty(Modules);
        foreach (var module in Modules)
        {
            Check(ModuleNamespaceRule(module));
        }
    }

    [Fact]
    public void ModuleNamespaceRuleDetectsMisplacedType()
    {
        var fixture = new ArchLoader().LoadAssemblies(typeof(ModuleTests).Assembly).Build();
        var results = ModuleNamespaceRule(typeof(ModuleTests).Assembly).Evaluate(fixture);
        Assert.Contains(results, result => !result.Passed && result.Description.Contains("MisplacedDependency"));
    }

    [Fact]
    public void DomainsAreIndependentOfFrameworksAndProviders()
    {
        Assert.NotEmpty(Modules);
        foreach (var module in Modules)
        {
            Check(DomainRule(module.GetName().Name!));
        }
    }

    [Fact]
    public void DomainRuleDetectsAnHttpDependency()
    {
        var fixture = new ArchLoader().LoadAssemblies(typeof(ModuleTests).Assembly).Build();
        var results = DomainRule("GymOneFitness.ArchitectureTests.Fixture").Evaluate(fixture);
        Assert.Contains(results, result => !result.Passed && result.Description.Contains("HttpContext"));
    }

    [Fact]
    public void OnlyContractsAndModuleRegistrationArePublic()
    {
        foreach (var module in Modules)
        {
            var root = module.GetName().Name!;
            var registration = $"{root}.{root.Split('.').Last()}Module";
            Assert.All(module.ExportedTypes, type => Assert.True(
                type.FullName == registration || type.FullName!.StartsWith($"{root}.Contracts.", StringComparison.Ordinal),
                $"Unexpected public implementation: {type.FullName}"));
        }
    }

    [Fact]
    public void ModulesAreAcyclic()
    {
        var rule = Slices().Matching("GymOneFitness.(*)..").Should().BeFreeOfCycles();
        Check(rule);
    }

    [Fact]
    public void ModulesUseOnlyOtherModulesContractsAndNeverHosts()
    {
        var hosts = Types(includeReferenced: true).That()
            .ResideInNamespaceMatching(@"^GymOneFitness\.(Api|IdentityServer|Worker)(\.|$)");
        foreach (var module in Modules)
        {
            var source = Types().That().ResideInAssembly(module);
            Check(source.Should().NotDependOnAny(hosts));

            foreach (var other in Modules.Except([module]))
            {
                var implementation = Types().That().ResideInAssembly(other)
                    .And().DoNotResideInNamespaceOrBelow($"{other.GetName().Name}.Contracts");
                Check(source.Should().NotDependOnAny(implementation));
            }
        }
    }
}
