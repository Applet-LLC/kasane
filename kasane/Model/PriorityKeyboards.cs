using Kasane.Interop;

namespace Kasane.Model;

/// <summary>
/// 同じ機器の口（ContainerId が同じデバイス）をまとめた、画面上の1台のキーボード。ドライバも同じ単位で判定する
/// （1つのキーボードが MI_00 と MI_01&amp;Col03 のように複数のデバイスに見えても、順位と「使用中」を共有する）。
/// </summary>
public sealed record PriorityKeyboard(IReadOnlyList<PriorityDeviceState> Ports)
{
    /// <summary>登録に使う口。キーを押した口、次に MI_00 の口、無ければ先頭。</summary>
    public PriorityDeviceState Representative =>
        Ports.FirstOrDefault(p => p.HasInput)
        ?? Ports.FirstOrDefault(p => p.HardwareId.Contains("&MI_00", StringComparison.OrdinalIgnoreCase))
        ?? Ports[0];

    public bool IsInternal => Ports.Any(p => p.IsInternal);
    public bool IsVirtual => Ports.All(p => p.IsVirtual);
    public bool HasInput => Ports.Any(p => p.HasInput);
    public bool IsSuppressed => Ports.Any(p => p.IsSuppressed);
    /// <summary>一致したエントリの位置（0始まり）。一致しなければ null。</summary>
    public int? EntryIndex => Ports.Select(p => p.EntryIndex).Where(i => i != null).Min();
}

/// <summary>優先キーボードの設定画面の、純粋な処理（単体テストできる）。</summary>
public static class PriorityKeyboards
{
    /// <summary>接続中のデバイスを、同じ機器ごとにまとめる。ContainerId の無いデバイスと仮想のキーボードは、1つずつ。並びはドライバの順のまま。</summary>
    public static List<PriorityKeyboard> Group(IEnumerable<PriorityDeviceState> devices)
    {
        var result = new List<List<PriorityDeviceState>>();
        var byContainer = new Dictionary<Guid, List<PriorityDeviceState>>();
        foreach (var d in devices)
        {
            if (d.ContainerId is Guid g && !d.IsVirtual)
            {
                if (byContainer.TryGetValue(g, out var list)) { list.Add(d); continue; }
                list = new List<PriorityDeviceState> { d };
                byContainer[g] = list;
                result.Add(list);
            }
            else
            {
                result.Add(new List<PriorityDeviceState> { d });
            }
        }
        return result.Select(ports => new PriorityKeyboard(ports)).ToList();
    }

    /// <summary>このキーボードを登録するエントリ（この1台 = 代表の口のインスタンスID、同じ型番 = 代表の口の HardwareId）。ID が無ければ null。</summary>
    public static PriorityEntry? MakeEntry(PriorityKeyboard keyboard, PriorityMatch match)
    {
        var rep = keyboard.Representative;
        string id = match == PriorityMatch.Model ? rep.HardwareId : rep.InstanceId;
        if (string.IsNullOrEmpty(id) || id.Length >= KbdLayerClient.PriorityIdChars) return null;
        return new PriorityEntry(match, id);
    }

    /// <summary>エントリがこの口に一致するか（ドライバと同じく、大文字・小文字を区別しない完全一致）。</summary>
    public static bool Matches(PriorityEntry entry, PriorityDeviceState device)
    {
        string target = entry.Match == PriorityMatch.Model ? device.HardwareId : device.InstanceId;
        return target.Length > 0 && string.Equals(entry.Id, target, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>エントリが一致するキーボード（接続中のもの）。</summary>
    public static List<PriorityKeyboard> MatchingKeyboards(PriorityEntry entry, IEnumerable<PriorityKeyboard> keyboards) =>
        keyboards.Where(k => k.Ports.Any(p => Matches(entry, p))).ToList();

    /// <summary>
    /// 保存の前の確認（ドライバが拒否するものを、先に分かる言葉で出す）。問題が無ければ null。
    /// 許可リストで、今つながっているキーボードが1台も通らなくなる設定は、ドライバも拒否する。
    /// </summary>
    public static string? Validate(PriorityPolicy policy)
    {
        if (!policy.Enabled || policy.Mode == PriorityMode.None) return null;
        if (policy.Mode == PriorityMode.Priority && policy.Entries.Count == 0)
            return Loc.T("優先順位を使うには、キーボードを1台以上登録してください。", "To use priority order, register at least one keyboard.");
        if (policy.Mode == PriorityMode.Allowlist && policy.Entries.Count == 0 && !policy.AllowInternal)
            return Loc.T("許可リストを使うには、キーボードを1台以上登録するか、内蔵キーボードを許可してください。", "To use an allowlist, register at least one keyboard or allow the built-in keyboard.");
        if (policy.Entries.Count > KbdLayerClient.PriorityMaxEntries)
            return Loc.T($"登録できるキーボードは{KbdLayerClient.PriorityMaxEntries}台までです。", $"Up to {KbdLayerClient.PriorityMaxEntries} keyboards can be registered.");
        return null;
    }
}
