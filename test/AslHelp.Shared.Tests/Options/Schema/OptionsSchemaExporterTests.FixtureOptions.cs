using AslHelp.Logging;
using AslHelp.Options;
using AslHelp.Tests.Options.Binding;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace AslHelp.Tests.Options.Schema;

public partial class OptionsSchemaExporterTests
{
    [Options]
    private sealed class FixtureOptions
    {
        [Description("A plain value.")]
        public string? Kept { get; set; }

        [JsonIgnore]
        public string? Ignored { get; set; }

        [JsonPropertyName("label")]
        public string? Name { get; set; }

        [Description("A whole number.")]
        public int? Count { get; set; }

        [Description("The lowest level.")]
        public LogLevel? Level { get; set; }

        public LogLevel Fallback { get; set; }

        public FixtureCatalog? Catalog { get; set; }

        public Dictionary<string, FixtureNode>? Nodes { get; set; }

        public List<int>? Sizes { get; set; }

        public Dictionary<string, int>? Fields { get; set; }

        public List<LogLevel>? Levels { get; set; }

        public FixtureOpen? Open { get; set; }
    }
}
