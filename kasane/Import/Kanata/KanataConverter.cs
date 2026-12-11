using System.IO;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Import.Kanata;

/// <summary>include で読むファイル（テストではメモリ上のファイルにする）。</summary>
public interface IKanataFiles
{
    /// <summary><paramref name="name"/> を <paramref name="includedFrom"/> から見た場所で開く。無ければ null。</summary>
    (string Path, string Text)? Open(string name, string includedFrom);
}

public sealed class KanataDiskFiles : IKanataFiles
{
    public (string Path, string Text)? Open(string name, string includedFrom)
    {
        string path = Path.IsPathRooted(name) ? name : Path.Combine(Path.GetDirectoryName(includedFrom) ?? "", name);
        try { return File.Exists(path) ? (path, File.ReadAllText(path)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}

public static class KanataImporter
{
    public static ImportConversion ImportFile(string path, IKanataFiles? files = null)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ImportConversion.Failed(Loc.T($"{path} を読めません: {ex.Message}", $"Cannot read {path}: {ex.Message}"));
        }
        return ImportText(path, text, files ?? new KanataDiskFiles());
    }

    public static ImportConversion ImportText(string path, string text, IKanataFiles files) =>
        new KanataConverter(files).Convert(path, text);
}

internal enum ActKind { Key, Mods, Trans, None, Layer, Token, Macro, Helper, Unsupported }

/// <summary>Kanata の動作1つを、kasane の何にするか。</summary>
internal sealed class Act
{
    public ActKind Kind { get; init; }
    public ushort Sc { get; init; }
    public byte Mods { get; init; }
    public int Layer { get; init; }
    public string Token { get; init; } = "";
    public List<string> Keys { get; init; } = new();
    public HelperActionBody? Body { get; init; }
    public string Reason { get; init; } = "";
    public List<string> Notes { get; } = new();

    public string KeyToken => Mods == 0 ? KeycodeTable.KeyToken(Sc) : KeycodeTable.WrapWithMods(Mods, KeycodeTable.KeyToken(Sc));

    public static Act Unsupported(string reason) => new() { Kind = ActKind.Unsupported, Reason = reason };

    public Act With(IEnumerable<string> notes)
    {
        Notes.AddRange(notes);
        return this;
    }
}

/// <summary>
/// Kanata の設定（.kbd）を kasane の交換モデルに変換する。考え方は docs/IMPORT-KANATA.md。
/// defsrc の並びと deflayer の並びを突き合わせて、レイヤーごとの「スキャンコード → トークン」にする。
/// deflayer の1つ目がレイヤー0、以下、書いた順にレイヤー1、2 … になる。
/// </summary>
internal sealed class KanataConverter
{
    private readonly IKanataFiles _files;
    private readonly List<ConvLine> _lines = new();
    private readonly PortableBuilder _b = new();
    private readonly Dictionary<string, SNode> _aliases = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SNode> _vars = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _layerIndex = new(StringComparer.Ordinal);
    private readonly List<int> _holdTimeouts = new();
    private readonly List<int> _tapDanceTimeouts = new();
    private readonly List<int> _chordTimeouts = new();

    public KanataConverter(IKanataFiles files) => _files = files;

    private void Say(ConvLevel level, SourceRef? src, string text) => _lines.Add(new ConvLine(level, src, text));

