using System.Text;
using Kasane.Interop;
using Kasane.Model;
using Kasane.Model.Portable;
using Microsoft.Win32;

namespace Kasane.Tests;

/// <summary>優先キーボード（2026-11-29）: IOCTL の形、同じ機器の口のまとめ方、エクスポート、レジストリ、ヘルパー動作。</summary>
public class PriorityKeyboardTests : IDisposable
{
    private const string TestRoot = @"Software\kasane-tests\PriorityKeyboard";

    public PriorityKeyboardTests() => Cleanup();
    public void Dispose() => Cleanup();
    private static void Cleanup() => Registry.CurrentUser.DeleteSubKeyTree(TestRoot, throwOnMissingSubKey: false);

    // 実機の例（内蔵の PS/2 と、MI_00 と MI_01&Col03 の2つに見える外付け）。
    private const string InternalId = @"ACPI\PNP0303\4&1bd7f811&0";
    private const string InternalHw = @"ACPI\VEN_PNP&DEV_0303";
    private const string Ext0Id = @"HID\VID_3554&PID_F811&MI_00\9&2103e01a&0&0000";
    private const string Ext0Hw = @"HID\VID_3554&PID_F811&REV_0157&MI_00";
    private const string Ext1Id = @"HID\VID_3554&PID_F811&MI_01&Col03\9&854840f&0&0002";
    private const string Ext1Hw = @"HID\VID_3554&PID_F811&REV_0157&MI_01&Col03";
    private static readonly Guid Machine = new("00000000-0000-0000-FFFF-FFFFFFFFFFFF");
    private static readonly Guid ExtBox = new("35C555EA-EB98-11F1-91A9-000C29531736");

    private static PriorityDeviceState Dev(uint id, string instance, string hw, Guid? container, uint flags = 0, uint rank = KbdLayerClient.PriorityRankNone) =>
        new(id, flags | (container != null ? KbdLayerClient.PriorityDevHasContainer : 0), rank, container, instance, hw);

    // ---- IOCTL の形 ----

