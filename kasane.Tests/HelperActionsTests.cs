using Kasane.Interop;
using Kasane.Model;
using Kasane.Tray;

namespace Kasane.Tests;

/// <summary>ヘルパー動作（P3）の、Windows に依存しない部分: 手順の展開、トリガーの表、HLP の引き当て、実行、レイヤー操作。</summary>
public class HelperActionsTests
{
    private const uint Kb1 = 0xCDEC0000;
    private const uint Kb2 = 0x55F70000;

    // ------------------------------------------------------------------
    // SequenceCompiler
    // ------------------------------------------------------------------

    private static CompileResult Compile(params HelperStep[] steps) => SequenceCompiler.Compile(steps);

    [Fact]
    public void Compile_PlainKey_IsDownThenUp()
    {
        var r = Compile(new HelperStep { Key = "KC_A" });
        Assert.Empty(r.Errors);
        Assert.Equal(new[]
        {
            new InputOp(InputKind.Key, 0x1E),
            new InputOp(InputKind.Key, 0x1E, Up: true),
        }, r.Ops);
    }

    [Fact]
    public void Compile_ModdedKey_PressesModifiersAroundTheKey()
    {
        var r = Compile(new HelperStep { Key = "LCTL(KC_C)" });
        Assert.Empty(r.Errors);
        Assert.Equal(new[]
        {
            new InputOp(InputKind.Key, 0x1D),
            new InputOp(InputKind.Key, 0x2E),
            new InputOp(InputKind.Key, 0x2E, Up: true),
            new InputOp(InputKind.Key, 0x1D, Up: true),
        }, r.Ops);
    }

    [Fact]
    public void Compile_DownThenUp_KeepsTheKeyHeldBetween()
    {
        var r = Compile(new HelperStep { Down = "LSFT(KC_A)" }, new HelperStep { DelayMs = 20 }, new HelperStep { Up = "LSFT(KC_A)" });
        Assert.Empty(r.Errors);
        Assert.Equal(new[]
        {
            new InputOp(InputKind.Key, 0x2A),
            new InputOp(InputKind.Key, 0x1E),
            new InputOp(InputKind.Delay, 20),
            new InputOp(InputKind.Key, 0x1E, Up: true),
            new InputOp(InputKind.Key, 0x2A, Up: true),
        }, r.Ops);
    }

    [Fact]
    public void Compile_Text_SendsUnicode_NewlineAsEnter_TabAsTab()
    {
        var r = Compile(new HelperStep { Text = "あ\r\n\tb" });
        Assert.Empty(r.Errors);
        Assert.Equal(new[]
        {
            new InputOp(InputKind.Unicode, 'あ'), new InputOp(InputKind.Unicode, 'あ', Up: true),
            new InputOp(InputKind.Key, 0x1C), new InputOp(InputKind.Key, 0x1C, Up: true),
            new InputOp(InputKind.Key, 0x0F), new InputOp(InputKind.Key, 0x0F, Up: true),
            new InputOp(InputKind.Unicode, 'b'), new InputOp(InputKind.Unicode, 'b', Up: true),
        }, r.Ops);
    }

    [Fact]
    public void Compile_RawScanCode_AndExtendedKey()
    {
        var r = Compile(new HelperStep { Key = "SC_E06A" });
        Assert.Empty(r.Errors);
        Assert.Equal(0xE06A, r.Ops[0].Value);
    }

    [Fact]
    public void Compile_Delay_IsClamped_AndTotalIsLimited()
    {
        var r = Compile(new HelperStep { DelayMs = 99_999 });
        Assert.Single(r.Errors);
        Assert.Equal(new InputOp(InputKind.Delay, SequenceCompiler.MaxDelayMs), r.Ops[0]);

        var many = Enumerable.Range(0, 10).Select(_ => new HelperStep { DelayMs = 10_000 }).ToArray();
        var limited = SequenceCompiler.Compile(many);
        Assert.NotEmpty(limited.Errors);
        Assert.True(limited.Ops.Sum(o => o.Value) <= SequenceCompiler.MaxTotalDelayMs);
    }

    [Fact]
    public void Compile_Mouse_ButtonsMoveAndWheel()
    {
        var r = Compile(
            new HelperStep { Mouse = "Left" },
            new HelperStep { Mouse = "X1", MouseAction = "Down" },
            new HelperStep { MoveX = 10, MoveY = -5 },
            new HelperStep { MoveX = 100, MoveY = 200, Absolute = true },
            new HelperStep { Wheel = -120 },
            new HelperStep { HWheel = 120 });
        Assert.Empty(r.Errors);
        Assert.Equal(new[]
        {
            new InputOp(InputKind.MouseButton, HelperMouseButtons.Left),
            new InputOp(InputKind.MouseButton, HelperMouseButtons.Left, Up: true),
            new InputOp(InputKind.MouseButton, HelperMouseButtons.X1),
            new InputOp(InputKind.MouseMove, 10, -5),
            new InputOp(InputKind.MouseMove, 100, 200, Flag: true),
            new InputOp(InputKind.Wheel, -120),
            new InputOp(InputKind.HWheel, 120),
        }, r.Ops);
    }

    [Theory]
    [InlineData("NOT_A_KEY")]
    [InlineData("MO(1)")]       // キーではない
    [InlineData("HLP(3)")]
    public void Compile_UnresolvableKey_IsReported_AndSkipped(string key)
    {
        var r = Compile(new HelperStep { Key = key }, new HelperStep { Key = "KC_B" });
        Assert.Single(r.Errors);
        Assert.Equal(2, r.Ops.Count); // KC_B の分だけ
    }

    [Fact]
    public void Compile_BadMouseAndAbsoluteWithoutBothAxes_AreReported()
    {
        var r = Compile(new HelperStep { Mouse = "Thumb" }, new HelperStep { Mouse = "Left", MouseAction = "Smash" },
                        new HelperStep { MoveX = 5, Absolute = true });
        Assert.Equal(3, r.Errors.Count);
        Assert.Empty(r.Ops);
    }

    // ------------------------------------------------------------------
    // TriggerTable / HelperActionResolver
    // ------------------------------------------------------------------

    private static HelperActionBody Launch(string path) => new() { Type = HelperActionBody.Launch, Path = path };