    public ImportConversion Convert(string path, string text)
    {
        var forms = new List<SList>();
        Expand(path, text, forms, 0);

        // 1. 名前の表（defalias・defvar・レイヤー名）を先に作る（後ろで定義したものを前で使えるように）
        SList? defsrc = null;
        var layers = new List<(SList Form, string Name, bool IsMap)>();
        foreach (var f in forms)
        {
            switch (f.Head)
            {
                case "defsrc":
                    if (defsrc != null) Say(ConvLevel.Skipped, f.Src, Loc.T("defsrc が2つ以上あります(1つ目だけを使います)", "There is more than one defsrc (only the first is used)"));
                    else defsrc = f;
                    break;
                case "deflayer":
                case "deflayermap":
                {
                    string? name = LayerName(f);
                    if (name == null) { Say(ConvLevel.Skipped, f.Src, Loc.T($"{f.Head} の名前が読めません", $"Cannot read the name of {f.Head}")); break; }
                    if (_layerIndex.ContainsKey(name)) { Say(ConvLevel.Skipped, f.Src, Loc.T($"レイヤー {name} が2回定義されています(1つ目だけを使います)", $"Layer {name} is defined twice (only the first is used)")); break; }
                    if (_layerIndex.Count >= KbdLayerClient.MaxLayers)
                    {
                        Say(ConvLevel.Skipped, f.Src, Loc.T($"レイヤーが{KbdLayerClient.MaxLayers}枚を超えるため、{name} は変換しません", $"Layer {name} is not converted because there would be more than {KbdLayerClient.MaxLayers} layers"));
                        break;
                    }
                    _layerIndex[name] = _layerIndex.Count;
                    layers.Add((f, name, f.Head == "deflayermap"));
                    break;
                }
                case "defalias":
                    ReadPairs(f, _aliases, "defalias");
                    break;
                case "defvar":
                    ReadPairs(f, _vars, "defvar");
                    break;
            }
        }

        var file = PortableExporter.NewFile(PortableScope.Keyboard);
        file.App = "kanata import: " + Path.GetFileName(path);
        var conversion = new ImportConversion { File = file };

        if (defsrc == null && layers.Any(l => !l.IsMap))
        {
            Say(ConvLevel.Error, null, Loc.T("defsrc がありません", "There is no defsrc"));
        }
        if (layers.Count == 0) Say(ConvLevel.Error, null, Loc.T("deflayer がありません", "There is no deflayer"));

        // 2. defsrc のキー
        var src = new List<(ushort? Sc, string Name, SourceRef Src)>();
        if (defsrc != null)
        {
            foreach (var item in defsrc.Items.Skip(1))
            {
                string name = item is SAtom a ? a.Text : item.ToString() ?? "";
                ushort? sc = item is SAtom { Quoted: false } atom ? KanataKeys.Find(atom.Text) : null;
                if (sc == null) Say(ConvLevel.Skipped, item.Src, Loc.T($"defsrc のキー「{name}」は kasane のキーに対応付けられないため、この位置は変換しません", $"The defsrc key \"{name}\" cannot be mapped to a kasane key, so this position is not converted"));
                src.Add((sc, name, item.Src));
            }
        }

        // 3. レイヤー
        foreach (var (form, name, isMap) in layers)
        {
            int layer = _layerIndex[name];
            _b.SetLayerName(layer, name);
            if (isMap) ConvertLayerMap(form, layer, name);
            else ConvertLayer(form, layer, name, src);
        }

        // 4. そのほかの定義
        foreach (var f in forms)
        {
            switch (f.Head)
            {
                case "defsrc" or "deflayer" or "deflayermap" or "defalias" or "defvar":
                    break;
                case "defcfg":
                    Say(ConvLevel.Info, f.Src, Loc.T("defcfg の設定は読み飛ばしました(kasane では、割り当てのないキーはそのまま通ります)", "The defcfg settings were skipped (in kasane, keys without an assignment pass through as is)"));
                    break;
                case "defchordsv2" or "defchordsv2-experimental":
                    ConvertChords(f);
                    break;
                case "defoverrides":
                    ConvertOverrides(f);
                    break;
                case "defchords":
                    Say(ConvLevel.Skipped, f.Src, Loc.T("defchords(古い形の同時押し)は対応しません。defchordsv2 で書いたものは変換できます", "defchords (the older chord form) is not supported. Chords written with defchordsv2 can be converted"));
                    break;
                default:
                    Say(ConvLevel.Skipped, f.Src, Loc.T($"{f.Head ?? f.ToString()} は対応しません", $"{f.Head ?? f.ToString()} is not supported"));
                    break;
            }
        }

        ApplyTiming();
        file.Keyboards.Add(_b.Build());
        conversion.Lines.AddRange(_lines.Distinct());
        return conversion;
    }

    // ------------------------------------------------------------------
    // ファイルの展開（include、platform）
    // ------------------------------------------------------------------

    private void Expand(string path, string text, List<SList> forms, int depth)
    {
        var nodes = KanataSexpr.Parse(path, text, (src, msg) => Say(ConvLevel.Error, src, msg));
        ExpandNodes(path, nodes, forms, depth);
    }

    private void ExpandNodes(string path, IEnumerable<SNode> nodes, List<SList> forms, int depth)
    {
        foreach (var n in nodes)
        {
            if (n is not SList l) { Say(ConvLevel.Skipped, n.Src, Loc.T($"括弧の外の「{n}」は読み飛ばしました", $"\"{n}\" outside parentheses was skipped")); continue; }
            switch (l.Head)
            {
                case "include":
                {
                    if (l.Items.Count < 2 || l.Items[1] is not SAtom name) { Say(ConvLevel.Skipped, l.Src, Loc.T("include のファイル名が読めません", "Cannot read the file name of include")); break; }
                    if (depth > 8) { Say(ConvLevel.Skipped, l.Src, Loc.T("include が深すぎます", "include is nested too deeply")); break; }
                    var opened = _files.Open(name.Text, path);
                    if (opened == null) { Say(ConvLevel.Error, l.Src, Loc.T($"include のファイル {name.Text} が見つかりません", $"The include file {name.Text} was not found")); break; }
                    Expand(opened.Value.Path, opened.Value.Text, forms, depth + 1);
                    break;
                }
                case "platform":
                {
                    var targets = l.Items.Count > 1 && l.Items[1] is SList t ? t.Items.OfType<SAtom>().Select(a => a.Text).ToList() : new List<string>();
                    if (targets.Contains("win") || targets.Contains("winiov2") || targets.Contains("wintercept"))
                    {
                        Say(ConvLevel.Info, l.Src, Loc.T("platform: Windows 向けの定義を読みました", "platform: read the definitions for Windows"));
                        ExpandNodes(path, l.Items.Skip(2), forms, depth);
                    }
                    else
                    {
                        Say(ConvLevel.Info, l.Src, Loc.T($"platform ({string.Join(" ", targets)}): Windows 向けではないため読み飛ばしました", $"platform ({string.Join(" ", targets)}): skipped because it is not for Windows"));
                    }
                    break;
                }
                default:
                    forms.Add(l);
                    break;
            }
        }
    }

