using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Import.DvorakJ;

/// <summary>DvorakJ の設定の取り込み方。</summary>
public sealed class DvorakJImportOptions
{
    /// <summary>日本語入力用配列を置くレイヤー（1〜15）。</summary>
    public int JapaneseLayer { get; init; } = 1;
    /// <summary>日本語入力用配列のレイヤーを、IME と連動させる（DvorakJ と同じく、日本語入力のときだけ使う）。</summary>
    public bool ImeLink { get; init; } = true;
    /// <summary>日本語入力用配列を、親指シフト型でも NICOLA にせず、かな配列にする（かな配列の画面で直したテキストの変換）。IME 連動も設定しない。</summary>
    internal bool KanaOnly { get; init; }
    /// <summary>IME 連動を設定しない（親指シフト型は NICOLA にする。かな配列の画面で、NICOLA を直したテキストの変換）。</summary>
    internal bool NoImeLink { get; init; }
}

/// <summary>変換するもの一式（フォルダから読んだもの、またはファイル1つ）。</summary>
internal sealed class DvjSources
{
    public string Label { get; init; } = "";
    public DvjSettings? Settings { get; init; }
    public DvjOutputContext Ctx { get; init; } = new();
    public DvjLayout? English { get; init; }
    public DvjLayout? Japanese { get; init; }
    public DvjLayout? MuhenkanHenkan { get; init; }
    public DvjLayout? FunctionKey { get; init; }
    public DvjShortcutFile? Shortcut { get; init; }
    public List<ConvLine> Lines { get; } = new();
}

/// <summary>
/// DvorakJ の設定を kasane の交換モデルに変換する。考え方は docs/IMPORT-DVORAKJ.md。
/// 英字配列（直接入力用配列）はレイヤー0、日本語入力用配列は <see cref="DvorakJImportOptions.JapaneseLayer"/> に置き、IME と連動させる。
/// 日本語入力用配列は、親指シフト型（文字以外のキー2つとの同時打鍵だけ）なら NICOLA に、それ以外はかな配列（離鍵式）にする。
/// かな配列では、前置キー・同時打鍵・その組み合わせを、打鍵の列の木（状態と項目）にする。Shift との同時打鍵だけはキー置換にする。
/// 直接入力用配列などでは、順に打つ前置キーは OSL ＋レイヤーに、文字以外のキーとの同時打鍵は LT ＋レイヤーにする。
/// </summary>
internal sealed class DvorakJConverter
{
    private const ushort LShift = 0x2A, RShift = 0x36, Space = 0x39;

    private readonly DvjSources _src;
    private readonly DvorakJImportOptions _o;
    private readonly DvjOutputContext _ctx;
    private readonly PortableBuilder _b = new();
    private readonly List<ConvLine> _lines = new();
    private readonly HashSet<int> _usedLayers = new() { 0 };
    private readonly Dictionary<(int Layer, ushort Key), int> _holdLayers = new();
    private readonly Dictionary<(int Layer, ushort Key), int> _prefixLayers = new();
    private readonly List<PendingShift> _pendingShift = new();
    private readonly HashSet<(int Layer, DvjBlock Block)> _filled = new();
    private NicolaDef? _nicola;
    private KanaLayoutDef? _kana;

    private sealed record PendingShift(int Layer, ushort Sc, List<string> Tokens, string Text, SourceRef Src);

    public DvorakJConverter(DvjSources src, DvorakJImportOptions o)
    {
        _src = src;
        _o = o;
        _ctx = src.Ctx;
    }

    private bool Us => _ctx.Us;

    private void Say(ConvLevel level, SourceRef? src, string text) => _lines.Add(new ConvLine(level, src, text));

    public ImportConversion Convert()
    {
        var file = PortableExporter.NewFile(PortableScope.Keyboard);
        file.App = "dvorakj import: " + _src.Label;
        _lines.AddRange(_src.Lines);

        int jp = Math.Clamp(_o.JapaneseLayer, 1, KbdLayerClient.MaxLayers - 1);
        var s = _src.Settings;

        if (_src.English != null) ConvertLayout(_src.English, 0, Role.English);
        if (_src.Japanese != null)
        {
            int mode = s?.Int("key", "nJapaneseLayoutMode", 2) ?? 2;
            if (mode == 1)
                Say(ConvLevel.Info, null, Loc.T("DvorakJ で「日本語入力用配列を常に使用しない」になっているため、日本語入力用配列は変換しません", "The Japanese input layout is set to \"never use\" in DvorakJ, so it is not converted"));
            else
            {
                _usedLayers.Add(jp);
                _b.SetLayerName(jp, Loc.T("日本語入力用配列", "Japanese layout"));
                ConvertLayout(_src.Japanese, jp, Role.Japanese);
                if (!_o.KanaOnly && !_o.NoImeLink) LinkIme(jp, mode);
            }
        }
        if (_src.MuhenkanHenkan != null) ConvertLayout(_src.MuhenkanHenkan, 0, Role.Other);
        if (_src.FunctionKey != null) ConvertFunctionKeys(_src.FunctionKey);
        if (s != null) ConvertKeyReplacements(s, jp);
        if (s != null && s.Flag("key", "is_SandS")) ApplySandS();
        if (_src.Shortcut != null) ConvertShortcuts(_src.Shortcut);
        FinishShift();

        var kb = _b.Build();
        if (_nicola != null) kb.Nicola = _nicola;
        if (_kana != null) kb.KanaLayout = _kana;
        kb.Name = string.IsNullOrEmpty(_src.Label) ? null : "DvorakJ: " + _src.Label;
        file.Keyboards.Add(kb);

        var conversion = new ImportConversion { File = file };
        conversion.Lines.AddRange(_lines.Distinct());
        if (_src.English == null && _src.Japanese == null && _src.MuhenkanHenkan == null && _src.FunctionKey == null && _src.Shortcut == null)
            conversion.Lines.Add(new ConvLine(ConvLevel.Error, null, Loc.T("変換する配列ファイルがありません", "There is no layout file to convert")));
        return conversion;
    }

    private enum Role { English, Japanese, Other }

    // ------------------------------------------------------------------
    // 格子の配列ファイル
    // ------------------------------------------------------------------

