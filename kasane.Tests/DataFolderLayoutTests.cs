using Kasane.Model;

namespace Kasane.Tests;

/// <summary>設定フォルダの構造（<see cref="DataPaths"/>）と、旧い置き場からの移行（<see cref="DataFolderLayout"/>）。</summary>
public class DataFolderLayoutTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kasane-layout-" + Guid.NewGuid().ToString("N"));

    public DataFolderLayoutTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string P(params string[] parts) => Path.Combine(new[] { _dir }.Concat(parts).ToArray());
    private void Write(string text, params string[] parts)
    {
        string path = P(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    // ------------------------------------------------------------------ 構造

    [Fact]
    public void NewFolders_StartWithUnderscore_ExceptTheExistingOnes()
    {
        foreach (string dir in DataPaths.AllFolders(_dir))
        {
            string top = Path.GetRelativePath(_dir, dir).Split(Path.DirectorySeparatorChar)[0];
            Assert.True(top.StartsWith('_') || top is "Layouts" or "backup", top); // キーボードごとのフォルダ（8桁の16進数）と区別するため
            Assert.False(DataPaths.TryParseKeyboardFolder(top, out _), top);
        }
    }

    [Fact]
    public void Ensure_CreatesTheStructureAndReadme()
    {
        var r = DataFolderLayout.Ensure(_dir);

        Assert.True(r.Complete);
        foreach (string dir in DataPaths.AllFolders(_dir)) Assert.True(Directory.Exists(dir), dir);
        Assert.Equal(DataPaths.LayoutVersion, DataFolderLayout.ReadVersion(_dir));
        string readme = File.ReadAllText(P("README.txt"));
        Assert.StartsWith(DataFolderReadme.FirstLine, readme);
        Assert.Contains("_keyboards", readme);
        Assert.Contains("_exports", readme);
    }

    [Fact]
    public void Ensure_IsIdempotent()
    {
        Write("{}", "tray.json");
        DataFolderLayout.Ensure(_dir);
        var second = DataFolderLayout.Ensure(_dir);

        Assert.True(second.Complete);
        Assert.False(second.Migrated); // 版の印があるので、もう移さない
        Assert.True(File.Exists(P("_config", "tray.json")));
    }

    // ------------------------------------------------------------------ 移行

    [Fact]
    public void Ensure_MovesManagedFilesFromTheOldLocations()
    {
        Write("tray", "tray.json");
        Write("s1", "tray-state.json");
        Write("s2", "tray-mapoff.json");
        Write("s3", "tray-autooff.json");
        Write("es", "editor-state.json");
        Write("log", "tray.log");
        Write("ilog", "import.log");
        Write("rec", "kasane-recovery.kasane.json");
        Write("pend", "kasane-import.json");

        var r = DataFolderLayout.Ensure(_dir);

        Assert.True(r.Complete);
        Assert.Equal(9, r.Moved);
        Assert.Equal("tray", File.ReadAllText(P("_config", "tray.json")));
        Assert.Equal("s1", File.ReadAllText(P("_state", "tray-state.json")));
        Assert.Equal("s2", File.ReadAllText(P("_state", "tray-mapoff.json")));
        Assert.Equal("s3", File.ReadAllText(P("_state", "tray-autooff.json")));
        Assert.Equal("es", File.ReadAllText(P("_state", "editor-state.json")));
        Assert.Equal("log", File.ReadAllText(P("_logs", "tray.log")));
        Assert.Equal("ilog", File.ReadAllText(P("_logs", "import.log")));
        Assert.Equal("rec", File.ReadAllText(P("_recovery", "kasane-recovery.kasane.json")));
        Assert.Equal("pend", File.ReadAllText(P("_pending", "kasane-import.json")));
        foreach (string old in new[] { "tray.json", "tray-state.json", "tray-mapoff.json", "tray-autooff.json", "editor-state.json", "tray.log", "import.log", "kasane-recovery.kasane.json", "kasane-import.json" })
            Assert.False(File.Exists(P(old)), old);
    }

    [Fact]
    public void Ensure_MovesKeyboardFolders_AndRemovesTheEmptyOldFolder()
    {
        Write("p", "0000ABCD", "project.json");
        Write("h", "0000ABCD", "helper.json");
        Write("p2", "CDEC0001", "project.json");

        Assert.True(DataFolderLayout.Ensure(_dir).Complete);

        Assert.Equal("p", File.ReadAllText(P("_keyboards", "0000ABCD", "project.json")));
        Assert.Equal("h", File.ReadAllText(P("_keyboards", "0000ABCD", "helper.json")));
        Assert.Equal("p2", File.ReadAllText(P("_keyboards", "CDEC0001", "project.json")));
        Assert.False(Directory.Exists(P("0000ABCD")));
        Assert.False(Directory.Exists(P("CDEC0001")));
    }

    [Fact]
    public void Ensure_DoesNotTouchUserFilesOrOtherFolders()
    {
        Write("kbd", "my-layout.kbd");
        Write("nodoka", "old.nodoka");
        Write("json", "backup-2026.kasane.json");
        Write("x", "Layouts", "kle-mine.json");
        Write("b", "backup", "before-import-20261201-000000.kasane.json");
        Write("other", "NotAKeyboard", "project.json"); // 8桁の16進数ではない名前のフォルダ
        Write("notes", "0000ABCD", "notes.txt");        // project.json も helper.json も無いフォルダ

        Assert.True(DataFolderLayout.Ensure(_dir).Complete);

        Assert.Equal("kbd", File.ReadAllText(P("my-layout.kbd")));
        Assert.Equal("nodoka", File.ReadAllText(P("old.nodoka")));
        Assert.Equal("json", File.ReadAllText(P("backup-2026.kasane.json")));
        Assert.Equal("x", File.ReadAllText(P("Layouts", "kle-mine.json")));
        Assert.Equal("b", File.ReadAllText(P("backup", "before-import-20261201-000000.kasane.json")));
        Assert.Equal("other", File.ReadAllText(P("NotAKeyboard", "project.json")));
        Assert.Equal("notes", File.ReadAllText(P("0000ABCD", "notes.txt")));
    }

    [Fact]
    public void Ensure_WhenBothExist_TheNewOneWins_AndDifferentOldFileIsKept()
    {
        Write("OLD", "tray.json");
        Write("NEW", "_config", "tray.json");
        Write("same", "tray-state.json");
        Write("same", "_state", "tray-state.json");

        var r = DataFolderLayout.Ensure(_dir);

        Assert.True(r.Complete);
        Assert.Equal(1, r.Kept);
        Assert.Equal("NEW", File.ReadAllText(P("_config", "tray.json")));
        Assert.Equal("OLD", File.ReadAllText(P("tray.json")));   // 中身が違うので、旧い方は残す
        Assert.False(File.Exists(P("tray-state.json")));          // 同じ中身なので、旧い方は消す
        Assert.Equal(DataPaths.TrayConfig(_dir).New, DataPaths.TrayConfig(_dir).Resolved);
        Assert.Contains("tray.json", File.ReadAllText(P("_logs", "migrate.log")));
    }

    [Fact]
    public void Ensure_WhenAFileIsLocked_KeepsItAndRetriesAtTheNextStart()
    {
        Write("tray", "tray.json");
        Write("log", "tray.log");

        using (var locked = new FileStream(P("tray.log"), FileMode.Open, FileAccess.Read, FileShare.Read)) // 読み取り専用の共有 = 削除できない
        {
            var first = DataFolderLayout.Ensure(_dir);
            Assert.False(first.Complete);
            Assert.Equal(1, first.Failed);
            Assert.Equal(0, DataFolderLayout.ReadVersion(_dir)); // 印を書かない
            Assert.True(File.Exists(P("_config", "tray.json"))); // 移せたものは移っている
        }

        File.Delete(P("_logs", "tray.log")); // 失敗のとき、コピーだけ先にできていることがある（次の試行では同じ中身として片付く）
        var second = DataFolderLayout.Ensure(_dir);
        Assert.True(second.Complete);
        Assert.Equal(DataPaths.LayoutVersion, DataFolderLayout.ReadVersion(_dir));
        Assert.False(File.Exists(P("tray.log")));
        Assert.Equal("log", File.ReadAllText(P("_logs", "tray.log")));
    }

    // ------------------------------------------------------------------ 読み書きの場所

    [Fact]
    public void Resolved_PrefersNew_ThenOld_ThenNew()
    {
        var f = DataPaths.TrayConfig(_dir);
        Assert.Equal(f.New, f.Resolved);              // どちらも無い: これから作る場所

        Write("old", "tray.json");
        Assert.Equal(f.Legacy, f.Resolved);           // 旧い場所にだけある: そこを読み書きする（2か所に分かれない）

        Write("new", "_config", "tray.json");
        Assert.Equal(f.New, f.Resolved);              // 新しい場所にある: そちら
    }

    [Fact]
    public void ProjectAndHelper_ReadFromTheOldLocation_UntilMoved()
    {
        var project = ProjectService.CreateDefault(0x0000ABCD, null, LayoutFixture.TenKey, bundled: true);
        string legacy = P("0000ABCD", "project.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllText(legacy, System.Text.Json.JsonSerializer.Serialize(project));

        Assert.NotNull(ProjectService.TryLoad(0xABCD, _dir));
        Assert.Equal(legacy, ProjectService.ProjectPath(0xABCD, _dir));

        project.TapTermMs = 321;
        ProjectService.Save(project, _dir);                // 旧い場所のあいだは、そこへ書く
        Assert.False(File.Exists(P("_keyboards", "0000ABCD", "project.json")));

        DataFolderLayout.Ensure(_dir);                     // 移したあとは、新しい場所
        Assert.Equal(P("_keyboards", "0000ABCD", "project.json"), ProjectService.ProjectPath(0xABCD, _dir));
        Assert.Equal(321u, ProjectService.TryLoad(0xABCD, _dir)!.TapTermMs);
    }

    [Fact]
    public void KeyboardIds_ListsBothLocations_WithoutDuplicates()
    {
        Write("{}", "_keyboards", "0000AAAA", "project.json");
        Write("{}", "_keyboards", "0000BBBB", "project.json");
        Write("{}", "0000BBBB", "project.json");   // 旧い場所にも同じ ID
        Write("{}", "0000CCCC", "helper.json");
        Write("{}", "Layouts", "x.json");

        Assert.Equal(new uint[] { 0xAAAA, 0xBBBB, 0xCCCC }, DataPaths.KeyboardIds(_dir));
    }

    [Fact]
    public void DeleteAll_RemovesBothLocations_SoTheOldCopyDoesNotComeBack()
    {
        Write("old", "tray-state.json");
        Write("new", "_state", "tray-state.json");
        var f = DataPaths.TrayState(_dir);

        f.DeleteAll();

        Assert.False(f.Exists);
        Assert.Equal(f.New, f.Resolved);
    }

    [Fact]
    public void HelperFile_DeleteAll_RemovesBothLocations()
    {
        Write("{}", "0000ABCD", "helper.json");
        Write("{}", "_keyboards", "0000ABCD", "helper.json");
        Assert.True(DataPaths.Helper(0xABCD, _dir).Exists);

        DataPaths.Helper(0xABCD, _dir).DeleteAll();

        Assert.False(DataPaths.Helper(0xABCD, _dir).Exists);
    }

    [Fact]
    public void FormatFolders_AreRestrictedToTheKnownNames()
    {
        Assert.Equal(P("_exports", "qmk"), DataPaths.ExportsDir("qmk", _dir));
        Assert.Equal(P("_imports", "kle"), DataPaths.ImportsDir("kle", _dir));
        Assert.Throws<ArgumentException>(() => DataPaths.ExportsDir(@"..\evil", _dir));
        Assert.Throws<ArgumentException>(() => DataPaths.ImportsDir("kle2", _dir));
    }

    [Fact]
    public void ColorModeStore_FindsTheTrayJsonInBothLocations()
    {
        string? saved = Environment.GetEnvironmentVariable("KASANE");
        try
        {
            Environment.SetEnvironmentVariable("KASANE", _dir);
            Write("{\"ColorMode\":\"Dark\"}", "tray.json");
            Assert.Equal(ColorMode.Dark, ColorModeStore.Read());   // 旧い場所
            Write("{\"ColorMode\":\"Light\"}", "_config", "tray.json");
            Assert.Equal(ColorMode.Light, ColorModeStore.Read());  // 新しい場所が優先
        }
        finally { Environment.SetEnvironmentVariable("KASANE", saved); }
    }
}