    private static string? LayerName(SList f)
    {
        if (f.Items.Count < 2) return null;
        return f.Items[1] switch
        {
            SAtom { Quoted: false } a => a.Text,
            SList { Head: { } h } => h,   // deflayermap (name)、deflayer (name icon …)
            _ => null,
        };
    }

    private void ReadPairs(SList f, Dictionary<string, SNode> into, string what)
    {
        var items = f.Items.Skip(1).ToList();
        for (int i = 0; i + 1 < items.Count; i += 2)
        {
            if (items[i] is not SAtom { Quoted: false } name) { Say(ConvLevel.Skipped, items[i].Src, Loc.T($"{what} の名前が読めません", $"Cannot read a name in {what}")); continue; }
            into[name.Text] = items[i + 1];
        }
        if (items.Count % 2 != 0) Say(ConvLevel.Skipped, items[^1].Src, Loc.T($"{what} の最後の名前に値がありません", $"The last name in {what} has no value"));
    }

    // ------------------------------------------------------------------
    // レイヤー
    // ------------------------------------------------------------------

    private void ConvertLayer(SList form, int layer, string name, List<(ushort? Sc, string Name, SourceRef Src)> src)
    {
        var items = form.Items.Skip(2).ToList();
        if (items.Count != src.Count)
            Say(ConvLevel.Skipped, form.Src, Loc.T($"deflayer {name}: キーの数({items.Count})が defsrc({src.Count})と違います(合う分だけ変換します)",
                                                   $"deflayer {name}: the number of keys ({items.Count}) differs from defsrc ({src.Count}) (only the matching part is converted)"));
        for (int i = 0; i < Math.Min(items.Count, src.Count); i++)
        {
            if (src[i].Sc is not ushort sc) continue;
            Place(layer, sc, items[i], $"deflayer {name} {src[i].Name}");
        }
    }

    private void ConvertLayerMap(SList form, int layer, string name)
    {
        var items = form.Items.Skip(2).ToList();
        for (int i = 0; i + 1 < items.Count; i += 2)
        {
            if (items[i] is not SAtom { Quoted: false } key) { Say(ConvLevel.Skipped, items[i].Src, Loc.T($"deflayermap {name}: キーが読めません", $"deflayermap {name}: cannot read a key")); continue; }
            if (key.Text is "_" or "__" or "___")
            {
                Say(ConvLevel.Skipped, key.Src, Loc.T($"deflayermap {name}: {key.Text}(ほかのキーすべて)の指定は対応しません", $"deflayermap {name}: {key.Text} (all other keys) is not supported"));
                continue;
            }
            if (KanataKeys.Find(key.Text) is not ushort sc)
            {
                Say(ConvLevel.Skipped, key.Src, Loc.T($"deflayermap {name}: キー「{key.Text}」は kasane のキーに対応付けられません", $"deflayermap {name}: the key \"{key.Text}\" cannot be mapped to a kasane key"));
                continue;
            }
            Place(layer, sc, items[i + 1], $"deflayermap {name} {key.Text}");
        }
    }

    private void Place(int layer, ushort sc, SNode node, string label)
    {
        var act = Resolve(node, 0);
        if (act.Kind == ActKind.Trans) return;
        // レイヤー0 で、元のキーをそのまま出すものは、割り当てなしと同じなので書かない。
        if (layer == 0 && act.Kind == ActKind.Key && act.Mods == 0 && act.Sc == sc && act.Notes.Count == 0) return;
        string? token = TokenOf(act, out string? reason, label);
        if (token == null) { Say(ConvLevel.Skipped, node.Src, $"{label}: {reason}"); return; }
        _b.Set(layer, sc, token);
        Report(node.Src, act, Loc.T($"{label} → レイヤー{layer} {PortableExporter.ScName(sc)} = {token}", $"{label} → layer {layer} {PortableExporter.ScName(sc)} = {token}"));
    }

