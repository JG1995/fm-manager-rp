using System;
using System.Text.Json.Serialization;

namespace FmManagerRp.Core.Operations;

public sealed record OperationRecord(
    [property: JsonPropertyName("version")] int JournalVersion,
    [property: JsonPropertyName("gameBuild")] string GameBuild,
    [property: JsonPropertyName("originalUid")] int OriginalUid,
    [property: JsonPropertyName("newManagerUid")] int? NewManagerUid,
    [property: JsonPropertyName("state")] OperationState State,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updatedAtUtc")] DateTimeOffset UpdatedAtUtc,
    [property: JsonPropertyName("outcome")] string? Outcome);
