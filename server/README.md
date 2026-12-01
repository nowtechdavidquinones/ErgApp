# Thre3ways · servidor

API en ASP.NET Core (.NET 10) para cuentas, boxes, WOD, retos y resultados. Vive en el mismo repositorio que la app y
no depende de nada del móvil; lo que comparten (los contratos de la API, v1) va en `src/ErgApp.Contracts`.

## Estructura

| Carpeta | Qué hay |
|---|---|
| `src/ErgApp.Server.Domain` | Reglas: cuenta, box, rol por box, sesión, auditoría |
| `src/ErgApp.Server.Application` | Casos de uso; cada uno recibe quién llama y comprueba el recurso |
| `src/ErgApp.Server.Infrastructure` | EF Core sin nada propio de un motor, Argon2id, tokens, contraseñas filtradas |
| `src/ErgApp.Server.Migrations.PostgreSql` / `.SqlServer` | Migraciones de cada motor, generadas del mismo modelo |
| `src/ErgApp.Server.Api` | Arranque, seguridad, endpoints y órdenes de consola |
| `tests/` | Dominio por separado y el servidor entero en memoria |
| `deploy/` | Servicio de Linux y nginx para el VPS |

## Seguridad de las cuentas

- Contraseñas con **Argon2id**, de 10 a 128 caracteres por defecto (`Accounts:PasswordMinimumLength` y
  `PasswordMaximumLength`; el mínimo nunca puede bajar de 8, el suelo de OWASP y NIST, o el servidor no arranca) y
  comprobadas contra filtraciones (Have I Been Pwned por k-anonimato: solo salen 5 caracteres del hash;
  `BreachedPasswords:Enabled`).
- **Token de acceso** JWT firmado con ES256, **10 minutos**, con solo `sub`, `sid` y `stamp` (más `iss`, `aud`, `iat`,
  `exp`). Ni roles ni datos personales: el rol en cada box se mira en la base de datos en cada petición.
- **Refresco** aleatorio, de un solo uso, guardado como hash. Si vuelve uno ya usado, se cierra la sesión entera.
- Cada petición comprueba que su sesión siga viva y que el sello del usuario no haya cambiado (caché de 30 s que se
  borra al instante con cualquier cambio).
- Cerrar todas las sesiones, cambiar la contraseña o bloquear la cuenta cambian el sello: ningún token viejo sirve.
- Cinco fallos seguidos bloquean la cuenta 1 minuto, y el doble con cada fallo más, hasta 1 hora.
- Todo cerrado por defecto: solo salud, entrar, renovar y registrarse van sin token, y una prueba recorre todos los
  endpoints para que ninguno nuevo quede abierto por error.
- Las altas las hace el admin de cada box, solo en su box. El registro abierto está programado pero apagado
  (`Accounts__RegistrationEnabled`).
- Auditoría de entradas, fallos, cambios de contraseña, sesiones y altas, con IP y dispositivo; nunca contraseñas ni
  tokens.
- **Emergencia**: cambiar la clave de firma deja fuera a todos los usuarios a la vez.

## Configuración

Todo lo secreto va en variables de entorno o en ficheros de secretos, **nunca** en el repositorio:

| Variable | Qué es |
|---|---|
| `Database__Provider` | `PostgreSql` (VPS), `SqlServer` o `Sqlite` (solo desarrollo) |
| `Database__ConnectionString` | Conexión a la base de datos |
| `Tokens__SigningKeys__0__KeyId` | Nombre de la clave de firma, p. ej. `key-1` |
| `Tokens__SigningKeys__0__PrivateKeyPemFile` | Fichero con la clave ECDSA P-256 (o `PrivateKeyPem` con su contenido) |

Crear la clave: `openssl ecparam -name prime256v1 -genkey -noout -out token-key.pem`.

**Rotar la clave**: pon la nueva como `SigningKeys__0` y la vieja como `SigningKeys__1`; pasados 10 minutos quita la
vieja. En desarrollo, sin clave, se usa una temporal.

Sin conexión o sin clave, el servidor no arranca y dice qué falta. Al arrancar aplica las migraciones pendientes
(`Database__ApplyMigrationsOnStartup`).

## Puesta en marcha: primer box y admin de plataforma

Al arrancar, el servidor crea lo que diga **la configuración de esa instalación** y nada más. No hay cuentas ni
contraseñas de serie iguales en todas las instalaciones, porque serían una puerta trasera.

| Clave | Qué crea |
|---|---|
| `Bootstrap:Box:Name` + `Bootstrap:Box:Admin:Email` / `Name` | El primer box con su admin, solo si la base de datos aún no tiene ningún box |
| `Bootstrap:PlatformAdmin:Email` / `Name` | El admin de plataforma (puede ser el mismo correo); si la cuenta ya existe, solo le da el rol |
| `...:Password` o mejor `...:PasswordFile` | Su contraseña; sin ninguna se genera una temporal |

