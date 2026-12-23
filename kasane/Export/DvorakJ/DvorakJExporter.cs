using System.Globalization;
using System.Text;
using Kasane.Import;
using Kasane.Import.DvorakJ;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Export.DvorakJ;

/// <summary>DvorakJ への書き出しの設定。</summary>
public sealed class DvorakJExportOptions
{
    /// <summary>英語配列（US）のキーボードとして書く（DvorakJ の is_US_keyboard）。</summary>
    public bool Us { get; set; }
    /// <summary>配列ファイルの名前（拡張子なし）。</summary>
    public string Name { get; set; } = "kasane";
}

/// <summary>書き出す1ファイル（DvorakJ フォルダからの相対パスと、中身。改行は "\n" で持ち、保存のときに CRLF にする）。</summary>
public sealed record DvorakJFile(string RelativePath, string Text);

/// <summary>user/setting.ini に書く値。</summary>
public sealed record DvorakJIniValue(string Section, string Key, string Value);

/// <summary>DvorakJ への書き出しの結果。</summary>
public sealed class DvorakJExport
{
    public ExportConversion Conversion { get; } = new();
    public List<DvorakJFile> Files { get; } = new();
    public List<DvorakJIniValue> Ini { get; } = new();
}

/// <summary>
/// kasane の1台分の設定（<see cref="PortableKeyboard"/>）を、DvorakJ の配列ファイル一式と setting.ini の値にする。
/// 取り込み（<see cref="DvorakJImporter"/>）の逆向き。考え方は docs/IMPORT-DVORAKJ.md。
///  - レイヤー0 → 直接入力用配列（単独の面と -shift の面。Shift のキー置換は -shift の面に書く）
///  - IME 連動のレイヤー → 日本語入力用配列（NICOLA は「同時に打鍵する配列」、それ以外は「順に打鍵する配列」。OSL のレイヤーは前置キーのブロック）
///  - 無変換・変換の LT / MO → 無変換・変換の設定、F1〜F12 → ファンクションキー、Esc〜Pause の26キー → setting.ini のキーの置き換え
///  - 修飾キーつきのキー置換 → ショートカットキー（ウィンドウクラスだけで照合するアプリ別レイヤーのものは、そのクラスのブロック）
/// 書けないもの（タップホールド、コンボ、タップダンス、ヘルパーの動作など）は報告する。
/// </summary>
public static class DvorakJExporter
{
    public const string EnglishFolder = @"data\lang\eng\kasane";
    public const string JapaneseFolder = @"data\lang\jpn\kasane";
    public const string MuhenkanHenkanFolder = @"data\others\muhenkan_henkan";
    public const string FunctionKeyFolder = @"data\others\function_key";
    public const string ShortcutFolder = @"data\others\shortcutkey";

    public static DvorakJExport Export(PortableKeyboard kb, DvorakJExportOptions options) => new Writer(kb, options).Run();

    /// <summary>
    /// かな配列を、DvorakJ の日本語入力用配列のテキストにする（かな配列の画面で直すため）。表に無いキーのマスは埋めない。
    /// 書けなかったものは <paramref name="lines"/> に入る。
    /// </summary>
    public static string KanaLayoutText(KanaLayoutDef def, bool us, List<ConvLine> lines)
    {
        var kb = new PortableKeyboard { Layers = new List<PortableLayer> { new() { Index = 0 } } };
        var w = new Writer(kb, new DvorakJExportOptions { Us = us, Name = "kana" });
        string text = w.KanaOnly(def);
        lines.AddRange(w.Lines);
        return text;
    }

    /// <summary>
    /// NICOLA を、DvorakJ の日本語入力用配列（親指シフトの同時打鍵の配列）のテキストにする（かな配列の画面で直すため）。
    /// NICOLA に無いキーのマスは埋めない。書けなかったものは <paramref name="lines"/> に入る。
    /// </summary>
    public static string NicolaText(NicolaDef def, bool us, List<ConvLine> lines)
    {
        var kb = new PortableKeyboard { Layers = new List<PortableLayer> { new() { Index = 0 } } };
        var w = new Writer(kb, new DvorakJExportOptions { Us = us, Name = "nicola" });
        string text = w.NicolaOnly(def);
        lines.AddRange(w.Lines);
        return text;
    }

    /// <summary>ファイル名に使えない文字を除いた名前（空なら "kasane"）。</summary>
    public static string SafeName(string? name)
    {
        var bad = System.IO.Path.GetInvalidFileNameChars();
        string s = new string((name ?? "").Where(c => !bad.Contains(c)).ToArray()).Trim().TrimEnd('.');
        return s.Length == 0 ? "kasane" : s;
    }

    private const ushort Space = 0x39, Muhenkan = 0x7B, Henkan = 0x79;

    // setting.ini の key_1〜key_26 のキー（DvorakJConverter.ReplaceKeys と同じ順）。
    private static readonly ushort[] ReplaceKeys =
    {
        0x01, 0x29, 0x0F, 0x3A, 0x0E, 0x1C, 0xE05B, 0xE05C, 0x39, 0x7B, 0x79, 0x70, 0xE05D,
        0xE04B, 0xE04D, 0xE048, 0xE050, 0xE047, 0xE04F, 0xE049, 0xE051, 0xE052, 0xE053, 0xE037, 0x46, 0xE11D,
    };

    // 出力のキー → ドロップダウンの番号（DvorakJConverter.ReplaceChoices の逆）。
    private static readonly Dictionary<ushort, int> ReplaceChoices = new()
    {
        [0xE04B] = 8, [0xE04D] = 9, [0xE048] = 10, [0xE050] = 11,
        [0xE047] = 13, [0xE04F] = 14, [0xE049] = 15, [0xE051] = 16,
        [0x01] = 18, [0x29] = 19, [0x0F] = 20, [0x3A] = 21,
        [0x0E] = 23, [0x1C] = 24,
        [0x39] = 26, [0x7B] = 27, [0x79] = 28, [0x70] = 29, [0xE05D] = 30,
        [0xE052] = 32, [0xE053] = 33,
    };

    private sealed class Writer
    {
        private readonly PortableKeyboard _kb;
        private readonly DvorakJExportOptions _o;
        private readonly DvorakJExport _r = new();
        private readonly Dictionary<int, Dictionary<ushort, string>> _layers = new();
        private readonly Dictionary<int, string> _layerNames = new();
        private readonly Dictionary<int, MacroDef> _macros = new();
        private readonly string? _textLayout;
        private readonly string? _layoutName;
        private readonly Dictionary<int, HelperAction> _actions = new();
        private readonly List<KeyOverrideDef> _overrides;
        private readonly HashSet<KeyOverrideDef> _usedOverrides = new();
        /// <summary>書き出しに使ったレイヤー（使わなかったレイヤーは、最後に報告する）。</summary>
        private readonly HashSet<int> _usedLayers = new() { 0 };
        /// <summary>書き出しに使ったキー（レイヤー, スキャンコード）。</summary>
        private readonly HashSet<(int, ushort)> _usedKeys = new();
        private readonly HashSet<string> _noted = new();
        private readonly string _name;

