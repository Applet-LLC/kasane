using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using Kasane.Model.Portable;

namespace Kasane.Model;

/// <summary>
/// ドライバがレジストリに保存したキーボードごとの設定（Services\kbdlayer\Parameters の LayerMaps と DeviceBinding）を直接消す。
/// ドライバの IOCTL は接続中のキーボードしか指定できないので、接続していないキーボードの設定を消すにはこれを使う（管理者権限が要る）。
/// ライセンス、緊急解除、i8042prt、優先キーボードの値には触らない。
/// </summary>
public static class DriverSettingsRegistry
{
    public const string ParametersPath = @"SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters";
    private const string LayerMaps = "LayerMaps";
    private const string DeviceBinding = "DeviceBinding";

    /// <summary>消す値の名前（ドライバの LayerEngine.c の値名と同じ）。"Migrated" は残す（消すと、旧形式の設定がコピーし直される）。</summary>
    public static List<string> ValueNames(ClearOptions o)
    {
        var n = new List<string>();
        if (o.Layers) n.AddRange(new[] { "LayerMap", "Enabled" });
        if (o.Macros) n.Add("Macros");
        if (o.Combos) n.Add("Combos");
        if (o.TapDances) n.Add("TapDances");
        if (o.KeyOverrides) n.AddRange(new[] { "KeyOverrides", "KeyOverrideLayers" });
        if (o.Debounces) n.Add("Debounce");
        if (o.Timing) n.AddRange(new[] { "TapTermMs", "ComboTermMs", "TapDanceTermMs", "TapHoldMode", "QuickTapTermMs", "TappingToggle", "RepressDelayMs", "MacroIntervalMs" });
        if (o.Features) n.AddRange(new[] { "EnabledFeatures", "EnabledFeaturesEx" });
        if (o.Nicola) n.AddRange(new[] { "KanaLayout", "Nicola" });
        return n;
    }

    /// <summary>
    /// 消す前に、LayerMaps と DeviceBinding を .reg ファイルに書き出す。サブキーが無ければ何もしない。書けなければ例外。
    /// </summary>
    public static void Backup(RegistryKey parameters, string directory, PortableReport report)
    {
        Directory.CreateDirectory(directory);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        foreach (string name in new[] { LayerMaps, DeviceBinding })
        {
            using var key = parameters.OpenSubKey(name);
            if (key == null) continue;
            string path = Path.Combine(directory, $"before-clear-{stamp}-{name}.reg");
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (string a in new[] { "export", key.Name, path, "/y" }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new IOException("reg.exe");
            if (!p.WaitForExit(30_000) || p.ExitCode != 0 || !File.Exists(path)) throw new IOException($"reg export {name}");
            report.Info(Loc.T($"ドライバの保存内容をバックアップしました: {path}", $"Backed up the driver's saved settings: {path}"));
        }
    }

    /// <summary>
    /// 保存されているすべての設定から、選んだ項目を消す。<paramref name="everything"/> のときは、設定のキーと共有範囲も消す。
    /// 消した設定のキーの数を返す。
    /// </summary>
    public static int Clear(RegistryKey parameters, ClearOptions o, bool everything)
    {
        int count = 0;
        using (var maps = parameters.OpenSubKey(LayerMaps, writable: true))
        {
            if (maps != null)
            {
                var values = ValueNames(o);
                foreach (string sub in maps.GetSubKeyNames())
                {
                    if (everything) { maps.DeleteSubKeyTree(sub, throwOnMissingSubKey: false); count++; continue; }
                    using var key = maps.OpenSubKey(sub, writable: true);
                    if (key == null) continue;
                    foreach (string v in values) key.DeleteValue(v, throwOnMissingValue: false);
                    count++;
                }
            }
        }
        if (everything)
        {
            using var binding = parameters.OpenSubKey(DeviceBinding, writable: true);
            if (binding != null)
                foreach (string v in binding.GetValueNames()) binding.DeleteValue(v, throwOnMissingValue: false);
        }
        return count;
    }
}
