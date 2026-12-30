using System.Reflection;
using JobAggregator.Application;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.UnitTests.Architecture;

/// <summary>
/// The dependency rules of docs/adr/0011-clean-architecture.md, checked on the compiled assemblies: Domain depends on
/// nothing, Application only on Domain (no EF Core, no AWS, no provider library), and the API reaches every use case
/// through its interface.
/// </summary>
public class LayerDependencyTests
{
    private static readonly Assembly Domain = Assembly.Load("JobAggregator.Domain");
    private static readonly Assembly Application = typeof(ApplicationServiceCollectionExtensions).Assembly;
    private static readonly Assembly Infrastructure = Assembly.Load("JobAggregator.Infrastructure");
    private static readonly Assembly Presentation = Assembly.Load("JobAggregator.Presentation");

    /// <summary>Libraries that belong to Infrastructure (or the API) only.</summary>
    private static readonly string[] ProviderLibraries =
        ["Microsoft.EntityFrameworkCore", "Npgsql", "AWSSDK", "SixLabors", "HtmlAgilityPack", "Microsoft.AspNetCore"];

    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(name => name.Name ?? "").ToArray();

    private static bool IsFrom(string reference, string library) =>
        reference == library || reference.StartsWith(library + ".", StringComparison.Ordinal);

    [Fact]
    public void Domain_references_no_other_layer_and_no_library()
    {
        var references = References(Domain);
        Assert.DoesNotContain(references, name => name.StartsWith("JobAggregator.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => ProviderLibraries.Any(library => IsFrom(name, library))
            || IsFrom(name, "Microsoft.Extensions"));
    }

    [Fact]
    public void Application_references_only_the_domain_and_no_provider_library()
    {
        var references = References(Application);
        Assert.Equal(new[] { "JobAggregator.Domain" },
            references.Where(name => name.StartsWith("JobAggregator.", StringComparison.Ordinal)).ToArray());
        Assert.DoesNotContain(references, name => ProviderLibraries.Any(library => IsFrom(name, library)));
    }

    [Fact]
    public void Infrastructure_does_not_reference_the_api()
    {
        Assert.DoesNotContain("JobAggregator.Presentation", References(Infrastructure));
    }

    /// <summary>The use cases: Application classes that implement an interface named after them (X : IX).</summary>
    private static IEnumerable<(Type Service, Type Contract)> UseCases() =>
        Application.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && !type.IsNested)
            .Select(type => (Service: type, Contract: type.GetInterface("I" + type.Name)))
            .Where(pair => pair.Contract is not null && pair.Contract.Assembly == Application)
            .Select(pair => (pair.Service, pair.Contract!));

    [Fact]
    public void Every_use_case_is_registered_by_its_interface_only()
    {
        var services = new ServiceCollection().AddApplication();
        var problems = new List<string>();
        foreach (var (service, contract) in UseCases())
        {
            if (!services.Any(d => d.ServiceType == contract && d.ImplementationType == service))
                problems.Add($"{service.Name} is not registered as {contract.Name}");
            if (services.Any(d => d.ServiceType == service))
                problems.Add($"{service.Name} is also registered as itself");
        }
        Assert.Empty(problems);
        Assert.NotEmpty(UseCases());
    }

    [Fact]
    public void The_api_depends_on_use_case_interfaces_not_on_their_classes()
    {
        var concrete = UseCases().Select(pair => pair.Service).ToHashSet();
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
            BindingFlags.Static | BindingFlags.DeclaredOnly;
        var problems = new List<string>();
        // Every type, compiler-generated ones included: a minimal-API lambda becomes a method of such a type, and
        // its parameters are what the endpoint asks the container for.
        foreach (var type in Presentation.GetTypes())
        {
            var parameters = type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all))
                .SelectMany(method => method.GetParameters().Select(p => (Where: $"{type.Name}.{method.Name}", p.ParameterType)));
            var fields = type.GetFields(all).Select(field => (Where: $"{type.Name}.{field.Name}", field.FieldType));
            foreach (var (where, used) in parameters.Concat(fields))
                if (concrete.Contains(used)) problems.Add($"{where} uses {used.Name}");
        }
        Assert.Empty(problems);
    }
}