    private void ConvertLayout(DvjLayout layout, int layer, Role role)
    {
        _lines.AddRange(layout.Diagnostics);
        string fileKind = role switch
        {
            Role.English => Loc.T("直接入力用配列", "direct input layout"),
            Role.Japanese => Loc.T("日本語入力用配列", "Japanese input layout"),
            _ => Loc.T("無変換・変換の設定", "Muhenkan/Henkan settings"),
        };
        Say(ConvLevel.Info, layout.At(1), Loc.T($"{fileKind}として読みました({(layout.Sequential ? "順に打鍵する配列" : "同時に打鍵する配列")})",
            $"Read as the {fileKind} ({(layout.Sequential ? "keys typed in order" : "keys typed together")})"));

        var planned = layout.Blocks.Select(b => (Block: b, Planes: DvorakJParser.Planes(b, layout.Sequential))).ToList();

        // NICOLA（親指シフト）にできるか: 日本語入力用で、同時打鍵の配列で、文字以外のキー2つとの同時打鍵だけがあるもの。
        // 文字キーとの同時打鍵（-25[ など）や、2 つ以上のキーとの同時打鍵があれば、かな配列にする（NICOLA にすると、そのブロックが消えるため）。
        var thumbKeys = planned.SelectMany(p => p.Planes)
            .Where(p => p.Kind == DvjPlaneKind.Simul1 && p.Key!.Sc is not (LShift or RShift) && !DvorakJKeys.IsGridKey(p.Key.Sc, Us))
            .Select(p => p.Key!.Sc).Distinct().ToList();
        bool nicola = role == Role.Japanese && !_o.KanaOnly && !layout.Sequential && thumbKeys.Count == 2
                      && planned.SelectMany(p => p.Planes).All(p => p.Kind is DvjPlaneKind.Base or DvjPlaneKind.Error
                          || p.Kind == DvjPlaneKind.Simul1 && (thumbKeys.Contains(p.Key!.Sc) || p.Key!.Sc is LShift or RShift));
        if (nicola)
        {
            ConvertNicola(layout, layer, planned, thumbKeys);
            return;
        }
        if (role == Role.Japanese)
        {
            ConvertKana(layout, layer, planned);
            return;
        }

        // 1. 単独で打つ面（ほかの面が、ここに置いたキーを見るので先に置く）
        foreach (var (block, planes) in planned)
            if (planes.Any(p => p.Kind == DvjPlaneKind.Base))
                SetCells(layout, block, layer, role == Role.English);

        // 2. ほかの面
        foreach (var (block, planes) in planned)
        {
            var src = layout.At(block.Line);
            foreach (var plane in planes)
            {
                switch (plane.Kind)
                {
                    case DvjPlaneKind.Base:
                        break;
                    case DvjPlaneKind.Error:
                        Say(ConvLevel.Skipped, src, plane.Error ?? "");
                        break;
                    case DvjPlaneKind.Complex:
                        Say(ConvLevel.Skipped, src, Loc.T($"前置き「{block.Option}」は、2つ以上のキーとの同時打鍵か、2段以上の前置キーです。日本語入力用配列(かな配列)でだけ表せるため、このブロックは変換しません",
                            $"The prefix \"{block.Option}\" is a simultaneous press with two or more keys, or a multi-step prefix. Only a Japanese input layout (kana layout) can represent it, so this block is not converted"));
                        break;
                    case DvjPlaneKind.Simul1 when plane.Key!.Sc is LShift or RShift:
                        QueueShift(layout, block, layer);
                        break;
                    case DvjPlaneKind.Simul1 when DvorakJKeys.IsGridKey(plane.Key.Sc, Us):
                        Say(ConvLevel.Skipped, src, Loc.T($"文字キー({KeyLabel(plane.Key.Sc)})との同時打鍵は、日本語入力用配列(かな配列)でだけ表せるため、このブロックは変換しません",
                            $"Simultaneous presses with a character key ({KeyLabel(plane.Key.Sc)}) can be represented only in a Japanese input layout (kana layout), so this block is not converted"));
                        break;
                    case DvjPlaneKind.Simul1:
                        ConvertHold(layout, block, layer, plane.Key, role);
                        break;
                    case DvjPlaneKind.Prefix:
                        ConvertPrefix(layout, block, layer, plane.Key!);
                        break;
                }
            }
        }
    }

    private static string KeyLabel(ushort sc) => KeycodeTable.KeyToken(sc);

    /// <summary>ブロックのマスを、レイヤーに置く。<paramref name="skipIdentity"/> なら、物理キーと同じ出力のキーは置かない。</summary>
    private void SetCells(DvjLayout layout, DvjBlock block, int layer, bool skipIdentity)
    {
        int converted = 0, failed = 0, overLimit = 0;
        foreach (var cell in DvorakJParser.Cells(block, Us))
        {
            if (cell.Row == 5) continue;
            var r = TokenFor(layout, block, cell.Text, out string error, out bool limit, cell.Sc);
            if (r == null)
            {
                if (limit) overLimit++;
                else { failed++; Say(ConvLevel.Skipped, layout.At(cell.Line), Loc.T($"{KeyLabel(cell.Sc)} の「{cell.Text}」: {error}", $"{KeyLabel(cell.Sc)} \"{cell.Text}\": {error}")); }
                continue;
            }
            if (skipIdentity && layer == 0 && r == KeycodeTable.KeyToken(cell.Sc)) { converted++; continue; }
            _b.Set(layer, cell.Sc, r);
            converted++;
        }
        ReportBlock(layout, block, converted, overLimit);
    }

    private void ReportBlock(DvjLayout layout, DvjBlock block, int converted, int overLimit)
    {
        string name = block.Option.Length == 0 ? Loc.T("(前置きなし)", "(no prefix)") : block.Option;
        if (converted > 0)
            Say(ConvLevel.Converted, layout.At(block.Line), Loc.T($"ブロック {name}: {converted} キーを変換しました", $"Block {name}: converted {converted} key(s)"));
        if (overLimit > 0)
            Say(ConvLevel.Skipped, layout.At(block.Line), Loc.T($"ブロック {name}: {overLimit} キーは、マクロの数({KbdLayerClient.MaxMacroCount})か手順の数({KbdLayerClient.MaxMacroSteps})の上限を超えるため変換しません",
                $"Block {name}: {overLimit} key(s) are not converted because they exceed the limit on macros ({KbdLayerClient.MaxMacroCount}) or macro steps ({KbdLayerClient.MaxMacroSteps})"));
    }

    /// <summary>出力 → トークン（キー1つならそのキー、2つ以上ならマクロ）。変換できなければ null。</summary>
    private string? TokenFor(DvjLayout? layout, DvjBlock? block, string text, out string error, out bool overLimit, ushort prefer = 0)
    {
        overLimit = false;
        var repl = (IReadOnlyList<(string, string)>?)block?.OutputReplacements ?? Array.Empty<(string, string)>();
        if (!DvorakJOutput.TryConvert(text, repl, layout?.Unicode ?? false, _ctx, out var tokens, out error, prefer)) return null;
        return TokensToToken(tokens, out overLimit);
    }

    private string? TokensToToken(List<string> tokens, out bool overLimit)
    {
        overLimit = false;
        if (tokens.Count == 1) return tokens[0];
        var macro = _b.Macro(tokens);
        if (macro == null) overLimit = true;
        return macro;
    }

    // ---- Shift との同時打鍵（キー置換にする。すべてのキーを置いたあとに決める）----

    private void QueueShift(DvjLayout layout, DvjBlock block, int layer)
    {
        foreach (var cell in DvorakJParser.Cells(block, Us))
        {
            if (cell.Row == 5) continue;
            if (!DvorakJOutput.TryConvert(cell.Text, block.OutputReplacements, layout.Unicode, _ctx, out var tokens, out string error, cell.Sc))
            {
                Say(ConvLevel.Skipped, layout.At(cell.Line), Loc.T($"Shift+{KeyLabel(cell.Sc)} の「{cell.Text}」: {error}", $"Shift+{KeyLabel(cell.Sc)} \"{cell.Text}\": {error}"));
                continue;
            }
            _pendingShift.Add(new PendingShift(layer, cell.Sc, tokens, cell.Text, layout.At(cell.Line)));
        }
    }

    private static bool TryKey(string token, out byte mods, out ushort sc)
    {
        mods = 0;
        sc = 0;
        if (!KeycodeTable.TryResolve(token, out var a)) return false;
        if (a.Type == ActionType.Key) { sc = a.Param2; return true; }
        if (a.Type == ActionType.ModdedKey) { mods = a.Param1; sc = a.Param2; return true; }
        return false;
    }

    private static string Normalize(string token) => KeycodeTable.TryResolve(token, out var a) ? KeycodeTable.ToToken(a) : token;

