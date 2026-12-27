using Microsoft.Extensions.Logging;

namespace LL.Observabilidad;

/// <summary>
/// Líneas de las transiciones del evento. Solo recibe el identificador, el
/// tipo, el intento y el tipo de error: no hay parámetro para la carga, así que
/// no puede acabar en el registro por descuido. El mensaje de una excepción
/// tampoco se escribe, porque puede contenerla.
/// </summary>
public sealed partial class RegistroDeEventos
{
    private const string SinTipo = "sin tipo";

    private readonly ILogger<RegistroDeEventos> _registro;

    public RegistroDeEventos(ILogger<RegistroDeEventos> registro)
    {
        ArgumentNullException.ThrowIfNull(registro);

        _registro = registro;
    }

    /// <summary>
    /// Abre un alcance con el identificador del evento. No añade la carga al
    /// estado del alcance.
    /// </summary>
    public IDisposable? Alcance(string eventoId)
    {
        return _registro.BeginScope(new Dictionary<string, object?>
        {
            [Nombres.EtiquetaEvento] = Validar(eventoId),
        });
    }

    /// <summary>Evento publicado y confirmado por la cola.</summary>
    public void Publicado(string eventoId, string? tipo = null)
    {
        eventoId = Validar(eventoId);
        LogPublicado(_registro, eventoId, tipo ?? SinTipo);
    }

    /// <summary>Entrega reclamada con su lease.</summary>
    public void Reclamado(string eventoId, string? tipo = null, int? intentos = null)
    {
        eventoId = Validar(eventoId);
        LogReclamado(_registro, eventoId, tipo ?? SinTipo, intentos);
    }

    /// <summary>Evento aplicado y cerrado con ack.</summary>
    public void Aplicado(string eventoId, string? tipo = null)
    {
        eventoId = Validar(eventoId);
        LogAplicado(_registro, eventoId, tipo ?? SinTipo);
    }

    /// <summary>
    /// Evento rechazado con nack. Solo escribe el tipo de la excepción, nunca
    /// su mensaje, que puede copiar la carga.
    /// </summary>
    public void Fallido(string eventoId, Exception error, string? tipo = null)
    {
        ArgumentNullException.ThrowIfNull(error);
        eventoId = Validar(eventoId);

        LogFallido(_registro, eventoId, tipo ?? SinTipo, error.GetType().Name);
    }

    /// <summary>Evento apartado en muerto después de agotar los intentos.</summary>
    public void Muerto(string eventoId, string? tipo = null, int? intentos = null)
    {
        eventoId = Validar(eventoId);
        LogMuerto(_registro, eventoId, tipo ?? SinTipo, intentos);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Evento {Evento} publicado: {Tipo}.")]
    private static partial void LogPublicado(ILogger logger, string evento, string tipo);

    [LoggerMessage(Level = LogLevel.Information, Message = "Evento {Evento} reclamado: {Tipo} (intento {Intento}).")]
    private static partial void LogReclamado(ILogger logger, string evento, string tipo, int? intento);

    [LoggerMessage(Level = LogLevel.Information, Message = "Evento {Evento} aplicado: {Tipo}.")]
    private static partial void LogAplicado(ILogger logger, string evento, string tipo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Evento {Evento} fallido: {Tipo}; {Error}.")]
    private static partial void LogFallido(ILogger logger, string evento, string tipo, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Evento {Evento} apartado en muerto: {Tipo} (intento {Intento}).")]
    private static partial void LogMuerto(ILogger logger, string evento, string tipo, int? intento);

    private static string Validar(string eventoId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventoId);

        return eventoId;
    }
}
