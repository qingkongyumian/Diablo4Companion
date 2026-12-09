using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace D4Companion.Helpers
{
    /// <summary>
    /// Compact single-line share code encoder/decoder (D4C1:&lt;base64url(deflate(json))&gt;)
    /// for sharing Diablo4Companion build presets across WeChat, NGA, Tieba, and Discord.
    /// </summary>
    public static class PresetShareCode
    {
        public const string Prefix = "D4C1:";
        private const int MaxDecompressedBytes = 512 * 1024;

        private static readonly JsonSerializerOptions CompactJson = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static string Encode(AffixPreset preset)
        {
            ArgumentNullException.ThrowIfNull(preset);

            var payload = new SharePayload
            {
                Name = string.IsNullOrWhiteSpace(preset.Name) ? "Shared Build" : preset.Name.Trim(),
                Affixes = preset.ItemAffixes.Count == 0
                    ? null
                    : preset.ItemAffixes.Select(a => new ShareAffix(
                        a.Id,
                        a.Type,
                        PackFlags(a),
                        a.Color == Colors.Green ? null : a.Color.ToString())).ToList(),
                Aspects = preset.ItemAspects.Count == 0
                    ? null
                    : preset.ItemAspects.Select(a => new SharePair(a.Id, a.Type)).ToList(),
                Uniques = preset.ItemUniques.Count == 0
                    ? null
                    : preset.ItemUniques.Select(u => u.Id).Distinct(StringComparer.Ordinal).ToList(),
                Sigils = preset.ItemSigils.Count == 0
                    ? null
                    : preset.ItemSigils.Select(s => new SharePair(s.Id, s.Type)).ToList(),
                Runes = preset.ItemRunes.Count == 0
                    ? null
                    : preset.ItemRunes.Select(r => r.Id).Distinct(StringComparer.Ordinal).ToList()
            };

            byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(payload, CompactJson);
            using var output = new MemoryStream();
            using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                deflate.Write(utf8, 0, utf8.Length);
            }

            return Prefix + ToBase64Url(output.ToArray());
        }

        public static bool TryDecode(string? rawInput, SettingsD4? defaults, out AffixPreset? preset, out string error)
        {
            preset = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(rawInput))
            {
                error = "empty";
                return false;
            }

            // Strip whitespace/line breaks pasted from chat apps or forums
            string compact = string.Concat(rawInput.Where(c => !char.IsWhiteSpace(c))).Trim('"', '\'', '`');
            if (!compact.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                error = "invalid_prefix";
                return false;
            }

            string encodedBody = compact[Prefix.Length..];
            if (encodedBody.Length == 0)
            {
                error = "empty_body";
                return false;
            }

            byte[] compressed;
            try
            {
                compressed = FromBase64Url(encodedBody);
            }
            catch (FormatException)
            {
                error = "invalid_base64";
                return false;
            }

            byte[] jsonBytes;
            try
            {
                using var input = new MemoryStream(compressed);
                using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                using var decompressed = new MemoryStream();
                byte[] buffer = new byte[4096];
                int read;
                while ((read = deflate.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (decompressed.Length + read > MaxDecompressedBytes)
                    {
                        error = "payload_too_large";
                        return false;
                    }
                    decompressed.Write(buffer, 0, read);
                }
                jsonBytes = decompressed.ToArray();
            }
            catch (InvalidDataException)
            {
                error = "corrupted_stream";
                return false;
            }

            SharePayload? payload;
            try
            {
                payload = JsonSerializer.Deserialize<SharePayload>(jsonBytes, CompactJson);
            }
            catch (JsonException)
            {
                error = "invalid_json";
                return false;
            }

            if (payload == null || string.IsNullOrWhiteSpace(payload.Name))
            {
                error = "invalid_payload";
                return false;
            }

            var defaultAffixColor = defaults?.DefaultColorNormal ?? Colors.Green;
            var defaultAspectColor = defaults?.DefaultColorAspects ?? Colors.Green;
            var defaultUniqueColor = defaults?.DefaultColorUniques ?? Colors.Green;
            var defaultRuneColor = defaults?.DefaultColorRunes ?? Colors.Green;

            var result = new AffixPreset
            {
                Name = payload.Name.Trim(),
                LootChecklistId = Guid.NewGuid()
            };

            if (payload.Affixes != null)
            {
                foreach (var a in payload.Affixes)
                {
                    if (string.IsNullOrWhiteSpace(a.Id)) continue;
                    Color color = defaultAffixColor;
                    if (!string.IsNullOrWhiteSpace(a.Color))
                    {
                        try { color = (Color)ColorConverter.ConvertFromString(a.Color); } catch { }
                    }
                    result.ItemAffixes.Add(new ItemAffix
                    {
                        Id = a.Id,
                        Type = a.Type ?? string.Empty,
                        IsImplicit = (a.Flags & 1) != 0,
                        IsGreater = (a.Flags & 2) != 0,
                        IsTempered = (a.Flags & 4) != 0,
                        IsAnyType = (a.Flags & 8) != 0,
                        Color = color
                    });
                }
            }

            if (payload.Aspects != null)
            {
                foreach (var s in payload.Aspects)
                {
                    if (string.IsNullOrWhiteSpace(s.Id)) continue;
                    result.ItemAspects.Add(new ItemAffix
                    {
                        Id = s.Id,
                        Type = s.Type ?? string.Empty,
                        Color = defaultAspectColor
                    });
                }
            }

            if (payload.Uniques != null)
            {
                foreach (string id in payload.Uniques)
                {
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    result.ItemUniques.Add(new ItemAffix
                    {
                        Id = id,
                        Color = defaultUniqueColor
                    });
                }
            }

            if (payload.Sigils != null)
            {
                foreach (var g in payload.Sigils)
                {
                    if (string.IsNullOrWhiteSpace(g.Id)) continue;
                    result.ItemSigils.Add(new ItemAffix
                    {
                        Id = g.Id,
                        Type = g.Type ?? string.Empty,
                        Color = defaultAffixColor
                    });
                }
            }

            if (payload.Runes != null)
            {
                foreach (string id in payload.Runes)
                {
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    result.ItemRunes.Add(new ItemAffix
                    {
                        Id = id,
                        Color = defaultRuneColor
                    });
                }
            }

            preset = result;
            return true;
        }

        private static int PackFlags(ItemAffix affix) =>
            (affix.IsImplicit ? 1 : 0)
            | (affix.IsGreater ? 2 : 0)
            | (affix.IsTempered ? 4 : 0)
            | (affix.IsAnyType ? 8 : 0);

        private static string ToBase64Url(byte[] data) =>
            Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] FromBase64Url(string base64Url)
        {
            string s = base64Url.Replace('-', '+').Replace('_', '/');
            int pad = (4 - s.Length % 4) % 4;
            if (pad > 0) s += new string('=', pad);
            return Convert.FromBase64String(s);
        }

        private sealed class SharePayload
        {
            [JsonPropertyName("n")] public string Name { get; set; } = string.Empty;
            [JsonPropertyName("a")] public List<ShareAffix>? Affixes { get; set; }
            [JsonPropertyName("s")] public List<SharePair>? Aspects { get; set; }
            [JsonPropertyName("u")] public List<string>? Uniques { get; set; }
            [JsonPropertyName("g")] public List<SharePair>? Sigils { get; set; }
            [JsonPropertyName("r")] public List<string>? Runes { get; set; }
        }

        private sealed record ShareAffix(
            [property: JsonPropertyName("i")] string Id,
            [property: JsonPropertyName("t")] string? Type,
            [property: JsonPropertyName("f")] int Flags,
            [property: JsonPropertyName("c")] string? Color);

        private sealed record SharePair(
            [property: JsonPropertyName("i")] string Id,
            [property: JsonPropertyName("t")] string? Type);
    }
}