        public Writer(PortableKeyboard kb, DvorakJExportOptions o)
        {
            _kb = kb;
            _o = o;
            _name = SafeName(o.Name);
            foreach (var l in kb.Layers ?? new List<PortableLayer>())
            {
                var d = new Dictionary<ushort, string>();
                foreach (var (k, v) in l.Keys)
                    if (KeycodeTable.TryResolveBaseKey(k, out ushort sc)) d[sc] = v;
                _layers[l.Index] = d;
                if (!string.IsNullOrEmpty(l.Name)) _layerNames[l.Index] = l.Name;
            }
            _textLayout = kb.TextLayout;
            _layoutName = kb.LayoutName;
            foreach (var m in kb.Macros ?? new List<MacroDef>()) if (!m.Disabled) _macros[m.Id] = m;
            foreach (var a in kb.Helper?.Actions ?? new List<HelperAction>()) _actions[a.Id] = a;
            _overrides = (kb.KeyOverrides ?? new List<KeyOverrideDef>()).Where(o2 => !o2.Disabled && !o2.Physical).ToList(); // 物理キーで比べるものは書き出せない（ReportUnsupported で知らせる）
        }

        private bool Us => _o.Us;

        /// <summary>かな配列の画面で直すときは、表に無いキーのマスを埋めない。</summary>
        private bool _fillEmpty = true;

        public IReadOnlyList<ConvLine> Lines => _r.Conversion.Lines;

        public string KanaOnly(KanaLayoutDef def)
        {
            _fillEmpty = false;
            WriteKana(def);
            return _r.Files.Count > 0 ? _r.Files[0].Text : "";
        }

        public string NicolaOnly(NicolaDef def)
        {
            _fillEmpty = false;
            WriteNicola(def, Math.Max(1, def.Layer));
            return _r.Files.Count > 0 ? _r.Files[0].Text : "";
        }

        private void Say(ConvLevel level, string text) => _r.Conversion.Lines.Add(new ConvLine(level, null, text));

        private void NoteOnce(ConvLevel level, string text)
        {
            if (_noted.Add(text)) Say(level, text);
        }

        private void Ini(string section, string key, object value) =>
            _r.Ini.Add(new DvorakJIniValue(section, key, Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""));

        private static string KeyLabel(ushort sc) => KeycodeTable.KeyToken(sc);

        private string? Raw(int layer, ushort sc) => _layers.TryGetValue(layer, out var d) && d.TryGetValue(sc, out var t) ? t : null;

        /// <summary>レイヤーで明示したトークン（KC_TRNS と未設定は null）。</summary>
        private string? Explicit(int layer, ushort sc)
        {
            string? t = Raw(layer, sc);
            return t == null || (KeycodeTable.TryResolve(t, out var a) && a.Type == ActionType.Transparent) ? null : t;
        }

        /// <summary>レイヤーで決まるトークン（透過は下のレイヤー0、無ければキー自身）。</summary>
        private string Effective(int layer, ushort sc) =>
            Explicit(layer, sc) ?? (layer != 0 ? Explicit(0, sc) : null) ?? KeycodeTable.KeyToken(sc);

        // ------------------------------------------------------------------
        // 出力の文字列
        // ------------------------------------------------------------------

        private static string Escape(char c) => c switch
        {
            ' ' => "{Space}",
            '|' => "@@@",
            '!' or '#' or '^' or '+' or '{' or '}' => "{" + c + "}",
            _ => c.ToString(),
        };

        /// <summary>かなの文字列など、そのまま送る文字列（記号だけエスケープする）。</summary>
        private static string EscapeText(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s) sb.Append(Escape(c));
            return sb.ToString();
        }

        /// <summary>修飾キー（kasane のマスク）＋キー → DvorakJ の出力（AutoHotkey の Send の形）。</summary>
        private string KeyText(byte mods, ushort sc)
        {
            int m = (mods & 0x0F) | (mods >> 4);
            bool shift = (m & 0x02) != 0;
            int others = m & ~0x02;
            if (others == 0)
            {
                if (DvorakJKeys.CharOf(sc, shift, Us) is char ch) return Escape(ch);
                return (shift ? "+" : "") + DvorakJKeys.SendName(sc);
            }
            string prefix = ((others & 0x08) != 0 ? "#" : "") + ((others & 0x04) != 0 ? "!" : "") + ((others & 0x01) != 0 ? "^" : "") + (shift ? "+" : "");
            return prefix + (DvorakJKeys.CharOf(sc, false, Us) is char c2 && c2 != ' ' ? Escape(c2) : DvorakJKeys.SendName(sc));
        }

        /// <summary>トークン → 出力。<paramref name="addShift"/> なら Shift を足す（Shift を押しながら押したとき）。書けなければ null と理由。</summary>
        private string? TokenText(string token, bool addShift, out string why)
        {
            why = "";
            if (!KeycodeTable.TryResolve(token, out var a)) { why = Loc.T($"{token} を読めません", $"cannot read {token}"); return null; }
            byte sh = addShift ? (byte)0x02 : (byte)0;
            switch (a.Type)
            {
                case ActionType.Key when KeycodeTable.ModifierScanCodes.Contains(a.Param2):
                    why = Loc.T($"修飾キー({token})は、押している間だけ効くようには書けません(DvorakJ の出力は、押して離す1回の打鍵です)",
                        $"a modifier key ({token}) cannot be written to work while held (a DvorakJ output is a single press and release)");
                    return null;
                case ActionType.Key:
                    return KeyText(sh, a.Param2);
                case ActionType.ModdedKey:
                    return KeyText((byte)(a.Param1 | sh), a.Param2);
                case ActionType.Macro:
                    if (!_macros.TryGetValue(a.Param1, out var macro)) { why = Loc.T($"マクロ{a.Param1} がありません(無効か、未定義)", $"macro {a.Param1} does not exist (disabled or undefined)"); return null; }
                    var sb = new StringBuilder();
                    foreach (var step in ProjectService.EffectiveMacroTokens(_textLayout, _layoutName, macro))
                    {
                        if (TokenText(step, addShift, out why) is not { } t) return null;
                        sb.Append(t);
                    }
                    return sb.ToString();
                case ActionType.None:
                    why = Loc.T("何も出さないキー(KC_NO)は、配列ファイルに書けません", "a key that outputs nothing (KC_NO) cannot be written in a layout file");
                    return null;
                default:
                    why = Loc.T($"{token} は、DvorakJ の出力に書けません", $"{token} cannot be written as a DvorakJ output");
                    return null;
            }
        }

        private static string Grid(Func<ushort, string?> cell, bool us)
        {
            var sb = new StringBuilder();
            for (int r = 1; r <= 4; r++)
            {
                var cells = new List<string>();
                for (int c = 1; c <= DvorakJKeys.RowLengths[r - 1]; c++)
                {
                    ushort sc = DvorakJKeys.Grid(r, c, us);
                    cells.Add(sc == 0 ? "" : cell(sc) ?? "");
                }
                sb.Append(string.Join("|", cells)).Append('\n');
            }
            return sb.ToString();
        }

        private static IEnumerable<ushort> GridKeys(bool us)
        {
            for (int r = 1; r <= 4; r++)
                for (int c = 1; c <= DvorakJKeys.RowLengths[r - 1]; c++)
                    if (DvorakJKeys.Grid(r, c, us) is var sc and not 0) yield return sc;
        }

        private static string Block(string option, string grid, string? row5 = null) =>
            option + "[\n" + grid + (row5 != null ? row5 + "\n" : "") + "]\n";

        private string Header(string what) =>
            $"/*\n * {what}\n * {Loc.T($"kasane から書き出しました({DateTime.Now:yyyy-MM-dd HH:mm})", $"Exported from kasane ({DateTime.Now:yyyy-MM-dd HH:mm})")}\n */\n";

        private void AddFile(string folder, string text) => _r.Files.Add(new DvorakJFile(folder + "\\" + _name + ".txt", text));

        private static string IniPath(string folder, string name) => ".\\" + folder + "\\" + name + ".txt";

        // ------------------------------------------------------------------
        // 全体
        // ------------------------------------------------------------------

