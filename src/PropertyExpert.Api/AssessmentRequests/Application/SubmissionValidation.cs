using System.Globalization;
using System.Text.Json;

using PropertyExpert.Api.AssessmentRequests.Domain;

namespace PropertyExpert.Api.AssessmentRequests.Application;

public static class SubmissionValidation
{
    private static readonly HashSet<string> DamageTypes = ["Water", "Fire", "Storm", "Glass", "Other"];
    private static readonly HashSet<string> DocumentTypes = ["Invoice", "CostEstimate", "DamagePhoto", "Other"];

    public static (IntakeSubmission? Submission, Dictionary<string, string[]> Errors) Validate(
        JsonElement body, IReadOnlyDictionary<string, CountryRule> rules, DateOnly today)
    {
        var errors = new Dictionary<string, string[]>();
        if (body.ValueKind != JsonValueKind.Object)
        {
            errors["body"] = ["Expected a JSON object."];
            return (null, errors);
        }

        var order = Text(body, "externalOrderId")?.Trim();
        if (order is null || order.EnumerateRunes().Count() is < 1 or > 64 || order.Contains('\0'))
            errors["externalOrderId"] = ["Expected 1 to 64 characters after trimming."];

        var country = Text(body, "countryCode");
        var rule = country is not null && rules.TryGetValue(country, out var configured) ? configured : null;
        if (rule is null)
            errors["countryCode"] = ["Expected a country configured for this corporation."];

        var currency = Text(body, "currency");
        if (currency is null || currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z')
            || (rule is not null && currency != rule.Currency))
            errors["currency"] = ["Expected the uppercase currency of the configured country."];

        var amountField = Field(body, "estimatedDamageAmount");
        decimal amount = 0;
        if (amountField.ValueKind != JsonValueKind.Number || !amountField.TryGetDecimal(out amount)
            || amount <= 0 || (decimal.GetBits(amount)[3] >> 16 & 0xFF) > 2)
            errors["estimatedDamageAmount"] = ["Expected a positive number with up to two decimal places."];

        var damage = Text(body, "damageType");
        if (damage is null || !DamageTypes.Contains(damage))
            errors["damageType"] = ["Expected Water, Fire, Storm, Glass or Other."];

        if (!DateOnly.TryParseExact(Text(body, "incidentDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) || date > today || date < today.AddYears(-3))
            errors["incidentDate"] = ["Expected an ISO date from the preceding three years through today (UTC)."];

        var emergency = Field(body, "isEmergency");
        if (emergency.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null
            or JsonValueKind.True or JsonValueKind.False))
            errors["isEmergency"] = ["Expected a boolean."];

        var documents = ReadDocuments(body, errors);
        return (errors.Count == 0 ? new IntakeSubmission(order!, country!, currency!, amount, damage!, date,
            emergency.ValueKind == JsonValueKind.True, documents) : null, errors);
    }

    public static string[] ReadDocuments(JsonElement body, Dictionary<string, string[]> errors)
    {
        var field = Field(body, "documents");
        if (field.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return [];

        if (field.ValueKind == JsonValueKind.Array && field.GetArrayLength() <= 20)
        {
            var documents = field.EnumerateArray().Select(item => StringValue(item) ?? string.Empty).ToArray();
            if (documents.All(DocumentTypes.Contains))
                return documents;
        }

        errors["documents"] = ["Expected up to 20 entries of Invoice, CostEstimate, DamagePhoto or Other."];
        return [];
    }

    public static string? Text(JsonElement body, string name) => StringValue(Field(body, name));

    private static string? StringValue(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
            return null;
        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static JsonElement Field(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var value) ? value : default;
}