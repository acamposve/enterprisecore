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
      0011_core_migration_ledger.sql   <- crea core.schema_migrations (ledger del migrador)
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

### 2.2 Un único mecanismo de release, dos aplicadores

El DDL versionado es **uno solo**: los archivos de `migrations/`, en orden de nombre, cada uno en su
transacción. Lo que cambia es quién los aplica, y hay exactamente dos caminos equivalentes:

| Camino | Cuándo | Qué añade |
| --- | --- | --- |
| **`EnterpriseCore.Migrator` (oficial)** | Releases ordinarios y reejecuciones | Advisory lock de sesión, una transacción por script, checksum SHA-256 de cada archivo y registro en `core.schema_migrations`. Se niega a modificar un script ya aplicado con otro contenido. |
| **Bucle `psql` (alternativa manual equivalente)** | Arranque de una base vacía y recuperación | Aplica exactamente el mismo DDL, en el mismo orden, con `-1` (una transacción por archivo). **No escribe el ledger**: el ledger es del migrador, no del bucle. |

```powershell
# Camino oficial. La cadena de conexión NUNCA va en el repositorio ni en la línea de comandos:
# se lee de la variable de entorno (o de EnterpriseCore:MigrationConnectionString en appsettings).
$env:EnterpriseCore__MigrationConnectionString = "<cadena-de-conexion-del-gestor-de-secretos>"
dotnet run --project .\src\EnterpriseCore.Migrator\EnterpriseCore.Migrator.csproj -- `
    --migrations .\database\enterprisecore\migrations
```

```powershell
# Alternativa manual equivalente (mismo DDL, mismo orden, una transacción por archivo)
Get-ChildItem .\database\enterprisecore\migrations\*.sql |
    Sort-Object Name |
    ForEach-Object {
        Write-Host ">> $($_.Name)"
        psql -v ON_ERROR_STOP=1 -1 --echo-errors -f $_.FullName
        if ($LASTEXITCODE -ne 0) { throw "migration failed: $($_.Name)" }
    }
