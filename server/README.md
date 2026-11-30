# Thre3ways · servidor

API en ASP.NET Core (.NET 10) para cuentas, boxes, WOD, retos y resultados. Vive en el mismo repositorio que la app y
no depende de nada del móvil; lo que comparten va en `src/ErgApp.Contracts`.

## Estructura

| Carpeta | Qué hay |
|---|---|
| `src/ErgApp.Server.Api` | Arranque, seguridad (cabeceras, límite de peticiones, proxy inverso), salud y endpoints |
| `src/ErgApp.Server.Infrastructure` | Base de datos con EF Core, sin nada propio de un motor |
| `tests/ErgApp.Server.Tests` | El servidor entero en memoria |
| `deploy/` | Servicio de Linux y nginx para el VPS |

## Base de datos

Se elige por configuración, sin tocar código:

| `Database__Provider` | Para |
|---|---|
| `PostgreSql` | El VPS (por defecto) |
| `SqlServer` | Si algún día se pasa a SQL Server o Windows |
| `Sqlite` | Solo desarrollo en local |

La cadena de conexión (`Database__ConnectionString`) va en variables de entorno o en secretos, **nunca** en el
repositorio. Sin ella el servidor no arranca.

## Salud

- `GET /health/live`: el proceso está vivo.
- `GET /health/ready`: además llega a la base de datos. Devuelve 503 si no.

## Ejecutar

**Desarrollo** (SQLite en un fichero local):

```bash
dotnet run --project server/src/ErgApp.Server.Api
```

**Docker con PostgreSQL** (desde la raíz del repositorio):

```bash
cp server/.env.example server/.env   # y pon una contraseña larga
docker compose --env-file server/.env -f server/compose.yaml up -d
```

**Servicio de Linux sin Docker**: publica con `dotnet publish` y usa `deploy/ergapp-server.service` (instrucciones
dentro del fichero). Delante va nginx con `deploy/nginx.conf`, que pone el HTTPS.

**Servicio de Windows o IIS**: el mismo ejecutable funciona como servicio de Windows (`sc create`) o detrás de IIS con
el ASP.NET Core Module; `dotnet publish` genera el `web.config`.

## Pruebas

```bash
dotnet test server/ErgApp.Server.slnx
```
