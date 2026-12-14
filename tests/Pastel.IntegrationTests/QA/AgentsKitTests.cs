using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>Comprueba las ayudas de <see cref="AgentsKit"/> que usan las pruebas de agentes de cada aplicación.</summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AgentsKitTests(IdentityApiFactory factory) : IClassFixture<IdentityApiFactory>, IDisposable
{
    private readonly AgentsKit _kit = new(factory, "huella");

    public void Dispose() => _kit.Dispose();

    [RequiresPostgresFact]
    public async Task A_read_only_grant_sees_only_read_tools_and_a_revoked_one_stops_working()
    {
        var owner = await _kit.SessionAsync("test.owner@pastel.local", "Local-Only-Test-Owner-2026!");
        var grant = await _kit.ConnectAsync(owner, "read");

        var names = await _kit.ToolNamesAsync(grant.Token);
        Assert.Contains("huella_get_profile", names);
        Assert.DoesNotContain(names, n => n.Contains("_delete_", StringComparison.Ordinal) || n.Contains("_save_", StringComparison.Ordinal));

        using var revoke = await _kit.RevokeGrantAsync(owner, grant.GrantId);
        Assert.Equal(System.Net.HttpStatusCode.NoContent, revoke.StatusCode);
        using var after = await _kit.PostMcpAsync(grant.Token, "tools/list");
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, after.StatusCode);
    }
}
