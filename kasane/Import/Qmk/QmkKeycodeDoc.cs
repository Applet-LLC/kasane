using System.Text;
using Kasane.Keycodes;

namespace Kasane.Import.Qmk;

/// <summary>
/// docs/QMK-KEYCODES.md の、表の部分（<c>&lt;!-- BEGIN GENERATED: 名前 --&gt;</c> と <c>&lt;!-- END GENERATED: 名前 --&gt;</c> の間）を、
/// <see cref="QmkKeycodes"/> の表から作る。人が書く説明の部分には触れない。試験（QmkKeycodeDocTests）が、文書とコードが一致していることを確かめ、
/// 環境変数 KASANE_UPDATE_DOCS=1 を付けて試験を実行すると、印の間を書き直す（tools/Update-QmkKeycodeDoc.ps1）。
/// </summary>
public static class QmkKeycodeDoc
{
    public static readonly string[] Sections = { "rows", "kasane-to-qmk", "functions", "unsupported" };

    public static string Generate(string section) => section switch
    {
        "rows" => Rows(),
        "kasane-to-qmk" => KasaneToQmk(),
        "functions" => FunctionTable(),
        "unsupported" => Unsupported(),
        _ => throw new ArgumentException(section),
    };

    private static string Cell(string? s) => string.IsNullOrEmpty(s) ? "—" : s.Replace("|", "\\|").Replace("\n", " ");

    private static string StateName(QmkState s) => s switch
    {
        QmkState.Current => "Current", QmkState.Alias => "Alias", QmkState.Legacy => "Legacy", QmkState.Approx => "Approx", _ => "Unsupported",
    };

    private static string ScanText(string? kasane)
    {
        if (kasane == null || !KeycodeTable.TryResolve(kasane, out var a, out _)) return "—";
        return a.Type switch
        {
            ActionType.Key => $"SC_{a.Param2:X4}",
            ActionType.ModdedKey => $"SC_{a.Param2:X4} + {KeycodeTable.ModMaskToNames(a.Param1).Replace("MOD_", "")}",
            _ => "—",
        };
    }

    private static string Rows()
    {
        var sb = new StringBuilder();
        foreach (var group in QmkKeycodes.Rows.GroupBy(r => r.Category))
        {
            sb.Append("#### ").Append(group.Key).Append("\n\n");
            sb.Append("| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |\n");
            sb.Append("|---|---|---|---|---|---|---|---|---|\n");
            foreach (var r in group)
            {
                string kasane = r.Kasane == null ? "—" : KeycodeTable.TryResolve(r.Kasane, out var a, out _) ? KeycodeTable.ToToken(a) : r.Kasane;
                sb.Append("| `").Append(r.Qmk).Append("` | ").Append(StateName(r.State))
                  .Append(" | ").Append(r.Now == null ? "—" : "`" + r.Now + "`")
                  .Append(" | ").Append(kasane == "—" ? "—" : "`" + kasane + "`")
                  .Append(" | ").Append(ScanText(r.Kasane))
                  .Append(" | ").Append(Cell(r.Since)).Append(" / ").Append(Cell(r.Removed))
                  .Append(" | ").Append(Cell(r.Reason))
                  .Append(" | ").Append(Cell(r.Idea))
                  .Append(" | ").Append(Cell(r.Verified)).Append(" |\n");
            }
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd('\n') + "\n";
    }

    private static string KasaneToQmk()
    {
        var sb = new StringBuilder();
        sb.Append("| kasane のトークン | スキャンコード | 書き出す QMK の名前 | 備考 |\n|---|---|---|---|\n");
        var seen = new HashSet<ushort>();
        foreach (string name in KeycodeTable.AllBaseKeyNames)
        {
            if (!KeycodeTable.TryResolve(name, out var a, out _) || a.Type != ActionType.Key || a.Param2 == 0) continue;
            if (!seen.Add(a.Param2)) continue; // 同じキーの別名は、正式名の行にまとめる
            string token = KeycodeTable.ToToken(a);
            var q = QmkKeycodes.ToQmk(token, forJson: true);
            var aliases = KeycodeTable.AllBaseKeyNames.Where(n => n != token && KeycodeTable.TryResolve(n, out var b, out _) && b.Type == ActionType.Key && b.Param2 == a.Param2).ToList();
            sb.Append("| `").Append(token).Append("` | SC_").Append(a.Param2.ToString("X4")).Append(" | ")
              .Append(q.Ok ? "`" + q.Text + "`" : "—").Append(" | ")
              .Append(q.Ok ? (aliases.Count > 0 ? "kasane の別名: " + string.Join(" ", aliases.Select(x => "`" + x + "`")) : "") : Cell(q.Message)).Append(" |\n");
        }
        sb.Append("\n`SC_XXXX`（表に名前の無いキー）は、QMK に名前があれば上の表のものになり、無ければ「QMK に、このキーの名前がありません」と報告して書き出さない。\n");
        return sb.ToString();
    }

    private static string FunctionTable()
    {
        var sb = new StringBuilder("| QMK の形 | kasane | 備考 | 確認元 |\n|---|---|---|---|\n");
        foreach (var (qmk, kasane, note, verified) in QmkKeycodes.Functions)
            sb.Append("| `").Append(qmk).Append("` | `").Append(kasane).Append("` | ").Append(Cell(note)).Append(" | ").Append(Cell(verified)).Append(" |\n");
        return sb.ToString();
    }

    private static string Unsupported()
    {
        var sb = new StringBuilder();
        foreach (var group in QmkKeycodes.Rows.Where(r => r.State is QmkState.Unsupported or QmkState.Approx).GroupBy(r => r.State == QmkState.Approx ? "近似になるもの(Approx)" : "変換できないもの(Unsupported): " + r.Category))
        {
            sb.Append("**").Append(group.Key).Append("**\n\n");
            foreach (var r in group)
                sb.Append("- `").Append(r.Qmk).Append("` — ").Append(Cell(r.Reason)).Append(r.Idea != null ? "  \n  対応案: " + Cell(r.Idea) : "").Append('\n');
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd('\n') + "\n";
    }
}
