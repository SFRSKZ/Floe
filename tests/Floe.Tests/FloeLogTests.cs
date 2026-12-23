using System.IO;
using System.Reflection;
using Floe.Core.Services;
using Xunit;

namespace Floe.Tests;

public class FloeLogTests
{
    [Fact]
    public void A_full_log_starts_over_and_keeps_the_one_before()
    {
        var folder = Directory.CreateTempSubdirectory("floelog").FullName;
        try
        {
            var path = Path.Combine(folder, "floe.log");
            var write = typeof(FloeLog).GetMethod("Write", BindingFlags.Static | BindingFlags.NonPublic, [typeof(string), typeof(string), typeof(long)])!;
            void Write(string line) => write.Invoke(null, [line, path, 100L]);
            Write(new string('a', 120));
            Write("second");
            Assert.EndsWith("second", File.ReadAllText(path).TrimEnd());
            Assert.Contains("aaa", File.ReadAllText(Path.Combine(folder, "floe.old.log")));
            Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d second", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
