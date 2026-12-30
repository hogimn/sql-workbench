using SqlWorkbench.DatabaseProviders.Oracle.QueryExecution.Connections;
using Xunit;

namespace SqlWorkbench.DatabaseProvidersTests.Oracle.Connections;

public sealed class TnsNamesTests
{
    private static readonly string[] ExpectedAliases = ["BACKUP", "MYDB"];

    [Fact]
    public void TnsReadsInlineCommentsAndRelativeIncludes()
    {
        string directory = Directory.CreateTempSubdirectory("SqlWorkbench.Tns.").FullName;
        try
        {
            string file = Path.Combine(directory, TnsNames.FileName);
            File.WriteAllText(file, """
                # IGNORED = (DESCRIPTION=(ADDRESS=(HOST=ignored)))
                IFILE = "extra.ora"
                MYDB =
                  (DESCRIPTION =
                    (ADDRESS_LIST =
                      (ADDRESS = (PROTOCOL = TCP)(HOST = node1.example.com)(PORT = 1521)) # node1 )
                      (ADDRESS = (PROTOCOL = TCP)(HOST = node2.example.com)(PORT = 1521)) # node2 (
                    )
                    (CONNECT_DATA = (SERVICE_NAME = mydb.example.com))
                  )
                """);
            File.WriteAllText(Path.Combine(directory, "extra.ora"), """
                IFILE = tnsnames.ora
                BACKUP = (DESCRIPTION=(ADDRESS=(HOST=backup)))
                """);

            Assert.Equal(ExpectedAliases, TnsNames.ReadAliases(file));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
