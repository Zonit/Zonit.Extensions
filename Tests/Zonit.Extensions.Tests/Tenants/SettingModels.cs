using System.Text.Json.Serialization;
using Zonit.Extensions.Tenants.Settings;

// Two namespaces with settings: the generator used to emit an AddJsonContexts extension in each,
// and importing both was CS0121.
namespace Zonit.Extensions.Tests.Tenants.First
{
    public class BaseModel
    {
        public string? Inherited { get; set; }
    }

    public sealed class ShapedModel : BaseModel
    {
        public string? Own { get; set; }

        public string? Frozen { get; init; }

        [JsonPropertyName("renamed_key")]
        public string? Renamed { get; set; }

        [JsonIgnore]
        public string? Ignored { get; set; } = "default";

        public string? @event { get; set; }
    }

    public sealed class ShapedSetting : Setting<ShapedModel>
    {
        public override string Key => "shaped";
        public override string Name => "Shaped";
        public override string Description => "Inherited, init, renamed, ignored and keyword members.";
    }
}

namespace Zonit.Extensions.Tests.Tenants.Second
{
    public sealed class PlainModel
    {
        public int Count { get; set; }
    }

    public sealed class PlainSetting : Setting<PlainModel>
    {
        public override string Key => "plain";
        public override string Name => "Plain";
        public override string Description => "A flat model in a second namespace.";
    }
}
