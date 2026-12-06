namespace SteamVRTools.App;

/// <summary>埋め込んだ app.ico を読み込む。</summary>
internal static class AppIcon
{
    /// <summary>指定したサイズに近い画像を選んで返す。省略時はウィンドウ用の既定サイズ。</summary>
    public static Icon Load(Size? size = null)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
        if (stream is null)
        {
            return SystemIcons.Application;
        }
        return size is { } s ? new Icon(stream, s) : new Icon(stream);
    }
}
