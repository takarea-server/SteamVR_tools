using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Numerics;
using SteamVRTools.Core.Tracking;

namespace SteamVRTools.Tracking;

/// <summary>
/// トラッキング計測ウィンドウ。歩いた軌跡・途切れた場所・ベースステーションを 3D で描く。
/// 閉じると記録も OpenVR への接続も破棄する(常駐ソフトを重くしないため)。
/// 記録の開始・停止はこのウィンドウからだけ行う。
/// </summary>
public sealed class MeasurementForm : Form
{
    private const int ReconnectIntervalMs = 2000;

    private static readonly Color[] Palette =
    [
        Color.FromArgb(0x1f, 0x77, 0xb4), Color.FromArgb(0xff, 0x7f, 0x0e), Color.FromArgb(0x94, 0x67, 0xbd),
        Color.FromArgb(0x17, 0xbe, 0xcf), Color.FromArgb(0xe3, 0x77, 0xc2), Color.FromArgb(0x8c, 0x56, 0x4b),
    ];

    private readonly TrackerReader _reader = new();
    private readonly TrackingRecorder _recorder = new() { MinPointDistance = 0.01f };
    private readonly OrbitCamera _camera = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan? _lastConnectAttempt;

    /// <summary>最新の読み取り結果(記録していなくても今の位置を表示する)。</summary>
    private IReadOnlyList<DeviceSnapshot> _latest = [];
    private PlayArea _playArea = PlayArea.None;
    private readonly Dictionary<string, Color> _colors = [];
    private readonly Dictionary<string, string> _labels = [];

    /// <summary>比較のために読み込んだ記録。ファイルごとに1色で、点線で重ねて描く。</summary>
    private readonly List<Overlay> _overlays = [];

    private static readonly Color[] OverlayPalette =
    [
        Color.FromArgb(0x2c, 0xa0, 0x2c), Color.FromArgb(0xbc, 0xbd, 0x22), Color.FromArgb(0x7f, 0x7f, 0x7f),
        Color.FromArgb(0x6b, 0x4c, 0x9a), Color.FromArgb(0xd6, 0x27, 0x28),
    ];

    private readonly Button _startStop = new() { Text = "記録開始", Dock = DockStyle.Top, Height = 40 };
    private readonly Button _reset = new() { Text = "リセット", Dock = DockStyle.Top, Height = 32 };
    private readonly Button _save = new() { Text = "保存...", Width = 108, Height = 30 };
    private readonly Button _load = new() { Text = "比較を読込...", Width = 108, Height = 30 };
    private readonly Button _clearOverlays = new() { Text = "比較を消す", Width = 108, Height = 30, Enabled = false };
    private readonly CheckBox _allDevices = new() { Text = "全部の機器を記録", Checked = true, Dock = DockStyle.Top, Height = 28 };
    private readonly CheckedListBox _devices = new() { Dock = DockStyle.Top, Height = 110, CheckOnClick = true, Enabled = false, IntegralHeight = false };
    private readonly Label _status = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
    private readonly ViewPanel _view = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private Point? _dragFrom;

    public MeasurementForm()
    {
        Text = "トラッキング計測 (SteamVR Tools)";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1100, 700);
        Font = new Font("Yu Gothic UI", 10f);