    /// <summary>
    /// Shift の面を、キー置換（Shift＋出力キー → 別のキー）にする。kasane のキー置換は、レイヤーで決まった出力キーで判定するので、
    /// 単独の出力が Shift つきのキーのとき（JIS で ' を出すキーなど）や、同じ出力キーに別々の Shift の出力があるときは表せない。
    /// </summary>
    private void FinishShift()
    {
        var allKeys = _b.AllKeys().ToList();
        var decided = new Dictionary<(string Key, int Layer), string>();
        int converted = 0;
        foreach (var p in _pendingShift)
        {
            string label = KeyLabel(p.Sc);
            string baseToken = _b.TryGet(p.Layer, p.Sc, out var t) ? t
                             : p.Layer != 0 && _b.TryGet(0, p.Sc, out var t0) ? t0
                             : KeycodeTable.KeyToken(p.Sc);
            if (!TryKey(baseToken, out byte mods, out ushort keySc))
            {
                Say(ConvLevel.Skipped, p.Src, Loc.T($"Shift+{label} の「{p.Text}」: 単独で押したときの出力({baseToken})がキーではないため、Shift の出力は変換しません",
                    $"Shift+{label} \"{p.Text}\": the output without Shift ({baseToken}) is not a key, so the Shift output is not converted"));
                continue;
            }
            // Shift を足しただけで同じになるなら、何もしなくてよい。
            string natural = KeycodeTable.WrapWithMods((byte)(mods | 0x02), KeycodeTable.KeyToken(keySc));
            if (p.Tokens.Count == 1 && Normalize(p.Tokens[0]) == Normalize(natural)) { converted++; continue; }
            if (mods != 0)
            {
                Say(ConvLevel.Skipped, p.Src, Loc.T($"Shift+{label} の「{p.Text}」: 単独の出力({baseToken})が修飾キーつきのため、Shift を押したときの出力を別にできません(変換しません)",
                    $"Shift+{label} \"{p.Text}\": the output without Shift ({baseToken}) has a modifier, so the output with Shift cannot be set separately (not converted)"));
                continue;
            }
            string key = KeycodeTable.KeyToken(keySc);
            // ほかのキーの出力が LSFT(このキー) だと、そのキーを押しただけでもキー置換が働いてしまう。
            var hazard = allKeys.FirstOrDefault(k => TryKey(k.Token, out byte m, out ushort s2) && s2 == keySc && (m & 0x22) != 0);
            if (hazard.Token != null)
            {
                Say(ConvLevel.Skipped, p.Src, Loc.T($"Shift+{label} の「{p.Text}」: {KeyLabel(hazard.Sc)} の出力が {hazard.Token} のため、{key} に Shift のキー置換を置けません(変換しません)",
                    $"Shift+{label} \"{p.Text}\": {KeyLabel(hazard.Sc)} outputs {hazard.Token}, so a Shift key override cannot be put on {key} (not converted)"));
                continue;
            }
            string? replacement = TokensToToken(p.Tokens, out bool limit);
            if (replacement == null)
            {
                Say(ConvLevel.Skipped, p.Src, Loc.T($"Shift+{label} の「{p.Text}」: マクロの上限を超えるため変換しません", $"Shift+{label} \"{p.Text}\": not converted because it exceeds the macro limit"));
                continue;
            }
            if (decided.TryGetValue((key, p.Layer), out var prev))
            {
                if (prev != replacement)
                    Say(ConvLevel.Skipped, p.Src, Loc.T($"Shift+{label} の「{p.Text}」: 出力が同じ {key} のキーに、別の Shift の出力が決まっているため変換しません",
                        $"Shift+{label} \"{p.Text}\": another Shift output is already set for keys that output {key}, so this is not converted"));
                else converted++;
                continue;
            }
            var layers = p.Layer == 0 ? null : new List<int> { p.Layer };
            if (!_b.AddOverride("MOD_LSFT", key, replacement, layers))
            {
                Say(ConvLevel.Skipped, p.Src, Loc.T($"Shift+{label} の「{p.Text}」: キー置換の上限({KbdLayerClient.MaxKeyOverrideCount})を超えるため変換しません", $"Shift+{label} \"{p.Text}\": not converted because it exceeds the key override limit ({KbdLayerClient.MaxKeyOverrideCount})"));
                continue;
            }
            decided[(key, p.Layer)] = replacement;
            converted++;
        }
        if (converted > 0)
            Say(ConvLevel.Converted, null, Loc.T($"Shift を押したときの出力: {converted} キーを変換しました(違うものはキー置換にしました)", $"Outputs with Shift: converted {converted} key(s) (differing ones became key overrides)"));
    }

    // ---- 文字以外のキーとの同時打鍵（押しながら打つ。LT ＋レイヤー）----

    private int AllocLayer(string name)
    {
        for (int i = 1; i < KbdLayerClient.MaxLayers; i++)
        {
            if (_usedLayers.Contains(i) || i == _o.JapaneseLayer) continue;
            _usedLayers.Add(i);
            _b.SetLayerName(i, name);
            return i;
        }
        return -1;
    }

    private void ConvertHold(DvjLayout layout, DvjBlock block, int layer, DvjKey key, Role role)
    {
        var src = layout.At(block.Line);
        if (!_holdLayers.TryGetValue((layer, key.Sc), out int m))
        {
            m = AllocLayer(Loc.T($"{KeyLabel(key.Sc)} を押しながら", $"While holding {KeyLabel(key.Sc)}"));
            if (m < 0)
            {
                Say(ConvLevel.Skipped, src, Loc.T($"レイヤーが{KbdLayerClient.MaxLayers}枚を超えるため、{block.Option} のブロックは変換しません", $"The block {block.Option} is not converted because there would be more than {KbdLayerClient.MaxLayers} layers"));
                return;
            }
            _holdLayers[(layer, key.Sc)] = m;

            // 単独で押したときの出力（5段目）。無ければキー自身。
            string tap = KeycodeTable.KeyToken(key.Sc);
            var row5 = DvorakJParser.Cells(block, Us).LastOrDefault(c => c.Row == 5);
            if (row5 != null)
            {
                if (DvorakJOutput.TryConvert(row5.Text, block.OutputReplacements, layout.Unicode, _ctx, out var t5, out _) && t5.Count == 1 && TryKey(t5[0], out byte mm, out _) && mm == 0)
                    tap = t5[0];
                else
                    Say(ConvLevel.Approximated, layout.At(row5.Line), Loc.T($"{KeyLabel(key.Sc)} を単独で押したときの出力「{row5.Text}」は、キー1つではないため、{tap} にしました",
                        $"The output \"{row5.Text}\" when {KeyLabel(key.Sc)} is pressed alone is not a single key, so it became {tap}"));
            }
            if (key.Sc == Space && (_src.Settings?.Flag("key", "is_SandS") ?? false))
                Say(ConvLevel.Info, src, Loc.T("Space に同時打鍵の設定があるため、SandS は Space に置きません", "Space has a simultaneous-press setting, so SandS is not put on Space"));
            _b.Set(layer, key.Sc, $"LT({m},{tap})");
            if (role != Role.Other)
                Say(ConvLevel.Approximated, src, Loc.T($"{KeyLabel(key.Sc)} との同時打鍵は、{KeyLabel(key.Sc)} を押しながら打つ動作(LT。レイヤー{m})にしました。文字キーを先に押した場合は、同時打鍵になりません",
                    $"Simultaneous presses with {KeyLabel(key.Sc)} became pressing while holding {KeyLabel(key.Sc)} (LT, layer {m}). Pressing the character key first does not count as simultaneous"));
        }
        if (_filled.Add((m, block))) SetCells(layout, block, m, false);
    }

    // ---- 順に打つ前置キー（OSL ＋レイヤー）----

