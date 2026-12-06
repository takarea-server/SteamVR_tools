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
