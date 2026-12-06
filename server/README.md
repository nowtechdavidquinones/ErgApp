# Splitbox · servidor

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

### Notificaciones push

Cada aviso del buzón de la app (WOD nuevo, te han adelantado, me gusta, resultado aprobado…) también llega al móvil
si el servidor tiene una cuenta de servicio de Firebase. Sin ella, todo funciona como antes y el buzón sigue igual.

- El móvil manda su token push con `PUT /v1/me/push` y queda **atado a esa sesión**: al cerrar sesión, cerrar todas
  las sesiones o bloquear la cuenta deja de recibir nada. Si el mismo móvil entra con otra cuenta, el token deja la
  anterior.
- El push solo dice de qué va y su título («Nuevo WOD: «Fran»»), en el idioma de la app: **nunca quién lo hizo ni
  números de nadie**. Se envía después de guardar el aviso; si el guardado falla, no sale nada.
- Es de mejor esfuerzo: si Firebase no responde, el aviso sigue en el buzón. Los tokens que Firebase ya no conoce se
  borran solos.

| Variable | Qué es |
|---|---|
| `Push__ServiceAccountBase64` | La clave JSON de la cuenta de servicio de Firebase, en base64 (en la pila: `FCM_SERVICE_ACCOUNT_BASE64`) |
| `Push__ServiceAccountFile` | O la ruta de ese fichero JSON |

Para crearla: Firebase console → el proyecto → Configuración del proyecto → Cuentas de servicio → *Generar nueva clave
privada*. Ese fichero no va nunca al repositorio.

## Logbook de Concept2

Cada atleta puede conectar su Logbook de Concept2 y sus entrenos en PM5 se suben solos.

- **Conectar**: la app pide `POST /v1/me/concept2/connect` con su zona horaria y abre en el navegador la página de
  Concept2 que devuelve. El atleta dice que sí y Concept2 le manda a `/v1/concept2/callback` con un código y un
  *state* de un solo uso (10 minutos; solo se guarda su hash). Splitbox pide solo `user:read,results:write`.
- **Qué sube**: solo lo medido por el monitor, terminado entero y con todos los tramos en la misma máquina (remo, ski o
  bici). Correr, estaciones, varias máquinas, un AMRAP, lo apuntado a mano o lo cortado se queda en Splitbox. Sube con
  la fecha en que acabó en la hora local del atleta, en décimas de segundo y metros; los intervalos con sus descansos
  aparte; peso ligero o pesado del perfil (pesado si no lo ha dicho).
- **Nunca duplica, cambia ni borra** nada en el Logbook: cada entreno se intenta una vez (si Concept2 ya lo tiene, lo
  da por subido); si no responde, reintenta cada vez más tarde hasta 8 veces. Un entreno anterior o fallido se manda
  a mano con `POST /v1/me/concept2/results/{id}`.
- **Tokens** cifrados con AES-256-GCM y la clave de la carpeta de claves del servidor. Si Concept2 los rechaza, la app
  pide conectar otra vez y lo pendiente espera. `DELETE /v1/me/concept2` los olvida (lo ya subido se queda en el
  Logbook); borrar la cuenta también.

| Variable | Qué es |
|---|---|
| `Concept2__ClientId`, `Concept2__ClientSecret` | La app «Splitbox» registrada en Concept2 → API Keys (en la pila: `CONCEPT2_CLIENT_ID`, `CONCEPT2_CLIENT_SECRET`). Sin ellas, el Logbook está apagado |
| `Concept2__BaseUrl` | `https://log-dev.concept2.com/` (pruebas) hasta que Concept2 apruebe la app; luego `https://log.concept2.com/` |
| `Concept2__RedirectUri` | La dirección de vuelta registrada en Concept2: `https://splitbox.codetersolutions.com/v1/concept2/callback` |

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

**Competiciones entre amigos.** Fuera de cualquier box: cualquiera con cuenta crea una con un entreno (como el de un
WOD), una ventana (de un cuarto de hora a un mes) y la regla de intentos, y comparte su **código** de 8 letras y cifras
(sin 0/O ni 1/I/L; da igual mayúsculas, espacios o guiones). Quien lo tiene se une mientras no haya cerrado
(`contest_closed`), hasta 12 personas (`contest_full`); un código que no existe es `not_found`, sin pistas. Solo la ven
quienes están dentro y **solo quien la creó la cambia o la quita**; en cuanto alguien la ha hecho queda congelada como un
WOD (`contest_has_results`). La app sube el resultado con `contestId` y cuenta si es de alguien que está dentro, **leído
del monitor** (a mano no lo aprueba nadie: `contest_manual`), sigue el entreno (`contest_plan`) y se empezó mientras
estaba abierta (`contest_closed`). Salir o quitarla deja los resultados a sus dueños, sin competición.