        public DvorakJExport Run()
        {
            if (!_layers.ContainsKey(0))
            {
                Say(ConvLevel.Error, Loc.T("レイヤー0 がありません", "Layer 0 does not exist"));
                return _r;
            }
            Ini("key", "is_US_keyboard", Us ? 1 : 0);

            WriteEnglish();
            int jp = WriteJapanese();
            WriteMuhenkanHenkan();
            WriteFunctionKeys();
            WriteKeyReplacements(jp);
            WriteShortcuts();
            ReportRest();

            var preview = new StringBuilder();
            foreach (var f in _r.Files)
                preview.Append("==== ").Append(f.RelativePath).Append(" ====\n").Append(f.Text).Append('\n');
            preview.Append("==== user\\setting.ini ====\n");
            foreach (var g in _r.Ini.GroupBy(v => v.Section))
            {
                preview.Append('[').Append(g.Key).Append("]\n");
                foreach (var v in g) preview.Append(v.Key).Append('=').Append(v.Value).Append('\n');
            }
            _r.Conversion.Text = preview.ToString();
            return _r;
        }

        // ------------------------------------------------------------------
        // 直接入力用配列（レイヤー0）
        // ------------------------------------------------------------------

        /// <summary>Shift を押しながら押したときの出力（Shift のキー置換があれば、その置き換え先）。</summary>
        private string? ShiftText(int layer, string token, out string why)
        {
            if (KeycodeTable.TryResolve(token, out var a) && a.Type == ActionType.Key)
            {
                string key = KeycodeTable.KeyToken(a.Param2);
                var ov = _overrides.FirstOrDefault(o => IsShiftOnly(o.Mods) && Normalize(o.Key) == key
                                                        && (o.Layers == null || o.Layers.Count == 0 || o.Layers.Contains(layer)));
                if (ov != null)
                {
                    _usedOverrides.Add(ov);
                    return TokenText(ov.Replacement, false, out why);
                }
            }
            return TokenText(token, true, out why);
        }

        private static bool IsShiftOnly(string mods) => KeycodeTable.TryParseModMask(mods, out byte m) && (m & ~0x22) == 0;

        private static string Normalize(string token) => KeycodeTable.TryResolve(token, out var a) ? KeycodeTable.ToToken(a) : token;

        private void WriteEnglish()
        {
            int converted = 0;
            var skipped = new List<string>();
            string? Base(ushort sc)
            {
                string tok = Effective(0, sc);
                if (IsHoldOrLayer(tok)) { skipped.Add(Loc.T($"{KeyLabel(sc)}: {tok}", $"{KeyLabel(sc)}: {tok}")); return null; }
                var t = TokenText(tok, false, out string why);
                if (t == null) skipped.Add($"{KeyLabel(sc)}: {why}");
                else { converted++; _usedKeys.Add((0, sc)); }
                return t;
            }
            string? Shifted(ushort sc)
            {
                string tok = Effective(0, sc);
                return IsHoldOrLayer(tok) ? null : ShiftText(0, tok, out _);
            }
            string text = "同時に打鍵する配列\n\n" + Header(Loc.T("直接入力用配列", "Direct input layout")) + "\n"
                        + Block("", Grid(Base, Us)) + "\n" + Block("-shift", Grid(Shifted, Us));
            AddFile(EnglishFolder, text);
            Ini("FilePath", "UserEnglishLayout", IniPath(EnglishFolder, _name));
            Say(ConvLevel.Converted, Loc.T($"直接入力用配列: レイヤー0 の {converted} キーを書き出しました(Shift を押したときの出力も書きます)",
                $"Direct input layout: exported {converted} key(s) of layer 0 (with their outputs with Shift)"));
            foreach (var s in skipped)
                Say(ConvLevel.Skipped, Loc.T($"直接入力用配列: {s}(書き出しません。DvorakJ では、そのキーの通常の文字になります)", $"Direct input layout: {s} (not exported; DvorakJ types the key's normal character)"));
        }

        /// <summary>タップホールド・レイヤー操作など、格子に書けない種類のトークンか。</summary>
        private static bool IsHoldOrLayer(string token) =>
            KeycodeTable.TryResolve(token, out var a) && a.Type is not (ActionType.Key or ActionType.ModdedKey or ActionType.Macro or ActionType.None or ActionType.Transparent);

        // ------------------------------------------------------------------
        // 日本語入力用配列
        // ------------------------------------------------------------------

        private int WriteJapanese()
        {
            var h = _kb.Helper;
            var nicola = _kb.Nicola;
            var kana = _kb.KanaLayout;
            if (kana != null && kana.Enabled && (nicola == null || !nicola.Enabled))
            {
                WriteKana(kana);
                if (h?.NicolaImeLink != true)
                    Say(ConvLevel.Approximated, Loc.T($"かな配列は IME と連動していません(レイヤー{kana.Layer}で切り替え)。DvorakJ では、日本語入力のときに使う配列にしました",
                        $"The kana layout is not linked to the IME (switched by layer {kana.Layer}). In DvorakJ it became the layout used during Japanese input"));
                return kana.Layer;
            }
            if (kana != null)
                Say(ConvLevel.Info, Loc.T("かな配列は無効にしてあるため、書き出しません", "The kana layout is disabled, so it is not exported"));
            if (nicola != null && nicola.Enabled)
            {
                int layer = nicola.Layer;
                WriteNicola(nicola, layer);
                Ini("key", "nJapaneseLayoutMode", 2);
                Ini("key", "Is_kana_typing_mode", nicola.Output == "jis-kana" ? 1 : 0);
                Ini("key", "is_using_English_layout_on_Alphanumeric_Mode", 1);
                Ini("general", "MaximalGT_JPN", nicola.SimulTermMs);
                if (h?.NicolaImeLink != true)
                    Say(ConvLevel.Approximated, Loc.T($"NICOLA は IME と連動していません(レイヤー{layer}で切り替え)。DvorakJ では、日本語入力のときに使う配列にしました",
                        $"NICOLA is not linked to the IME (switched by layer {layer}). In DvorakJ it became the layout used during Japanese input"));
                if (Math.Abs(nicola.OverlapRatio - 1.0) > 0.001 || nicola.MinOverlapMs != 0 || nicola.ContinuousShift)
                    Say(ConvLevel.Approximated, Loc.T("NICOLA の重なりの比率・最小の重なり・連続シフトは書き出しません。DvorakJ の設定画面で合わせてください",
                        "The NICOLA overlap ratio, minimum overlap and continuous shift are not exported. Set them in DvorakJ's settings"));
                return layer;
            }
            if (nicola != null)
                Say(ConvLevel.Info, Loc.T("NICOLA は無効にしてあるため、書き出しません", "NICOLA is disabled, so it is not exported"));

            var link = h?.ImeLayers;
            if (link == null || !link.IsActive)
            {
                Ini("key", "nJapaneseLayoutMode", 1);
                Say(ConvLevel.Info, Loc.T("IME と連動するレイヤーが無いため、日本語入力用配列は書き出しません(DvorakJ は「日本語入力用配列を使用しない」にします)",
                    "No layer is linked to the IME, so no Japanese input layout is exported (DvorakJ is set not to use one)"));
                return -1;
            }
            var layers = link.Layers.Where(l => l is > 0 and < 16 && _layers.ContainsKey(l)).Distinct().ToList();
            if (layers.Count == 0)
            {
                Ini("key", "nJapaneseLayoutMode", 1);
                Say(ConvLevel.Info, Loc.T("IME と連動するレイヤーに割り当てが無いため、日本語入力用配列は書き出しません", "The layer linked to the IME has no assignments, so no Japanese input layout is exported"));
                return -1;
            }
            if (layers.Count > 1)
                Say(ConvLevel.Skipped, Loc.T($"IME と連動するレイヤーが複数あります。書き出すのはレイヤー{layers[0]}だけです", $"Several layers are linked to the IME. Only layer {layers[0]} is exported"));
            int jp = layers[0];
            WriteSequential(jp);
            Ini("key", "nJapaneseLayoutMode", 2);
            Ini("key", "is_using_English_layout_on_Alphanumeric_Mode", link.KanaOnly ? 1 : 0);
            return jp;
        }

