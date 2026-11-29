using EnterpriseCore.Application.Decisions;
using EnterpriseCore.Application.Tests.Testing;
using EnterpriseCore.Domain;
using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;
using EnterpriseCore.Domain.Identities;
using Xunit;

namespace EnterpriseCore.Application.Tests;

public sealed class DecisionCachePolicyTests
{
    [Fact]
    public void PorDefectoElTtlMaximoEsQuinceSegundos()
    {
        var policy = DecisionCachePolicy.Create();

        Assert.Equal(15, DecisionCachePolicy.DefaultMaxTtlSeconds);
        Assert.Equal(15, policy.MaxTtlSeconds);
        Assert.Equal(30, policy.ServerMaxAgeSeconds);
        Assert.False(policy.MaxTtlWasClamped);
    }

    [Fact]
    public void ConfiguracionPorEncimaDelTechoDuroSeRecortaASesenta()
    {
        var policy = DecisionCachePolicy.Create(configuredMaxTtlSeconds: 600);

        Assert.Equal(60, policy.MaxTtlSeconds);
        Assert.Equal(600, policy.ConfiguredMaxTtlSeconds);
        Assert.True(policy.MaxTtlWasClamped);
    }

    [Fact]
    public void ConfiguracionMenorSeRespeta()
    {
        var policy = DecisionCachePolicy.Create(configuredMaxTtlSeconds: 5);

        Assert.Equal(5, policy.MaxTtlSeconds);
        Assert.False(policy.MaxTtlWasClamped);
        Assert.Equal(TimeSpan.FromSeconds(5), policy.EffectiveTtl(30));
    }

    [Fact]
    public void TtlEfectivoEsElMinimoEntreServidorYCliente()
    {
        var policy = DecisionCachePolicy.Create(configuredMaxTtlSeconds: 10);

        Assert.Equal(TimeSpan.FromSeconds(10), policy.EffectiveTtl(30));
        Assert.Equal(TimeSpan.FromSeconds(3), policy.EffectiveTtl(3));
        Assert.Equal(TimeSpan.Zero, policy.EffectiveTtl(0));
        Assert.Equal(TimeSpan.Zero, policy.EffectiveTtl(-5));
    }

    [Fact]
    public void CeroSegundosDelServidorNuncaSeCachea()
    {
        var policy = DecisionCachePolicy.Create();

        Assert.False(policy.AllowsCaching(0));
        Assert.True(policy.AllowsCaching(1));
    }

    [Fact]
    public void ConfiguracionNegativaEsInvalida()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DecisionCachePolicy.Create(configuredMaxTtlSeconds: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => DecisionCachePolicy.Create(serverMaxAgeSeconds: -1));
    }
}

public sealed class CachingDecisionServiceTests
{
    [Fact]
    public async Task CacheaPermisoDentroDelTtlYValidaLaVersion()
    {
        var scenario = new TestScenario();
        var service = scenario.CachedEvaluation;

        var first = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);
        var second = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.True(first.IsAllowed);
        Assert.True(second.IsAllowed);
        Assert.Equal(1, scenario.Entitlements.FindCalls);
        Assert.Equal(1, scenario.Entitlements.VersionLookups);
    }

    [Fact]
    public async Task DeniegaSiLaVersionConocidaNoCoincide()
    {
        var scenario = new TestScenario();
        var service = scenario.CachedEvaluation;

        Assert.True((await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None)).IsAllowed);

        scenario.Entitlements.KnownVersion = EntitlementVersion.From(4);

        var denied = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.False(denied.IsAllowed);
        Assert.Equal(DecisionReason.EntitlementVersionMismatch, denied.Reason);
    }

    [Fact]
    public async Task DeniegaSiNoSePuedeVerificarLaVersion()
    {
        var scenario = new TestScenario();
        var service = scenario.CachedEvaluation;

        Assert.True((await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None)).IsAllowed);

        scenario.Entitlements.Unavailable = true;

        var denied = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.False(denied.IsAllowed);
        Assert.Equal(DecisionReason.EntitlementVersionUnverifiable, denied.Reason);
    }

    [Fact]
    public async Task ReevaluaCuandoExpiraElTtl()
    {
        var scenario = new TestScenario();
        var service = scenario.CachedEvaluation;

        Assert.True((await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None)).IsAllowed);

        scenario.Clock.Advance(TimeSpan.FromSeconds(DecisionCachePolicy.DefaultMaxTtlSeconds + 1));

        Assert.True((await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None)).IsAllowed);
        Assert.Equal(2, scenario.Entitlements.FindCalls);
    }

    [Fact]
    public async Task NoCacheaCapacidadesDeAltoRiesgo()
    {
        var scenario = new TestScenario
        {
            HighRisk = new HighRiskFeatures([TestScenario.Capability]),
        };
        var service = scenario.CachedEvaluation;

        var first = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);
        var second = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.True(first.IsAllowed);
        Assert.True(second.IsAllowed);
        Assert.Equal(0, first.CacheMaxAgeSeconds);
        Assert.Equal(2, scenario.Entitlements.FindCalls);
        Assert.Equal(0, scenario.Entitlements.VersionLookups);
    }

    [Fact]
    public async Task NoCacheaDenegaciones()
    {
        var scenario = new TestScenario();
        scenario.Subjects.Subjects[TestScenario.SubjectId] =
            new Subject(TestScenario.SubjectId, "persona@example.com", "Persona", SubjectStatus.Blocked);
        var service = scenario.CachedEvaluation;

        var denied = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);
        Assert.Equal(DecisionReason.SubjectBlocked, denied.Reason);

        scenario.Subjects.Subjects[TestScenario.SubjectId] =
            new Subject(TestScenario.SubjectId, "persona@example.com", "Persona", SubjectStatus.Active);

        var allowed = await service.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.True(allowed.IsAllowed);
        Assert.Equal(1, scenario.Entitlements.FindCalls);
    }
}
