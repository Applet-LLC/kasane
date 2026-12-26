namespace Kasane.Model;

public sealed class MacroDef
{
    public int Id { get; set; }
    /// <summary>順にタップ（押下+解放）するキーコード（KC_*のみ）。</summary>
    public List<string> Keys { get; set; } = new();
    /// <summary>
    /// 平文のテキスト（「user@example.com{KC_ENTER}」のように、文字に {KC_…} のキーを混ぜられる）。null でなければテキストマクロで、
    /// <see cref="Keys"/> は使わない（空のまま）。適用のたびに、キーボードの出力配列（<see cref="KeymapProject.TextLayout"/>）で
    /// キーに翻訳する。翻訳した結果は保存しない。null ならキー列マクロ。
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; set; }
    /// <summary>無効にする（定義は残すが、キーボードへ適用しない）。false のときはファイルに書かない。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Disabled { get; set; }

    /// <summary>中身がある（テキストマクロなら文字がある、キー列マクロならキーがある）。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasContent => Text != null ? Text.Length > 0 : Keys.Count > 0;
}

public sealed class ComboDef
{
    public int Id { get; set; }
    /// <summary>メンバー2キー（レイアウトのスロット番号。スキャンコードは適用時に解決する）。</summary>
    public int Slot1 { get; set; }
    public int Slot2 { get; set; }
    /// <summary>同時押しで送るキー（KC_*のみ）。</summary>
    public string Output { get; set; } = "";
    /// <summary>無効にする（定義は残すが、キーボードへ適用しない）。false のときはファイルに書かない。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Disabled { get; set; }
}

public sealed class TapDanceDef
{
    public int Id { get; set; }
    public string SingleTap { get; set; } = "";
    public string SingleHold { get; set; } = "";
    public string DoubleTap { get; set; } = "";
    public string TripleTap { get; set; } = "";
    /// <summary>無効にする（定義は残すが、キーボードへ適用しない）。false のときはファイルに書かない。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Disabled { get; set; }
}

/// <summary>チャタリング防止（2026-12-23）: 物理キーを離してから <see cref="TimeMs"/> 未満で来た押下を、ドライバが捨てる。</summary>
public sealed class DebounceDef
{
    public int Id { get; set; }
    /// <summary>対象のキー（レイアウトのスロット番号。スキャンコードは適用時に解決する）。</summary>
    public int Slot { get; set; }
    /// <summary>時間（ミリ秒。5〜200）。</summary>
    public int TimeMs { get; set; } = Interop.KbdLayerClient.DefaultDebounceMs;
    /// <summary>無効にする（定義は残すが、キーボードへ適用しない）。false のときはファイルに書かない。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Disabled { get; set; }
}

/// <summary>Key Override（キー置換）: Mods を押しながら Key を押すと Replacement を送る。</summary>
public sealed class KeyOverrideDef
{
    public int Id { get; set; }
    /// <summary>条件の修飾キー（MOD_LSFT、MOD_LCTL|MOD_LSFT など。左右は区別しない）。</summary>
    public string Mods { get; set; } = "";
    /// <summary>条件のキー（KC_*）。レイヤーで解決した後の出力キー。<see cref="Physical"/> が true なら、押したキー自身。</summary>
    public string Key { get; set; } = "";
    /// <summary>
    /// <see cref="Key"/> を、出力キーではなく、押したキー自身（物理キー）と比べる（2026-12-23。既定は false）。
    /// 出力キーで比べるキー置換より優先される。false のときはファイルに書かない。
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Physical { get; set; }
    /// <summary>置き換え先（KC_*、LCTL(KC_Z) のような修飾付きキー、または MACRO(n)）。</summary>
    public string Replacement { get; set; } = "";
    /// <summary>置き換え先が MACRO(n) のとき、キーを押し続けたときのオートリピートでマクロを繰り返す（既定はオフ）。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RepeatMacro { get; set; }
    /// <summary>
    /// 効くレイヤー（0〜15）。null または空なら、全レイヤーで効く。ここに挙げたレイヤーのどれかが立っている間だけ効く。
    /// 同じキーと修飾キーに、条件つきと条件なしの置き換えが当たるときは、条件つきが優先され、条件つき同士は上のレイヤーが勝つ。
    /// 空のときはファイルに書かない。
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? Layers { get; set; }
    /// <summary>無効にする（定義は残すが、キーボードへ適用しない）。false のときはファイルに書かない。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Disabled { get; set; }
}

/// <summary>
/// 1台のキーボード分の設定一式（%LOCALAPPDATA%\applet\kasane\_keyboards\&lt;UniqId&gt;\project.json）。
/// </summary>
public sealed class KeymapProject
{
    public int Version { get; set; } = 1;
    public uint UniqId { get; set; }
    public string? HardwareId { get; set; }

    /// <summary>利用者がつけた、このキーボードの名前（任意。画面の表示だけに使う）。無ければ null。</summary>
    public string? KeyboardName { get; set; }

