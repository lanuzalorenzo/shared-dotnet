# 0010 — Duraciones de las fases y señales de reentrega

- **Estado:** Aceptada
- Fecha: 2026-11-30

## Contexto

El [ADR 0009](0009-observabilidad-compartida.md) fijó una fuente, cinco
contadores de transición y actividades con `evento.id`, pero dejó fuera dos
señales que el plan de eventos pide para el consumidor: cuánto tarda cada fase
del corte y cuántas entregas se repiten. Sin ellas, una caída del consumidor se
ve como un contador que no sube, y un lease vencido se confunde con un nack.

El paquete no puede medir el lease vencido desde el consumidor: el contrato v1
no devuelve el motivo de la entrega y el indicador vive en el servicio que
expira la entrega. Por eso la señal tiene que emitirse donde se conoce y con el
mismo nombre y la misma fuente.

## Decisión

`LL.Observabilidad` se amplía de forma aditiva; los cinco contadores y la fuente
`EventosApi` del ADR 0009 no cambian.

1. **Histogramas de duración.** Cuatro histogramas `double` en milisegundos:
   `evento.aplicar.duracion`, `evento.exportar.duracion`,
   `evento.comprobar.duracion` y `evento.commitear.duracion`. Se registran sin
   la etiqueta `evento.id`: el identificador ya viaja en la actividad y una
   serie por evento dispararía la cardinalidad del colector.
2. **Un tramo que mide y cierra.** `Telemetria.MedirAplicar`, `MedirExportar`,
   `MedirComprobar` y `MedirCommitear` devuelven un `Tramo` que abre la
   actividad hija, toma el tiempo y lo registra en su histograma al liberarse.
   Sin escucha, la actividad es nula pero la duración se registra igual.
3. **Contador de reentregas.** `eventos.reentregas` lo incrementa el consumidor
   cuando `intentos` es mayor que uno. Es una señal de entrega repetida, no
   distingue un nack de un lease vencido: el contrato no expone el motivo.
4. **Contador de leases vencidos.** `eventos.leases.vencidos` lo incrementa el
   servicio de la cola al devolver a la cola un lease caducado. Es el único
   punto que conoce la diferencia entre una entrega abandonada y un rechazo.
5. **Tramo raíz del consumidor.** El consumidor abre `eventos.procesar` con
   `evento.id` e `intentos` y cuelga de él las cuatro fases. `eventos.ack` y
   `eventos.nack` quedan reservados a la API, que es quien confirma o rechaza
   la entrega; así una misma entrega no produce dos actividades con el mismo
   nombre.
6. **Sin exportador.** Sigue siendo del consumidor, como en el ADR 0009; el
   paquete solo declara los instrumentos.

## Alternativas descartadas

- **Medir los leases vencidos en el consumidor.** No puede: el sobre no lleva
  el motivo y deducirlo de `intentos` confunde un lease caducado con un nack.
- **Etiquetar los histogramas con `evento.id`.** Da una serie por evento y
  convierte una métrica en un índice; la traza ya lleva el identificador.
- **Deducir la duración de las trazas en el colector.** Funciona con un
  exportador que calcule métricas desde spans, pero obliga a montar ese
  componente y deja al consumidor sin la señal si solo exporta trazas.

## Consecuencias

- El contrato de métricas crece con cuatro histogramas y dos contadores; un
  colector que ya escucha `EventosApi` los recibe sin configuración nueva.
- `LL.Observabilidad` sube a 0.1.1 y el consumidor lo referencia desde
  `Directory.Packages.props`.
- La señal de leases vencidos exige que la API y el consumidor compartan el
  nombre del instrumento; por eso el contador vive también en este paquete.
- La reentrega por `intentos > 1` sigue siendo una aproximación: si hace falta
  separar el motivo, el contrato de la cola tendrá que transportarlo.
