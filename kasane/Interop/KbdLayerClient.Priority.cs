using System.IO;
using System.Text;
using Loc = Kasane.Model.Loc;

namespace Kasane.Interop;

/// <summary>KBDLAYER_PRIORITY_MODE_*。</summary>
public enum PriorityMode : uint
{
    None = 0,
    /// <summary>登録した順に見て、使用中のうち最上位のキーボードだけを通す。</summary>
    Priority = 1,
    /// <summary>登録したキーボードだけを、常に通す。</summary>
    Allowlist = 2,
    /// <summary>外付けのキーボードを使っている間、内蔵キーボードを止める。</summary>
    Internal = 3,
}

/// <summary>KBDLAYER_PRIORITY_MATCH_*。</summary>
public enum PriorityMatch : uint
{
    /// <summary>デバイスインスタンスIDが同じ（この差し込み口のこの1台）。</summary>
    Instance = 0,
    /// <summary>HardwareId の先頭の文字列が同じ（同じ型番のすべて）。</summary>
    Model = 1,
}

public sealed record PriorityEntry(PriorityMatch Match, string Id);

/// <summary>KBDLAYER_PRIORITY_POLICY（ドライバ全体で1つ）。Entries の並び順が優先順位。</summary>
public sealed record PriorityPolicy(bool Enabled, PriorityMode Mode, bool AllowInternal, IReadOnlyList<PriorityEntry> Entries)
{
    public static PriorityPolicy Empty { get; } = new(false, PriorityMode.None, false, Array.Empty<PriorityEntry>());
}

/// <summary>KBDLAYER_PRIORITY_DEVICE_STATE（GET_PRIORITY_STATE の1台分）。</summary>
public sealed record PriorityDeviceState(uint UniqId, uint Flags, uint Rank, Guid? ContainerId, string InstanceId, string HardwareId)
{
    public bool IsInternal => (Flags & KbdLayerClient.PriorityDevInternal) != 0;
    public bool IsVirtual => (Flags & KbdLayerClient.PriorityDevVirtual) != 0;
    /// <summary>接続してから、その口で1回でもキーを押した。</summary>
    public bool HasInput => (Flags & KbdLayerClient.PriorityDevHasInput) != 0;
    public bool IsSuppressed => (Flags & KbdLayerClient.PriorityDevSuppressed) != 0;
    /// <summary>一致したエントリの位置（同じ機器の口でまとめた後）。一致しなければ null。</summary>
    public int? EntryIndex => Rank == KbdLayerClient.PriorityRankNone ? null : (int)Rank;
}

public sealed record PriorityState(bool Enabled, PriorityMode Mode, IReadOnlyList<PriorityDeviceState> Devices);

public sealed partial class KbdLayerClient
{
    // 優先キーボード（2026-11-29。driver/common/kbdlayer_ioctl.h の「優先キーボード」）。
    // ポリシーの書き換えは管理者のみ（FILE_WRITE_ACCESS）。有効・無効の切り替えは昇格していなくても呼べるが、
    // 許可リストのときはドライバが拒否する（ERROR_ACCESS_DENIED）。機能が入る前のドライバは ErrorInvalidFunction を返す。
    private static readonly uint IOCTL_GET_PRIORITY_POLICY = CtlCode(0x823, FILE_READ_ACCESS);
    private static readonly uint IOCTL_SET_PRIORITY_POLICY = CtlCode(0x824, FILE_WRITE_ACCESS);
    private static readonly uint IOCTL_SET_PRIORITY_ENABLED = CtlCode(0x825, FILE_READ_ACCESS);
    private static readonly uint IOCTL_GET_PRIORITY_STATE = CtlCode(0x826, FILE_READ_ACCESS);

    public const uint PriorityPolicyVersion = 1;      // KBDLAYER_PRIORITY_POLICY_VERSION
    public const int PriorityMaxEntries = 8;          // KBDLAYER_PRIORITY_MAX_ENTRIES
    public const int PriorityIdChars = 200;           // KBDLAYER_PRIORITY_ID_CHARS（終端のNULを含む）
    private const uint PriorityFlagAllowInternal = 1; // KBDLAYER_PRIORITY_FLAG_ALLOW_INTERNAL

    public const uint PriorityDevInternal = 0x01;     // KBDLAYER_PRIORITY_DEV_*
    public const uint PriorityDevVirtual = 0x02;
    public const uint PriorityDevHasInput = 0x04;
    public const uint PriorityDevSuppressed = 0x08;
    public const uint PriorityDevHasContainer = 0x10;
    public const uint PriorityRankNone = 0xFFFFFFFF;  // KBDLAYER_PRIORITY_RANK_NONE

