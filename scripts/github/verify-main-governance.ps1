<#
.SYNOPSIS
    Verifica el estado REAL de la gobernanza de `main` consultando la API de GitHub.
    No asume nada: lee lo que GitHub tiene configurado y falla si no coincide con lo esperado.

.DESCRIPTION
    Comprueba, para cada repositorio:
      - que existe un ruleset activo que cubre la rama por defecto
      - que incluye las reglas `deletion`, `non_fast_forward` y `pull_request`
      - que el UNICO actor con bypass es el usuario esperado, y con bypass_mode `always`
      - que no hay actores de bypass adicionales (OrganizationAdmin, Team, Integration, DeployKey)

    Codigo de salida 0 si todo coincide, 1 si hay alguna discrepancia.
#>
[CmdletBinding()]
param(
    [string]   $Owner        = 'acamposve',
    [string[]] $Repositories = @('enterprisecore', 'bplaboralnet'),
    [string]   $BypassLogin  = 'acamposve'
)

$ErrorActionPreference = 'Stop'

$expectedActorId = [int64](& gh api "users/$BypassLogin" --jq '.id')
$failures = [System.Collections.Generic.List[string]]::new()

foreach ($repo in $Repositories) {
    Write-Host ""
    Write-Host "=== $Owner/$repo ===" -ForegroundColor Yellow

    $rulesetsJson = & gh api "repos/$Owner/$repo/rulesets"
    if ($LASTEXITCODE -ne 0) {
        $failures.Add("$repo : no se pudieron leer los rulesets")
        continue
    }
    $rulesets = $rulesetsJson | ConvertFrom-Json
    if (-not $rulesets) {
        $failures.Add("$repo : no hay ningun ruleset configurado")
        continue
    }

    $branchRuleset = $rulesets | Where-Object { $_.target -eq 'branch' -and $_.enforcement -eq 'active' } | Select-Object -First 1
    if (-not $branchRuleset) {
        $failures.Add("$repo : no hay ruleset activo con target 'branch'")
        continue
    }

    $detail = & gh api "repos/$Owner/$repo/rulesets/$($branchRuleset.id)" | ConvertFrom-Json

    $ruleTypes = @($detail.rules | ForEach-Object { $_.type })
    foreach ($required in @('deletion', 'non_fast_forward', 'pull_request')) {
        if ($ruleTypes -contains $required) {
            Write-Host "  [OK]   regla '$required' presente" -ForegroundColor Green
        }
        else {
            Write-Host "  [FALLO] falta la regla '$required'" -ForegroundColor Red
            $failures.Add("$repo : falta la regla '$required'")
        }
    }

    $prRule = $detail.rules | Where-Object { $_.type -eq 'pull_request' } | Select-Object -First 1
    if ($prRule) {
        Write-Host "  [INFO] aprobaciones requeridas = $($prRule.parameters.required_approving_review_count)" -ForegroundColor DarkGray
    }

    $bypass = @($detail.bypass_actors)
    # @() es obligatorio: al filtrar un unico elemento, Where-Object devuelve un objeto suelto
    # (no un array) y en PowerShell 5.1 ese objeto no expone .Count, con lo que la comparacion
    # `-eq 1` fallaba aunque el ruleset fuera correcto.
    $userBypass = @($bypass | Where-Object { $_.actor_type -eq 'User' })
    $otherBypass = @($bypass | Where-Object { $_.actor_type -ne 'User' })

    if ($userBypass.Count -eq 1 -and [int64]$userBypass[0].actor_id -eq $expectedActorId -and $userBypass[0].bypass_mode -eq 'always') {
        Write-Host "  [OK]   bypass exclusivo de '$BypassLogin' (id $expectedActorId, mode always)" -ForegroundColor Green
    }
    else {
        Write-Host "  [FALLO] el bypass de usuario no es exclusivamente '$BypassLogin'" -ForegroundColor Red
        $failures.Add("$repo : bypass de usuario incorrecto -> $($userBypass | ConvertTo-Json -Compress)")
    }

    if ($otherBypass.Count -gt 0) {
        Write-Host "  [FALLO] hay actores de bypass adicionales: $($otherBypass | ConvertTo-Json -Compress)" -ForegroundColor Red
        $failures.Add("$repo : actores de bypass adicionales")
    }
    else {
        Write-Host "  [OK]   sin bypass para OrganizationAdmin/Team/Integration/DeployKey" -ForegroundColor Green
    }
}

Write-Host ""
if ($failures.Count -gt 0) {
    Write-Host "GOBERNANZA NO CONFORME:" -ForegroundColor Red
    $failures | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
    exit 1
}

Write-Host "Gobernanza conforme en todos los repositorios." -ForegroundColor Green
exit 0
