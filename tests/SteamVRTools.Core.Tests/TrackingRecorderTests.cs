using SteamVRTools.Core.Tracking;

namespace SteamVRTools.Core.Tests;

public class TrackingRecorderTests
{
    private static readonly Vec3 A = new(1, 1, 1);
    private static readonly Vec3 B = new(2, 1, 1);
    private static readonly Vec3 C = new(3, 1, 1);
    private static readonly Vec3 Center = new(0, 0, 0);

    private static TrackingSample Ctrl(string serial, bool ok, Vec3 pos, double t = 0) =>
        new(TimeSpan.FromSeconds(t), serial, DeviceKind.Controller, ok, pos, Vec3.Zero);

    private static TrackingRecorder Started()
    {
        var r = new TrackingRecorder();
        r.Start();
        return r;
    }

    [Fact]
    public void Add_IsIgnoredWhileNotRecording()
    {
        var r = new TrackingRecorder();
        r.Add([Ctrl("L", true, A)]);
        Assert.Empty(r.Tracks);
    }

    [Fact]
    public void Add_OkSamples_FormOneSegment()
    {
        var r = Started();
        r.Add([Ctrl("L", true, A)]);
        r.Add([Ctrl("L", true, B)]);

        var track = Assert.Single(r.Tracks);
        Assert.Equal("L", track.Serial);
        Assert.Equal(DeviceKind.Controller, track.Kind);
        Assert.Equal([A, B], Assert.Single(track.Segments).Select(p => p.Position));
        Assert.Empty(track.Dropouts);
    }

    [Fact]
    public void Dropout_IsMarkedAtLastGoodPosition_AndNgPositionsAreNotUsed()
    {
        var r = Started();
        r.Add([Ctrl("L", true, A)]);
        r.Add([Ctrl("L", true, B)]);
        r.Add([Ctrl("L", false, Center, 1)]);
        r.Add([Ctrl("L", false, Center, 2)]);

        var track = Assert.Single(r.Tracks);
        var drop = Assert.Single(track.Dropouts);
        Assert.Equal(B, drop.Position);
        Assert.Equal(TimeSpan.FromSeconds(1), drop.Time);
        Assert.DoesNotContain(track.Segments.SelectMany(s => s), p => p.Position == Center);
    }

    [Fact]
    public void Recovery_StartsNewSegment_SoLinesAreNotJoinedAcrossDropout()
    {
        var r = Started();
        r.Add([Ctrl("L", true, A)]);
        r.Add([Ctrl("L", false, Center)]);
        r.Add([Ctrl("L", true, C)]);

        var track = Assert.Single(r.Tracks);
        Assert.Equal(2, track.Segments.Count);
        Assert.Equal([C], track.Segments[1].Select(p => p.Position));
    }

    [Fact]
    public void NgBeforeFirstOk_CountsButHasNoDropoutMark()
    {
        var r = Started();
        r.Add([Ctrl("L", false, Center)]);
        r.Add([Ctrl("L", true, A)]);

        var track = Assert.Single(r.Tracks);
        Assert.Empty(track.Dropouts);
        Assert.Equal(2, track.TotalSamples);
        Assert.Equal(0.5, track.OkRate);
    }

    [Fact]
    public void OkRate_IsPerDevice_AndOverall()
    {
        var r = Started();
        r.Add([Ctrl("L", true, A), Ctrl("R", true, A)]);
        r.Add([Ctrl("L", true, A), Ctrl("R", false, A)]);
        r.Add([Ctrl("L", true, A), Ctrl("R", false, A)]);
        r.Add([Ctrl("L", true, A), Ctrl("R", false, A)]);

        Assert.Equal(1.0, r.Tracks.Single(t => t.Serial == "L").OkRate);
        Assert.Equal(0.25, r.Tracks.Single(t => t.Serial == "R").OkRate);
        Assert.Equal(5.0 / 8, r.OkRate);
    }

    [Fact]
    public void OkRate_IsNullWithoutSamples()
    {
        Assert.Null(new TrackingRecorder().OkRate);
    }

