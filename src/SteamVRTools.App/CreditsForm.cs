namespace SteamVRTools.App;

/// <summary>クレジット表記のウィンドウ。作者、使用しているサードパーティ製品のライセンス全文を表示する。</summary>
public class CreditsForm : Form
{
    private const string ProjectUrl = "https://github.com/takarea-server/SteamVR_tools";

    public CreditsForm()
    {
        Text = "クレジット";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 480);
        Font = new Font("Segoe UI", 9f);

        var header = new Label
        {
            Text = "SteamVR Tools\nCopyright (c) 2026 takarea-server (MIT License)",
            AutoSize = true,
            Location = new Point(16, 14),
        };

        var link = new LinkLabel
        {
            Text = ProjectUrl,
            AutoSize = true,
            Location = new Point(16, 56),
        };
        link.LinkClicked += (_, _) => OpenUrl(ProjectUrl);

        var notices = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Location = new Point(16, 84),
            Size = new Size(528, 330),
            Text = LoadNotices(),
            BackColor = SystemColors.Window,
        };

        var close = new Button { Text = "閉じる", Size = new Size(100, 32), Location = new Point(444, 428) };
        close.Click += (_, _) => Close();
        AcceptButton = close;
        CancelButton = close;

        Controls.AddRange(new Control[] { header, link, notices, close });
    }

    private static string LoadNotices()
    {
        using var stream = typeof(CreditsForm).Assembly.GetManifestResourceStream("THIRD_PARTY_NOTICES.txt");
        if (stream is null)
        {
            return "THIRD_PARTY_NOTICES.txt を読み込めませんでした。";
        }
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }

    private static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(url, "SteamVR Tools");
        }
    }
}
