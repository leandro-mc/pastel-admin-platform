using Xunit;
using Pastel.Modules.Identity.Security;

namespace Pastel.Modules.Identity.Tests;

public sealed class AuditCatalogTests
{
    [Theory]
    [InlineData("auth.refresh.reuse-detected", 3)]
    [InlineData("agent.grant.reuse_detected", 3)]
    [InlineData("identity.privilege.denied", 2)]
    [InlineData("admin.user.blocked", 2)]
    [InlineData("admin.session.revoked-all", 2)]
    [InlineData("admin.session.revoked", 1)]
    [InlineData("admin.audit.exported", 1)]
    [InlineData("auth.login.failed", 0)]
    [InlineData("auth.refresh.succeeded", 0)]
    [InlineData("accion.desconocida", 0)]
    public void SeverityOfKnownActionsFollowsTheCatalog(string action, int expected) =>
        Assert.Equal((AuditSeverity)expected, AuditActions.SeverityOf(action));

    [Fact]
    public void NotableActionsAreMediumOrHigherAndNeverRoutine()
    {
        Assert.NotEmpty(AuditActions.Notable);
        Assert.All(AuditActions.Notable, action => Assert.True(AuditActions.SeverityOf(action) >= AuditSeverity.Medium));
        Assert.Empty(AuditActions.Notable.Intersect(AuditActions.Routine));
    }

    [Fact]
    public void AtLeastHighExcludesMediumActions()
    {
        var high = AuditActions.AtLeast(AuditSeverity.High).ToArray();

        Assert.Contains("identity.privilege.denied", high);
        Assert.Contains("auth.refresh.reuse-detected", high);
        Assert.DoesNotContain("admin.session.revoked", high);
    }

    [Fact]
    public void EveryCategoryHasPrefixesAndAnUnknownOneDoesNot()
    {
        Assert.All(AuditActions.Categories, category => Assert.NotEmpty(AuditActions.PrefixesOf(category)!));
        Assert.Null(AuditActions.PrefixesOf("otra"));
    }

    [Theory]
    [InlineData("auth.login.failed", "access")]
    [InlineData("auth.refresh.succeeded", "session")]
    [InlineData("admin.session.revoked", "admin")]
    [InlineData("identity.privilege.denied", "privilege")]
    [InlineData("auth.access.denied", "privilege")]
    [InlineData("agent.grant.revoked", "agents")]
    public void ActionsFallInTheirCategoryByPrefix(string action, string category) =>
        Assert.Contains(AuditActions.PrefixesOf(category)!, prefix => action.StartsWith(prefix, StringComparison.Ordinal));
}