    private static HelperConfigSet Config(HelperConfig? global, params (uint Id, HelperConfig Cfg)[] devices) =>
        new(global, devices.ToDictionary(d => d.Id, d => d.Cfg));

    [Fact]
    public void Trigger_MatchesKeyAndModifiersExactly()
    {
        var table = TriggerTable.Build(Config(new HelperConfig
        {
            Triggers =
            {
                new HelperTrigger { Key = "KC_F13", Action = Launch("a.exe") },
                new HelperTrigger { Key = "KC_F13", Mods = "MOD_LSFT", Action = Launch("b.exe") },
            },
        }));
        Assert.Empty(table.Errors);
        Assert.Equal("a.exe", table.Lookup(0x64, 0, 0)!.Path);
        Assert.Equal("b.exe", table.Lookup(0x64, TriggerTable.ModShift, 0)!.Path);
        Assert.Null(table.Lookup(0x64, TriggerTable.ModCtrl, 0));
        Assert.Null(table.Lookup(0x64, TriggerTable.ModShift | TriggerTable.ModCtrl, 0));
        Assert.Null(table.Lookup(0x65, 0, 0));
    }

    [Theory]
    [InlineData("MOD_LCTL", 1)]
    [InlineData("MOD_RCTL", 1)]       // 左右は区別しない
    [InlineData("MOD_LSFT|MOD_RALT", 6)]
    [InlineData("ctrl|shift", 3)]
    [InlineData("WIN", 8)]
    [InlineData("", 0)]
    [InlineData(null, 0)]
    public void Trigger_ParseMods(string? text, int expected)
    {
        Assert.True(TriggerTable.TryParseMods(text, out byte mods));
        Assert.Equal(expected, mods);
    }

    [Fact]
    public void Trigger_ParseMods_RejectsUnknownNames()
    {
        Assert.False(TriggerTable.TryParseMods("MOD_LSFT|BOGUS", out _));
    }

    [Fact]
    public void Trigger_DeviceBeforeGlobal_ByExtraInfoHash()
    {
        var global = new HelperConfig { Triggers = { new HelperTrigger { Key = "KC_F13", Action = Launch("global.exe") } } };
        var dev1 = new HelperConfig { Triggers = { new HelperTrigger { Key = "KC_F13", Action = Launch("kb1.exe") } } };
        var table = TriggerTable.Build(Config(global, (Kb1, dev1)));

        Assert.Equal("kb1.exe", table.Lookup(0x64, 0, (ushort)(Kb1 >> 16))!.Path);
        Assert.Equal("global.exe", table.Lookup(0x64, 0, (ushort)(Kb2 >> 16))!.Path); // 別のキーボードは共通へ
        Assert.Equal("global.exe", table.Lookup(0x64, 0, 0)!.Path);                    // 不明（ドライバを通らない入力）は共通だけ
    }

    [Fact]
    public void Trigger_DeviceOnlyTrigger_DoesNotFireForUnknownOrOtherKeyboards()
    {
        var dev1 = new HelperConfig { Triggers = { new HelperTrigger { Key = "KC_F14", Action = Launch("kb1.exe") } } };
        var table = TriggerTable.Build(Config(null, (Kb1, dev1)));
        Assert.Null(table.Lookup(0x65, 0, 0));
        Assert.Null(table.Lookup(0x65, 0, (ushort)(Kb2 >> 16)));
        Assert.NotNull(table.Lookup(0x65, 0, (ushort)(Kb1 >> 16)));
    }

    [Fact]
    public void Trigger_BadEntries_AreReported_AndGoodOnesKept()
    {
        var table = TriggerTable.Build(Config(new HelperConfig
        {
            Triggers =
            {
                new HelperTrigger { Key = "KC_NOPE", Action = Launch("x") },
                new HelperTrigger { Key = "KC_F15", Mods = "MOD_BOGUS", Action = Launch("y") },
                new HelperTrigger { Key = "SC_E06A", Action = Launch("z.exe") },
            },
        }));
        Assert.Equal(2, table.Errors.Count);
        Assert.Equal("z.exe", table.Lookup(0xE06A, 0, 0)!.Path);
        Assert.False(table.IsEmpty);
    }

    [Fact]
    public void Trigger_EmptyConfig_IsEmpty()
    {
        Assert.True(TriggerTable.Build(HelperConfigSet.Empty).IsEmpty);
        Assert.True(TriggerTable.Empty.IsEmpty);
    }

    [Fact]
    public void Resolver_DeviceActionsBeforeGlobal_ById()
    {
        var global = new HelperConfig { Actions = { new HelperAction { Id = 1, Action = Launch("g1") }, new HelperAction { Id = 2, Action = Launch("g2") } } };
        var dev = new HelperConfig { Actions = { new HelperAction { Id = 1, Action = Launch("d1") } } };
        var cfg = Config(global, (Kb1, dev));

        Assert.Equal("d1", HelperActionResolver.Resolve(cfg, Kb1, 1)!.Path);
        Assert.Equal("g2", HelperActionResolver.Resolve(cfg, Kb1, 2)!.Path);
        Assert.Equal("g1", HelperActionResolver.Resolve(cfg, Kb2, 1)!.Path);
        Assert.Null(HelperActionResolver.Resolve(cfg, Kb1, 9));
    }

    [Fact]
    public void ConfigSet_HasAnyActionsAndTriggers()
    {
        Assert.False(HelperConfigSet.Empty.HasAnyActions);
        Assert.False(HelperConfigSet.Empty.HasAnyTriggers);
        var cfg = Config(null, (Kb1, new HelperConfig { Actions = { new HelperAction { Id = 1 } } }));
        Assert.True(cfg.HasAnyActions);
        Assert.False(cfg.HasAnyTriggers);
        Assert.True(Config(new HelperConfig { Triggers = { new HelperTrigger { Key = "KC_F13" } } }).HasAnyTriggers);
    }

