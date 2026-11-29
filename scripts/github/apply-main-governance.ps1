<#
.SYNOPSIS
    Aplica (de forma idempotente) la gobernanza de la rama `main` en los repositorios
    del ecosistema, usando exclusivamente la API REST de GitHub a travÃ©s de `gh`.

.DESCRIPTION
    Reglas aplicadas a `main`:

      1. Pull Request obligatorio antes del merge.
      2. `acamposve` es el UNICO actor autorizado a saltarse las reglas (bypass_mode: always).
         No se concede bypass a OrganizationAdmin, Team, DeployKey ni a ningun otro actor.
      3. Bloqueo de force push (non_fast_forward) y de borrado de la rama (deletion).

    Se usa la API de *repository rulesets* y no la API de *branch protection* clasica porque
    solo los rulesets permiten nombrar a un usuario concreto como unico bypass. La proteccion
    clasica con `enforce_admins: false` habilitaria a TODOS los administradores, no solo a uno.

    El script es idempotente: si el ruleset ya existe (mismo nombre), lo actualiza en lugar de
    crear un duplicado.

.PARAMETER Owner
    Propietario de los repositorios. Por defecto `acamposve`.

.PARAMETER Repositories
    Repositorios a los que aplicar la gobernanza.

.PARAMETER BypassLogin
    Login del unico usuario autorizado a saltarse las reglas.

.PARAMETER DryRun
    Muestra el JSON que se enviaria sin llamar a la API.

.EXAMPLE
    .\scripts\github\apply-main-governance.ps1 -DryRun

.EXAMPLE
    .\scripts\github\apply-main-governance.ps1
#>
[CmdletBinding()]
param(
    [string]   $Owner        = 'acamposve',
    [string[]] $Repositories = @('enterprisecore', 'bplaboralnet'),
    [string]   $BypassLogin  = 'acamposve',
    [string]   $RulesetName  = 'protect-main',
    [switch]   $DryRun
)

$ErrorActionPreference = 'Stop'

function Invoke-Gh {
    param(
        [Parameter(Mandatory)][string[]] $Arguments,
        [string] $InputJson
    )

    if ($InputJson) {
        return $InputJson | & gh @Arguments
    }
    return & gh @Arguments
}

function Get-GhJson {
    param([Parameter(Mandatory)][string[]] $Arguments)

    $raw = & gh @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "gh $($Arguments -join ' ') fallo con codigo $LASTEXITCODE"
    }
    return ($raw | ConvertFrom-Json)
}

# ---------------------------------------------------------------------------------------
# Resolver el id numerico del usuario de bypass.
#
# Los rulesets identifican al actor por `actor_id` numerico, no por login. Un id incorrecto
# hace que el bypass se conceda a nadie (o a otra cuenta), asi que se resuelve contra la API
# y se aborta si no coincide exactamente con el login esperado.
# ---------------------------------------------------------------------------------------
Write-Host "Resolviendo el id de '$BypassLogin'..." -ForegroundColor Cyan
$bypassUser = Get-GhJson -Arguments @('api', "users/$BypassLogin")
if ($bypassUser.login -ne $BypassLogin) {
    throw "El login devuelto por la API ('$($bypassUser.login)') no coincide con '$BypassLogin'."
}
$bypassActorId = [int64]$bypassUser.id
Write-Host "  id = $bypassActorId" -ForegroundColor DarkGray