        private void WriteNicola(NicolaDef def, int layer)
        {
            _usedLayers.Add(layer);
            var keys = new Dictionary<ushort, NicolaKeyDef>();
            foreach (var k in def.Keys)
            {
                if (!KeycodeTable.TryResolveBaseKey(k.Key, out ushort sc)) continue;
                if (!DvorakJKeys.IsGridKey(sc, Us))
                {
                    Say(ConvLevel.Skipped, Loc.T($"NICOLA: {k.Key} は文字キーではないため、書き出しません", $"NICOLA: {k.Key} is not a character key, so it is not exported"));
                    continue;
                }
                keys[sc] = k;
            }
            if (!KeycodeTable.TryResolveBaseKey(def.ThumbLeft, out ushort left) || !KeycodeTable.TryResolveBaseKey(def.ThumbRight, out ushort right))
            {
                Say(ConvLevel.Skipped, Loc.T("NICOLA: 親指キーが分からないため、日本語入力用配列は書き出しません", "NICOLA: the thumb keys are unknown, so the Japanese input layout is not exported"));
                return;
            }
            int converted = 0;
            var skipped = new List<string>();
            string? Single(ushort sc)
            {
                if (keys.TryGetValue(sc, out var k))
                {
                    _usedKeys.Add((layer, sc));
                    // 単独で打つと何も出さないキーは、空のマスにする。DvorakJ も、同時に打鍵する配列の空のマスでは何も出さない。
                    if (k.Single.Length == 0) return null;
                    converted++;
                    return EscapeText(k.Single);
                }
                if (!_fillEmpty) return null;
                // NICOLA に無いキーは、日本語のレイヤーで決まる出力（取り込みと同じ扱い）。透過ならレイヤー0 の出力を書く。
                // DvorakJ は、同時に打鍵する配列の空のマスでは何も出さないので、空にするとキーが消える（実物の DvorakJ で確かめた。2026-12-13）。
                if (Explicit(layer, sc) is { } tok) _usedKeys.Add((layer, sc));
                else
                {
                    tok = Effective(0, sc);
                    if (IsHoldOrLayer(tok)) return null;
                }
                if (IsHoldOrLayer(tok)) { skipped.Add($"{KeyLabel(sc)}: {tok}"); return null; }
                var t = TokenText(tok, false, out string why);
                if (t == null) skipped.Add($"{KeyLabel(sc)}: {why}");
                return t;
            }
            string? Thumb(ushort sc, bool isLeft) =>
                keys.TryGetValue(sc, out var k) && (isLeft ? k.ThumbLeft : k.ThumbRight) is { Length: > 0 } t ? EscapeText(t) : null;
            string? Tap(string token) => token.Length == 0 ? null : TokenText(token, false, out _);

            string text = "同時に打鍵する配列\n\n" + Header(Loc.T("日本語入力用配列(NICOLA)", "Japanese input layout (NICOLA)")) + "\n"
                        + Block("", Grid(Single, Us)) + "\n"
                        + Block("-" + DvorakJKeys.OptionName(left), Grid(sc => Thumb(sc, true), Us), Tap(def.ThumbLeftTap)) + "\n"
                        + Block("-" + DvorakJKeys.OptionName(right), Grid(sc => Thumb(sc, false), Us), Tap(def.ThumbRightTap));
            AddFile(JapaneseFolder, text);
            Ini("FilePath", "UserJapaneseLayout", IniPath(JapaneseFolder, _name));
            _usedKeys.Add((layer, left));
            _usedKeys.Add((layer, right));
            Say(ConvLevel.Converted, Loc.T($"日本語入力用配列: NICOLA を「同時に打鍵する配列」にしました(親指左 {def.ThumbLeft}、親指右 {def.ThumbRight}、{converted} キー)",
                $"Japanese input layout: NICOLA became a \"keys typed together\" layout (left thumb {def.ThumbLeft}, right thumb {def.ThumbRight}, {converted} key(s))"));
            // かな配列の画面のテキスト（NicolaOnly。_fillEmpty が false）では、読み直すときに今の NICOLA から写すので、知らせない。
            if (_fillEmpty && (def.OnEnter.Length > 0 || def.OnExit.Length > 0))
                Say(ConvLevel.Skipped, Loc.T("NICOLA の、判定が有効・無効になったときに送るキーは書き出しません", "The keys NICOLA sends when it turns on or off are not exported"));
            foreach (var s in skipped) Say(ConvLevel.Skipped, Loc.T($"日本語入力用配列: {s}(書き出しません)", $"Japanese input layout: {s} (not exported)"));
        }

        private void WriteSequential(int jp)
        {
            _usedLayers.Add(jp);
            int converted = 0;
            var skipped = new List<string>();
            var prefixes = new SortedDictionary<int, List<ushort>>();
            string? Base(ushort sc)
            {
                if (Explicit(jp, sc) is not { } tok)
                {
                    // 日本語のレイヤーで透過のキーは、レイヤー0 の出力（DvorakJ では、日本語入力のときは直接入力用配列を使わないため、書いておく）。
                    tok = Effective(0, sc);
                    if (IsHoldOrLayer(tok)) return null;
                }
                else _usedKeys.Add((jp, sc));
                if (KeycodeTable.TryResolve(tok, out var a) && a.Type == ActionType.OneShotLayer)
                {
                    if (!prefixes.TryGetValue(a.Param1, out var list)) prefixes[a.Param1] = list = new List<ushort>();
                    list.Add(sc);
                    return null;
                }
                if (IsHoldOrLayer(tok)) { skipped.Add($"{KeyLabel(sc)}: {tok}"); return null; }
                var t = TokenText(tok, false, out string why);
                if (t == null) skipped.Add($"{KeyLabel(sc)}: {why}");
                else converted++;
                return t;
            }
            var sb = new StringBuilder();
            sb.Append("順に打鍵する配列\n\n").Append(Header(Loc.T("日本語入力用配列", "Japanese input layout"))).Append('\n');
            sb.Append(Block("", Grid(Base, Us)));
            // 文字キー以外の前置キー（Space・無変換など）
            foreach (var (sc, _) in _layers[jp])
            {
                if (DvorakJKeys.IsGridKey(sc, Us) || Explicit(jp, sc) is not { } tok2) continue;
                if (!KeycodeTable.TryResolve(tok2, out var a2) || a2.Type != ActionType.OneShotLayer) continue;
                _usedKeys.Add((jp, sc));
                if (!prefixes.TryGetValue(a2.Param1, out var list2)) prefixes[a2.Param1] = list2 = new List<ushort>();
                list2.Add(sc);
            }

            if (ShiftBlock(jp) is { } shiftBlock) sb.Append('\n').Append(shiftBlock);

            foreach (var (p, keys) in prefixes)
            {
                if (!_layers.ContainsKey(p))
                {
                    skipped.Add(Loc.T($"OSL({p}): レイヤー{p} がありません", $"OSL({p}): layer {p} does not exist"));
                    continue;
                }
                _usedLayers.Add(p);
                int n = 0;
                string? Cell(ushort sc)
                {
                    if (Explicit(p, sc) is not { } tok) return null;
                    _usedKeys.Add((p, sc));
                    if (IsHoldOrLayer(tok)) { skipped.Add(Loc.T($"レイヤー{p} の {KeyLabel(sc)}: {tok}", $"{KeyLabel(sc)} on layer {p}: {tok}")); return null; }
                    var t = TokenText(tok, false, out string why);
                    if (t == null) skipped.Add(Loc.T($"レイヤー{p} の {KeyLabel(sc)}: {why}", $"{KeyLabel(sc)} on layer {p}: {why}"));
                    else n++;
                    return t;
                }
                string option = string.Join(",", keys.Select(k => "-" + DvorakJKeys.OptionName(k)));
                sb.Append('\n').Append(Block(option, Grid(Cell, Us)));
                Say(ConvLevel.Converted, Loc.T($"前置キー {string.Join("・", keys.Select(KeyLabel))}(OSL({p})): レイヤー{p}の {n} キーを、前置き {option} のブロックにしました",
                    $"Prefix key {string.Join("/", keys.Select(KeyLabel))} (OSL({p})): {n} key(s) of layer {p} became the block with prefix {option}"));
            }
            AddFile(JapaneseFolder, sb.ToString());
            Ini("FilePath", "UserJapaneseLayout", IniPath(JapaneseFolder, _name));
            Say(ConvLevel.Converted, Loc.T($"日本語入力用配列: レイヤー{jp}の {converted} キーを「順に打鍵する配列」にしました。マクロは、打つキーの文字(ローマ字など)で書きます",
                $"Japanese input layout: {converted} key(s) of layer {jp} became a \"keys typed in order\" layout. Macros are written as the characters of the keys they type (such as romaji)"));
            foreach (var s in skipped) Say(ConvLevel.Skipped, Loc.T($"日本語入力用配列: {s}(書き出しません)", $"Japanese input layout: {s} (not exported)"));
        }