    [Fact]
    public void HelperJson_RoundTrips_AndReadsHandWrittenSteps()
    {
        const string json = """
        {
          // コメントと末尾のカンマも読める
          "Actions": [
            { "Id": 3, "Name": "貼り付け", "Action": { "Type": "Sequence", "Repeat": true,
              "Steps": [ { "Key": "LCTL(KC_V)" }, { "DelayMs": 50 }, { "Text": "こんにちは" }, ],
              "ReleaseSteps": [ { "Mouse": "Left", "MouseAction": "Up" } ] } }
          ],
          "Triggers": [ { "Key": "KC_F13", "Mods": "MOD_LSFT", "Action": { "Type": "AppLayer", "Layers": [2], "LayerOp": "Hold" } } ],
        }
        """;
        var cfg = HelperConfig.FromJson(json)!;
        var body = cfg.Actions.Single().Action;
        Assert.Equal(HelperActionBody.Sequence, body.Type);
        Assert.True(body.Repeat);
        Assert.Equal(3, body.Steps!.Count);
        Assert.Equal("LCTL(KC_V)", body.Steps[0].Key);
        Assert.Equal(50, body.Steps[1].DelayMs);
        Assert.Equal("こんにちは", body.Steps[2].Text);
        Assert.Equal("Up", body.ReleaseSteps!.Single().MouseAction);
        Assert.Equal(new[] { 2 }, cfg.Triggers.Single().Action.Layers);

        var again = HelperConfig.FromJson(cfg.ToJson())!;
        Assert.Equal(cfg.ToJson(), again.ToJson());
    }

    // ------------------------------------------------------------------
    // ActionExecutor
    // ------------------------------------------------------------------

    private sealed class FakeEnv : IActionEnvironment
    {
        public List<string> Log = new();
        public List<InputOp> Sent = new();
        public List<int> Sleeps = new();
        public List<(string Path, string? Args, string? WorkDir)> Shells = new();
        public List<LayerRequest> Layers = new();
        public int PauseToggles;
        public bool SleepResult = true;
        public byte Physical;
        public TextTypingProfile Typing = TextTypingProfile.Default with { Jitter = false };
        public List<(ImeTarget Target, ImeMethod Method)> Imes = new();
        public List<ActionRequest> TypingRequests = new();

        public TextTypingProfile TypingFor(ActionRequest r) { TypingRequests.Add(r); return Typing; }
        public bool SetIme(ImeTarget target, ImeMethod method) { Imes.Add((target, method)); return true; }

        public Action<InputOp>? OnSend;
        public void Send(InputOp op) { Sent.Add(op); OnSend?.Invoke(op); }
        public Action? OnSleep;
        public int? Repress; // null = 既定の実装（ActionExecutor.ModifierRepressDelayMs）
        public int RepressDelayMs() => Repress ?? ActionExecutor.ModifierRepressDelayMs;
        public List<(byte Keys, bool Hidden)> HiddenCalls = new();
        public Action<byte, bool>? OnHidden;
        public void ModifiersHidden(byte keys, bool hidden) { HiddenCalls.Add((keys, hidden)); OnHidden?.Invoke(keys, hidden); }
        public bool Sleep(int milliseconds) { Sleeps.Add(milliseconds); OnSleep?.Invoke(); return SleepResult; }
        public void Shell(string path, string? args, string? workDir) => Shells.Add((path, args, workDir));
        public void TogglePause() => PauseToggles++;
        public void Layer(LayerRequest request) => Layers.Add(request);
        void IActionEnvironment.Log(string message) => Log.Add(message);
        byte IActionEnvironment.PhysicalKeys() => Physical;
    }

    private static ActionRequest Press(HelperActionBody b, bool repeat = false) => new(b, Kb1, (ushort)(Kb1 >> 16), false, repeat);
    private static ActionRequest Release(HelperActionBody b) => new(b, Kb1, (ushort)(Kb1 >> 16), true, false);

