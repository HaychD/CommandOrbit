using System.Text.Json;
using System.Text.Json.Serialization;

namespace CommandOrbit.Core;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(FeatureManifest))]
internal sealed partial class OrbitJson : JsonSerializerContext;
