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

    public bool IsRecording { get; private set; }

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
        if (IsRecording && _log.Count > 0 && _log[^1].Sample is { } last)
        {
            _log.Add(new RecordedEvent(last.Time, null));
        }
        IsRecording = false;
        foreach (var track in _tracks.Values)
        {
            track.BreakSegment();
        }
    }

    public void Reset()
    {
        _tracks.Clear();
        _log.Clear();
        HasUnsavedData = false;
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

            if (!_tracks.TryGetValue(s.Serial, out var track))
            {
                track = new DeviceTrack(s.Serial, s.Kind, MinPointDistance);
                _tracks.Add(s.Serial, track);
            }
            track.Add(s);
            _log.Add(new RecordedEvent(s.Time, s));
            HasUnsavedData = true;
        }
    }
}