        /// <summary>Shift のキー置換で、このレイヤーだけのものがあれば、-shift の面のブロック。</summary>
        private string? ShiftBlock(int jp)
        {
            if (!_overrides.Any(o => IsShiftOnly(o.Mods) && o.Layers != null && o.Layers.Contains(jp))) return null;
            string? Shifted(ushort sc)
            {
                string tok = Effective(jp, sc);
                return IsHoldOrLayer(tok) ? null : ShiftText(jp, tok, out _);
            }
            return Block("-shift", Grid(Shifted, Us));
        }

        /// <summary>かな配列の出力 → DvorakJ の出力。かなはそのまま、キー（{KC_*}）は AutoHotkey の Send の形にする。</summary>
        private string? KanaOutputText(string output, out string why)
        {
            why = "";
            var sb = new StringBuilder();
            foreach (var p in KanaOutput.Split(output))
            {
                if (p.Token == null) sb.Append(EscapeText(p.Text));
                else if (TokenText(p.Token, false, out why) is { } t) sb.Append(t);
                else return null;
            }
            return sb.ToString();
        }

        /// <summary>
        /// NICOLA 以外のかな配列を、日本語入力用配列にする。打鍵の列をたどり、途中の打鍵を順に打つ前置キー、
        /// 最後の打鍵を「格子のキー＋同時に打つキー」にして、前置きごとのブロックにまとめる。
        /// 前置キーのある配列は「順に打鍵する配列」（同時に打つキーは「(」のあと）、無ければ「同時に打鍵する配列」にする。
        /// </summary>
        private void WriteKana(KanaLayoutDef def)
        {
            int layer = def.Layer;
            _usedLayers.Add(layer);
            var keyDefs = new Dictionary<ushort, KanaKeyDef>();
            foreach (var k in def.Keys)
                if (KeycodeTable.TryResolveBaseKey(k.Key, out ushort sc))
                {
                    keyDefs[sc] = k;
                    _usedKeys.Add((layer, sc));
                }
            bool IsRelease(ushort sc) => def.IsRelease && (def.AllReleaseKeys || (keyDefs.TryGetValue(sc, out var k) && k.Release));

            // 打鍵の列 → 出力
            var byState = def.Entries.GroupBy(e => e.State).ToDictionary(g => g.Key, g => g.ToList());
            var paths = new List<(List<List<ushort>> Path, string Output)>();
            var skipped = new List<string>();
            int nothing = 0;
            void Walk(int state, List<List<ushort>> path, HashSet<int> seen)
            {
                if (!byState.TryGetValue(state, out var list)) return;
                foreach (var e in list)
                {
                    var chord = new List<ushort>();
                    foreach (var k in e.Keys)
                        if (KeycodeTable.TryResolveBaseKey(k, out ushort sc)) chord.Add(sc);
                    if (chord.Count != e.Keys.Count || chord.Count == 0) continue;
                    var p = path.Append(chord).ToList();
                    if (e.Output.Length > 0) paths.Add((p, e.Output));
                    else if (e.NextState == 0) nothing++;
                    if (e.NextState != 0 && seen.Add(e.NextState))
                    {
                        Walk(e.NextState, p, seen);
                        seen.Remove(e.NextState);
                    }
                }
            }
            Walk(0, new List<List<ushort>>(), new HashSet<int> { 0 });

            bool sequential = paths.Any(p => p.Path.Count > 1);
            string Label(List<List<ushort>> path) => string.Join(" → ", path.Select(c => string.Join("+", c.Select(KeyLabel))));
            var blocks = new SortedDictionary<string, (Dictionary<ushort, string> Cells, string? Row5)>(StringComparer.Ordinal) { [""] = (new(), null) };
            int converted = 0;
            foreach (var (path, output) in paths)
            {
                if (path.Take(path.Count - 1).Any(c => c.Count != 1))
                {
                    skipped.Add(Loc.T($"{Label(path)}: 途中に同時打鍵がある打鍵の列は、DvorakJ の前置きに書けません", $"{Label(path)}: a keystroke sequence with a simultaneous press in the middle cannot be written as a DvorakJ prefix"));
                    continue;
                }
                var last = path[^1];
                var grid = last.Where(sc => DvorakJKeys.IsGridKey(sc, Us)).OrderBy(sc => sc).ToList();
                // 格子に置くキー。離鍵キーでないものを選ぶ（離鍵キーは、前置きに + を付けて書く）。
                ushort? cell = grid.Count == 0 ? null : grid.Where(sc => !IsRelease(sc)).DefaultIfEmpty(grid[^1]).Last();
                var simul = last.Where(sc => sc != cell).ToList();
                string option = string.Concat(path.Take(path.Count - 1).Select(c => "-" + DvorakJKeys.OptionName(c[0])));
                if (simul.Count > 0)
                    option += (sequential ? "(" : "") + string.Concat(simul.Select(sc => (IsRelease(sc) ? "+" : "-") + DvorakJKeys.OptionName(sc)));
                if (cell == null && option.Length == 0) continue;
                if (KanaOutputText(output, out string why) is not { } text)
                {
                    skipped.Add($"{Label(path)}: {why}");
                    continue;
                }
                if (!blocks.TryGetValue(option, out var b)) blocks[option] = b = (new Dictionary<ushort, string>(), null);
                if (cell is ushort c0) b.Cells[c0] = text;
                else blocks[option] = (b.Cells, text);
                converted++;
            }
            // 離鍵キーだけの組では、格子に書いたキーの「+」が残らない（ほかのブロックの前置きに出てくれば残る）。
            if (!def.AllReleaseKeys && paths.Any(p => p.Path[^1].Count > 1 && p.Path[^1].All(sc => IsRelease(sc) && DvorakJKeys.IsGridKey(sc, Us))))
                NoteOnce(ConvLevel.Approximated, Loc.T("離鍵キーどうしの同時打鍵では、片方のキーを格子に書くため、そのキーの離鍵キーの指定は、ほかのブロックの前置きに出てくる場合だけ残ります",
                    "In simultaneous presses of release keys, one key is written in the grid, so its release-key setting is kept only if it appears in the prefix of another block"));

            // 前置きの無い面。同時に打鍵する配列では、DvorakJ は空のマスで何も出さないので、表に無いキーはレイヤーの出力を書く（NICOLA と同じ）。
            var baseCells = blocks[""].Cells;
            string? Base(ushort sc)
            {
                if (baseCells.TryGetValue(sc, out var t)) return t;
                if (sequential || !_fillEmpty || keyDefs.ContainsKey(sc)) return null;
                string tok = Explicit(layer, sc) ?? Effective(0, sc);
                if (IsHoldOrLayer(tok)) return null;
                return TokenText(tok, false, out _);
            }
            var sb = new StringBuilder();
            sb.Append(sequential ? "順に打鍵する配列\n\n" : "同時に打鍵する配列\n\n")
              .Append(Header(Loc.T($"日本語入力用配列(かな配列{(def.Name.Length > 0 ? " " + def.Name : "")})", $"Japanese input layout (kana layout{(def.Name.Length > 0 ? " " + def.Name : "")})"))).Append('\n');
            sb.Append(Block("", Grid(Base, Us)));
            if (ShiftBlock(layer) is { } shiftBlock) sb.Append('\n').Append(shiftBlock);
            // 中身が同じブロックは、前置きを「,」でつないで 1 つにする（月配列の -20,-25[ など）。
            foreach (var group in blocks.Where(kv => kv.Key.Length > 0)
                         .GroupBy(kv => string.Join("\u0001", kv.Value.Cells.OrderBy(c => c.Key).Select(c => $"{c.Key}={c.Value}")) + "\u0002" + kv.Value.Row5))
            {
                var b = group.First().Value;
                string option = string.Join(",", group.Select(kv => kv.Key));
                sb.Append('\n').Append(Block(option, Grid(sc => b.Cells.TryGetValue(sc, out var t) ? t : null, Us), b.Row5));
            }
            AddFile(JapaneseFolder, sb.ToString());
            Ini("FilePath", "UserJapaneseLayout", IniPath(JapaneseFolder, _name));
            Ini("key", "nJapaneseLayoutMode", 2);
            Ini("key", "Is_kana_typing_mode", def.Output == "jis-kana" ? 1 : 0);
            Ini("key", "is_using_English_layout_on_Alphanumeric_Mode", 1);
            Ini("general", "MaximalGT_JPN", def.TermMs != 0 ? def.TermMs : def.IsRelease ? 40u : 100u);
            if (def.IsRelease)
            {
                Ini("special_setting", "proportion_mode_JPN", def.AllReleaseKeys ? 1 : 0);
                Ini("special_setting", "proportion_of_simultaneous_keydown_events_JPN", def.RatioPercent != 0 ? def.RatioPercent : 100u);
                Ini("special_setting", "key_repeat_delay_JPN", def.RepeatDelayMs != 0 ? def.RepeatDelayMs : 1000u);
            }
            else
                Say(ConvLevel.Approximated, Loc.T("押下式のかな配列の判定(重なりの比率・最小の重なり・連続シフト)は書き出しません。DvorakJ では、時間の窓で同時打鍵を判定します",
                    "The press-mode judgment of the kana layout (overlap ratio, minimum overlap, continuous shift) is not exported. DvorakJ judges simultaneous presses by its time window"));
            Say(ConvLevel.Converted, Loc.T($"日本語入力用配列: かな配列の {converted} 個の出力を「{(sequential ? "順に打鍵する配列" : "同時に打鍵する配列")}」にしました({blocks.Count} ブロック)",
                $"Japanese input layout: {converted} output(s) of the kana layout became a \"{(sequential ? "keys typed in order" : "keys typed together")}\" layout ({blocks.Count} block(s))"));
            if (nothing > 0)
                Say(ConvLevel.Skipped, Loc.T($"日本語入力用配列: 何も出さない項目({nothing} 個)は書き出しません。DvorakJ では、そのキーの通常の出力になることがあります",
                    $"Japanese input layout: entries that output nothing ({nothing}) are not exported. In DvorakJ, those keys may give their normal output"));
            if (def.OnEnter.Length > 0 || def.OnExit.Length > 0)
                Say(ConvLevel.Skipped, Loc.T("かな配列の、判定が有効・無効になったときに送るキーは書き出しません", "The keys the kana layout sends when it turns on or off are not exported"));
            foreach (var x in skipped) Say(ConvLevel.Skipped, Loc.T($"日本語入力用配列: {x}(書き出しません)", $"Japanese input layout: {x} (not exported)"));
        }