Las cuentas creadas así **tienen que cambiar la contraseña al entrar la primera vez**. Una contraseña generada nunca va
al registro: sale una sola vez por la consola de quien arranca el servidor (`docker compose logs server`,
`journalctl -u ergapp-server` o la terminal). Volver a arrancar no cambia nada.

La misma clave sirve en cualquier forma de arrancar:

| Dónde | Cómo |
|---|---|
| Docker / Compose | `Bootstrap__Box__Name=Box de prueba` (variables en `.env`, ver `.env.example`) |
| Servicio de Linux | Las mismas variables en `/etc/ergapp-server.env` (ver `deploy/ergapp-server.service`) |
| Línea de comandos | `dotnet ErgApp.Server.Api.dll --Bootstrap:Box:Name="Box de prueba" --Bootstrap:Box:Admin:Email=…` |
| Servicio de Windows / IIS | Variables de entorno del servicio o `appsettings.Production.json` junto al ejecutable |

Más boxes después, solo desde la consola del servidor (no hay endpoint):

```bash
dotnet ErgApp.Server.Api.dll create-box "Otro box" admin@correo.com "Nombre del admin"
```

## Admin de plataforma

Cuida la seguridad de todas las cuentas y no ve nada de ningún box. Puede buscar una cuenta por su correo,
bloquearla, desbloquearla y cerrar todas sus sesiones, siempre con un motivo que queda en la auditoría. No puede
bloquearse a sí mismo ni a otro admin de plataforma. Para cualquier otro usuario estas rutas no existen (404).

## Endpoints (v1)

| Método | Ruta | Para |
|---|---|---|
| `POST` | `/v1/auth/sign-in` | Entrar (sin token) |
| `POST` | `/v1/auth/refresh` | Renovar (sin token) |
| `POST` | `/v1/auth/register` | Registro abierto, apagado (sin token) |
| `POST` | `/v1/auth/sign-out` | Cerrar esta sesión |
| `GET` | `/v1/auth/sessions` | Mis dispositivos con sesión |
| `DELETE` | `/v1/auth/sessions/{id}` | Cerrar una de mis sesiones |
| `POST` | `/v1/auth/sessions/revoke-all` | Cerrar todas (pide la contraseña) |
| `GET` | `/v1/me` | Mi cuenta y mis boxes con mi rol |
| `PUT` | `/v1/me/password` | Cambiar contraseña (cierra las demás sesiones) |
| `GET` | `/v1/boxes/{boxId}` | El box y mi rol en él (sus miembros) |
| `PUT` | `/v1/boxes/{boxId}` | Cambiar el nombre (su admin) |
| `GET` | `/v1/boxes/{boxId}/members` | Miembros; el correo solo lo ven los admins |
| `POST` | `/v1/boxes/{boxId}/members` | Alta en el box (su admin) |
| `PUT` | `/v1/boxes/{boxId}/members/{userId}/role` | Cambiar rol (su admin; nunca se queda sin admin) |
| `DELETE` | `/v1/boxes/{boxId}/members/{userId}` | Quitar a alguien (su admin) o salir del box (uno mismo) |
| `GET` | `/v1/platform/accounts?email=` | Buscar una cuenta (admin de plataforma) |
| `POST` | `/v1/platform/accounts/{id}/block`, `/unblock`, `/revoke-sessions` | Con motivo (admin de plataforma) |
| `GET` | `/health/live`, `/health/ready` | Salud (sin token) |

Los errores son `application/problem+json` con un `code` estable (`invalid_credentials`, `locked_out`,
`weak_password`…) para que la app los traduzca.

## Ejecutar

**Desarrollo** (SQLite en un fichero local, clave temporal):

```bash
dotnet run --project server/src/ErgApp.Server.Api
```

**Docker con PostgreSQL** (desde la raíz del repositorio):

```bash
cp server/.env.example server/.env          # y pon una contraseña larga
openssl ecparam -name prime256v1 -genkey -noout -out server/token-key.pem
docker compose --env-file server/.env -f server/compose.yaml up -d
```

**Servicio de Linux sin Docker**: publica con `dotnet publish` y usa `deploy/ergapp-server.service` (instrucciones
dentro del fichero). Delante va nginx con `deploy/nginx.conf`, que pone el HTTPS.

**Servicio de Windows o IIS**: el mismo ejecutable funciona como servicio de Windows (`sc create`) o detrás de IIS con
el ASP.NET Core Module; `dotnet publish` genera el `web.config`.

**Nueva migración** tras cambiar el modelo (una por motor):

```bash
dotnet ef migrations add <Nombre> --project server/src/ErgApp.Server.Migrations.PostgreSql --startup-project server/src/ErgApp.Server.Migrations.PostgreSql --output-dir Migrations
dotnet ef migrations add <Nombre> --project server/src/ErgApp.Server.Migrations.SqlServer --startup-project server/src/ErgApp.Server.Migrations.SqlServer --output-dir Migrations
```

## Pruebas

```bash
dotnet test server/ErgApp.Server.slnx
```
