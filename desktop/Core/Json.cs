using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DonDia;

/// <summary>Lenient readers for the CLI's JSON: a missing or mistyped field reads as empty or zero.</summary>
internal static class Json
{
    public static string Str(this JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    // TryGetInt64/TryGetDouble throw on a non-number, so check the kind first.
    public static long Long(this JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0L;

    public static double Double(this JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n : 0d;

    public static bool IsTrue(this JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>
    /// PowerShell's ConvertTo-Json writes a one-item array as a bare object; treat both as a list.
    /// </summary>
    public static List<JsonElement> AsList(this JsonElement el) =>
        el.ValueKind == JsonValueKind.Array ? el.EnumerateArray().ToList() : new List<JsonElement> { el };

    /// <summary>The array under <paramref name="prop"/>, or nothing when absent or not an array.</summary>
    public static IEnumerable<JsonElement> ArrayOf(this JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();

    /// <summary>The object under <paramref name="prop"/>, if present.</summary>
    public static bool TryObject(this JsonElement el, string prop, out JsonElement value) =>
        el.TryGetProperty(prop, out value) && value.ValueKind == JsonValueKind.Object;
}

internal static class Format
{
    public static string Bytes(long bytes)
    {
        if (bytes >= 1073741824L) return $"{bytes / 1073741824d:N2} GB";
        if (bytes >= 1048576L) return $"{bytes / 1048576d:N1} MB";
        if (bytes >= 1024L) return $"{bytes / 1024d:N0} KB";
        return $"{bytes} B";
    }

    public static string DriveBytes(long bytes)
    {
        const double GB = 1073741824d;
        if (bytes >= 10L * 1073741824L) return $"{bytes / GB:N0} GB";
        return Bytes(bytes);
    }
}