    [Fact]
    public void Text_PacesEachChar_WithoutJitter()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(false, 5, 30, 20) };
        new ActionExecutor(env).Execute(Press(new HelperActionBody { Type = HelperActionBody.TextInput, Text = "a-b" }));
        Assert.Equal(new[] { 30, 30, 30 }, env.Sleeps); // 3 文字。IME を戻さないので、戻す前の待ちは無い
        Assert.Single(env.TypingRequests);
    }

    [Fact]
    public void Text_Jitter_AddsZeroToRangeToEachInterval()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(true, 5, 30, 20) };
        var maxes = new List<int>();
        var values = new Queue<int>(new[] { 0, 5, 3 });
        new ActionExecutor(env, max => { maxes.Add(max); return values.Dequeue(); })
            .Execute(Press(new HelperActionBody { Type = HelperActionBody.TextInput, Text = "abc" }));
        Assert.Equal(new[] { 30, 35, 33 }, env.Sleeps);
        Assert.All(maxes, m => Assert.Equal(6, m)); // 0〜5 ms(上限を含む)
    }

    [Fact]
    public void Text_ZeroInterval_NoJitter_DoesNotSleep()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(false, 5, 0, 20) };
        new ActionExecutor(env).Execute(Press(new HelperActionBody { Type = HelperActionBody.TextInput, Text = "ab" }));
        Assert.Empty(env.Sleeps);
    }

    [Fact]
    public void Text_ImeOffDuring_WaitsOnceBeforeRestore()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(false, 5, 10, 25) };
        new ActionExecutor(env).Execute(Press(new HelperActionBody { Type = HelperActionBody.TextInput, Text = "abc", ImeOffDuring = true }));
        Assert.Equal(new[] { 10, 10, 10, 25 }, env.Sleeps); // 文字数によらず、戻す前に 1 回
        Assert.Equal(new[] { ImeTarget.OffRemember, ImeTarget.Restore }, env.Imes.Select(i => i.Target));
    }

    [Fact]
    public void Text_ImeRestoreFalse_LeavesImeOff_AndDoesNotWait()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(false, 5, 10, 25) };
        new ActionExecutor(env).Execute(Press(new HelperActionBody { Type = HelperActionBody.TextInput, Text = "ab", ImeOffDuring = true, ImeRestore = false }));
        Assert.Equal(new[] { 10, 10 }, env.Sleeps);
        Assert.Equal(new[] { ImeTarget.Off }, env.Imes.Select(i => i.Target)); // 戻さないので、一時的な OFF ではない
    }

    [Fact]
    public void Text_ImeRestoreFalse_WithoutImeOffDuring_IsIgnored()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(false, 5, 0, 25) };
        new ActionExecutor(env).Execute(Press(new HelperActionBody { Type = HelperActionBody.TextInput, Text = "ab", ImeRestore = false }));
        Assert.Empty(env.Imes);
        Assert.Empty(env.Sleeps);
    }

    [Fact]
    public void Sequence_WaitsBeforeImeOp_MinusExplicitDelay_AndNoJitterOnDelay()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(true, 5, 0, 30) };
        var body = new HelperActionBody
        {
            Type = HelperActionBody.Sequence,
            Steps = new() { new HelperStep { Text = "abc" }, new HelperStep { DelayMs = 0 }, new HelperStep { Ime = "on" } },
        };
        new ActionExecutor(env, _ => 0).Execute(Press(body));
        Assert.Equal(new[] { 30 }, env.Sleeps); // 間隔 0・揺らぎ 0。待ち 0 は何もしない。IME の前に 1 回だけ 30 ms

        env.Sleeps.Clear();
        body.Steps[1].DelayMs = 20;
        new ActionExecutor(env, _ => 0).Execute(Press(body));
        Assert.Equal(new[] { 20, 10 }, env.Sleeps); // 明示の待ち(揺らぎなし)の分は、引く
    }

    [Fact]
    public void Sequence_NoTextBeforeIme_DoesNotWait_AndDoesNotResolveTyping()
    {
        var env = new FakeEnv { Typing = new TextTypingProfile(false, 5, 30, 30) };
        var body = new HelperActionBody { Type = HelperActionBody.Sequence, Steps = new() { new HelperStep { Key = "KC_A" }, new HelperStep { Ime = "off" } } };
        new ActionExecutor(env).Execute(Press(body));
        Assert.Empty(env.Sleeps);
        Assert.Empty(env.TypingRequests);
    }

    [Fact]
    public void ActionEnvironment_DefaultTypingFor_IsBuiltInDefault()
    {
        IActionEnvironment env = new HelperImeDefaultEnv();
        Assert.Equal(TextTypingProfile.Default, env.TypingFor(Press(new HelperActionBody { Type = HelperActionBody.TextInput, Text = "a" })));
    }

    private sealed class HelperImeDefaultEnv : IActionEnvironment
    {
        public void Send(InputOp op) { }
        public bool Sleep(int milliseconds) => true;
        public void Shell(string path, string? args, string? workDir) { }
        public void TogglePause() { }
        public void Layer(LayerRequest request) { }
        public void Log(string message) { }
    }

    [Fact]
    public void Launch_RunsOnPress_ExpandsEnvironment_IgnoresReleaseAndRepeat()
    {
        var env = new FakeEnv();
        var ex = new ActionExecutor(env);
        var body = new HelperActionBody { Type = HelperActionBody.Launch, Path = "%SystemRoot%\\notepad.exe", Args = "a.txt", WorkDir = "C:\\w" };

        ex.Execute(Press(body));
        ex.Execute(Press(body, repeat: true));
        ex.Execute(Release(body));

        var shell = Assert.Single(env.Shells);
        Assert.EndsWith("notepad.exe", shell.Path);
        Assert.DoesNotContain("%", shell.Path);
        Assert.Equal("a.txt", shell.Args);
        Assert.Equal("C:\\w", shell.WorkDir);
    }

    [Fact]
    public void Open_PassesNoArguments_AndEmptyPathIsLogged()
    {
        var env = new FakeEnv();
        var ex = new ActionExecutor(env);
        ex.Execute(Press(new HelperActionBody { Type = HelperActionBody.Open, Path = "https://example.com", Args = "ignored" }));
        Assert.Null(env.Shells.Single().Args);

        ex.Execute(Press(new HelperActionBody { Type = HelperActionBody.Open, Path = " " }));
        Assert.Single(env.Shells);
        Assert.Single(env.Log);
    }

    [Fact]
    public void Sequence_RunsStepsOnPress_AndReleaseStepsOnRelease()
    {
        var env = new FakeEnv();
        var ex = new ActionExecutor(env);
        var body = new HelperActionBody
        {
            Type = HelperActionBody.Sequence,
            Steps = new() { new HelperStep { Mouse = "Left", MouseAction = "Down" }, new HelperStep { DelayMs = 30 }, new HelperStep { Key = "KC_A" } },
            ReleaseSteps = new() { new HelperStep { Mouse = "Left", MouseAction = "Up" } },
        };

        ex.Execute(Press(body));
        Assert.Equal(new[] { 30 }, env.Sleeps);
        Assert.Equal(3, env.Sent.Count);
        Assert.Equal(new InputOp(InputKind.MouseButton, HelperMouseButtons.Left), env.Sent[0]);

        env.Sent.Clear();
        ex.Execute(Release(body));
        Assert.Equal(new[] { new InputOp(InputKind.MouseButton, HelperMouseButtons.Left, Up: true) }, env.Sent);
    }

    // ------------------------------------------------------------------
    // 修飾キーを隠す（Ctrl+F1 などのトリガーで Sequence を動かすとき）
    // ------------------------------------------------------------------

    private const byte LCtrlBit = 1 << 0, LAltBit = 1 << 2, RCtrlBit = 1 << 4;

    private static HelperActionBody KeyA() => new()
    {
        Type = HelperActionBody.Sequence,
        Steps = new() { new HelperStep { Key = "KC_A" } },
    };

    private static InputOp Mod(int bit, bool up) => new(InputKind.Key, Kasane.Keycodes.KeycodeTable.ModifierScanCodes[bit], Up: up);

    [Fact]
    public void Sequence_Suppressed_ReleasesModifierThenRestoresIfStillHeld()
    {
        var env = new FakeEnv { Physical = LCtrlBit };
        int done = 0;
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit, Done = () => done++ });

        var a = Kasane.Keycodes.KeycodeTable.TryResolveBaseKey("KC_A", out ushort sc) ? sc : (ushort)0;
        Assert.Equal(new[]
        {
            Mod(0, up: true),
            new InputOp(InputKind.Key, a), new InputOp(InputKind.Key, a, Up: true),
            Mod(0, up: false),
        }, env.Sent);
        Assert.Equal(1, done);
    }

    [Fact]
    public void Sequence_Suppressed_DoesNotRestoreModifierReleasedDuringSequence()
    {
        var env = new FakeEnv { Physical = 0 }; // 実行の間に、物理的に離された
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });

        Assert.Equal(Mod(0, up: true), env.Sent[0]);
        Assert.DoesNotContain(Mod(0, up: false), env.Sent);
    }

    [Fact]
    public void Sequence_Suppressed_OnlyRestoresTheSideStillHeld()
    {
        var env = new FakeEnv { Physical = RCtrlBit };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = (byte)(LCtrlBit | RCtrlBit) });

        Assert.Contains(Mod(4, up: false), env.Sent);
        Assert.DoesNotContain(Mod(0, up: false), env.Sent);
    }

    [Fact]
    public void Sequence_Suppressed_AltIsNeutralizedBeforeReleaseAndAfterRestore()
    {
        var env = new FakeEnv { Physical = LAltBit };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LAltBit });

        var dummy = new InputOp(InputKind.Key, 0x0074);
        var dummyUp = dummy with { Up = true };
        Assert.Equal(new[] { dummy, dummyUp, Mod(2, up: true) }, env.Sent.Take(3));
        Assert.Equal(new[] { Mod(2, up: false), dummy, dummyUp }, env.Sent.TakeLast(3));
    }

    [Fact]
    public void Sequence_Suppressed_WaitsBeforeRepressingModifier()
    {
        var env = new FakeEnv { Physical = LCtrlBit };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });

        Assert.NotEmpty(env.Sleeps); // 離してから押し直すまで、間隔をあける（Clibor の Ctrl 2 回押し対策）
        Assert.Equal(Mod(0, up: false), env.Sent.Last());
    }

    [Fact]
    public void Sequence_Suppressed_UsesTheDelayFromTheEnvironment_ZeroMeansNoWait()
    {
        var env = new FakeEnv { Physical = LCtrlBit, Repress = 0 };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });

        Assert.Empty(env.Sleeps);
        Assert.Equal(Mod(0, up: false), env.Sent.Last());
    }

    [Fact]
    public void Sequence_Suppressed_UsesTheDelayFromTheEnvironment_ShortDelayEndsQuickly()
    {
        // 既定の 600ms なら、最初の待ちは 20ms 刻み。環境が 15ms と答えれば、15ms 以内で終わる。
        var env = new FakeEnv { Physical = LCtrlBit, Repress = 15 };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });

        Assert.NotEmpty(env.Sleeps);
        Assert.All(env.Sleeps, s => Assert.InRange(s, 1, 15));
        Assert.Equal(Mod(0, up: false), env.Sent.Last());
    }

    [Fact]
    public void Sequence_Suppressed_TellsEnvironmentWhileModifiersAreHidden()
    {
        var env = new FakeEnv { Physical = LCtrlBit };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });

        // 隠した直後に true、押し直す直前に false（その後で押し直す）。待ちの間は隠したまま。
        Assert.Equal(new[] { (LCtrlBit, true), (LCtrlBit, false) }, env.HiddenCalls);
    }

    [Fact]
    public void Sequence_Suppressed_DoesNotRepressWhenUserReleasedDuringWait()
    {
        var env = new FakeEnv { Physical = LCtrlBit };
        env.OnSleep = () => env.Physical = 0;
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });

        Assert.DoesNotContain(Mod(0, up: false), env.Sent);
    }

    [Fact]
    public void Sequence_Suppressed_ReleasesAgainWhenUserReleasedWhileRepressing()
    {
        var env = new FakeEnv { Physical = LCtrlBit };
        // 押し直しを送った瞬間に、ユーザーが離していた（物理の解放が、押し直しの直前に届いた）
        env.OnSend = op => { if (op.Equals(Mod(0, up: false))) env.Physical = 0; };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });

        Assert.Equal(new[] { Mod(0, up: false), Mod(0, up: true) }, env.Sent.TakeLast(2));
    }

    [Fact]
    public void Sequence_Suppressed_AltReleasedWhileRepressing_NeutralizerComesBeforeRelease()
    {
        var env = new FakeEnv { Physical = LAltBit };
        env.OnSend = op => { if (op.Equals(Mod(2, up: false))) env.Physical = 0; };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LAltBit });

        var dummy = new InputOp(InputKind.Key, 0x0074);
        Assert.Equal(new[] { Mod(2, up: false), dummy, dummy with { Up = true }, Mod(2, up: true) }, env.Sent.TakeLast(4));
    }

    [Fact]
    public void Sequence_Suppressed_HiddenMarkIsLoweredAfterRepressAndNeutralizer()
    {
        var env = new FakeEnv { Physical = LAltBit };
        int sentWhenLowered = -1;
        env.OnHidden = (keys, hidden) => { if (!hidden) sentWhenLowered = env.Sent.Count; };
        new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LAltBit });

        // 押し直し・0x74↓↑ を送ったあとで下ろす
        Assert.Equal(env.Sent.Count, sentWhenLowered);
    }

    [Fact]
    public void Sequence_Suppressed_NoWaitWhenDelayIsZero()
    {
        var old = ActionExecutor.ModifierRepressDelayMs;
        try
        {
            ActionExecutor.ModifierRepressDelayMs = 0;
            var env = new FakeEnv { Physical = LCtrlBit };
            new ActionExecutor(env).Execute(Press(KeyA()) with { SuppressKeys = LCtrlBit });
            Assert.Empty(env.Sleeps);
            Assert.Equal(Mod(0, up: false), env.Sent.Last());
        }
        finally { ActionExecutor.ModifierRepressDelayMs = old; }
    }

    [Fact]
    public void Sequence_Suppressed_RestoresAndSignalsDoneEvenWhenCancelled()
    {
        var env = new FakeEnv { Physical = LCtrlBit, SleepResult = false };
        var body = new HelperActionBody
        {
            Type = HelperActionBody.Sequence,
            Steps = new() { new HelperStep { DelayMs = 50 }, new HelperStep { Key = "KC_A" } },
        };
        int done = 0;
        new ActionExecutor(env).Execute(Press(body) with { SuppressKeys = LCtrlBit, Done = () => done++ });

        Assert.Equal(Mod(0, up: false), env.Sent.Last());
        Assert.Equal(1, done);
    }

    [Fact]
    public void Sequence_NotSuppressedWhenNoKeysOrOnRelease()
    {
        var env = new FakeEnv { Physical = LCtrlBit };
        var ex = new ActionExecutor(env);
        var body = KeyA();
        body.ReleaseSteps = new() { new HelperStep { Key = "KC_B" } };

        ex.Execute(Press(body));
        Assert.DoesNotContain(Mod(0, up: true), env.Sent);

        env.Sent.Clear();
        ex.Execute(Release(body) with { SuppressKeys = LCtrlBit });
        Assert.DoesNotContain(Mod(0, up: true), env.Sent);
    }

    [Fact]
    public void KeepMods_IsSavedOnlyWhenSet()
    {
        var plain = new HelperConfig { Triggers = { new HelperTrigger { Key = "KC_F1", Mods = "MOD_LCTL", Action = KeyA() } } };
        Assert.DoesNotContain("KeepMods", plain.ToJson());

        var keep = KeyA();
        keep.KeepMods = true;
        var json = new HelperConfig { Triggers = { new HelperTrigger { Key = "KC_F1", Mods = "MOD_LCTL", Action = keep } } }.ToJson();
        Assert.Contains("KeepMods", json);
        Assert.True(HelperConfig.FromJson(json)!.Triggers[0].Action.KeepMods);
    }

    [Fact]
    public void Sequence_RepeatOnlyWhenAsked()
    {
        var env = new FakeEnv();
        var ex = new ActionExecutor(env);
        var once = new HelperActionBody { Type = HelperActionBody.Sequence, Steps = new() { new HelperStep { Key = "KC_A" } } };
        var repeating = new HelperActionBody { Type = HelperActionBody.Sequence, Repeat = true, Steps = once.Steps };

        ex.Execute(Press(once, repeat: true));
        Assert.Empty(env.Sent);
        ex.Execute(Press(repeating, repeat: true));
        Assert.Equal(2, env.Sent.Count);
    }

    [Fact]
    public void Sequence_StopsWhenSleepIsInterrupted()
    {
        var env = new FakeEnv { SleepResult = false };
        var ex = new ActionExecutor(env);
        var body = new HelperActionBody
        {
            Type = HelperActionBody.Sequence,
            Steps = new() { new HelperStep { Key = "KC_A" }, new HelperStep { DelayMs = 100 }, new HelperStep { Key = "KC_B" } },
        };
        ex.Execute(Press(body));
        Assert.Equal(2, env.Sent.Count); // KC_A の分だけ。待ちで打ち切り
    }

    [Fact]
    public void Sequence_LogsCompileErrors_ButRunsTheRest()
    {
        var env = new FakeEnv();
        new ActionExecutor(env).Execute(Press(new HelperActionBody
        {
            Type = HelperActionBody.Sequence,
            Steps = new() { new HelperStep { Key = "BOGUS" }, new HelperStep { Key = "KC_A" } },
        }));
        Assert.Single(env.Log);
        Assert.Equal(2, env.Sent.Count);
    }

    [Fact]
    public void AppLayer_OnOffToggle_AreRequestedOnPressOnly()
    {
        var env = new FakeEnv();
        var ex = new ActionExecutor(env);
        foreach (var (op, expected) in new[] { ("On", LayerOp.On), ("Off", LayerOp.Off), ("Toggle", LayerOp.Toggle), (null, LayerOp.On) })
        {
            env.Layers.Clear();
            var body = new HelperActionBody { Type = HelperActionBody.AppLayer, Layers = new() { 2, 2, 20, -1 }, LayerOp = op };
            ex.Execute(Press(body));
            ex.Execute(Release(body));
            var req = Assert.Single(env.Layers);
            Assert.Equal(expected, req.Op);
            Assert.Equal(new[] { 2 }, req.Layers);       // 範囲外と重複は除く
            Assert.Equal(Kb1, req.UniqId);
            Assert.Equal((ushort)(Kb1 >> 16), req.DeviceHash16);
        }
    }

    [Fact]
    public void AppLayer_Hold_OnWhilePressed_OffOnRelease_IgnoresRepeat()
    {
        var env = new FakeEnv();
        var ex = new ActionExecutor(env);
        var body = new HelperActionBody { Type = HelperActionBody.AppLayer, Layers = new() { 3 }, LayerOp = "hold", Repeat = true };

        ex.Execute(Press(body));
        ex.Execute(Press(body, repeat: true));
        ex.Execute(Release(body));

        Assert.Equal(new[] { LayerOp.On, LayerOp.Off }, env.Layers.Select(l => l.Op));
    }

    [Fact]
    public void AppLayer_WithoutLayers_IsLogged()
    {
        var env = new FakeEnv();
        new ActionExecutor(env).Execute(Press(new HelperActionBody { Type = HelperActionBody.AppLayer, Layers = new() }));
        Assert.Empty(env.Layers);
        Assert.Single(env.Log);
    }

    [Fact]
    public void PauseToggle_OnPressOnly_AndUnknownTypeIsLogged()
    {
        var env = new FakeEnv();
        var ex = new ActionExecutor(env);
        var pause = new HelperActionBody { Type = HelperActionBody.PauseToggle };
        ex.Execute(Press(pause));
        ex.Execute(Release(pause));
        Assert.Equal(1, env.PauseToggles);

        ex.Execute(Press(new HelperActionBody { Type = "Teleport" }));
        Assert.Single(env.Log);
    }

    [Fact]
    public void AppLayer_WithoutLayers_LogsOnPressOnly()
    {
        var env = new FakeEnv();
        var body = new HelperActionBody { Type = HelperActionBody.AppLayer, Layers = new() };
        var ex = new ActionExecutor(env);
        ex.Execute(Press(body));
        ex.Execute(Release(body));
        Assert.Single(env.Log);
    }

    [Fact]
    public void NeedsRelease_OnlyForReleaseStepsAndHold()
    {
        Assert.False(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.Launch }));
        Assert.False(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.Open }));
        Assert.False(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.PauseToggle }));
        Assert.False(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.Sequence, Steps = new() { new HelperStep { Key = "KC_A" } } }));
        Assert.False(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.Sequence, ReleaseSteps = new() }));
        Assert.True(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.Sequence, ReleaseSteps = new() { new HelperStep { Key = "KC_A" } } }));
        Assert.False(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.AppLayer, LayerOp = "Toggle" }));
        Assert.True(ActionExecutor.NeedsRelease(new HelperActionBody { Type = HelperActionBody.AppLayer, LayerOp = "hold" }));
        Assert.False(ActionExecutor.NeedsRelease(new HelperActionBody { Type = "Teleport" }));
    }

    // ------------------------------------------------------------------
    // ヘルパーイベントの時刻
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(4_700_796L, 4_700_808u, false)]   // 実機: ドライバの時刻が 12ms 先（TickCount64 の刻みの差）。古くない
    [InlineData(4_700_890L, 4_700_888u, false)]   // 2ms 前
    [InlineData(10_000L, 5_000u, false)]          // ちょうど StaleMs（5000ms）は、まだ古くない
    [InlineData(10_001L, 5_000u, true)]           // 5001ms 前は古い
    [InlineData(10_000L, 0u, true)]
    [InlineData(10_000L, 10_000u, false)]
    [InlineData(10_000L, 20_000u, false)]         // 10 秒先でも、古くはない（未来のイベントは通す）
    public void IsStale_UsesTheSignedDifference(long tick, uint timeMs, bool expected)
    {
        Assert.Equal(expected, HelperEventTiming.IsStale(tick, timeMs));
    }

    [Fact]
    public void IsStale_SurvivesThe32BitWrapAfter49Days()
    {
        long wrapped = (1L << 32) + 100;                 // TickCount64 は 64bit、TimeMs は 32bit で巻き戻っている
        Assert.False(HelperEventTiming.IsStale(wrapped, 90));
        Assert.False(HelperEventTiming.IsStale(wrapped, 112));
        Assert.True(HelperEventTiming.IsStale(wrapped, 0xFFFFFFFFu - 10_000));
        Assert.False(HelperEventTiming.IsStale((1L << 32) - 5, 3)); // 巻き戻る直前の TickCount64 と、巻き戻った直後の時刻
    }

    // ------------------------------------------------------------------
    // ActionLayerController
    // ------------------------------------------------------------------

    private sealed class FakeDevices : IDriverAccess
    {
        public List<DeviceInfo> Devices = new();
        public List<DeviceInfo> ListDevices() => Devices.ToList();
        public void SetEnabled(uint uniqId, bool enabled) { }
    }

    private static DeviceInfo Device(uint id, bool hasMap = true) => new(id, hasMap, true, 1, "HID\\VID_04FE");

    private long _now = 10_000;
    private AppLayerArbiterTests.FakeLayerDriver _driver = null!;
    private AppLayerArbiter _arbiter = null!;
    private FakeDevices _devices = null!;

    private ActionLayerController MakeLayers(params DeviceInfo[] devices)
    {
        _now = 10_000;
        _driver = new AppLayerArbiterTests.FakeLayerDriver();
        _arbiter = new AppLayerArbiter(_driver);
        _devices = new FakeDevices { Devices = devices.ToList() };
        return new ActionLayerController(_arbiter, _devices, () => _now);
    }

    private static LayerRequest Req(uint id, LayerOp op, params int[] layers) => new(id, (ushort)(id >> 16), layers, op);

    [Fact]
    public void Layers_On_Off_Toggle()
    {
        var c = MakeLayers(Device(Kb1));
        c.Request(Req(Kb1, LayerOp.On, 2));
        c.Tick(true);
        Assert.True(_driver.Bit(Kb1, 2));

        c.Request(Req(Kb1, LayerOp.Toggle, 2));
        c.Tick(true);
        Assert.False(_driver.Bit(Kb1, 2));
        Assert.False(_arbiter.Holding); // 何も立てていないので、ハンドルを手放す

        c.Request(Req(Kb1, LayerOp.Toggle, 2));
        c.Request(Req(Kb1, LayerOp.On, 3));
        c.Tick(true);
        Assert.True(_driver.Bit(Kb1, 2));
        Assert.True(_driver.Bit(Kb1, 3));

        c.Request(Req(Kb1, LayerOp.Off, 2));
        c.Tick(true);
        Assert.False(_driver.Bit(Kb1, 2));
        Assert.True(_driver.Bit(Kb1, 3));
    }

    [Fact]
    public void Layers_CoexistWithOtherSources()
    {
        var c = MakeLayers(Device(Kb1));
        _arbiter.SetBit("ime", Kb1, 1, true);
        _arbiter.SetSource("rule", new[] { (Kb1, 3) });

        c.Request(Req(Kb1, LayerOp.On, 3));
        c.Tick(true);
        c.Request(Req(Kb1, LayerOp.Off, 3));
        c.Tick(true);

        Assert.True(_driver.Bit(Kb1, 1));   // IME 連動の分は残る
        Assert.True(_driver.Bit(Kb1, 3));   // 前面のアプリの規則の分も残る
    }

    [Fact]
    public void Layers_UnknownKeyboard_TargetsByHashOrAll()
    {
        var c = MakeLayers(Device(Kb1), Device(Kb2), Device(0x11110000, hasMap: false));

        c.Request(new LayerRequest(0, (ushort)(Kb2 >> 16), new[] { 4 }, LayerOp.On)); // ハッシュだけ
        c.Tick(true);
        Assert.True(_driver.Bit(Kb2, 4));
        Assert.False(_driver.Bit(Kb1, 4));

        c.Request(new LayerRequest(0, 0, new[] { 5 }, LayerOp.On)); // 何も分からない = レイヤーマップのある全キーボード
        c.Tick(true);
        Assert.True(_driver.Bit(Kb1, 5));
        Assert.True(_driver.Bit(Kb2, 5));
        Assert.False(_driver.Bit(0x11110000, 5));
    }

    [Fact]
    public void Layers_Inactive_ClearsHeldAndDropsRequests()
    {
        var c = MakeLayers(Device(Kb1));
        c.Request(Req(Kb1, LayerOp.On, 2));
        c.Tick(true);
        Assert.True(_driver.Bit(Kb1, 2));

        c.Request(Req(Kb1, LayerOp.On, 3));
        c.Tick(false); // ロック・一時停止
        Assert.False(_driver.Bit(Kb1, 2));
        Assert.False(_driver.Bit(Kb1, 3));
        Assert.Empty(c.Held);

        c.Tick(true);  // 解除されても、捨てた依頼は戻らない
        Assert.False(_driver.Bit(Kb1, 3));
    }

    [Fact]
    public void Layers_VerifyRestoresBitsLostByReconnect_OnTheInterval()
    {
        var c = MakeLayers(Device(Kb1));
        c.Request(Req(Kb1, LayerOp.On, 2));
        c.Tick(true);

        _driver.Bits.Clear(); // キーボードの再接続で消えた
        c.Tick(true);
        Assert.False(_driver.Bit(Kb1, 2)); // まだ間隔内

        _now += ActionLayerController.VerifyIntervalMs;
        c.Tick(true);
        Assert.True(_driver.Bit(Kb1, 2));
    }

    [Fact]
    public void Layers_DueInMs_ReflectsPendingAndHeld()
    {
        var c = MakeLayers(Device(Kb1));
        Assert.Null(c.DueInMs);
        c.Request(Req(Kb1, LayerOp.On, 2));
        Assert.Equal(0L, c.DueInMs);
        c.Tick(true);
        Assert.Equal(ActionLayerController.VerifyIntervalMs, c.DueInMs);
        c.Shutdown();
        Assert.Null(c.DueInMs);
        Assert.False(_driver.Bit(Kb1, 2));
    }
}

