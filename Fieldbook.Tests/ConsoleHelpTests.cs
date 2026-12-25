using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TunnelBoringMod;
using Xunit;

public class ConsoleHelpTests
{
    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(d.FullName, "Documentation")))
        {
            d = d.Parent;
        }

        return d.FullName;
    }

    [Fact]
    public void EverySubCommandIsInTheHelp()
    {
        var source = File.ReadAllText(Path.Combine(Root(), "7DaysToDie-TunnelBoringMod", "ConsoleCmdTbm.cs"));
        var usages = ConsoleHelp.Topics.SelectMany(t => t.Entries).Select(e => e.Usage).ToList();
        var missing = Regex.Matches(source, "case \"(\\w+)\":").Select(m => m.Groups[1].Value)
            .Where(c => c != "help" && !usages.Any(u => Regex.IsMatch(u, @"^tbm (\w+\|)*" + c + @"\b")))
            .ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void DocumentMatchesTheHelp()
    {
        var path = Path.Combine(Root(), "Documentation", "Console.md");
        if (Environment.GetEnvironmentVariable("UPDATE_CONSOLE_DOC") == "1")
        {
            File.WriteAllText(path, ConsoleHelp.Markdown().Replace("\r\n", "\n"));
        }

        Assert.Equal(ConsoleHelp.Markdown().Replace("\r\n", "\n"), File.ReadAllText(path).Replace("\r\n", "\n"));
    }

    [Fact]
    public void EveryTopicFitsTheConsole()
    {
        // the console keeps 300 lines and cuts a line at 500 characters
        foreach (var word in ConsoleHelp.Topics.Select(t => t.Key).Concat(new[] { "", "all" }))
        {
            var lines = ConsoleHelp.Help(word).Split('\n');
            Assert.True(lines.Length <= 300, word + ": " + lines.Length + " lines");
            Assert.All(lines, l => Assert.True(l.Length <= 500));
        }
    }
}