    private void Report(SourceRef src, Act act, string text)
    {
        if (act.Notes.Count == 0) Say(ConvLevel.Converted, src, text);
        else Say(ConvLevel.Approximated, src, text + " — " + string.Join(" / ", act.Notes.Distinct()));
    }

    /// <summary>動作を、レイヤーに置く1つのトークンにする（マクロ・ヘルパー動作は登録する）。置けなければ null と理由。</summary>
    private string? TokenOf(Act act, out string? reason, string label)
    {
        reason = null;
        switch (act.Kind)
        {
            case ActKind.Key: return act.KeyToken;
            case ActKind.Trans: return "KC_TRNS";
            case ActKind.None: return "KC_NO";
            case ActKind.Layer: return $"MO({act.Layer})";
            case ActKind.Token: return act.Token;
            case ActKind.Macro:
            {
                string? t = _b.Macro(act.Keys);
                if (t == null) reason = Loc.T($"マクロにできません(マクロが{KbdLayerClient.MaxMacroCount}個を超えるか、手順が{KbdLayerClient.MaxMacroSteps}を超えます)", $"Cannot be made into a macro (more than {KbdLayerClient.MaxMacroCount} macros, or more than {KbdLayerClient.MaxMacroSteps} steps)");
                return t;
            }
            case ActKind.Helper: return _b.Helper(act.Body!, label);
            case ActKind.Mods:
                reason = Loc.T("複数の修飾キーを押し続けるだけの動作は対応しません", "An action that only holds several modifier keys is not supported");
                return null;
            default:
                reason = act.Reason;
                return null;
        }
    }

    // ------------------------------------------------------------------
    // 動作の解釈
    // ------------------------------------------------------------------

    private static readonly HashSet<string> TransparentNames = new(StringComparer.Ordinal) { "_", "‗", "≝" };
    private static readonly HashSet<string> NoneNames = new(StringComparer.Ordinal) { "XX", "✗", "∅", "•" };
    private static readonly HashSet<string> TapHoldHeads = new(StringComparer.Ordinal)
    {
        "tap-hold", "tap-hold-press", "tap-hold-release", "tap-hold-press-timeout", "tap-hold-release-timeout",
        "tap-hold-release-keys", "tap-hold-except-keys", "tap-hold-tap-keys", "tap-hold-release-tap-keys-release",
    };
    private static readonly HashSet<string> OneShotHeads = new(StringComparer.Ordinal)
    {
        "one-shot", "one-shot-press", "one-shot-release", "one-shot-press-pcancel", "one-shot-release-pcancel",
    };
    private static readonly HashSet<string> MacroHeads = new(StringComparer.Ordinal)
    {
        "macro", "macro-release-cancel", "macro-cancel-on-press", "macro-release-cancel-and-cancel-on-press",
        "macro-repeat", "macro-repeat-release-cancel", "macro-repeat-cancel-on-press", "macro-repeat-release-cancel-and-cancel-on-press",
    };

    private Act Resolve(SNode node, int depth)
    {
        if (depth > 24) return Act.Unsupported(Loc.T("エイリアス・変数の参照が深すぎます(循環していませんか)", "Alias / variable references are nested too deeply (is there a loop?)"));
        if (node is SAtom atom) return ResolveAtom(atom, depth);
        var list = (SList)node;
        string? head = list.Head;
        if (head == null) return Act.Unsupported(Loc.T($"動作「{list}」が読めません", $"Cannot read the action \"{list}\""));
        var args = list.Items.Skip(1).ToList();

        if (TapHoldHeads.Contains(head)) return TapHold(head, args, depth);
        if (OneShotHeads.Contains(head)) return OneShot(head, args, depth);
        if (MacroHeads.Contains(head)) return Macro(head, args, depth);
        switch (head)
        {
            case "layer-while-held":
            case "layer-toggle":
            {
                int? layer = LayerArg(args, out string? err);
                return layer == null ? Act.Unsupported(err!) : new Act { Kind = ActKind.Layer, Layer = layer.Value };
            }
            case "layer-switch":
            {
                int? layer = LayerArg(args, out string? err);
                return layer == null ? Act.Unsupported(err!) : new Act { Kind = ActKind.Token, Token = $"DF({layer})" };
            }
            case "multi":
                return Multi(args, depth);
            case "tap-dance":
            case "tap-dance-eager":
                return TapDance(head, args, depth);
            case "cmd":
            case "cmd-log":
            {
                var parts = args.Skip(head == "cmd-log" ? 2 : 0).OfType<SAtom>().Select(a => a.Text).ToList();
                if (parts.Count == 0) return Act.Unsupported(Loc.T($"{head} のコマンドがありません", $"{head} has no command"));
                var body = new HelperActionBody
                {
                    Type = HelperActionBody.Launch, Path = parts[0],
                    Args = parts.Count > 1 ? string.Join(" ", parts.Skip(1).Select(p => p.Contains(' ') ? $"\"{p}\"" : p)) : null,
                };
                var act = new Act { Kind = ActKind.Helper, Body = body };
                act.Notes.Add(Loc.T("コマンドは、トレイの kasane がヘルパー動作として起動します", "The command is started by the kasane tray as a helper action"));
                return act;
            }
            case "unicode":
            case "🔣":
            {
                if (args.Count == 0 || args[0] is not SAtom ch) return Act.Unsupported(Loc.T("unicode の文字が読めません", "Cannot read the character of unicode"));
                var act = new Act { Kind = ActKind.Helper, Body = new HelperActionBody { Type = HelperActionBody.TextInput, Text = ch.Text } };
                act.Notes.Add(Loc.T("文字の入力は、トレイの kasane がヘルパー動作として行います", "The character is typed by the kasane tray as a helper action"));
                return act;
            }
            default:
                return Act.Unsupported(Loc.T($"{head} は対応しません", $"{head} is not supported"));
        }
    }

