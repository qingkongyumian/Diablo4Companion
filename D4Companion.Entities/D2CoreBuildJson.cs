using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace D4Companion.Entities
{
    public class D2CoreBuildJson
    {
        [JsonPropertyName("requestId")]
        public string RequestId { get; set; } = string.Empty;

        [JsonPropertyName("data")]
        public D2CoreBuildDataString Data { get; set; } = new();
    }

    public class D2CoreBuildDataString
    {
        [JsonPropertyName("response_data")]
        public string ResponseData { get; set; } = string.Empty;
    }

    public class D2CoreBuildDataRootJson
    {
        [JsonPropertyName("data")]
        public D2CoreBuildDataJson Data { get; set; } = new();
    }

    public class D2CoreBuildDataJson
    {
        [JsonPropertyName("_id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("owner_nick")]
        public string? OwnerNick { get; set; }

        [JsonPropertyName("char")]
        public string Char { get; set; } = string.Empty;

        [JsonPropertyName("desc")]
        public string? Description { get; set; }

        [JsonPropertyName("guide")]
        public D2CoreBuildGuideJson? Guide { get; set; }

        [JsonPropertyName("buildGuide")]
        public D2CoreBuildGuideJson? PublishedGuide { get; set; }

        [JsonPropertyName("_createTime")]
        public long CreateTime { get; set; }

        [JsonPropertyName("variants")]
        public List<D2CoreBuildDataVariantJson> Variants { get; set; } = [];

        [JsonPropertyName("_updateTime")]
        public long UpdateTime { get; set; }
    }

    public class D2CoreBuildDataVariantJson
    {
        [JsonPropertyName("charms"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public System.Text.Json.JsonElement Charms { get; set; }

        [JsonPropertyName("equipSkills"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public System.Text.Json.JsonElement EquipSkills { get; set; }

        [JsonPropertyName("expertise"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public System.Text.Json.JsonElement Expertise { get; set; }

        [JsonPropertyName("mercenary"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public System.Text.Json.JsonElement Mercenary { get; set; }

        [JsonPropertyName("skill"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public System.Text.Json.JsonElement Skill { get; set; }

        [JsonPropertyName("warplan"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public System.Text.Json.JsonElement WarPlan { get; set; }

        [JsonPropertyName("gear")]
        public Dictionary<string, D2CoreBuildVariantGearJson> Gear { get; set; } = [];

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("paragon")]
        public Dictionary<string, D2CoreBuildDataVariantParagonJson> Paragon { get; set; } = [];

        [JsonPropertyName("guideSections")]
        public List<D2CoreBuildGuideSectionJson>? GuideSections { get; set; }
    }

    public class D2CoreBuildGuideJson
    {
        [JsonPropertyName("sections")]
        public List<D2CoreBuildGuideSectionJson>? Sections { get; set; }
    }

    public class D2CoreBuildGuideSectionJson
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("scope")]
        public string? Scope { get; set; }

        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }

    public class D2CoreBuildVariantGearJson
    {
        [JsonPropertyName("itemType")]
        public string ItemType { get; set; } = string.Empty;

        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        [JsonPropertyName("mods")]
        public List<D2CoreBuildVariantGearModJson> Mods { get; set; } = [];

        [JsonPropertyName("sockets")]
        public List<D2CoreBuildVariantGearSocketJson> Sockets { get; set; } = [];

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("aspectType")]
        public string AspectType { get; set; } = string.Empty;

        [JsonPropertyName("mythic")]
        public bool? Mythic { get; set; }

        [JsonPropertyName("core")]
        public bool Core { get; set; }

        [JsonPropertyName("itemPower")]
        public int ItemPower { get; set; }

        [JsonPropertyName("quality")]
        public int Quality { get; set; } = 0;

        [JsonPropertyName("transfiguredAspectName")]
        public string TransfiguredAspectName { get; set; } = string.Empty;

        [JsonPropertyName("transfiguredAspect")]
        public string TransfiguredAspect { get; set; } = string.Empty;

        [JsonPropertyName("transfiguredAspectType")]
        public string TransfiguredAspectType { get; set; } = string.Empty;

        [JsonPropertyName("horadric")]
        public D2CoreBuildVariantGearHoradricJson? Horadric { get; set; }

        /// <summary>
        /// Quality type of the gear (i.e., "rare", "legendary", "uniqueItem").
        /// </summary>
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;
    }

    public class D2CoreBuildVariantGearHoradricJson
    {
        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        [JsonPropertyName("rolls")]
        public List<double> Rolls { get; set; } = [];
    }

    public class D2CoreBuildVariantGearModJson
    {
        [JsonPropertyName("greater")]
        public bool Greater { get; set; } = false;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("value")]
        public double? Value { get; set; }

        [JsonPropertyName("critLevel")]
        public int CritLevel { get; set; } = 0;
    }

    public class D2CoreBuildVariantGearSocketJson
    {
        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        [JsonPropertyName("icon"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public System.Text.Json.JsonElement Icon { get; set; }

        /// <summary>
        /// Socket type (i.e., "gem", "rune").
        /// </summary>
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;
    }

    public class D2CoreBuildDataVariantParagonJson
    {
        [JsonPropertyName("data")]
        public List<string> Data { get; set; } = [];

        [JsonPropertyName("glyph")]
        public Dictionary<string, string>? Glyph { get; set; }

        [JsonPropertyName("glyphRank")]
        public Dictionary<string, int>? GlyphRank { get; set; }

        [JsonPropertyName("index")]
        public int Index { get; set; } = 0;

        [JsonPropertyName("rotate")]
        public int Rotate { get; set; } = 0;

        [JsonPropertyName("x")]
        public int X { get; set; } = 0;

        [JsonPropertyName("y")]
        public int Y { get; set; } = 0;

        [JsonPropertyName("deleted")]
        public bool Deleted { get; set; } = false;
    }
}
