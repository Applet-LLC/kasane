using Kasane.Import.Qmk;
using Kasane.Interop;

namespace Kasane.Tests;

/// <summary>ブリッジの呼び出し（docs/QMK-BRIDGE-PROTOCOL.md）。プロセスの実行は偽の runner で差し替え、出力の検証を確かめる。</summary>
public class QmkBridgeClientTests
{
    // 存在する exe のパス（偽の runner を使うので、起動はされない）。
    private static readonly string Exe = Path.Combine(Environment.SystemDirectory, "cmd.exe");

    private sealed class FakeRunner : IProcessRunner
    {
        public Func<IReadOnlyList<string>, ProcessResult> Handler { get; set; } = _ => new ProcessResult(0, "", "", false, false);
        public List<IReadOnlyList<string>> Calls { get; } = new();
        public ProcessResult Run(string exe, IReadOnlyList<string> args, TimeSpan timeout, int maxStdoutBytes)
        {
            Calls.Add(args.ToList());
            return Handler(args);
        }
    }

    private static string Envelope(string command, string data, bool ok = true, string error = "null", string warnings = "[]", int protocol = 1, string format = "kasane-qmk-bridge") =>
        $$"""{ "format": "{{format}}", "protocol": {{protocol}}, "command": "{{command}}", "ok": {{(ok ? "true" : "false")}}, "data": {{data}}, "warnings": {{warnings}}, "error": {{error}}, "qmk": { "home": "C:/qmk", "version": "0.27.5", "commit": "abc1234" } }""";

    private const string DescribeData = """
        { "keyboard": "kasane_test/mini", "requested": "mini", "layouts": [ { "name": "LAYOUT_mini", "keyCount": 3, "aliasOf": null } ], "layout": "LAYOUT_mini",
          "keys": [ { "index": 0, "matrix": [0,0], "x": 0, "y": 0, "w": 1, "h": 1, "label": "A" }, { "index": 1, "x": 1, "y": 0 }, { "index": 2 } ],
          "defaultKeymap": { "name": "default", "source": "keymap.c", "layout": "LAYOUT_mini", "layers": [ ["KC_A","KC_B","MO(1)"], ["KC_TRNS","KC_1","KC_TRNS"] ] },
          "features": { "combo": false } }
        """;

    private static (QmkBridgeClient Client, FakeRunner Runner) Make(Func<IReadOnlyList<string>, ProcessResult> handler, string? home = null)
    {
        var runner = new FakeRunner { Handler = handler };
        return (new QmkBridgeClient(Exe, home, runner), runner);
    }

    private static ProcessResult Out(string json, int code = 0) => new(code, json, "", false, false);

    [Fact]
    public void Describe_ReturnsPositionsAndTheDefaultKeymap_AndBuildsABoardMap()
    {
        var (client, runner) = Make(a => Out(Envelope("describe", DescribeData)), home: "C:\\qmk");
        var d = client.Describe("kasane_test/mini");

        Assert.Equal("kasane_test/mini", d.Keyboard);
        Assert.Equal("LAYOUT_mini", d.Layout);
        Assert.Equal(3, d.KeyCount);
        Assert.Equal(2, d.DefaultLayers!.Count);
        Assert.Equal(new[] { "describe", "--keyboard", "kasane_test/mini", "--keymap", "default", "--normalize", "--qmk-home", "C:\\qmk" }, runner.Calls[0]);

        var map = QmkBridgeClient.ToBoardMap(d)!;
        Assert.Equal(3, map.Count);
        Assert.Equal(2, map.Identity.Count(i => i != null));   // MO(1) は、ファームウェアだけのキー
        Assert.Equal("kasane_test/mini", map.Keyboard);
        Assert.Equal("LAYOUT_mini", map.Layout);
    }

    [Fact]
    public void Describe_WithADefaultKeymapOfAnotherLayout_ReturnsNoBoardMap()
    {
        string data = DescribeData.Replace("[ [\"KC_A\",\"KC_B\",\"MO(1)\"], [\"KC_TRNS\",\"KC_1\",\"KC_TRNS\"] ]", "[ [\"KC_A\",\"KC_B\"] ]");
        var (client, _) = Make(a => Out(Envelope("describe", data)));
        var d = client.Describe("kasane_test/mini");
        Assert.Null(d.DefaultLayers);
        Assert.Null(QmkBridgeClient.ToBoardMap(d));
        Assert.Contains(d.Warnings, w => w.Contains("2") && w.Contains("3"));
    }

