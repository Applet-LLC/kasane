using System.IO;
using Kasane.Model;

namespace Kasane.Import.DvorakJ;

/// <summary>DvorakJ のファイルを読む（テストではメモリ上のファイルにする）。</summary>
public interface IDvorakJFiles
{
    /// <summary>ファイルの中身。無い・読めないなら null。</summary>
    byte[]? Read(string path);
}

public sealed class DvorakJDiskFiles : IDvorakJFiles
{
    public byte[]? Read(string path)
    {
        try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>配列ファイル1つを取り込むときの、ファイルの種類。</summary>
public enum DvorakJFileKind { Auto, English, Japanese, MuhenkanHenkan, FunctionKey, ShortcutKey }

/// <summary>
/// DvorakJ の設定の取り込み。DvorakJ のフォルダ（user\setting.ini があるフォルダ）を選ぶと、setting.ini と、そこから使っている
/// 配列ファイル・置換表をまとめて読む。配列ファイル1つだけを選ぶこともできる。
/// </summary>
public static class DvorakJImporter
{
    public const string SettingIni = "setting.ini";

    /// <summary>
    /// DvorakJ のフォルダを探す。<paramref name="path"/> が DvorakJ のフォルダ・その user フォルダ・setting.ini・フォルダの中のファイルの
    /// どれでも、user\setting.ini があるフォルダを返す。無ければ null。
    /// </summary>
    public static string? FindRoot(string path, IDvorakJFiles? files = null)
    {
        files ??= new DvorakJDiskFiles();
        string? dir = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        for (int depth = 0; dir != null && depth < 8; depth++)
        {
            if (files.Read(Path.Combine(dir, "user", SettingIni)) != null) return dir;
            if (string.Equals(Path.GetFileName(dir), "user", StringComparison.OrdinalIgnoreCase) && files.Read(Path.Combine(dir, SettingIni)) != null)
                return Path.GetDirectoryName(dir);
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    /// <summary>DvorakJ のフォルダから、setting.ini で使っている設定をまとめて取り込む。</summary>
    public static ImportConversion ImportFolder(string root, DvorakJImportOptions? options = null, IDvorakJFiles? files = null)
    {
        files ??= new DvorakJDiskFiles();
        options ??= new DvorakJImportOptions();
        string iniPath = Path.Combine(root, "user", SettingIni);
        var iniBytes = files.Read(iniPath);
        if (iniBytes == null)
            return ImportConversion.Failed(Loc.T($"{iniPath} がありません。DvorakJ のフォルダを選んでください", $"{iniPath} was not found. Choose the DvorakJ folder"));
        var settings = DvjSettings.Parse(DvorakJText.Decode(iniBytes));
        var lines = new List<ConvLine>();

        string? Resolve(string key)
        {
            string? v = settings.Get("FilePath", key)?.Trim();
            if (string.IsNullOrEmpty(v) || v == "ERROR") return null;
            return Path.IsPathRooted(v) ? v : Path.GetFullPath(Path.Combine(root, v));
        }

        DvjLayout? Layout(string key, string what, bool enabled = true)
        {
            string? p = Resolve(key);
            if (p == null) return null;
            if (!enabled)
            {
                lines.Add(new ConvLine(ConvLevel.Info, null, Loc.T($"{what}({Path.GetFileName(p)})は、DvorakJ で使わない設定になっているため変換しません", $"The {what} ({Path.GetFileName(p)}) is turned off in DvorakJ, so it is not converted")));
                return null;
            }
            var bytes = files.Read(p);
            if (bytes == null)
            {
                lines.Add(new ConvLine(ConvLevel.Skipped, null, Loc.T($"{what}のファイル {p} を読めません", $"Cannot read the {what} file {p}")));
                return null;
            }
            return DvorakJParser.Parse(p, DvorakJText.Decode(bytes));
        }

        var english = Layout("UserEnglishLayout", Loc.T("直接入力用配列", "direct input layout"));
        var japanese = Layout("UserJapaneseLayout", Loc.T("日本語入力用配列", "Japanese input layout"));
        var muhenkan = Layout("UserShortcutKeyMuhenkanHenkan", Loc.T("無変換・変換の設定", "Muhenkan/Henkan settings"), settings.Flag("key", "is_Muhenkan_Henkan"));
        var function = Layout("UserFunctionKey", Loc.T("ファンクションキーの設定", "function key settings"), settings.Flag("key", "is_User_Function_Key"));
        DvjShortcutFile? shortcut = null;
        if (Resolve("UserShortcutKey") is { } sp)
        {
            if (!settings.Flag("key", "is_User_Shortcut_Key"))
                lines.Add(new ConvLine(ConvLevel.Info, null, Loc.T($"ショートカットキーの設定({Path.GetFileName(sp)})は、DvorakJ で使わない設定になっているため変換しません", $"The shortcut settings ({Path.GetFileName(sp)}) are turned off in DvorakJ, so they are not converted")));
            else if (files.Read(sp) is { } sb) shortcut = DvjShortcutFile.Parse(sp, DvorakJText.Decode(sb));
            else lines.Add(new ConvLine(ConvLevel.Skipped, null, Loc.T($"ショートカットキーのファイル {sp} を読めません", $"Cannot read the shortcut file {sp}")));
        }
        if (settings.Flag("key", "is_User_Ten_Key"))
            lines.Add(new ConvLine(ConvLevel.Skipped, null, Loc.T("テンキーの設定は、まだ変換しません", "Numeric keypad settings are not converted yet")));
        if (settings.Flag("mouse", "is_KuruKuruScroll") || settings.Flag("mouse", "is_Lion_style"))
            lines.Add(new ConvLine(ConvLevel.Skipped, null, Loc.T("マウスの設定(くるくるスクロールなど)は変換しません", "Mouse settings (circular scrolling and so on) are not converted")));
        if (settings.Flag("key", "Is_skkime_mode") || settings.Flag("key", "Is_googleime_mode"))
            lines.Add(new ConvLine(ConvLevel.Info, null, Loc.T("SKK IME・Google 日本語入力向けの置換表は使いません(通常の表で変換します)", "The replacement tables for SKK IME and Google Japanese Input are not used (the normal tables are used)")));

        var ctx = LoadContext(root, settings, files, lines);
        var src = new DvjSources
        {
            Label = Path.GetFileName(root.TrimEnd('\\', '/')),
            Settings = settings,
            Ctx = ctx,
            English = english,
            Japanese = japanese,
            MuhenkanHenkan = muhenkan,
            FunctionKey = function,
            Shortcut = shortcut,
        };
        src.Lines.AddRange(lines);
        return new DvorakJConverter(src, options).Convert();
    }

    /// <summary>
    /// 配列ファイル1つを取り込む。種類は、ファイルの1行目と置き場所（data\others\… の名前）から決める。
    /// DvorakJ のフォルダの中のファイルなら、setting.ini の英語配列・かな入力の設定と、置換表も使う（使う配列ファイルは、選んだものだけ）。
    /// </summary>
    public static ImportConversion ImportFile(string path, DvorakJImportOptions? options = null, IDvorakJFiles? files = null,
                                              DvorakJFileKind kind = DvorakJFileKind.Auto)
    {
        files ??= new DvorakJDiskFiles();
        options ??= new DvorakJImportOptions();
        var bytes = files.Read(path);
        if (bytes == null) return ImportConversion.Failed(Loc.T($"{path} を読めません", $"Cannot read {path}"));
        if (string.Equals(Path.GetFileName(path), SettingIni, StringComparison.OrdinalIgnoreCase) && FindRoot(path, files) is { } r)
            return ImportFolder(r, options, files);

        string text = DvorakJText.Decode(bytes);
        var lines = new List<ConvLine>();
        string? root = FindRoot(path, files);
        DvjSettings? settings = null;
        if (root != null && files.Read(Path.Combine(root, "user", SettingIni)) is { } ini)
        {
            var all = DvjSettings.Parse(DvorakJText.Decode(ini));
            // setting.ini のうち、配列の読み方に関わる値だけを使う（ほかの配列ファイルやキーの置き換えは取り込まない）。
            settings = new DvjSettings();
            var keySection = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in new[] { "is_US_keyboard", "Is_kana_typing_mode", "is_using_English_layout_on_Alphanumeric_Mode" })
                if (all.Get("key", k) is { } v) keySection[k] = v;
            settings.Sections["key"] = keySection;
            if (all.Get("general", "MaximalGT_JPN") is { } gt)
                settings.Sections["general"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["MaximalGT_JPN"] = gt };
            // 同時打鍵の判定（かな配列の割合・キーリピート・すべてのキーを離鍵キーにする）
            var special = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in new[] { "proportion_of_simultaneous_keydown_events_JPN", "proportion_mode_JPN", "key_repeat_delay_JPN" })
                if (all.Get("special_setting", k) is { } v) special[k] = v;
            settings.Sections["special_setting"] = special;
            lines.Add(new ConvLine(ConvLevel.Info, null, Loc.T($"DvorakJ のフォルダ({root})の setting.ini から、キーボードの種類とかな入力の設定を使います", $"Uses the keyboard type and kana input settings from setting.ini in the DvorakJ folder ({root})")));
        }

        if (kind == DvorakJFileKind.Auto) kind = GuessKind(path, text);
        var ctx = LoadContext(root, settings, files, lines);
        DvjLayout? Lay() => DvorakJParser.Parse(path, text);
        var src = new DvjSources
        {
            Label = Path.GetFileName(path),
            Settings = settings,
            Ctx = ctx,
            English = kind == DvorakJFileKind.English ? Lay() : null,
            Japanese = kind == DvorakJFileKind.Japanese ? Lay() : null,
            MuhenkanHenkan = kind == DvorakJFileKind.MuhenkanHenkan ? Lay() : null,
            FunctionKey = kind == DvorakJFileKind.FunctionKey ? Lay() : null,
            Shortcut = kind == DvorakJFileKind.ShortcutKey ? DvjShortcutFile.Parse(path, text) : null,
        };
        src.Lines.AddRange(lines);
        return new DvorakJConverter(src, options).Convert();
    }

    /// <summary>
    /// かな配列の画面で直した、DvorakJ の書式のテキスト（日本語入力用配列 1 つ）を、かな配列にする。
    /// テキストに無い設定（出力の形式・レイヤー・判定の方式と時間など）は <paramref name="current"/> のまま。
    /// 変換できなければ、Layout は null（理由は報告に入る）。
    /// </summary>
    public static (KanaLayoutDef? Layout, ImportConversion Report) ImportKanaText(string text, KanaLayoutDef current, bool us)
    {
        var settings = new DvjSettings();
        settings.Sections["key"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["is_US_keyboard"] = us ? "1" : "0",
            ["Is_kana_typing_mode"] = current.Output == "jis-kana" ? "1" : "0",
        };
        string name = string.IsNullOrWhiteSpace(current.Name) ? "kana" : current.Name.Trim();
        var src = new DvjSources
        {
            Label = name,
            Settings = settings,
            Ctx = new DvjOutputContext { Us = us, KanaTyping = current.Output == "jis-kana" },
            Japanese = DvorakJParser.Parse(name + ".txt", text),
        };
        var report = new DvorakJConverter(src, new DvorakJImportOptions { JapaneseLayer = Math.Max(1, current.Layer), ImeLink = false, KanaOnly = true }).Convert();
        var def = report.File.Keyboards.FirstOrDefault()?.KanaLayout;
        if (def == null)
        {
            if (!report.HasError) report.Lines.Add(new ConvLine(ConvLevel.Error, null, Loc.T("かな配列にできませんでした", "Could not make a kana layout")));
            return (null, report);
        }
        def.Name = current.Name;
        def.Enabled = current.Enabled;
        def.Layer = current.Layer;
        def.Mode = current.Mode;
        def.OnEnter = current.OnEnter;
        def.OnExit = current.OnExit;
        def.TermMs = current.TermMs;
        def.RatioPercent = current.RatioPercent;
        def.MinOverlapMs = current.MinOverlapMs;
        def.RepeatDelayMs = current.RepeatDelayMs;
        def.ContinuousShift = current.ContinuousShift;
        def.AllReleaseKeys = current.AllReleaseKeys;
        // テキストに無い親指キーの指定は、元の表から写す（押下式）。離鍵キー（+）は、離鍵式のときだけ。
        foreach (var k in def.Keys)
        {
            var old = current.Keys.FirstOrDefault(o => o.Key == k.Key);
            if (old != null) { k.Thumb = old.Thumb; k.Tap = old.Tap; }
            if (!def.IsRelease) k.Release = false;
        }
        var errors = new List<string>();
        if (KanaLayoutService.BuildBlob(def, new List<string>(), errors) == null)
        {
            foreach (var e in errors) report.Lines.Add(new ConvLine(ConvLevel.Error, null, e));
            return (null, report);
        }
        return (def, report);
    }

    /// <summary>
    /// かな配列の画面で直した DvorakJ の書式のテキストを、今の配列と同じ種類で読み直す。
    /// 今の配列が NICOLA なら、テキストが親指シフト型のときは NICOLA に、そうでなければかな配列にして <c>KindChanged</c> を立てる。
    /// 今の配列がかな配列なら、<see cref="ImportKanaText"/> と同じ（いつもかな配列）。
    /// テキストに無い設定（出力の形式・レイヤー・判定の時間など）は、今の配列から写す。変換できなければ、両方 null。
    /// </summary>
    public static LayoutTextResult ImportLayoutText(string text, NicolaDef? curNicola, KanaLayoutDef? curKana, bool us)
    {
        if (curNicola == null)
        {
            var (k, r) = ImportKanaText(text, curKana ?? new KanaLayoutDef(), us);
            return new LayoutTextResult(null, k, r, false);
        }
        var settings = new DvjSettings();
        settings.Sections["key"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["is_US_keyboard"] = us ? "1" : "0",
            ["Is_kana_typing_mode"] = curNicola.Output == "jis-kana" ? "1" : "0",
        };
        var src = new DvjSources
        {
            Label = "nicola",
            Settings = settings,
            Ctx = new DvjOutputContext { Us = us, KanaTyping = curNicola.Output == "jis-kana" },
            Japanese = DvorakJParser.Parse("nicola.txt", text),
        };
        var report = new DvorakJConverter(src, new DvorakJImportOptions { JapaneseLayer = Math.Max(1, curNicola.Layer), ImeLink = false, NoImeLink = true }).Convert();
        var kb = report.File.Keyboards.FirstOrDefault();
        if (kb?.Nicola is { } n)
        {
            n.Output = curNicola.Output;
            n.Enabled = curNicola.Enabled;
            n.Layer = curNicola.Layer;
            n.OnEnter = curNicola.OnEnter;
            n.OnExit = curNicola.OnExit;
            n.SimulTermMs = curNicola.SimulTermMs;
            n.OverlapRatio = curNicola.OverlapRatio;
            n.MinOverlapMs = curNicola.MinOverlapMs;
            n.ContinuousShift = curNicola.ContinuousShift;
            var errors = new List<string>();
            if (NicolaService.BuildBlob(n, new List<string>(), errors) == null)
            {
                foreach (var e in errors) report.Lines.Add(new ConvLine(ConvLevel.Error, null, e));
                return new LayoutTextResult(null, null, report, false);
            }
            return new LayoutTextResult(n, null, report, false);
        }
        if (kb?.KanaLayout is { } kana)
        {
            kana.Name = "";
            kana.Output = curNicola.Output;
            kana.Enabled = curNicola.Enabled;
            kana.Layer = curNicola.Layer;
            kana.OnEnter = curNicola.OnEnter;
            kana.OnExit = curNicola.OnExit;
            report.Lines.Add(new ConvLine(ConvLevel.Info, null, Loc.T(
                "NICOLA(親指シフト)の形ではないため、かな配列にしました。NICOLA のままにするには、親指キー 2 つとの同時打鍵だけを書いてください",
                "The text is not in the NICOLA (thumb shift) form, so it became a kana layout. To keep it NICOLA, write only chords with the two thumb keys")));
            var errors = new List<string>();
            if (KanaLayoutService.BuildBlob(kana, new List<string>(), errors) == null)
            {
                foreach (var e in errors) report.Lines.Add(new ConvLine(ConvLevel.Error, null, e));
                return new LayoutTextResult(null, null, report, true);
            }
            return new LayoutTextResult(null, kana, report, true);
        }
        if (!report.HasError) report.Lines.Add(new ConvLine(ConvLevel.Error, null, Loc.T("かな配列にできませんでした", "Could not make a kana layout")));
        return new LayoutTextResult(null, null, report, false);
    }

    /// <summary>ファイルの種類を推定する。</summary>
    public static DvorakJFileKind GuessKind(string path, string text)
    {
        string p = path.Replace('/', '\\');
        if (p.Contains(@"\muhenkan_henkan\", StringComparison.OrdinalIgnoreCase)) return DvorakJFileKind.MuhenkanHenkan;
        if (p.Contains(@"\function_key\", StringComparison.OrdinalIgnoreCase)) return DvorakJFileKind.FunctionKey;
        if (p.Contains(@"\shortcutkey\", StringComparison.OrdinalIgnoreCase)) return DvorakJFileKind.ShortcutKey;
        if (p.Contains(@"\lang\jpn\", StringComparison.OrdinalIgnoreCase)) return DvorakJFileKind.Japanese;
        if (p.Contains(@"\lang\", StringComparison.OrdinalIgnoreCase)) return DvorakJFileKind.English;
        var layout = DvorakJParser.Parse(path, text);
        if (System.Text.RegularExpressions.Regex.IsMatch(layout.FirstLine, "(逐次|順|同時)")) return DvorakJFileKind.Japanese;
        // かなを出すマスがあれば日本語入力用、無ければ直接入力用。
        foreach (var b in layout.Blocks)
            foreach (var row in b.Rows)
                if (row.Text.Any(c => c is >= 'ぁ' and <= 'ヿ')) return DvorakJFileKind.Japanese;
        return DvorakJFileKind.English;
    }

    private static DvjOutputContext LoadContext(string? root, DvjSettings? settings, IDvorakJFiles files, List<ConvLine> lines)
    {
        DvjReplaceTable? Table(string key, string fallback)
        {
            if (root == null) return null;
            string rel = settings?.Get("special_setting", key)?.Trim() is { Length: > 0 } v ? v : fallback;
            string p = Path.IsPathRooted(rel) ? rel : Path.GetFullPath(Path.Combine(root, rel));
            return files.Read(p) is { } b ? DvjReplaceTable.Parse(DvorakJText.Decode(b)) : null;
        }
        const string Base = @".\data\system\pattern_replacement\";
        var ctx = new DvjOutputContext
        {
            Us = settings?.Flag("key", "is_US_keyboard") ?? false,
            KanaTyping = settings?.Flag("key", "Is_kana_typing_mode") ?? false,
            GeneralString = Table("path_general_string_replace", Base + @"general\string_replace.txt"),
            GeneralRegex = Table("path_general_reg_ex_replace", Base + @"general\reg_ex_replace.txt"),
            RomajiString = Table("path_romanization_string_replace", Base + @"romanization\string_replace.txt"),
            RomajiRegex = Table("path_romanization_reg_ex_replace", Base + @"romanization\reg_ex_replace.txt"),
            KanaString = Table("path_kana_string_replace", Base + @"kana\string_replace.txt"),
            KanaRegex = Table("path_kana_reg_ex_replace", Base + @"kana\reg_ex_replace.txt"),
        };
        if (root != null && ctx.GeneralString == null && !ctx.HasRomajiTables)
            lines.Add(new ConvLine(ConvLevel.Info, null, Loc.T("DvorakJ の置換表が見つからないため、kasane が持つ表で、かなをローマ字にします", "DvorakJ's replacement tables were not found, so kasane's own table is used to turn kana into romaji")));
        return ctx;
    }
}

/// <summary><see cref="DvorakJImporter.ImportLayoutText"/> の結果。Nicola と Kana は、どちらか一方だけ（変換できなければ両方 null）。</summary>
public sealed record LayoutTextResult(NicolaDef? Nicola, KanaLayoutDef? Kana, ImportConversion Report, bool KindChanged);
