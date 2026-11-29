# Flujo de ramas y Pull Requests

## Regla vigente en `main`

| Regla | Estado |
| --- | --- |
| Pull Request obligatorio antes del merge | SÃ­ |
| Force push a `main` | Bloqueado (`non_fast_forward`) |
| Borrado de `main` | Bloqueado (`deletion`) |
| Ãšnico actor con bypass | `acamposve` (id 15880483), `bypass_mode: always` |
| Bypass para OrganizationAdmin / Team / Integration / DeployKey | No concedido |
| Aprobaciones requeridas | 0 (ver justificaciÃ³n) |

### Por quÃ© 0 aprobaciones

GitHub **no permite aprobar el propio Pull Request**. Con un Ãºnico mantenedor humano, exigir 1
aprobaciÃ³n dejarÃ­a el repositorio sin capacidad de mergear: todo PR quedarÃ­a bloqueado de forma
permanente, y el Ãºnico camino serÃ­a usar el bypass para desactivar la propia regla, lo que es peor
que no tenerla.

El PR sigue siendo **obligatorio**: no se puede escribir en `main` sin pasar por un Pull Request, y
el ruleset impide el borrado y el force push.

### Los checks de CI NO son obligatorios (estado real)

El ruleset **no declara `required_status_checks`**. Consecuencia concreta y comprobable: `main`
acepta un merge con el CI en rojo. La puerta de calidad de este repositorio es **la revisiÃ³n del
diff en el PR**, no el resultado del pipeline; el pipeline informa, no bloquea.

No se declaran obligatorios todavÃ­a para no bloquear el arranque (un required check que nunca
reporta deja el PR en *"Expected â€” waiting for status to be reported"* para siempre). Cuando se
decida exigirlos, el cambio es este y se revisa como cualquier otro (afecta a
`apply-main-governance.ps1`):

```powershell
# En el array `rules` del cuerpo del ruleset: el `context` debe ser EXACTAMENTE el `name` del job
# de .github/workflows/ci.yml (hoy "build & test") e `integration_id` = 15368 es el id global de la
# app de GitHub Actions, que ata el check a la app que lo emite.
$rulesRequiredChecks = [ordered]@{
    type       = 'required_status_checks'
    parameters = [ordered]@{
        strict_required_status_checks_policy = $false
        required_status_checks               = @(
            [ordered]@{ context = 'build & test'; integration_id = 15368 }
        )
    }
}
```

Si el job se renombra, el check obligatorio deja de reportar y bloquea todos los PR: los dos
nombres (`name:` del workflow y `context`) van juntos.

Cuando exista un segundo revisor con acceso de escritura, cambiar ademÃ¡s a:

```powershell
# ver apply-main-governance.ps1: required_approving_review_count
$body.rules[2].parameters.required_approving_review_count = 1
```

## Ciclo de trabajo

```powershell
# 1. Partir siempre de main actualizado
git switch main
git pull --ff-only

# 2. Rama descriptiva por tarea (nunca trabajar sobre main)
git switch -c feat/<alcance-corto>

# 3. Trabajar, commitear en pasos pequenos y verificables
git add -A
git commit -m "feat(<modulo>): <que cambia y por que>"

# 4. Publicar la rama
git push -u origin HEAD

# 5. Abrir el PR contra main
gh pr create --base main --fill

# 6. Revisar el diff y los checks
gh pr checks --watch
gh pr view --web

# 7. Mergear SOLO mediante PR (el ruleset lo exige)
gh pr merge --squash --delete-branch
```

## ConvenciÃ³n de nombres de rama

| Prefijo | Uso |
| --- | --- |
| `feat/` | funcionalidad nueva |
| `fix/` | correcciÃ³n de defecto |
| `chore/` | andamiaje, dependencias, tooling |
| `docs/` | documentaciÃ³n |
| `db/` | migraciones y cambios de base de datos |
| `ci/` | pipelines y automatizaciÃ³n |

## Bootstrap de un repositorio nuevo (excepciÃ³n documentada)

Un repositorio vacÃ­o no tiene rama `main`, y la API de GitHub devuelve `404 Branch not found` al
intentar protegerla. Por tanto el **primer** commit de cada repositorio se publica directamente en
`main`, y **solo ese**, antes de aplicar el ruleset:

```powershell
git init -b main
git add README.md .gitignore
git commit -m "chore: bootstrap repository skeleton"
git remote add origin https://github.com/acamposve/<repo>.git
git push -u origin main

# ahora que main existe, aplicar la gobernanza
.\scripts\github\apply-main-governance.ps1
.\scripts\github\verify-main-governance.ps1
```

A partir de ese momento, todo el contenido entra por PR.
