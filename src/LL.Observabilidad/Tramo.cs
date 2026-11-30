using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace LL.Observabilidad;

/// <summary>
/// Medida de una fase del consumidor: abre la actividad hija al construirse,
/// toma el tiempo y lo registra en el histograma al liberarse. Si no hay
/// escucha, la actividad es nula pero la duración se registra igual.
/// </summary>
public sealed class Tramo : IDisposable
{
    private readonly Activity? _actividad;
    private readonly Histogram<double> _histograma;
    private readonly long _inicio;
    private int _cerrado;

    internal Tramo(Activity? actividad, Histogram<double> histograma)
    {
        ArgumentNullException.ThrowIfNull(histograma);

        _actividad = actividad;
        _histograma = histograma;
        _inicio = Stopwatch.GetTimestamp();
    }

    /// <summary>Actividad del tramo, o nula si no hay escucha muestreando.</summary>
    public Activity? Actividad => _actividad;

    /// <summary>Registra la duración en milisegundos y cierra la actividad.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _cerrado, 1) != 0)
        {
            return;
        }

        _histograma.Record(Stopwatch.GetElapsedTime(_inicio).TotalMilliseconds);
        _actividad?.Dispose();
    }
}
