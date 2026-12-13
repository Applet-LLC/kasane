namespace Kasane.Model;

/// <summary>かな配列が使う物理キー 1 つ分。</summary>
public sealed class KanaKeyDef
{
    /// <summary>物理キー（KC_*。物理キーの既定のキーコード名）。</summary>
    public string Key { get; set; } = "";
    /// <summary>押下式の親指キー: "left" か "right"。空なら親指キーではない。</summary>
    public string Thumb { get; set; } = "";
    /// <summary>押下式の親指キーを単独で打ったときに送るキー（KC_*。空 = 何も送らない）。</summary>
    public string Tap { get; set; } = "";
    /// <summary>離鍵式: 離したときに同時かどうかを決めるキー（DvorakJ の +）。押したままなら連続シフトになる。</summary>
    public bool Release { get; set; }
}

/// <summary>「状態 × キーの組」→ 出力と次の状態。</summary>
public sealed class KanaEntryDef
{
    /// <summary>この項目が働く状態（0 = 前置キーの途中でない）。</summary>
    public int State { get; set; }
    /// <summary>同時に打つキーの組（KC_*、1〜3 個。<see cref="KanaLayoutDef.Keys"/> にあるキー）。</summary>
    public List<string> Keys { get; set; } = new();
    /// <summary>出す文字列（かな・英数字・記号）。空なら何も出さない。</summary>
    public string Output { get; set; } = "";
    /// <summary>引いた後の状態（0 = 前置キーの途中でなくなる）。</summary>
    public int NextState { get; set; }
}

/// <summary>
/// かな配列（ドライバのかな配列エンジンの表の元）。NICOLA も、押下式のかな配列の 1 つとして
/// これに変えてから表にする（<see cref="NicolaService.ToKanaLayout"/>）。表の形式と判定の手順は docs/KANA-ENGINE.md。
/// </summary>
public sealed class KanaLayoutDef
{
    public const string ModePress = "press";
    public const string ModeRelease = "release";

    /// <summary>配列の名前（画面の表示だけに使う。ドライバには送らない）。</summary>
    public string Name { get; set; } = "";
    /// <summary>"romaji"（ローマ字入力の IME 向け）か "jis-kana"（JIS かな入力の IME 向け）。</summary>
    public string Output { get; set; } = "romaji";
    /// <summary>false: 設定はドライバに置いたまま判定しない。</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>このレイヤーがアクティブな間だけ判定する。</summary>
    public int Layer { get; set; } = 1;
    /// <summary>"press"（押下式。NICOLA と同じ判定）か "release"（離鍵式。DvorakJ と同じ判定）。</summary>
    public string Mode { get; set; } = ModePress;
    /// <summary>判定が有効・無効になったときに 1 回タップするキー（KC_*。空 = なし）。</summary>
    public string OnEnter { get; set; } = "";
    public string OnExit { get; set; } = "";
    /// <summary>押下式: 同時打鍵の判定時間 / 離鍵式: 時間の窓（ms）。0 = 既定値（押下式 100、離鍵式 40）。</summary>
    public uint TermMs { get; set; }
    /// <summary>押下式: 重なりの比率 / 離鍵式: 割合（百分率）。0 = 既定値（100）。</summary>
    public uint RatioPercent { get; set; }
    /// <summary>押下式: 最小の重なり（ms。0 = 使わない）。</summary>
    public uint MinOverlapMs { get; set; }
    /// <summary>離鍵式: キーリピートまでの時間（ms）。0 = 既定値（1000）。</summary>
    public uint RepeatDelayMs { get; set; }
    /// <summary>押下式: 親指キーを押している間、続けて打つ文字キーにも同時打鍵を当て続ける（NICOLA の規格 6.1）。</summary>
    public bool ContinuousShift { get; set; }
    /// <summary>離鍵式: すべてのキーを離鍵キーにする（DvorakJ の proportion_mode）。</summary>
    public bool AllReleaseKeys { get; set; }

    public List<KanaKeyDef> Keys { get; set; } = new();
    public List<KanaEntryDef> Entries { get; set; } = new();

    public bool IsRelease => Mode == ModeRelease;

    public KanaLayoutDef Clone()
    {
        var c = (KanaLayoutDef)MemberwiseClone();
        c.Keys = Keys.Select(k => new KanaKeyDef { Key = k.Key, Thumb = k.Thumb, Tap = k.Tap, Release = k.Release }).ToList();
        c.Entries = Entries.Select(e => new KanaEntryDef { State = e.State, Keys = e.Keys.ToList(), Output = e.Output, NextState = e.NextState }).ToList();
        return c;
    }
}
