using System;
using System.Text.Json.Serialization;

namespace FmManagerRp.Core.Operations;

/// <summary>
/// The one pending operation the journal holds. The record hints say where FM kept the two people in
/// the career the operation belongs to; they help find a person again and never identify one.
/// </summary>
public sealed record OperationRecord(
    [property: JsonPropertyName("version")] int JournalVersion,
    [property: JsonPropertyName("gameBuild")] string GameBuild,
    [property: JsonPropertyName("originalUid")] int OriginalUid,
    [property: JsonPropertyName("newManagerUid")] int? NewManagerUid,
    [property: JsonPropertyName("state")] OperationState State,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updatedAtUtc")] DateTimeOffset UpdatedAtUtc,
    [property: JsonPropertyName("outcome")] string? Outcome,
    [property: JsonPropertyName("originalRecordHint")] int? OriginalRecordHint = null,
    [property: JsonPropertyName("newManagerRecordHint")] int? NewManagerRecordHint = null);