```

#### El ledger lo crea `0011`, no el migrador

`core.schema_migrations` es DDL versionado (`0011_core_migration_ledger.sql`), con propietario
`core_migrator`, RLS activa y **sin ninguna política**: solo el propietario (o un superusuario) lo
lee y lo escribe. No tiene dimensión de tenant — no hay `customer_account_id`, ni `tenant_id`, ni
`organization_id` — porque se usa durante un release, en una sesión que no lleva claims JWT.

Que lo cree una migración y no el runner es deliberado: cuando lo creaba el runner nacía **antes**
de 0001 (con lo que `core_migrator` aún no existía y el traspaso de propiedad condicional se
saltaba, dejando la tabla a nombre del rol de despliegue), y el bucle de 0008 le activaba RLS con
una política restrictiva y ninguna permisiva, de modo que el migrador podía leer su historial solo
como propietario. Las dos cosas rompían la cadena de release y `verification/01`. Ahora:

- el migrador **no crea** la tabla: si no existe, se detiene con un mensaje que dice qué aplicar;
- `verification/01` exige que el ledger exista, sea de `core_migrator`, tenga RLS activa, **cero**
  políticas y ningún privilegio para `core_runtime` (assert A14b);
- reaplicar `0011` **repara** un ledger heredado del runner antiguo: `create table if not exists`
  conserva las filas y el `alter ... owner` corrige el propietario.

**Arranque de una base vacía (una sola vez).** El migrador no puede aplicar la migración que crea
su propio ledger, así que el primer release de un proyecto vacío se hace con el bucle `psql`
(0001→0011); a partir de ahí la vía oficial es el migrador. La primera ejecución del migrador
sobre una base arrancada así encuentra el ledger vacío y vuelve a aplicar los scripts una vez:
todos son reejecutables a propósito (`create ... if not exists`, `create or replace`,
`drop policy if exists`, reseteo de privilegios en 0009), de modo que converge al mismo estado y
queda registrado. No se ha podido ejecutar contra una base real (ver §7), así que ese arranque hay
que confirmarlo en el proyecto.

**Identidad.** El ledger no tiene políticas, así que la conexión del release debe ser **propietaria
de la tabla** (`core_migrator`) o **superusuario**; cualquier otro rol vería el historial como vacío
y reaplicaría todas las migraciones, por eso el migrador comprueba esa condición antes de leer y
aborta con un mensaje explícito. `0001` concede ambas membresías a `postgres`, que es la identidad
que asume este documento.

Dos matices reales de esa identidad:

- el **conjunto completo** (0001→0011) necesita un rol que pueda crear y alterar roles (`0001` crea
  `core_migrator`/`core_runtime` y ajusta sus atributos), es decir `postgres` superusuario o un rol
  con `CREATEROLE`. `PGOPTIONS="-c role=core_migrator"` **no** sirve para el conjunto completo;
  sirve para las ejecuciones del migrador sobre una base ya aprovisionada, donde solo se aplican
  scripts nuevos que no tocan roles;
- `0010` (storage) **debe** ejecutarse con la identidad propietaria de `storage.objects`
  (`postgres`/`supabase_admin`); si se intenta con `core_migrator` aborta con un mensaje explícito
  en lugar de fallar a medias.

En la práctica: el release se ejecuta como `postgres` (superusuario) y con eso se cumplen las tres
condiciones a la vez.

### 2.3 Alternativa con la CLI (solo si el orquestador decide usarla)

La CLI espera nombres `<14 dígitos>_<nombre>.sql` en `supabase/migrations`. Los archivos de este
directorio usan `0001…0011` a propósito (orden explícito y legible). Si se aplican con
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
una transacción, montan el escenario y hacen `rollback`: no dejan datos. `02` y `03` cambian de rol
con `SET LOCAL ROLE` porque las funciones `SECURITY DEFINER` de entitlement solo las puede llamar su
propietario (`core_migrator`): la prueba negativa del privilegio y la del comportamiento son
assertions separadas.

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

### Límite declarado: con un JWT de Supabase estas políticas no se satisfacen

`core.current_tenant_id()` lee `request.jwt.claims ->> 'core_tenant_id'`, una claim que **añade el
Core en servidor** después de autorizar al sujeto para ese ámbito (0002). Supabase Auth **no firma**
esa claim: un access token suyo lleva `sub`, `role`, `exp`, `aud` y nada llamado `core_tenant_id`. En
consecuencia:

- una petición a la **Storage API con un JWT de Supabase** no tiene claim de tenant → los predicados
  evalúan a NULL → **no ve ningún objeto**. Es fail-closed y es correcto, pero también significa que
  **hoy esa no es una ruta de acceso funcional**;
- las políticas solo son evaluables cuando el contexto lo inyecta el Core (o una Edge Function con
  rol privilegiado, que pueda fijar la GUC en la conexión);
- la rama `core_runtime` que figuraba en 0010 **se eliminó**: ese rol no tiene privilegios sobre
  `storage.objects` y ninguna migración de este directorio se los concede, así que la política nunca
  podía ser el factor decisivo. Dejarla era describir una ruta que no existe.

**La ruta funcional de storage queda pendiente de diseño**: quién emite la claim, con qué rol se
ejecuta la operación sobre el objeto, cómo se emiten y revocan las URLs firmadas y dónde vive la
política del bucket. No se inventa aquí; 0010 declara la postura objetivo y el hueco.

Límite adicional, independiente de lo anterior: el prefijo **solo** aísla si la política es la única
vía de acceso. No lo es cuando se usa `service_role` (hace bypass de RLS), ni cuando se sirve una URL
firmada ya emitida (la firma *es* la autorización), ni con un bucket público. Por eso: bucket privado
(verificado), `service_role` nunca en cliente, y las URLs firmadas las emite el runtime **después**
de comprobar que la ruta empieza por `tenant/<core.current_tenant_id()>/`, con vida corta.

---

## 5. Rollback y forward-fix

**Regla:** un archivo aplicado no se edita nunca. El rollback normal es una migración nueva
(`0012_core_fix_<algo>.sql`) que corrige, y que se puede revisar y revertir como cualquier otra.

> Nota de estado: esta entrega **no se ha aplicado** contra ninguna base de datos, así que 0005,
> 0008, 0009 y 0010 se corrigieron en su sitio (comentario de `has_entitlement`, política de lectura
> de `entitlement`, privilegios de funciones y secuencias, y encabezado de storage). A partir de la
> primera aplicación real esas correcciones exigen una migración nueva: el runner rechaza un script
> ya aplicado cuyo checksum haya cambiado, y tiene que seguir rechazándolo.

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

- que las 11 migraciones aplican en orden sin error (`01` lo confirma estructuralmente), incluida
  `0011`, que crea `core.schema_migrations` y se lo cede a `core_migrator`;
- que la primera ejecución del migrador tras el arranque manual con `psql` converge (reejecuta los
  scripts reejecutables una vez) y deja el ledger completo; que `0011` repara un ledger heredado del
  runner antiguo (propietario incorrecto, filas intactas);
- que la política de lectura de `core.entitlement` permite a un administrador de tenant ver la
  concesión de cuenta completa (`verification/03`, T11) y sigue devolviendo 0 filas con contexto NULL
  (`verification/02`);
- que `core_runtime` **no** puede ejecutar `core.is_entitlement_active()` ni `core.has_entitlement()`
  (revocadas en 0009, asserts A12b y prueba negativa en `02` §9), ni leer `last_value` de las
  secuencias (`usage` sin `select`);
- que `anon`/`authenticated` no tienen USAGE ni privilegios en `core` (assert A9);
- que `core_runtime` no tiene `CREATE` en el esquema, ni `TRUNCATE/REFERENCES/TRIGGER`, ni DELETE
  fuera de `core.membership`, ni `BYPASSRLS`, ni pertenencia a `core_migrator` (asserts A1–A8);
- que el aislamiento A/B se sostiene y que la revocación de entitlement es terminal (script `03`);
- que el estado real del historial compartido coincide con lo previsto (script `04` +
  `supabase migration list --linked`);
- que las políticas de storage, tal como están, no conceden acceso con un JWT de Supabase (§4): es el
  comportamiento esperado, no un fallo, y la ruta funcional sigue pendiente de diseño.
