namespace Wreq.Core.Seeding;

// Raw shape of a seed file. Everything is nullable so missing values become validation errors.
// Unknown keys are rejected by the deserializer, except on items, where every other key is a field.
internal sealed class SeedFile
{
    public SeedProjectFile? Project { get; set; }

    public List<Dictionary<string, object?>?>? Items { get; set; }

    public List<SeedLinkFile?>? Links { get; set; }
}

internal sealed class SeedProjectFile
{
    public string? Key { get; set; }

    public string? Name { get; set; }

    public SeedWorkflowFile? Workflow { get; set; }
}

internal sealed class SeedWorkflowFile
{
    public string? Name { get; set; }

    public int? Version { get; set; }
}

internal sealed class SeedLinkFile
{
    public string? Type { get; set; }

    public string? From { get; set; }

    public string? To { get; set; }
}
