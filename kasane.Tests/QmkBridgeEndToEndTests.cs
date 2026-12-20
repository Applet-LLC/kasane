using Kasane.Import.Qmk;
using Kasane.Interop;

namespace Kasane.Tests;

/// <summary>
/// kasane の QmkBridgeClient から、実際にビルドしたブリッジの exe（別フォルダ kasane-qmk-bridge。GPL の別プロジェクト）を起動して、プロトコルが合うことを確かめる。
/// ブリッジのフォルダは kasane の外にあるので、環境変数 KASANE_QMK_BRIDGE_DIR（そのフォルダ。build.ps1 が dist\ に作った win-x64 の zip から exe を取り出して使う）を設定したときだけ動く。
/// 本物の QMK ではなく、ブリッジの tests\fake_qmk.py（偽の qmk）と手で作ったフォルダを使うので、QMK との動作の確認にはならない。
/// </summary>
public class QmkBridgeEndToEndTests : IDisposable
{
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), "kasane-e2e-" + Guid.NewGuid().ToString("N"));
    private readonly string? _bridgeDir = Environment.GetEnvironmentVariable("KASANE_QMK_BRIDGE_DIR");
    private readonly Dictionary<string, string?> _savedEnv = new();

    public void Dispose()
    {
        foreach (var (k, v) in _savedEnv) Environment.SetEnvironmentVariable(k, v);
        try { Directory.Delete(_tmp, true); } catch (IOException) { }
    }

    private bool TryPrepare(out string exe, out string home)
    {
        exe = home = "";
        if (string.IsNullOrEmpty(_bridgeDir)) return false;
        // 配布するものと同じ zip（dist\kasane-qmk-bridge-<版>-win-x64.zip のうち、更新日時が最も新しいもの）から exe を取り出して使う。
        // build\ の下のばらの exe は、ウイルス対策ソフトに消されることがあり、配布物の確認にもならない。
        // 環境変数を設定したのに見つからないときは、黙って通さず、失敗にする。
        string distDir = Path.Combine(_bridgeDir, "dist");
        string? zip = Directory.Exists(distDir)
            ? Directory.GetFiles(distDir, "kasane-qmk-bridge-*-win-x64.zip").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            : null;
        Assert.True(zip != null, $"ブリッジの zip が見つかりません（先に build.ps1 を実行してください）: {distDir}");
        string extracted = Path.Combine(_tmp, "bridge");
        System.IO.Compression.ZipFile.ExtractToDirectory(zip!, extracted);
        exe = Path.Combine(extracted, "kasane-qmk-bridge.exe");
        string fake = Path.Combine(_bridgeDir, "tests", "fake_qmk.py");
        Assert.True(File.Exists(exe), $"zip に kasane-qmk-bridge.exe がありません: {zip}");
        Assert.True(File.Exists(fake), $"fake_qmk.py が見つかりません: {fake}");

        home = Path.Combine(_tmp, "qmk_firmware");
        string keymaps = Path.Combine(home, "keyboards", "kasane_test", "keymaps", "default");
        Directory.CreateDirectory(keymaps);
        Directory.CreateDirectory(Path.Combine(home, "keyboards", "kasane_test", "mini"));
        File.WriteAllText(Path.Combine(keymaps, "keymap.json"),
            """{ "keyboard": "kasane_test/mini", "keymap": "default", "layout": "LAYOUT_mini", "layers": [ ["KC_A","KC_B","MO(1)"], ["KC_TRNS","KC_1","KC_TRNS"] ] }""");
        // 偽の qmk（.cmd 経由。凍結した exe の中では、sys.executable が exe 自身になるため、.py を直接は渡せない）
        string cmd = Path.Combine(_tmp, "qmk.cmd");
        File.WriteAllText(cmd, $"@echo off\r\npython \"{fake}\" %*\r\n");
        foreach (var k in new[] { "KASANE_QMK_BRIDGE_QMK", "QMK_HOME" })
        {
            _savedEnv[k] = Environment.GetEnvironmentVariable(k);
        }
        Environment.SetEnvironmentVariable("KASANE_QMK_BRIDGE_QMK", cmd);
        Environment.SetEnvironmentVariable("QMK_HOME", null);
        return true;
    }

    [Fact]
    public void RealBridgeExe_Describe_ThroughTheClient_GivesABoardMap()
    {
        if (!TryPrepare(out string exe, out string home)) return; // 環境変数が無ければ、何もしない

        var client = new QmkBridgeClient(exe, home);
        Assert.True(client.Version().Ok);
        var d = client.Describe("kasane_test/mini");

        Assert.Equal("LAYOUT_mini", d.Layout);
        Assert.Equal(3, d.KeyCount);
        var map = QmkBridgeClient.ToBoardMap(d)!;
        Assert.Equal(3, map.Count);
        Assert.Equal(2, map.Identity.Count(i => i != null));
        Assert.Equal(new[] { "kasane_test/mini", "kasane_test/other", "planck/rev6" }, client.ListKeyboards());
    }

    [Fact]
    public void RealBridgeExe_Errors_AreReportedAsExceptions_AndDangerousNamesNeverReachIt()
    {
        if (!TryPrepare(out string exe, out string home)) return;
        var client = new QmkBridgeClient(exe, home);
        var ex = Assert.Throws<QmkBridgeException>(() => client.Describe("no/such"));
        Assert.Contains("keyboard-not-found", ex.Message);
        Assert.Throws<QmkBridgeException>(() => client.Describe("kb; calc")); // クライアントの側で断る
        Assert.Throws<QmkBridgeException>(() => client.Normalize(new[] { "JP_YEN" })); // 未実装（not-implemented）も、例外として届く
    }
}
