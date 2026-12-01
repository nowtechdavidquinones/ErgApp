# Thre3ways · servidor

API en ASP.NET Core (.NET 10) para cuentas, boxes, WOD, retos y resultados. Vive en el mismo repositorio que la app y
no depende de nada del móvil; lo que comparten (los contratos de la API, v1) va en `src/ErgApp.Contracts`.

## Estructura

| Carpeta | Qué hay |
|---|---|
| `src/ErgApp.Server.Domain` | Reglas: cuenta, box, permisos por box, suspensiones, sesión, auditoría |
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
  `exp`). Ni permisos ni datos personales: lo que cada uno puede hacer en cada box, y si es admin de plataforma, se
  mira en la base de datos en cada petición, así que quitar un permiso vale al instante, con el mismo token.
- **Refresco** aleatorio, de un solo uso, guardado como hash. Si vuelve uno ya usado, se cierra la sesión entera.
- Cada petición comprueba que su sesión siga viva y que el sello del usuario no haya cambiado (caché de 30 s que se
  borra al instante con cualquier cambio).
- Cerrar todas las sesiones, cambiar la contraseña o bloquear la cuenta cambian el sello: ningún token viejo sirve.
- Cinco fallos seguidos bloquean la cuenta 1 minuto, y el doble con cada fallo más, hasta 1 hora.
- Todo cerrado por defecto: solo salud, entrar, renovar y registrarse van sin token, y una prueba recorre todos los
  endpoints para que ninguno nuevo quede abierto por error.
- Las altas las hace quien gestiona cada box, solo en su box. El registro abierto está programado pero apagado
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
| `Database__PasswordFile` | Opcional: fichero con la contraseña de la base de datos, que completa la conexión |
| `Tokens__SigningKeys__0__KeyId` | Nombre de la clave de firma, p. ej. `key-1` |
| `Tokens__SigningKeys__0__PrivateKeyPemFile` | Fichero con la clave ECDSA P-256 (o `PrivateKeyPem` con su contenido, también en una línea) |
| `Tokens__KeyDirectory` | Sin `SigningKeys`: carpeta privada (un volumen) donde el servidor crea su clave la primera vez y la reutiliza |
| `ReverseProxy__KnownProxies__0`, `ReverseProxy__KnownNetworks__0` | Proxies de confianza (IP o red CIDR; varias redes separadas por comas). Solo ellos pueden decir la IP del cliente |
| `ReverseProxy__ForwardLimit` | Cuántos proxies seguidos (1; 2 con Cloudflare delante de Traefik) |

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
| `Bootstrap:Box:Name` + `Bootstrap:Box:Admin:Email` / `Name` | El primer box con quien lo gestiona (y entrena en él), solo si la base de datos aún no tiene ningún box |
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

Después, los boxes nuevos los crea el admin de plataforma desde la app. La consola queda para el rescate.

## Quién puede hacer qué

Una cuenta por persona. En cada box tiene **dos permisos independientes**: **gestionar** (altas, permisos, suspender,
quitar, reiniciar contraseñas, nombre del box) y **entrenar** (lo que hará el coach con los WOD y los resultados). Sin
ninguno es atleta. Cualquiera puede ser atleta en un box y coach o gestor en otro.

| Quién | Puede | No puede |
|---|---|---|
| Atleta | Ver su box y sus miembros (sin correos), salir del box | Cambiar nada del box |
| Coach | Lo mismo, y planificar el WOD, crear retos y aprobar resultados a mano (no los suyos) | Gestionar el box ni darse permisos |
| Gestor del box | Altas, permisos, suspender y reactivar a alguien **solo en su box**, quitarlo, reiniciar su contraseña si no está en ningún otro box | Tocar otros boxes, suspenderse o reiniciarse a sí mismo, dejar el box sin ningún gestor activo |
| Admin de plataforma | Cuentas (buscar, bloquear, cerrar sesiones, reiniciar contraseña), boxes (crear, suspender, reactivar, darles gestor), otros admins de plataforma | Ver nada de dentro de un box, hacerse gestor de un box, actuar sobre sí mismo o sobre otro admin de plataforma |

- Un box ajeno **no existe** (404) para quien no es miembro, admin de plataforma incluido; las rutas de plataforma no
  existen para nadie más. Sin permiso dentro de tu box: 403 `forbidden`.