    private Act ResolveAtom(SAtom atom, int depth)
    {
        string t = atom.Text;
        if (atom.Quoted) return Act.Unsupported(Loc.T($"文字列 \"{t}\" は動作として読めません", $"The string \"{t}\" cannot be read as an action"));
        if (TransparentNames.Contains(t)) return new Act { Kind = ActKind.Trans };
        if (NoneNames.Contains(t)) return new Act { Kind = ActKind.None };
        if (t.Length > 1 && t[0] == '@')
        {
            string name = t[1..];
            return _aliases.TryGetValue(name, out var target)
                ? Resolve(target, depth + 1)
                : Act.Unsupported(Loc.T($"エイリアス @{name} が定義されていません", $"The alias @{name} is not defined"));
        }
        if (t.Length > 1 && t[0] == '$')
        {
            string name = t[1..];
            return _vars.TryGetValue(name, out var target)
                ? Resolve(target, depth + 1)
                : Act.Unsupported(Loc.T($"変数 ${name} が定義されていません", $"The variable ${name} is not defined"));
        }

        // C-S-a のような修飾キーの前置き
        byte mods = 0;
        string rest = t;
        bool found;
        do
        {
            found = false;
            foreach (var (prefix, mask) in KanataKeys.Prefixes)
            {
                if (rest.Length > prefix.Length && rest.StartsWith(prefix, StringComparison.Ordinal) && KanataKeys.Find(rest) == null)
                {
                    mods |= mask;
                    rest = rest[prefix.Length..];
                    found = true;
                    break;
                }
            }
        } while (found);

        if (KanataKeys.Find(rest) is ushort sc) return new Act { Kind = ActKind.Key, Sc = sc, Mods = mods };
        return Act.Unsupported(Loc.T($"「{t}」は kasane のキーに対応付けられません", $"\"{t}\" cannot be mapped to a kasane key"));
    }

    private int? LayerArg(List<SNode> args, out string? error)
    {
        error = null;
        if (args.Count == 0 || args[0] is not SAtom { Quoted: false } a) { error = Loc.T("レイヤー名が読めません", "Cannot read the layer name"); return null; }
        if (_layerIndex.TryGetValue(a.Text, out int layer)) return layer;
        error = Loc.T($"レイヤー {a.Text} がありません(または変換していません)", $"Layer {a.Text} does not exist (or was not converted)");
        return null;
    }

    private int? IntOf(SNode node, int depth = 0)
    {
        if (node is not SAtom a || depth > 8) return null;
        if (a.Text.StartsWith('$') && _vars.TryGetValue(a.Text[1..], out var v)) return IntOf(v, depth + 1);
        return int.TryParse(a.Text, out int n) ? n : null;
    }

    private static bool IsPlainModifier(Act a) => a.Kind == ActKind.Key && a.Mods == 0 && PortableBuilder.ModifierBit(a.Sc) >= 0;
    private static bool IsPlainKey(Act a) => a.Kind == ActKind.Key && a.Mods == 0;

