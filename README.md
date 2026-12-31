<img src="assets/iconos/shared-dotnet.svg" width="64" alt="Icono de shared-dotnet">

# Controles compartidos para APIs ASP.NET Core

Cinco paquetes NuGet con los controles que repiten todas las APIs de este portfolio: cabeceras de seguridad, CORS cerrado por defecto, validación de tokens, límite por IP, ProblemDetails, HTTPS con HSTS, endpoint de salud, el cliente del contrato de la cola de eventos, el bucle que la consume y la observabilidad de ese recorrido. La lógica vive aquí una vez; cada API la instala y la fija por versión.

> **Estado:** Validado (2026-11-30). Los cinco paquetes están publicados en el feed. `LL.Security` va por `0.5.0`: `0.2.0` añadió la política de contenido ([ADR 0004](docs/adr/0004-csp-en-el-paquete.md)), `0.3.0` apagó la cabecera `Server` de Kestrel ([ADR 0005](docs/adr/0005-cabecera-server-en-el-paquete.md)) y `0.4.0` la política por permiso y el emisor local de prueba ([ADR 0006](docs/adr/0006-permisos-por-politica-y-emisor-local.md)); `0.5.0` no toca `src/LL.Security` y solo sube `Microsoft.IdentityModel.*` a `8.23.0`, y se publicó para estrenar la prueba de consumo del paquete en el pipeline. `LL.Hosting` `0.1.0` cubre ProblemDetails, HTTPS y salud. `LL.Eventos.Client` `0.1.1` lee los nombres `snake_case` del contrato, corrección que llega con el worker ([ADR 0008](docs/adr/0008-worker-de-consumo.md)). `LL.Eventos.Worker` `0.1.1` consume esa versión ([ADR 0008](docs/adr/0008-worker-de-consumo.md)). `LL.Observabilidad` `0.1.1` une los nombres de trazas y métricas ([ADR 0009](docs/adr/0009-observabilidad-compartida.md)) con las duraciones de fase y las señales de reentrega y lease vencido ([ADR 0010](docs/adr/0010-duraciones-y-reentregas.md)). `EcommerceApi` fija `LL.Hosting` `0.1.0` y `LL.Security` `0.3.0`; sus checks pasan en el [run 45411139036](https://github.com/lanuzalorenzo/lab-api-local-azure/actions/runs/45411139036) (2026-11-24).

Un control que vive en un documento depende de que cada equipo lo lea y lo copie bien. Uno que vive en un paquete se instala, se versiona y se audita una sola vez. Con un servicio la diferencia es pequeña; con veinte, es la diferencia entre revisar veinte copias a mano y revisar el original.

## Línea base

Qué debe tener toda aplicación del portfolio, dónde vive cada control, cómo se monta y cómo se prueba: [`docs/linea-base.md`](docs/linea-base.md). Cada aplicación declara su estado en su `AGENTS.md` §Línea base.

## Paquetes

| Paquete | Qué aporta | Control que sustituye |
|---|---|---|
| `LL.Security` | Cabeceras de seguridad con la `Server` de Kestrel apagada, política de contenido, CORS sin orígenes por defecto, JWT endurecido, política por permiso y límite por IP | OWASP API8, API4 y API5 |
| `LL.Hosting` | ProblemDetails, redirección a HTTPS con HSTS y salud anónima | Errores sin formato estable y sonda con token |
| `LL.Eventos.Client` | Publicar, reclamar, ack y nack sobre el contrato v1, con identificador ULID como clave de idempotencia y reintento de la publicación | Un cliente HTTP distinto en cada consumidor de la cola |
| `LL.Eventos.Worker` | Bucle de consumo con concurrencia acotada, ack con el hash del commit, nack con motivo, apagado que devuelve el lease y sonda de atasco | Un bucle copiado en cada consumidor, con leases vencidos o entregas retenidas al apagar |
| `LL.Observabilidad` | Fuente única de trazas y métricas con los nombres de la cola, correlación por `evento.id`, tramos hijos opcionales del recorrido, propagación W3C entre publicar y ack y registro que no copia la carga | Nombres de telemetría y líneas de registro distintos en cada consumidor |

El prefijo `LL` es el monograma —dos eles—, no una abreviatura suelta. El feed de GitHub Packages añade el propietario a la ruta, así que un identificador corto no queda expuesto a que otro publicador use el mismo.

Cada uno lleva sus propias pruebas: el paquete no se apoya en las del consumidor.

## Cómo se usa

### `LL.Eventos.Client`

```csharp
var http = new HttpClient { BaseAddress = new Uri("https://eventos.example/") };
var cliente = new EventosClient(http, new EventosClientOptions { Reintentos = 2 });

var evento = await cliente.PublishAsync("pedido.creado", new { pedido = 42 });
var siguiente = await cliente.ClaimAsync("pedido.creado");

if (siguiente is not null)
{
    await cliente.AckAsync(siguiente.Id, hashDelCommit, siguiente.Intentos);
}
```

La publicación sin identificador genera un ULID; con identificador, repetirla es idempotente. El cliente exige un `HttpClient` con `BaseAddress` y no registra el transporte por su cuenta.

El `0.1.0` no leía los nombres `snake_case` de la respuesta: las fechas y el lease llegaban vacíos. `0.1.1` los lee; si sigues fijado a `0.1.0`, no interpretes `PublicadoEn` ni `LeaseHasta` del paquete instalado.

### `LL.Eventos.Worker`

```csharp
services.AddSingleton(new EventosClient(http, new EventosClientOptions()));
services.AddEventosWorker<MiManejador>(opciones =>
{
    opciones.Tipo = "pedido.creado";
    opciones.ConcurrenciaMaxima = 4;
});

public sealed class MiManejador : IEventosHandler
{
    public async Task<string> HandleAsync(Evento evento, CancellationToken cancelacion)
    {
        // Aplica el cambio y devuelve el hash del commit.
        return hashDelCommit;
    }
}
```

El worker reclama una entrega por conversación y cierra con `AckAsync(id, hash, evento.Intentos)`; si el manejador falla, devuelve el motivo con `NackAsync`. El manejador se resuelve en un alcance por entrega, así que puede depender de servicios con ámbito. Al apagarse deja de reclamar, espera `TiempoDeApagado` a lo empezado y devuelve con nack lo que no terminó, para no retener el lease hasta que venza. `SondaDeCola.Estado` dice si una entrega lleva abierta más que su lease; una cola vacía no es un atasco.

### `LL.Observabilidad`

```csharp
builder.Services.AddLogging();
builder.Services.AddObservabilidad();

using var publicacion = telemetria.Publicar(id, tipo);
var sobre = publicacion is null ? null : Propagacion.Capturar(publicacion, id);

if (sobre is not null)
{
    using var acuse = telemetria.Continuar(Nombres.Ack, sobre);
    using var aplicar = telemetria.MedirAplicar(sobre.EventoId);
    telemetria.Aplicados.Add(1);
}
```

La fuente y el medidor se llaman `EventosApi`; los contadores de transición son `eventos.publicados`, `eventos.reclamados`, `eventos.aplicados`, `eventos.fallidos` y `eventos.muertos`, y las actividades llevan `evento.id`. Los contadores de señal `eventos.reentregas` y `eventos.leases.vencidos` y los histogramas `evento.aplicar.duracion`, `evento.exportar.duracion`, `evento.comprobar.duracion` y `evento.commitear.duracion` amplían la instrumentación. Los tramos opcionales `evento.aplicar`, `evento.exportar`, `evento.comprobar` y `evento.commitear` cuelgan de la entrega. `RegistroDeEventos` escribe el identificador, el tipo y el intento, nunca la carga ni el mensaje de la excepción. El registro de logs y el exportador son del consumidor; el paquete solo declara los instrumentos. El detalle, los límites y el estado están en el [README del paquete](src/LL.Observabilidad/README.md).

### `LL.Security` y `LL.Hosting`

```csharp
builder.Services.AddDenyByDefaultCors(builder.Configuration);
builder.Services.AddHardenedJwtBearer(options =>
{
    options.Authority = builder.Configuration["AzureAd:Authority"]!;
    options.Audience = builder.Configuration["AzureAd:Audience"]!;
});
builder.Services.AddRemoteIpRateLimiting();
builder.Services.AddApiProblemDetails();
builder.Services.AddApiHealthChecks();
builder.Services.AddPermissionPolicies();

var app = builder.Build();

app.UseSecurityHeaders(new SecurityHeadersOptions
{
    // Una API que solo devuelve datos no carga ni incrusta nada.
    Csp = ContentSecurityPolicy.DenyAll(),
});
app.UseApiProblemDetails();
app.UseApiTransportSecurity(app.Environment);
app.UseCors("ApiCors");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapApiHealthChecks();
app.MapGroup("/orders").RequirePermission("orders.read");
```

El orden importa: las cabeceras se aplican cuando la respuesta empieza a escribirse, así que también llegan a los 500 que genera el manejador de excepciones; el manejador va antes que el resto del pipeline de la aplicación. La misma llamada apaga `Server` en las opciones de Kestrel, que por defecto anuncian el servidor web; se desactiva con `SuppressServerHeader = false`, el apagado gana aunque se llame dos veces y no alcanza a IIS, nginx ni a un proxy delante.

La política de contenido se compone por directivas y se escribe en la misma pasada:

```csharp
var options = new SecurityHeadersOptions
{
    Csp = new ContentSecurityPolicy()
        .Add("default-src", "'self'")
        .Add("img-src", "'self'", "https://cdn.example")
        .Add("upgrade-insecure-requests"),
};
```

`Add` valida el nombre y los valores, admite directivas sin valor y sustituye la directiva si ya existía; `ReportOnly` cambia la cabecera a la de informe y debe quedar fijado antes de registrar el middleware. El paquete no impone una política: la de una API JSON y la de una aplicación web no coinciden. `DenyAll()` es el atajo para la API. Si la respuesta ya trae la cabecera, se respeta; si `Headers` y la política la definen a la vez, el arranque falla en vez de elegir una en silencio.

`AddHardenedJwtBearer` exige emisor y audiencia reales y falla al arrancar si faltan. Un servicio que arranca con marcadores y descubre el fallo en la primera petición autenticada es un servicio que ya está en producción mal configurado. La prueba del paquete cubre esa configuración; la validación efectiva de un token la ejerce el consumidor contra su emisor.

`AddPermissionPolicies` registra un proveedor que sirve una política por permiso: `RequirePermission("orders.read")` exige `permission:orders.read` y responde 401 sin token y 403 con un token válido sin ese permiso. No hay lista de permisos que mantener, y una errata en el endpoint deniega en vez de abrir. El prefijo `permission:` queda reservado: una política con ese nombre es un error explícito. El registro sustituye al proveedor de políticas y no se combina con otro propio, pero las políticas que el consumidor declare en `AuthorizationOptions` se siguen resolviendo. El claim es una opción: `permissions` por defecto y, con roles de Entra ID y el mapeo de claims activo, `ClaimTypes.Role`.

Para pruebas y desarrollo local, `AddLocalJwtBearer` monta el mismo esquema con los mismos parámetros de validación, pero contra un `LocalJwtIssuer` en memoria: sin autoridad remota, con una clave aleatoria por instancia y cinco minutos de vigencia por token. `CreateTokenWithPermissions(["orders.read"])` produce el token que la prueba necesita; la clase no sustituye a la validación del tenant, que se sigue probando en el consumidor.

## Criterio: qué entra y qué no

Un control entra en un paquete cuando se cumple una de dos condiciones:

1. Lo necesita un segundo consumidor real.
2. Su valor por defecto es una decisión de seguridad, y se extrae a la primera para que nadie la reimplemente mal.

No entra nada con reglas de negocio ni acceso a datos. `EcommerceApi.Domain`, la persistencia y los casos de uso se quedan en la API: son de esa aplicación, no de la plataforma. El detalle está en [ADR 0001](docs/adr/0001-scope-and-extraction-criteria.md).

## Versionado

- Cada paquete tiene su versión. No se publica el repositorio entero con un número.
- Una versión publicada no se reescribe: un cambio incompatible sube el número mayor del paquete y deja nota de migración.
- El consumidor fija la versión exacta y la sube cuando publica una nueva: Dependabot propone el cambio y su CI lo valida. Un rango flotante esconde la actualización dentro del `restore` y deja el cambio sin revisar.

El criterio completo está en [ADR 0002](docs/adr/0002-versioning-and-feed.md).

## Publicación

Los paquetes van a GitHub Packages, en el feed del propietario del repositorio. No hace falta cuenta externa ni clave de larga vida: el pipeline usa el token del propio flujo, con permiso `packages: write` y solo en el job de publicación.

El consumidor añade el feed y las credenciales en su `nuget.config`:

```xml
<packageSources>
  <add key="github" value="https://nuget.pkg.github.com/lanuzalorenzo/index.json" protocolVersion="3" />
</packageSources>
<packageSourceCredentials>
  <github>
    <add key="Username" value="%GITHUB_ACTOR%" />
    <add key="ClearTextPassword" value="%GH_PACKAGES_TOKEN%" />
  </github>
</packageSourceCredentials>
```

GitHub Packages exige autenticación incluso para leer paquetes públicos. El consumidor exporta el PAT como `GH_PACKAGES_TOKEN`, no como `GITHUB_TOKEN`: `gh` y Git leen esta última como la credencial de la sesión y un token sin `repo` deja los `push` en `403`. En CI, `secrets.GITHUB_TOKEN` se mapea a `GH_PACKAGES_TOKEN` en el job que restaura.

Si algún día el paquete debe instalarse sin credenciales, el destino es nuget.org, con el prefijo reservado y una decisión escrita.

Antes del push, el job empaqueta solo el proyecto del tag y prueba el `.nupkg` en un proyecto limpio: lo instala desde el feed local, resuelve las dependencias `LL.*` desde GitHub Packages con el token del flujo, lo compila y ejecuta un programa que carga el ensamblado y sus dependencias. No llama a la API del paquete: comprueba que se instala y arranca. Si falla, el tag se queda sin publicar. Para `worker/v*`, antes de restaurar el resto comprueba que `LL.Eventos.Client` de la misma versión exacta está en el feed; si falta, el tag falla sin publicar y remite a publicar primero `eventos/v*`. El mismo job admite un lanzamiento manual con el tag como entrada: recorre todo hasta el push y se detiene antes, para validar el pipeline con una versión que aún no exista.

## Verificación

```bash
dotnet restore SharedDotnet.sln
dotnet build SharedDotnet.sln -c Release --no-restore
dotnet test SharedDotnet.sln -c Release --no-build --no-restore
dotnet format SharedDotnet.sln --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

El CI reutiliza el workflow `dotnet.yml` de `lanuzalorenzo/core` para la compilación, el formato y las pruebas, escanea el historial completo con Gitleaks y comprueba la cabecera y los estados de la documentación con `check-docs`. Un cambio está listo cuando el pipeline pasa en verde.

Licencia: MIT.
