namespace SteamVRTools.App;

/// <summary>現在のモード表示、2つの切り替えボタン、トラッキング計測を開くボタンを持つウィンドウ。処理そのものは持たない。</summary>
public class MainForm : Form
{
    private readonly Label _status = new() { AutoSize = true, Font = new Font("Segoe UI", 12f, FontStyle.Bold) };
    private readonly NoFocusButton _pico = new() { Text = "Pico モード", Width = 140, Height = 40 };
    private readonly NoFocusButton _beyond = new() { Text = "Beyond モード", Width = 140, Height = 40 };
    private readonly NoFocusButton _tracking = new() { Text = "トラッキング計測を開く", Width = 300, Height = 36 };
    private readonly NoFocusButton _credits = new() { Text = "クレジット", Width = 300, Height = 32 };

    public event Action? PicoRequested;
    public event Action? BeyondRequested;
    public event Action? TrackingRequested;
    public event Action? CreditsRequested;

    public MainForm()
    {
        Text = "SteamVR Tools";
        Icon = AppIcon.Load();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(340, 236);

        _status.Location = new Point(20, 20);
        _pico.Location = new Point(20, 80);
        _beyond.Location = new Point(180, 80);
        _tracking.Location = new Point(20, 140);
        _credits.Location = new Point(20, 186);
        _pico.Click += (_, _) => PicoRequested?.Invoke();
        _beyond.Click += (_, _) => BeyondRequested?.Invoke();
        _tracking.Click += (_, _) => TrackingRequested?.Invoke();
        _credits.Click += (_, _) => CreditsRequested?.Invoke();
        Controls.AddRange(new Control[] { _status, _pico, _beyond, _tracking, _credits });
    }

    public void SetStatus(string text) => _status.Text = text;

    public void SetBusy(bool busy)
    {
        _pico.Enabled = !busy;
        _beyond.Enabled = !busy;
    }
}

/// <summary>キーボードフォーカスを受け取らないボタン。開いた直後の青い枠や、Enter での誤操作を防ぐ。マウス操作は通常どおり。</summary>
internal sealed class NoFocusButton : Button
{
    public NoFocusButton()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
    }
}
