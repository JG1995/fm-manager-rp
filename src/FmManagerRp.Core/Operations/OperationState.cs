using System.Text.Json.Serialization;

namespace FmManagerRp.Core.Operations;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OperationState
{
    IdentityPending = 1,
    IdentityVerified = 2,
    IdentityVerificationFailed = 3,
    HistoryPending = 4,
    HistoryVerified = 5,
    HistoryVerificationFailed = 6,
    RetirementPending = 7,
    Abandoned = 8,
}
