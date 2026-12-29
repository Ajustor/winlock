using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinLock.Application.Protocol;

/// <summary>JSON body of a frame.</summary>
public static class MessageCodec
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        AllowOutOfOrderMetadataProperties = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static byte[] Encode(PcMessage message) => JsonSerializer.SerializeToUtf8Bytes(message, Options);

    /// <summary>Returns false for anything that is not a complete message a phone may send.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> json, [NotNullWhen(true)] out PhoneMessage? message)
    {
        try
        {
            message = JsonSerializer.Deserialize<PhoneMessage>(json, Options);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            // NotSupportedException: the "type" field is missing.
            message = null;
        }

        return message is not null;
    }
}