    [Fact]
    public void Policy_SizeMatchesTheDriver_AndRoundTrips()
    {
        var policy = new PriorityPolicy(true, PriorityMode.Priority, false, new[]
        {
            new PriorityEntry(PriorityMatch.Instance, Ext0Id),
            new PriorityEntry(PriorityMatch.Model, InternalHw),
        });
        var bytes = KbdLayerClient.SerializePriorityPolicy(policy);
        Assert.Equal(3252, bytes.Length); // 20 + 8 * (4 + 200 * 2)
        Assert.Equal(KbdLayerClient.PriorityPolicySize, bytes.Length);
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, 0));  // Version
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, 4));  // Enabled
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, 8));  // Mode = PRIORITY
        Assert.Equal(2u, BitConverter.ToUInt32(bytes, 16)); // EntryCount
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, 20 + 404)); // 2件目の Match = MODEL
        Assert.Equal(Ext0Id, Encoding.Unicode.GetString(bytes, 24, Ext0Id.Length * 2));
        Assert.Equal(0, bytes[24 + Ext0Id.Length * 2]); // NUL 終端

        var back = KbdLayerClient.ParsePriorityPolicy(bytes);
        Assert.True(back.Enabled);
        Assert.Equal(PriorityMode.Priority, back.Mode);
        Assert.False(back.AllowInternal);
        Assert.Equal(policy.Entries, back.Entries);
    }

    [Fact]
    public void Policy_AllowInternalIsFlagBit0()
    {
        var bytes = KbdLayerClient.SerializePriorityPolicy(new PriorityPolicy(true, PriorityMode.Allowlist, true, Array.Empty<PriorityEntry>()));
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, 12));
        Assert.True(KbdLayerClient.ParsePriorityPolicy(bytes).AllowInternal);
    }

    [Fact]
    public void Policy_RejectsTooManyEntriesAndBadIds()
    {
        var nine = Enumerable.Range(0, 9).Select(i => new PriorityEntry(PriorityMatch.Instance, $"ID{i}")).ToList();
        Assert.Throws<ArgumentException>(() => KbdLayerClient.SerializePriorityPolicy(new PriorityPolicy(true, PriorityMode.Priority, false, nine)));
        Assert.Throws<ArgumentException>(() => KbdLayerClient.SerializePriorityPolicy(
            new PriorityPolicy(true, PriorityMode.Priority, false, new[] { new PriorityEntry(PriorityMatch.Instance, "") })));
        Assert.Throws<ArgumentException>(() => KbdLayerClient.SerializePriorityPolicy(
            new PriorityPolicy(true, PriorityMode.Priority, false, new[] { new PriorityEntry(PriorityMatch.Instance, new string('A', 200)) })));
    }

    [Fact]
    public void State_ParsesDevicesAndContainer()
    {
        // KBDLAYER_PRIORITY_STATE_OUTPUT（16 バイト）+ KBDLAYER_PRIORITY_DEVICE_STATE（832 バイト）× 2
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms))
        {
            w.Write(1u); w.Write(1u); w.Write(2u); w.Write(0u);
            void Device(uint id, uint flags, uint rank, Guid g, string inst, string hw)
            {
                w.Write(id); w.Write(flags); w.Write(rank); w.Write(0u);
                w.Write(g.ToByteArray());
                var b = new byte[400]; Encoding.Unicode.GetBytes(inst).CopyTo(b, 0); w.Write(b);
                b = new byte[400]; Encoding.Unicode.GetBytes(hw).CopyTo(b, 0); w.Write(b);
            }
            Device(0xB33A0000, 0x01 | 0x04 | 0x08 | 0x10, KbdLayerClient.PriorityRankNone, Machine, InternalId, InternalHw);
            Device(0xA6660000, 0x04 | 0x10, 0, ExtBox, Ext0Id, Ext0Hw);
        }
        var state = KbdLayerClient.ParsePriorityState(ms.ToArray());
        Assert.True(state.Enabled);
        Assert.Equal(PriorityMode.Priority, state.Mode);
        Assert.Equal(2, state.Devices.Count);
        var built = state.Devices[0];
        Assert.True(built.IsInternal && built.HasInput && built.IsSuppressed && !built.IsVirtual);
        Assert.Equal(Machine, built.ContainerId);
        Assert.Null(built.EntryIndex);
        Assert.Equal(InternalId, built.InstanceId);
        Assert.Equal(0, state.Devices[1].EntryIndex);
        Assert.Equal(Ext0Hw, state.Devices[1].HardwareId);
    }

    [Fact]
    public void State_ShortBufferThrows()
    {
        var header = new byte[16];
        BitConverter.GetBytes(3u).CopyTo(header, 8); // 3台と書いてあるのに中身が無い
        Assert.Throws<InvalidOperationException>(() => KbdLayerClient.ParsePriorityState(header));
    }

    // ---- 同じ機器の口のまとめ方 ----

    [Fact]
    public void Group_MergesPortsWithTheSameContainer()
    {
        var groups = PriorityKeyboards.Group(new[]
        {
            Dev(0xB33A0000, InternalId, InternalHw, Machine, KbdLayerClient.PriorityDevInternal),
            Dev(0xA6660000, Ext0Id, Ext0Hw, ExtBox),
            Dev(0x2E2E0000, Ext1Id, Ext1Hw, ExtBox, KbdLayerClient.PriorityDevHasInput),
            Dev(0x11110000, @"ROOT\RDP_KBD\0000", @"ROOT\RDP_KBD", ExtBox, KbdLayerClient.PriorityDevVirtual), // 仮想はまとめない
            Dev(0x22220000, @"HID\X\1", @"HID\X", null),
        });
        Assert.Equal(4, groups.Count);
        Assert.True(groups[0].IsInternal);
        Assert.Equal(2, groups[1].Ports.Count);
        Assert.True(groups[1].HasInput);
        Assert.True(groups[2].IsVirtual);
        Assert.Single(groups[3].Ports);
    }

    [Fact]
    public void MakeEntry_PrefersThePortThatTyped_ThenMI00()
    {
        var typed = new PriorityKeyboard(new[] { Dev(1, Ext0Id, Ext0Hw, ExtBox), Dev(2, Ext1Id, Ext1Hw, ExtBox, KbdLayerClient.PriorityDevHasInput) });
        Assert.Equal(new PriorityEntry(PriorityMatch.Instance, Ext1Id), PriorityKeyboards.MakeEntry(typed, PriorityMatch.Instance));

        var idle = new PriorityKeyboard(new[] { Dev(2, Ext1Id, Ext1Hw, ExtBox), Dev(1, Ext0Id, Ext0Hw, ExtBox) });
        Assert.Equal(new PriorityEntry(PriorityMatch.Model, Ext0Hw), PriorityKeyboards.MakeEntry(idle, PriorityMatch.Model));

        var noId = new PriorityKeyboard(new[] { Dev(3, "", "", null) });
        Assert.Null(PriorityKeyboards.MakeEntry(noId, PriorityMatch.Instance));
    }

    [Fact]
    public void Matches_IgnoresCase_AndFindsTheGroup()
    {
        var entry = new PriorityEntry(PriorityMatch.Instance, Ext0Id.ToUpperInvariant());
        var groups = PriorityKeyboards.Group(new[] { Dev(1, Ext0Id, Ext0Hw, ExtBox), Dev(2, Ext1Id, Ext1Hw, ExtBox), Dev(3, InternalId, InternalHw, Machine) });
        var hits = PriorityKeyboards.MatchingKeyboards(entry, groups);
        Assert.Single(hits);
        Assert.Equal(2, hits[0].Ports.Count);
        Assert.False(PriorityKeyboards.Matches(new PriorityEntry(PriorityMatch.Model, Ext0Id), Dev(1, Ext0Id, Ext0Hw, ExtBox)));
    }

    [Fact]
    public void Validate_CatchesWhatTheDriverRejects()
    {
        Assert.Null(PriorityKeyboards.Validate(PriorityPolicy.Empty));
        Assert.Null(PriorityKeyboards.Validate(new PriorityPolicy(true, PriorityMode.Internal, false, Array.Empty<PriorityEntry>())));
        Assert.NotNull(PriorityKeyboards.Validate(new PriorityPolicy(true, PriorityMode.Priority, false, Array.Empty<PriorityEntry>())));
        Assert.NotNull(PriorityKeyboards.Validate(new PriorityPolicy(true, PriorityMode.Allowlist, false, Array.Empty<PriorityEntry>())));
        Assert.Null(PriorityKeyboards.Validate(new PriorityPolicy(true, PriorityMode.Allowlist, true, Array.Empty<PriorityEntry>())));
        Assert.Null(PriorityKeyboards.Validate(new PriorityPolicy(false, PriorityMode.Priority, false, Array.Empty<PriorityEntry>()))); // 無効なら登録が無くてよい
    }

    // ---- エクスポート・レジストリ ----

    [Fact]
    public void Portable_RoundTripsAndRejectsUnknownNames()
    {
        var policy = new PriorityPolicy(true, PriorityMode.Allowlist, true, new[] { new PriorityEntry(PriorityMatch.Model, Ext0Hw) });
        var p = PortablePriorityConvert.From(policy);
        Assert.Equal("Allowlist", p.Mode);
        Assert.Equal("Model", p.Entries.Single().Match);
        var back = PortablePriorityConvert.To(p)!;
        Assert.Equal(policy.Mode, back.Mode);
        Assert.Equal(policy.Entries, back.Entries);
        Assert.True(back.AllowInternal && back.Enabled);

        Assert.Null(PortablePriorityConvert.To(new PortablePriority { Mode = "Teleport" }));
        Assert.Null(PortablePriorityConvert.To(new PortablePriority { Mode = "Priority", Enabled = true, Entries = { new() { Match = "Port", Id = "x" } } }));
        Assert.Null(PortablePriorityConvert.To(new PortablePriority { Mode = "Priority", Enabled = true })); // 登録が無い優先順位
    }

    [Fact]
    public void WritePriorityPolicy_WritesTheDriverValue()
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        var store = new PersistedSettings(hive, TestRoot + @"\LayerMaps");
        var policy = new PriorityPolicy(true, PriorityMode.Internal, false, Array.Empty<PriorityEntry>());
        store.WritePriorityPolicy(policy);
        using var key = Registry.CurrentUser.OpenSubKey(TestRoot)!;
        Assert.Equal(RegistryValueKind.Binary, key.GetValueKind("PriorityPolicy"));
        var bytes = (byte[])key.GetValue("PriorityPolicy")!;
        Assert.Equal(KbdLayerClient.SerializePriorityPolicy(policy), bytes);

        Assert.Throws<InvalidOperationException>(() => store.WritePriorityPolicy(new PriorityPolicy(true, PriorityMode.Priority, false, Array.Empty<PriorityEntry>())));
    }

    [Fact]
    public void InstallImport_WritesAnAllowlistTurnedOff()
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        var store = new PersistedSettings(hive, TestRoot + @"\LayerMaps");
        var recovery = new PortableRecovery
        {
            Priority = PortablePriorityConvert.From(new PriorityPolicy(true, PriorityMode.Allowlist, false, new[] { new PriorityEntry(PriorityMatch.Instance, Ext0Id) })),
        };
        var report = new PortableReport();
        Assert.Equal(0, DriverImport.ApplyRecovery(recovery, store, report));
        using var key = Registry.CurrentUser.OpenSubKey(TestRoot)!;
        var written = KbdLayerClient.ParsePriorityPolicy((byte[])key.GetValue("PriorityPolicy")!);
        Assert.False(written.Enabled); // ドライバの確認を通らないので、無効にして書く
        Assert.Equal(PriorityMode.Allowlist, written.Mode);
        Assert.Single(written.Entries);
    }

    // ---- ヘルパー動作 ----

    private sealed class PriorityEnv : IActionEnvironment
    {
        public List<PriorityOp> Ops = new();
        public void Send(InputOp op) { }
        public bool Sleep(int milliseconds) => true;
        public void Shell(string path, string? args, string? workDir) { }
        public void TogglePause() { }
        public void SetPriorityKeyboard(PriorityOp op) => Ops.Add(op);
        public void Layer(LayerRequest request) { }
        public void Log(string message) { }
    }

    [Fact]
    public void HelperAction_RunsOnPressOnly_WithTheOp()
    {
        var env = new PriorityEnv();
        var ex = new ActionExecutor(env);
        var body = new HelperActionBody { Type = HelperActionBody.PriorityKeyboard, PriorityOp = "Off" };
        ex.Execute(new ActionRequest(body, 1, 0, false, false));
        ex.Execute(new ActionRequest(body, 1, 0, false, true)); // オートリピートは繰り返さない
        ex.Execute(new ActionRequest(body, 1, 0, true, false));
        ex.Execute(new ActionRequest(new HelperActionBody { Type = HelperActionBody.PriorityKeyboard }, 1, 0, false, false));
        Assert.Equal(new[] { PriorityOp.Off, PriorityOp.Toggle }, env.Ops);
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData("toggle", true, false)]
    [InlineData("On", true, true)]
    [InlineData("off", false, false)]
    public void PriorityOps_Target(string? op, bool current, bool expected) =>
        Assert.Equal(expected, PriorityOps.Target(PriorityOps.Parse(op), current));

    [Fact]
    public void HelperAction_ValidatesTheOp()
    {
        var errors = new List<string>();
        HelperSettingsModel.ValidateBody(new HelperActionBody { Type = HelperActionBody.PriorityKeyboard, PriorityOp = "Toggle" }, "a", errors);
        Assert.Empty(errors);
        HelperSettingsModel.ValidateBody(new HelperActionBody { Type = HelperActionBody.PriorityKeyboard, PriorityOp = "Hold" }, "a", errors);
        Assert.Single(errors);
    }
}
