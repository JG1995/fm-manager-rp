using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;

namespace FmManagerRp.Tests.TestSupport;

internal static class SelectionFixtures
{
    public const int CurrentSchemaVersion = 1;

    public static string DirectoryPath { get; } = Path.Combine(
        RepositoryLayout.Root,
        "tests",
        "FmManagerRp.Tests",
        "Fixtures",
        "Selection",
        "v1");

    public static SyntheticSelectionInterop Load(string fileName)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(DirectoryPath, fileName)));
        var root = document.RootElement;
        var schemaVersion = root.GetProperty("schemaVersion").GetInt32();
        if (schemaVersion != CurrentSchemaVersion)
        {
            throw new InvalidOperationException($"Unsupported fixture schema version {schemaVersion}.");
        }

        var contractVersion = root.GetProperty("contractVersion").GetInt32();
        if (contractVersion != SelectionContractCatalog.CurrentVersion)
        {
            throw new InvalidOperationException($"Unsupported fixture contract version {contractVersion}.");
        }

        var gameBuild = root.GetProperty("gameBuild").GetString();
        if (!string.Equals(gameBuild, SelectionContractCatalog.CurrentGameBuild, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Fixture game build '{gameBuild}' does not match the current contract.");
        }

        var interop = new SyntheticSelectionInterop();

        if (root.TryGetProperty("searchMembers", out var searchMembers))
        {
            foreach (var member in searchMembers.EnumerateObject())
            {
                interop.SearchMembers[member.Name] = ToValue(member.Value);
            }
        }

        if (root.TryGetProperty("people", out var people))
        {
            foreach (var person in people.EnumerateArray())
            {
                int? uid = null;
                var members = new Dictionary<string, InteropValue>(StringComparer.Ordinal);
                foreach (var member in person.GetProperty("members").EnumerateObject())
                {
                    if (string.Equals(member.Name, "UID", StringComparison.Ordinal))
                    {
                        uid = member.Value.GetInt32();
                    }

                    members[member.Name] = ToValue(member.Value);
                }

                if (uid is null)
                {
                    throw new InvalidOperationException("A synthetic person fixture requires a UID member.");
                }

                interop.People[uid.Value] = members;
            }
        }

        if (root.TryGetProperty("managerPersonaMembers", out var managerPersonaMembers))
        {
            foreach (var member in managerPersonaMembers.EnumerateObject())
            {
                interop.ManagerPersonaMembers[member.Name] = ToValue(member.Value);
            }
        }

        if (root.TryGetProperty("createdManagerUid", out var createdManagerUid))
        {
            interop.SetCreatedManagerUid(createdManagerUid.GetInt32());
        }

        if (root.TryGetProperty("finalizeManagerUid", out var finalizeManagerUid))
        {
            interop.PendingManagerUid = finalizeManagerUid.GetInt32();
        }

        return interop;
    }

    private static InteropValue ToValue(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
                return InteropValue.Null;
            case JsonValueKind.String:
                return InteropValue.FromString(element.GetString() ?? string.Empty);
            case JsonValueKind.Number:
                return InteropValue.FromInteger(element.GetInt64());
            case JsonValueKind.True:
            case JsonValueKind.False:
                return InteropValue.FromBoolean(element.GetBoolean());
            case JsonValueKind.Array:
                return new InteropListValue(element.EnumerateArray().Select(ToValue).ToArray());
            case JsonValueKind.Object:
                if (element.TryGetProperty("recordKind", out var recordKind)
                    && element.TryGetProperty("uid", out var uid))
                {
                    return new InteropReferenceValue(recordKind.GetInt32(), uid.GetInt32());
                }

                return new InteropRecordValue(element.EnumerateObject().ToDictionary(
                    property => property.Name,
                    property => ToValue(property.Value),
                    StringComparer.Ordinal));
            default:
                throw new InvalidOperationException($"Unsupported fixture JSON value kind {element.ValueKind}.");
        }
    }
}

internal sealed class SyntheticSelectionInterop : ISelectionInterop
{
    private bool _hasCreatedManagerUid;
    private int _createdManagerUid;

    public Dictionary<string, InteropValue> SearchMembers { get; } = new(StringComparer.Ordinal);

    public Dictionary<int, Dictionary<string, InteropValue>> People { get; } = new();