    [Fact]
    public void ListKeyboards_AndNormalize_AndKeycodes_ReadTheirData()
    {
        var (client, runner) = Make(a => a[0] switch
        {
            "list-keyboards" => Out(Envelope("list-keyboards", """{ "keyboards": ["crkbd/rev1", "bad name!", "planck/rev6"], "aliases": {} }""")),
            "normalize" => Out(Envelope("normalize", """{ "results": [ { "in": "JP_YEN", "out": "KC_INT3", "known": true }, { "in": "FOO", "out": null, "known": false } ] }""")),
            "keycodes" => Out(Envelope("keycodes", """{ "keycodes": [ { "name": "KC_LNG1", "aliases": ["KC_LANG1"] }, { "name": "KC_A" } ] }""")),
            _ => Out(Envelope(a[0], "{}")),
        });
        Assert.Equal(new[] { "crkbd/rev1", "planck/rev6" }, client.ListKeyboards("cr"));            // 名前に使えない文字のものは捨てる
        var n = client.Normalize(new[] { "JP_YEN", "FOO", "JP_YEN" });
        Assert.Equal("KC_INT3", n["JP_YEN"]);
        Assert.Null(n["FOO"]);
        Assert.Equal(new[] { "KC_A", "KC_LANG1", "KC_LNG1" }, client.Keycodes().OrderBy(x => x).ToArray());
        Assert.Contains(new[] { "normalize", "--keycodes", "JP_YEN", "FOO" }, runner.Calls.Select(c => c.Take(4).ToArray()), new SeqComparer());
    }

    private sealed class SeqComparer : IEqualityComparer<string[]>
    {
        public bool Equals(string[]? x, string[]? y) => x != null && y != null && x.SequenceEqual(y);
        public int GetHashCode(string[] o) => o.Length;
    }

