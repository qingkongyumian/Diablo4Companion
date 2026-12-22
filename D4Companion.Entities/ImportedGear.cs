namespace D4Companion.Entities;

// Unlike filter rules, the author's equipment has one exact position per item.
public sealed class ImportedGear
{
    public string Id { get; set; } = string.Empty;
    public string? SourceIconUrl { get; set; }
    public string SourceItemId { get; set; } = string.Empty;
    public string SourceAspectId { get; set; } = string.Empty;
    public string SourceSlot { get; set; } = string.Empty;
    public string OriginalName { get; set; } = string.Empty;
    public bool Unique { get; set; }
    public List<ImportedModifier> Modifiers { get; set; } = [];
}

public sealed record ImportedModifier(string Id, string OriginalText, bool Greater, bool Tempered)
{
    public string? Value { get; init; }
}