    private void ConvertPrefix(DvjLayout layout, DvjBlock block, int layer, DvjKey key)
    {
        var src = layout.At(block.Line);
        if (!_prefixLayers.TryGetValue((layer, key.Sc), out int p))
        {
            // 同じブロックにほかの前置キーがあれば（[d],[k][）、同じレイヤーを使う。
            var siblings = DvorakJParser.Planes(block, layout.Sequential).Where(x => x.Kind == DvjPlaneKind.Prefix).Select(x => x.Key!.Sc).ToList();
            p = siblings.Select(sc => _prefixLayers.TryGetValue((layer, sc), out int q) ? q : -1).FirstOrDefault(q => q >= 0, -1);
            if (p < 0)
            {
                p = AllocLayer(Loc.T($"前置キー {string.Join("・", siblings.Select(KeyLabel))} のあと", $"After prefix {string.Join("/", siblings.Select(KeyLabel))}"));
                if (p < 0)
                {
                    Say(ConvLevel.Skipped, src, Loc.T($"レイヤーが{KbdLayerClient.MaxLayers}枚を超えるため、前置き {block.Option} のブロックは変換しません", $"The prefix block {block.Option} is not converted because there would be more than {KbdLayerClient.MaxLayers} layers"));
                    return;
                }
            }
            _prefixLayers[(layer, key.Sc)] = p;
            if (_b.TryGet(layer, key.Sc, out var existing) && !existing.StartsWith("OSL(", StringComparison.Ordinal))
                Say(ConvLevel.Approximated, src, Loc.T($"{KeyLabel(key.Sc)} は前置キーにしたため、単独で打ったときの出力({existing})は出なくなります",
                    $"{KeyLabel(key.Sc)} became a prefix key, so its own output ({existing}) is no longer typed"));
            _b.Set(layer, key.Sc, $"OSL({p})");
            Say(ConvLevel.Info, src, Loc.T($"前置キー {KeyLabel(key.Sc)} は、次の1キーだけをレイヤー{p}で読む動作(OSL)にしました。レイヤー{p}に無いキーを押すと、そのキーの通常の出力になります",
                $"The prefix key {KeyLabel(key.Sc)} reads only the next key on layer {p} (OSL). A key not on layer {p} gives its normal output"));
        }
        if (_filled.Add((p, block))) SetCells(layout, block, p, false);
    }

    // ---- NICOLA ----

    // 親指の位置の並び（左から）。左右の決め方に使う。
    private static readonly ushort[] ThumbOrder = { 0x38, 0x7B, 0x39, 0x79, 0x70, 0xE038 };

    private void ConvertNicola(DvjLayout layout, int layer, List<(DvjBlock Block, List<DvjPlane> Planes)> planned, List<ushort> thumbs)
    {
        thumbs = thumbs.OrderBy(t => Array.IndexOf(ThumbOrder, t) is int i && i >= 0 ? i : 100).ThenBy(t => t).ToList();
        ushort left = thumbs[0], right = thumbs[1];
        var def = new NicolaDef
        {
            Output = _ctx.KanaTyping ? "jis-kana" : "romaji",
            Layer = layer,
            ThumbLeft = KeycodeTable.KeyToken(left),
            ThumbRight = KeycodeTable.KeyToken(right),
            ThumbLeftTap = KeycodeTable.KeyToken(left),
            ThumbRightTap = KeycodeTable.KeyToken(right),
        };
        var settings = _src.Settings;
        if (settings?.Get("general", "MaximalGT_JPN") != null)
        {
            def.SimulTermMs = (uint)Math.Clamp(settings.Int("general", "MaximalGT_JPN", 40), 1, 1000);
            Say(ConvLevel.Info, null, Loc.T($"同時打鍵の判定時間は、DvorakJ の設定と同じ {def.SimulTermMs} ms にしました", $"The simultaneous-press window is {def.SimulTermMs} ms, the same as in DvorakJ"));
        }
        bool jisKana = def.Output == "jis-kana";
        var keys = new Dictionary<ushort, NicolaKeyDef>();
        NicolaKeyDef KeyDef(ushort sc)
        {
            if (!keys.TryGetValue(sc, out var k))
            {
                var pos = DvorakJKeys.GridPosition(sc, Us);
                keys[sc] = k = new NicolaKeyDef { Key = KeycodeTable.KeyToken(sc), RightHand = pos is { } p && (p.Row == 1 ? p.Col >= 7 : p.Col >= 6) };
            }
            return k;
        }

        int converted = 0;
        foreach (var (block, planes) in planned)
        {
            var src = layout.At(block.Line);
            foreach (var plane in planes)
            {
                int which; // 0 = 単独、1 = 左、2 = 右
                if (plane.Kind == DvjPlaneKind.Base) which = 0;
                else if (plane.Kind == DvjPlaneKind.Simul1 && plane.Key!.Sc == left) which = 1;
                else if (plane.Kind == DvjPlaneKind.Simul1 && plane.Key!.Sc == right) which = 2;
                else
                {
                    Say(ConvLevel.Skipped, src, plane.Kind == DvjPlaneKind.Error ? plane.Error ?? ""
                        : Loc.T($"前置き「{block.Option}」は、NICOLA(親指シフト)にしたこの配列では変換しません", $"The prefix \"{block.Option}\" is not converted in this layout, which became NICOLA (thumb shift)"));
                    continue;
                }
                foreach (var cell in DvorakJParser.Cells(block, Us))
                {
                    if (cell.Row == 5)
                    {
                        if (which == 0) continue;
                        if (DvorakJOutput.TryConvert(cell.Text, block.OutputReplacements, layout.Unicode, _ctx, out var t5, out _) && t5.Count == 1 && TryKey(t5[0], out byte mm, out _) && mm == 0)
                        {
                            if (which == 1) def.ThumbLeftTap = t5[0]; else def.ThumbRightTap = t5[0];
                        }
                        else Say(ConvLevel.Approximated, layout.At(cell.Line), Loc.T($"親指キーを単独で押したときの出力「{cell.Text}」は、キー1つではないため、親指キー自身にしました",
                            $"The output \"{cell.Text}\" when the thumb key is pressed alone is not a single key, so it became the thumb key itself"));
                        continue;
                    }
                    string text = cell.Text;
                    for (int i = block.OutputReplacements.Count - 1; i >= 0; i--) text = DvorakJText.ReplaceAll(text, block.OutputReplacements[i].From, block.OutputReplacements[i].To);
                    var steps = new List<(ushort, bool)>();
                    // 今の入力方式で打てなくても、もう一方の方式で打てる文字（ローマ字入力の「゛」「゜」など）は、NICOLA の表に残す。
                    // 規格書の NICOLA と同じ扱いで、キーボードに送るときにその面を空にして、注意を出す（NicolaService.ToKanaLayout）。
                    bool typeable = NicolaKana.TextToSteps(text, jisKana, steps, out string bad);
                    if (!typeable)
                    {
                        var other = new List<(ushort, bool)>();
                        if (NicolaKana.TextToSteps(text, !jisKana, other, out _)) { typeable = true; steps = other; }
                    }
                    if (!typeable || steps.Count > KbdLayerClient.MaxMacroSteps)
                    {
                        // 単独の面なら、普通のキーとしてレイヤーに置く（NICOLA の表には入れない）。
                        if (which == 0 && TokenFor(layout, block, cell.Text, out _, out _) is { } token)
                        {
                            _b.Set(layer, cell.Sc, token);
                            continue;
                        }
                        Say(ConvLevel.Skipped, layout.At(cell.Line), Loc.T($"{KeyLabel(cell.Sc)} の「{cell.Text}」は、NICOLA の出力にできないため変換しません({(bad.Length > 0 ? $"「{bad}」" : "長すぎます")})",
                            $"{KeyLabel(cell.Sc)} \"{cell.Text}\" cannot be a NICOLA output, so it is not converted ({(bad.Length > 0 ? $"\"{bad}\"" : "too long")})"));
                        continue;
                    }
                    var k = KeyDef(cell.Sc);
                    if (which == 0) k.Single = text; else if (which == 1) k.ThumbLeft = text; else k.ThumbRight = text;
                    converted++;
                }
            }
        }
        def.Keys.AddRange(keys.Values.OrderBy(k => k.RightHand).ThenBy(k => DvorakJKeys.GridPosition(KeycodeTable.TryResolveBaseKey(k.Key, out var sc) ? sc : (ushort)0, Us) is { } p ? p.Row * 100 + p.Col : 9999));