**Clasificación del WOD.** El resultado que cuenta de cada miembro actual (según sus intentos; los de a mano, cuando un
coach los aprueba): primero los terminados, por tiempo; luego por tramos hechos y lo hecho del último. Los empates
comparten puesto.

**Retos acumulados.** Los crean los coaches entre dos días del box, en metros, calorías o tiempo, con las máquinas
que cuentan y una meta por persona opcional. Suma todo lo compartido con el box esos días en esas máquinas: WOD,
entrenos propios, libres y los de a mano aprobados. La clasificación va del que más al que menos; mi progreso sale
siempre, máquina a máquina, con los días que quedan. En cuanto empieza (llega su primer día en el box) solo se corrigen el nombre y las notas, y puede
terminar más tarde (`challenge_started` si no): lo que cuenta, desde cuándo, las máquinas y la meta ya no cambian.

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
| `GET` | `/v1/me/export` | Todos mis datos (cuenta, perfil, boxes y resultados), para llevármelos |
| `POST` | `/v1/me/delete` | Borrar mi cuenta para siempre (pide la contraseña) |
| `PUT` | `/v1/me/device-key` | La clave pública de este móvil, una vez por sesión: desde entonces sus resultados llegan firmados |
| `GET` | `/v1/me/notices` | Mis avisos (WOD nuevo, me han adelantado, me gusta, alguien entra en mi competición, decisión del coach) |
| `POST` | `/v1/me/notices/read` | Marcar mis avisos como leídos |
| `PUT` | `/v1/me/push` | El token push de este móvil (`android`/`ios`) y el idioma; queda atado a la sesión |
| `POST` | `/v1/me/push/delete` | Deja de mandar push a este móvil |
| `GET` | `/v1/boxes/{boxId}` | El box y mis permisos en él (sus miembros) |
| `PUT` | `/v1/boxes/{boxId}` | Cambiar el nombre (gestor) |
| `PUT` | `/v1/boxes/{boxId}/ranking-default` | Si los WOD y retos nuevos esconden la clasificación hasta que cierran (gestor) |
| `PUT` | `/v1/boxes/{boxId}/age-groups` | Las edades donde empieza cada tramo de las clasificaciones (gestor) |
| `GET` | `/v1/boxes/{boxId}/members` | Miembros; el correo solo lo ven los gestores |
| `POST` | `/v1/boxes/{boxId}/members` | Alta en el box con sus permisos (gestor) |
| `PUT` | `/v1/boxes/{boxId}/members/{userId}/permissions` | Gestionar y entrenar (gestor; nunca sin gestor activo) |
| `POST` | `/v1/boxes/{boxId}/members/{userId}/suspend`, `/reactivate` | Suspender o reactivar en este box (gestor) |
| `POST` | `/v1/boxes/{boxId}/members/{userId}/reset-password` | Contraseña temporal (gestor; solo si no está en otro box) |
| `DELETE` | `/v1/boxes/{boxId}/members/{userId}` | Quitar a alguien (gestor) o salir del box (uno mismo, aunque esté suspendido) |
| `POST` | `/v1/results` | Subir un resultado (201; 200 si ya estaba) |
| `GET` | `/v1/me/results?before=&take=` | Mis resultados, del más nuevo al más viejo, por páginas |
| `GET` | `/v1/me/results/full?before=&take=` | Lo mismo con sus tramos: un móvil nuevo recupera el historial |
| `GET` / `DELETE` | `/v1/results/{id}` | Ver uno (mío o de mi box) / borrar uno mío |
| `PUT` | `/v1/results/{id}/box` | Compartirlo con uno de mis boxes, o dejar de compartirlo |
| `PUT` | `/v1/results/{id}/hidden` | Sacar uno mío de todas las clasificaciones, o volver a enseñarlo (sigue en mi historial) |
| `PUT` / `DELETE` | `/v1/results/{id}/like` | Me gusta en un resultado que puedo ver (nunca en el mío), o quitarlo |
| `PUT` / `GET` | `/v1/results/{id}/photo` | Foto del PM5 (cuerpo `image/jpeg` o `image/png`) |
| `GET` | `/v1/boxes/{boxId}/results?pending=&flagged=&before=&take=` | Resultados compartidos con el box |
| `POST` | `/v1/boxes/{boxId}/results/{id}/review` | Aprobar o rechazar uno a mano (coach, nunca el suyo) |
| `POST` | `/v1/boxes/{boxId}/results/{id}/verdict` | Decidir sobre uno marcado como raro: vale, o fuera de las clasificaciones del box (coach) |
| `PUT` | `/v1/boxes/{boxId}/results/{id}/archived` | Sacar uno erróneo de todo el box, o devolverlo (coach; los resultados nunca se editan) |
| `PUT` | `/v1/boxes/{boxId}/results/{id}/athlete` | Dárselo al atleta del box que lo hizo de verdad, en el móvil de otro (coach) |
| `GET` / `PUT` | `/v1/me/profile` | Mi perfil de atleta |
| `PUT` | `/v1/boxes/{boxId}/time-zone` | Zona horaria del box (gestor) |
| `GET` | `/v1/boxes/{boxId}/wods?from=&to=` | WOD entre dos días del box; sin fechas, los de hoy |
| `GET` | `/v1/boxes/{boxId}/wods/open` | WOD abiertos ahora mismo, el diario primero |
| `GET` | `/v1/boxes/{boxId}/wods/{id}` | Un WOD del box |
| `POST` / `PUT` / `DELETE` | `/v1/boxes/{boxId}/wods[/{id}]` | Planificar, cambiar o quitar un WOD (coach) |
| `GET` | `/v1/boxes/{boxId}/wods/{id}/ranking?sex=&age=&weight=&origin=` | Clasificación del WOD |
| `GET` | `/v1/boxes/{boxId}/challenges[/{id}]` | Retos del box |
| `POST` / `PUT` / `DELETE` | `/v1/boxes/{boxId}/challenges[/{id}]` | Crear, cambiar o quitar un reto (coach) |
| `GET` | `/v1/boxes/{boxId}/challenges/{id}/ranking?sex=&age=&weight=` | Clasificación del reto y mi progreso |
| `GET` | `/v1/contests[/{id}]` | Mis competiciones entre amigos (las abiertas y las cerradas hace menos de 30 días) |
| `POST` / `PUT` / `DELETE` | `/v1/contests[/{id}]` | Crear, cambiar o quitar una competición (solo quien la creó) |
| `POST` | `/v1/contests/join` | Unirse con el código que compartió quien la creó (con el límite de intentos de inicio de sesión) |
| `POST` | `/v1/contests/{id}/leave` | Salir de una competición (quien la creó no sale: la quita) |
| `GET` | `/v1/contests/{id}/ranking` | Clasificación entre amigos y quién falta por hacerlo |
| `GET` | `/v1/global` | WOD y retos para todos los boxes, y en cuáles estoy apuntado |
| `POST` | `/v1/global/wods/{id}/join` | Apuntarme a un WOD global |
| `POST` | `/v1/global/challenges/{id}/join`, `/leave` | Apuntarme a un reto global, o salir |
| `GET` | `/v1/global/challenges/{id}/ranking` | Clasificación del reto global (entre los apuntados) |
| `GET` | `/v1/platform/accounts?email=` | Buscar una cuenta |
| `POST` | `/v1/platform/accounts/{id}/block`, `/unblock`, `/revoke-sessions`, `/reset-password` | Con motivo |
| `GET` / `POST` | `/v1/platform/boxes` | Los boxes (nombre, gente, gestores, suspendido) / crear uno con su gestor |
| `POST` | `/v1/platform/boxes/{boxId}/managers` | Darle gestor a un box que se ha quedado sin ninguno |
| `POST` | `/v1/platform/boxes/{boxId}/suspend`, `/reactivate` | Suspender o reactivar un box |
| `GET` / `POST` | `/v1/platform/admins` | Admins de plataforma / hacer admin a una cuenta |
| `POST` | `/v1/platform/admins/{id}/revoke` | Quitarle el admin a otro |
| `POST` / `PUT` | `/v1/platform/global/wods[/{id}]`, `/v1/platform/global/challenges[/{id}]` | Crear o cambiar un WOD o reto global |
| `POST` | `/v1/platform/global/wods/{id}/delete`, `/v1/platform/global/challenges/{id}/delete` | Quitar un WOD o reto global |
| `GET` / `PUT` | `/v1/platform/backup` | Destino de las copias (nunca se devuelve su secreto) / cambiarlo |
| `GET` | `/health/live`, `/health/ready` | Salud (sin token) |

