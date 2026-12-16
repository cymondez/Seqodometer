using System.Reflection;

namespace Seqodometer.Tests.Architecture;

public sealed class PackageBoundaryTests
{
    [Fact]
    public void Abstractions_Assembly_Should_Have_Zero_ThirdParty_References()
    {
        var asm = typeof(ISequenceCounterRepository).Assembly;
        var referenced = asm.GetReferencedAssemblies();

        Assert.All(referenced, r =>
        {
            var name = r.Name!;
            Assert.True(
                name.StartsWith("System.", StringComparison.Ordinal)
                || name is "System" or "mscorlib" or "netstandard",
                $"Unexpected dependency '{name}' in Seqodometer.Abstractions.");
        });
    }

    [Fact]
    public void Core_Assembly_Should_Have_Zero_Extensions_Or_Orm_References()
    {
        var asm = typeof(SerialTemplate).Assembly;
        var referenced = asm.GetReferencedAssemblies();

        Assert.All(referenced, r =>
        {
            var name = r.Name!;
            Assert.True(
                name == "Seqodometer.Abstractions"
                || name.StartsWith("System.", StringComparison.Ordinal)
                || name is "System" or "mscorlib" or "netstandard",
                $"Unexpected dependency '{name}' in Seqodometer core assembly.");
        });
    }

    [Fact]
    public void Public_Types_In_Abstractions_And_Core_Should_Not_Expose_Extensions_Or_EntityFramework()
    {
        var assemblies = new[] { typeof(ISequenceCounterRepository).Assembly, typeof(SerialTemplate).Assembly };
        foreach (var asm in assemblies)
        {
            foreach (var type in asm.GetExportedTypes())
            {
                Assert.False(type.Name.Contains("Repository`", StringComparison.Ordinal),
                    $"Generic CRUD repository leakage detected: {type.FullName}");

                foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (member is MethodInfo m)
                    {
                        AssertForbiddenNamespace(m.ReturnType);
                        foreach (var p in m.GetParameters())
                        {
                            AssertForbiddenNamespace(p.ParameterType);
                        }
                    }
                    else if (member is PropertyInfo prop)
                    {
                        AssertForbiddenNamespace(prop.PropertyType);
                    }
                }
            }
        }
    }

    private static void AssertForbiddenNamespace(Type t)
    {
        var ns = t.Namespace ?? string.Empty;
        Assert.False(ns.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal),
            $"Forbidden DI/Configuration type leaked: {t.FullName}");
        Assert.False(ns.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal),
            $"Forbidden EF Core type leaked: {t.FullName}");
    }
}
