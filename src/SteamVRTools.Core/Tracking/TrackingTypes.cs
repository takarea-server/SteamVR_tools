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

/// <summary>ベースステーションの最新の位置と向き。</summary>
public sealed record BaseStationPose(string Serial, Vec3 Position, Vec3 Forward);