/// <summary>ヘルパー動作の種類「文字列」（Text）: 設定した文字列を、そのまま入力する。</summary>
public class HelperTextActionTests
{
    private sealed class Env : IActionEnvironment
    {
        public List<InputOp> Sent = new();
        public byte Physical;
        public void Send(InputOp op) => Sent.Add(op);
        public bool Sleep(int milliseconds) => true;
        public void Shell(string path, string? args, string? workDir) { }
        public void TogglePause() { }
        public void Layer(LayerRequest request) { }
        void IActionEnvironment.Log(string message) { }
        byte IActionEnvironment.PhysicalKeys() => Physical;
    }

    private static HelperActionBody TextBody(string text) => new() { Type = HelperActionBody.TextInput, Text = text };
    private static ActionRequest Press(HelperActionBody b) => new(b, 1, 1, false, false);

    [Fact]
    public void SendsTheStringAsIs_EachCharacterAsUnicode()
    {
        var env = new Env();
        new ActionExecutor(env).Execute(Press(TextBody("Apple 漢字")));

        var chars = env.Sent.Where(o => o.Kind == InputKind.Unicode && !o.Up).Select(o => (char)o.Value).ToArray();
        Assert.Equal("Apple 漢字", new string(chars));
        Assert.Equal(env.Sent.Count / 2, env.Sent.Count(o => o.Up)); // 1文字ごとに押下と解放
    }