        var viewButtons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 4, 0, 0) };
        viewButtons.Controls.Add(ViewButton("斜め", () => { _camera.Yaw = 0.5f; _camera.Rotate(0, 0.6f - _camera.Pitch); }));
        viewButtons.Controls.Add(ViewButton("真上", _camera.SetTopView));
        viewButtons.Controls.Add(ViewButton("真横", _camera.SetSideView));

        var side = new Panel { Dock = DockStyle.Left, Width = 250, Padding = new Padding(8) };
        // Dock=Top は後に追加したものほど上に並ぶ。
        side.Controls.Add(_status);
        side.Controls.Add(viewButtons);
        side.Controls.Add(new Label { Text = "視点(右ドラッグで回転、ホイールで拡大縮小)", Dock = DockStyle.Top, Height = 24 });
        side.Controls.Add(_devices);
        side.Controls.Add(_allDevices);
        var files = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 76, Padding = new Padding(0, 6, 0, 0) };
        files.Controls.AddRange([_save, _load, _clearOverlays]);
        side.Controls.Add(files);
        side.Controls.Add(_reset);
        side.Controls.Add(new Label { Dock = DockStyle.Top, Height = 6 });
        side.Controls.Add(_startStop);

        Controls.Add(_view);
        Controls.Add(side);

        _startStop.Click += (_, _) => ToggleRecording();
        _reset.Click += (_, _) => ConfirmReset();
        _save.Click += (_, _) => SaveWithDialog();
        _load.Click += (_, _) => LoadOverlays();
        _clearOverlays.Click += (_, _) => { _overlays.Clear(); _clearOverlays.Enabled = false; };
        FormClosing += (_, e) => e.Cancel = !ConfirmDiscard();
        _allDevices.CheckedChanged += (_, _) => { _devices.Enabled = !_allDevices.Checked; ApplySelection(); };
        _devices.ItemCheck += (_, _) => BeginInvoke(ApplySelection);

        _view.Paint += (_, e) => Draw(e.Graphics);
        _view.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right) _dragFrom = e.Location; };
        _view.MouseUp += (_, _) => _dragFrom = null;
        _view.MouseMove += (_, e) =>
        {
            if (_dragFrom is not { } from) return;
            // 右へドラッグすると図も右へ回るよう、横方向は符号を反転する。
            _camera.Rotate(-(e.X - from.X) * 0.01f, (e.Y - from.Y) * 0.01f);
            _dragFrom = e.Location;
        };
        _view.MouseWheel += (_, e) => _camera.Zoom(e.Delta > 0 ? 0.9f : 1.1f);

        _timer.Tick += (_, _) => Tick();
        Shown += (_, _) => _timer.Start();
        FormClosed += (_, _) => { _timer.Stop(); _reader.Dispose(); };
    }

    /// <summary>保存ダイアログを出して CSV に保存する。保存できたら true。</summary>
    private bool SaveWithDialog()
    {
        if (_recorder.Log.Count == 0)
        {
            MessageBox.Show(this, "保存する記録がありません。", Text);
            return false;
        }
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"tracking-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        try
        {
            TrackingCsv.Save(_recorder, dialog.FileName);
            _recorder.MarkSaved();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"保存できませんでした。\n{e.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void LoadOverlays()
    {
        using var dialog = new OpenFileDialog { Filter = "CSV ファイル (*.csv)|*.csv", Multiselect = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        foreach (var path in dialog.FileNames)
        {
            try
            {
                var rec = TrackingCsv.Load(path, _recorder.MinPointDistance);
                _overlays.Add(new Overlay(Path.GetFileNameWithoutExtension(path), rec, OverlayPalette[_overlays.Count % OverlayPalette.Length]));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
            {
                MessageBox.Show(this, $"{Path.GetFileName(path)} を読み込めませんでした。\n{e.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        _clearOverlays.Enabled = _overlays.Count > 0;
    }

    /// <summary>未保存の記録があれば、閉じる前に保存するか聞く。閉じてよければ true。</summary>
    private bool ConfirmDiscard()
    {
        if (!_recorder.HasUnsavedData) return true;
        var answer = MessageBox.Show(this, "保存していない記録があります。閉じる前に保存しますか?\n(閉じると記録は消えます)", Text,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return answer switch
        {
            DialogResult.Yes => SaveWithDialog(),
            DialogResult.No => true,
            _ => false,
        };
    }

    private static Button ViewButton(string text, Action onClick)
    {
        var b = new Button { Text = text, Width = 70, Height = 30 };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void ToggleRecording()
    {
        if (_recorder.IsRecording)
        {
            _recorder.Stop();
        }
        else
        {
            _recorder.Start();
        }
        _startStop.Text = _recorder.IsRecording ? "記録停止" : "記録開始";
    }

    private void ConfirmReset()
    {
        if (_recorder.Tracks.Count == 0) return;
        var answer = MessageBox.Show(this, "記録した軌跡をすべて消します。よろしいですか?", Text,
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer == DialogResult.OK)
        {
            _recorder.Reset();
        }
    }

    private void ApplySelection()
    {
        if (_allDevices.Checked)
        {
            _recorder.SelectAll();
            return;
        }
        _recorder.SelectDevices(_devices.CheckedItems.Cast<DeviceItem>().Select(d => d.Serial));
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
                _latest = [];
                UpdateStatus();
                _view.Invalidate();
                return;
            }
        }

        var devices = _reader.Read();
        _latest = devices ?? [];
        if (devices is not null)
        {
            if (_reader.PlayAreaChanged)
            {
                _playArea = _reader.ReadPlayArea();
            }
            var now = _clock.Elapsed;
            _recorder.Add(devices.Select(d => d.ToSample(now)));
            RegisterDevices(devices);
        }

        UpdateStatus();
        _view.Invalidate();
    }

    /// <summary>初めて見た機器に色と表示名を割り当て、記録対象の一覧に加える。</summary>
    private void RegisterDevices(IReadOnlyList<DeviceSnapshot> devices)
    {
        foreach (var d in devices)
        {
            if (d.Kind == DeviceKind.BaseStation) continue;
            var serial = d.ToSample(TimeSpan.Zero).Serial;
            if (_colors.ContainsKey(serial)) continue;

            _colors[serial] = Palette[_colors.Count % Palette.Length];
            _labels[serial] = $"{KindName(d.Kind)} {d.Model}".Trim();
            _devices.Items.Add(new DeviceItem(serial, _labels[serial]), true);
        }
    }

    private void UpdateStatus()
    {
        var lines = new List<string>();
        if (!_reader.IsConnected)
        {
            lines.Add($"{_reader.LastError}");
            lines.Add($"{ReconnectIntervalMs / 1000} 秒ごとに再接続します");
        }
        else
        {
            lines.Add(_recorder.IsRecording ? "● 記録中" : "停止中");
        }

        if (_reader.IsConnected)
        {
            lines.Add(_playArea.IsEmpty ? "プレイエリア: 取得できません(範囲は自動)" : "プレイエリア: 青線で表示");
        }

        lines.Add("");
        lines.Add($"OK 率(全体): {Percent(_recorder.OkRate)}");
        foreach (var t in _recorder.Tracks)
        {
            lines.Add($"  {LabelOf(t.Serial)}: {Percent(t.OkRate)} / 途切れ {t.Dropouts.Count} 回");
        }
        if (_overlays.Count > 0)
        {
            lines.Add("");
            lines.Add("比較(点線):");
            foreach (var o in _overlays)
            {
                var drops = o.Recorder.Tracks.Sum(t => t.Dropouts.Count);
                lines.Add($"  {o.Name}: {Percent(o.Recorder.OkRate)} / 途切れ {drops} 回");
            }
        }
        lines.Add("");
        lines.Add("線: 機器ごとの軌跡  ×: 途切れた場所");
        lines.Add("青線: プレイエリアの境界  青点線: 中の長方形");
        lines.Add("○: いまの位置 (NG の機器は左上に赤字)");

        var text = string.Join(Environment.NewLine, lines);
        if (_status.Text != text) _status.Text = text;
    }

    private void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = _view.ClientSize.Width, h = _view.ClientSize.Height;
        if (w < 10 || h < 10) return;

        PointF? P(Vec3 v) => _camera.Project(v, w, h) is { } p ? new PointF(p.X, p.Y) : null;

        DrawFloor(g, P);

        foreach (var bs in _recorder.BaseStations)
        {
            DrawBaseStation(g, P, bs);
        }

        foreach (var overlay in _overlays)
        {
            using var pen = new Pen(Color.FromArgb(170, overlay.Color), 1.5f) { DashStyle = DashStyle.Dash };
            using var cross = new Pen(overlay.Color, 2f);
            foreach (var track in overlay.Recorder.Tracks)
            {
                foreach (var segment in track.Segments)
                {
                    var pts = segment.Select(p => P(p.Position)).OfType<PointF>().ToArray();
                    if (pts.Length >= 2) g.DrawLines(pen, pts);
                }
                foreach (var d in track.Dropouts)
                {
                    if (P(d.Position) is { } c)
                    {
                        g.DrawLine(cross, c.X - 5, c.Y - 5, c.X + 5, c.Y + 5);
                        g.DrawLine(cross, c.X - 5, c.Y + 5, c.X + 5, c.Y - 5);
                    }
                }
            }
        }

        foreach (var track in _recorder.Tracks)
        {
            using var pen = new Pen(ColorOf(track.Serial), 2f);
            foreach (var segment in track.Segments)
            {
                var pts = segment.Select(p => P(p.Position)).OfType<PointF>().ToArray();
                if (pts.Length >= 2) g.DrawLines(pen, pts);
            }
            using var cross = new Pen(Color.Red, 2.5f);
            foreach (var d in track.Dropouts)
            {
                if (P(d.Position) is { } c)
                {
                    g.DrawLine(cross, c.X - 6, c.Y - 6, c.X + 6, c.Y + 6);
                    g.DrawLine(cross, c.X - 6, c.Y + 6, c.X + 6, c.Y - 6);
                }
            }
        }

        // 今の位置。NG の間の座標は信用できないので描かない。
        foreach (var d in _latest)
        {
            if (d.Kind == DeviceKind.BaseStation || !d.Ok) continue;
            var serial = d.ToSample(TimeSpan.Zero).Serial;
            var floor = P(d.Position with { Y = 0 });
            if (P(d.Position) is not { } c) continue;
            if (floor is { } f)
            {
                using var shadow = new Pen(Color.FromArgb(90, Color.Gray), 1f) { DashStyle = DashStyle.Dash };
                g.DrawLine(shadow, c, f);
                using var shadowBrush = new SolidBrush(Color.FromArgb(60, Color.Gray));
                g.FillEllipse(shadowBrush, f.X - 4, f.Y - 2, 8, 4);
            }
            using var brush = new SolidBrush(ColorOf(serial));
            g.FillEllipse(brush, c.X - 6, c.Y - 6, 12, 12);
            using var ring = new Pen(Color.Green, 2f);
            g.DrawEllipse(ring, c.X - 7, c.Y - 7, 14, 14);
        }

        // 今 NG の機器は名前を赤で出す(位置は最後に正常だった場所に × が付く)。
        var ng = _latest.Where(d => d.Kind != DeviceKind.BaseStation && !d.Ok)
            .Select(d => LabelOf(d.ToSample(TimeSpan.Zero).Serial)).ToList();
        if (ng.Count > 0)
        {
            using var red = new SolidBrush(Color.Red);
            g.DrawString("NG: " + string.Join(", ", ng), Font, red, 8, 8);
        }
    }

    private void DrawFloor(Graphics g, Func<Vec3, PointF?> P)
    {
        // 記録・ベースステーションが収まる範囲に、0.5 m 間隔のマス目を描く(最低 ±2 m)。
        var xs = new List<float> { -2, 2 };
        var zs = new List<float> { -2, 2 };
        foreach (var bs in _recorder.BaseStations) { xs.Add(bs.Position.X); zs.Add(bs.Position.Z); }
        foreach (var v in _playArea.Boundary.Concat(_playArea.Rect)) { xs.Add(v.X); zs.Add(v.Z); }
        foreach (var t in _recorder.Tracks.Concat(_overlays.SelectMany(o => o.Recorder.Tracks)))
            foreach (var s in t.Segments)
                foreach (var p in s) { xs.Add(p.Position.X); zs.Add(p.Position.Z); }

        float minX = MathF.Floor(xs.Min()), maxX = MathF.Ceiling(xs.Max());
        float minZ = MathF.Floor(zs.Min()), maxZ = MathF.Ceiling(zs.Max());

        using var minor = new Pen(Color.FromArgb(225, 225, 225), 1f);
        using var major = new Pen(Color.FromArgb(185, 185, 185), 1f);
        for (float x = minX; x <= maxX + 0.001f; x += 0.5f)
        {
            Line(g, MathF.Abs(x % 1) < 0.01f ? major : minor, P(new Vec3(x, 0, minZ)), P(new Vec3(x, 0, maxZ)));
        }
        for (float z = minZ; z <= maxZ + 0.001f; z += 0.5f)
        {
            Line(g, MathF.Abs(z % 1) < 0.01f ? major : minor, P(new Vec3(minX, 0, z)), P(new Vec3(maxX, 0, z)));
        }

        // プレイエリア: 境界線(シャペロン)を青の実線、中の長方形を青の点線で描く。
        using var boundaryPen = new Pen(Color.RoyalBlue, 2f);
        DrawLoop(g, boundaryPen, _playArea.Boundary, P);
        using var rectPen = new Pen(Color.FromArgb(150, Color.RoyalBlue), 1.5f) { DashStyle = DashStyle.Dash };
        DrawLoop(g, rectPen, _playArea.Rect, P);

        // 原点に小さな軸(X 赤、Z 青)を描き、向きを分かるようにする。
        using var axisX = new Pen(Color.IndianRed, 2f);
        using var axisZ = new Pen(Color.SteelBlue, 2f);
        Line(g, axisX, P(Vec3.Zero), P(new Vec3(0.3f, 0, 0)));
        Line(g, axisZ, P(Vec3.Zero), P(new Vec3(0, 0, 0.3f)));
    }

    private void DrawBaseStation(Graphics g, Func<Vec3, PointF?> P, BaseStationPose bs)
    {
        if (P(bs.Position) is not { } c) return;
        var tip = bs.Position with
        {
            X = bs.Position.X + bs.Forward.X * 0.6f,
            Y = bs.Position.Y + bs.Forward.Y * 0.6f,
            Z = bs.Position.Z + bs.Forward.Z * 0.6f,
        };
        using var pen = new Pen(Color.DimGray, 2f) { EndCap = LineCap.ArrowAnchor };
        Line(g, pen, c, P(tip));
        using var dash = new Pen(Color.FromArgb(120, Color.DimGray), 1f) { DashStyle = DashStyle.Dot };
        Line(g, dash, c, P(bs.Position with { Y = 0 }));
        g.FillRectangle(Brushes.DimGray, c.X - 7, c.Y - 5, 14, 10);
        var name = bs.Serial.Length > 4 ? bs.Serial[^4..] : bs.Serial;
        g.DrawString(name, Font, Brushes.DimGray, c.X + 9, c.Y - 8);
    }

    private static void DrawLoop(Graphics g, Pen pen, IReadOnlyList<Vec3> points, Func<Vec3, PointF?> P)
    {
        for (int i = 0; i < points.Count && points.Count >= 2; i++)
        {
            Line(g, pen, P(points[i]), P(points[(i + 1) % points.Count]));
        }
    }

    private static void Line(Graphics g, Pen pen, PointF? a, PointF? b)
    {
        if (a is { } p && b is { } q) g.DrawLine(pen, p, q);
    }

    private Color ColorOf(string serial) => _colors.TryGetValue(serial, out var c) ? c : Color.Gray;
    private string LabelOf(string serial) => _labels.TryGetValue(serial, out var l) ? l : serial;
    private static string Percent(double? rate) => rate is { } r ? $"{r * 100:0.0}%" : "—";

    private static string KindName(DeviceKind k) => k switch
    {
        DeviceKind.Hmd => "HMD",
        DeviceKind.Controller => "コントローラー",
        DeviceKind.Tracker => "トラッカー",
        _ => "機器",
    };

    private sealed record Overlay(string Name, TrackingRecorder Recorder, Color Color);

    private sealed record DeviceItem(string Serial, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>ちらつかないよう二重バッファにした描画面。</summary>
    private sealed class ViewPanel : Panel
    {
        public ViewPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
    }
}