        // ------------------------------------------------------------------
        // 無変換・変換
        // ------------------------------------------------------------------

        private void WriteMuhenkanHenkan()
        {
            var sb = new StringBuilder();
            int blocks = 0;
            foreach (ushort key in new[] { Muhenkan, Henkan })
            {
                string? tok = Explicit(0, key);
                if (tok == null || !KeycodeTable.TryResolve(tok, out var a)) continue;
                int m;
                string? tap;
                if (a.Type == ActionType.LayerTap) { m = a.Param1; tap = KeyText(0, a.Param2); }
                else if (a.Type == ActionType.Momentary) { m = a.Param1; tap = null; }
                else continue;
                if (!_layers.ContainsKey(m)) continue;
                _usedKeys.Add((0, key));
                _usedLayers.Add(m);
                int n = 0;
                var skipped = new List<string>();
                string? Cell(ushort sc)
                {
                    if (Explicit(m, sc) is not { } t0) return null;
                    _usedKeys.Add((m, sc));
                    if (IsHoldOrLayer(t0)) { skipped.Add($"{KeyLabel(sc)}: {t0}"); return null; }
                    var t = TokenText(t0, false, out string why);
                    if (t == null) skipped.Add($"{KeyLabel(sc)}: {why}");
                    else n++;
                    return t;
                }
                if (sb.Length == 0) sb.Append(Header(Loc.T("無変換・変換", "Muhenkan / Henkan"))).Append('\n');
                else sb.Append('\n');
                sb.Append(Block("-" + DvorakJKeys.OptionName(key), Grid(Cell, Us), tap));
                blocks++;
                Say(ConvLevel.Converted, Loc.T($"{KeyLabel(key)}({tok}): レイヤー{m}の {n} キーを、無変換・変換の設定に書きました", $"{KeyLabel(key)} ({tok}): wrote {n} key(s) of layer {m} to the Muhenkan/Henkan settings"));
                if (tap == null)
                    Say(ConvLevel.Approximated, Loc.T($"{KeyLabel(key)} は MO のため、単独で押したときの出力を書きません", $"{KeyLabel(key)} is MO, so no output is written for pressing it alone"));
                foreach (var s in skipped) Say(ConvLevel.Skipped, Loc.T($"無変換・変換(レイヤー{m}): {s}(書き出しません)", $"Muhenkan/Henkan (layer {m}): {s} (not exported)"));
                foreach (var sc in _layers[m].Keys.Where(sc => !DvorakJKeys.IsGridKey(sc, Us) && Explicit(m, sc) != null))
                {
                    _usedKeys.Add((m, sc));
                    Say(ConvLevel.Skipped, Loc.T($"無変換・変換(レイヤー{m}): {KeyLabel(sc)} は文字キーではないため、書き出しません", $"Muhenkan/Henkan (layer {m}): {KeyLabel(sc)} is not a character key, so it is not exported"));
                }
            }
            if (blocks > 0)
            {
                AddFile(MuhenkanHenkanFolder, sb.ToString());
                Ini("FilePath", "UserShortcutKeyMuhenkanHenkan", IniPath(MuhenkanHenkanFolder, _name));
            }
            Ini("key", "is_Muhenkan_Henkan", blocks > 0 ? 1 : 0);
        }