- Suspendido en un box: no puede usarlo (403 `suspended_in_box`), pero sí entrar, usar sus otros boxes y salir de ese.
  Box suspendido: nadie de dentro puede usarlo (403 `box_suspended`) hasta que el admin de plataforma lo reactive.
- Lo que manda la app en el cuerpo no da permisos: los campos de más se ignoran.
- Una prueba recorre **todos** los endpoints (leídos del propio servidor, así que los nuevos entran solos) con un atleta,
  un coach, un gestor de otro box, el admin de plataforma, un suspendido y un box suspendido, y comprueba que nadie
  sube de privilegios y que nada cambia.

## Contraseña perdida

| Quién | Cómo |
|---|---|
| Gestor del box | Reinicia la contraseña de alguien que solo está en su box: sale una temporal, una vez |
| Admin de plataforma | La de cualquier cuenta menos la suya y la de otro admin de plataforma, con motivo |
| Consola del servidor | La de cualquiera, admins de plataforma incluidos (rescate total) |
| La propia persona | «¿Olvidaste la contraseña?»: un código de 8 cifras por correo y elige la nueva ella misma |

Siempre se cierran todas sus sesiones. Con una temporal tiene que cambiarla al entrar; con el código ya elige la suya.

El código por correo:

- `POST /v1/auth/forgot-password` contesta siempre lo mismo (202), exista la cuenta o no: nadie averigua qué correos
  tienen cuenta. A una cuenta bloqueada no se le manda.
- Caduca a los 15 minutos (`Accounts__PasswordResetCodeLifetime`), sirve una vez y se cierra tras 5 intentos fallidos.
  Pedir otro cierra el anterior. Como mucho 3 por hora y cuenta (`Accounts__PasswordResetCodesPerHour`), para que nadie
  llene el buzón de otro; encima, el límite por IP de los endpoints de credenciales.
- Solo se guarda su huella (SHA-256); el texto del correo se borra de la base de datos en cuanto sale o se descarta.
- `POST /v1/auth/reset-password` con el correo, el código (acepta espacios y guiones) y la nueva. Código malo,
  caducado o usado: siempre `invalid_code`. Una contraseña débil no gasta el código.
- Al cambiarla, y también cuando alguien cambia la suya desde la app, le llega un aviso «Tu contraseña ha cambiado».
- Se apaga con `Accounts__PasswordResetByEmail=false` (entonces esas rutas dan 404).

## Avisos

Los avisos (hoy el código y el «tu contraseña ha cambiado») están desacoplados de cómo se envían:

1. El caso de uso deja el aviso en la tabla `Notifications` **en la misma transacción** que el cambio que lo provoca
   (patrón *outbox*): o se guardan los dos, o ninguno.
2. Un proceso en segundo plano los envía por todos los **canales** que pueden llegar a la persona. Hoy hay uno, el
   correo (SMTP). Otro canal (push, WhatsApp…) es una clase nueva que implementa `INotificationChannel`; los casos de
   uso no cambian.
3. Si falla, reintenta a los 1, 4 y 16 minutos y luego cada hora, hasta 5 intentos. Lo que ya no sirve (un código
   caducado) se descarta en vez de llegar tarde. Varios servidores a la vez nunca mandan el mismo aviso dos veces.
4. Los textos están en castellano, catalán, inglés y francés, según el idioma de la app (`Accept-Language`); en texto
   plano y sin enlaces, para que nadie aprenda a fiarse de un enlace en nuestro nombre.

| Variable | Qué es |
|---|---|
| `Email__Enabled` | `true` para mandar correo |
| `Email__Host`, `Email__Port` | El servidor SMTP (el del proveedor del dominio o un servicio transaccional) |
| `Email__Security` | `StartTls` (587, por defecto) o `SslOnConnect` (465). Sin cifrar solo con `AllowUnencrypted` y para un buzón de pruebas local |
| `Email__Username`, `Email__Password` o `Email__PasswordFile` | Credenciales SMTP |
| `Email__FromAddress`, `Email__FromName` | Remitente |

Sin correo configurado el servidor arranca, avisa en el registro y descarta los avisos. En desarrollo, sin correo, los
escribe en el registro para poder probar.

## Resultados

La app sube cada entreno al acabarlo (o más tarde, si no había conexión). El servidor:

- **No duplica**: el `id` lo pone la app al terminar; si lo manda otra vez (reintento) devuelve el que ya tiene. Un `id`
  de otra cuenta da `result_id_taken`.
