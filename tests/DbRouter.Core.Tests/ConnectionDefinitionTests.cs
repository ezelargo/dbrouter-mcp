using DbRouter.Core.Connections;
using DbRouter.Core.Names;

namespace DbRouter.Core.Tests;

public class ConnectionDefinitionTests
{
    [Fact]
    public void Is_read_only_by_default_and_never_prints_the_connection_string()
    {
        var definition = new ConnectionDefinition
        {
            Engine = Engine.SqlServer,
            Tenant = Name.Create("clientA"),
            Environment = Name.Create("dev"),
            ConnectionString = "Server=example-host;Password=sentinel",
        };

        Assert.True(definition.ReadOnly);
        Assert.Equal("tenant clientA, sqlserver, dev, read-only", definition.ToString());
    }
}