    private Act TapHold(string head, List<SNode> args, int depth)
    {
        if (args.Count < 4) return Act.Unsupported(Loc.T($"{head} の引数が足りません", $"{head} does not have enough arguments"));
        if (IntOf(args[1]) is int holdMs) _holdTimeouts.Add(holdMs);
        var tap = Resolve(args[2], depth + 1);
        var hold = Resolve(args[3], depth + 1);
        var notes = tap.Notes.Concat(hold.Notes).ToList();
        if (head != "tap-hold")
            notes.Add(Loc.T($"{head} の判定の違いは再現しません(タップとホールドの判定は、設定画面の方式に従います)", $"The behavior differences of {head} are not reproduced (tap/hold decisions follow the method in the settings)"));

        if (IsPlainKey(tap))
        {
            string tapKey = KeycodeTable.KeyToken(tap.Sc);
            if (IsPlainModifier(hold))
                return new Act { Kind = ActKind.Token, Token = $"MT({KeycodeTable.ModifierNames[PortableBuilder.ModifierBit(hold.Sc)]},{tapKey})" }.With(notes);
            if (hold.Kind == ActKind.Layer)
                return new Act { Kind = ActKind.Token, Token = $"LT({hold.Layer},{tapKey})" }.With(notes);
        }

        // MT / LT にできないものは、タップダンスの「1回タップ」と「1回ホールド」にする。
        string? tapTok = TokenOf(tap, out string? r1, head);
        string? holdTok = TokenOf(hold, out string? r2, head);
        if (tapTok == null || holdTok == null) return Act.Unsupported($"{head}: {r1 ?? r2}");
        string? td = _b.TapDance(tapTok, holdTok);
        if (td == null) return Act.Unsupported(Loc.T($"タップダンスが{KbdLayerClient.MaxTapDanceCount}個を超えるため変換しません", $"Not converted because there would be more than {KbdLayerClient.MaxTapDanceCount} tap dances"));
        notes.Add(Loc.T("MT / LT にできない組み合わせのため、タップダンス(1回タップ・1回ホールド)にしました", "Made into a tap dance (single tap / single hold) because the combination cannot be MT / LT"));
        return new Act { Kind = ActKind.Token, Token = td }.With(notes);
    }

    private Act OneShot(string head, List<SNode> args, int depth)
    {
        if (args.Count < 2) return Act.Unsupported(Loc.T($"{head} の引数が足りません", $"{head} does not have enough arguments"));
        var inner = Resolve(args[1], depth + 1);
        Act result;
        if (IsPlainModifier(inner)) result = new Act { Kind = ActKind.Token, Token = $"OSM({KeycodeTable.ModMaskToNames((byte)(1 << PortableBuilder.ModifierBit(inner.Sc)))})" };
        else if (inner.Kind == ActKind.Mods) result = new Act { Kind = ActKind.Token, Token = $"OSM({KeycodeTable.ModMaskToNames(inner.Mods)})" };
        else if (inner.Kind == ActKind.Layer) result = new Act { Kind = ActKind.Token, Token = $"OSL({inner.Layer})" };
        else return Act.Unsupported(Loc.T($"{head}: 修飾キーかレイヤー以外のワンショットは対応しません", $"{head}: one-shot of something other than a modifier or layer is not supported"));
        result.Notes.Add(Loc.T("ワンショットの時間の指定は使いません", "The one-shot timeout is not used"));
        return result;
    }

    private Act Multi(List<SNode> args, int depth)
    {
        byte mods = 0;
        Act? key = null, layer = null;
        var notes = new List<string>();
        foreach (var arg in args)
        {
            var a = Resolve(arg, depth + 1);
            notes.AddRange(a.Notes);
            if (IsPlainModifier(a)) mods |= (byte)(1 << PortableBuilder.ModifierBit(a.Sc));
            else if (a.Kind == ActKind.Mods) mods |= a.Mods;
            else if (a.Kind == ActKind.Key && key == null) { key = a; mods |= a.Mods; }
            else if (a.Kind == ActKind.Layer && layer == null) layer = a;
            else return Act.Unsupported(Loc.T("multi: 修飾キーと、キー1つ(またはレイヤー1つ)の組み合わせだけに対応します", "multi: only modifier keys plus one key (or one layer) are supported"));
        }
        if (key != null && layer != null) return Act.Unsupported(Loc.T("multi: キーとレイヤーを同時に操作するものは対応しません", "multi: operating a key and a layer at the same time is not supported"));
        if (key != null) return new Act { Kind = ActKind.Key, Sc = key.Sc, Mods = mods }.With(notes);
        if (layer != null)
            return mods == 0 ? layer : new Act { Kind = ActKind.Token, Token = $"LM({layer.Layer},{KeycodeTable.ModMaskToNames(mods)})" }.With(notes);
        if (mods == 0) return Act.Unsupported(Loc.T("multi の中身がありません", "multi is empty"));
        if (System.Numerics.BitOperations.PopCount(mods) == 1)
            return new Act { Kind = ActKind.Key, Sc = KeycodeTable.ModifierScanCodes[System.Numerics.BitOperations.TrailingZeroCount(mods)] }.With(notes);
        return new Act { Kind = ActKind.Mods, Mods = mods }.With(notes);
    }

