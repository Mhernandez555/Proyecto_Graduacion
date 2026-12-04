namespace Controlex.Web.Services;

public sealed class IntentosLoginService
{
    private const int IntentosPermitidos = 3;
    private static readonly TimeSpan VentanaIntentos = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DuracionBloqueo = TimeSpan.FromSeconds(30);
    private const int OperacionesAntesDeLimpieza = 128;

    private readonly object sincronizacion = new();
    private readonly Dictionary<string, EstadoIntentos> intentos = new(StringComparer.Ordinal);
    private int operaciones;

    public TimeSpan? ObtenerEspera(string direccionIp)
    {
        lock (sincronizacion)
        {
            var ahora = DateTimeOffset.UtcNow;
            if (!intentos.TryGetValue(direccionIp, out var estado))
                return null;

            if (estado.BloqueoHasta is DateTimeOffset bloqueoHasta && bloqueoHasta > ahora)
                return bloqueoHasta - ahora;

            if (estado.BloqueoHasta is not null || ahora - estado.UltimoIntento > VentanaIntentos)
                intentos.Remove(direccionIp);

            LimpiarSiCorresponde(ahora);
            return null;
        }
    }

    public TimeSpan? RegistrarFallo(string direccionIp)
    {
        lock (sincronizacion)
        {
            var ahora = DateTimeOffset.UtcNow;
            if (!intentos.TryGetValue(direccionIp, out var estado))
            {
                estado = new EstadoIntentos();
                intentos.Add(direccionIp, estado);
            }

            if (estado.BloqueoHasta is DateTimeOffset bloqueoHasta && bloqueoHasta > ahora)
                return bloqueoHasta - ahora;

            if (estado.BloqueoHasta is not null || ahora - estado.UltimoIntento > VentanaIntentos)
                estado.IntentosFallidos = 0;

            estado.BloqueoHasta = null;
            estado.IntentosFallidos++;
            estado.UltimoIntento = ahora;

            TimeSpan? espera = null;
            if (estado.IntentosFallidos > IntentosPermitidos)
            {
                estado.IntentosFallidos = 0;
                estado.BloqueoHasta = ahora + DuracionBloqueo;
                espera = DuracionBloqueo;
            }

            LimpiarSiCorresponde(ahora);
            return espera;
        }
    }

    public void RegistrarExito(string direccionIp)
    {
        lock (sincronizacion)
        {
            intentos.Remove(direccionIp);
            LimpiarSiCorresponde(DateTimeOffset.UtcNow);
        }
    }

    private void LimpiarSiCorresponde(DateTimeOffset ahora)
    {
        operaciones++;
        if (operaciones % OperacionesAntesDeLimpieza != 0)
            return;

        var clavesExpiradas = intentos
            .Where(intento => intento.Value.BloqueoHasta is null &&
                ahora - intento.Value.UltimoIntento > VentanaIntentos)
            .Select(intento => intento.Key)
            .ToArray();
        foreach (var clave in clavesExpiradas)
            intentos.Remove(clave);
    }

    private sealed class EstadoIntentos
    {
        public int IntentosFallidos { get; set; }
        public DateTimeOffset UltimoIntento { get; set; }
        public DateTimeOffset? BloqueoHasta { get; set; }
    }
}
