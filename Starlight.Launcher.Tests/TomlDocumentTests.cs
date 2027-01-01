using Starlight.Launcher.Services.LocalServer;
using Starlight.Launcher.UI.Models.LocalServer;

namespace Starlight.Launcher.Tests;

public sealed class TomlDocumentTests
{
    private static string Set(string text, string group, string name, ServerCVarType type, string value)
    {
        var doc = TomlDocument.Parse(text);
        doc.Set(group, name, type, value);
        return doc.Serialize();
    }

    [Theory]
    [InlineData("")]
    [InlineData("# comment\n\n[game]\nhostname = \"a # b\" # note\n\n[ log ]\nlevel=1")]
    [InlineData("[net]\r\ntags = [\r\n  \"a\", # ]\r\n  \"b\",\r\n]\r\nport = 1212\r\n")]
    [InlineData("[broken]\nunclosed = \"text\nlist = [1, 2\nnext = 1\n")]
    [InlineData("[game]\ndesc = \"\"\"\n[log]\nx = 1\n\"\"\"\n")]
    public void UntouchedFile_StaysTheSame(string text)
        => Assert.Equal(text, TomlDocument.Parse(text).Serialize());

    [Fact]
    public void Set_KeepsComments_AndEverythingAround()
        => Assert.Equal(
            "# top\n[game]\nhostname = \"new\" # note\nsoftmaxplayers = 30\n",
            Set("# top\n[game]\nhostname = \"old\" # note\nsoftmaxplayers = 30\n", "game", "hostname", ServerCVarType.String, "new"));

    [Fact]
    public void Set_AddsToTheRightGroup()
    {
        const string Text = "[game]\na = 1\n\n[log]\na = 2";

        Assert.Equal("[game]\na = 1\nb = true\n\n[log]\na = 2", Set(Text, "game", "b", ServerCVarType.Bool, "True"));
        Assert.Equal("[game]\na = 1\n\n[log]\na = 2\n\n[net]\nport = 1\n", Set(Text, "net", "port", ServerCVarType.Int, "1"));
    }

    [Fact]
    public void Set_IgnoresOptionsInsideStringsAndOtherGroups()
    {
        const string Text = "[game]\ndesc = \"\"\"\n[log]\nlevel = 1\n\"\"\"\n[log]\nlevel = 2\n";

        Assert.Equal(Text.Replace("level = 2", "level = 3"), Set(Text, "log", "level", ServerCVarType.Int, "3"));
    }

    [Fact]
    public void String_CannotBreakOutOfQuotes()
    {
        const string Value = "a\" # b \\ c";
        var doc = TomlDocument.Parse(Set("[game]\n", "game", "hostname", ServerCVarType.String, Value));

        Assert.Equal(Value, doc.GetString("game", "hostname"));
    }
}