    private const int PriorityEntrySize = 4 + PriorityIdChars * 2;
    /// <summary>sizeof(KBDLAYER_PRIORITY_POLICY)。IOCTL の入出力と、レジストリの Parameters\PriorityPolicy の値は、常にこのサイズ全体。</summary>
    public const int PriorityPolicySize = 20 + PriorityMaxEntries * PriorityEntrySize;
    private const int PriorityStateHeaderSize = 16;
    private const int PriorityDeviceStateSize = 16 + 16 + PriorityIdChars * 2 * 2;

    private const int ErrorBadCommand = 22;          // STATUS_INVALID_DEVICE_STATE
    private const int ErrorInsufficientBuffer = 122; // STATUS_BUFFER_TOO_SMALL

    public PriorityPolicy GetPriorityPolicy()
    {
        var data = Ioctl(Loc.T("優先キーボードの設定の取得", "Getting the priority keyboard settings"), IOCTL_GET_PRIORITY_POLICY, null, PriorityPolicySize);
        return ParsePriorityPolicy(data);
    }

    /// <summary>
    /// 全体を置き換えて保存する（管理者のみ）。許可リストで、今つながっているキーボードが1台も入力できなくなる設定は、
    /// ドライバが拒否する（決まった文面の KbdLayerException）。
    /// </summary>
    public void SetPriorityPolicy(PriorityPolicy policy)
    {
        var input = SerializePriorityPolicy(policy);
        try { Ioctl(Loc.T("優先キーボードの設定の保存", "Saving the priority keyboard settings"), IOCTL_SET_PRIORITY_POLICY, input, 0); }
        catch (KbdLayerException ex) when (ex.Win32Error == ErrorBadCommand)
        {
            throw new KbdLayerException(Loc.T(
                "この許可リストでは、今つながっているキーボードがどれも入力できなくなるため、保存しませんでした。今使っているキーボードを許可リストに入れてください。",
                "Not saved: with this allowlist, none of the keyboards connected now could type. Add the keyboard you are using to the allowlist."), ex.Win32Error, true);
        }
    }

    /// <summary>今の設定のまま、有効・無効だけを切り替えて保存する（昇格不要）。許可リストのときは、ドライバが拒否する。</summary>
    public void SetPriorityEnabled(bool enabled)
    {
        try
        {
            Ioctl(enabled ? Loc.T("優先キーボードを有効にする", "Turning the priority keyboard on") : Loc.T("優先キーボードを無効にする", "Turning the priority keyboard off"),
                IOCTL_SET_PRIORITY_ENABLED, BitConverter.GetBytes(enabled ? 1u : 0u), 0);
        }
        catch (KbdLayerException ex) when (ex.Win32Error == NativeMethods.ERROR_ACCESS_DENIED)
        {
            throw new KbdLayerException(Loc.T(
                "許可リストは、ここでは有効・無効を切り替えられません。管理者として起動した kasane の設定画面で変更してください。",
                "An allowlist can't be turned on or off here. Change it in the settings of kasane started as administrator."), ex.Win32Error, true);
        }
        catch (KbdLayerException ex) when (ex.Win32Error == ErrorBadCommand)
        {
            throw new KbdLayerException(Loc.T(
                "優先キーボードが設定されていないため、有効にできません。",
                "The priority keyboard is not set up, so it can't be turned on."), ex.Win32Error, true);
        }
    }

