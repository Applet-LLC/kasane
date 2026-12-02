using System.Globalization;
using Kasane.Interop;

namespace Kasane.Model;

/// <summary>
/// ドライバの保存先（kbdlayer の BuildLayerMapsSubKeyPath と同じ規則）。同じ保存先のキーボードは、ドライバに 1 つの設定を共有する。
/// </summary>
public static class SharedStore
{
    public const string GlobalKey = "G_All";

    /// <summary>
    /// 共有範囲から、保存先の名前を返す。共有しない（この 1 台だけ、または型番が取れないキーボード）なら null。
    /// ドライバは、型番（ModelKey）が 0 のキーボードの「同じ型番で共有」を、この 1 台だけの保存先に置き換える。
    /// </summary>
    public static string? KeyFor(DeviceScope scope) => scope.Binding switch
    {
        KbdLayerClient.BindingGlobal => GlobalKey,
        KbdLayerClient.BindingInstance => null,
        _ => scope.ModelKey != 0 ? "M_" + scope.ModelKey.ToString("X8", CultureInfo.InvariantCulture) : null,
    };
}
