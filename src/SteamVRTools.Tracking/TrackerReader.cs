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
    public bool Ok => Connected && PoseValid && Result == ETrackingResult.Running_OK
        && float.IsFinite(Position.X) && float.IsFinite(Position.Y) && float.IsFinite(Position.Z);

    public DeviceKind Kind => DeviceClass switch
    {
        ETrackedDeviceClass.HMD => DeviceKind.Hmd,
        ETrackedDeviceClass.Controller => DeviceKind.Controller,
        ETrackedDeviceClass.GenericTracker => DeviceKind.Tracker,
        ETrackedDeviceClass.TrackingReference => DeviceKind.BaseStation,
        _ => DeviceKind.Other,
    };

    /// <summary>記録用の形に変換する。Serial は取れない機器なら番号で代用済み。</summary>
    public TrackingSample ToSample(TimeSpan time) => new(time, Serial, Kind, Ok, Position, Forward);
}

/// <summary>
/// OpenVR にバックグラウンドアプリとして接続し、全機器の姿勢と追跡状態を読む。
/// SteamVR をこちらから起動することはない(起動していなければ接続に失敗するだけ)。
/// </summary>
public sealed class TrackerReader : IDisposable
{
    private readonly TrackedDevicePose_t[] _poses = new TrackedDevicePose_t[OpenVR.k_unMaxTrackedDeviceCount];
    private CVRSystem? _system;

    /// <summary>機器の種類・モデル・シリアルは毎回読むと重いので、番号ごとに覚えておく。</summary>
    private readonly Dictionary<uint, (ETrackedDeviceClass Class, string Model, string Serial)> _info = [];

    /// <summary>
    /// SteamVR が通知なしに落ちたときの検出用。本体(vrserver)のプロセスが動いているかを時々確かめる。
    /// 機器の数では判断しない(機器が1台もない構成でも正常に動いていることがあるため)。
    /// </summary>
    private long _lastServerCheck;
    private const long ServerCheckIntervalMs = 2000;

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
        catch (Exception e)
        {
            _system = null;
            LastError = $"OpenVR を読み込めません ({e.GetType().Name})";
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
        _info.Clear();
        _lastServerCheck = Environment.TickCount64;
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
            if (ev.eventType is (uint)EVREventType.VREvent_Quit or (uint)EVREventType.VREvent_DriverRequestedQuit)
            {
                _system.AcknowledgeQuit_Exiting();
                Disconnect("SteamVR が終了しました");
                return null;
            }
            if (ev.eventType is (uint)EVREventType.VREvent_TrackedDeviceActivated
                or (uint)EVREventType.VREvent_TrackedDeviceDeactivated
                or (uint)EVREventType.VREvent_TrackedDeviceUpdated)
            {
                _info.Remove(ev.trackedDeviceIndex);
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

            if (!_info.TryGetValue(i, out var info) || info.Class != deviceClass)
            {
                var serial = GetString(i, ETrackedDeviceProperty.Prop_SerialNumber_String);
                info = (deviceClass, GetString(i, ETrackedDeviceProperty.Prop_ModelNumber_String), serial.Length > 0 ? serial : $"#{i}");
                _info[i] = info;
            }

            var pose = _poses[i];
            var m = pose.mDeviceToAbsoluteTracking;
            list.Add(new DeviceSnapshot(
                i,
                deviceClass,
                info.Model,
                info.Serial,
                pose.bDeviceIsConnected,
                pose.bPoseIsValid,
                pose.eTrackingResult,
                new Vec3(m.m3, m.m7, m.m11),
                // 機器の -Z 軸を正面とみなす(ベースステーションの向きの表示に使う。実機での向きは未確認)。
                new Vec3(-m.m2, -m.m6, -m.m10)));
        }

        // SteamVR が落ちると終了の通知が来ない。本体のプロセスがなくなっていたら切断して再接続に任せる。
        var now = Environment.TickCount64;
        if (now - _lastServerCheck >= ServerCheckIntervalMs)
        {
            _lastServerCheck = now;
            if (!IsServerRunning())
            {
                Disconnect("SteamVR から応答がありません");
                return null;
            }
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

    private static bool IsServerRunning()
    {
        var processes = System.Diagnostics.Process.GetProcessesByName("vrserver");
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    /// <summary>接続を切る。理由は LastError に残す。次の TryConnect でつなぎ直せる。</summary>
    public void Disconnect(string reason)
    {
        if (_system is not null)
        {
            try
            {
                OpenVR.Shutdown();
            }
            catch (Exception)
            {
                // 終了処理で失敗しても、こちらの状態は切断にする。
            }
            _system = null;
        }
        LastError = reason;
        _info.Clear();
    }

    public void Dispose() => Disconnect("");
}
