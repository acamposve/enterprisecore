# Base de datos — Enterprise Core (`core`)

Este directorio contiene **solo el dominio Enterprise Core** (`core`) sobre el proyecto Supabase
**compartido y ya existente**. No crea proyecto, no toca `app` ni `platform`, y no depende de
ellos: cero FKs cruzadas, cero funciones compartidas.

```
database/
  README.md                         <- este documento
  enterprisecore/
    migrations/
      0001_core_schema_and_roles.sql
      0002_core_context.sql
      0003_core_tenancy_tables.sql
      0004_core_membership.sql
      0005_core_entitlement.sql
      0006_core_audit.sql
      0007_core_security_helpers.sql
      0008_core_rls_policies.sql
      0009_core_grants.sql
      0010_core_storage_policies.sql
    verification/
      01_verify_structure.sql       <- estructura + privilegios (asserts, aborta si falla)
      02_verify_null_context.sql    <- contexto NULL: 0 filas, escrituras 42501
      03_verify_tenant_isolation.sql<- aislamiento real A vs B con fixtures y rollback
      04_verify_migration_history.sql <- estado real del historial compartido
```

**El conjunto aplicable es exactamente el listado anterior.** Si en `migrations/` aparece cualquier
otro archivo, no forma parte de esta entrega: el pipeline debe aplicar solo esta lista blanca (y
fallar si encuentra un `.sql` que no esté en ella) antes de ejecutar nada. Dos conjuntos de
migraciones contradictorios en la misma carpeta producen un esquema a medias que ninguna de las dos
partes puede razonar.

---

## 1. Propiedad de las migraciones (riesgo real, léelo antes de desplegar)

**Hecho:** la CLI de Supabase mantiene **un único historial por proyecto**, la tabla
`supabase_migrations.schema_migrations`. No es por carpeta, ni por repositorio, ni por esquema.

Consecuencias cuando dos repositorios (`convenciones` y `enterprise-platform`) aplican
migraciones al mismo proyecto:

| Problema | Cómo se manifiesta |
|---|---|
| Historial ajeno | Cada repo ve versiones que no generó. `supabase db push` avisa de *"found local migration files to be inserted before the last migration on remote database"* o intenta reaplicar lo ya aplicado. |
| Colisión de versión | Dos `migration new` en el mismo rango de tiempo producen versiones que chocan en la PK del historial. |
| Orden indefinido | Versiones con prefijos distintos (p. ej. `0001` vs `20260101000000`) ordenan lexicográficamente de forma sorprendente. |
| Reparación global | `supabase migration repair`, `db reset` y `db push --include-all` actúan sobre **todo** el historial: un error toca al otro dominio. |

### Solución recomendada

**`enterprisecore` es el orquestador único de releases de base de datos.** Un solo pipeline, en
orden, aplica:

1. las migraciones del producto (`convenciones`, esquemas `app`/`platform`),
2. las migraciones del dominio Core (`core`, este directorio),

con el mismo conjunto de credenciales de despliegue, en una sola ejecución registrada, y aplicando
cada archivo con `psql` (orden determinista por nombre). El historial de la CLI deja de ser la
fuente de verdad: la fuente de verdad es el pipeline + `04_verify_migration_history.sql`.

Las migraciones de producto se incorporan con **prefijo de esquema** en el nombre
(`20260115000100_convenciones_<lo que sea>.sql`) para que el reparto de responsabilidad sea visible
en el listado del historial.

### Alternativas evaluadas

| Alternativa | Ventaja | Compromiso |
|---|---|---|
| **A. Dos proyectos Supabase separados** | Aislamiento máximo; imposible que un repo rompa al otro. | Se pierde la transacción cruzada entre dominios, se duplican backups/observabilidad/costes y hay que mantener dos juegos de credenciales. Descartada por ahora: no hay FKs cruzadas, pero sí necesidad de una sola sesión/identidad para ambos dominios. |
| **B. Un ledger propio por dominio** (`core.schema_migration`) y `psql` como único mecanismo | Cada dominio se gobierna solo; el historial compartido deja de importar. | Dos fuentes de verdad si alguien sigue usando la CLI; `supabase db push` queda prohibido por convención. Es la solución a adoptar si el orquestador único no es viable organizativamente. |
| **C. Rangos de versión disjuntos** en el historial compartido (`1…` producto, `2…` core) | Barato; sigue usando la CLI. | Depende de disciplina y de que nadie use el timestamp automático de `migration new`. No protege de `db reset`/`repair`. |
| **D. `supabase migration repair` a mano en cada release** | Ninguna. | Rechazada: es una operación destructiva a un error de tecleo y no deja rastro de intención. |

