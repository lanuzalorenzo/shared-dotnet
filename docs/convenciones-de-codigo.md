# Convenciones de código

Un cambio se entiende cuando otra persona puede leerlo sin preguntar por qué está así. Como en una cocina ordenada: cada utensilio en su sitio, cada paso con un motivo, y nada guardado «por si acaso». Esta guía fija las prácticas que siguen las aplicaciones, paquetes y plantillas del portfolio; la línea base de seguridad vive en [`linea-base.md`](linea-base.md) y cada repositorio concreta lo suyo en su `AGENTS.md`.

## Alcance

Se aplica a todo el código propio en .NET (aplicaciones, bibliotecas y plantillas) y sirve de criterio para scripts y automatizaciones. Cada `AGENTS.md` puede añadir detalle o endurecer una regla; no la contradice ni la debilita.

## DDD pragmático

- Cuatro capas con dependencias en un solo sentido: `Domain` sin dependencias, `Application` solo con `Domain`, `Infrastructure` con ambas, y el host compone todo. La regla se comprueba con pruebas de arquitectura, no solo con un diagrama.
- Las reglas de negocio e invariantes viven en `Domain`. Los agregados no exponen `set` públicos: cambian de estado por métodos que validan. Los objetos de valor existen cuando hay una regla que proteger y no por ceremonia.
- `Application` orquesta casos de uso y declara los puertos (interfaces) que necesita, propiedad del consumidor; `Infrastructure` implementa los adaptadores. `Domain` y `Application` no conocen EF Core, HTTP, el proveedor de base ni el host.
- El host solo registra dependencias, configura el pipeline y expone los endpoints; los controladores llaman a casos de uso, nunca a tipos de `Infrastructure`.
- Sin `MediatR`, `AutoMapper`, CQRS genérico, repositorio genérico ni capas vacías mientras no resuelvan un problema real; si se añaden, se justifican con un ADR. El modelo no puede ser anémico: la lógica no vive en DTOs ni en controladores.
- Los DTOs de contrato viven en el borde (capa de contrato compartida o `Application`), se separan de las entidades y se mapean de forma explícita. La validación de forma se hace en el borde y las invariantes en el dominio; no se usan `DataAnnotations` dentro del dominio.
- Los casos de uso que escriben y comprueban antes de guardar usan una transacción explícita; la idempotencia y la concurrencia se resuelven donde corresponde, no con cerrojos en memoria.

## SOLID y composición

- Cada clase tiene una responsabilidad y un motivo para cambiar. Métodos y clases cortos; si cuesta nombrar la clase sin «y», probablemente son dos.
- Las dependencias entran por constructor. No hay service locator, contenedor estático ni estado mutable compartido. La composición se hace una sola vez, en el host o en la extensión de registro del paquete.
- Las interfaces son pequeñas y del consumidor. No se crea una interfaz por cada clase si no hay un borde que aislar o un doble de prueba que lo necesite.
- Preferir composición frente a herencia. Las variantes de una regla van por estrategia o delegación, con las reglas puras y probadas por separado.
- Las opciones de configuración se enlazan a opciones tipadas y se validan al arrancar; sin valores reales ni credenciales en el código.

## Pruebas y TDD

- Todo cambio de comportamiento empieza con una prueba que falla por la razón esperada; después se implementa lo mínimo hasta el verde y se refactoriza con la suite en verde (rojo-verde-refactor). Retroactivamente no se simula historial: el código existente se cubre con pruebas de comportamiento antes de tocarlo.
- Una prueba verifica un comportamiento y falla con un mensaje que dice qué regla se rompió. El nombre describe la situación observada; en pruebas se permiten guiones bajos para leer mejor el caso.
- La estructura es clara: preparación, acción y comprobación del resultado. Sin lógica condicional esperada en la aserción ni comprobaciones sobre detalles internos que impidan refactorizar.
- Dominio y aplicación se prueban con dobles de los puertos, sin red, sin reloj real y sin esperas; la infraestructura se prueba con base de prueba y fixtures sintéticos; los clientes HTTP con manejadores falsos. Un test nunca sale a Internet ni depende de datos reales.
- Las pruebas de contrato verifican lo que la API serializa y lo que el cliente lee; las de arquitectura bloquean dependencias prohibidas entre capas. Un control nuevo entra con su prueba.
- No se debilita una comprobación de seguridad ni se relaja una prueba para que pase: se cambia la prueba o se corrige el código. Sin cobertura mínima donde no esté definida por el repositorio; donde exista umbral, no se baja.
- No se añaden interruptores en producción solo para probar; las pruebas usan dobles y configuración de prueba.

## Errores y validación

- El borde valida la entrada y responde con `application/problem+json` (`ProblemDetails`); el dominio lanza excepción solo cuando se rompe una invariante, no para un flujo esperado (un rechazo previsible se devuelve como resultado).
- No se captura `Exception` genérica ni se traga un error en silencio. Si se captura un error esperado, se registra con contexto y sin datos sensibles (cargas, tokens, rutas locales).
- Los mensajes de error explican el motivo y, cuando aplica, el campo; sin filtrar trazas internas, identificadores reales ni configuración.

## Código limpio

- Nombres que expresan intención: el dominio y el contrato en castellano natural y sin caracteres que obliguen a transliterar (`porPagina`, no `tamano`); los términos técnicos que el oficio usa en inglés se mantienen (`commit`, `hook`, `push`). En C# los métodos asíncronos terminan en `Async`.
- Funciones con un propósito, retorno temprano y condiciones guardadas al principio. Sin código muerto, comentado ni banderas que no se usan.
- Los comentarios explican el porqué o una decisión no obvia; el qué y el cómo se leen en el código. Sin comentarios obsoletos.
- Sin abstracción especulativa: no se crea una interfaz, capa, opción ni indirección hasta que resuelva un problema real (YAGNI). Una regla, validación o mensaje tiene una sola fuente (DRY): primero se busca si ya existe en `shared-dotnet`, `core` o la plantilla y no se copia.
- Los mapeos son explícitos; no se usan reflexión ni librerías de mapeo automático para esconder conversiones de negocio.

## Configuración común de compilación y paquetes

- Cada repositorio .NET tiene `Directory.Build.props` en la raíz con la configuración común: `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, `AnalysisLevel` como `latest-recommended`, `EnforceCodeStyleInBuild` y `NuGetAudit` en modo `all` con `NU1901`–`NU1904` como errores. Los `.csproj` no repiten esas propiedades.
- Cada repositorio .NET tiene `Directory.Packages.props` con `ManagePackageVersionsCentrally` y `CentralPackageTransitivePinningEnabled` en `true`. La versión de cada paquete se declara una vez ahí; los `.csproj` no llevan `Version` ni versiones flotantes. Un proyecto que compila contra un workload que fija sus propios paquetes (por ejemplo, Android MAUI) queda fuera de la versión centralizada: lo declara con `ManagePackageVersionsCentrally=false` y el motivo en el `.csproj` y en el `AGENTS.md` del repo.
- `.editorconfig` fija el formato del código y solo desactiva un analizador con un motivo justificado en el propio archivo (por ejemplo, los nombres de prueba con guiones bajos).
- La verificación de cambio listo incluye: restaurar, compilar en Release con avisos como errores, pasar las pruebas (incluidas las de arquitectura), `dotnet format --verify-no-changes` y `gitleaks`; el pipeline en verde sin bypass. En el mismo lote se actualizan `AGENTS.md` y los documentos que repitan una regla tocada.
