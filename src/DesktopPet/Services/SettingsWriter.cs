using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DesktopPet.Services;

/// <summary>
/// 從選單改設定時寫回 settings.json（只改指定的欄位，其他保留）。
/// 寫完後 SettingsWatcher 會偵測到並套用，所以這裡不用另外通知視窗。
/// </summary>
public static class SettingsWriter
{
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // 中文照原樣寫，不要變成 \uXXXX
    };

    /// <summary>設定 section.key = value，例如 ("sound", "enabled", false)。</summary>
    public static void Set(string path, string section, string key, JsonNode? value)
    {
        JsonObject root = File.Exists(path)
            ? JsonNode.Parse(File.ReadAllText(path), documentOptions: ReadOptions) as JsonObject ?? new JsonObject()
            : new JsonObject();
        if (root[section] is not JsonObject obj)
        {
            obj = new JsonObject();
            root[section] = obj;
        }
        obj[key] = value;
        File.WriteAllText(path, root.ToJsonString(WriteOptions));
    }
}