Aparte, `/internal/backup` (`GET` y `POST /report`) solo responde en el puerto interno de la pila y con el token
que ella misma genera: es por donde el contenedor de copias pide el destino y avisa de cada copia. Desde fuera no
existe.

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

En una máquina con [ahora-cenit](https://github.com/AHORAFLX/ahora-cenit) ya están Portainer y el registry Docker
privado. El servidor va en un stack propio y aislado: su imagen del registry, su PostgreSQL y su túnel de Cloudflare.

**1. La imagen.** El workflow `Server image` construye `server/Dockerfile` y la sube a
`registry.tudominio.com/splitbox/server` con las etiquetas `latest` (main), `sha-…` y la versión de cada tag
`server-v1.2.3`. Pon en GitHub (Settings › Secrets › Actions):

| Secreto | Valor |
|---|---|
| `SPLITBOX_REGISTRY` | `registry.tudominio.com` (sin `https://`) |
| `SPLITBOX_REGISTRY_USER` / `SPLITBOX_REGISTRY_PASSWORD` | Un usuario del registry (el `admin` de cenit o uno para CI) |
| `SPLITBOX_PORTAINER_WEBHOOK` | Opcional: el webhook del stack, para que cada cambio en main se despliegue solo |

Sin esos secretos el workflow solo compila la imagen. El registro DNS del registry tiene que ir en **Solo DNS** (nube
gris): por el proxy de Cloudflare las subidas de más de 100 MB fallan.

**2. El stack.** Todo va en un stack propio de Portainer, `deploy/portainer-stack.yml`, en redes privadas suyas:

| Contenedor | Qué es | Quién llega a él |
|---|---|---|
| `cloudflared` | El túnel de Cloudflare: la única entrada, con el HTTPS | Nadie: solo sale hacia Cloudflare |
| `server` | La API | Solo `cloudflared` |
| `database` | PostgreSQL | Solo `server`; no tiene salida |

No usa Traefik ni la red `proxy` compartida de cenit: ningún otro stack de la máquina lo ve. En Portainer:
*Registries* (si el registry aún no está), luego *Stacks › Add stack*, pega el fichero y rellena sus variables:

| Variable | Ejemplo |
|---|---|
| `SPLITBOX_IMAGE` | `registry.tudominio.com/splitbox/server:latest` |
| `TUNNEL_TOKEN` | El token del túnel (Zero Trust › *Networks › Tunnels* › el túnel › instalar conector: lo que va tras `--token`) |
| `BOOTSTRAP_BOX_NAME`, `BOOTSTRAP_ADMIN_EMAIL`, `BOOTSTRAP_ADMIN_NAME` | El primer box y quien lo gestiona |
| `BOOTSTRAP_PLATFORM_ADMIN_EMAIL`, `BOOTSTRAP_PLATFORM_ADMIN_NAME` | El admin de plataforma (puede ser el mismo correo) |
| `EMAIL_*` | Opcional, para los códigos de contraseña olvidada |

No hay que inventar ni pegar ninguna otra contraseña ni clave: la primera vez el stack genera la contraseña de la base
de datos (volumen `secrets`) y el servidor su clave de firma de tokens (volumen `keys`), y las reutilizan siempre.
Al arrancar aplica las migraciones y crea el box y los admins. **Las contraseñas temporales salen una sola vez en el
log del contenedor `server`** (Portainer › el contenedor › *Logs*); hay que cambiarlas al entrar. Volver a arrancar no
crea nada más.

**3. El nombre en Cloudflare.** En Zero Trust › *Networks › Tunnels* › el túnel › *Public Hostname* › *Add*:
`splitbox.tudominio.com` con servicio `http://server:8080`, sin opciones de TLS. Cloudflare pone el HTTPS; no hace
falta abrir puertos ni redirecciones, y el servidor ve la IP real de cada cliente (cloudflared se la pasa). Se pueden
publicar varios nombres hacia el mismo servicio (por ejemplo el antiguo y uno nuevo) mientras se cambia de dominio.

**4. La app.** En *Ajustes › Cuenta*, servidor `splitbox.tudominio.com`: solo el dominio, la app añade `https://` y
`/api/v1`.

**Actualizar**: la imagen nueva llega al registry y Portainer la despliega con *Pull and redeploy* (o solo, con el
webhook). Las migraciones se aplican al arrancar.

### Copias de seguridad

El servicio `backup` del stack copia la base de datos al arrancar y cada día a `BACKUP_TIME` (03:30 por defecto, hora
de `BACKUP_TZ`). Cada copia va cifrada (AES-256, clave derivada de `BACKUP_PASSPHRASE` con PBKDF2) a su volumen
`backups`, que guarda las últimas 7, y si hay `BACKUP_REMOTE`, también a la nube, donde se guardan 30 días. Sin la
frase no se puede leer ninguna copia: guárdala en tu gestor de contraseñas, fuera del servidor.

**Desde la app (lo normal)**: *Ajustes → Plataforma → Copias de seguridad*, con una cuenta de administrador de
plataforma. Elige el destino (WebDAV como Nextcloud o un NAS, almacenamiento compatible con S3 como Backblaze B2 o
Wasabi, o SFTP), escribe la dirección (https), el usuario, la contraseña o clave, la carpeta y cuántos días guardar.
La contraseña se guarda cifrada con una clave que solo tiene el servidor y no vuelve nunca a la app; cada cambio pide
un motivo y queda en la auditoría. El contenedor `backup` la pide al servidor antes de cada copia por su puerto
interno (8081, que solo ve la red privada del stack, con un token que el stack genera) y le cuenta cómo fue: en la
misma pantalla sale la última copia buena y el último mensaje. La frase `BACKUP_PASSPHRASE` sigue solo en Portainer:
aunque alguien cambiara el destino, solo se llevaría archivos cifrados.

**Desde Portainer (Google Drive, OneDrive, Dropbox…, que piden autorizar en el navegador)**: con
[rclone](https://rclone.org/overview/). Si en la app no hay destino activo, se usa este:

1. En tu ordenador, instala rclone y ejecuta `rclone config`: *n* (nuevo remoto), nombre `nube`, el proveedor, y deja
   que abra el navegador para autorizarlo. En Google Drive elige el alcance `drive.file` (solo ve lo que crea rclone).
2. Comprueba que va: `rclone mkdir nube:splitbox-copias` y `rclone lsd nube:`.
3. Saca la configuración en una línea: `rclone config show nube` para verla y
   `base64 -w0 ~/.config/rclone/rclone.conf` (en Windows: `[Convert]::ToBase64String([IO.File]::ReadAllBytes("$env:APPDATA\rclone\rclone.conf"))`).
4. En Portainer, variables del stack: `RCLONE_CONFIG_BASE64` = esa línea, `BACKUP_REMOTE` = `nube:splitbox-copias`,
   `BACKUP_PASSPHRASE` = una frase larga tuya. *Update the stack*.
5. En el log del contenedor `backup` sale «copy made» y «uploaded to the cloud».

**Recuperar una copia**: descárgala de la nube (o del volumen `backups`) y, con la misma frase:

```bash
docker exec -e BACKUP_PASSPHRASE='…' <stack>-backup-1 splitbox-restore /backups/splitbox-AAAAMMDD-HHMMSS.dump.enc /backups/restore.dump
docker cp <stack>-backup-1:/backups/restore.dump . && docker cp restore.dump <stack>-database-1:/tmp/
docker exec <stack>-database-1 pg_restore --clean --if-exists --no-owner -U splitbox -d splitbox /tmp/restore.dump
```

Guarda también el volumen `secrets` (la contraseña generada de la base de datos) si vas a mover el stack de máquina; en
una restauración en el mismo stack no hace falta.

**Con el SQL Server común de cenit** en vez de PostgreSQL: quita el servicio `database`, une el servidor a la red
`cenit_sql` y usa `Database__Provider=SqlServer` con
`Server=cenit-sqlserver;Database=Splitbox;User Id=splitbox;Password=…;TrustServerCertificate=True`, con un usuario
propio que solo sea dueño de esa base de datos, nunca `sa`.

## Pruebas

```bash
dotnet test server/ErgApp.Server.slnx
```