---

## 2. Cómo aplicar

Secrets **nunca** en el repositorio: solo variables de entorno.

### 2.1 Conexión

```powershell
# El host/rol/puerto salen de tu gestor de secretos, no de este documento.
# Para MIGRACIONES usa el puerto de sesión (5432), NO el de transaction pooling (6543):
# el DDL y los ALTER ... OWNER no toleran el reparto de sesión.
$env:PGHOST   = "<host-del-pooler-o-directo>"
$env:PGPORT   = "5432"
$env:PGDATABASE = "postgres"
$env:PGUSER   = "postgres.<project-ref>"
$env:PGSSLMODE = "require"
$env:PGPASSWORD = (Get-Content "<ruta-fuera-del-repo>\pgpass.txt")   # o tu mecanismo habitual
```

### 2.2 Aplicar en orden

```powershell
# Un archivo por transacción (-1). Si un archivo falla, ese archivo se revierte y el pipeline para:
# nunca queda un estado intermedio dentro de una migración.
Get-ChildItem .\database\enterprisecore\migrations\*.sql |
    Sort-Object Name |
    ForEach-Object {
        Write-Host ">> $($_.Name)"
        psql -v ON_ERROR_STOP=1 -1 --echo-errors -f $_.FullName
        if ($LASTEXITCODE -ne 0) { throw "migration failed: $($_.Name)" }
    }
```

`0001` concede `core_migrator`/`core_runtime` a `postgres`, así que no hace falta nada más para
que el resto funcione con la identidad de despliegue. Si prefieres ejecutar **como** el rol
migrador:

```powershell
$env:PGOPTIONS = "-c role=core_migrator"
```

`0010` (storage) **debe** ejecutarse con la identidad propietaria de `storage.objects`
(`postgres`/`supabase_admin`); si se intenta con `core_migrator` aborta con un mensaje explícito
en lugar de fallar a medias.

### 2.3 Alternativa con la CLI (solo si el orquestador decide usarla)

La CLI espera nombres `<14 dígitos>_<nombre>.sql` en `supabase/migrations`. Los archivos de este
directorio usan `0001…0010` a propósito (orden explícito y legible). Si se aplican con
`supabase db push`, hay que copiarlos/renombrarlos en tiempo de release a
`20260115000001_core_0001_schema_and_roles.sql`, etc. **El esquema de timestamps se decide una vez**
y no se cambia: cada renombrado futuro crea entradas nuevas en el historial compartido.

```powershell
supabase migration list --linked      # estado real, siempre antes de un release
```

### 2.4 Verificación

```powershell
psql -v ON_ERROR_STOP=1 -f .\database\enterprisecore\verification\01_verify_structure.sql
psql -v ON_ERROR_STOP=1 -f .\database\enterprisecore\verification\02_verify_null_context.sql
psql -v ON_ERROR_STOP=1 -f .\database\enterprisecore\verification\03_verify_tenant_isolation.sql
psql -v ON_ERROR_STOP=1 -f .\database\enterprisecore\verification\04_verify_migration_history.sql
```

`01` termina con `ALL ASSERTIONS PASSED` o aborta indicando la invariante rota. `02` y `03` abren
una transacción, montan el escenario y hacen `rollback`: no dejan datos.

---

## 3. Contrato de contexto (obligatorio)

El tenant **no** se guarda en la sesión. Se escribe en `request.jwt.claims` con `SET LOCAL`
(is_local = true) dentro de una transacción explícita, porque el proyecto se alcanza a través de
un pooler en modo *transaction*: un `SET` de sesión sobrevive a la transacción y se lo lleva el
siguiente usuario que caiga en el mismo backend.

```sql
begin;
select set_config('request.jwt.claims', jsonb_build_object(
    'sub',                      '<uuid del usuario>',       -- Supabase Auth
    'role',                     'authenticated',
    'core_customer_account_id', '<uuid de la cuenta>',
    'core_tenant_id',           '<uuid del tenant>',
    'core_organization_id',     '<uuid de la organización>' -- opcional
)::text, true);
-- ... sentencias ...
commit;
```

Prohibido (y `01` falla si detecta la versión persistente de cualquiera de estas formas):
`SET request.jwt.claims = ...`, `set_config('core.tenant_id', ..., false)`,
`ALTER ROLE|DATABASE ... SET ...`, una tabla de "tenant actual por conexión", o cualquier opción de
cadena de conexión que prefigure el claim.

