using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CroLedger.Application;

public sealed record ImportIssue(string Path, string Code);

// Only the embedded CLIF 1.0 schema is evaluated. Never resolve a reference supplied by a file.
public static class ClifSchema
{
    public const int Limit = 1_000_000;
    public const int MaxRows = 1000;
    public static byte[] Schema => Resource("clif-1.0.schema.json");
    public static byte[] Example => Resource("example.json");
    private static readonly JsonElement Root = JsonSerializer.Deserialize<JsonElement>(Schema);
    private static readonly Dictionary<string, Regex> Patterns = CompilePatterns(Root);

    internal static byte[] Resource(string name)
    {
        using var stream = typeof(ClifSchema).Assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    private static Dictionary<string, Regex> CompilePatterns(JsonElement schema)
    {
        Dictionary<string, Regex> patterns = [];
        void Visit(JsonElement node)
        {
            foreach (var field in node.EnumerateObject())
            {
                switch (field.Name)
                {
                    case "pattern":
                        var pattern = field.Value.GetString()!;
                        patterns.TryAdd(pattern, new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant));
                        break;
                    case "$defs": case "properties":
                        foreach (var child in field.Value.EnumerateObject()) Visit(child.Value);
                        break;
                    case "items": Visit(field.Value); break;
                    case "$ref": case "$schema": case "title": case "const": case "type": case "enum":
                    case "minLength": case "maxLength": case "format": case "required": case "additionalProperties":
                    case "minItems": case "maxItems": case "minProperties": break;
                    default: throw new InvalidOperationException("Unsupported CLIF schema keyword: " + field.Name);
                }
            }
        }
        Visit(schema);
        return patterns;
    }

    internal static void Validate(JsonElement input, List<ImportIssue> errors) => Check(Root, input, "$", errors);

    private static void Check(JsonElement schema, JsonElement value, string path, List<ImportIssue> errors)
    {
        if (errors.Count >= 100) return;
        void Error(string code) => errors.Add(new(path, code));
        if (schema.TryGetProperty("$ref", out var reference))
            schema = Root.GetProperty("$defs").GetProperty(reference.GetString()!["#/$defs/".Length..]);
        if (schema.TryGetProperty("const", out var constant))
        {
            if (!JsonElement.DeepEquals(constant, value)) Error("clifVersion");
            return;
        }
        switch (schema.GetProperty("type").GetString())
        {
            case "object" when value.ValueKind == JsonValueKind.Object:
                var properties = schema.GetProperty("properties");
                foreach (var required in schema.GetProperty("required").EnumerateArray())
                    if (!value.TryGetProperty(required.GetString()!, out _))
                        errors.Add(new(path + "." + required.GetString(), "clifRequired"));
                if (schema.TryGetProperty("minProperties", out var minimum) && value.GetPropertyCount() < minimum.GetInt32())
                    Error("clifEmpty");
                foreach (var field in value.EnumerateObject())
                {
                    if (errors.Count >= 100) break;
                    var child = path + "." + field.Name;
                    if (properties.TryGetProperty(field.Name, out var property)) Check(property, field.Value, child, errors);
                    else errors.Add(new(child, "clifUnknown"));
                }
                break;
            case "array" when value.ValueKind == JsonValueKind.Array:
                var size = value.GetArrayLength();
                if (size < schema.GetProperty("minItems").GetInt32() || size > schema.GetProperty("maxItems").GetInt32())
                {
                    Error("clifSize");
                    return;
                }
                var index = 0;
                foreach (var item in value.EnumerateArray())
                    Check(schema.GetProperty("items"), item, $"{path}[{index++}]", errors);
                break;
            case "string" when value.ValueKind == JsonValueKind.String:
                var text = value.GetString()!;
                if (schema.TryGetProperty("enum", out var choices))
                {
                    if (!choices.EnumerateArray().Any(s => s.ValueEquals(text))) Error("clifValue");
                    return;
                }
                var length = text.EnumerateRunes().Count();
                if (length < schema.GetProperty("minLength").GetInt32() || length > schema.GetProperty("maxLength").GetInt32() ||
                    text.Any(char.IsControl) || text.Trim() != text || !Patterns[schema.GetProperty("pattern").GetString()!].IsMatch(text))
                    Error("clifValue");
                else if (schema.TryGetProperty("format", out _) &&
                    !DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    Error("clifDate");
                break;
            default: Error("clifType"); break;
        }
    }
}
