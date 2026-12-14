using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace D4Companion.Entities;

// Only the selected variant's build fields. Do not persist the downloaded page or author metadata.
public sealed record BuildSections(string Charms = "", string Skills = "", string Paragon = "", string WarPlans = "")
{
    public static BuildSections FromVariant(D2CoreBuildDataVariantJson variant)
    {
        static IEnumerable<JsonElement> Rows(JsonElement value) => value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(row => row.ValueKind == JsonValueKind.Object) : [];
        static JsonElement Field(JsonElement row, string name) => row.TryGetProperty(name, out var value) ? value : default;
        static string Ranks(JsonElement value) => value.ValueKind == JsonValueKind.Object
            ? string.Join(" · ", value.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number &&
                p.Value.TryGetInt32(out int rank) && rank > 0).Select(p => $"{p.Name} ×{p.Value}")) : "";
        static string Lines(IEnumerable<string> rows) => string.Join("\n", rows.Where(s => !string.IsNullOrWhiteSpace(s)));

        var charms = Rows(variant.Charms).Where(row => Field(row, "key").ValueKind == JsonValueKind.String)
            .Select(row => $"{Field(row, "key")} {Field(row, "itemPower")} " +
                string.Join(", ", Rows(Field(row, "mods")).Select(mod => $"{Field(mod, "name")} {Field(mod, "value")}")));
        var skills = Rows(variant.EquipSkills).Where(row => Field(row, "key").ValueKind == JsonValueKind.String)
            .Select(row => $"{Field(row, "key")} ×{Field(row, "rank")} {Field(row, "mods")}");
        var plans = variant.WarPlan.ValueKind == JsonValueKind.Object
            ? variant.WarPlan.EnumerateObject().Select(tree => (tree.Name, Nodes: Ranks(tree.Value)))
                .Where(tree => tree.Nodes.Length > 0).Select(tree => $"{tree.Name} · {tree.Nodes}") : [];
        return new(Lines(charms), Lines(skills.Append(Ranks(variant.Skill))), "", Lines(plans));
    }
}
