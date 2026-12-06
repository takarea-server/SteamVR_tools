namespace SteamVRTools.App;

/// <summary>現在のモード表示、2つの切り替えボタン、トラッキング計測を開くボタンを持つウィンドウ。処理そのものは持たない。</summary>
public class MainForm : Form
{
    private readonly Label _status = new() { AutoSize = true, Font = new Font("Segoe UI", 12f, FontStyle.Bold) };
    private readonly NoFocusButton _pico = new() { Text = "Pico モード", Width = 140, Height = 40 };
    private readonly NoFocusButton _lighthouse = new() { Text = "Lighthouse モード", Width = 140, Height = 40 };
    private readonly NoFocusButton _tracking = new() { Text = "トラッキング計測を開く", Width = 300, Height = 36 };

    public event Action? PicoRequested;
    public event Action? LighthouseRequested;
    public event Action? TrackingRequested;

    public MainForm()
    {
        Text = "SteamVR Tools";
        Icon = AppIcon.Load();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(340, 200);

        _status.Location = new Point(20, 20);
        _pico.Location = new Point(20, 80);
        _lighthouse.Location = new Point(180, 80);
        _tracking.Location = new Point(20, 140);
        _pico.Click += (_, _) => PicoRequested?.Invoke();
        _lighthouse.Click += (_, _) => LighthouseRequested?.Invoke();
        _tracking.Click += (_, _) => TrackingRequested?.Invoke();
        Controls.AddRange(new Control[] { _status, _pico, _lighthouse, _tracking });
    }

    public void SetStatus(string text) => _status.Text = text;

    public void SetBusy(bool busy)
    {
        _pico.Enabled = !busy;
        _lighthouse.Enabled = !busy;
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
