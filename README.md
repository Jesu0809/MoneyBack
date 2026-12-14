# MoneyBack

Finanzas personales para quienes ahorran en pareja. Los gastos entran solos desde los mensajes del banco, la app
aprende en qué categoría va cada comercio y avisa antes de pasarse del presupuesto.

**En producción:** https://homelab.tail7257ae.ts.net · **Estado:** https://homelab.tail7257ae.ts.net/estado/

<p>
  <img src="docs/mb-dia.jpg" width="250" alt="Día a día: saldo y gastos que entraron solos">
  <img src="docs/mb-hogar.jpg" width="250" alt="Hogar: metas y presupuesto compartido">
  <img src="docs/mb-reportes.jpg" width="250" alt="Reportes del mes">
</p>

## Qué hace

- **Registro automático de gastos.** Un atajo de iOS lee los SMS de Davivienda y las notificaciones de Nu y los envía
  a la API con un token propio. No hay que anotar nada a mano.
- **Clasificación que aprende.** Al corregir la categoría de un comercio, se guarda la regla y se reclasifican los
  gastos anteriores que seguían sin clasificar, sin pisar lo que la persona clasificó a mano.
- **Topes con avisos push** al 80 % y al pasarse, una vez por categoría y por mes.
- **Vivienda:** responde "¿hasta cuánto podemos comprar?" con subsidios VIS / Mi Casa Ya y cifras del mercado
  colombiano, fechadas y con fuente.
- **Cuentas seguras:** JWT con refresco, roles, recuperación de contraseña con código al correo y bloqueo tras 5
  intentos fallidos. Política de datos según la Ley 1581 de 2012.

## Tecnología

| Capa | Herramientas |
|---|---|
| Frontend | Blazor WebAssembly (.NET 10), PWA instalable con notificaciones push |
| Backend | ASP.NET Core Minimal API, EF Core, PostgreSQL 17 |
| Pruebas | 450 pruebas: xUnit + `WebApplicationFactory` (API) y bUnit (interfaz) |
| Infraestructura | Docker Compose, nginx, Tailscale Funnel (HTTPS), servidor propio |
| Operación | CI/CD propio, health checks, reinicio automático, respaldos nocturnos, página de estado pública |

## Cómo se despliega

Cada push a `main` dispara el pipeline:

1. Copia limpia del commit → corre las 450 pruebas en un contenedor con el SDK de .NET.
2. Si pasan, reconstruye las imágenes de la API y del frontend y las reinicia.
3. Espera a que `/health` responda; si no, **vuelve sola a la versión anterior**.
4. Avisa el resultado por Telegram.

Un vigilante revisa la app cada 5 minutos desde dentro y desde internet, la reinicia si deja de responder y alimenta
la [página de estado](https://homelab.tail7257ae.ts.net/estado/).

## Correr en local

```bash
# Requiere .NET 10 SDK y Docker
docker run -d --name mb-db -e POSTGRES_USER=moneyback -e POSTGRES_PASSWORD=dev -p 5432:5432 postgres:17
dotnet user-secrets set "Jwt:ClaveSecreta" "$(openssl rand -base64 48)" --project src/MoneyBack.Api
dotnet run --project src/MoneyBack.Api
dotnet run --project src/MoneyBack.Web

# Pruebas
TZ=America/Bogota dotnet test src/MoneyBack.Api.Tests
dotnet test src/MoneyBack.Web.Tests
```

## Autor

Jesús Nuncira · [Portafolio](https://homelab.tail7257ae.ts.net/portafolio/) ·
[LinkedIn](https://www.linkedin.com/in/jesus-nuncira-074304266)
