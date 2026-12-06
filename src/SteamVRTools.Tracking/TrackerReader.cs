using System.Text;
using SteamVRTools.Core.Tracking;
using Valve.VR;

namespace SteamVRTools.Tracking;

/// <summary>1台分の機器の状態。</summary>
public sealed record DeviceSnapshot(
    uint Index,
    ETrackedDeviceClass DeviceClass,
    string Model,
    string Serial,
    bool Connected,
    bool PoseValid,
    ETrackingResult Result,
    Vec3 Position,
    Vec3 Forward)
{
    /// <summary>接続済みで、姿勢が有効で、追跡状態が Running_OK のものだけを OK とする。</summary>
    public bool Ok => Connected && PoseValid && Result == ETrackingResult.Running_OK;

    public DeviceKind Kind => DeviceClass switch
    {
        ETrackedDeviceClass.HMD => DeviceKind.Hmd,
        ETrackedDeviceClass.Controller => DeviceKind.Controller,
        ETrackedDeviceClass.GenericTracker => DeviceKind.Tracker,
        ETrackedDeviceClass.TrackingReference => DeviceKind.BaseStation,
        _ => DeviceKind.Other,
    };

    /// <summary>記録用の形に変換する。シリアルが取れない機器は番号で代用する。</summary>
    public TrackingSample ToSample(TimeSpan time) =>
        new(time, Serial.Length > 0 ? Serial : $"#{Index}", Kind, Ok, Position, Forward);
}

/// <summary>
/// OpenVR にバックグラウンドアプリとして接続し、全機器の姿勢と追跡状態を読む。
/// SteamVR をこちらから起動することはない(起動していなければ接続に失敗するだけ)。
/// </summary>
public sealed class TrackerReader : IDisposable
{
    private readonly TrackedDevicePose_t[] _poses = new TrackedDevicePose_t[OpenVR.k_unMaxTrackedDeviceCount];
    private CVRSystem? _system;

    public bool IsConnected => _system is not null;

    /// <summary>プレイエリアが変わった(または接続した)ので、読み直しが必要か。</summary>
    public bool PlayAreaChanged { get; private set; }

    /// <summary>直近の接続失敗の理由。</summary>
    public string LastError { get; private set; } = "";

    /// <summary>未接続なら接続を試みる。接続できていれば true。</summary>
    public bool TryConnect()
    {
        if (_system is not null)
        {
            return true;
        }

        var error = EVRInitError.None;
        try
        {
            _system = OpenVR.Init(ref error, EVRApplicationType.VRApplication_Background);
        }
        catch (DllNotFoundException)
        {
            LastError = "openvr_api.dll が見つかりません";
            return false;
        }

        if (error != EVRInitError.None || _system is null)
        {
            _system = null;
            LastError = error == EVRInitError.Init_NoServerForBackgroundApp
                ? "SteamVR が起動していません"
                : $"接続できません ({error})";
            return false;
        }

        LastError = "";
        PlayAreaChanged = true;
        return true;
    }

    /// <summary>
    /// イベントを処理し、全機器の状態を返す。SteamVR が終了した場合は切断して null を返す。
    /// </summary>
    public IReadOnlyList<DeviceSnapshot>? Read()
    {
        if (_system is null)
        {
            return null;
        }

        var ev = new VREvent_t();
        var size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<VREvent_t>();
        while (_system.PollNextEvent(ref ev, size))
        {
            if (ev.eventType == (uint)EVREventType.VREvent_Quit)
            {
                _system.AcknowledgeQuit_Exiting();
                Disconnect();
                LastError = "SteamVR が終了しました";
                return null;
            }
            if (ev.eventType is (uint)EVREventType.VREvent_ChaperoneDataHasChanged
                or (uint)EVREventType.VREvent_ChaperoneUniverseHasChanged)
            {
                PlayAreaChanged = true;
            }
        }

        _system.GetDeviceToAbsoluteTrackingPose(ETrackingUniverseOrigin.TrackingUniverseStanding, 0f, _poses);

        var list = new List<DeviceSnapshot>();
        for (uint i = 0; i < _poses.Length; i++)
        {
            var deviceClass = _system.GetTrackedDeviceClass(i);
            if (deviceClass == ETrackedDeviceClass.Invalid)
            {
                continue;
            }

            var pose = _poses[i];
            var m = pose.mDeviceToAbsoluteTracking;
            list.Add(new DeviceSnapshot(
                i,
                deviceClass,
                GetString(i, ETrackedDeviceProperty.Prop_ModelNumber_String),
                GetString(i, ETrackedDeviceProperty.Prop_SerialNumber_String),
                pose.bDeviceIsConnected,
                pose.bPoseIsValid,
                pose.eTrackingResult,
                new Vec3(m.m3, m.m7, m.m11),
                // 機器の -Z 軸を正面とみなす(ベースステーションの向きの表示に使う。実機での向きは未確認)。
                new Vec3(-m.m2, -m.m6, -m.m10)));
        }
        return list;
    }

    /// <summary>
    /// プレイエリアを読む。ルームセットアップをしていない(HMD なしなど)と取れないことがある。
    /// 座標は立位の原点基準のはず(実機で未確認)。
    /// </summary>
    public PlayArea ReadPlayArea()
    {
        PlayAreaChanged = false;
        if (_system is null)
        {
            return PlayArea.None;
        }

        var boundary = new List<Vec3>();
        var rect = new List<Vec3>();
        try
        {
            if (OpenVR.ChaperoneSetup is { } setup && setup.GetLiveCollisionBoundsInfo(out var quads))
            {
                // 境界の壁1枚ごとに4隅が入っている。床側の1点目を順につなぐと境界線になる。
                boundary.AddRange(quads.Select(q => Floor(q.vCorners0)));
            }

            var r = new HmdQuad_t();
            if (OpenVR.Chaperone is { } chaperone && chaperone.GetPlayAreaRect(ref r))
            {
                rect.AddRange([Floor(r.vCorners0), Floor(r.vCorners1), Floor(r.vCorners2), Floor(r.vCorners3)]);
            }
        }
        catch (Exception)
        {
            // 取れなければ空のまま(自動の範囲で描く)。
        }

        // 全部 0 の長方形は「未設定」とみなす。
        if (rect.All(v => v == Vec3.Zero))
        {
            rect.Clear();
        }
        return new PlayArea(boundary, rect);
    }

    private static Vec3 Floor(HmdVector3_t v) => new(v.v0, 0, v.v2);

    private string GetString(uint index, ETrackedDeviceProperty prop)
    {
        var error = ETrackedPropertyError.TrackedProp_Success;
        var sb = new StringBuilder(256);
        _system!.GetStringTrackedDeviceProperty(index, prop, sb, (uint)sb.Capacity, ref error);
        return error == ETrackedPropertyError.TrackedProp_Success ? sb.ToString() : "";
    }

    private void Disconnect()
    {
        if (_system is not null)
        {
            OpenVR.Shutdown();
            _system = null;
        }
    }

    public void Dispose() => Disconnect();
}
