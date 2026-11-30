using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace LL.Observabilidad.Tests;

/// <summary>Escucha local de actividades, sin exportador.</summary>
internal sealed class EscuchaDeActividades : IDisposable
{
    private readonly ActivityListener _escucha;

    public EscuchaDeActividades(string fuente = Nombres.Fuente)
    {
        _escucha = new ActivityListener
        {
            ShouldListenTo = origen => origen.Name == fuente,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _ => { },
        };

        ActivitySource.AddActivityListener(_escucha);
    }

    public void Dispose()
    {
        _escucha.Dispose();
    }
}

/// <summary>Medida doble con su unidad y sus etiquetas, copiada al recibirla.</summary>
internal sealed record MedidaDoble(
    string Nombre,
    double Valor,
    string? Unidad,
    IReadOnlyList<KeyValuePair<string, object?>> Etiquetas);

/// <summary>Escucha local de los contadores e histogramas del medidor.</summary>
internal sealed class EscuchaDeMetricas : IDisposable
{
    private readonly ConcurrentDictionary<string, long> _valores = new();
    private readonly ConcurrentDictionary<string, (double Suma, int Cuenta)> _dobles = new();
    private readonly ConcurrentQueue<MedidaDoble> _medidas = new();
    private readonly MeterListener _escucha;

    public EscuchaDeMetricas(string fuente = Nombres.Fuente)
    {
        _escucha = new MeterListener
        {
            InstrumentPublished = (instrumento, escucha) =>
            {
                if (instrumento.Meter.Name == fuente)
                {
                    escucha.EnableMeasurementEvents(instrumento);
                }
            },
        };

        _escucha.SetMeasurementEventCallback<long>((instrumento, valor, _, _) =>
            _valores.AddOrUpdate(instrumento.Name, valor, (_, actual) => actual + valor));
        _escucha.SetMeasurementEventCallback<double>((instrumento, valor, etiquetas, _) =>
        {
            _dobles.AddOrUpdate(
                instrumento.Name,
                _ => (valor, 1),
                (_, actual) => (actual.Suma + valor, actual.Cuenta + 1));
            _medidas.Enqueue(new MedidaDoble(
                instrumento.Name,
                valor,
                instrumento.Unit,
                etiquetas.ToArray()));
        });
        _escucha.Start();
    }

    public long Valor(string nombre)
    {
        return _valores.GetValueOrDefault(nombre);
    }

    public double SumaDoble(string nombre)
    {
        return _dobles.TryGetValue(nombre, out var valor) ? valor.Suma : 0;
    }

    public int CuentaDoble(string nombre)
    {
        return _dobles.TryGetValue(nombre, out var valor) ? valor.Cuenta : 0;
    }

    public IReadOnlyList<MedidaDoble> MedidasDobles => _medidas.ToArray();

    public void Dispose()
    {
        _escucha.Dispose();
    }
}

/// <summary>Logger que guarda el texto formateado y los estados de alcance.</summary>
internal sealed class RegistroCapturador : ILogger<RegistroDeEventos>
{
    public List<string> Lineas { get; } = [];

    public List<Exception?> Excepciones { get; } = [];

    public List<object?> Estados { get; } = [];

    public string Texto => string.Join('\n', Lineas);

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        Estados.Add(state);

        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Lineas.Add(formatter(state, exception));
        Excepciones.Add(exception);
    }
}
