using System;
using System.IO;
using System.Text.RegularExpressions;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Architecture;

/// <summary>
/// Holds the adapter's folders to what ARCHITECTURE.md gives each of them: Fm/ is the only code
/// that touches FM's types, and every other folder reaches FM through interfaces Fm/ implements.
/// </summary>
public sealed class AdapterLayeringTests
{
    private const string FmFolder = "src/FmManagerRp.Adapter/Fm/";
    private const string CompositionRoot = "src/FmManagerRp.Adapter/PluginRuntime.cs";

    // How FM's types are reached: the lookup of its assemblies, reflection over them, and the hooks.
    private static readonly Regex ReachesFmsTypes = new(
        @"\bFmAssemblies\b|\bSystem\s*\.\s*Reflection\b|\bHarmonyLib\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex NamesFmFolder = new(
        @"\bFmManagerRp\s*\.\s*Adapter\s*\.\s*Fm\b",
        RegexOptions.CultureInvariant);

    [Fact]
    public void OutsideFm_NoSourceFileUsesFmsAssembliesReflectionOrHarmony()
    {
        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var relativePath = RepositoryLayout.RelativePath(file);
            if (IsInFm(relativePath))
            {
                continue;
            }

            var match = ReachesFmsTypes.Match(File.ReadAllText(file));
            Assert.False(match.Success, $"{relativePath} uses {match.Value}, which only {FmFolder} may.");
        }
    }

    [Fact]
    public void OutsideFm_OnlyTheCompositionRootNamesFmsClasses()
    {
        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var relativePath = RepositoryLayout.RelativePath(file);
            if (IsInFm(relativePath) || string.Equals(relativePath, CompositionRoot, StringComparison.Ordinal))
            {
                continue;
            }

            Assert.False(
                NamesFmFolder.IsMatch(File.ReadAllText(file)),
                $"{relativePath} names a class of {FmFolder}; outside it only {CompositionRoot} may, to compose the plugin.");
        }
    }

    [Fact]
    public void SourceFiles_AreTheSolutionsOwn_NotWhatABuildGenerated()
    {
        Assert.NotEmpty(RepositoryLayout.SourceFiles);
        Assert.DoesNotContain(RepositoryLayout.SourceFiles, RepositoryLayout.IsBuildOutput);
    }

    private static bool IsInFm(string relativePath) => relativePath.StartsWith(FmFolder, StringComparison.Ordinal);
}
