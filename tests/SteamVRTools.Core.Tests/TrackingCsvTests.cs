using SteamVRTools.Core.Tracking;

namespace SteamVRTools.Core.Tests;

public class TrackingCsvTests
{
    private static TrackingSample S(double t, string serial, bool ok, float x) =>
        new(TimeSpan.FromSeconds(t), serial, DeviceKind.Controller, ok, new Vec3(x, 1.25f, -0.5f), Vec3.Zero);

    private static string ToCsv(TrackingRecorder r)
    {
        var w = new StringWriter();
        TrackingCsv.Write(r, w);
        return w.ToString();
    }

    private static TrackingRecorder Sample()
    {
        var r = new TrackingRecorder();
        r.Add([new TrackingSample(TimeSpan.Zero, "LHB-1", DeviceKind.BaseStation, true, new Vec3(1, 2, 3), new Vec3(0, -0.5f, -1))]);
        r.Start();
        r.Add([S(0.1, "L", true, 0), S(0.1, "R", true, 5)]);
        r.Add([S(0.2, "L", true, 1), S(0.2, "R", false, 0)]);
        r.Add([S(0.3, "L", false, 0), S(0.3, "R", true, 6)]);
        r.Stop();
        r.Start();
        r.Add([S(5.0, "L", true, 2)]);
        return r;
    }

    [Fact]
    public void RoundTrip_RebuildsTracksDropoutsOkRateAndBaseStations()
    {
        var original = Sample();
        var loaded = TrackingCsv.Read(new StringReader(ToCsv(original)));

        foreach (var o in original.Tracks)
        {
            var l = loaded.Tracks.Single(t => t.Serial == o.Serial);
            Assert.Equal(o.Kind, l.Kind);
            Assert.Equal(o.OkRate, l.OkRate);
            Assert.Equal(o.Dropouts, l.Dropouts);
            Assert.Equal(o.Segments.Count, l.Segments.Count);
            Assert.Equal(o.Segments.SelectMany(s => s), l.Segments.SelectMany(s => s));
        }
        var bs = Assert.Single(loaded.BaseStations);
        Assert.Equal(new Vec3(1, 2, 3), bs.Position);
        Assert.Equal(new Vec3(0, -0.5f, -1), bs.Forward);
    }

    [Fact]
    public void Loaded_IsStopped_AndHasNoUnsavedData()
    {
        var loaded = TrackingCsv.Read(new StringReader(ToCsv(Sample())));
        Assert.False(loaded.IsRecording);
        Assert.False(loaded.HasUnsavedData);
    }

    [Fact]
    public void NgRows_HaveEmptyCoordinates()
    {
        var csv = ToCsv(Sample());
        Assert.Contains("0.200,sample,R,Controller,0,,,,,,", csv);
    }

    [Fact]
    public void Numbers_UseInvariantCulture()
    {
        var prev = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var csv = ToCsv(Sample());
            Assert.Contains("0.100,sample,L,Controller,1,0,1.25,-0.5,,,", csv);
            TrackingCsv.Read(new StringReader(csv));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = prev;
        }
    }

    [Fact]
    public void SerialWithComma_IsQuotedAndRoundTrips()
    {
        var r = new TrackingRecorder();
        r.Start();
        r.Add([S(0, "A,\"B\"", true, 0)]);
        var loaded = TrackingCsv.Read(new StringReader(ToCsv(r)));
        Assert.Equal("A,\"B\"", Assert.Single(loaded.Tracks).Serial);
    }

    [Fact]
    public void WrongHeader_Throws()
    {
        Assert.Throws<FormatException>(() => TrackingCsv.Read(new StringReader("a,b,c\n1,2,3")));
    }

    [Fact]
    public void BrokenRow_ThrowsWithLineNumber()
    {
        var csv = TrackingCsv.Header + "\nabc,sample,L,Controller,1,0,0,0,,,";
        var e = Assert.Throws<FormatException>(() => TrackingCsv.Read(new StringReader(csv)));
        Assert.Contains("2 行目", e.Message);
    }

    [Fact]
    public void Reset_ClearsLog()
    {
        var r = Sample();
        r.Reset();
        Assert.Empty(r.Log);
    }
}
