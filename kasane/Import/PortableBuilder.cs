using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Import;

/// <summary>
/// ほかのソフトの設定から、kasane の交換モデル（<see cref="PortableKeyboard"/>）を組み立てる（Kanata・Karabiner の取り込みで共通）。
/// マクロ・タップダンス・ヘルパー動作は、同じ中身なら同じ番号を使い回す。数の上限を超えたら null / false を返す（報告は呼ぶ側）。
/// </summary>
public sealed class PortableBuilder
{
    private readonly SortedDictionary<int, Dictionary<ushort, string>> _layers = new() { [0] = new() };
    private readonly Dictionary<int, string> _layerNames = new();
    private readonly List<MacroDef> _macros = new();
    private readonly List<TapDanceDef> _tapDances = new();
    private readonly List<PortableCombo> _combos = new();
    private readonly List<KeyOverrideDef> _overrides = new();
    private readonly HelperConfig _helper = new();

    public PortableTiming? Timing { get; set; }

    public int ComboCount => _combos.Count;

    public void EnsureLayer(int layer)
    {
        if (!_layers.ContainsKey(layer)) _layers[layer] = new Dictionary<ushort, string>();
    }

    public void SetLayerName(int layer, string name)
    {
        EnsureLayer(layer);
        _layerNames[layer] = name;
    }

    /// <summary>レイヤーのキーに動作を置く（あとから置いたものが勝つ）。</summary>
    public void Set(int layer, ushort sc, string token)
    {
        EnsureLayer(layer);
        _layers[layer][sc] = token;
    }

    public bool TryGet(int layer, ushort sc, out string token)
    {
        token = "";
        return _layers.TryGetValue(layer, out var keys) && keys.TryGetValue(sc, out token!);
    }

    /// <summary>置いたキーすべて（レイヤー、スキャンコード、トークン）。</summary>
    public IEnumerable<(int Layer, ushort Sc, string Token)> AllKeys() =>
        _layers.SelectMany(l => l.Value.Select(k => (l.Key, k.Key, k.Value)));

    /// <summary>使っているレイヤーの番号（キーを置いていなくても、作ったものを含む）。</summary>
    public IEnumerable<int> LayerNumbers => _layers.Keys;

    /// <summary>キー置換の一覧（足した順）。</summary>
    public IReadOnlyList<KeyOverrideDef> Overrides => _overrides;

    /// <summary>ヘルパー設定（動作・規則を足す先）。</summary>
    public HelperConfig HelperConfig => _helper;

    /// <summary>マクロのトークン（MACRO(n)）。上限を超えるか、手順が多すぎるなら null。</summary>
    public string? Macro(List<string> keys)
    {
        if (MacroStepCount(keys) > KbdLayerClient.MaxMacroSteps) return null;
        var same = _macros.FirstOrDefault(m => m.Keys.SequenceEqual(keys));
        if (same != null) return $"MACRO({same.Id})";
        if (_macros.Count >= KbdLayerClient.MaxMacroCount) return null;
        int id = _macros.Count;
        _macros.Add(new MacroDef { Id = id, Keys = new List<string>(keys) });
        return $"MACRO({id})";
    }

    /// <summary>
    /// 番号を指定してマクロを置く（QMK の QK_MACRO_n の n と、MACRO(n) の番号をそろえるため。<see cref="Macro"/> のように同じ中身をまとめない）。
    /// 番号が範囲外、または手順が多すぎるときは false。同じ番号があれば置き換える。
    /// </summary>
    public bool AddMacroAt(int id, List<string> keys)
    {
        if (id < 0 || id >= KbdLayerClient.MaxMacroCount || MacroStepCount(keys) > KbdLayerClient.MaxMacroSteps) return false;
        _macros.RemoveAll(m => m.Id == id);
        _macros.Add(new MacroDef { Id = id, Keys = new List<string>(keys) });
        _macros.Sort((a, b) => a.Id.CompareTo(b.Id));
        return true;
    }

    /// <summary>マクロの手順の数（1キーで押す・離すの2手順。修飾キーつきなら、修飾キーの分も）。読めないキーがあれば int.MaxValue。</summary>
    public static int MacroStepCount(IEnumerable<string> tokens)
    {
        int steps = 0;
        foreach (var t in tokens)
        {
            if (!KeycodeTable.TryResolve(t, out var a) || a.Type is not (ActionType.Key or ActionType.ModdedKey)) return int.MaxValue;
            int mods = a.Type == ActionType.ModdedKey ? System.Numerics.BitOperations.PopCount(a.Param1) : 0;
            steps += 2 + 2 * mods;
        }
        return steps;
    }

