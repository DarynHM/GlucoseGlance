using System.Text.Json.Serialization;

namespace GlucoseGlance.Nightscout;

/// <summary>One entry from /api/v1/entries/sgv.json. Unknown fields are ignored.</summary>
internal sealed class NightscoutEntry
{
    [JsonPropertyName("sgv")]
    public double? Sgv { get; set; }

    /// <summary>Unix time in milliseconds.</summary>
    [JsonPropertyName("date")]
    public long? Date { get; set; }

    [JsonPropertyName("direction")]
    public string? Direction { get; set; }
}

/// <summary>Response from /api/v2/authorization/request/{accessToken}.</summary>
internal sealed class AuthorizationResponse
{
    [JsonPropertyName("token")]
    public string? Token { get; set; }

    /// <summary>Expiry as Unix time in seconds.</summary>
    [JsonPropertyName("exp")]
    public long? Exp { get; set; }

    [JsonPropertyName("permissionGroups")]
    public List<List<string>>? PermissionGroups { get; set; }
}

// Source-generated: no reflection, safe for Native AOT. The depth limit stops deeply nested
// input from a misbehaving server from using excessive stack.
[JsonSourceGenerationOptions(
    MaxDepth = 8,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Disallow)]
[JsonSerializable(typeof(NightscoutEntry[]))]
[JsonSerializable(typeof(AuthorizationResponse))]
internal sealed partial class NightscoutJsonContext : JsonSerializerContext
{
}