        // ------------------------------------------------------------------
        // ファンクションキー
        // ------------------------------------------------------------------

        private static ushort FKey(int n) => n <= 10 ? (ushort)(0x3A + n) : n == 11 ? (ushort)0x57 : (ushort)0x58;

        private void WriteFunctionKeys()
        {
            bool any = Enumerable.Range(1, 12).Any(n => Explicit(0, FKey(n)) is { } t && Normalize(t) != KeycodeTable.KeyToken(FKey(n)));
            if (!any)
            {
                Ini("key", "is_User_Function_Key", 0);
                return;
            }
            var sb = new StringBuilder();
            sb.Append(Header(Loc.T("ファンクションキー", "Function keys"))).Append("\n[\n");
            int n2 = 0;
            for (int r = 0; r < 3; r++)
            {
                var cells = new List<string>();
                for (int c = 0; c < 4; c++)
                {
                    int n = r * 4 + c + 1;
                    ushort sc = FKey(n);
                    string tok = Effective(0, sc);
                    _usedKeys.Add((0, sc));
                    string? t = IsHoldOrLayer(tok) ? null : TokenText(tok, false, out _);
                    if (t == null)
                    {
                        Say(ConvLevel.Skipped, Loc.T($"F{n}({tok}): ファンクションキーの設定に書けないため、F{n} のままにします", $"F{n} ({tok}): cannot be written in the function key settings, so F{n} stays as it is"));
                        t = DvorakJKeys.SendName(sc);
                    }
                    else n2++;
                    cells.Add(t);
                }
                sb.Append(string.Join("|", cells)).Append('\n');
            }
            sb.Append("]\n");
            AddFile(FunctionKeyFolder, sb.ToString());
            Ini("FilePath", "UserFunctionKey", IniPath(FunctionKeyFolder, _name));
            Ini("key", "is_User_Function_Key", 1);
            Say(ConvLevel.Converted, Loc.T($"ファンクションキー: {n2} キーを書き出しました", $"Function keys: exported {n2} key(s)"));
        }

        // ------------------------------------------------------------------
        // setting.ini のキーの置き換え（Esc〜Pause の26キー）と SandS
        // ------------------------------------------------------------------

        private void WriteKeyReplacements(int jp)
        {
            // SandS
            bool sands = false;
            if (Explicit(0, Space) is { } st && KeycodeTable.TryResolve(st, out var sa) && sa.Type == ActionType.ModTap && sa.Param1 is 1 or 5)
            {
                if (sa.Param2 == Space)
                {
                    sands = true;
                    _usedKeys.Add((0, Space));
                    Say(ConvLevel.Converted, Loc.T($"Space({st}) を SandS にしました", $"Space ({st}) became SandS"));
                }
            }
            Ini("key", "is_SandS", sands ? 1 : 0);

            int converted = 0;
            for (int i = 0; i < ReplaceKeys.Length; i++)
            {
                ushort sc = ReplaceKeys[i];
                // レイヤー0 でほかの書き出しに使ったか。直接入力時の値を書く前に読む（書くと使ったことになり、日本語入力時の値が「そのまま」になってしまう）。
                bool usedOn0 = _usedKeys.Contains((0, sc));
                foreach (var (suffix, layer) in new[] { ("en", 0), ("jp", jp) })
                {
                    string key = $"key_{i + 1}_{suffix}_number";
                    string? tok = layer < 0 ? Explicit(0, sc) : Explicit(layer, sc) ?? (layer != 0 ? Explicit(0, sc) : null);
                    bool handled = (layer > 0 && _usedKeys.Contains((layer, sc))) || (usedOn0 && (layer <= 0 || Explicit(layer, sc) == null));
                    if (tok == null || handled || Normalize(tok) == KeycodeTable.KeyToken(sc))
                    {
                        Ini("key", key, 1);
                        continue;
                    }
                    if (layer > 0) _usedKeys.Add((layer, sc));
                    else _usedKeys.Add((0, sc));
                    string where = suffix == "en" ? Loc.T("直接入力時", "direct input") : Loc.T("日本語入力時", "Japanese input");
                    int? choice = null;
                    string? text = null;
                    if (KeycodeTable.TryResolve(tok, out var a))
                    {
                        if (a.Type == ActionType.None) choice = 3;
                        else if (a.Type == ActionType.Key && ReplaceChoices.TryGetValue(a.Param2, out int ch)) choice = ch;
                        else if (a.Type == ActionType.Custom && ImeChoice(a.Param2) is int ime) choice = ime;
                        else if (!IsHoldOrLayer(tok) && TokenText(tok, false, out _) is { } t) { choice = 35; text = t; }
                    }
                    if (choice == null)
                    {
                        Ini("key", key, 1);
                        Say(ConvLevel.Skipped, Loc.T($"キーの置き換え({where}): {KeyLabel(sc)} の {tok} は書き出せません", $"Key replacement ({where}): {tok} on {KeyLabel(sc)} cannot be exported"));
                        continue;
                    }
                    Ini("key", key, choice.Value);
                    if (text != null) Ini("key", $"key_{i + 1}_{suffix}_text", text);
                    converted++;
                }
            }
            if (converted > 0)
                Say(ConvLevel.Converted, Loc.T($"キーの置き換え: {converted} 件を setting.ini に書きます", $"Key replacements: {converted} will be written to setting.ini"));
        }

        /// <summary>HLP(n) が「IME をオフ / オンにする」だけの動作なら、5 / 6。</summary>
        private int? ImeChoice(int id)
        {
            if (!_actions.TryGetValue(id, out var act) || act.Action.Type != "Sequence") return null;
            var steps = act.Action.Steps;
            if (steps == null || steps.Count != 1 || steps[0].Ime == null) return null;
            return steps[0].Ime!.Equals("Off", StringComparison.OrdinalIgnoreCase) ? 5 : steps[0].Ime!.Equals("On", StringComparison.OrdinalIgnoreCase) ? 6 : null;
        }

        // ------------------------------------------------------------------
        // ショートカットキー（修飾キーつきのキー置換）
        // ------------------------------------------------------------------