- **Calcula él los totales y la puntuación** (tiempo con o sin cambios de máquina, metros, calorías, tramos hechos y lo
  hecho del tramo en que acabó): nunca se fía de un total que mande la app.
- **Rechaza lo imposible** con `invalid_result` y el motivo: tramos solapados, un tramo parcial que no es el último,
  valores fuera de rango, fechas del futuro o de hace más de 400 días, o un ritmo más rápido que nadie
  (0:55/500 m en remo y ski, 0:35/1000 m en bici). Lo que no puede saber es si los números salieron de verdad de un PM5:
  por eso los resultados **a mano** compartidos con un box esperan a que un **coach** los apruebe, y nunca el suyo propio.
- Cada uno ve los suyos; los miembros activos de un box ven los compartidos con él; nadie más sabe que existen (404).
  Solo su dueño los comparte, deja de compartir o borra.
- La **foto del PM5** (JPEG o PNG, hasta 2 MB) se guarda sin los metadatos de la cámara (EXIF con el lugar y el móvil,
  XMP, comentarios). La ven su dueño y los coaches de su box. La app la manda ya derecha, porque la orientación va en el
  EXIF.

## WOD, retos y clasificaciones

Cada box tiene su **zona horaria** (Europe/Madrid por defecto; la cambia quien lo gestiona): decide qué es «hoy» para
el WOD y qué días entran en un reto.

**WOD del día.** Lo planifican los coaches del box: tramos en orden con máquina y objetivo (lo que acepta un PM5),
descansos, cadencia objetivo, notas, y si es por tiempo, por intervalos o AMRAP con su tope. Se puede planificar la
semana de una vez. Cada día del box tiene **un WOD diario** como mucho (`kind: daily`, por defecto; `daily_taken` si ya
hay uno) y los **extras** que se quieran (`kind: extra`). Los miembros ven los de un rango de días (sin fechas, los de
hoy, el diario primero) y `GET …/wods/open` da solo los abiertos en este momento, que es lo que la app enseña al atleta:
aparecen y desaparecen solos con su ventana. La app sube el resultado con `wodId`, y cuenta para el WOD si:

- está compartido con su box,
- sigue su plan: mismas máquinas y objetivos en el mismo orden (el AMRAP repite la ronda),
- se empezó **mientras el WOD estaba abierto**: todo su día en el box, o la ventana que ponga el coach (`opensAt` y
  `closesAt`, de un cuarto de hora a dos semanas: una clase de dos horas, el fin de semana…).

Si no, `invalid_result` con `wod`, `wod_plan` o `wod_closed`. Nadie más que los coaches del box lo cambia, y **en cuanto
alguien lo ha hecho queda congelado**: ni el plan, ni el tipo, ni los intentos, ni la apertura; solo puede cerrar más
tarde (`wod_has_results` si no), y el título y las notas se pueden corregir. Quitar el WOD deja los resultados en el
box, sin WOD.

**Intentos.** Con `attempts: best` (por defecto) se puede repetir mientras está abierto y cuenta el mejor; con
`attempts: first` cuenta el primero, y repetirlo es entrenar: queda en el historial pero no cambia la clasificación.

**Clasificación del WOD.** El resultado que cuenta de cada miembro actual (según sus intentos; los de a mano, cuando un
coach los aprueba): primero los terminados, por tiempo; luego por tramos hechos y lo hecho del último. Los empates
comparten puesto.

**Retos acumulados.** Los crean los coaches entre dos días del box, en metros, calorías o tiempo, con las máquinas
que cuentan y una meta por persona opcional. Suma todo lo compartido con el box esos días en esas máquinas: WOD,
entrenos propios, libres y los de a mano aprobados. La clasificación va del que más al que menos; mi progreso sale
siempre, máquina a máquina, con los días que quedan.

**Filtros**, como en las clasificaciones de Concept2: `sex` (`female`, `male`), `age` (`u19`, `19-29`, `30-39`,
`40-49`, `50-59`, `60-69`, `70+`, según el año), `weight` (`light`, `heavy`) y, en el WOD, `origin` (`monitor`,
`manual`). Salen del **perfil de atleta** que cada uno declara en `/v1/me/profile` (sexo, año de nacimiento, ligero o
pesado; todo opcional). Los demás solo ven el grupo, nunca el año. Quien no lo ha dicho no aparece al filtrar por ello.

