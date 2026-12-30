using System;
using System.IO;
using System.Text.RegularExpressions;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Architecture;

public sealed class ForbiddenApiTests
{
    private static readonly Regex MemoryWritePattern = new(
        @"\b(?:Marshal|MemoryMarshal|Unsafe)\s*\.\s*Write|\bWriteProcessMemory\b|\bVirtualProtect\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex FileWritePattern = new(
        @"\bFile\s*\.\s*(?:Write|Append|Create|Move|Delete|Replace|Copy|OpenWrite)\w*|\bnew\s+FileStream\b|\bFileStream\b",
        RegexOptions.CultureInvariant);

    private const string AllowlistedFileWriter = "src/FmManagerRp.Core/Journal/OperationJournal.cs";

    [Fact]
    public void Source_HasNoProcessMemoryWriteApis()
    {
        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var text = File.ReadAllText(file);
            var match = MemoryWritePattern.Match(text);
            Assert.False(match.Success, $"{RepositoryLayout.RelativePath(file)} uses forbidden process-memory API: {match.Value}");
        }
    }

    [Fact]
    public void Source_WritesFilesOnlyThroughTheAtomicJournal()
    {
        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var relativePath = RepositoryLayout.RelativePath(file);
            if (string.Equals(relativePath, AllowlistedFileWriter, StringComparison.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            var match = FileWritePattern.Match(text);
            Assert.False(match.Success, $"{relativePath} writes files outside the atomic journal: {match.Value}");
        }
    }

    [Fact]
    public void Source_FilesStayBelowOutlierLineLimit()
    {
        const int maxLines = 600;
        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var lineCount = File.ReadAllLines(file).Length;
            Assert.True(
                lineCount <= maxLines,
                $"{RepositoryLayout.RelativePath(file)} has {lineCount} lines, above {maxLines}.");
        }
    }
}
