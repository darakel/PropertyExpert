using System.Globalization;
using System.Text.Json;

namespace PropertyExpert.Api.AssessmentRequests.Domain;

public sealed record IntakeSubmission(string ExternalOrderId, string CountryCode, string Currency,
    decimal Amount, string DamageType, DateOnly IncidentDate, bool IsEmergency, string[] Documents)
{
    public string CanonicalJson() => JsonSerializer.Serialize(new
    {
        ExternalOrderId,
        CountryCode,
        Currency,
        Amount = Amount.ToString("G29", CultureInfo.InvariantCulture),
        DamageType,
        IncidentDate,
        IsEmergency,
        Documents = Documents.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
    });
}