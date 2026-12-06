using System.Globalization;
using System.Text;

namespace SteamVRTools.Core.Tracking;

/// <summary>
/// 記録の CSV 形式。1行目はヘッダー。
/// event 列: sample = 1台・1回分の読み取り / stop = 記録を停止した印 / basestation = ベースステーションの位置と向き。
/// NG の行は座標を空欄にする(信用できない値を残さない)。読み込むと記録を再生して軌跡と OK 率を作り直す。
/// </summary>
public static class TrackingCsv
{
    public const string Header = "time_s,event,serial,kind,ok,x,y,z,fx,fy,fz";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static void Write(TrackingRecorder recorder, TextWriter writer)
    {
        writer.WriteLine(Header);
        foreach (var e in recorder.Log)
        {
            if (e.Sample is not { } s)
            {
                writer.WriteLine($"{Seconds(e.Time)},stop,,,,,,,,,");
                continue;
            }
            var pos = s.Ok ? $"{F(s.Position.X)},{F(s.Position.Y)},{F(s.Position.Z)}" : ",,";
            writer.WriteLine($"{Seconds(s.Time)},sample,{Escape(s.Serial)},{s.Kind},{(s.Ok ? 1 : 0)},{pos},,,");
        }
        foreach (var bs in recorder.BaseStations)
        {
            writer.WriteLine($"0,basestation,{Escape(bs.Serial)},{DeviceKind.BaseStation},1," +
                $"{F(bs.Position.X)},{F(bs.Position.Y)},{F(bs.Position.Z)},{F(bs.Forward.X)},{F(bs.Forward.Y)},{F(bs.Forward.Z)}");
        }
    }

    public static void Save(TrackingRecorder recorder, string path)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false));
        Write(recorder, writer);
    }

    /// <summary>CSV を読み込み、記録を再生した TrackingRecorder を返す(停止状態)。</summary>
    /// <exception cref="FormatException">形式が正しくないとき。</exception>
    public static TrackingRecorder Read(TextReader reader, float minPointDistance = 0f)
    {
        var header = reader.ReadLine();
        if (header?.Trim() != Header)
        {
            throw new FormatException("SteamVR Tools のトラッキング記録ではありません(ヘッダーが違います)。");
        }

        var recorder = new TrackingRecorder { MinPointDistance = minPointDistance };
        recorder.Start();
        var lineNo = 1;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            lineNo++;
            if (line.Length == 0) continue;
            var c = SplitLine(line);
            if (c.Count != 11)
            {
                throw new FormatException($"{lineNo} 行目の列の数が正しくありません。");
            }
            try
            {
                var time = TimeSpan.FromSeconds(double.Parse(c[0], Inv));
                switch (c[1])
                {
                    case "stop":
                        recorder.Stop();
                        recorder.Start();
                        break;
                    case "sample":
                        var ok = c[4] == "1";
                        var pos = ok ? new Vec3(P(c[5]), P(c[6]), P(c[7])) : Vec3.Zero;
                        recorder.Add([new TrackingSample(time, c[2], Enum.Parse<DeviceKind>(c[3]), ok, pos, Vec3.Zero)]);
                        break;
                    case "basestation":
                        recorder.Add([new TrackingSample(time, c[2], DeviceKind.BaseStation, true,
                            new Vec3(P(c[5]), P(c[6]), P(c[7])), new Vec3(P(c[8]), P(c[9]), P(c[10])))]);
                        break;
                    default:
                        throw new FormatException($"{lineNo} 行目の event が不明です: {c[1]}");
                }
            }
            catch (Exception e) when (e is FormatException or ArgumentException or OverflowException)
            {
                throw new FormatException($"{lineNo} 行目を読めません: {e.Message}", e);
            }
        }
        recorder.Stop();
        recorder.MarkSaved();
        return recorder;
    }

    public static TrackingRecorder Load(string path, float minPointDistance = 0f)
    {
        using var reader = new StreamReader(path, Encoding.UTF8);
        return Read(reader, minPointDistance);
    }

    private static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.000", Inv);
    private static string F(float v) => v.ToString("0.####", Inv);
    private static float P(string s) => float.Parse(s, Inv);

    private static string Escape(string s) =>
        s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    private static List<string> SplitLine(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { result.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        result.Add(sb.ToString());
        return result;
    }
}
