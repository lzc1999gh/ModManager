using System;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModManager.Models;

namespace ModManager.Services
{
    /// <summary>
    /// state.json 中 Mod 的序列化转换器：把 FilePath / PreviewPaths / IniFilePath
    /// 统一写成相对 ModsRoot 的路径；读取时再还原为运行时绝对路径。
    /// 旧版 state.json 保存的绝对路径也能正常读取，并在下次保存时自动相对化。
    /// </summary>
    internal sealed class ModStateConverter : JsonConverter<Mod>
    {
        private readonly string _modsRoot;

        public ModStateConverter(string? modsRoot) => _modsRoot = modsRoot ?? string.Empty;

        public override Mod? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return null;

            using var document = JsonDocument.ParseValue(ref reader);
            var element = document.RootElement;
            if (element.ValueKind != JsonValueKind.Object) return new Mod();

            var mod = new Mod
            {
                Id = GetString(element, "Id") ?? string.Empty,
                Name = GetString(element, "Name"),
                FilePath = Relativize(GetString(element, "FilePath")),
                Source = GetString(element, "Source"),
                Version = GetString(element, "Version"),
                Size = GetInt64(element, "Size"),
                Enabled = GetBoolean(element, "Enabled", defaultValue: true),
                CurrentPreviewIndex = GetInt32(element, "CurrentPreviewIndex"),
                IniFilePath = Relativize(GetString(element, "IniFilePath")),
            };

            if (element.TryGetProperty("PreviewPaths", out var previews)
                && previews.ValueKind == JsonValueKind.Array)
            {
                var paths = new ObservableCollection<string>();
                foreach (var item in previews.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                        paths.Add(Relativize(item.GetString()) ?? string.Empty);
                }
                mod.PreviewPaths = paths;
            }

            return mod;
        }

        public override void Write(Utf8JsonWriter writer, Mod value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("Id", value.Id ?? string.Empty);

            if (value.Name == null) writer.WriteNull("Name");
            else writer.WriteString("Name", value.Name);

            writer.WriteString("FilePath", ModPathHelper.ToRelative(_modsRoot, value.FilePath));

            writer.WriteStartArray("PreviewPaths");
            if (value.PreviewPaths != null)
            {
                foreach (var path in value.PreviewPaths)
                    writer.WriteStringValue(ModPathHelper.ToRelative(_modsRoot, path));
            }
            writer.WriteEndArray();

            if (value.Source == null) writer.WriteNull("Source");
            else writer.WriteString("Source", value.Source);

            if (value.Version == null) writer.WriteNull("Version");
            else writer.WriteString("Version", value.Version);

            writer.WriteNumber("CurrentPreviewIndex", value.CurrentPreviewIndex);

            if (string.IsNullOrWhiteSpace(value.IniFilePath)) writer.WriteNull("IniFilePath");
            else writer.WriteString("IniFilePath", ModPathHelper.ToRelative(_modsRoot, value.IniFilePath));

            writer.WriteNumber("Size", value.Size);
            writer.WriteBoolean("Enabled", value.Enabled);
            writer.WriteEndObject();
        }

        private string? Relativize(string? value) =>
            value == null ? null : ModPathHelper.FromRelative(_modsRoot, value);

        private static string? GetString(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        private static long GetInt64(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt64(out var number) ? number : 0;

        private static int GetInt32(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt32(out var number) ? number : 0;

        private static bool GetBoolean(JsonElement element, string name, bool defaultValue) =>
            element.TryGetProperty(name, out var value)
                && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
                ? value.GetBoolean()
                : defaultValue;
    }
}