    private Act Macro(string head, List<SNode> args, int depth)
    {
        var keys = new List<string>();
        var notes = new List<string>();
        bool delays = false;
        foreach (var arg in args)
        {
            if (IntOf(arg) != null) { delays = true; continue; }
            var a = Resolve(arg, depth + 1);
            if (a.Kind != ActKind.Key) return Act.Unsupported(Loc.T($"{head}: キー以外の動作({arg})を含むマクロは対応しません", $"{head}: macros containing actions other than keys ({arg}) are not supported"));
            keys.Add(a.KeyToken);
        }
        if (keys.Count == 0) return Act.Unsupported(Loc.T($"{head} にキーがありません", $"{head} has no keys"));
        if (delays) notes.Add(Loc.T("マクロの待ち時間は使いません", "Delays in the macro are not used"));
        if (head.StartsWith("macro-repeat", StringComparison.Ordinal)) notes.Add(Loc.T("押し続けたときの繰り返しはしません", "The macro is not repeated while held"));
        if (head != "macro" && !head.StartsWith("macro-repeat", StringComparison.Ordinal)) notes.Add(Loc.T($"{head} の取り消しの動きは再現しません", $"The cancel behavior of {head} is not reproduced"));
        return new Act { Kind = ActKind.Macro, Keys = keys }.With(notes);
    }

    private Act TapDance(string head, List<SNode> args, int depth)
    {
        if (args.Count < 2 || args[1] is not SList actions) return Act.Unsupported(Loc.T($"{head} の引数が読めません", $"Cannot read the arguments of {head}"));
        if (IntOf(args[0]) is int ms) _tapDanceTimeouts.Add(ms);
        var tokens = new List<string>();
        var notes = new List<string>();
        foreach (var item in actions.Items.Take(3))
        {
            var a = Resolve(item, depth + 1);
            notes.AddRange(a.Notes);
            string? t = TokenOf(a, out string? reason, head);
            if (t == null) return Act.Unsupported($"{head}: {reason}");
            tokens.Add(t);
        }
        if (tokens.Count == 0) return Act.Unsupported(Loc.T($"{head} に動作がありません", $"{head} has no actions"));
        if (actions.Items.Count > 3) notes.Add(Loc.T($"4回目以降のタップ({actions.Items.Count - 3}個)は変換しません(kasane は3回まで)", $"Taps from the 4th on ({actions.Items.Count - 3}) are not converted (kasane supports up to 3)"));
        if (head == "tap-dance-eager") notes.Add(Loc.T("tap-dance-eager の、タップごとにすぐ出す動きは再現しません", "The immediate output on each tap of tap-dance-eager is not reproduced"));
        string? td = _b.TapDance(tokens[0], "", tokens.ElementAtOrDefault(1) ?? "", tokens.ElementAtOrDefault(2) ?? "");
        if (td == null) return Act.Unsupported(Loc.T($"タップダンスが{KbdLayerClient.MaxTapDanceCount}個を超えるため変換しません", $"Not converted because there would be more than {KbdLayerClient.MaxTapDanceCount} tap dances"));
        return new Act { Kind = ActKind.Token, Token = td }.With(notes);
    }

    // ------------------------------------------------------------------
    // 同時押し・キー置換
    // ------------------------------------------------------------------

    private void ConvertChords(SList f)
    {
        var items = f.Items.Skip(1).ToList();
        for (int i = 0; i + 1 < items.Count; i += 5)
        {
            var src = items[i].Src;
            if (items[i] is not SList keys) { Say(ConvLevel.Skipped, src, Loc.T("defchordsv2: キーの並びが読めません", "defchordsv2: cannot read the key list")); continue; }
            string label = $"defchordsv2 {keys}";
            if (keys.Items.Count != 2) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: {keys.Items.Count}キーの同時押しは対応しません(2キーのみ)", $"{label}: pressing {keys.Items.Count} keys at once is not supported (2 keys only)")); continue; }
            var scs = keys.Items.Select(k => k is SAtom a ? KanataKeys.Find(a.Text) : null).ToList();
            if (scs.Any(s => s == null)) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: キーを kasane のキーに対応付けられません", $"{label}: the keys cannot be mapped to kasane keys")); continue; }
            var act = Resolve(items[i + 1], 0);
            if (act.Kind is not (ActKind.Key or ActKind.Macro)) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 出力は、キーかキーの列(マクロ)だけに対応します", $"{label}: only a key or a sequence of keys (macro) is supported as output")); continue; }
            string? output = TokenOf(act, out string? reason, label);
            if (output == null) { Say(ConvLevel.Skipped, src, $"{label}: {reason}"); continue; }
            if (i + 2 < items.Count && IntOf(items[i + 2]) is int ms) _chordTimeouts.Add(ms);
            if (!_b.AddCombo(scs[0]!.Value, scs[1]!.Value, output, out string? err)) { Say(ConvLevel.Skipped, src, $"{label}: {err}"); continue; }
            if (i + 4 < items.Count && items[i + 4] is SList { Items.Count: > 0 })
                act.Notes.Add(Loc.T("無効にするレイヤーの指定は使いません(kasane のコンボはすべてのレイヤーで効きます)", "The disabled layers are not used (kasane combos work on all layers)"));
            if (i + 3 < items.Count && items[i + 3] is SAtom { Text: not "all-released" } rel)
                act.Notes.Add(Loc.T($"離したときの動き({rel.Text})は再現しません", $"The release behavior ({rel.Text}) is not reproduced"));
            Report(src, act, Loc.T($"{label} → コンボ {output}", $"{label} → combo {output}"));
        }
    }

