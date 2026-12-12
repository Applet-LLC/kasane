using Kasane.Keycodes;

namespace Kasane.Export.Nodoka;

/// <summary>
/// のどかの設定に書くキーの名前（スキャンコード → 名前）。109 配列（109.mayu）の呼び方に合わせる。
/// 書き出す設定は、使うキーの def key を自分で持つので、名前はここで決めたものが、そのままファイルに入る。
/// 表に無いキーは、kasane のキーコード名（KC_MUTE など）か SC_XXXX を、そのまま名前にする。
/// </summary>
internal static class NodokaKeyNames
{
    /// <summary>先頭が正式な名前。2つ目以降は別名（同じ def key に並べる）。</summary>
    private static readonly Dictionary<ushort, string[]> Table = Build();

    public static string[] NamesOf(ushort sc) =>
        Table.TryGetValue(sc, out var names) ? names : new[] { KeycodeTable.KeyToken(sc) };

    public static string NameOf(ushort sc) => NamesOf(sc)[0];

    private static Dictionary<ushort, string[]> Build()
    {
        var d = new Dictionary<ushort, string[]>();
        void K(ushort sc, params string[] names) => d[sc] = names;

        K(0x01, "Esc");
        ushort[] digits = { 0x0B, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A };
        for (int i = 0; i <= 9; i++) K(digits[i], $"_{i}");
        K(0x0C, "Minus"); K(0x0D, "Circumflex"); K(0x0E, "BackSpace"); K(0x0F, "Tab");
        const string qwerty = "QWERTYUIOP";
        for (int i = 0; i < qwerty.Length; i++) K((ushort)(0x10 + i), qwerty[i].ToString());
        K(0x1A, "At"); K(0x1B, "OpenBracket"); K(0x1C, "Enter");
        K(0x1D, "LeftControl", "LControl", "LCtrl");
        const string asdf = "ASDFGHJKL";
        for (int i = 0; i < asdf.Length; i++) K((ushort)(0x1E + i), asdf[i].ToString());
        K(0x27, "Semicolon"); K(0x28, "Colon"); K(0x29, "HankakuZenkaku");
        K(0x2A, "LeftShift", "LShift"); K(0x2B, "CloseBracket");
        const string zxcv = "ZXCVBNM";
        for (int i = 0; i < zxcv.Length; i++) K((ushort)(0x2C + i), zxcv[i].ToString());
        K(0x33, "Comma"); K(0x34, "Period"); K(0x35, "Slash");
        K(0x36, "RightShift", "RShift"); K(0x37, "NumMultiply");
        K(0x38, "LeftAlt", "LAlt"); K(0x39, "Space"); K(0x3A, "CapsLock");
        for (int i = 1; i <= 10; i++) K((ushort)(0x3A + i), $"F{i}");
        K(0x45, "NumLock"); K(0x46, "ScrollLock");
        K(0x47, "Num7"); K(0x48, "Num8"); K(0x49, "Num9"); K(0x4A, "NumMinus");
        K(0x4B, "Num4"); K(0x4C, "Num5"); K(0x4D, "Num6"); K(0x4E, "NumPlus");
        K(0x4F, "Num1"); K(0x50, "Num2"); K(0x51, "Num3"); K(0x52, "Num0"); K(0x53, "NumPeriod");
        K(0x57, "F11"); K(0x58, "F12");
        for (int i = 13; i <= 23; i++) K((ushort)(0x64 + i - 13), $"F{i}");
        K(0x76, "F24");
        K(0x70, "Hiragana"); K(0x73, "Ro"); K(0x79, "Henkan"); K(0x7B, "Muhenkan"); K(0x7D, "Yen");

        K(0xE01C, "NumEnter"); K(0xE01D, "RightControl", "RControl", "RCtrl");
        K(0xE035, "NumDivide"); K(0xE037, "PrintScreen"); K(0xE038, "RightAlt", "RAlt");
        K(0xE047, "Home"); K(0xE048, "Up"); K(0xE049, "PageUp"); K(0xE04B, "Left"); K(0xE04D, "Right");
        K(0xE04F, "End"); K(0xE050, "Down"); K(0xE051, "PageDown"); K(0xE052, "Insert"); K(0xE053, "Delete");
        K(0xE05B, "LeftWindows", "LWin"); K(0xE05C, "RightWindows", "RWin"); K(0xE05D, "Apps");
        return d;
    }
}
