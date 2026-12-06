using System.Diagnostics;
using Valve.VR;

namespace SteamVRTools.Tracking;

/// <summary>
/// 全機器の位置と追跡状態を一覧表示し続ける確認用ウィンドウ。
/// 「OK/NG」が切り替わってからの経過時間を出すので、遮蔽して NG になるまでの時間も測れる。
/// </summary>
public sealed class TrackingCheckForm : Form
{
    private const int ReconnectIntervalMs = 2000;

    private readonly TrackerReader _reader = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>機器ごとに、最後に OK/NG が切り替わった時刻と、その時点の OK/NG。</summary>
    private readonly Dictionary<uint, (bool Ok, TimeSpan Since)> _lastChange = new();
    private TimeSpan? _lastConnectAttempt;

    public TrackingCheckForm()
    {
        Text = "トラッキング確認 (SteamVR Tools)";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1000, 360);
        Font = new Font("Yu Gothic UI", 10f);

        foreach (var (name, width) in new[]
        {
            ("#", 40), ("種類", 110), ("モデル", 190), ("シリアル", 130), ("判定", 60),
            ("追跡状態", 170), ("X (m)", 75), ("Y 高さ (m)", 85), ("Z (m)", 75), ("判定の継続 (秒)", 110),
        })
        {
            _list.Columns.Add(name, width);
        }

        Controls.Add(_list);
        Controls.Add(_status);

        _timer.Tick += (_, _) => Tick();
        Shown += (_, _) => { Tick(); _timer.Start(); };
        FormClosed += (_, _) => { _timer.Stop(); _reader.Dispose(); };
    }

    private void Tick()
    {
        if (!_reader.IsConnected)
        {
            if (_lastConnectAttempt is { } last && _clock.Elapsed - last < TimeSpan.FromMilliseconds(ReconnectIntervalMs))
            {
                return;
            }
            _lastConnectAttempt = _clock.Elapsed;
            if (!_reader.TryConnect())
            {
                ShowDisconnected();
                return;
            }
        }

        var devices = _reader.Read();
        if (devices is null)
        {
            ShowDisconnected();
            return;
        }

        _status.Text = $"接続中 — 機器 {devices.Count} 台 (座標は立位の原点基準。Y が高さ)";
        _status.ForeColor = SystemColors.ControlText;

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var d in devices)
        {
            var ok = IsOk(d);
            var since = UpdateLastChange(d.Index, ok);

            var item = new ListViewItem(d.Index.ToString());
            item.SubItems.Add(ClassName(d.DeviceClass));
            item.SubItems.Add(d.Model);
            item.SubItems.Add(d.Serial);
            item.SubItems.Add(ok ? "OK" : "NG");
            item.SubItems.Add(d.Connected ? d.Result.ToString().Replace("TrackingResult_", "") : "未接続");
            // NG の間の座標は信用できない(中心に飛ぶことがある)ので、参考として括弧付きで出す。
            item.SubItems.Add(Coord(d.X, d.PoseValid));
            item.SubItems.Add(Coord(d.Y, d.PoseValid));
            item.SubItems.Add(Coord(d.Z, d.PoseValid));
            item.SubItems.Add(since.TotalSeconds.ToString("0.0"));
            item.UseItemStyleForSubItems = false;
            item.SubItems[4].ForeColor = ok ? Color.Green : Color.Red;
            _list.Items.Add(item);
        }
        _list.EndUpdate();
    }

    /// <summary>接続済みで、姿勢が有効で、追跡状態が Running_OK のものだけを OK とする。</summary>
    private static bool IsOk(DeviceSnapshot d) =>
        d.Connected && d.PoseValid && d.Result == ETrackingResult.Running_OK;

    private TimeSpan UpdateLastChange(uint index, bool ok)
    {
        var now = _clock.Elapsed;
        if (!_lastChange.TryGetValue(index, out var last) || last.Ok != ok)
        {
            _lastChange[index] = (ok, now);
            return TimeSpan.Zero;
        }
        return now - last.Since;
    }

    private void ShowDisconnected()
    {
        _status.Text = $"{_reader.LastError} — {ReconnectIntervalMs / 1000} 秒ごとに再接続を試みます";
        _status.ForeColor = Color.DarkOrange;
        _list.Items.Clear();
        _lastChange.Clear();
    }

    private static string Coord(float v, bool valid) => valid ? v.ToString("0.000") : $"({v:0.000})";

    private static string ClassName(ETrackedDeviceClass c) => c switch
    {
        ETrackedDeviceClass.HMD => "HMD",
        ETrackedDeviceClass.Controller => "コントローラー",
        ETrackedDeviceClass.GenericTracker => "トラッカー",
        ETrackedDeviceClass.TrackingReference => "ベースステーション",
        _ => c.ToString(),
    };
}
