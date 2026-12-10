using System.Text.Json;
using System.Text.Json.Nodes;

namespace SteamVRTools.Core;

public class VrSettingsException : Exception
{
    public VrSettingsException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>steamvr.vrsettings の driver_pico と Beyond 用ドライバーのセクションを読み書きする。</summary>
public class VrSettingsFile
{
    private const string PicoSection = "driver_pico";
    private const string EnableKey = "enable";

    // Beyond 用のアドオンドライバー。Pico モードでは無効にし、Beyond モードでは enable キーを消す。
    // driver_BeyondSteamVR は enable 以外の値も持つので、セクション全体は作り直さない。
    private static readonly string[] BeyondSections = ["driver_BeyondEyetracking", "driver_BeyondSteamVR"];

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        IndentCharacter = '\t',
        IndentSize = 1,
    };

    // 同じキーの重複はパース時に JsonException として検出する(既定だと最初にキーを読んだときに別の例外で出る)。
    private static readonly JsonDocumentOptions ParseOptions = new() { AllowDuplicateProperties = false };

    private readonly string _path;

    public VrSettingsFile(string path) => _path = path;

    public string FilePath => _path;

    public Mode ReadMode()
    {
        var root = LoadRoot();
        if (root[PicoSection] is JsonObject section
            && section[EnableKey] is JsonValue v
            && v.TryGetValue<bool>(out var enabled)
            && !enabled)
        {
            return Mode.Beyond;
        }
        return Mode.Pico;
    }

    /// <summary>
    /// 3つのドライバーすべてが mode の状態になっているか。ReadMode は driver_pico しか見ないので、
    /// Beyond 用ドライバーだけがずれているファイルを見逃さないために、切り替え前の判定にはこちらを使う。
    /// Beyond 用ドライバーは、セクションや enable キーが無ければ有効とみなす。
    /// </summary>
    public bool IsFullyInMode(Mode mode)
    {
        var root = LoadRoot();
        var picoDisabled = IsDisabled(root, PicoSection);
        if (picoDisabled != (mode == Mode.Beyond))
        {
            return false;
        }
        foreach (var name in BeyondSections)
        {
            if (IsDisabled(root, name) != (mode == Mode.Pico))
            {
                return false;
            }
        }
        return true;
    }

    public void WriteMode(Mode mode)
    {
        var root = LoadRoot();

        if (mode == Mode.Beyond)
        {
            Disable(root, PicoSection);
            foreach (var name in BeyondSections)
            {
                ClearEnable(root, name);
            }
        }
        else
        {
            ClearEnable(root, PicoSection);
            foreach (var name in BeyondSections)
            {
                Disable(root, name);
            }
        }

        // 一時ファイルに書いてから置き換え、書き込み途中の状態を残さない。
        var tmp = _path + ".tmp";
        try
        {
            File.WriteAllText(tmp, root.ToJsonString(WriteOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* 後始末の失敗は無視 */ }
            throw;
        }
    }

    private static bool IsDisabled(JsonObject root, string name) =>
        root[name] is JsonObject section
        && section[EnableKey] is JsonValue v
        && v.TryGetValue<bool>(out var enabled)
        && !enabled;

    private static void Disable(JsonObject root, string name)
    {
        JsonObject section;
        if (!root.TryGetPropertyValue(name, out var node))
        {
            section = new JsonObject();
            root[name] = section;
        }
        else if (node is JsonObject existing)
        {
            section = existing;
        }
        else
        {
            // 壊れたファイルの値を黙って捨てないよう、オブジェクト以外なら書き換えずに止める。
            throw new VrSettingsException($"設定ファイルの {name} が JSON オブジェクトではないため、書き換えません。");
        }
        section[EnableKey] = false;
    }

    /// <summary>enable キーを消す。他の値が残らなければセクションごと消す。</summary>
    private static void ClearEnable(JsonObject root, string name)
    {
        if (root[name] is JsonObject section)
        {
            section.Remove(EnableKey);
            if (section.Count == 0)
            {
                root.Remove(name);
            }
        }
    }

    private JsonObject LoadRoot()
    {
        string text;
        try
        {
            text = File.ReadAllText(_path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new VrSettingsException($"設定ファイルを読めません: {e.Message}", e);
        }

        try
        {
            return JsonNode.Parse(text, documentOptions: ParseOptions) as JsonObject
                ?? throw new VrSettingsException("設定ファイルの形式が不正です(JSON オブジェクトではありません)。");
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            // 同じキーの重複は ArgumentException で届くので、まとめて設定ファイルの不正として扱う。
            throw new VrSettingsException("設定ファイルの JSON が不正です。", e);
        }
    }
}