    [Theory]
    [InlineData("kb; calc")] [InlineData("kb && calc")] [InlineData("kb|x")] [InlineData("..\\evil")] [InlineData("kb name")] [InlineData("kb\"x")] [InlineData("")]
    public void Describe_RejectsKeyboardNamesWithShellCharacters_BeforeRunningAnything(string keyboard)
    {
        var (client, runner) = Make(a => Out(Envelope("describe", DescribeData)));
        Assert.Throws<QmkBridgeException>(() => client.Describe(keyboard));
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public void Describe_RejectsABadLayoutName() =>
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("describe", DescribeData))).Client.Describe("kb/x", layout: "LAYOUT x;"));

    [Fact]
    public void ErrorResponse_BecomesAnExceptionWithTheCodeAndMessage()
    {
        var (client, _) = Make(a => Out(Envelope("describe", "null", ok: false, error: """{ "code": "keyboard-not-found", "message": "no such keyboard" }"""), 4));
        var ex = Assert.Throws<QmkBridgeException>(() => client.Describe("no/such"));
        Assert.Contains("keyboard-not-found", ex.Message);
        Assert.Contains("no such keyboard", ex.Message);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("")]
    [InlineData("[1,2,3]")]
    public void BrokenOutput_IsRejected(string stdout) =>
        Assert.Throws<QmkBridgeException>(() => Make(a => new ProcessResult(1, stdout, "boom: something failed\nsecond line", false, false)).Client.Describe("kb/x"));

    [Fact]
    public void BrokenOutput_ShowsTheFirstLinesOfStderr()
    {
        var (client, _) = Make(a => new ProcessResult(3, "oops", "QMK_HOME not found\nhint", false, false));
        var ex = Assert.Throws<QmkBridgeException>(() => client.Describe("kb/x"));
        Assert.Contains("QMK_HOME not found", ex.Message);
    }

    [Fact]
    public void WrongFormatOrProtocolOrCommand_IsRejected()
    {
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("describe", DescribeData, format: "other"))).Client.Describe("kb/x"));
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("describe", DescribeData, protocol: 2))).Client.Describe("kb/x"));
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("keycodes", DescribeData))).Client.Describe("kb/x"));
    }

    [Fact]
    public void TimeoutAndTruncation_AreReported()
    {
        Assert.Contains("時間内", Assert.Throws<QmkBridgeException>(() => Make(a => new ProcessResult(-1, "", "", true, false)).Client.Describe("kb/x")).Message.Replace("in time", "時間内"));
        Assert.Throws<QmkBridgeException>(() => Make(a => new ProcessResult(0, "{", "", false, true)).Client.Describe("kb/x"));
    }

    [Fact]
    public void Describe_DoesNotTrustTheBridgeOutput()
    {
        string tooMany = "[" + string.Join(",", Enumerable.Range(0, 600).Select(i => $"{{ \"index\": {i} }}")) + "]";
        string Data(string keyboard, string layout, string keys) => $$"""{ "keyboard": "{{keyboard}}", "layouts": [], "layout": "{{layout}}", "keys": {{keys}} }""";
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("describe", Data("kb/x", "L", tooMany)))).Client.Describe("kb/x"));            // 位置が多すぎる
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("describe", Data("kb/x", "L", "[]")))).Client.Describe("kb/x"));                // 位置が無い
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("describe", Data("../../evil", "L", "[{\"index\":0}]")))).Client.Describe("kb/x")); // キーボード名が危険
        Assert.Throws<QmkBridgeException>(() => Make(a => Out(Envelope("describe", Data("kb/x", "L;rm", "[{\"index\":0}]")))).Client.Describe("kb/x"));   // レイアウト名が危険
    }

    [Fact]
    public void Validate_UsesTheLongTimeout_AndPassesPaths()
    {
        TimeSpan? seen = null;
        var runner = new TimeoutSpy(t => seen = t);
        var client = new QmkBridgeClient(Exe, null, runner);
        var r = client.Validate(@"C:\x\keymap.json", null, null, compile: true);
        Assert.True(r.Ok);
        Assert.Equal(QmkBridgeClient.ValidateTimeout, seen);
        Assert.Equal(new[] { "validate", "--keymap-json", @"C:\x\keymap.json", "--compile" }, runner.Args);
    }

    private sealed class TimeoutSpy : IProcessRunner
    {
        private readonly Action<TimeSpan> _spy;
        public IReadOnlyList<string> Args { get; private set; } = Array.Empty<string>();
        public TimeoutSpy(Action<TimeSpan> spy) { _spy = spy; }
        public ProcessResult Run(string exe, IReadOnlyList<string> args, TimeSpan timeout, int maxStdoutBytes)
        {
            _spy(timeout); Args = args.ToList();
            return new ProcessResult(0, Envelope("validate", """{ "ok": true, "stage": "json2c", "messages": [] }"""), "", false, false);
        }
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("relative\\bridge.exe")] [InlineData(@"\\server\share\bridge.exe")] [InlineData(@"C:\no\such\bridge.exe")]
    public void UnusableExe_IsRejected(string? path)
    {
        Assert.False(QmkBridgeClient.IsUsableExe(path, out string? reason));
        Assert.False(string.IsNullOrEmpty(reason));
        Assert.Throws<QmkBridgeException>(() => new QmkBridgeClient(path ?? "", null, new FakeRunner()).Version());
    }

    [Fact]
    public void ExeMustBeAnExeFile() => Assert.False(QmkBridgeClient.IsUsableExe(Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts"), out _));

    // ------------------------------------------------------------------ 実際のプロセス起動（SystemProcessRunner）

    [Fact]
    public void SystemRunner_PassesArgumentsWithoutAShell_AndReadsUtf8Output()
    {
        // シェルを通さないので、「&」や「|」は、ただの文字として渡る（cmd.exe /c echo の引数ではなく、powershell の引数として）。
        string ps = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(ps)) return;
        var r = new SystemProcessRunner().Run(ps, new[] { "-NoProfile", "-NonInteractive", "-Command", "[Console]::OutputEncoding=[Text.Encoding]::UTF8; Write-Output 'a & b | c あ'" }, TimeSpan.FromSeconds(30), 1_000_000);
        Assert.Equal(0, r.ExitCode);
        Assert.Contains("a & b | c あ", r.StdOut);
        Assert.False(r.TimedOut);
    }

    [Fact]
    public void SystemRunner_StopsAProcessThatRunsTooLong()
    {
        string ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");
        if (!File.Exists(ping)) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = new SystemProcessRunner().Run(ping, new[] { "-n", "30", "127.0.0.1" }, TimeSpan.FromMilliseconds(700), 1_000_000);
        Assert.True(r.TimedOut);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15), sw.Elapsed.ToString());
    }

    [Fact]
    public void SystemRunner_StopsWhenTheOutputIsTooLarge()
    {
        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var r = new SystemProcessRunner().Run(cmd, new[] { "/c", "dir", @"C:\Windows\System32", "/s" }, TimeSpan.FromSeconds(30), 2000);
        Assert.True(r.Truncated);
    }
}
