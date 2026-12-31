using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Architecture;

public sealed class ForbiddenApiTests
{
    private static readonly Regex MemoryWritePattern = new(
        @"\b(?:Marshal|MemoryMarshal|Unsafe)\s*\.\s*Write|\bWriteProcessMemory\b|\bVirtualProtect\b",
        RegexOptions.CultureInvariant);

    // A pointer write is a memory write the pattern above cannot see, and C# allows a pointer only in unsafe code.
    private static readonly Regex UnsafeCodePattern = new(@"\bunsafe\b", RegexOptions.CultureInvariant);

    // The hook host, which reads the keys of the span FM hands its channel handler.
    private static readonly string[] AllowlistedUnsafeCode =
    {
        "src/FmManagerRp.Adapter/Fm/FmInteropHost.cs",
    };

    // Every way to write a file: File's writing members, and the stream types a file is written through.
    private static readonly Regex FileWritePattern = new(
        @"\bFile\s*\.\s*(?:(?:Write|Append|Create|Move|Delete|Replace|Copy|OpenWrite)\w*|Open\b)|\bStreamWriter\b|\bFileStream\b",
        RegexOptions.CultureInvariant);

    // The atomic journal, and the opt-in interop trace, which appends to a log of its own.
    private static readonly string[] AllowlistedFileWriters =
    {
        "src/FmManagerRp.Core/Journal/OperationJournal.cs",
        "src/FmManagerRp.Adapter/Interop/InteropTrace.cs",
    };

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
    public void Source_UsesUnsafeCodeOnlyInTheHookHost()
    {
        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var relativePath = RepositoryLayout.RelativePath(file);
            if (AllowlistedUnsafeCode.Contains(relativePath, StringComparer.Ordinal))
            {
                continue;
            }

            Assert.False(
                UnsafeCodePattern.IsMatch(File.ReadAllText(file)),
                $"{relativePath} uses unsafe code, which only the hook host may, to read the values FM hands it.");
        }
    }

    [Fact]
    public void AllowlistedUnsafeCode_Exists_AndIsUnsafe()
    {
        // An entry for a file that is gone, or that no longer needs a pointer, would exempt nothing but a future mistake.
        foreach (var relativePath in AllowlistedUnsafeCode)
        {
            var file = Path.Combine(RepositoryLayout.Root, relativePath);
            Assert.True(File.Exists(file), $"{relativePath} is allow-listed but does not exist.");
            Assert.Matches(UnsafeCodePattern, File.ReadAllText(file));
        }
    }

    [Theory]
    [InlineData("private unsafe IntPtr SpanData(object span, int expectedLength)")]
    [InlineData("private static unsafe ulong ReadKey(IntPtr data, int index) => *((ulong*)data + index);")]
    [InlineData("unsafe { *(int*)address = 1; }")]
    [InlineData("internal unsafe struct Header")]
    public void UnsafeCodePattern_SeesEveryUnsafeContext(string code)
    {
        Assert.Matches(UnsafeCodePattern, code);
    }

    [Theory]
    [InlineData("var value = Unsafe.As<object, string>(ref boxed);")]
    [InlineData("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>")]
    [InlineData("var unsafeToContinue = false;")]
    public void UnsafeCodePattern_LeavesOtherNamesAlone(string code)
    {
        Assert.DoesNotMatch(UnsafeCodePattern, code);
    }

    [Fact]
    public void Source_WritesFilesOnlyThroughTheAtomicJournalAndTheInteropTrace()
    {
        foreach (var file in RepositoryLayout.SourceFiles)
        {
            var relativePath = RepositoryLayout.RelativePath(file);
            if (AllowlistedFileWriters.Contains(relativePath, StringComparer.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            var match = FileWritePattern.Match(text);
            Assert.False(match.Success, $"{relativePath} writes files outside the atomic journal and the interop trace: {match.Value}");
        }
    }

    [Fact]
    public void AllowlistedFileWriters_Exist_AndWriteFiles()
    {
        // An entry for a file that is gone, or that no longer writes, would exempt nothing but a future mistake.
        foreach (var relativePath in AllowlistedFileWriters)
        {
            var file = Path.Combine(RepositoryLayout.Root, relativePath);
            Assert.True(File.Exists(file), $"{relativePath} is allow-listed but does not exist.");
            Assert.Matches(FileWritePattern, File.ReadAllText(file));
        }
    }

    [Theory]
    [InlineData("File.WriteAllText(path, text);")]
    [InlineData("File.AppendAllText(path, text);")]
    [InlineData("using var log = File.AppendText(path);")]
    [InlineData("using var stream = File.Open(path, FileMode.Create);")]
    [InlineData("using var stream = File.OpenWrite(path);")]
    [InlineData("using var stream = File.Create(path);")]
    [InlineData("File.Move(from, to);")]
    [InlineData("File.Delete(path);")]
    [InlineData("_writer = new StreamWriter(path, append: true);")]
    [InlineData("private StreamWriter? _writer;")]
    [InlineData("using var stream = new FileStream(path, FileMode.Create);")]
    public void FileWritePattern_SeesEveryWayToWriteAFile(string code)
    {
        Assert.Matches(FileWritePattern, code);
    }

    [Theory]
    [InlineData("if (File.Exists(path))")]
    [InlineData("var bytes = File.ReadAllBytes(path);")]
    [InlineData("using var stream = File.OpenRead(path);")]
    [InlineData("using var reader = new StreamReader(path);")]
    [InlineData("var log = LogFile.Open(path);")]
    public void FileWritePattern_LeavesReadsAlone(string code)
    {
        Assert.DoesNotMatch(FileWritePattern, code);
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
