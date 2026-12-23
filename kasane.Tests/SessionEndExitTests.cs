using System.IO;
using Kasane.Model;
using Xunit;

namespace Kasane.Tests;

public class SessionEndExitTests
{
    [Fact]
    public void LogGoesToEditorLogAndAppends()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kasane-test-" + Path.GetRandomFileName());
        try
        {
            Assert.True(SessionEndExit.TryLog("一つ目", dir));
            Assert.True(SessionEndExit.TryLog("二つ目", dir));
            string[] lines = File.ReadAllLines(Path.Combine(dir, "_logs", "editor.log"));
            Assert.Equal(2, lines.Length);
            Assert.EndsWith("一つ目", lines[0]);
            Assert.EndsWith("二つ目", lines[1]);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void LogFailureDoesNotThrow()
    {
        string file = Path.GetTempFileName();
        try { Assert.False(SessionEndExit.TryLog("x", file)); } // フォルダを作れない場所
        finally { File.Delete(file); }
    }
}