        private void WriteShortcuts()
        {
            var global = new List<string>();
            var perClass = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var appLayers = new Dictionary<int, string>();
            foreach (var rule in _kb.Helper?.AppLayerRules ?? new List<AppLayerRule>())
            {
                var m = rule.Match;
                if (!rule.Enabled || rule.Default || rule.MapOff || rule.Layers.Count != 1 || string.IsNullOrEmpty(m.Class)
                    || !string.IsNullOrEmpty(m.Exe) || !string.IsNullOrEmpty(m.PathRegex) || !string.IsNullOrEmpty(m.TitleRegex)
                    || !string.IsNullOrEmpty(m.NodokaClass) || !string.IsNullOrEmpty(m.NodokaTitle))
                {
                    Say(ConvLevel.Skipped, Loc.T($"アプリ別レイヤーの規則「{rule.Name}」: ウィンドウクラス1つでレイヤー1つを立てる規則ではないため、書き出しません",
                        $"Per-app layer rule \"{rule.Name}\": not exported because it does not set one layer by a single window class"));
                    continue;
                }
                appLayers.TryAdd(rule.Layers[0], m.Class!);
            }

            int converted = 0;
            foreach (var o in _overrides)
            {
                if (_usedOverrides.Contains(o)) continue;
                string label = Loc.T($"キー置換 {o.Mods}+{o.Key} → {o.Replacement}", $"Key override {o.Mods}+{o.Key} → {o.Replacement}");
                if (!KeycodeTable.TryParseModMask(o.Mods, out byte mods) || !KeycodeTable.TryResolveBaseKey(o.Key, out ushort sc))
                {
                    Say(ConvLevel.Skipped, Loc.T($"{label}: 読めないため書き出しません", $"{label}: cannot be read, so it is not exported"));
                    continue;
                }
                string? cls = null;
                if (o.Layers is { Count: > 0 })
                {
                    if (o.Layers.Count == 1 && appLayers.TryGetValue(o.Layers[0], out var c)) cls = c;
                    else if (!o.Layers.Contains(0))
                    {
                        Say(ConvLevel.Skipped, Loc.T($"{label}: 効くレイヤーを限った置換は、アプリ別のものしか書き出せません", $"{label}: overrides limited to layers can be exported only when they are per-app"));
                        continue;
                    }
                }
                if (TokenText(o.Replacement, false, out string why) is not { } output)
                {
                    Say(ConvLevel.Skipped, $"{label}: {why}");
                    continue;
                }
                int m = (mods & 0x0F) | (mods >> 4);
                string input = ((m & 0x08) != 0 ? "{Win}" : "") + ((m & 0x04) != 0 ? "{Alt}" : "") + ((m & 0x01) != 0 ? "{Ctrl}" : "") + ((m & 0x02) != 0 ? "{Shift}" : "")
                             + " " + (DvorakJKeys.CharOf(sc, false, Us) is char ch && ch != ' ' ? ch.ToString() : DvorakJKeys.SendName(sc));
                string line = $"    {input} | {output}";
                if (cls == null) global.Add(line);
                else
                {
                    if (!perClass.TryGetValue(cls, out var list)) perClass[cls] = list = new List<string>();
                    list.Add(line);
                }
                _usedOverrides.Add(o);
                converted++;
            }
            foreach (var (l, _) in appLayers.Where(kv => perClass.ContainsKey(kv.Value))) _usedLayers.Add(l);

            if (converted == 0)
            {
                Ini("key", "is_User_Shortcut_Key", 0);
                return;
            }
            var sb = new StringBuilder();
            sb.Append(Header(Loc.T("ショートカットキー", "Shortcut keys"))).Append('\n');
            sb.Append("[\n");
            foreach (var l in global) sb.Append(l).Append('\n');
            sb.Append("]\n");
            foreach (var (cls, lines) in perClass)
            {
                sb.Append("\n[ ").Append(cls).Append('\n');
                foreach (var l in lines) sb.Append(l).Append('\n');
                sb.Append("]\n");
            }
            AddFile(ShortcutFolder, sb.ToString());
            Ini("FilePath", "UserShortcutKey", IniPath(ShortcutFolder, _name));
            Ini("key", "is_User_Shortcut_Key", 1);
            Say(ConvLevel.Converted, Loc.T($"ショートカットキー: キー置換 {converted} 件を書き出しました", $"Shortcut keys: exported {converted} key override(s)"));
            NoteOnce(ConvLevel.Approximated, Loc.T("kasane のキー置換は、レイヤーで決まった出力のキーで判定します。DvorakJ のショートカットキーとは、キーを読み替えたときの判定が違うことがあります",
                "kasane key overrides match the output key decided by the layers. DvorakJ shortcut keys may match differently when keys are remapped"));
        }

        // ------------------------------------------------------------------
        // 書き出さなかったもの
        // ------------------------------------------------------------------

        private void ReportRest()
        {
            // レイヤー0 の、格子の外のキー（26キー・F キー以外）で、使わなかったもの
            foreach (var (sc, tok) in _layers[0])
            {
                if (_usedKeys.Contains((0, sc)) || DvorakJKeys.IsGridKey(sc, Us) || Explicit(0, sc) == null) continue;
                if (Normalize(tok) == KeycodeTable.KeyToken(sc)) continue;
                Say(ConvLevel.Skipped, Loc.T($"レイヤー0 の {KeyLabel(sc)}({tok}): DvorakJ に書く場所が無いため、書き出しません", $"{KeyLabel(sc)} ({tok}) on layer 0: DvorakJ has no place for it, so it is not exported"));
            }
            foreach (var n in _usedLayers.Where(n => n != 0 && _layers.ContainsKey(n)).OrderBy(n => n))
                foreach (var (sc, tok) in _layers[n])
                {
                    if (_usedKeys.Contains((n, sc)) || Explicit(n, sc) == null) continue;
                    Say(ConvLevel.Skipped, Loc.T($"レイヤー{n} の {KeyLabel(sc)}({tok}): DvorakJ に書く場所が無いため、書き出しません", $"{KeyLabel(sc)} ({tok}) on layer {n}: DvorakJ has no place for it, so it is not exported"));
                }
            foreach (var (n, keys) in _layers.OrderBy(kv => kv.Key))
            {
                if (_usedLayers.Contains(n)) continue;
                int count = keys.Keys.Count(sc => Explicit(n, sc) != null);
                if (count == 0) continue;
                string name = _layerNames.TryGetValue(n, out var nm) ? $"「{nm}」" : "";
                Say(ConvLevel.Skipped, Loc.T($"レイヤー{n}{name}({count} キー)は、DvorakJ の配列に当てはまらないため書き出しません", $"Layer {n} {name}({count} key(s)) does not fit any DvorakJ layout, so it is not exported"));
            }
            foreach (var o in _overrides.Where(o => !_usedOverrides.Contains(o) && IsShiftOnly(o.Mods)))
                Say(ConvLevel.Skipped, Loc.T($"キー置換 {o.Mods}+{o.Key} → {o.Replacement}: 書き出しません", $"Key override {o.Mods}+{o.Key} → {o.Replacement}: not exported"));
            foreach (var o in (_kb.KeyOverrides ?? new List<KeyOverrideDef>()).Where(o => !o.Disabled && o.Physical))
                Say(ConvLevel.Skipped, Loc.T($"キー置換 {o.Mods}+{o.Key} → {o.Replacement}: 物理キーで判定するキー置換は、DvorakJ に書き出せません", $"Key override {o.Mods}+{o.Key} → {o.Replacement}: an override matched by the physical key cannot be exported to DvorakJ"));
            if (_kb.Debounces?.Any(d => !d.Disabled) == true) Say(ConvLevel.Skipped, Loc.T("チャタリング防止は、DvorakJ に書き出せません", "Debounce entries cannot be exported to DvorakJ"));
            int combos = _kb.Combos?.Count(c => !c.Disabled) ?? 0;
            if (combos > 0) Say(ConvLevel.Skipped, Loc.T($"コンボ({combos} 個)は、DvorakJ に書き出せません", $"Combos ({combos}) cannot be exported to DvorakJ"));
            int dances = _kb.TapDances?.Count(t => !t.Disabled) ?? 0;
            if (dances > 0) Say(ConvLevel.Skipped, Loc.T($"タップダンス({dances} 個)は、DvorakJ に書き出せません", $"Tap dances ({dances}) cannot be exported to DvorakJ"));
            int triggers = _kb.Helper?.Triggers?.Count ?? 0;
            if (triggers > 0) Say(ConvLevel.Skipped, Loc.T($"ヘルパーのトリガー({triggers} 個)は、DvorakJ に書き出せません", $"Helper triggers ({triggers}) cannot be exported to DvorakJ"));
        }
    }
}
