using System.Data.Common;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Application.Tests.Testing;
using EnterpriseCore.Infrastructure.Postgres.Tenancy;
using Xunit;

namespace EnterpriseCore.Application.Tests;

public sealed class TenantScopeTests
{
    [Fact]
    public void AmbitoDeTenantExigeSujetoCuentaYTenant()
    {
        var scope = TenantScope.ForTenant(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(
            TenantScopePart.Subject | TenantScopePart.CustomerAccount | TenantScopePart.Tenant,
            scope.RequiredParts);
        Assert.False(scope.HasOrganization);
        Assert.Null(scope.OrganizationId);
    }

    [Fact]
    public void AmbitoDeCuentaExigeSujetoYCuenta()
    {
        var scope = TenantScope.ForAccount(Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(TenantScopePart.Subject | TenantScopePart.CustomerAccount, scope.RequiredParts);
    }

    [Fact]
    public void AmbitoDeOrganizacionExigeLosCuatroParametros()
    {
        var scope = TenantScope.ForOrganization(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        Assert.True(scope.HasOrganization);
        Assert.True(scope.RequiredParts.HasFlag(TenantScopePart.Organization));
    }

    [Fact]
    public void FaltaElSujetoLanzaExcepcionPropia()
    {
        var exception = Assert.Throws<IncompleteTenantScopeException>(() =>
            TenantScope.ForTenant(Guid.Empty, Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal(TenantScopePart.Subject, exception.MissingParts);
        Assert.Contains("sub", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FaltaElTenantLanzaExcepcionPropia()
    {
        var exception = Assert.Throws<IncompleteTenantScopeException>(() =>
            TenantScope.ForTenant(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty));

        Assert.Equal(TenantScopePart.Tenant, exception.MissingParts);
    }

    [Fact]
    public void FaltaLaOrganizacionLanzaExcepcionPropia()
    {
        var exception = Assert.Throws<IncompleteTenantScopeException>(() =>
            TenantScope.ForOrganization(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.Empty));

        Assert.Equal(TenantScopePart.Organization, exception.MissingParts);
    }

    [Fact]
    public void AmbitoDeSujetoSoloExigeElSujeto()
    {
        var subjectId = Guid.NewGuid();

        var scope = TenantScope.ForSubject(subjectId);

        Assert.Equal(TenantScopePart.Subject, scope.RequiredParts);
        Assert.Equal(subjectId, scope.SubjectId);
    }
}

public sealed class TenantScopeSqlTests
{
    private static readonly Guid SubjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid CustomerAccountId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid TenantId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid OrganizationId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public void GeneraUnContextoLocalConLasCuatroClaimsParaElAmbitoDeOrganizacion()
    {
        var commands = TenantScopeSql.BuildCommands(
            TenantScope.ForOrganization(SubjectId, CustomerAccountId, TenantId, OrganizationId));

        Assert.Single(commands);
        Assert.StartsWith("select set_config('request.jwt.claims', '", commands[0], StringComparison.Ordinal);
        Assert.EndsWith(", true)", commands[0], StringComparison.Ordinal);

        var claims = TenantScopeSql.BuildClaimsJson(
            TenantScope.ForOrganization(SubjectId, CustomerAccountId, TenantId, OrganizationId));

        Assert.Equal(
            $"{{\"sub\":\"{SubjectId:D}\",\"core_customer_account_id\":\"{CustomerAccountId:D}\"," +
            $"\"core_tenant_id\":\"{TenantId:D}\",\"core_organization_id\":\"{OrganizationId:D}\"}}",
            claims);
    }

    [Fact]
    public void ElAmbitoDeTenantNoEscribeLaClaimDeOrganizacion()
    {
        var claims = TenantScopeSql.BuildClaimsJson(
            TenantScope.ForTenant(SubjectId, CustomerAccountId, TenantId));

        Assert.Contains("\"core_tenant_id\"", claims, StringComparison.Ordinal);
        Assert.DoesNotContain("core_organization_id", claims, StringComparison.Ordinal);
    }

    [Fact]
    public void ElAmbitoDeSujetoSoloEscribeLaClaimSub()
    {
        var claims = TenantScopeSql.BuildClaimsJson(TenantScope.ForSubject(SubjectId));

        Assert.Equal($"{{\"sub\":\"{SubjectId:D}\"}}", claims);
    }

    [Fact]
    public void ElAmbitoDeCuentaNoEscribeTenantNiOrganizacion()
    {
        var claims = TenantScopeSql.BuildClaimsJson(TenantScope.ForAccount(SubjectId, CustomerAccountId));

        Assert.DoesNotContain("core_tenant_id", claims, StringComparison.Ordinal);
        Assert.DoesNotContain("core_organization_id", claims, StringComparison.Ordinal);
        Assert.Contains("\"core_customer_account_id\"", claims, StringComparison.Ordinal);
    }

    [Fact]
    public void NuncaSeEmiteUnSetDeSesionNiUnContextoPersistente()
    {
        var command = TenantScopeSql.BuildCommands(TenantScope.ForSubject(SubjectId))[0];

        // is_local = true es la forma parametrizable de SET LOCAL: el contexto muere en COMMIT/ROLLBACK.
        Assert.Contains(", true)", command, StringComparison.Ordinal);
        Assert.DoesNotContain(", false)", command, StringComparison.Ordinal);
        Assert.DoesNotContain("alter role", command, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alter database", command, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class TenantScopeRunnerTests
{
    [Fact]
    public async Task FijaElContextoDentroDeUnaTransaccionYConfirmaAlFinal()
    {
        var connection = new RecordingDbConnection();
        var runner = new TenantScopeRunner(_ => Task.FromResult<DbConnection>(connection));
        var scope = TenantScope.ForOrganization(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var workExecuted = false;
        var result = await runner.ExecuteAsync(
            scope,
            (openedConnection, transaction, _) =>
            {
                workExecuted = true;
                Assert.Same(connection, openedConnection);
                Assert.NotNull(transaction);
                return Task.FromResult(42);
            },
            CancellationToken.None);

        Assert.Equal(42, result);
        Assert.True(workExecuted);
        Assert.Single(connection.Commands);
        Assert.StartsWith("select set_config('request.jwt.claims'", connection.Commands[0], StringComparison.Ordinal);
        Assert.All(connection.CommandHadTransaction, hasTransaction => Assert.True(hasTransaction));
        Assert.Equal(["begin", "commit"], connection.Steps);
        Assert.True(connection.Committed);
        Assert.False(connection.RolledBack);
    }

    [Fact]
    public async Task RevierteSiElTrabajoFalla()
    {
        var connection = new RecordingDbConnection();
        var runner = new TenantScopeRunner(_ => Task.FromResult<DbConnection>(connection));
        var scope = TenantScope.ForTenant(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ExecuteAsync<int>(
            scope,
            (_, _, _) => throw new InvalidOperationException("fallo del trabajo"),
            CancellationToken.None));

        Assert.Equal(["begin", "rollback"], connection.Steps);
        Assert.False(connection.Committed);
        Assert.True(connection.RolledBack);
        Assert.Single(connection.Commands);
    }

    [Fact]
    public async Task UnAmbitoIncompletoNoLlegaAAbrirConexion()
    {
        var opened = false;
        var runner = new TenantScopeRunner(_ =>
        {
            opened = true;
            return Task.FromResult<DbConnection>(new RecordingDbConnection());
        });

        await Assert.ThrowsAsync<IncompleteTenantScopeException>(() => runner.ExecuteAsync<int>(
            TenantScope.ForTenant(Guid.Empty, Guid.NewGuid(), Guid.NewGuid()),
            (_, _, _) => Task.FromResult(1),
            CancellationToken.None));

        Assert.False(opened);
    }
}
