using System.Text.Json.Serialization;
using DaySeal.Mobile.Models;

namespace DaySeal.Mobile.Services;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DaySealDatabase))]
[JsonSerializable(typeof(List<DaySealTask>))]
internal partial class DaySealJsonContext : JsonSerializerContext
{
}
