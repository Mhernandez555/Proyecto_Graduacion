namespace Controlex.Web.Models;

public record TareaResumen(string Codigo, string Nombre, string Proyecto, string Estado, DateOnly? FechaFin)
{
    public bool Vencida => Estado != "Completada" && FechaFin is DateOnly fechaFin && fechaFin < DateOnly.FromDateTime(DateTime.Today);
}

public record ProyectoResumen(string Codigo, string Nombre, string Cliente, string Estado, DateOnly? FechaFin);

public class InicioViewModel
{
    // Tareas del usuario que inició sesión
    public int MisPendientes { get; set; }
    public int MisEnProceso { get; set; }
    public int MisVencidas { get; set; }
    public string FiltroTareas { get; set; } = "mias";
    public string TituloTareas { get; set; } = "";
    public List<TareaResumen> TareasSinCompletar { get; set; } = new();

    // Las vistas de equipo dependen del nivel total de su propio módulo.
    public bool VeEquipoTareas { get; set; }
    public bool VeEquipoProyectos { get; set; }
    public int ProyectosEnPlaneacion { get; set; }
    public int ProyectosEnEjecucion { get; set; }
    public int TareasPendientesEquipo { get; set; }
    public string FiltroProyectos { get; set; } = "planeacion";
    public string TituloProyectos { get; set; } = "";
    public List<ProyectoResumen> Proyectos { get; set; } = new();
}