## Rescate desde la consola

Solo para quien tiene el servidor, cuando nadie puede entrar a arreglarlo; la gestión de cada día va en la app. No hay
endpoint para nada de esto. Las contraseñas temporales salen por la consola, nunca al registro.

```bash
dotnet ErgApp.Server.Api.dll create-box "Otro box" gestor@correo.com "Nombre"   # el nombre, solo si la cuenta no existe
dotnet ErgApp.Server.Api.dll reset-password persona@correo.com
dotnet ErgApp.Server.Api.dll unblock persona@correo.com                          # quita el bloqueo y el de intentos fallidos
dotnet ErgApp.Server.Api.dll make-platform-admin persona@correo.com "Nombre"
dotnet ErgApp.Server.Api.dll reactivate-box <id del box>
```

En Docker: `docker compose exec server dotnet ErgApp.Server.Api.dll reset-password persona@correo.com`.

## Endpoints (v1)

| Método | Ruta | Para |
|---|---|---|
| `POST` | `/v1/auth/sign-in` | Entrar (sin token) |
| `POST` | `/v1/auth/refresh` | Renovar (sin token) |
| `POST` | `/v1/auth/register` | Registro abierto, apagado (sin token) |
| `POST` | `/v1/auth/forgot-password` | Pedir el código por correo (sin token; siempre 202) |
| `POST` | `/v1/auth/reset-password` | Nueva contraseña con el código (sin token) |
| `POST` | `/v1/auth/sign-out` | Cerrar esta sesión |
| `GET` | `/v1/auth/sessions` | Mis dispositivos con sesión |
| `DELETE` | `/v1/auth/sessions/{id}` | Cerrar una de mis sesiones |
| `POST` | `/v1/auth/sessions/revoke-all` | Cerrar todas (pide la contraseña) |
| `GET` | `/v1/me` | Mi cuenta y mis boxes, con mis permisos y si estoy suspendido |
| `PUT` | `/v1/me/password` | Cambiar contraseña (cierra las demás sesiones) |
| `GET` | `/v1/boxes/{boxId}` | El box y mis permisos en él (sus miembros) |
| `PUT` | `/v1/boxes/{boxId}` | Cambiar el nombre (gestor) |
| `GET` | `/v1/boxes/{boxId}/members` | Miembros; el correo solo lo ven los gestores |
| `POST` | `/v1/boxes/{boxId}/members` | Alta en el box con sus permisos (gestor) |
| `PUT` | `/v1/boxes/{boxId}/members/{userId}/permissions` | Gestionar y entrenar (gestor; nunca sin gestor activo) |
| `POST` | `/v1/boxes/{boxId}/members/{userId}/suspend`, `/reactivate` | Suspender o reactivar en este box (gestor) |
| `POST` | `/v1/boxes/{boxId}/members/{userId}/reset-password` | Contraseña temporal (gestor; solo si no está en otro box) |
| `DELETE` | `/v1/boxes/{boxId}/members/{userId}` | Quitar a alguien (gestor) o salir del box (uno mismo, aunque esté suspendido) |
| `POST` | `/v1/results` | Subir un resultado (201; 200 si ya estaba) |
| `GET` | `/v1/me/results?before=&take=` | Mis resultados, del más nuevo al más viejo, por páginas |
| `GET` / `DELETE` | `/v1/results/{id}` | Ver uno (mío o de mi box) / borrar uno mío |
| `PUT` | `/v1/results/{id}/box` | Compartirlo con uno de mis boxes, o dejar de compartirlo |
| `PUT` / `GET` | `/v1/results/{id}/photo` | Foto del PM5 (cuerpo `image/jpeg` o `image/png`) |
| `GET` | `/v1/boxes/{boxId}/results?pending=&before=&take=` | Resultados compartidos con el box |
| `POST` | `/v1/boxes/{boxId}/results/{id}/review` | Aprobar o rechazar uno a mano (coach, nunca el suyo) |
| `GET` / `PUT` | `/v1/me/profile` | Mi perfil de atleta |
| `PUT` | `/v1/boxes/{boxId}/time-zone` | Zona horaria del box (gestor) |
| `GET` | `/v1/boxes/{boxId}/wods?from=&to=` | WOD entre dos días del box; sin fechas, los de hoy |
| `GET` | `/v1/boxes/{boxId}/wods/open` | WOD abiertos ahora mismo, el diario primero |
| `POST` / `PUT` / `DELETE` | `/v1/boxes/{boxId}/wods[/{id}]` | Planificar, cambiar o quitar un WOD (coach) |
| `GET` | `/v1/boxes/{boxId}/wods/{id}/ranking?sex=&age=&weight=&origin=` | Clasificación del WOD |
| `GET` | `/v1/boxes/{boxId}/challenges[/{id}]` | Retos del box |
| `POST` / `PUT` / `DELETE` | `/v1/boxes/{boxId}/challenges[/{id}]` | Crear, cambiar o quitar un reto (coach) |
| `GET` | `/v1/boxes/{boxId}/challenges/{id}/ranking?sex=&age=&weight=` | Clasificación del reto y mi progreso |
| `GET` | `/v1/platform/accounts?email=` | Buscar una cuenta |
| `POST` | `/v1/platform/accounts/{id}/block`, `/unblock`, `/revoke-sessions`, `/reset-password` | Con motivo |
| `GET` / `POST` | `/v1/platform/boxes` | Los boxes (nombre, gente, gestores, suspendido) / crear uno con su gestor |
| `POST` | `/v1/platform/boxes/{boxId}/managers` | Darle gestor a un box que se ha quedado sin ninguno |
| `POST` | `/v1/platform/boxes/{boxId}/suspend`, `/reactivate` | Suspender o reactivar un box |
| `GET` / `POST` | `/v1/platform/admins` | Admins de plataforma / hacer admin a una cuenta |
| `POST` | `/v1/platform/admins/{id}/revoke` | Quitarle el admin a otro |
| `GET` | `/health/live`, `/health/ready` | Salud (sin token) |