    [Fact]
    public void BackslashIsNotAnEscape()
    {
        var env = new Env();
        new ActionExecutor(env).Execute(Press(TextBody(@"C:\tmp\n")));

        var chars = env.Sent.Where(o => o.Kind == InputKind.Unicode && !o.Up).Select(o => (char)o.Value).ToArray();
        Assert.Equal(@"C:\tmp\n", new string(chars));
    }

    [Fact]
    public void NewlineBecomesEnter_AndReleaseSendsNothing()
    {
        var env = new Env();
        var ex = new ActionExecutor(env);
        ex.Execute(Press(TextBody("a\r\nb")));
        Assert.Contains(env.Sent, o => o.Kind == InputKind.Key && o.Value == 0x001C && !o.Up); // Enter（CRLF は1回）
        Assert.Single(env.Sent, o => o.Kind == InputKind.Key && o.Value == 0x001C && !o.Up);

        env.Sent.Clear();
        ex.Execute(new ActionRequest(TextBody("a"), 1, 1, true, false)); // 解放
        Assert.Empty(env.Sent);
    }

    [Fact]
    public void Trigger_HidesTheModifiersWhileTyping_LikeSequence()
    {
        var env = new Env { Physical = 1 }; // 左Ctrl
        new ActionExecutor(env).Execute(Press(TextBody("a")) with { SuppressKeys = 1 });

        Assert.Equal(new InputOp(InputKind.Key, Kasane.Keycodes.KeycodeTable.ModifierScanCodes[0], Up: true), env.Sent.First());
        Assert.Equal(new InputOp(InputKind.Key, Kasane.Keycodes.KeycodeTable.ModifierScanCodes[0]), env.Sent.Last());
    }