        var warnings = new List<string>();
        var errors = new List<string>();
        if (NicolaService.BuildBlob(def, warnings, errors) == null)
        {
            foreach (var e in errors) Say(ConvLevel.Skipped, null, e);
            Say(ConvLevel.Skipped, null, Loc.T("NICOLA の設定として正しくないため、日本語入力用配列は変換しません", "The Japanese input layout is not converted because it is not a valid NICOLA setting"));
            return;
        }
        foreach (var w in warnings) Say(ConvLevel.Approximated, null, w);
        _nicola = def;
        Say(ConvLevel.Converted, layout.At(1), Loc.T($"親指シフトの配列として、NICOLA にしました(親指左 {def.ThumbLeft}、親指右 {def.ThumbRight}、{converted} 個の出力)",
            $"Converted as a thumb-shift layout to NICOLA (left thumb {def.ThumbLeft}, right thumb {def.ThumbRight}, {converted} output(s))"));
    }


    // ---- かな配列（NICOLA 以外の日本語入力用配列。かな配列エンジンの離鍵式）----

    /// <summary>打鍵の列の木。項目は「状態 × キーの組」で 1 つ。</summary>
    private sealed class KanaTrie
    {
        public readonly Dictionary<(int State, string Chord), KanaEntryDef> Entries = new();
        public readonly List<KanaEntryDef> Order = new();
        public int NextState = 1;
    }

    private static string ChordSig(IEnumerable<ushort> keys) => string.Join("+", keys.OrderBy(k => k).Select(k => k.ToString("X4")));

    /// <summary>
    /// 打鍵の列（それぞれ同時に打つキーの組）を木に足し、最後の打鍵に出力を置く（null なら置かない）。
    /// 途中の打鍵は、前置キー（次の状態へ移る項目）になる。状態が上限を超えるなら false。
    /// </summary>
    private static bool AddPath(KanaTrie t, List<List<ushort>> strokes, string? output)
    {
        int state = 0;
        for (int i = 0; i < strokes.Count; i++)
        {
            var chord = strokes[i].Distinct().OrderBy(k => k).ToList();
            var key = (state, ChordSig(chord));
            bool last = i == strokes.Count - 1;
            if (!t.Entries.TryGetValue(key, out var e))
            {
                if (!last && t.NextState >= KanaLayoutService.MaxStates) return false;
                e = new KanaEntryDef { State = state, Keys = chord.Select(KeycodeTable.KeyToken).ToList() };
                t.Entries[key] = e;
                t.Order.Add(e);
            }
            if (last)
            {
                if (output != null) e.Output = output;
                return true;
            }
            if (e.NextState == 0)
            {
                if (t.NextState >= KanaLayoutService.MaxStates) return false;
                e.NextState = t.NextState++;
            }
            state = e.NextState;
        }
        return true;
    }

    /// <summary>前置きとマス（格子のキー）から、打鍵の列を作る。</summary>
    private static List<List<ushort>> Strokes(DvjPlane plane, ushort cell)
    {
        var strokes = new List<List<ushort>>();
        if (plane.FirstMode && plane.Seq.Count > 0)
        {
            // 「[[」: 格子のキー（と同時に打つキー）を先に打ってから、前置キーを順に打つ。
            strokes.Add(plane.Simul.Select(k => k.Sc).Append(cell).ToList());
            strokes.AddRange(plane.Seq.Select(k => new List<ushort> { k.Sc }));
            return strokes;
        }
        strokes.AddRange(plane.Seq.Select(k => new List<ushort> { k.Sc }));
        strokes.Add(plane.Simul.Select(k => k.Sc).Append(cell).ToList());
        return strokes;
    }

    /// <summary>
    /// マスの文字列 → かな配列の出力。かな・句読点だけで、そのまま打てるなら文字列のまま持つ（ローマ字入力とかな入力を、あとで切り替えられる）。
    /// それ以外（記号、{Enter} など）は、DvorakJ と同じ手順でキーの並びにして、{KC_*} の形で持つ。
    /// </summary>
    private string? KanaText(DvjLayout layout, DvjBlock block, string cell, out string error)
    {
        error = "";
        string text = cell;
        for (int i = block.OutputReplacements.Count - 1; i >= 0; i--) text = DvorakJText.ReplaceAll(text, block.OutputReplacements[i].From, block.OutputReplacements[i].To);
        bool jis = _ctx.KanaTyping;
        var steps = new List<(ushort, bool)>();
        if (!text.Contains('{') && KanaOutput.TryToSteps(text, jis, steps, out _) && steps.Count <= KbdLayerClient.MaxMacroSteps) return text;
        if (!DvorakJOutput.TryConvert(cell, block.OutputReplacements, layout.Unicode, _ctx, out var tokens, out error)) return null;
        string keys = string.Concat(tokens.Select(KanaOutput.Key));
        steps.Clear();
        KanaOutput.TryToSteps(keys, jis, steps, out _);
        if (steps.Count > KbdLayerClient.MaxMacroSteps)
        {
            error = Loc.T($"長すぎます(送出に{steps.Count}ステップ。最大{KbdLayerClient.MaxMacroSteps})", $"too long ({steps.Count} steps to send; maximum {KbdLayerClient.MaxMacroSteps})");
            return null;
        }
        return keys;
    }

    /// <summary>レイヤー0 で決まる、そのキーの出力（キー1つなら、それ。違えば物理キー自身）。</summary>
    private string OwnToken(ushort sc) =>
        _b.TryGet(0, sc, out var t) && TryKey(t, out _, out _) ? t : KeycodeTable.KeyToken(sc);

    private void ConvertKana(DvjLayout layout, int layer, List<(DvjBlock Block, List<DvjPlane> Planes)> planned)
    {
        var t = new KanaTrie();
        var release = new HashSet<ushort>();
        int overStates = 0;
        foreach (var (block, planes) in planned)
        {
            var src = layout.At(block.Line);
            string name = block.Option.Length == 0 ? Loc.T("(前置きなし)", "(no prefix)") : block.Option;
            foreach (var plane in planes)
            {
                if (plane.Kind == DvjPlaneKind.Error)
                {
                    Say(ConvLevel.Skipped, src, plane.Error ?? "");
                    continue;
                }
                var keys = plane.Seq.Concat(plane.Simul).ToList();
                if (keys.Any(k => k.Sc is LShift or RShift))
                {
                    // Shift はかな配列の表に入れない（入れると、Shift＋矢印キーなどが効かなくなる）。Shift の面はキー置換にする。
                    if (plane.Seq.Count == 0 && plane.Simul.Count == 1 && !plane.FirstMode) QueueShift(layout, block, layer);
                    else
                    {
                        bool others = planes.Any(p => p.Kind != DvjPlaneKind.Error && !p.Seq.Concat(p.Simul).Any(k => k.Sc is LShift or RShift));
                        Say(ConvLevel.Skipped, src, Loc.T($"前置き「{plane.Source}」: Shift を含む打鍵は、Shift と格子のキーの同時打鍵(-shift)だけを変換するため、変換しません"
                                + (others ? "。同じブロックの、Shift を含まない前置きは変換します" : ""),
                            $"Prefix \"{plane.Source}\": of the strokes with Shift, only Shift with a grid key (-shift) is converted, so this one is not"
                                + (others ? ". Prefixes in the same block without Shift are converted" : "")));
                    }
                    continue;
                }
                foreach (var k in keys) if (k.Shift) release.Add(k.Sc);

                int converted = 0;
                foreach (var cell in DvorakJParser.Cells(block, Us))
                {
                    List<List<ushort>> strokes;
                    string label;
                    if (cell.Row == 5)
                    {
                        // 前置きのキーだけを打ったときの出力
                        if (keys.Count == 0) continue;
                        strokes = plane.Seq.Select(k => new List<ushort> { k.Sc }).ToList();
                        if (plane.Simul.Count > 0) strokes.Add(plane.Simul.Select(k => k.Sc).ToList());
                        label = string.Join(" ", keys.Select(k => KeyLabel(k.Sc)));
                    }
                    else
                    {
                        if (plane.Simul.Any(k => k.Sc == cell.Sc)) continue; // 自分自身との同時打鍵は無い
                        strokes = Strokes(plane, cell.Sc);
                        label = string.Join(" → ", strokes.Select(s => string.Join("+", s.Select(KeyLabel))));
                    }
                    if (strokes.Any(s => s.Distinct().Count() > KanaLayoutService.MaxChord))
                    {
                        Say(ConvLevel.Skipped, layout.At(cell.Line), Loc.T($"{label}: {KanaLayoutService.MaxChord + 1}つ以上のキーの同時打鍵は表せないため、変換しません",
                            $"{label}: simultaneous presses of {KanaLayoutService.MaxChord + 1} or more keys cannot be represented, so this is not converted"));
                        continue;
                    }
                    var text = KanaText(layout, block, cell.Text, out string error);
                    if (text == null)
                    {
                        Say(ConvLevel.Skipped, layout.At(cell.Line), Loc.T($"{label} の「{cell.Text}」: {error}", $"{label} \"{cell.Text}\": {error}"));
                        continue;
                    }
                    if (!AddPath(t, strokes, text)) { overStates++; continue; }
                    converted++;
                }
                if (converted > 0)
                    Say(ConvLevel.Converted, src, Loc.T($"ブロック {name}: {converted} 個の出力を、かな配列にしました", $"Block {name}: converted {converted} output(s) into the kana layout"));
            }
        }
        if (overStates > 0)
            Say(ConvLevel.Skipped, null, Loc.T($"前置キーの状態が{KanaLayoutService.MaxStates - 1}個を超えるため、{overStates} 個の出力は変換しません",
                $"{overStates} output(s) are not converted because there would be more than {KanaLayoutService.MaxStates - 1} prefix states"));

        // 単独で打ったときの項目が無いキーは、そのキーの通常の出力にする（順に打鍵する配列の、DvorakJ の空のマスと同じ）。
        // 表にあるキーは、項目が無いと何も出さなくなるため。
        var used = t.Order.SelectMany(e => e.Keys).Distinct().ToList();
        foreach (var token in used)
        {
            if (!KeycodeTable.TryResolveBaseKey(token, out ushort sc)) continue;
            if (t.Entries.ContainsKey((0, ChordSig(new[] { sc })))) continue;
            AddPath(t, new List<List<ushort>> { new() { sc } }, KanaOutput.Key(OwnToken(sc)));
        }
        if (t.Order.Count == 0)
        {
            Say(ConvLevel.Skipped, layout.At(1), Loc.T("かな配列にする出力がありません", "There is no output to put in the kana layout"));
            return;
        }

        var s = _src.Settings;
        string? Special(string key) => s?.Get("special_setting", key) ?? s?.Get("general", key);
        var def = new KanaLayoutDef
        {
            Name = System.IO.Path.GetFileNameWithoutExtension(layout.FileName),
            Output = _ctx.KanaTyping ? "jis-kana" : "romaji",
            Layer = layer,
            Mode = KanaLayoutDef.ModeRelease,
        };
        if (s?.Get("general", "MaximalGT_JPN") != null) def.TermMs = (uint)Math.Clamp(s.Int("general", "MaximalGT_JPN", 40), 1, 1000);
        if (int.TryParse(Special("proportion_of_simultaneous_keydown_events_JPN")?.Trim(), out int ratio)) def.RatioPercent = (uint)Math.Clamp(ratio, 1, 100);
        if (int.TryParse(Special("key_repeat_delay_JPN")?.Trim(), out int repeat)) def.RepeatDelayMs = (uint)Math.Clamp(repeat, 1, 10000);
        def.AllReleaseKeys = Special("proportion_mode_JPN")?.Trim() == "1";
        def.Keys = t.Order.SelectMany(e => e.Keys).Distinct()
            .Select(k => KeycodeTable.TryResolveBaseKey(k, out ushort sc) ? sc : (ushort)0).Where(sc => sc != 0).OrderBy(sc => sc)
            .Select(sc => new KanaKeyDef { Key = KeycodeTable.KeyToken(sc), Release = release.Contains(sc) }).ToList();
        def.Entries = t.Order;

        var warnings = new List<string>();
        var errors = new List<string>();
        if (KanaLayoutService.BuildBlob(def, warnings, errors) == null)
        {
            foreach (var e in errors) Say(ConvLevel.Skipped, null, e);
            Say(ConvLevel.Skipped, null, Loc.T("かな配列として正しくないため、日本語入力用配列は変換しません", "The Japanese input layout is not converted because it is not a valid kana layout"));
            return;
        }
        foreach (var w in warnings) Say(ConvLevel.Approximated, null, w);
        _kana = def;
        Say(ConvLevel.Converted, layout.At(1), Loc.T($"日本語入力用配列を、かな配列(離鍵式)にしました(キー{def.Keys.Count}個、項目{def.Entries.Count}個、前置キーの状態{t.NextState - 1}個)",
            $"Converted the Japanese input layout to a kana layout (release mode; {def.Keys.Count} keys, {def.Entries.Count} entries, {t.NextState - 1} prefix states)"));
        if (def.TermMs != 0 || def.RatioPercent != 0)
            Say(ConvLevel.Info, null, Loc.T($"同時打鍵の時間の窓と割合は、DvorakJ の設定と同じ {(def.TermMs != 0 ? def.TermMs : 40)} ms、{(def.RatioPercent != 0 ? def.RatioPercent : 100)}% にしました",
                $"The simultaneous-press window and proportion are {(def.TermMs != 0 ? def.TermMs : 40)} ms and {(def.RatioPercent != 0 ? def.RatioPercent : 100)}%, the same as in DvorakJ"));
        if (s != null && s.Flag("key", "is_SandS") && def.Keys.Any(k => k.Key == KeycodeTable.KeyToken(Space)))
            Say(ConvLevel.Info, null, Loc.T("Space をかな配列で使うため、日本語入力のときは SandS が働きません", "Space is used by the kana layout, so SandS does not work during Japanese input"));
    }

    // ---- IME 連動 ----

    private void LinkIme(int jp, int mode)
    {
        if (!_o.ImeLink)
        {
            Say(ConvLevel.Info, null, Loc.T($"IME 連動はしません。日本語入力用配列(レイヤー{jp})は、手で切り替えてください", $"No IME link. Switch to the Japanese input layout (layer {jp}) yourself"));
            return;
        }
        if (mode == 3)
            Say(ConvLevel.Approximated, null, Loc.T("DvorakJ で「日本語入力用配列を常に使用する」になっていますが、kasane では日本語入力のときだけ使うようにしました", "DvorakJ is set to always use the Japanese input layout, but in kasane it is used only during Japanese input"));
        var h = _b.HelperConfig;
        if (_nicola != null || _kana != null)
        {
            h.NicolaImeLink = true;
            Say(ConvLevel.Converted, null, _nicola != null
                ? Loc.T("NICOLA は、IME が日本語入力のときだけ働くようにしました(NICOLA の IME 連動)", "NICOLA works only during Japanese input (NICOLA IME link)")
                : Loc.T("かな配列は、IME が日本語入力のときだけ働くようにしました(NICOLA と同じ IME 連動)", "The kana layout works only during Japanese input (the same IME link as NICOLA)"));
            return;
        }
        // DvorakJ の「全角英数・半角英数の入力中は直接入力用配列を使う」が有効（既定）なら、かなの入力モードのときだけにする。
        bool kanaOnly = _src.Settings?.Int("key", "is_using_English_layout_on_Alphanumeric_Mode", 1) != 0;
        h.ImeLayers = new ImeLayerLink { Layers = new List<int> { jp }, Mode = kanaOnly ? ImeLayerLink.ModeKana : ImeLayerLink.ModeOn };
        Say(ConvLevel.Converted, null, Loc.T($"日本語入力用配列(レイヤー{jp})を、IME と連動させました", $"Linked the Japanese input layout (layer {jp}) to the IME"));
    }

    // ------------------------------------------------------------------
    // setting.ini のキーの置き換え（[Esc]〜[Pause] の26キー）と SandS
    // ------------------------------------------------------------------

    private static readonly ushort[] ReplaceKeys =
    {
        0x01, 0x29, 0x0F, 0x3A, 0x0E, 0x1C, 0xE05B, 0xE05C, 0x39, 0x7B, 0x79, 0x70, 0xE05D,
        0xE04B, 0xE04D, 0xE048, 0xE050, 0xE047, 0xE04F, 0xE049, 0xE051, 0xE052, 0xE053, 0xE037, 0x46, 0xE11D,
    };

    // ドロップダウンの番号 → 出力のキー（0 は特別な扱い）。区切り線の番号は「そのまま」。
    private static readonly Dictionary<int, ushort> ReplaceChoices = new()
    {
        [8] = 0xE04B, [9] = 0xE04D, [10] = 0xE048, [11] = 0xE050,
        [13] = 0xE047, [14] = 0xE04F, [15] = 0xE049, [16] = 0xE051,
        [18] = 0x01, [19] = 0x29, [20] = 0x0F, [21] = 0x3A,
        [23] = 0x0E, [24] = 0x1C,
        [26] = 0x39, [27] = 0x7B, [28] = 0x79, [29] = 0x70, [30] = 0xE05D,
        [32] = 0xE052, [33] = 0xE053,
    };

    private void ConvertKeyReplacements(DvjSettings s, int jp)
    {
        bool jpUsed = _usedLayers.Contains(jp);
        int converted = 0;
        for (int i = 0; i < ReplaceKeys.Length; i++)
        {
            ushort sc = ReplaceKeys[i];
            foreach (var (suffix, layer) in new[] { ("en", 0), ("jp", jp) })
            {
                int choice = s.Int("key", $"key_{i + 1}_{suffix}_number", 1);
                if (choice is 1 or 2 or 4 or 7 or 12 or 17 or 22 or 25 or 31 or 34) continue;
                if (layer == jp && !jpUsed)
                {
                    jpUsed = true;
                    _usedLayers.Add(jp);
                    _b.SetLayerName(jp, Loc.T("日本語入力用配列", "Japanese layout"));
                }
                string where = layer == 0 ? Loc.T("直接入力時", "direct input") : Loc.T("日本語入力時", "Japanese input");
                string? token = null;
                if (choice == 3) token = "KC_NO";
                else if (choice is 5 or 6)
                {
                    string ime = choice == 5 ? "Off" : "On";
                    token = _b.Helper(new HelperActionBody { Type = "Sequence", Steps = new List<HelperStep> { new() { Ime = ime } } },
                                      choice == 5 ? Loc.T("IME をオフにする", "Turn the IME off") : Loc.T("IME をオンにする", "Turn the IME on"));
                }
                else if (ReplaceChoices.TryGetValue(choice, out ushort outSc)) token = KeycodeTable.KeyToken(outSc);
                else if (choice == 35)
                {
                    string text = s.Get("key", $"key_{i + 1}_{suffix}_text") ?? "";
                    string error = Loc.T("文字列が空です", "The text is empty");
                    token = text.Length == 0 ? null : TokenFor(null, null, text, out error, out _);
                    if (token == null)
                    {
                        Say(ConvLevel.Skipped, null, Loc.T($"キーの置き換え({where}): {KeyLabel(sc)} の「{text}」は変換しません({error})", $"Key replacement ({where}): {KeyLabel(sc)} \"{text}\" is not converted ({error})"));
                        continue;
                    }
                }
                if (token == null)
                {
                    Say(ConvLevel.Skipped, null, Loc.T($"キーの置き換え({where}): {KeyLabel(sc)} の設定(番号 {choice})が分かりません", $"Key replacement ({where}): unknown setting (number {choice}) for {KeyLabel(sc)}"));
                    continue;
                }
                _b.Set(layer, sc, token);
                converted++;
            }
        }
        if (converted > 0)
            Say(ConvLevel.Converted, null, Loc.T($"キーの置き換え: {converted} 件を変換しました", $"Key replacements: converted {converted}"));
    }

    private void ApplySandS()
    {
        string tap = _b.TryGet(0, Space, out var t) ? t : KeycodeTable.KeyToken(Space);
        if (!TryKey(tap, out byte mods, out _) || mods != 0)
        {
            Say(ConvLevel.Skipped, null, Loc.T($"SandS: Space の出力が {tap} のため、Shift と兼ねられません(変換しません)", $"SandS: Space outputs {tap}, so it cannot double as Shift (not converted)"));
            return;
        }
        _b.Set(0, Space, $"MT(MOD_LSFT,{tap})");
        Say(ConvLevel.Converted, null, Loc.T("SandS(Space を押しながら打つと Shift)を、Space の MT(MOD_LSFT) にしました", "SandS (Space acts as Shift while held) became MT(MOD_LSFT) on Space"));
    }

    // ------------------------------------------------------------------
    // ファンクションキー（4列×3段の格子。前置きのないブロックだけ）
    // ------------------------------------------------------------------

    private void ConvertFunctionKeys(DvjLayout layout)
    {
        _lines.AddRange(layout.Diagnostics);
        foreach (var block in layout.Blocks)
        {
            if (block.Option.Length > 0)
            {
                Say(ConvLevel.Skipped, layout.At(block.Line), Loc.T($"ファンクションキーの、前置きのあるブロック({block.Option})は変換しません", $"Function key blocks with a prefix ({block.Option}) are not converted"));
                continue;
            }
            int converted = 0;
            for (int r = 0; r < block.Rows.Count && r < 3; r++)
            {
                var pieces = block.Rows[r].Text.Split('|');
                for (int c = 0; c < pieces.Length && c < 4; c++)
                {
                    string item = DvorakJText.TrimSpaces(pieces[c].Replace("@@@", "|"));
                    if (item.Length == 0) continue;
                    int n = r * 4 + c + 1;
                    ushort sc = n <= 10 ? (ushort)(0x3A + n) : n == 11 ? (ushort)0x57 : (ushort)0x58;
                    var token = TokenFor(layout, block, item, out string error, out _);
                    if (token == null)
                    {
                        Say(ConvLevel.Skipped, layout.At(block.Rows[r].Line), Loc.T($"F{n} の「{item}」: {error}", $"F{n} \"{item}\": {error}"));
                        continue;
                    }
                    if (token != KeycodeTable.KeyToken(sc)) _b.Set(0, sc, token);
                    converted++;
                }
            }
            if (converted > 0) Say(ConvLevel.Converted, layout.At(block.Line), Loc.T($"ファンクションキー: {converted} キーを変換しました", $"Function keys: converted {converted} key(s)"));
        }
    }

    // ------------------------------------------------------------------
    // ショートカットキー（修飾キー＋キー → 出力。アプリ別のブロックあり）
    // ------------------------------------------------------------------

    private void ConvertShortcuts(DvjShortcutFile file)
    {
        _lines.AddRange(file.Diagnostics);
        var appLayers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int converted = 0;
        foreach (var e in file.Entries)
        {
            var src = new SourceRef(file.FileName, e.Line);
            if (e.Strokes.Count != 1)
            {
                Say(ConvLevel.Skipped, src, Loc.T($"ショートカットキー「{e.Input}」: 2打以上の組み合わせは変換しません", $"Shortcut \"{e.Input}\": combinations of two or more strokes are not converted"));
                continue;
            }
            var (mods, keyText) = e.Strokes[0];
            if (mods == 0)
            {
                Say(ConvLevel.Skipped, src, Loc.T($"ショートカットキー「{e.Input}」: 修飾キーのない組み合わせは変換しません", $"Shortcut \"{e.Input}\": combinations without a modifier are not converted"));
                continue;
            }
            ushort sc;
            if (keyText.Length == 1)
            {
                if (!DvorakJKeys.TryCharStroke(keyText[0], Us, out sc, out bool sh) || sh)
                {
                    Say(ConvLevel.Skipped, src, Loc.T($"ショートカットキー「{e.Input}」: キー「{keyText}」が分かりません", $"Shortcut \"{e.Input}\": unknown key \"{keyText}\""));
                    continue;
                }
            }
            else if (!DvorakJKeys.TrySendKey(keyText.Trim('{', '}'), out sc))
            {
                Say(ConvLevel.Skipped, src, Loc.T($"ショートカットキー「{e.Input}」: キー「{keyText}」が分かりません", $"Shortcut \"{e.Input}\": unknown key \"{keyText}\""));
                continue;
            }
            if (e.Output.Trim().Equals("{reload}", StringComparison.OrdinalIgnoreCase) || e.Output.Contains("{suspend}", StringComparison.OrdinalIgnoreCase))
            {
                Say(ConvLevel.Skipped, src, Loc.T($"ショートカットキー「{e.Input}」: DvorakJ 自身の操作({e.Output})は変換しません", $"Shortcut \"{e.Input}\": DvorakJ's own commands ({e.Output}) are not converted"));
                continue;
            }
            string? token = TokenFor(file.Layout, null, e.Output, out string error, out bool limit);
            if (token == null)
            {
                Say(ConvLevel.Skipped, src, Loc.T($"ショートカットキー「{e.Input}」: {(limit ? "マクロの上限を超えます" : error)}", $"Shortcut \"{e.Input}\": {(limit ? "exceeds the macro limit" : error)}"));
                continue;
            }
            List<int>? layers = null;
            if (e.WindowClass != null)
            {
                if (!appLayers.TryGetValue(e.WindowClass, out int al))
                {
                    al = AllocLayer(Loc.T($"アプリ {e.WindowClass}", $"App {e.WindowClass}"));
                    if (al < 0)
                    {
                        Say(ConvLevel.Skipped, src, Loc.T($"レイヤーが{KbdLayerClient.MaxLayers}枚を超えるため、{e.WindowClass} 向けのショートカットキーは変換しません", $"Shortcuts for {e.WindowClass} are not converted because there would be more than {KbdLayerClient.MaxLayers} layers"));
                        continue;
                    }
                    appLayers[e.WindowClass] = al;
                    _b.EnsureLayer(al);
                    _b.HelperConfig.AppLayerRules.Add(new AppLayerRule
                    {
                        Name = "DvorakJ: " + e.WindowClass,
                        Match = new AppMatch { Class = e.WindowClass },
                        Layers = new List<int> { al },
                    });
                    Say(ConvLevel.Info, src, Loc.T($"ウィンドウクラス {e.WindowClass} 向けの設定は、アプリ別のレイヤー{al}で働くキー置換にしました", $"Settings for the window class {e.WindowClass} became key overrides that work on the per-app layer {al}"));
                }
                layers = new List<int> { al };
            }
            if (!_b.AddOverride(KeycodeTable.ModMaskToNames(mods), KeycodeTable.KeyToken(sc), token, layers))
            {
                Say(ConvLevel.Skipped, src, Loc.T($"ショートカットキー「{e.Input}」: キー置換の上限({KbdLayerClient.MaxKeyOverrideCount})を超えるため変換しません", $"Shortcut \"{e.Input}\": not converted because it exceeds the key override limit ({KbdLayerClient.MaxKeyOverrideCount})"));
                continue;
            }
            converted++;
        }
        if (converted > 0)
            Say(ConvLevel.Converted, null, Loc.T($"ショートカットキー: {converted} 件をキー置換にしました", $"Shortcuts: {converted} became key overrides"));
    }
}