Todas las acciones de plataforma piden motivo (`reason`), que queda en la auditoría. Los errores son
`application/problem+json` con un `code` estable (`invalid_credentials`, `locked_out`, `weak_password`,
`last_manager`, `suspended_in_box`, `box_suspended`, `in_other_boxes`…) para que la app los traduzca.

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

**Portainer / ahora-cenit**: ver [Desplegar con Portainer y Cloudflare](#desplegar-con-portainer-y-cloudflare-ahora-cenit).

**Servicio de Linux sin Docker**: publica con `dotnet publish` y usa `deploy/ergapp-server.service` (instrucciones
dentro del fichero). Delante va nginx con `deploy/nginx.conf`, que pone el HTTPS.

**Servicio de Windows o IIS**: el mismo ejecutable funciona como servicio de Windows (`sc create`) o detrás de IIS con
el ASP.NET Core Module; `dotnet publish` genera el `web.config`.

**Nueva migración** tras cambiar el modelo (una por motor):

```bash
dotnet ef migrations add <Nombre> --project server/src/ErgApp.Server.Migrations.PostgreSql --startup-project server/src/ErgApp.Server.Migrations.PostgreSql --output-dir Migrations
dotnet ef migrations add <Nombre> --project server/src/ErgApp.Server.Migrations.SqlServer --startup-project server/src/ErgApp.Server.Migrations.SqlServer --output-dir Migrations
```

## Desplegar con Portainer y Cloudflare (ahora-cenit)

En una máquina con [ahora-cenit](https://github.com/AHORAFLX/ahora-cenit) ya están Traefik con HTTPS, Portainer y el
registry Docker privado. El servidor va como un stack más: su imagen en el registry y su propia PostgreSQL.

**1. La imagen.** El workflow `Server image` construye `server/Dockerfile` y la sube a
`registry.tudominio.com/thre3ways/server` con las etiquetas `latest` (main), `sha-…` y la versión de cada tag
`server-v1.2.3`. Pon en GitHub (Settings › Secrets › Actions):

| Secreto | Valor |
|---|---|
| `THRE3WAYS_REGISTRY` | `registry.tudominio.com` (sin `https://`) |
| `THRE3WAYS_REGISTRY_USER` / `THRE3WAYS_REGISTRY_PASSWORD` | Un usuario del registry (el `admin` de cenit o uno para CI) |
| `THRE3WAYS_PORTAINER_WEBHOOK` | Opcional: el webhook del stack, para que cada cambio en main se despliegue solo |

Sin esos secretos el workflow solo compila la imagen. El registro DNS del registry tiene que ir en **Solo DNS** (nube
gris): por el proxy de Cloudflare las subidas de más de 100 MB fallan.

**2. El stack.** En Portainer: *Registries* (si el registry aún no está), luego *Stacks › Add stack*, pega
`deploy/portainer-stack.yml` y rellena sus variables:

| Variable | Ejemplo |
|---|---|
| `THRE3WAYS_IMAGE` | `registry.tudominio.com/thre3ways/server:latest` |
| `BASE_DOMAIN` / `APP_SUBDOMAIN` | `tudominio.com` / `thre3ways` → `https://thre3ways.tudominio.com` |
| `BOOTSTRAP_BOX_NAME`, `BOOTSTRAP_ADMIN_EMAIL`, `BOOTSTRAP_ADMIN_NAME` | El primer box y quien lo gestiona |
| `BOOTSTRAP_PLATFORM_ADMIN_EMAIL`, `BOOTSTRAP_PLATFORM_ADMIN_NAME` | El admin de plataforma (puede ser el mismo correo) |
| `EMAIL_*` | Opcional, para los códigos de contraseña olvidada |

No hay que inventar ni pegar ninguna contraseña ni clave: la primera vez el stack genera la contraseña de la base de
datos (volumen `secrets`) y el servidor su clave de firma de tokens (volumen `keys`), y las reutilizan siempre.
Al arrancar aplica las migraciones y crea el box y los admins. **Las contraseñas temporales salen una sola vez en el
log del contenedor `server`** (Portainer › el contenedor › *Logs*); hay que cambiarlas al entrar. Volver a arrancar no
crea nada más. También sirve como plantilla de producto del portal de cenit: ya usa `APP_SUBDOMAIN` y `BASE_DOMAIN`.

La base de datos va en una red sin salida y el servidor no publica ningún puerto: solo se llega por Traefik.

**3. HTTPS con Cloudflare.** Tres formas:

- **Túnel de Cloudflare (cloudflared).** El conector va en su propio stack de Portainer,
  `deploy/cloudflared-stack.yml`, con la variable `TUNNEL_TOKEN` (el token del túnel). En Cloudflare Zero Trust ›
  *Networks › Tunnels* › el túnel › *Public Hostname* › *Add*: `thre3ways.tudominio.com` con servicio
  `http://thre3ways-server:8080`, sin opciones de TLS. Cloudflare pone el HTTPS, el túnel entra directo al servidor por
  la red `proxy` y el servidor ve la IP real de cada cliente. No hace falta abrir puertos ni redirecciones.

- **Solo DNS (nube gris), recomendada.** El comodín `*.tudominio.com` de cenit ya apunta al servidor y Traefik saca el
  certificado de Let's Encrypt. El servidor ve la IP real de cada cliente sin tocar nada.
- **Proxy de Cloudflare (nube naranja).** SSL en *Full (strict)*. Para que el servidor no vea a todos los clientes con la
  IP de Cloudflare (los límites por IP los juntarían), Traefik tiene que fiarse de Cloudflare
  (`--entrypoints.websecure.forwardedHeaders.trustedIPs=<rangos>` en cenit) y en el stack
  `PROXY_FORWARD_LIMIT=2` y `PROXY_EXTRA_NETWORKS` con [los rangos de Cloudflare](https://www.cloudflare.com/ips/)
  separados por comas.

**4. La app.** En *Ajustes › Cuenta*, servidor `thre3ways.tudominio.com`.

**Actualizar**: la imagen nueva llega al registry y Portainer la despliega con *Pull and redeploy* (o solo, con el
webhook). Las migraciones se aplican al arrancar.

**Copia de seguridad** de la base de datos (los volúmenes del stack no entran en el `--backup` de cenit). Guarda
también el volumen `secrets`: sin la contraseña generada el servidor no entra en su propia base de datos.

```bash
docker exec <stack>-database-1 pg_dump -U thre3ways -Fc thre3ways > thre3ways-$(date +%F).dump
```

**Con el SQL Server común de cenit** en vez de PostgreSQL: quita el servicio `database`, une el servidor a la red
`cenit_sql` y usa `Database__Provider=SqlServer` con
`Server=cenit-sqlserver;Database=Thre3ways;User Id=thre3ways;Password=…;TrustServerCertificate=True`, con un usuario
propio que solo sea dueño de esa base de datos, nunca `sa`.

## Pruebas

```bash
dotnet test server/ErgApp.Server.slnx
```
