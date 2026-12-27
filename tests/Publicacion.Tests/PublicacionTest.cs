using System.Diagnostics;
using System.Text;

namespace Publicacion.Tests;

public sealed class PublicacionTest : IClassFixture<FeedDelCliente>
{
    private readonly FeedDelCliente _feed;

    public PublicacionTest(FeedDelCliente feed)
    {
        _feed = feed;
    }

    [Fact]
    public async Task Check_accepts_the_client_version_when_it_is_in_the_feed()
    {
        var resultado = await EjecutarCheckAsync(FeedDelCliente.VersionPublicada);

        Assert.True(resultado.ExitCode == 0, resultado.ToString());
    }

    [Fact]
    public async Task Check_rejects_the_worker_when_the_client_version_is_not_in_the_feed()
    {
        var version = "1.2.4";

        var resultado = await EjecutarCheckAsync(version);

        Assert.NotEqual(0, resultado.ExitCode);
        Assert.Contains(
            $"LL.Eventos.Client {version} no está en el feed",
            resultado.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_rejects_a_missing_lower_version_even_if_the_feed_has_a_higher_one()
    {
        var version = "1.2.2";

        var resultado = await EjecutarCheckAsync(version);

        Assert.NotEqual(0, resultado.ExitCode);
        Assert.Contains(
            $"LL.Eventos.Client {version} no está en el feed",
            resultado.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_reports_a_generic_error_when_the_feed_cannot_be_loaded()
    {
        var resultado = await EjecutarCheckAsync(
            FeedDelCliente.VersionPublicada,
            "http://127.0.0.1:1/index.json");

        Assert.NotEqual(0, resultado.ExitCode);
        Assert.Contains(
            "No se pudo restaurar LL.Eventos.Client",
            resultado.ToString(),
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "no está en el feed",
            resultado.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Publish_job_checks_the_worker_client_before_publishing()
    {
        var workflow = File.ReadAllText(
            Path.Combine(FeedDelCliente.RaizDelRepositorio, ".github", "workflows", "publish.yml"));

        var pasos = workflow.Split("      - name:", StringSplitOptions.RemoveEmptyEntries);
        var comprobacion = Assert.Single(
            pasos,
            paso => paso.Contains("scripts/check-worker-client-in-feed.sh", StringComparison.Ordinal));
        Assert.Contains(
            "if: steps.target.outputs.package_id == 'LL.Eventos.Worker'",
            comprobacion,
            StringComparison.Ordinal);
        Assert.DoesNotContain("dotnet nuget push", comprobacion, StringComparison.Ordinal);
        var publish = workflow.IndexOf("dotnet nuget push", StringComparison.Ordinal);
        var check = workflow.IndexOf("scripts/check-worker-client-in-feed.sh", StringComparison.Ordinal);
        Assert.True(publish > check, "La comprobación del cliente debe ir antes de publicar.");
    }

    private async Task<Resultado> EjecutarCheckAsync(string version, string? feedUrl = null)
    {
        var script = Path.Combine(
            FeedDelCliente.RaizDelRepositorio,
            "scripts",
            "check-worker-client-in-feed.sh");

        var inicio = new ProcessStartInfo("bash")
        {
            WorkingDirectory = FeedDelCliente.RaizDelRepositorio,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        inicio.ArgumentList.Add(script);
        inicio.Environment["OWNER"] = "ejemplo";
        inicio.Environment["ACTOR"] = "ejemplo";
        inicio.Environment["TOKEN"] = "token-de-prueba";
        inicio.Environment["VERSION"] = version;
        inicio.Environment["FEED_URL"] = feedUrl ?? _feed.Directorio;
        inicio.Environment["NUGET_ORG_URL"] = string.Empty;

        using var proceso = Process.Start(inicio)
            ?? throw new InvalidOperationException("No se pudo iniciar el script de comprobación.");
        var salida = proceso.StandardOutput.ReadToEndAsync();
        var error = proceso.StandardError.ReadToEndAsync();
        await proceso.WaitForExitAsync();

        return new Resultado(
            proceso.ExitCode,
            await salida,
            await error);
    }

    private sealed record Resultado(int ExitCode, string Salida, string Error)
    {
        public override string ToString()
        {
            var texto = new StringBuilder();
            texto.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"Salida ({ExitCode}):");
            texto.AppendLine(Salida);
            texto.AppendLine("Error:");
            texto.AppendLine(Error);
            return texto.ToString();
        }
    }
}

public sealed class FeedDelCliente : IDisposable
{
    public const string VersionPublicada = "1.2.3";

    public FeedDelCliente()
    {
        RaizDelRepositorio = BuscarRaizDelRepositorio();
        Directorio = Path.Combine(
            Path.GetTempPath(),
            $"shared-dotnet-feed-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Directorio);

        var proyecto = Path.Combine(
            RaizDelRepositorio,
            "src",
            "LL.Eventos.Client",
            "LL.Eventos.Client.csproj");
        var resultado = Empaquetar(proyecto, VersionPublicada);
        if (resultado.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"No se pudo preparar el feed de prueba.\n{resultado}");
        }
    }

    public static string RaizDelRepositorio { get; private set; } = string.Empty;

    public string Directorio { get; }

    public void Dispose()
    {
        if (Directory.Exists(Directorio))
        {
            Directory.Delete(Directorio, recursive: true);
        }
    }

    private static string BuscarRaizDelRepositorio()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "SharedDotnet.sln")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    private (int ExitCode, string Salida, string Error) Empaquetar(string proyecto, string version)
    {
        var inicio = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = RaizDelRepositorio,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        inicio.ArgumentList.Add("pack");
        inicio.ArgumentList.Add(proyecto);
        inicio.ArgumentList.Add("-c");
        inicio.ArgumentList.Add("Release");
        inicio.ArgumentList.Add("--nologo");
        inicio.ArgumentList.Add("--no-restore");
        inicio.ArgumentList.Add($"-p:Version={version}");
        inicio.ArgumentList.Add("-o");
        inicio.ArgumentList.Add(Directorio);

        using var proceso = Process.Start(inicio)
            ?? throw new InvalidOperationException("No se pudo empaquetar LL.Eventos.Client.");
        var salida = proceso.StandardOutput.ReadToEndAsync();
        var error = proceso.StandardError.ReadToEndAsync();
        proceso.WaitForExit();
        return (proceso.ExitCode, salida.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
}