    public Dictionary<string, InteropValue> ManagerPersonaMembers { get; } = new(StringComparer.Ordinal);

    public int? PendingManagerUid { get; set; }

    public bool CommitShouldFail { get; set; }

    public bool CommitShouldBeUnconfirmed { get; set; }

    public string CommitFailure { get; set; } = "Manager creation was rejected.";

    public string CommitUnconfirmedFailure { get; set; } = "FM did not confirm manager creation after the creation event.";

    public bool ObservedCommit { get; set; }

    public int InvalidateLiveReadsCount { get; private set; }

    public int ResetCommitObservationCount { get; private set; }

    public bool PersonaWriteShouldFail { get; set; }

    public string? PersonaWriteFailMember { get; set; }

    public string PersonaWriteFailure { get; set; } = "Manager persona could not be updated.";

    public bool CreatedManagerUidReadShouldFail { get; set; }

    public string CreatedManagerUidReadFailure { get; set; } = "The created manager UID is unreadable.";

    public int CommitCount { get; private set; }

    public int PersonaWriteCount { get; private set; }

    public Action<string>? OnInteropCall { get; set; }

    public void SetCreatedManagerUid(int uid)
    {
        _createdManagerUid = uid;
        _hasCreatedManagerUid = true;
    }

    public void ClearCreatedManagerUid() => _hasCreatedManagerUid = false;

    public InteropReadResult ReadSearchMember(string member)
    {
        OnInteropCall?.Invoke($"ReadSearch:{member}");
        return SearchMembers.TryGetValue(member, out var value)
            ? InteropReadResult.Success(value)
            : InteropReadResult.Failure($"Search member '{member}' is unavailable.");
    }

    public InteropReadResult ReadPersonMember(int uid, string member)
    {
        OnInteropCall?.Invoke($"ReadPerson:{member}");
        return People.TryGetValue(uid, out var members) && members.TryGetValue(member, out var value)
            ? InteropReadResult.Success(value)
            : InteropReadResult.Failure($"Person {uid} member '{member}' is unavailable.");
    }

    public InteropReadResult ReadManagerPersonaMember(string member)
    {
        OnInteropCall?.Invoke($"ReadManagerPersona:{member}");
        return ManagerPersonaMembers.TryGetValue(member, out var value)
            ? InteropReadResult.Success(value)
            : InteropReadResult.Failure($"Manager persona member '{member}' is unavailable.");
    }

    public InteropReadResult ReadCreatedManagerUid()
    {
        OnInteropCall?.Invoke("ReadCreatedManagerUid");
        if (CreatedManagerUidReadShouldFail)
        {
            return InteropReadResult.Failure(CreatedManagerUidReadFailure);
        }

        return _hasCreatedManagerUid
            ? InteropReadResult.Success(InteropValue.FromInteger(_createdManagerUid))
            : InteropReadResult.Success(InteropValue.Null);
    }

    public InteropActionResult WriteManagerPersonaMember(string member, InteropValue value)
    {
        OnInteropCall?.Invoke($"WriteManagerPersona:{member}");
        PersonaWriteCount++;
        if (PersonaWriteShouldFail || string.Equals(PersonaWriteFailMember, member, StringComparison.Ordinal))
        {
            return InteropActionResult.Failure(PersonaWriteFailure);
        }

        ManagerPersonaMembers[member] = value;
        return InteropActionResult.Ok();
    }

    public InteropCommitResult CommitManagerCreation()
    {
        OnInteropCall?.Invoke("CommitManagerCreation");
        CommitCount++;
        if (CommitShouldBeUnconfirmed)
        {
            return InteropCommitResult.Unconfirmed(CommitUnconfirmedFailure);
        }

        if (CommitShouldFail || !PendingManagerUid.HasValue)
        {
            return InteropCommitResult.Rejected(CommitFailure);
        }

        SetCreatedManagerUid(PendingManagerUid.Value);
        return InteropCommitResult.Committed();
    }

    public void InvalidateLiveReads()
    {
        InvalidateLiveReadsCount++;
    }

    public bool HasObservedCommit() => ObservedCommit;

    public void ResetCommitObservation()
    {
        ObservedCommit = false;
        ResetCommitObservationCount++;
    }
}
