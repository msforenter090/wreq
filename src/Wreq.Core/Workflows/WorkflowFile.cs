namespace Wreq.Core.Workflows;

// Raw shape of the YAML file. Everything is nullable so missing values become validation errors
// instead of deserialisation failures. Unknown keys are rejected by the deserializer.
internal sealed class WorkflowFile
{
    public int? SchemaVersion { get; set; }

    public string? Name { get; set; }

    public Dictionary<string, ItemTypeFile?>? ItemTypes { get; set; }

    public Dictionary<string, LinkTypeFile?>? LinkTypes { get; set; }

    // Schema version 1 only; in version 2 statuses are declared per item type.
    public List<string?>? Statuses { get; set; }

    public string? InitialStatus { get; set; }
}

internal sealed class ItemTypeFile
{
    public string? Kind { get; set; }

    public string? Prefix { get; set; }

    public Dictionary<string, FieldFile?>? Fields { get; set; }

    public List<string?>? Statuses { get; set; }

    public string? InitialStatus { get; set; }
}

internal sealed class FieldFile
{
    public string? Type { get; set; }

    public bool? Required { get; set; }

    public List<string?>? Values { get; set; }

    public long? Min { get; set; }

    public long? Max { get; set; }
}

internal sealed class LinkTypeFile
{
    public string? From { get; set; }

    public string? To { get; set; }

    public bool? SuspectOnChange { get; set; }

    public bool? Required { get; set; }
}