/// <summary>ショートカットキーの1行。</summary>
internal sealed record DvjShortcut(string? WindowClass, string Input, List<(byte Mods, string Key)> Strokes, string Output, int Line);

/// <summary>ショートカットキーのファイル（data/others/shortcutkey）。</summary>
internal sealed class DvjShortcutFile
{
    public string Path { get; init; } = "";
    public string FileName => System.IO.Path.GetFileName(Path);
    public List<DvjShortcut> Entries { get; } = new();
    public List<ConvLine> Diagnostics { get; } = new();
    /// <summary>出力の変換で、1行目の「そのまま」を見るため。</summary>
    public DvjLayout Layout { get; init; } = new();

    private static readonly System.Text.RegularExpressions.Regex Header = new(@"^(.*?)\[(.*)$");

    public static DvjShortcutFile Parse(string path, string text)
    {
        var lines = DvorakJText.StripCommentsAndSplit(text, out _);
        var layout = DvorakJParser.Parse(path, text); // 1行目の扱いだけを使う
        var f = new DvjShortcutFile { Path = path, Layout = new DvjLayout { Path = path, Unicode = layout.Unicode, Sequential = layout.Sequential } };
        int i = 0;
        while (i < lines.Count)
        {
            var m = Header.Match(lines[i].Text.Trim());
            if (!m.Success || lines[i].Text.Contains('|')) { i++; continue; }
            int end = -1;
            for (int j = i + 1; j < lines.Count; j++) if (lines[j].Text.Trim() == "]") { end = j; break; }
            if (end < 0) break;
            string option = m.Groups[1].Value.Trim();
            string title = m.Groups[2].Value.Trim();
            if (option.Length > 0)
                f.Diagnostics.Add(new ConvLine(ConvLevel.Skipped, new SourceRef(f.FileName, lines[i].Line), Loc.T($"ショートカットキーの {option} のブロックは変換しません", $"The {option} block of the shortcut file is not converted")));
            else
            {
                for (int j = i + 1; j < end; j++)
                {
                    string t = lines[j].Text.Trim();
                    if (t.Length == 0) continue;
                    int bar = t.IndexOf('|');
                    if (bar <= 0) continue;
                    string input = t[..bar].Trim();
                    string output = t[(bar + 1)..].Trim();
                    f.Entries.Add(new DvjShortcut(title.Length == 0 ? null : title, input, ParseStrokes(input), output, lines[j].Line));
                }
            }
            i = end + 1;
        }
        return f;
    }

    /// <summary>「{Win}{Alt} f  o」→ [(Win+Alt, "f"), (0, "o")]（DvorakJ の store_key_strokes と同じく、空白で区切る）。</summary>
    private static List<(byte, string)> ParseStrokes(string input)
    {
        string s = input;
        foreach (var (name, sym) in new[] { ("{Win}", "#"), ("{Alt}", "!"), ("{Ctrl}", "^"), ("{Shift}", "+") })
            s = DvorakJText.ReplaceAll(s, name, sym);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"([#!\^\+]+)\s+", "$1");
        var result = new List<(byte, string)>();
        foreach (var part in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            byte mods = 0;
            int k = 0;
            while (k < part.Length - 1 && part[k] is '#' or '!' or '^' or '+')
            {
                mods |= part[k] switch { '^' => (byte)0x01, '+' => (byte)0x02, '!' => (byte)0x04, _ => (byte)0x08 };
                k++;
            }
            result.Add((mods, part[k..]));
        }
        return result;
    }
}