    /// <summary>レイアウト名（同梱のLayouts\kle-&lt;名前&gt;.json）。</summary>
    public string LayoutName { get; set; } = "";
    /// <summary>同梱以外のKLEファイルを使う場合のフルパス（同梱なら null）。</summary>
    public string? LayoutPath { get; set; }

    /// <summary>実測したスキャンコード（スロット番号 → Enc16）。既定値と異なるキーだけを記録する。</summary>
    public Dictionary<int, ushort> MeasuredScanCodes { get; set; } = new();

    /// <summary>レイヤーごとの、スロット順のキーコード文字列。</summary>
    public List<List<string>> Layers { get; set; } = new();

    /// <summary>
    /// レイヤーの名前（レイヤーの番号と同じ並び。任意。画面の表示だけに使う）。null か、<see cref="Layers"/> より短い／長いときは、
    /// <see cref="ProjectService.NormalizeShape"/> が合わせる。名前のないレイヤーは null。
    /// </summary>
    public List<string?>? LayerNames { get; set; }

    /// <summary>
    /// マクロ・コンボ・タップダンス・キー置換の名前（番号 → 名前。任意。画面の表示とファイルだけに使い、ドライバには送らない）。
    /// 定義とは別の表に持つので、中身が空（未使用）の番号にも、名前だけ付けておける。名前が1つも無ければ null。
    /// </summary>
    public Dictionary<int, string>? MacroNames { get; set; }
    public Dictionary<int, string>? ComboNames { get; set; }
    public Dictionary<int, string>? TapDanceNames { get; set; }
    public Dictionary<int, string>? KeyOverrideNames { get; set; }
    /// <summary>チャタリング防止の名前。無ければファイルに書かない。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, string>? DebounceNames { get; set; }

    public List<MacroDef> Macros { get; set; } = new();

    /// <summary>
    /// テキストマクロを翻訳する出力配列（翻訳表の Id。"jis"・"us"・利用者が足した表）。null か "auto" なら、
    /// <see cref="LayoutName"/> から決める（"jp" を含めば jis、それ以外は us）。
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? TextLayout { get; set; }
    public List<ComboDef> Combos { get; set; } = new();
    public List<TapDanceDef> TapDances { get; set; } = new();
    public List<KeyOverrideDef> KeyOverrides { get; set; } = new();
    /// <summary>チャタリング防止（最大 16 件）。</summary>
    public List<DebounceDef> Debounces { get; set; } = new();

    /// <summary>0 = ドライバの既定値（TapTerm 200ms / ComboTerm 50ms / TapDanceTerm 200ms）。</summary>
    public uint TapTermMs { get; set; }
    public uint ComboTermMs { get; set; }
    public uint TapDanceTermMs { get; set; }

    /// <summary>MT/LTの判定方式（Interop.TapHoldModes。0 = 別のキーを押したらすぐホールド）。タップダンスは対象外。</summary>
    public uint TapHoldMode { get; set; }
    /// <summary>Quick Tap の時間。0 = TapTermと同じ、KbdLayerClient.QuickTapTermDisabled = 使わない。</summary>
    public uint QuickTapTermMs { get; set; }
    /// <summary>TT(layer)の固定に必要なタップ回数。0 = 既定(5)。</summary>
    public uint TappingToggle { get; set; }
    /// <summary>
    /// 離した修飾キーを押し直すまでの待ち（ms）。null = 既定（600）、0 = 待たない、1〜2000 = その値。
    /// 他のタイミングの「0 = 既定」とは違い、0 が「待たない」。ファイルに無ければ null（既定）。
    /// </summary>
    public uint? RepressDelayMs { get; set; }
    /// <summary>
    /// マクロがキーの押下・解放を1つ送るごとに空ける間隔（ms）。null = 既定（15）、0 = 空けない、1〜50 = その値。
    /// ファイルに無ければ null（既定）。
    /// </summary>
    public uint? MacroIntervalMs { get; set; }

    /// <summary>
    /// 機能別ON/OFF（KbdLayerClient.Feature* のOR）。null = GUIでは管理しない（適用してもドライバの
    /// 設定を変えない。設定ダイアログを開いた時点でドライバの値（オフラインなら全機能有効）が入る）。
    /// </summary>
    public uint? EnabledFeatures { get; set; }

    /// <summary>
    /// NICOLA（親指シフト）。null = GUIでは管理しない（適用してもドライバの設定を変えない。CLIの
    /// --set-nicola で入れた設定を消さないため）。ClearNicola = true なら、適用時にドライバのかな配列（NICOLA を含む）を消す。
    /// ドライバには、押下式のかな配列に変えて送る。
    /// </summary>
    public NicolaDef? Nicola { get; set; }
    public bool ClearNicola { get; set; }

    /// <summary>
    /// NICOLA 以外のかな配列（DvorakJ から取り込んだ配列など）。ドライバに置けるかな配列は 1 台に 1 つなので、
    /// <see cref="Nicola"/> と両方あるときは、適用でエラーにする。null = 持たない。
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public KanaLayoutDef? KanaLayout { get; set; }
}
