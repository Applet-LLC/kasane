using System.IO;

namespace Kasane.Interop;

/// <summary>
/// ドライバのかな配列の表（KBDLAYER_KANA_HEADER、キーの表、項目の表、出力の手順の表。driver/common/kbdlayer_ioctl.h）の
/// 定数と読み取り。組み立ては Model.KanaLayoutService。トレイも使うので、ほかのファイルに依存しない。
/// </summary>
public static class KanaLayoutBlob
{
    public const int HeaderSize = 56;   // sizeof(KBDLAYER_KANA_HEADER)
    public const int KeySize = 8;       // sizeof(KBDLAYER_KANA_KEY)
    public const int EntrySize = 10;    // sizeof(KBDLAYER_KANA_ENTRY)
    public const int StepSize = 4;      // sizeof(KBDLAYER_MACRO_STEP)
    public const int MaxKeys = 128;     // KBDLAYER_KANA_MAX_KEYS
    public const int MaxStates = 255;   // KBDLAYER_KANA_MAX_STATES（状態は 0〜254）
    public const int MaxEntries = 8192; // KBDLAYER_KANA_MAX_ENTRIES
    public const int MaxSteps = 16384;  // KBDLAYER_KANA_MAX_STEPS（全項目の合計）
    public const int MaxChord = 3;      // KBDLAYER_KANA_MAX_CHORD
    public const int MaxBlobBytes = HeaderSize + MaxKeys * KeySize + MaxEntries * EntrySize + MaxSteps * StepSize;

    public const uint Version = 1;                 // KBDLAYER_KANA_VERSION
    public const uint ModePress = 0;               // KBDLAYER_KANA_MODE_PRESS
    public const uint ModeRelease = 1;             // KBDLAYER_KANA_MODE_RELEASE
    public const uint FlagContinuousShift = 0x1;   // KBDLAYER_KANA_FLAG_CONTINUOUS_SHIFT
    public const uint FlagAllReleaseKeys = 0x2;    // KBDLAYER_KANA_FLAG_ALL_RELEASE_KEYS
    public const byte KeyRelease = 0x01;           // KBDLAYER_KANA_KEY_RELEASE
    public const byte KeyThumbLeft = 0x02;         // KBDLAYER_KANA_KEY_THUMB_LEFT
    public const byte KeyThumbRight = 0x04;        // KBDLAYER_KANA_KEY_THUMB_RIGHT
    public const byte NoKey = 0xFF;                // KBDLAYER_KANA_NO_KEY

    public sealed record Key(ushort ScanCode, byte Flags, byte MaxChord, ushort TapScanCode);
    public sealed record Entry(byte State, byte NextState, ushort[] ScanCodes, List<(ushort ScanCode, bool IsBreak)> Steps);
    public sealed record Info(bool Enabled, int Layer, bool Release, uint Flags, ushort OnEnter, ushort OnExit,
        uint TermMs, uint RatioPercent, uint MinOverlapMs, uint RepeatDelayMs, int StateCount,
        List<Key> Keys, List<Entry> Entries)
    {
        /// <summary>親指キーがあるか（親指キーのある押下式を、画面では NICOLA として扱う）。</summary>
        public bool HasThumbs => Keys.Any(k => (k.Flags & (KeyThumbLeft | KeyThumbRight)) != 0);
    }

    /// <summary>表を読む（ドライバから取得した表の表示・トレイ・テスト用）。形が合わなければ null。</summary>
    public static Info? Parse(byte[] blob)
    {
        if (blob.Length < HeaderSize) return null;
        using var r = new BinaryReader(new MemoryStream(blob));
        uint version = r.ReadUInt32(), enabled = r.ReadUInt32(), layer = r.ReadUInt32(), mode = r.ReadUInt32(), flags = r.ReadUInt32();
        ushort onEnter = r.ReadUInt16(), onExit = r.ReadUInt16();
        uint term = r.ReadUInt32(), ratio = r.ReadUInt32(), minOverlap = r.ReadUInt32(), repeat = r.ReadUInt32();
        uint keyCount = r.ReadUInt32(), stateCount = r.ReadUInt32(), entryCount = r.ReadUInt32(), stepCount = r.ReadUInt32();
        if (version != Version || keyCount > MaxKeys || entryCount > MaxEntries || stepCount > MaxSteps) return null;
        if (blob.Length != HeaderSize + keyCount * KeySize + entryCount * EntrySize + stepCount * StepSize) return null;

        var keys = new List<Key>();
        for (int i = 0; i < keyCount; i++)
        {
            ushort sc = r.ReadUInt16();
            byte f = r.ReadByte(), mc = r.ReadByte();
            ushort tap = r.ReadUInt16();
            r.ReadUInt16();
            keys.Add(new Key(sc, f, mc, tap));
        }
        var raw = new List<(byte State, byte Next, byte[] Keys, ushort Index, ushort Count)>();
        for (int i = 0; i < entryCount; i++)
        {
            byte state = r.ReadByte(), next = r.ReadByte();
            var k3 = r.ReadBytes(MaxChord);
            r.ReadByte();
            raw.Add((state, next, k3, r.ReadUInt16(), r.ReadUInt16()));
        }
        var steps = new List<(ushort, bool)>();
        for (int i = 0; i < stepCount; i++)
        {
            ushort sc = r.ReadUInt16();
            byte isBreak = r.ReadByte();
            r.ReadByte();
            steps.Add((sc, isBreak != 0));
        }
        var entries = new List<Entry>();
        foreach (var (state, next, k3, index, count) in raw)
        {
            if (k3.Any(k => k != NoKey && k >= keys.Count) || index + count > steps.Count) return null;
            entries.Add(new Entry(state, next, k3.Where(k => k != NoKey).Select(k => keys[k].ScanCode).ToArray(), steps.GetRange(index, count)));
        }
        return new Info(enabled != 0, (int)layer, mode == ModeRelease, flags, onEnter, onExit,
            term, ratio, minOverlap, repeat, (int)stateCount, keys, entries);
    }
}
