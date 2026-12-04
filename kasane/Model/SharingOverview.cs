using System.Globalization;
using Kasane.Interop;

namespace Kasane.Model;

/// <summary>共有範囲の一覧のグループの種類（出す順）。</summary>
public enum SharingGroupKind
{
    /// <summary>すべてのキーボードで共有。全キーボードが 1 つの設定を使う。</summary>
    Global,
    /// <summary>同じ型番で共有（型番を取れたもの）。同じ型番のキーボードが 1 つの設定を使う。</summary>
    Model,
    /// <summary>同じ型番で共有だが、型番（ModelKey）を取れないもの。ドライバは、この 1 台だけの保存先にする。</summary>
    ModelUnknown,
    /// <summary>この 1 台だけ。</summary>
    Instance,
}

/// <param name="Marks">行の印（メイン、ON・OFF・設定なし、いま選んでいる）。画面は、角括弧の中に「・」でつなぐ。</param>
public sealed record SharingRow(uint UniqId, string Name, string ToolTip, IReadOnlyList<string> Marks);

public sealed record SharingGroup(SharingGroupKind Kind, string Title, IReadOnlyList<SharingRow> Rows);

/// <summary>
/// 設定ダイアログの共有範囲タブの一覧（接続中のキーボードごとの共有範囲）の中身を作る。画面を持たないので、単体テストできる（2026-12-03）。
/// 保存先の考え方は、ドライバの BuildLayerMapsSubKeyPath と同じ（<see cref="SharedStore.KeyFor"/>）。
/// 共有範囲が同じキーボードは、ドライバの 1 つの設定を使うので、同じグループに並べる。
/// </summary>
public static class SharingOverview
{
    /// <param name="devices">接続中のキーボード（UniqId が 0 のものは除く）。</param>
    /// <param name="scopeOf">キーボードの共有範囲。取れないときは null（そのキーボードは一覧に出さない）。</param>
    /// <param name="nameOf">一覧に出す名前（短い名前）。</param>
    /// <param name="state">メインのキーボードの記録。</param>
    /// <param name="selectedUniqId">エディタで選んでいるキーボード（無ければ 0）。</param>
    public static List<SharingGroup> Build(IReadOnlyList<DeviceInfo> devices, Func<uint, DeviceScope?> scopeOf,
                                           Func<uint, string> nameOf, EditorState state, uint selectedUniqId)
    {
        var global = new List<SharingRow>();
        var models = new SortedDictionary<uint, List<SharingRow>>();
        var unknown = new List<SharingRow>();
        var instance = new List<SharingRow>();

        foreach (var d in devices.Where(d => d.UniqId != 0).OrderBy(d => d.UniqId))
        {
            if (scopeOf(d.UniqId) is not { } scope) continue;
            string? key = SharedStore.KeyFor(scope);
            bool isMain = key != null && state.MainFor(key) == d.UniqId;
            var row = new SharingRow(d.UniqId, nameOf(d.UniqId), ToolTipFor(d, scope), MarksFor(d, isMain, d.UniqId == selectedUniqId));

            if (scope.Binding == KbdLayerClient.BindingGlobal) global.Add(row);
            else if (scope.Binding == KbdLayerClient.BindingInstance) instance.Add(row);
            else if (scope.ModelKey != 0)
            {
                if (!models.TryGetValue(scope.ModelKey, out var list)) models[scope.ModelKey] = list = new List<SharingRow>();
                list.Add(row);
            }
            else unknown.Add(row);
        }

        var groups = new List<SharingGroup>();
        if (global.Count > 0)
            groups.Add(new SharingGroup(SharingGroupKind.Global,
                Loc.T($"すべてのキーボードで共有({global.Count} 台。1 つの設定を共有)",
                      $"Share across all keyboards ({global.Count}; they share one setting)"), global));
        foreach (var (modelKey, rows) in models)
            groups.Add(new SharingGroup(SharingGroupKind.Model,
                Loc.T($"同じ型番で共有(型番 {modelKey:X8}。{rows.Count} 台)",
                      $"Share across the same model (model {modelKey:X8}; {rows.Count})"), rows));
        if (unknown.Count > 0)
            groups.Add(new SharingGroup(SharingGroupKind.ModelUnknown,
                Loc.T($"同じ型番で共有(型番を取れないため、この 1 台だけの設定。{unknown.Count} 台)",
                      $"Share across the same model (the model could not be read, so each keyboard has its own settings; {unknown.Count})"), unknown));
        if (instance.Count > 0)
            groups.Add(new SharingGroup(SharingGroupKind.Instance,
                Loc.T($"この1台だけ({instance.Count} 台)", $"This keyboard only ({instance.Count})"), instance));
        return groups;
    }

    /// <summary>一覧に出すキーボードの台数（グループの行の合計）。</summary>
    public static int Count(IReadOnlyList<SharingGroup> groups) => groups.Sum(g => g.Rows.Count);

    private static List<string> MarksFor(DeviceInfo d, bool isMain, bool isSelected)
    {
        var marks = new List<string>();
        if (isMain) marks.Add(Loc.T("メイン", "main"));
        marks.Add(!d.HasLayerMap ? Loc.T("設定なし", "no settings") : d.Enabled ? "ON" : "OFF");
        if (isSelected) marks.Add(Loc.T("いま選んでいる", "selected now"));
        return marks;
    }

    private static string ToolTipFor(DeviceInfo d, DeviceScope scope)
    {
        string hw = string.IsNullOrEmpty(d.HardwareId) ? Loc.T("(ハードウェア ID なし)", "(no hardware ID)") : d.HardwareId;
        return $"{d.UniqId:X8}  {hw}\nInstanceKey {scope.InstanceKey:X8} / ModelKey {scope.ModelKey.ToString("X8", CultureInfo.InvariantCulture)}";
    }
}
