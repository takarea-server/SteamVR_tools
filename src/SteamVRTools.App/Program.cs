namespace SteamVRTools.App;

static class Program
{
    [STAThread]
    static void Main()
    {
        // 多重起動を防ぐ。2つ目は何もせず終了する。
        using var mutex = new Mutex(true, @"Local\SteamVRTools.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            return;
        }

        // 画面の処理で想定外の例外が出ても、常駐アプリごと落ちないようにする。
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show($"予期しないエラーが発生しました。\n{e.Exception.Message}", "SteamVR Tools",
                MessageBoxButtons.OK, MessageBoxIcon.Error);

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