    /// <summary>タップダンスのトークン（TAPDANCE(n)）。上限を超えたら null。</summary>
    public string? TapDance(string singleTap, string singleHold, string doubleTap = "", string tripleTap = "")
    {
        var same = _tapDances.FirstOrDefault(t => t.SingleTap == singleTap && t.SingleHold == singleHold && t.DoubleTap == doubleTap && t.TripleTap == tripleTap);
        if (same != null) return $"TAPDANCE({same.Id})";
        if (_tapDances.Count >= KbdLayerClient.MaxTapDanceCount) return null;
        int id = _tapDances.Count;
        _tapDances.Add(new TapDanceDef { Id = id, SingleTap = singleTap, SingleHold = singleHold, DoubleTap = doubleTap, TripleTap = tripleTap });
        return $"TAPDANCE({id})";
    }

    /// <summary>2キーのコンボを足す。上限を超える・同じキーがほかのコンボにあるなら false と理由。</summary>
    public bool AddCombo(ushort a, ushort b, string output, out string? error)
    {
        error = null;
        if (_combos.Count >= KbdLayerClient.MaxComboCount)
        {
            error = Loc.T($"コンボが{KbdLayerClient.MaxComboCount}個を超えるため変換しません", $"Not converted because there would be more than {KbdLayerClient.MaxComboCount} combos");
            return false;
        }
        string k1 = PortableExporter.ScName(a), k2 = PortableExporter.ScName(b);
        if (a == b || _combos.Any(c => c.Key1 == k1 || c.Key2 == k1 || c.Key1 == k2 || c.Key2 == k2))
        {
            error = Loc.T("メンバーのキーが、ほかのコンボですでに使われています(kasane では1つのキーは1つのコンボにだけ入れられます)",
                          "A member key is already used in another combo (in kasane, a key can belong to only one combo)");
            return false;
        }
        _combos.Add(new PortableCombo { Id = _combos.Count, Key1 = k1, Key2 = k2, Output = output });
        return true;
    }

    /// <summary>キー置換を足す。上限を超えたら false。</summary>
    public bool AddOverride(string mods, string key, string replacement, List<int>? layers = null)
    {
        if (_overrides.Count >= KbdLayerClient.MaxKeyOverrideCount) return false;
        _overrides.Add(new KeyOverrideDef { Id = _overrides.Count, Mods = mods, Key = key, Replacement = replacement, Layers = layers });
        return true;
    }

    /// <summary>ヘルパー動作を登録して、そのトークン（HLP(n)）を返す。</summary>
    public string Helper(HelperActionBody body, string name)
    {
        string json = System.Text.Json.JsonSerializer.Serialize(body);
        var same = _helper.Actions.FirstOrDefault(a => System.Text.Json.JsonSerializer.Serialize(a.Action) == json);
        if (same != null) return $"HLP({same.Id})";
        int id = _helper.Actions.Count + 1;
        _helper.Actions.Add(new HelperAction { Id = id, Name = name, Action = body });
        return $"HLP({id})";
    }

    public PortableKeyboard Build()
    {
        var kb = new PortableKeyboard
        {
            Layers = new List<PortableLayer>(),
            Macros = _macros,
            TapDances = _tapDances,
            Combos = _combos,
            KeyOverrides = _overrides,
            Timing = Timing,
        };
        int maxLayer = _layers.Keys.Max();
        for (int i = 0; i <= maxLayer; i++)
        {
            var pl = new PortableLayer { Index = i, Name = _layerNames.TryGetValue(i, out var n) ? n : null };
            if (_layers.TryGetValue(i, out var keys))
                foreach (var (sc, token) in keys.OrderBy(k => k.Key))
                    if (token != "KC_TRNS") pl.Keys[PortableExporter.ScName(sc)] = token;
            kb.Layers.Add(pl);
        }
        if (PortableExporter.HasContent(_helper)) kb.Helper = _helper;
        return kb;
    }

    /// <summary>修飾キーのスキャンコードなら、その修飾子マスクのビット番号（0=LCTL … 7=RGUI）。そうでなければ -1。</summary>
    public static int ModifierBit(ushort sc) => Array.IndexOf(KeycodeTable.ModifierScanCodes, sc);

    /// <summary>修飾子マスク → キー置換の条件の書き方（左右は区別しないので、左の名前にまとめる）。</summary>
    public static string OverrideMods(byte mask)
    {
        byte left = (byte)((mask & 0x0F) | (mask >> 4));
        return KeycodeTable.ModMaskToNames(left);
    }
}
