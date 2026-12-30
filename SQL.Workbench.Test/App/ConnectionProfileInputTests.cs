using SqlWorkbench.Connections;
using SqlWorkbench.DatabaseProviders;
using SqlWorkbench.Workspace;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class ConnectionProfileInputTests
{
    private static readonly ConnectionProfileInput Input = new(" Demo ", " localhost ", " 1433 ", " master ",
        " demo ", " 0 ", null, "", true);

    [Fact]
    public void ProfileConversionUsesOnlyTheSelectedProvidersOptions()
    {
        var provider = DatabaseProviderCatalog.GetDatabase("SQL Server");
        var input = Input with { ConnectionAlias = "Previous alias", AliasDirectory = "Previous directory" };
        var profile = input.ToProfile(provider, new Dictionary<string, string> { ["previous-provider-option"] = "old" },
            [], null);

        Assert.Equal("Demo", profile.Name);
        Assert.Equal("1433", profile.Port);
        Assert.Equal(0, profile.IdleDisconnectMinutes);
        Assert.True(profile.TrustServerCertificate);
        Assert.Null(profile.ConnectionAlias);
        Assert.Null(profile.AliasDirectory);
        Assert.False(profile.ConnectionOptions?.ContainsKey("previous-provider-option") ?? false);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("five")]
    public void ProfileConversionRejectsInvalidIdleTimeout(string timeout)
    {
        var provider = DatabaseProviderCatalog.GetDatabase("SQL Server");
        var input = Input with { IdleDisconnectMinutes = timeout };

        Assert.Throws<InvalidOperationException>(() => input.ToProfile(provider, new Dictionary<string, string>(), [], null));
    }

    [Fact]
    public void SavedPasswordIsOnlyReusedForTheSameCredentialsTarget()
    {
        var provider = DatabaseProviderCatalog.GetDatabase("SQL Server");
        var profile = Input.ToProfile(provider, new Dictionary<string, string>(), [], null);
        var saved = profile with { ProtectedPassword = "saved" };

        Assert.Equal("saved", ConnectionProfileValidation.FindSavedPassword(profile with { Name = "Renamed" }, saved));
        Assert.Null(ConnectionProfileValidation.FindSavedPassword(profile with { Provider = "Oracle" }, saved));
        Assert.Null(ConnectionProfileValidation.FindSavedPassword(profile with { Port = "1434" }, saved));
    }
}