    private void ConvertOverrides(SList f)
    {
        var items = f.Items.Skip(1).ToList();
        for (int i = 0; i + 1 < items.Count; i += 2)
        {
            var src = items[i].Src;
            string label = $"defoverrides {items[i]} {items[i + 1]}";
            if (!SplitChord(items[i], out byte inMods, out ushort inKey) || !SplitChord(items[i + 1], out byte outMods, out ushort outKey))
            {
                Say(ConvLevel.Skipped, src, Loc.T($"{label}: 修飾キーとキー1つの組み合わせだけに対応します", $"{label}: only modifier keys plus one key are supported"));
                continue;
            }
            if (inMods == 0) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 修飾キーのない置き換えは、キー置換にできません", $"{label}: a replacement without modifier keys cannot be made into a key override")); continue; }
            string replacement = outMods == 0 ? KeycodeTable.KeyToken(outKey) : KeycodeTable.WrapWithMods(outMods, KeycodeTable.KeyToken(outKey));
            if (!_b.AddOverride(PortableBuilder.OverrideMods(inMods), KeycodeTable.KeyToken(inKey), replacement))
            {
                Say(ConvLevel.Skipped, src, Loc.T($"{label}: キー置換が{KbdLayerClient.MaxKeyOverrideCount}個を超えるため変換しません", $"{label}: not converted because there would be more than {KbdLayerClient.MaxKeyOverrideCount} key overrides"));
                continue;
            }
            if ((inMods & 0xF0) != 0) Say(ConvLevel.Approximated, src, Loc.T($"{label} → キー置換 {replacement} — 条件の修飾キーの左右は区別しません", $"{label} → key override {replacement} — left and right modifier keys are not distinguished in the condition"));
            else Say(ConvLevel.Converted, src, Loc.T($"{label} → キー置換 {replacement}", $"{label} → key override {replacement}"));
        }
    }

    /// <summary>
    /// (lsft a) のような「修飾キー＋キー1つ」の並びを分ける。修飾キーでないキーがちょうど1つあればそれをキーにする。
    /// 修飾キーだけの並び（(lsft lctl) など）は、最後のキーをキーにする。
    /// </summary>
    private static bool SplitChord(SNode node, out byte mods, out ushort key)
    {
        mods = 0;
        key = 0;
        if (node is not SList { Items.Count: > 0 } list) return false;
        var scs = new List<ushort>();
        foreach (var item in list.Items)
        {
            if (item is not SAtom a || KanataKeys.Find(a.Text) is not ushort sc) return false;
            scs.Add(sc);
        }
        var plain = scs.Where(s => PortableBuilder.ModifierBit(s) < 0).ToList();
        if (plain.Count > 1) return false;
        key = plain.Count == 1 ? plain[0] : scs[^1];
        foreach (var sc in scs)
            if (sc != key) mods |= (byte)(1 << PortableBuilder.ModifierBit(sc));
        return true;
    }

    // ------------------------------------------------------------------
    // タイミング
    // ------------------------------------------------------------------

    private void ApplyTiming()
    {
        uint Pick(List<int> values, string what)
        {
            if (values.Count == 0) return 0;
            var groups = values.GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
            if (groups.Count > 1)
                Say(ConvLevel.Approximated, null, Loc.T($"{what}の時間が {string.Join("・", groups.Select(g => g.Key + "ms"))} とまちまちのため、いちばん多い {groups[0].Key}ms にしました(kasane はキーボードで1つ)",
                                                        $"The {what} times vary ({string.Join(", ", groups.Select(g => g.Key + "ms"))}), so the most common, {groups[0].Key}ms, was used (kasane has one per keyboard)"));
            return (uint)Math.Clamp(groups[0].Key, 1, 5000);
        }
        var timing = new PortableTiming
        {
            TapTermMs = Pick(_holdTimeouts, Loc.T("タップホールド", "tap-hold ")),
            TapDanceTermMs = Pick(_tapDanceTimeouts, Loc.T("タップダンス", "tap dance ")),
            ComboTermMs = Pick(_chordTimeouts, Loc.T("同時押し", "chord ")),
        };
        if (timing.TapTermMs + timing.TapDanceTermMs + timing.ComboTermMs > 0)
        {
            _b.Timing = timing;
            Say(ConvLevel.Converted, null, Loc.T("タイミング(タップホールド・タップダンス・同時押しの時間)を読み込みました", "Timing (tap-hold, tap dance and chord times) was imported"));
        }
    }
}