Si falta contexto, las políticas devuelven **cero filas** y rechazan toda escritura con `42501`
(NULL no es TRUE). Para operaciones sensibles, `select core.assert_context();` convierte la
ausencia de contexto en un error explícito.

---

## 4. Storage

Bucket `core-documents`, **privado**, ruta `tenant/<tenant_uuid>/...`. Las cuatro políticas sobre
`storage.objects` comparan el segundo segmento de la ruta con `core.current_tenant_id()` y repiten
la comprobación en `WITH CHECK` (si no, un UPDATE podría mover el objeto al prefijo de otro tenant).

Límite honesto: el prefijo **solo** aísla si la política es la única vía de acceso. No lo es
cuando se usa `service_role` (hace bypass de RLS), ni cuando se sirve una URL firmada ya emitida
(la firma *es* la autorización), ni con un bucket público. Por eso: bucket privado (verificado),
`service_role` nunca en cliente, y las URLs firmadas las emite el runtime **después** de comprobar
que la ruta empieza por `tenant/<core.current_tenant_id()>/`, con vida corta.

---

## 5. Rollback y forward-fix

**Regla:** un archivo aplicado no se edita nunca. El rollback normal es una migración nueva
(`0011_core_fix_<algo>.sql`) que corrige, y que se puede revisar y revertir como cualquier otra.

Retirada completa (`drop`), válida **solo** mientras `core` no contenga datos de producción:

```sql
begin;
-- 1) Las políticas de storage las elimina quien puede administrar storage.objects (postgres).
drop policy if exists core_documents_select on storage.objects;
drop policy if exists core_documents_insert on storage.objects;
drop policy if exists core_documents_update on storage.objects;
drop policy if exists core_documents_delete on storage.objects;
-- 2) El esquema y todo lo que cuelga de él (tablas, funciones, triggers, índices, secuencias).
drop schema if exists core cascade;
-- 3) Los roles, una vez que no poseen nada.
reassign owned by core_migrator to postgres;   -- no-op si el paso 2 lo dejó sin objetos
drop role if exists core_runtime;
drop role if exists core_migrator;
commit;
```

Si `drop role` se queja de dependencias, `reassign owned by` sobre el objeto concreto es la salida;
nunca `drop owned by` a ciegas en un proyecto compartido.

Borrado de una entrada del historial compartido: **no se hace**. Se corrige hacia delante.

---

## 6. Por qué aquí no hay `supabase/config.toml`

`config.toml` describe **un proyecto local**: `project_id`, puertos, `[api] schemas`, `[db.seed]`,
etc. Es un archivo por proyecto, no por dominio, y ya existe en
`convenciones/supabase/config.toml` para este mismo proyecto Supabase. Duplicarlo aquí crearía dos
verdades sobre el mismo proyecto: dos `db.migrations.schema_paths` distintos, dos listas de
esquemas expuestos y dos seeds, y `supabase start`/`db reset` ejecutados desde esta carpeta
recrearían el proyecto local **sin** las migraciones de Convenciones.

Consecuencia operativa: si en algún momento se necesita `[api] schemas = ["app","platform","core"]`,
ese cambio se hace **en el `config.toml` de `convenciones`**, que es el único del proyecto, y se
revisa con quien lo posee. En este repositorio la base de datos se entrega como SQL versionado y
scripts de verificación, no como un proyecto CLI.

---

## 7. Lo que este entorno no pudo verificar

Los archivos se escribieron sin conexión a base de datos: **no se ejecutaron**. Lo que hay que
comprobar en el proyecto real, con los comandos de §2.4:

- que las 10 migraciones aplican en orden sin error (`01` lo confirma estructuralmente);
- que `anon`/`authenticated` no tienen USAGE ni privilegios en `core` (assert A9);
- que `core_runtime` no tiene `CREATE` en el esquema, ni `TRUNCATE/REFERENCES/TRIGGER`, ni DELETE
  fuera de `core.membership`, ni `BYPASSRLS`, ni pertenencia a `core_migrator` (asserts A1–A8);
- que el comportamiento con contexto NULL es el descrito (script `02`);
- que el aislamiento A/B se sostiene y que la revocación de entitlement es terminal (script `03`);
- que el estado real del historial compartido coincide con lo previsto (script `04` +
  `supabase migration list --linked`).
