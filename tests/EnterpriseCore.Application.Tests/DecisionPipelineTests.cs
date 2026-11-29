using EnterpriseCore.Application.Decisions;
using EnterpriseCore.Application.Tests.Testing;
using EnterpriseCore.Domain;
using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;
using EnterpriseCore.Domain.Identities;
using Xunit;

namespace EnterpriseCore.Application.Tests;

public sealed class DecisionPipelineTests
{
    [Fact]
    public async Task FalloDelAlmacenDeniegaConMotivoCoreUnavailable()
    {
        var scenario = new TestScenario();
        scenario.Subjects.Unavailable = true;

        var service = new FailClosedDecisionService(scenario.Evaluation);
        var decision = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.False(decision.IsAllowed);
        Assert.Equal(DecisionReason.CoreUnavailable, decision.Reason);
    }

    [Fact]
    public async Task LaCancelacionDelLlamadorNoSeConvierteEnDenegacion()
    {
        var scenario = new TestScenario();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var service = new FailClosedDecisionService(scenario.Evaluation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.EvaluateAsync(TestScenario.Request(), cancellation.Token));
    }

    [Fact]
    public async Task LaAuditoriaRegistraPermisosYDenegaciones()
    {
        var scenario = new TestScenario();
        var service = scenario.AuditedEvaluation;

        await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        scenario.Subjects.Subjects[TestScenario.SubjectId] =
            new Subject(TestScenario.SubjectId, "persona@example.com", "Persona", SubjectStatus.Blocked);
        await service.EvaluateAsync(TestScenario.Request(organizationId: TestScenario.OrganizationId), CancellationToken.None);

        Assert.Equal(2, scenario.Audits.Entries.Count);
        Assert.True(scenario.Audits.Entries[0].IsAllowed);
        Assert.Equal(DecisionReason.Allowed, scenario.Audits.Entries[0].Reason);
        Assert.Equal(3, scenario.Audits.Entries[0].EntitlementVersionValue);
        Assert.Equal(TestScenario.EntitlementId, scenario.Audits.Entries[0].EntitlementId);

        Assert.False(scenario.Audits.Entries[1].IsAllowed);
        Assert.Equal(DecisionReason.SubjectBlocked, scenario.Audits.Entries[1].Reason);
        Assert.Equal(TestScenario.OrganizationId, scenario.Audits.Entries[1].OrganizationId);
    }

    [Fact]
    public async Task SiLaAuditoriaNoEstaDisponibleLaDecisionSeNiega()
    {
        var scenario = new TestScenario();
        scenario.Audits.Unavailable = true;

        var decision = await scenario.AuditedEvaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.False(decision.IsAllowed);
        Assert.Equal(DecisionReason.CoreUnavailable, decision.Reason);
    }

    [Fact]
    public async Task LaCadenaCompletaDeniegaYAuditaUnCambioDeVersion()
    {
        var scenario = new TestScenario();
        var service = scenario.FullPipeline;

        Assert.True((await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None)).IsAllowed);

        scenario.Entitlements.KnownVersion = EntitlementVersion.From(9);

        var denied = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.False(denied.IsAllowed);
        Assert.Equal(DecisionReason.EntitlementVersionMismatch, denied.Reason);
        Assert.Equal(2, scenario.Audits.Entries.Count);
        Assert.Equal(DecisionReason.EntitlementVersionMismatch, scenario.Audits.Entries[1].Reason);
    }
}
