using Kasane.Keycodes;
using Kasane.Model;

namespace Kasane.Import.Qmk;

/// <summary>
/// 位置の対応表。QMK の keymap は LAYOUT の「何番目のキーか」で並び、kasane はスキャンコードで持つので、その橋渡しをする。
/// 位置 i のレイヤー 0 のキーコードから、物理キー（<see cref="Identity"/>。基本のキーのスキャンコード）を決める。
/// 作り方は 3 つ: 取り込むファイル自身のレイヤー 0（<see cref="FromKeymap"/>）、利用者が渡すテンプレートの keymap.json（同じ関数）、
/// ブリッジの出力（<see cref="FromBridge"/>。QMK のデータを読むのは、別プロセスのブリッジだけ）。
/// </summary>
public sealed class QmkBoardMap
{
    public string? Keyboard { get; init; }
    public string? Layout { get; init; }

    /// <summary>位置 → 物理キーのスキャンコード。QMK のファームウェアだけのキー（MO(1)・QK_BOOT など）は null。</summary>
    public List<ushort?> Identity { get; init; } = new();

    /// <summary>テンプレートのキーコード（レイヤー × 位置）。ファームウェアだけのキーを残すのに使う。</summary>
    public List<List<string>> Template { get; init; } = new();

    /// <summary>位置の数。</summary>
    public int Count => Identity.Count;

    /// <summary>キーボードの名前・レイアウトなどの出どころ（報告に出す）。</summary>
    public string Source { get; init; } = "";

    /// <summary>keymap.json（取り込むファイル自身か、テンプレート）から作る。</summary>
    public static QmkBoardMap FromKeymap(QmkKeymapData data, string source)
    {
        var map = new QmkBoardMap
        {
            Keyboard = data.Keyboard, Layout = data.Layout, Source = source,
            Template = data.Layers.Select(l => new List<string>(l)).ToList(),
        };
        var first = data.Layers[0];
        foreach (string code in first) map.Identity.Add(IdentityOf(code));
        return map;
    }

    /// <summary>ブリッジの describe の結果から作る（位置の数 = keys の数。defaultKeymap のレイヤー 0 から物理キーを決める）。</summary>
    public static QmkBoardMap FromBridge(string keyboard, string layout, IReadOnlyList<string> layer0, IReadOnlyList<IReadOnlyList<string>> layers)
    {
        var map = new QmkBoardMap
        {
            Keyboard = keyboard, Layout = layout, Source = "bridge",
            Template = layers.Select(l => new List<string>(l)).ToList(),
        };
        foreach (string code in layer0) map.Identity.Add(IdentityOf(code));
        return map;
    }

    /// <summary>QMK のキーコードが指す物理キー。基本のキーならそのキー、LT・MT・修飾キーつきならタップのキー。それ以外は null。</summary>
    public static ushort? IdentityOf(string qmk)
    {
        var c = QmkKeycodes.ToKasane(qmk);
        if (!c.Ok || !KeycodeTable.TryResolve(c.Text!, out var a, out _)) return null;
        return a.Type switch
        {
            ActionType.Key => a.Param2,
            ActionType.ModdedKey or ActionType.ModTap or ActionType.LayerTap => a.Param2,
            _ => null,
        };
    }

    /// <summary>スキャンコード → 最初の位置（無ければ -1）。</summary>
    public int PositionOf(ushort scanCode) => Identity.FindIndex(i => i == scanCode);
}
