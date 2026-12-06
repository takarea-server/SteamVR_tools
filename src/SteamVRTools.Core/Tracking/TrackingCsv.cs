using System.Globalization;
using System.Text;

namespace SteamVRTools.Core.Tracking;

/// <summary>
/// 記録の CSV 形式。1行目はヘッダー。
/// event 列: sample = 1台・1回分の読み取り / stop = 記録を停止した印 / basestation = ベースステーションの位置と向き。
/// NG の行は座標を空欄にする(信用できない値を残さない)。読み込むと記録を再生して軌跡と OK 率を作り直す。
/// 読み込むファイルは他人から受け取ったものかもしれないので、値の範囲と大きさを検査する。
/// </summary>
public static class TrackingCsv
{
    public const string Header = "time_s,event,serial,kind,ok,x,y,z,fx,fy,fz";

    /// <summary>座標として受け付ける絶対値の上限(メートル)。部屋の計測には十分広い。</summary>
    public const float MaxCoordinate = 1000f;

    /// <summary>読み込むファイルの上限。8時間ぶん程度の記録が収まる大きさ。</summary>
    public const long MaxFileBytes = 1L << 30;

    public const int MaxRows = TrackingRecorder.DefaultMaxLogEntries + 10_000;
    private const int MaxLineLength = 1024;
    private const double MaxSeconds = 7 * 24 * 3600;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static void Write(TrackingRecorder recorder, TextWriter writer)
    {
        writer.WriteLine(Header);
        foreach (var e in recorder.Log)
        {
            if (e.IsStop)
            {
                writer.WriteLine($"{Seconds(e.Time)},stop,,,,,,,,,");
                continue;
            }
            var pos = e.Ok ? $"{F(e.Position.X)},{F(e.Position.Y)},{F(e.Position.Z)}" : ",,";
            writer.WriteLine($"{Seconds(e.Time)},sample,{Text(e.Serial)},{e.Kind},{(e.Ok ? 1 : 0)},{pos},,,");
        }
        foreach (var bs in recorder.BaseStations)
        {
            writer.WriteLine($"0,basestation,{Text(bs.Serial)},{DeviceKind.BaseStation},1," +
                $"{F(bs.Position.X)},{F(bs.Position.Y)},{F(bs.Position.Z)},{F(bs.Forward.X)},{F(bs.Forward.Y)},{F(bs.Forward.Z)}");
        }
    }

