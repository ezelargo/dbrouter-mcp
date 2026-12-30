using DbRouter.Cli.Output;

namespace DbRouter.Cli.Tests;

public class TableWriterTests
{
    [Fact]
    public void Aligns_columns_and_replaces_control_characters()
    {
        var output = new StringWriter { NewLine = "\n" };
        TableWriter.Write(output, ["NAME", "ENV"], [["a", "dev"], ["long_name", "x\u001b[2J\n\u202e"]]);
        Assert.Equal("NAME       ENV\na          dev\nlong_name  x?[2J??\n", output.ToString());
    }
}
