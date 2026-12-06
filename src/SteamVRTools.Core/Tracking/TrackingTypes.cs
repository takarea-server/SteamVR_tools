namespace SteamVRTools.Core.Tracking;

/// <summary>SteamVR の座標(メートル)。Y が高さ。</summary>
public readonly record struct Vec3(float X, float Y, float Z)
{
    public static Vec3 Zero => default;
}

public enum DeviceKind
{
    Other,
    Hmd,
    Controller,
    Tracker,
    BaseStation,
}

/// <summary>
/// 1台・1回分の読み取り結果。OpenVR に依存しない形にしてある。
/// Ok が false のときの Position は信用できない(中心に飛ぶことがある)。
/// Forward は機器の向き(ベースステーションの向きの描画に使う)。
/// </summary>
public sealed record TrackingSample(
    TimeSpan Time,
    string Serial,
    DeviceKind Kind,
    bool Ok,
    Vec3 Position,
    Vec3 Forward);

/// <summary>軌跡の1点。正常に追跡できていた位置だけが入る。</summary>
public readonly record struct TrackPoint(TimeSpan Time, Vec3 Position);

/// <summary>追跡が切れた場所。Position は最後に正常だった位置。</summary>
public readonly record struct Dropout(TimeSpan Time, Vec3 Position);

/// <summary>
/// 記録の1件(CSV 保存用)。長時間の記録でもメモリを食わないよう、小さな値型にしてある。
/// IsStop が true のものは「ここで記録を停止した」印で、ほかの値は使わない。
/// </summary>
public readonly record struct RecordedEvent(TimeSpan Time, string Serial, DeviceKind Kind, bool Ok, Vec3 Position, bool IsStop)
{
    public static RecordedEvent StopAt(TimeSpan time) => new(time, "", DeviceKind.Other, false, default, true);
}

/// <summary>床面(XZ)の範囲。</summary>
public readonly record struct FloorBounds(float MinX, float MaxX, float MinZ, float MaxZ)
{
    public FloorBounds Include(Vec3 p) =>
        new(Math.Min(MinX, p.X), Math.Max(MaxX, p.X), Math.Min(MinZ, p.Z), Math.Max(MaxZ, p.Z));

    public FloorBounds Union(FloorBounds o) =>
        new(Math.Min(MinX, o.MinX), Math.Max(MaxX, o.MaxX), Math.Min(MinZ, o.MinZ), Math.Max(MaxZ, o.MaxZ));
}

/// <summary>ベースステーションの最新の位置と向き。</summary>
public sealed record BaseStationPose(string Serial, Vec3 Position, Vec3 Forward);

/// <summary>
/// SteamVR のルームセットアップで決めたプレイエリア(床面、Y = 0)。
/// Boundary は境界線(シャペロン)の頂点を順に並べたもの、Rect は中の長方形の4隅。取れなければ空。
/// </summary>
public sealed record PlayArea(IReadOnlyList<Vec3> Boundary, IReadOnlyList<Vec3> Rect)
{
    public static PlayArea None { get; } = new([], []);
    public bool IsEmpty => Boundary.Count == 0 && Rect.Count == 0;
}
