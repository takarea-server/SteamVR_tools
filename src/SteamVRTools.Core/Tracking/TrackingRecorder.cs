namespace SteamVRTools.Core.Tracking;

/// <summary>
/// 読み取り結果を受け取り、機器ごとの軌跡・途切れた場所・OK率を貯める。
/// 停止しても記録は残り、Reset するまで消えない。再開すると同じ軌跡に描き足す。
/// </summary>
public sealed class TrackingRecorder
{
    private readonly Dictionary<string, DeviceTrack> _tracks = [];
    private readonly Dictionary<string, BaseStationPose> _baseStations = [];
    private readonly List<RecordedEvent> _log = [];
    private HashSet<string>? _selected;

    /// <summary>ログの上限(件数)。機器5台を約64回/秒で記録して8時間ほど。超えたら記録を止める。</summary>
    public const int DefaultMaxLogEntries = 10_000_000;

    public bool IsRecording { get; private set; }

    /// <summary>CSV 保存用の生ログを持つか。比較用に読み込んだ記録では不要なので false にする。</summary>
    public bool KeepLog { get; init; } = true;

    public int MaxLogEntries { get; init; } = DefaultMaxLogEntries;

    /// <summary>ログが上限に達して、記録を自動で止めたか。</summary>
    public bool IsLogFull { get; private set; }

    /// <summary>軌跡や途切れが変わるたびに増える番号(描画の更新判定に使う)。</summary>
    public long Version { get; private set; }

    /// <summary>軌跡の点が収まる床面の範囲。点がなければ null。</summary>
    public FloorBounds? Bounds { get; private set; }

    /// <summary>軌跡に加える点どうしの最小距離(メートル)。これより近い点は描画用には捨てる。</summary>
    public float MinPointDistance { get; init; }

    /// <summary>最後に保存してから記録が増えたか。</summary>
    public bool HasUnsavedData { get; private set; }

    public IReadOnlyCollection<DeviceTrack> Tracks => _tracks.Values;
    public IReadOnlyCollection<BaseStationPose> BaseStations => _baseStations.Values;

    /// <summary>記録した順の生のサンプルと停止の印。CSV 保存に使う。</summary>
    public IReadOnlyList<RecordedEvent> Log => _log;

    /// <summary>記録中の全機器を合わせた OK 率。サンプルがなければ null。</summary>
    public double? OkRate
    {
        get
        {
            var total = _tracks.Values.Sum(t => t.TotalSamples);
            return total == 0 ? null : (double)_tracks.Values.Sum(t => t.OkSamples) / total;
        }
    }

    public void Start() => IsRecording = true;

    public void Stop()
    {
        if (IsRecording && _log.Count > 0 && !_log[^1].IsStop)
        {
            _log.Add(RecordedEvent.StopAt(_log[^1].Time));
        }
        IsRecording = false;
        BreakSegments();
    }

    /// <summary>
    /// 次の OK から新しい区間を始める。停止のほか、SteamVR との接続が切れたときにも呼び、
    /// 切断前と再接続後の点を線でつながないようにする。
    /// </summary>
    public void BreakSegments()
    {
        foreach (var track in _tracks.Values)
        {
            track.BreakSegment();
        }
    }

    public void Reset()
    {
        _tracks.Clear();
        _log.Clear();
        _log.TrimExcess();
        HasUnsavedData = false;
        IsLogFull = false;
        Bounds = null;
        Version++;
    }

    public void MarkSaved() => HasUnsavedData = false;

    /// <summary>指定したシリアルの機器だけを記録する。</summary>
    public void SelectDevices(IEnumerable<string> serials) => _selected = [.. serials];

    /// <summary>すべての機器を記録する(既定)。</summary>
    public void SelectAll() => _selected = null;

    /// <summary>1回分の読み取り結果を渡す。ベースステーションは記録中でなくても位置を更新する。</summary>
    public void Add(IEnumerable<TrackingSample> samples)
    {
        foreach (var s in samples)
        {
            if (s.Kind == DeviceKind.BaseStation)
            {
                if (s.Ok)
                {
                    _baseStations[s.Serial] = new BaseStationPose(s.Serial, s.Position, s.Forward);
                }
                continue;
            }

            if (!IsRecording || (_selected is not null && !_selected.Contains(s.Serial)))
            {
                continue;
            }

            if (KeepLog && _log.Count >= MaxLogEntries)
            {
                IsLogFull = true;
                Stop();
                return;
            }

            if (!_tracks.TryGetValue(s.Serial, out var track))
            {
                track = new DeviceTrack(s.Serial, s.Kind, MinPointDistance);
                _tracks.Add(s.Serial, track);
            }
            if (track.Add(s))
            {
                Version++;
                if (s.Ok)
                {
                    Bounds = Bounds is { } b ? b.Include(s.Position) : new FloorBounds(s.Position.X, s.Position.X, s.Position.Z, s.Position.Z);
                }
            }
            if (KeepLog)
            {
                _log.Add(new RecordedEvent(s.Time, s.Serial, s.Kind, s.Ok, s.Ok ? s.Position : default, false));
            }
            HasUnsavedData = true;
        }
    }
}