    /// <summary>ポリシーの有効・モードと、接続中のすべてのキーボード（ライセンスの状態に関わらず）の状態。</summary>
    public PriorityState GetPriorityState()
    {
        int size = PriorityStateHeaderSize + 16 * PriorityDeviceStateSize;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return ParsePriorityState(Ioctl(Loc.T("優先キーボードの状態の取得", "Getting the priority keyboard state"), IOCTL_GET_PRIORITY_STATE, null, size));
            }
            catch (KbdLayerException ex) when (ex.Win32Error == ErrorInsufficientBuffer && attempt < 3)
            {
                size *= 4; // 取得の間に台数が増えた
            }
        }
    }

    // ------------------------------------------------------------------
    // 形式（純粋な変換。単体テストできる）
    // ------------------------------------------------------------------

    /// <summary>
    /// KBDLAYER_PRIORITY_POLICY のバイト列。形の検証（個数・ID の長さ・空の ID）だけをここで行い、
    /// モードとエントリの組み合わせの検証はドライバに任せる（合わなければ ERROR_INVALID_PARAMETER で拒否される）。
    /// </summary>
    public static byte[] SerializePriorityPolicy(PriorityPolicy policy)
    {
        if (policy.Entries.Count > PriorityMaxEntries)
            throw new ArgumentException(Loc.T($"登録できるキーボードは{PriorityMaxEntries}台までです。", $"Up to {PriorityMaxEntries} keyboards can be registered."), nameof(policy));
        foreach (var e in policy.Entries)
        {
            if (string.IsNullOrEmpty(e.Id) || e.Id.Length >= PriorityIdChars)
                throw new ArgumentException(Loc.T($"キーボードの ID は1〜{PriorityIdChars - 1}文字です。", $"A keyboard ID must be 1 to {PriorityIdChars - 1} characters."), nameof(policy));
        }
        return Build(w =>
        {
            w.Write(PriorityPolicyVersion);
            w.Write(policy.Enabled ? 1u : 0u);
            w.Write((uint)policy.Mode);
            w.Write(policy.AllowInternal ? PriorityFlagAllowInternal : 0u);
            w.Write((uint)policy.Entries.Count);
            for (int i = 0; i < PriorityMaxEntries; i++)
            {
                var e = i < policy.Entries.Count ? policy.Entries[i] : null;
                w.Write((uint)(e?.Match ?? 0));
                var buf = new byte[PriorityIdChars * 2];
                if (e != null) Encoding.Unicode.GetBytes(e.Id).CopyTo(buf, 0);
                w.Write(buf);
            }
        });
    }

    public static PriorityPolicy ParsePriorityPolicy(byte[] data)
    {
        if (data.Length < PriorityPolicySize)
            throw new InvalidOperationException(Loc.T("優先キーボードの設定の長さが合いません。", "The priority keyboard settings have the wrong length."));
        using var r = new BinaryReader(new MemoryStream(data));
        r.ReadUInt32(); // Version
        bool enabled = r.ReadUInt32() != 0;
        uint mode = r.ReadUInt32();
        uint flags = r.ReadUInt32();
        int count = (int)Math.Min(r.ReadUInt32(), (uint)PriorityMaxEntries);
        var entries = new List<PriorityEntry>();
        for (int i = 0; i < PriorityMaxEntries; i++)
        {
            uint match = r.ReadUInt32();
            string id = ReadWideString(r, PriorityIdChars);
            if (i < count) entries.Add(new PriorityEntry(match == (uint)PriorityMatch.Model ? PriorityMatch.Model : PriorityMatch.Instance, id));
        }
        var m = Enum.IsDefined(typeof(PriorityMode), mode) ? (PriorityMode)mode : PriorityMode.None;
        return new PriorityPolicy(enabled, m, (flags & PriorityFlagAllowInternal) != 0, entries);
    }

    public static PriorityState ParsePriorityState(byte[] data)
    {
        if (data.Length < PriorityStateHeaderSize)
            throw new InvalidOperationException(Loc.T("優先キーボードの状態の長さが合いません。", "The priority keyboard state has the wrong length."));
        using var r = new BinaryReader(new MemoryStream(data));
        bool enabled = r.ReadUInt32() != 0;
        uint mode = r.ReadUInt32();
        int count = (int)r.ReadUInt32();
        r.ReadUInt32(); // Reserved
        if (count < 0 || data.Length < PriorityStateHeaderSize + (long)count * PriorityDeviceStateSize)
            throw new InvalidOperationException(Loc.T("優先キーボードの状態の長さが合いません。", "The priority keyboard state has the wrong length."));
        var devices = new List<PriorityDeviceState>();
        for (int i = 0; i < count; i++)
        {
            uint uniqId = r.ReadUInt32();
            uint flags = r.ReadUInt32();
            uint rank = r.ReadUInt32();
            r.ReadUInt32(); // Reserved
            var guid = new Guid(r.ReadBytes(16));
            string instanceId = ReadWideString(r, PriorityIdChars);
            string hardwareId = ReadWideString(r, PriorityIdChars);
            devices.Add(new PriorityDeviceState(uniqId, flags, rank, (flags & PriorityDevHasContainer) != 0 ? guid : null, instanceId, hardwareId));
        }
        var m = Enum.IsDefined(typeof(PriorityMode), mode) ? (PriorityMode)mode : PriorityMode.None;
        return new PriorityState(enabled, m, devices);
    }

    private static string ReadWideString(BinaryReader r, int chars)
    {
        var s = Encoding.Unicode.GetString(r.ReadBytes(chars * 2));
        int nul = s.IndexOf('\0');
        return nul >= 0 ? s[..nul] : s;
    }
}