    [Fact]
    public void SelectedDevices_FilterWhatIsRecorded()
    {
        var r = Started();
        r.SelectDevices(["R"]);
        r.Add([Ctrl("L", true, A), Ctrl("R", true, A)]);

        Assert.Equal("R", Assert.Single(r.Tracks).Serial);
    }

    [Fact]
    public void SelectAll_RecordsEveryDeviceAgain()
    {
        var r = Started();
        r.SelectDevices(["R"]);
        r.SelectAll();
        r.Add([Ctrl("L", true, A), Ctrl("R", true, A)]);

        Assert.Equal(2, r.Tracks.Count);
    }

    [Fact]
    public void BaseStations_AreKeptAsLatestPose_NotAsTracks()
    {
        var r = new TrackingRecorder();
        var forward = new Vec3(0, 0, -1);
        r.Add([new TrackingSample(TimeSpan.Zero, "LHB-1", DeviceKind.BaseStation, true, A, forward)]);
        r.Add([new TrackingSample(TimeSpan.Zero, "LHB-1", DeviceKind.BaseStation, true, B, forward)]);

        Assert.Empty(r.Tracks);
        var bs = Assert.Single(r.BaseStations);
        Assert.Equal(B, bs.Position);
        Assert.Equal(forward, bs.Forward);
    }

    [Fact]
    public void Stop_KeepsTracks_AndResumeAppendsAsNewSegment()
    {
        var r = Started();
        r.Add([Ctrl("L", true, A)]);
        r.Stop();
        r.Add([Ctrl("L", true, B)]);
        r.Start();
        r.Add([Ctrl("L", true, C)]);

        var track = Assert.Single(r.Tracks);
        Assert.Equal(2, track.Segments.Count);
        Assert.Equal([A], track.Segments[0].Select(p => p.Position));
        Assert.Equal([C], track.Segments[1].Select(p => p.Position));
    }

    [Fact]
    public void Resume_AfterStopWhileNg_DoesNotAddSecondDropout()
    {
        var r = Started();
        r.Add([Ctrl("L", true, A)]);
        r.Add([Ctrl("L", false, Center)]);
        r.Stop();
        r.Start();
        r.Add([Ctrl("L", false, Center)]);

        Assert.Single(Assert.Single(r.Tracks).Dropouts);
    }

    [Fact]
    public void Reset_ClearsTracks_ButNotRecordingState()
    {
        var r = Started();
        r.Add([Ctrl("L", true, A)]);
        r.Reset();

        Assert.Empty(r.Tracks);
        Assert.Null(r.OkRate);
        Assert.True(r.IsRecording);
    }

    [Fact]
    public void HasUnsavedData_TracksChangesUntilMarkedSaved()
    {
        var r = Started();
        Assert.False(r.HasUnsavedData);
        r.Add([Ctrl("L", true, A)]);
        Assert.True(r.HasUnsavedData);
        r.MarkSaved();
        Assert.False(r.HasUnsavedData);
    }
}

public class TrackingRecorderThinningTests
{
    private static TrackingSample Ok(float x) =>
        new(TimeSpan.Zero, "L", DeviceKind.Controller, true, new Vec3(x, 0, 0), Vec3.Zero);

    [Fact]
    public void PointsCloserThanMinDistance_AreSkipped_ButStillCounted()
    {
        var r = new TrackingRecorder { MinPointDistance = 0.01f };
        r.Start();
        r.Add([Ok(0f)]);
        r.Add([Ok(0.005f)]);
        r.Add([Ok(0.02f)]);

        var track = Assert.Single(r.Tracks);
        Assert.Equal([0f, 0.02f], Assert.Single(track.Segments).Select(p => p.Position.X));
        Assert.Equal(3, track.TotalSamples);
    }

    [Fact]
    public void Dropout_UsesLatestGoodPosition_EvenIfThatPointWasThinned()
    {
        var r = new TrackingRecorder { MinPointDistance = 0.01f };
        r.Start();
        r.Add([Ok(0f)]);
        r.Add([Ok(0.005f)]);
        r.Add([new TrackingSample(TimeSpan.Zero, "L", DeviceKind.Controller, false, Vec3.Zero, Vec3.Zero)]);

        Assert.Equal(0.005f, Assert.Single(Assert.Single(r.Tracks).Dropouts).Position.X);
    }
}
