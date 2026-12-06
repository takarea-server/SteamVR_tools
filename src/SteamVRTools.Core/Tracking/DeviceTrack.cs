namespace SteamVRTools.Core.Tracking;

/// <summary>
/// 1台分の記録。軌跡は途切れや停止のたびに区間(Segment)を分けるので、
/// 区間をまたいで線をつながないように描画できる。
/// </summary>
public sealed class DeviceTrack
{
    private readonly List<List<TrackPoint>> _segments = [];
    private readonly List<Dropout> _dropouts = [];
    private List<TrackPoint>? _current;
    private Vec3? _lastGood;
    private bool _inDropout;

    private readonly float _minPointDistance;

    public DeviceTrack(string serial, DeviceKind kind, float minPointDistance = 0f)
    {
        Serial = serial;
        Kind = kind;
        _minPointDistance = minPointDistance;
    }

    public string Serial { get; }
    public DeviceKind Kind { get; }
    public IReadOnlyList<IReadOnlyList<TrackPoint>> Segments => _segments;
    public IReadOnlyList<Dropout> Dropouts => _dropouts;
    public int TotalSamples { get; private set; }
    public int OkSamples { get; private set; }

    /// <summary>OK だった割合(0〜1)。サンプルがなければ null。</summary>
    public double? OkRate => TotalSamples == 0 ? null : (double)OkSamples / TotalSamples;

    /// <summary>サンプルを加える。軌跡か途切れの印が増えたら true(描画の更新が要る)。</summary>
    internal bool Add(TrackingSample sample)
    {
        TotalSamples++;
        if (sample.Ok)
        {
            OkSamples++;
            _inDropout = false;
            if (_current is null)
            {
                _current = [];
                _segments.Add(_current);
            }
            // 描画を軽くするため、直前の点からほとんど動いていない点は軌跡に加えない(OK率には数える)。
            var added = false;
            if (_current.Count == 0 || Distance(_current[^1].Position, sample.Position) >= _minPointDistance)
            {
                _current.Add(new TrackPoint(sample.Time, sample.Position));
                added = true;
            }
            _lastGood = sample.Position;
            return added;
        }

        _current = null;
        var marked = false;
        if (!_inDropout && _lastGood is { } last)
        {
            _dropouts.Add(new Dropout(sample.Time, last));
            marked = true;
        }
        _inDropout = true;
        return marked;
    }

    private static float Distance(Vec3 a, Vec3 b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>次の OK から新しい区間を始める(停止したときに呼ぶ)。</summary>
    internal void BreakSegment() => _current = null;
}
