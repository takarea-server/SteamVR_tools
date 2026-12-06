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

    public DeviceTrack(string serial, DeviceKind kind)
    {
        Serial = serial;
        Kind = kind;
    }

    public string Serial { get; }
    public DeviceKind Kind { get; }
    public IReadOnlyList<IReadOnlyList<TrackPoint>> Segments => _segments;
    public IReadOnlyList<Dropout> Dropouts => _dropouts;
    public int TotalSamples { get; private set; }
    public int OkSamples { get; private set; }

    /// <summary>OK だった割合(0〜1)。サンプルがなければ null。</summary>
    public double? OkRate => TotalSamples == 0 ? null : (double)OkSamples / TotalSamples;

    internal void Add(TrackingSample sample)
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
            _current.Add(new TrackPoint(sample.Time, sample.Position));
            _lastGood = sample.Position;
            return;
        }

        _current = null;
        if (!_inDropout && _lastGood is { } last)
        {
            _dropouts.Add(new Dropout(sample.Time, last));
        }
        _inDropout = true;
    }

    /// <summary>次の OK から新しい区間を始める(停止したときに呼ぶ)。</summary>
    internal void BreakSegment() => _current = null;
}
