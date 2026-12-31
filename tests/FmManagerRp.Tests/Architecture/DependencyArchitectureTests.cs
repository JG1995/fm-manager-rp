using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Journal;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Architecture;

public sealed class DependencyArchitectureTests
{
    private static readonly string[] GameAssemblyPrefixes =
    {
        "BepInEx", "HarmonyLib", "Il2Cpp", "Il2CppInterop", "MonoMod", "Unity",
    };

    [Fact]
    public void Core_ReferencesNoGameOrAdapterAssemblies()
    {
        var core = typeof(OperationJournal).Assembly;
        var forbidden = core.GetReferencedAssemblies()
            .Select(assembly => assembly.Name ?? string.Empty)
            .Where(IsGameOrAdapterAssembly)
            .ToArray();
        Assert.Empty(forbidden);

        var project = LoadProject("src/FmManagerRp.Core/FmManagerRp.Core.csproj");
        Assert.Empty(project.Descendants("ProjectReference"));
        Assert.Empty(project.Descendants("PackageReference"));
    }

    [Fact]
    public void Adapter_ReferencesOnlyCoreAndBepInExPackage()
    {
        var adapter = typeof(MainThreadDispatcher).Assembly;
        var references = adapter.GetReferencedAssemblies().Select(assembly => assembly.Name).ToArray();
        Assert.Contains("BepInEx.Unity.IL2CPP", references);
        Assert.DoesNotContain("FmManagerRp.Tests", references);
        Assert.DoesNotContain(references, name => name is not null && name.StartsWith("System.Net", StringComparison.Ordinal));

        var project = LoadProject("src/FmManagerRp.Adapter/FmManagerRp.Adapter.csproj");
        var projectReferences = project.Descendants("ProjectReference")
            .Select(element => (string?)element.Attribute("Include") ?? string.Empty)
            .Select(path => path.Replace('\\', '/'))
            .ToArray();
        Assert.Equal(new[] { "../FmManagerRp.Core/FmManagerRp.Core.csproj" }, projectReferences);

        var packages = project.Descendants("PackageReference")
            .Select(element => (string?)element.Attribute("Include") ?? string.Empty)
            .ToArray();
        Assert.Equal(new[] { "BepInEx.Unity.IL2CPP" }, packages);
    }

    [Fact]
    public void RuntimeProjects_MakeNoNetworkReferences()
    {
        var forbiddenTokens = new[]
        {
            "System.Net", "HttpClient", "WebClient", "WebRequest", "Socket", "TcpClient", "UdpClient", "Dns",
        };

        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var text = File.ReadAllText(file);
            foreach (var token in forbiddenTokens)
            {
                Assert.DoesNotContain(token, text, StringComparison.Ordinal);
            }
        }

        foreach (var projectPath in Directory.EnumerateFiles(RepositoryLayout.SourceDirectory, "*.csproj", SearchOption.AllDirectories))
        {
            var project = XDocument.Load(projectPath);
            foreach (var package in project.Descendants("PackageReference").Select(element => (string?)element.Attribute("Include") ?? string.Empty))
            {
                Assert.DoesNotContain("Http", package, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("Rest", package, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("Grpc", package, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("SignalR", package, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Solution_ContainsOnlyInProcessLibraryProjects()
    {
        // Only the solution's own folders: a tool's working copy inside the repository is not part of it.
        var projects = new[] { "src", "tests" }
            .Select(folder => Path.Combine(RepositoryLayout.Root, folder))
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories))
            .Where(path => !IsBuildOutput(path))
            .ToArray();
        Assert.Equal(3, projects.Length);

        foreach (var path in projects)
        {
            var project = XDocument.Load(path);
            var sdk = (string?)project.Root?.Attribute("Sdk") ?? string.Empty;
            Assert.DoesNotContain("Web", sdk, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Worker", sdk, StringComparison.OrdinalIgnoreCase);
            var outputTypes = project.Descendants("OutputType").Select(element => element.Value).ToArray();
            Assert.All(outputTypes, value => Assert.Equal("Library", value));
        }
    }

    [Fact]
    public void Solution_DeclaresCoreAdapterAndTestProjects()
    {
        var solution = File.ReadAllText(Path.Combine(RepositoryLayout.Root, "FmManagerRp.sln"));
        Assert.Contains("FmManagerRp.Core.csproj", solution, StringComparison.Ordinal);
        Assert.Contains("FmManagerRp.Adapter.csproj", solution, StringComparison.Ordinal);
        Assert.Contains("FmManagerRp.Tests.csproj", solution, StringComparison.Ordinal);
    }

    private static bool IsGameOrAdapterAssembly(string name) =>
        GameAssemblyPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))
        || name.StartsWith("FmManagerRp.Adapter", StringComparison.Ordinal)
        || name.StartsWith("FmManagerRp.Tests", StringComparison.Ordinal);

    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static XDocument LoadProject(string relativePath) =>
        XDocument.Load(Path.Combine(RepositoryLayout.Root, relativePath));
}
