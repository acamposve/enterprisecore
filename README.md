# Enterprise Core + Portal

Núcleo empresarial multi-tenant del ecosistema: identidad, membresía, jerarquía de clientes y
**entitlements con revocación estricta**. Repositorio de trabajo:
`https://github.com/acamposve/enterprisecore`

Independiente de **Convenciones**: no comparte su dominio ni acopla sus esquemas de base de datos.

## Modelo (decisiones cerradas)

```
CustomerAccount  (cliente comercial)
   └── Tenant                    (1..*)
          └── Organization       (1..*  empresa / sucursal / unidad operativa)
```

Tres conceptos que **no se mezclan**:

| Concepto | Dónde vive | Qué responde |
| --- | --- | --- |
| **Identidad** | Supabase Auth (emisor OIDC) + espejo `core.identity_subject` | ¿Quién es el sujeto? |
| **Entitlement** | `core.entitlement` | ¿Qué contrató la cuenta/tenant y sigue vigente? |
| **Autorización local** | `core.membership` | ¿Qué puede hacer ese sujeto en ese ámbito? |

El Core **no** almacena contraseñas, hashes ni tokens.

## Revocación estricta y *fail-closed*

Una decisión se **deniega por defecto** cuando: el entitlement no existe, está revocado o fuera de
vigencia; el tenant/organización no pertenece a la cuenta; no hay membresía en el ámbito; el sujeto
está inactivo; la versión de entitlement no coincide con la cacheada; o **el Core no está
disponible**.

- Caché de decisión acotada: `min(CacheMaxAgeSeconds del servidor, MaxTtlSeconds)`; por defecto
  **15 s**, techo duro 60 s (si la configuración pide más, se recorta y se registra *warning*).
- Capacidades de **alto riesgo**: `CacheMaxAgeSeconds = 0`, sin caché.
- Revocar es **terminal**: el trigger de `0005` congela la fila revocada; renovar exige una nueva
  concesión.

## Estructura

```
src/EnterpriseCore.Domain/                 Modelo y reglas (sin framework)
src/EnterpriseCore.Application/            Puertos, casos de uso, política de caché
src/EnterpriseCore.Infrastructure.Postgres/ Npgsql y contexto de tenant por transacción
src/EnterpriseCore.Api/                    Minimal API (/v1/decisions, /v1/tenants, /v1/entitlements/{id}/revoke)
src/EnterpriseCore.Migrator/               Aplicador de migraciones (advisory lock, ledger)
database/enterprisecore/migrations/        DDL del esquema `core` (autoridad única)
database/enterprisecore/verification/      Assertions de estructura, contexto NULL y aislamiento
database/README.md                         Propiedad de migraciones y comandos del operador
architecture/                              Análisis y arquitectura previa
docs/governance/                           Flujo de ramas y PR
scripts/github/                            Aplicación y verificación del ruleset de `main`
```

## Contexto de tenant seguro con *connection pooling*

Con PgBouncer en modo *transaction pooling*, un `SET` de sesión se filtra entre clientes. El Core
usa `set_config(..., true)` —equivalente a `SET LOCAL`— **dentro de una transacción explícita**, de
modo que el contexto muere en `COMMIT`/`ROLLBACK`. Los valores viajan como claims
(`request.jwt.claims`), que es el mismo contrato que ya usa el esquema autorizado.

## Base de datos

Proyecto Supabase **compartido** con Convenciones, con aislamiento estricto:

- esquema propio `core`; nunca `app` ni `platform`;
- roles separados `core_migrator` (DDL) y `core_runtime` (runtime de menor privilegio);
- RLS en todas las tablas, con políticas **restrictivas** adicionales;
- storage aislado por prefijo `tenant/<tenant_id>/`.

Ver [database/README.md](database/README.md) para la advertencia sobre el historial de migraciones
compartido y los comandos exactos.

## Verificación

```powershell
dotnet build EnterpriseCore.slnx -warnaserror
dotnet test  EnterpriseCore.slnx
```

## Gobernanza

`main` protegida con Pull Request obligatorio, force push y borrado bloqueados, y `acamposve` como
único actor con bypass. Ver [docs/governance/branching-and-pr-flow.md](docs/governance/branching-and-pr-flow.md).

## Fuera de alcance de esta entrega

Portal web (React + Vite + TS + MUI), IA (permanece **deshabilitada** para datos reales hasta
aprobación explícita del dueño), y cualquier regla de negocio de BPlaboral.
