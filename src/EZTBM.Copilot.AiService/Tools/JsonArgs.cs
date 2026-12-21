using System;
using Newtonsoft.Json.Linq;

namespace EZTBM.Copilot.AiService.Tools
{

/// <summary>
/// Small helpers for reading optional/required business args out of the LLM's JSON payload.
/// Uses Newtonsoft.Json's JObject/JToken (not System.Text.Json's JObject, which doesn't
/// exist before .NET Core 3.0) -- see ASSUMPTIONS.md for the .NET Core 2.0 migration notes.
/// </summary>
public static class JsonArgs
{
    public static JObject ParseSchema(string json) =>
        JObject.Parse(json);

    public static string GetOptionalString(this JObject args, string name)
    {
        if (args == null) return null;
        if (!args.TryGetValue(name, out var prop)) return null;
        if (prop.Type != JTokenType.String) return null;
        var value = prop.Value<string>();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public static int? GetOptionalInt(this JObject args, string name)
    {
        if (args == null) return null;
        if (!args.TryGetValue(name, out var prop)) return null;
        if (prop.Type == JTokenType.Integer || prop.Type == JTokenType.Float) return prop.Value<int>();
        if (prop.Type == JTokenType.String && int.TryParse(prop.Value<string>(), out var s)) return s;
        return null;
    }

    public static int GetRequiredInt(this JObject args, string name) =>
        GetOptionalInt(args, name) ?? throw new ArgumentException($"Missing required argument '{name}'.");

    public static int GetOptionalIntOrDefault(this JObject args, string name, int fallback) =>
        GetOptionalInt(args, name) ?? fallback;

    public static decimal? GetOptionalDecimal(this JObject args, string name)
    {
        if (args == null) return null;
        if (!args.TryGetValue(name, out var prop)) return null;
        if (prop.Type == JTokenType.Integer || prop.Type == JTokenType.Float) return prop.Value<decimal>();
        if (prop.Type == JTokenType.String && decimal.TryParse(prop.Value<string>(), out var s)) return s;
        return null;
    }
}
}