    /// <summary>
    /// 一時ファイルに書いてから置き換える。書き込み中に落ちても既存のファイルは壊れない。
    /// </summary>
    public static void Save(TrackingRecorder recorder, string path)
    {
        var full = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(full)!, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var writer = new StreamWriter(temp, false, new UTF8Encoding(false)))
            {
                Write(recorder, writer);
            }
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>CSV を読み込み、記録を再生した TrackingRecorder を返す(停止状態)。</summary>
    /// <param name="keepLog">再保存しないなら false にしてメモリを節約する。</param>
    /// <exception cref="FormatException">形式が正しくない、値が範囲外、大きすぎるとき。</exception>
    public static TrackingRecorder Read(TextReader reader, float minPointDistance = 0f, bool keepLog = true)
    {
        var header = ReadLimitedLine(reader, 1);
        if (header?.Trim() != Header)
        {
            throw new FormatException("SteamVR Tools のトラッキング記録ではありません(ヘッダーが違います)。");
        }

        var recorder = new TrackingRecorder { MinPointDistance = minPointDistance, KeepLog = keepLog, MaxLogEntries = MaxRows };
        recorder.Start();
        var lineNo = 1;
        string? line;
        while ((line = ReadLimitedLine(reader, lineNo + 1)) is not null)
        {
            lineNo++;
            if (lineNo > MaxRows + 1)
            {
                throw new FormatException($"行が多すぎます(上限 {MaxRows:N0} 行)。");
            }
            if (line.Length == 0) continue;
            var c = SplitLine(line);
            if (c.Count != 11)
            {
                throw new FormatException($"{lineNo} 行目の列の数が正しくありません。");
            }
            try
            {
                var time = TimeSpan.FromSeconds(Time(c[0]));
                switch (c[1])
                {
                    case "stop":
                        recorder.Stop();
                        recorder.Start();
                        break;
                    case "sample":
                        var ok = Flag(c[4]);
                        var pos = ok ? new Vec3(Coord(c[5]), Coord(c[6]), Coord(c[7])) : Vec3.Zero;
                        recorder.Add([new TrackingSample(time, Serial(c[2]), Kind(c[3]), ok, pos, Vec3.Zero)]);
                        break;
                    case "basestation":
                        recorder.Add([new TrackingSample(time, Serial(c[2]), DeviceKind.BaseStation, true,
                            new Vec3(Coord(c[5]), Coord(c[6]), Coord(c[7])), new Vec3(Coord(c[8]), Coord(c[9]), Coord(c[10])))]);
                        break;
                    default:
                        throw new FormatException($"event が不明です: {c[1]}");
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

    public static TrackingRecorder Load(string path, float minPointDistance = 0f, bool keepLog = true)
    {
        if (new FileInfo(path).Length > MaxFileBytes)
        {
            throw new FormatException($"ファイルが大きすぎます(上限 {MaxFileBytes / (1024 * 1024):N0} MB)。");
        }
        using var reader = new StreamReader(path, Encoding.UTF8);
        return Read(reader, minPointDistance, keepLog);
    }

    /// <summary>1行を読む。長すぎる行(改行のない巨大ファイルなど)はメモリを使い切る前に止める。</summary>
    private static string? ReadLimitedLine(TextReader reader, int lineNo)
    {
        var sb = new StringBuilder();
        while (true)
        {
            var ch = reader.Read();
            if (ch == -1) return sb.Length == 0 ? null : sb.ToString();
            if (ch == '\n') return sb.ToString();
            if (ch == '\r')
            {
                if (reader.Peek() == '\n') reader.Read();
                return sb.ToString();
            }
            if (sb.Length >= MaxLineLength)
            {
                throw new FormatException($"{lineNo} 行目が長すぎます。");
            }
            sb.Append((char)ch);
        }
    }

    private static double Time(string s)
    {
        var v = double.Parse(s, NumberStyles.Float, Inv);
        if (!double.IsFinite(v) || v < 0 || v > MaxSeconds) throw new FormatException($"時刻が範囲外です: {s}");
        return v;
    }

    /// <summary>無限大・NaN・極端な値は受け付けない(描画が終わらなくなるのを防ぐ)。</summary>
    private static float Coord(string s)
    {
        var v = float.Parse(s, NumberStyles.Float, Inv);
        if (!float.IsFinite(v) || MathF.Abs(v) > MaxCoordinate) throw new FormatException($"座標が範囲外です: {s}");
        return v;
    }

    private static bool Flag(string s) => s switch
    {
        "1" => true,
        "0" => false,
        _ => throw new FormatException($"ok 列は 0 か 1 です: {s}"),
    };

    /// <summary>名前で書かれた既知の種類だけを受け付ける(数値や組み合わせは不可)。</summary>
    private static DeviceKind Kind(string s)
    {
        if (s.Length == 0 || !s.All(char.IsAsciiLetter) || !Enum.TryParse<DeviceKind>(s, out var kind) || !Enum.IsDefined(kind))
        {
            throw new FormatException($"kind が不明です: {s}");
        }
        return kind;
    }

    private static string Serial(string s)
    {
        // Write で数式扱いを避けるために付けた ' を外す。
        if (s.Length >= 2 && s[0] == '\'' && IsFormulaStart(s[1])) s = s[1..];
        if (s.Length == 0 || s.Length > 128) throw new FormatException("serial が空か長すぎます。");
        return s;
    }

    private static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.000", Inv);
    private static string F(float v) => v.ToString("0.####", Inv);

    /// <summary>
    /// 文字列の列を書く。改行などの制御文字は空白にし(読み戻せなくなるため)、
    /// Excel で開いたときに数式として動かないよう、= + - @ で始まるものには ' を付ける。
    /// </summary>
    private static string Text(string s)
    {
        var clean = new string(s.Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray());
        if (clean.Length > 0 && IsFormulaStart(clean[0])) clean = "'" + clean;
        return clean.IndexOfAny([',', '"']) >= 0 ? "\"" + clean.Replace("\"", "\"\"") + "\"" : clean;
    }

    private static bool IsFormulaStart(char ch) => ch is '=' or '+' or '-' or '@';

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
