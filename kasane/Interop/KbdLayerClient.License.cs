using Loc = Kasane.Model.Loc;

namespace Kasane.Interop;

public sealed partial class KbdLayerClient
{
    // 2026-11-30。ライセンスの状態（再検証はしない）。エディタが、フリー版（キーボードを区別しないモード）かを
    // 知るために使う。読み出しのみ（FILE_READ_ACCESS）。この IOCTL が入る前のドライバは ErrorInvalidFunction を返す。
    private static readonly uint IOCTL_GET_LICENSE_STATE = CtlCode(0x827, FILE_READ_ACCESS);

    public const uint LicenseStateInvalid = 0;      // KBDLAYER_LICENSE_STATE_INVALID
    public const uint LicenseStateProvisional = 1;  // KBDLAYER_LICENSE_STATE_PROVISIONAL
    public const uint LicenseStateValid = 2;        // KBDLAYER_LICENSE_STATE_VALID
    public const uint LicenseFlagGlobalOnly = 0x1;  // KBDLAYER_LICENSE_FLAG_GLOBAL_ONLY

    /// <summary>ライセンスの状態（LicenseState*）と制限（LicenseFlag*）。</summary>
    public (uint State, uint Flags) GetLicenseState()
    {
        var data = Ioctl(Loc.T("ライセンスの状態の取得", "Getting the license state"), IOCTL_GET_LICENSE_STATE, null, 8);
        return (BitConverter.ToUInt32(data, 0), BitConverter.ToUInt32(data, 4));
    }

    /// <summary>
    /// フリー版（すべてのキーボードで共有する設定だけで動く）かどうか。ドライバが古い・開けないなど、
    /// 分からないときは false（制限を前提にした表示にしない）。
    /// </summary>
    public bool IsGlobalOnlyLicense()
    {
        try
        {
            var (state, flags) = GetLicenseState();
            return state != LicenseStateInvalid && (flags & LicenseFlagGlobalOnly) != 0;
        }
        catch (KbdLayerException)
        {
            return false;
        }
    }
}
