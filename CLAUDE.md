# MoneyBack

PWA de finanzas personales para una pareja que ahorra para su apartamento en
Bogotá. Jesús y su pareja la usan a diario; **no es un proyecto de práctica,
es la app con la que manejan su plata de verdad.**

## Cómo está armado

- `src/MoneyBack.Web` — Blazor WebAssembly, servido por nginx (`moneyback-web`).
- `src/MoneyBack.Api` — ASP.NET Core Minimal API (`moneyback-api`), EF Core sobre Postgres 17 (`moneyback-db`).
- `src/MoneyBack.Api.Tests` — xUnit + `WebApplicationFactory` + EF InMemory.

Todo corre en Docker en el servidor de Jesús (`~/stacks/moneyback`) y sale a internet por Tailscale Funnel:
https://homelab.tail7257ae.ts.net. El esquema de la base es `~/stacks/moneyback/esquema.sql` (la app no migra sola).

**Desplegar = hacer push a `main` en Gitea.** `~/bin/desplegar-moneyback.sh` (cron cada 5 min) ve el commit nuevo,
corre las pruebas de los dos proyectos, reconstruye api y web desde `~/stacks/moneyback/codigo`, espera a que
`/health` responda y, si no, vuelve sola a la imagen anterior. Avisa por Telegram. Historial en
`~/.local/state/despliegue-moneyback.log`. Las pruebas de la API necesitan `Jwt:ClaveSecreta` en user-secrets
(el script monta una clave de mentira) y `TZ=America/Bogota`.

## Reglas que no se rompen

**Nunca correr `dotnet ef database update` contra producción sin que Jesús lo
autorice explícitamente.** Las migraciones se generan, se muestran y se
esperan.

**Avisar antes de desplegar.** La app está en uso y un push a `main` la
reinicia en menos de 5 minutos (unos segundos sin servicio): no empujar a
`main` sin que Jesús lo sepa. Para trabajo a medias, usar otra rama.

**`dotnet build` en la raíz NO compila los `.razor`.** Dice "correcta" y deja
pasar errores del frontend. Hay que compilar el proyecto Web explícito:
`dotnet build src/MoneyBack.Web`. Ya se escapó más de un error así.

**Las pruebas usan EF InMemory**, que evalúa en memoria consultas que Postgres
no sabría traducir. Ante una consulta LINQ dudosa, verificarla con
`ToQueryString()` sobre un contexto configurado con `UseNpgsql` (no hace falta
conectarse).

**Fechas: `HoraColombia` o nada.** Postgres guarda `timestamp with time zone`
y solo acepta `DateTimeKind.Utc`; `TimeZoneInfo.ConvertTimeFromUtc` devuelve
`Unspecified`. Mezclar las dos cosas no falla al compilar y EF InMemory no lo
ve —solo Postgres—, así que llega a producción intacto: el resumen semanal
llevaba desde que se escribió muriendo en su primera consulta, cada domingo,
sin enviar uno solo. La regla es `HoraColombia.Hoy()` para razonar sobre el
calendario de acá y `AInstanteUtc`/`InicioDelDiaUtc`/`InicioDelMesUtc` para
todo lo que toque una consulta o una columna. `HoraColombiaTests` tiene un
linter que revisa que ningún servicio arme fechas por su cuenta.

## Convenciones

Entidades mutables en `Models/<Feature>/`, DTOs como records posicionales en
`Dtos/<Feature>Dtos.cs`, endpoints como métodos de extensión `MapXEndpoints()`
registrados uno por línea en `Program.cs`, `principal.GetUsuarioId()` para el
usuario actual, `Results.Forbid()` para dueño equivocado. Migraciones con
nombre en español PascalCase.

Todo el texto que ve el usuario va en español de Colombia. Los comentarios
también, y explican **por qué** algo es así —sobre todo cuando la decisión
protege contra un error concreto— no qué hace la línea.

## Lo que hay que entender del producto

**Los gastos entran solos.** Un atajo de iOS lee los SMS de Davivienda y las
notificaciones de Nu y llama a `/api/atajos/registrar-texto` con un token
propio (no JWT). Ese es el corazón de la app: si eso falla, nadie se entera
hasta que cuadra cuentas.

**La app aprende dónde va cada comercio.** Corregir la categoría de un gasto
del banco guarda esa relación y arrastra los anteriores del mismo sitio que
seguían sin clasificar. Nunca pisa lo que la persona ya clasificó a mano.

**"Sin clasificar" es una categoría real**, no un descarte: existe para que
los gastos que entran solos pidan atención en vez de esconderse en "Otros".

**Los topes avisan por push** al 80% y al pasarse, una vez por categoría y
por mes. Más avisos y la persona silencia la app.

**La sección Vivienda** responde "¿hasta cuánto podemos comprar?" con cifras
reales del mercado colombiano. Viven en `Domain/Subsidios/ParametrosVivienda.cs`,
**fechadas y con fuente**, y la fecha se le muestra al usuario. Cambian cada
año; una cifra vieja presentada como actual puede arruinar una compra de cien
millones.

## Pruebas

Dos proyectos: `MoneyBack.Api.Tests` (xUnit + `WebApplicationFactory` + EF
InMemory) y `MoneyBack.Web.Tests` (bUnit). El segundo arma el mismo árbol de
servicios que `Program.cs` —incluido `FallosDeRedHandler`, sin el cual las
pruebas ven excepciones de red que en la app nunca ocurren— y reemplaza el
cable por `ServidorFalso`, que serializa JSON de verdad para que la
deserialización también quede cubierta.

`CoherenciaVisualTests` vigila reglas que ningún compilador revisa y que ya
fallaron una vez: que todo `<Icon Name>` exista (hay un `default` que dibuja
un círculo vacío, así que un nombre mal escrito no rompe nada), que toda
`var(--color-…)` esté definida (una var() indefinida invalida la declaración
entera y el borde simplemente no se pinta), que el tema oscuro redefina todo
lo del claro, que ningún `Api.Eliminar…Async` se salte la hoja de
confirmación, y que no haya datos personales en los marcadores de posición.

Cuidado con cambiar `CurrentCulture` dentro de una prueba async: al primer
await el cambio se queda pegado en el hilo del pool y contamina lo que corra
después. Hacerlo en un `Thread` propio (ver `CulturaTests`).

## Dónde vive cada cosa

En el servidor de la casa (Chía): la API responde /health en ~1 ms y la app abre en ~0,6 s. Antes vivía en Fly.io
(Virginia) con la base en Neon (Ohio) y cada petición costaba 0,12–0,30 s desde Bogotá. Los datos de esa época se
dieron por perdidos.
