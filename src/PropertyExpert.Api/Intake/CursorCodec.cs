using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace PropertyExpert.Api.Intake;

internal sealed record CursorPosition(Guid Id, DateTime CreatedAtUtc, string Snapshot);
internal sealed record AssessmentCursor(Guid Tenant, PageFilter Filter, CursorPosition Position, DateTimeOffset ExpiresAt);

internal sealed class CursorCodec(IConfiguration configuration)
{
    private readonly byte[] key = ReadKey(configuration);

    public string Encode(AssessmentCursor cursor)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(cursor);
        return WebEncoders.Base64UrlEncode(payload) + "." + WebEncoders.Base64UrlEncode(Sign(payload));
    }

    public AssessmentCursor? Decode(string cursor)
    {
        var index = cursor.IndexOf('.');
        if (index <= 0 || index == cursor.Length - 1)
            return null;

        try
        {
            var payload = WebEncoders.Base64UrlDecode(cursor[..index]);
            var signature = WebEncoders.Base64UrlDecode(cursor[(index + 1)..]);
            return CryptographicOperations.FixedTimeEquals(Sign(payload), signature)
                ? JsonSerializer.Deserialize<AssessmentCursor>(payload) : null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    private byte[] Sign(byte[] payload) => HMACSHA256.HashData(key, payload);

    private static byte[] ReadKey(IConfiguration configuration)
    {
        var value = configuration["CursorSigningKey"];
        if (value is null || Encoding.UTF8.GetByteCount(value) < 32)
            throw new InvalidOperationException("CursorSigningKey requires at least 32 bytes.");
        return Encoding.UTF8.GetBytes(value);
    }
}