    [Fact]
    public void Validation_EmptyAndTooLongAreErrors()
    {
        var errors = new List<string>();
        HelperSettingsModel.ValidateBody(TextBody(""), "x", errors);
        Assert.Contains(errors, e => e.Contains("空"));

        errors.Clear();
        HelperSettingsModel.ValidateBody(TextBody(new string('a', HelperActionBody.MaxTextLength + 1)), "x", errors);
        Assert.Contains(errors, e => e.Contains("長すぎ"));

        errors.Clear();
        HelperSettingsModel.ValidateBody(TextBody(new string('あ', HelperActionBody.MaxTextLength)), "x", errors);
        Assert.Empty(errors);
    }

    [Fact]
    public void RoundTripsThroughJson_AndSummaryShowsTheText()
    {
        var cfg = new HelperConfig { Triggers = { new HelperTrigger { Key = "KC_F1", Mods = "MOD_LCTL", Action = TextBody("Apple 漢字") } } };
        var json = cfg.ToJson();
        Assert.Contains("\"Type\": \"Text\"", json);
        var back = HelperConfig.FromJson(json)!;
        Assert.Equal("Apple 漢字", back.Triggers[0].Action.Text);
        Assert.Contains("Apple 漢字", HelperSummary.Body(back.Triggers[0].Action));
    }

    [Fact]
    public void LongTextIsShortenedInTheSummary() =>
        Assert.EndsWith("…", HelperSummary.Body(TextBody(new string('x', 100))).Replace("(繰り返す)", ""));
}
