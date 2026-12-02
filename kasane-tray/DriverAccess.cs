using Kasane.Interop;

namespace Kasane.Tray;

/// <summary>
/// 実際のドライバ（\\.\KbdLayerControl）を操作する。ハンドルは操作のたびに開いて閉じる（常駐中に開きっぱなしにして、
/// ドライバの更新・アンインストールを妨げないため）。昇格していないと読み取り専用で開くが、一覧とON/OFF
/// （SET_LAYERMAP_ENABLED）は読み取り側のIOCTLなので、そのまま使える。
/// </summary>
public sealed class KbdLayerDriverAccess : IDriverAccess
{
    private static KbdLayerClient Open() =>
        KbdLayerClient.TryOpen(out var error) ?? throw new InvalidOperationException(error ?? Kasane.Model.Loc.T("ドライバに接続できません", "Can't connect to the driver"));

    public List<DeviceInfo> ListDevices()
    {
        using var client = Open();
        return client.ListDevices();
    }

    public void SetEnabled(uint uniqId, bool enabled)
    {
        using var client = Open();
        client.SetEnabled(uniqId, enabled);
        if (!enabled) KeepSharedStoreEnabled(client, uniqId);
    }

    /// <summary>
    /// ドライバは、ON/OFF も設定の保存先ごとに 1 つだけ保存する（共有の設定では、同じ保存先のキーボードが 1 つの値を共有する）。
    /// 1 台を OFF にすると保存先が OFF になり、そのあとに接続し直したキーボードは、OFF で始まってしまう（トレイが戻すのは、自分が OFF にした
    /// キーボードだけなので、戻らない。2026-12-03）。そこで、同じ保存先で今 ON のキーボードがあれば、それに ON をもう一度送り、
    /// 保存先の値だけを ON に戻す（そのキーボードは ON のままで、OFF にした本人は OFF のまま）。ON のキーボードが残っていなければ何もしない
    /// （全台を止めるとき、最後の 1 台で OFF が保存される。トレイが動いていない間の設計は変わらない）。
    /// </summary>
    private static void KeepSharedStoreEnabled(KbdLayerClient client, uint uniqId)
    {
        try
        {
            string? key = Kasane.Model.SharedStore.KeyFor(client.GetDeviceScope(uniqId));
            if (key == null) return;
            foreach (var d in client.ListDevices())
            {
                if (d.UniqId == uniqId || !d.Enabled || !d.HasLayerMap) continue;
                if (Kasane.Model.SharedStore.KeyFor(client.GetDeviceScope(d.UniqId)) != key) continue;
                client.SetEnabled(d.UniqId, true);
                return;
            }
        }
        catch (KbdLayerException) { /* 保存先の値を戻せなくても、OFF にすること自体は済んでいる */ }
    }
}