# ---------------------------------------------------------------------------------------
# Cuerpo del ruleset.
#
# required_approving_review_count = 0 es deliberado: GitHub no permite aprobar el propio PR,
# asi que exigir 1 aprobacion dejaria al unico mantenedor sin poder mergear nunca. El PR
# sigue siendo OBLIGATORIO (es lo que pide la gobernanza) y la puerta real de calidad es la
# revision del diff: hoy los checks de CI NO son obligatorios en el ruleset.
#
# ESTADO REAL, no el deseado: este ruleset NO declara `required_status_checks`. Consecuencia
# concreta: `main` acepta un merge con el CI en rojo, y la unica puerta es el PR + la revision
# del diff. No se declaran aqui para no bloquear el arranque del pipeline, y porque un required
# check que nunca reporta deja el PR en "Expected â€” waiting for status to be reported" para
# siempre.
#
# COMO EXIGIRLOS CUANDO SE DECIDA (cambio deliberado, revisado en PR): anadir al array `rules`
# este objeto, con el `context` EXACTAMENTE igual al `name` del job de .github/workflows/ci.yml
# (hoy: `build & test`) y `integration_id` = 15368, el id global de la app de GitHub Actions, que
# ata el check a la app que lo emite y no a cualquier cosa que publique ese nombre:
#
#     [ordered]@{
#         type       = 'required_status_checks'
#         parameters = [ordered]@{
#             strict_required_status_checks_policy = $false
#             required_status_checks               = @(
#                 [ordered]@{ context = 'build & test'; integration_id = 15368 }
#             )
#         }
#     }
#
# Despues: .\scripts\github\verify-main-governance.ps1 y comprobar que el PR pendiente pasa de
# "Expected" a verde. Si el job se renombra, el check obligatorio deja de reportar y bloquea
# todos los PR: los dos nombres van juntos.
#
# Si en el futuro se incorpora un segundo revisor con acceso de escritura: subir
# required_approving_review_count a 1 (ver docs/governance/branching-and-pr-flow.md).
#
# require_last_push_approval = false por el mismo motivo (el ultimo push siempre es del autor).
# ---------------------------------------------------------------------------------------
$rulesetBody = [ordered]@{
    name        = $RulesetName
    target      = 'branch'
    enforcement = 'active'
    conditions  = [ordered]@{
        ref_name = [ordered]@{
            include = @('~DEFAULT_BRANCH')
            exclude = @()
        }
    }
    bypass_actors = @(
        [ordered]@{
            actor_id    = $bypassActorId
            actor_type  = 'User'
            bypass_mode = 'always'
        }
    )
    rules = @(
        [ordered]@{ type = 'deletion' }
        [ordered]@{ type = 'non_fast_forward' }
        [ordered]@{
            type       = 'pull_request'
            parameters = [ordered]@{
                required_approving_review_count     = 0
                dismiss_stale_reviews_on_push       = $true
                require_code_owner_review           = $false
                require_last_push_approval          = $false
                required_review_thread_resolution   = $true
                # allowed_merge_methods se omite a proposito: se aceptan merge, squash y rebase.
            }
        }
    )
}

$rulesetJson = $rulesetBody | ConvertTo-Json -Depth 12

foreach ($repo in $Repositories) {
    Write-Host ""
    Write-Host "=== $Owner/$repo ===" -ForegroundColor Yellow

    $repoInfo = Get-GhJson -Arguments @('repo', 'view', "$Owner/$repo", '--json', 'name,defaultBranchRef,isEmpty')
    if ($repoInfo.isEmpty) {
        # Sin commits no existe la rama main y la API responde 404 "Branch not found".
        Write-Warning "  '$Owner/$repo' esta vacio: primero hay que crear el commit inicial en 'main'. Se omite."
        continue
    }
    if ($repoInfo.defaultBranchRef.name -ne 'main') {
        throw "  La rama por defecto de '$Owner/$repo' es '$($repoInfo.defaultBranchRef.name)', se esperaba 'main'."
    }

    if ($DryRun) {
        Write-Host "  [DryRun] PUT /repos/$Owner/$repo/rulesets (cuerpo abajo)" -ForegroundColor DarkGray
        Write-Host $rulesetJson -ForegroundColor DarkGray
        continue
    }

    # Se filtra en PowerShell y no con `jq` a proposito: pasar una expresion jq con comillas
    # embebidas a traves de `gh` desde PowerShell 5.1 pierde las comillas y jq interpreta el
    # nombre del ruleset como una resta de funciones ("function not defined: main/0").
    $existingJson = & gh api "repos/$Owner/$repo/rulesets" 2>$null
    if ($LASTEXITCODE -ne 0) { throw "  No se pudieron listar los rulesets de '$Owner/$repo'." }

    $existing = $null
    if (-not [string]::IsNullOrWhiteSpace($existingJson)) {
        $existing = @($existingJson | ConvertFrom-Json) |
            Where-Object { $_.name -eq $RulesetName } |
            Select-Object -First 1
    }

    if (-not $existing) {
        Write-Host "  Creando ruleset '$RulesetName'..." -ForegroundColor Green
        $created = Invoke-Gh -Arguments @('api', '--method', 'POST', "repos/$Owner/$repo/rulesets", '--input', '-') -InputJson $rulesetJson
        if ($LASTEXITCODE -ne 0) { throw "  Fallo la creacion del ruleset en '$repo'." }
        Write-Host "  Creado: $(($created | ConvertFrom-Json).id)" -ForegroundColor Green
    }
    else {
        $rulesetId = $existing.id
        Write-Host "  Actualizando ruleset '$RulesetName' (id $rulesetId)..." -ForegroundColor Green
        $updated = Invoke-Gh -Arguments @('api', '--method', 'PUT', "repos/$Owner/$repo/rulesets/$rulesetId", '--input', '-') -InputJson $rulesetJson
        if ($LASTEXITCODE -ne 0) { throw "  Fallo la actualizacion del ruleset en '$repo'." }
        Write-Host "  Actualizado: $(($updated | ConvertFrom-Json).id)" -ForegroundColor Green
    }
}

Write-Host ""
Write-Host "Gobernanza aplicada. Verifica con: .\scripts\github\verify-main-governance.ps1" -ForegroundColor Cyan
