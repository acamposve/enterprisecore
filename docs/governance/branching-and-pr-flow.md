# Flujo de ramas y Pull Requests

## Regla vigente en `main`

| Regla | Estado |
| --- | --- |
| Pull Request obligatorio antes del merge | Sí |
| Force push a `main` | Bloqueado (`non_fast_forward`) |
| Borrado de `main` | Bloqueado (`deletion`) |
| Único actor con bypass | `acamposve` (id 15880483), `bypass_mode: always` |
| Bypass para OrganizationAdmin / Team / Integration / DeployKey | No concedido |
| Aprobaciones requeridas | 0 (ver justificación) |

### Por qué 0 aprobaciones

GitHub **no permite aprobar el propio Pull Request**. Con un único mantenedor humano, exigir 1
aprobación dejaría el repositorio sin capacidad de mergear: todo PR quedaría bloqueado de forma
permanente, y el único camino sería usar el bypass para desactivar la propia regla, lo que es peor
que no tenerla.

El PR sigue siendo **obligatorio**: no se puede escribir en `main` sin pasar por un Pull Request, y
el ruleset impide el borrado y el force push. La puerta de calidad real son los checks de CI y la
revisión del diff en el PR.

Cuando exista un segundo revisor con acceso de escritura, cambiar a:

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

## Convención de nombres de rama

| Prefijo | Uso |
| --- | --- |
| `feat/` | funcionalidad nueva |
| `fix/` | corrección de defecto |
| `chore/` | andamiaje, dependencias, tooling |
| `docs/` | documentación |
| `db/` | migraciones y cambios de base de datos |
| `ci/` | pipelines y automatización |

## Bootstrap de un repositorio nuevo (excepción documentada)

Un repositorio vacío no tiene rama `main`, y la API de GitHub devuelve `404 Branch not found` al
intentar protegerla. Por tanto el **primer** commit de cada repositorio se publica directamente en
`main`, y **solo ese**, antes de aplicar el ruleset:

```powershell
git init -b main
git add README.md .gitignore
git commit -m "chore: bootstrap repository skeleton"
git remote add origin https://github.com/acamposve/<repo>.git
git push -u origin main

# ahora que main existe, aplicar la gobernanza
pwsh ./scripts/github/apply-main-governance.ps1
pwsh ./scripts/github/verify-main-governance.ps1
```

A partir de ese momento, todo el contenido entra por PR.
