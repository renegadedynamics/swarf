using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Kerf.Swarf.Chat;

/// <summary>
/// The chat's own JSON, generated at build time rather than found by reflection, so the browser build's trimming can see
/// every type it needs (the web app's plan, step 0: trimming failed the browser builds with reflection's warnings).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<ShowcaseStep>))]
[JsonSerializable(typeof(IReadOnlyDictionary<string, JsonElement>))]
[JsonSerializable(typeof(JsonObject))]
internal sealed partial class ChatJson : JsonSerializerContext;
