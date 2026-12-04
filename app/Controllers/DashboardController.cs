using System.Security.Claims;
using Controlex.Web.Models;
using Controlex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Controlex.Web.Controllers;

public class DashboardController(ControlexDbContext contexto) : Controller
{
    public async Task<IActionResult> Index(string? filtroTareas, string? filtroProyectos)
    {
        var idActual = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var modeloInicio = new InicioViewModel
        {
            VeEquipoTareas = int.TryParse(User.FindFirst("perm:TAREAS")?.Value, out var nivelTareas) && nivelTareas >= 2,
            VeEquipoProyectos = int.TryParse(User.FindFirst("perm:PROYECTOS")?.Value, out var nivelProyectos) && nivelProyectos >= 2
        };
        var filtroTareasSolicitado = filtroTareas?.ToLowerInvariant();
        modeloInicio.FiltroTareas = modeloInicio.VeEquipoTareas && filtroTareasSolicitado == "equipo"
            ? "equipo"
            : filtroTareasSolicitado is "pendientes" or "proceso" or "vencidas"
                ? filtroTareasSolicitado
                : modeloInicio.VeEquipoTareas ? "equipo" : "mias";
        var filtroProyectosSolicitado = filtroProyectos?.ToLowerInvariant();
        modeloInicio.FiltroProyectos = filtroProyectosSolicitado is "ejecucion" or "planeacion"
            ? filtroProyectosSolicitado
            : "planeacion";

        // Tareas asignadas al usuario
        var tareasAsignadas = contexto.Tareas.AsNoTracking()
            .Where(tarea => contexto.TareaUsuarios.Any(asignacion =>
                asignacion.IdTarea == tarea.IdTarea && asignacion.IdUsuario == idActual));
        var tareasPendientes = tareasAsignadas.Where(tarea => tarea.EstadoActual.Nombre == "Pendiente");
        var tareasEnProceso = tareasAsignadas.Where(tarea => tarea.EstadoActual.Nombre == "En proceso");
        var tareasVencidas = tareasAsignadas.Where(tarea =>
            tarea.EstadoActual.Nombre != "Completada" && tarea.FechaFin != null && tarea.FechaFin < hoy);
        modeloInicio.MisPendientes = await tareasPendientes.CountAsync();
        modeloInicio.MisEnProceso = await tareasEnProceso.CountAsync();
        modeloInicio.MisVencidas = await tareasVencidas.CountAsync();

        var consultaTareas = modeloInicio.FiltroTareas switch
        {
            "pendientes" => tareasPendientes,
            "proceso" => tareasEnProceso,
            "vencidas" => tareasVencidas,
            "equipo" => contexto.Tareas.AsNoTracking().Where(tarea => tarea.EstadoActual.Nombre != "Completada"),
            _ => tareasAsignadas.Where(tarea => tarea.EstadoActual.Nombre != "Completada")
        };
        var totalTareasFiltradas = await consultaTareas.CountAsync();
        var tituloBaseTareas = modeloInicio.FiltroTareas switch
        {
            "pendientes" => "Mis tareas pendientes",
            "proceso" => "Mis tareas en proceso",
            "vencidas" => "Mis tareas vencidas",
            "equipo" => "Tareas sin completar",
            _ => "Mis tareas sin completar"
        };
        modeloInicio.TituloTareas = $"{tituloBaseTareas} (total: {totalTareasFiltradas})";
        modeloInicio.TareasSinCompletar = await consultaTareas
            .OrderBy(tarea => tarea.FechaCreacion).ThenBy(tarea => tarea.IdTarea)
            .Take(20)
            .Select(tarea => new TareaResumen(tarea.Codigo, tarea.Nombre, tarea.Proyecto.Nombre,
                tarea.EstadoActual.Nombre, tarea.FechaFin))
            .ToListAsync();

        var proyectosVisibles = contexto.Proyectos.AsNoTracking();
        if (!modeloInicio.VeEquipoProyectos)
            proyectosVisibles = PermisoService.ProyectosVisibles(contexto, proyectosVisibles, idActual);

        var proyectosEnPlaneacion = proyectosVisibles.Where(proyecto =>
            proyecto.EstadoActual.Nombre == "Planificado");
        var proyectosEnEjecucion = proyectosVisibles.Where(proyecto =>
            proyecto.EstadoActual.Nombre == "En ejecución");
        var consultaProyectos = modeloInicio.FiltroProyectos == "ejecucion"
            ? proyectosEnEjecucion
            : proyectosEnPlaneacion;
        modeloInicio.ProyectosEnPlaneacion = await proyectosEnPlaneacion.CountAsync();
        modeloInicio.ProyectosEnEjecucion = await proyectosEnEjecucion.CountAsync();
        var totalProyectosFiltrados = await consultaProyectos.CountAsync();
        var tituloBaseProyectos = modeloInicio.FiltroProyectos == "ejecucion"
            ? modeloInicio.VeEquipoProyectos ? "Proyectos en ejecución" : "Mis proyectos en ejecución"
            : modeloInicio.VeEquipoProyectos ? "Proyectos en planeación" : "Mis proyectos en planeación";
        modeloInicio.TituloProyectos = $"{tituloBaseProyectos} (total: {totalProyectosFiltrados})";
        modeloInicio.Proyectos = await consultaProyectos
            .OrderBy(proyecto => proyecto.FechaFin == null)
            .ThenByDescending(proyecto => proyecto.FechaFin)
            .ThenByDescending(proyecto => proyecto.FechaCreacion)
            .Take(20)
            .Select(proyecto => new ProyectoResumen(proyecto.Codigo, proyecto.Nombre,
                proyecto.Cliente.NombreCliente, proyecto.EstadoActual.Nombre, proyecto.FechaFin))
            .ToListAsync();

        if (modeloInicio.VeEquipoTareas)
            modeloInicio.TareasPendientesEquipo = await contexto.Tareas.CountAsync(tarea =>
                tarea.EstadoActual.Nombre != "Completada");

        return View(modeloInicio);
    }

    [AllowAnonymous]
    public IActionResult Error() => Content("Ocurrió un error inesperado. Intente nuevamente.");
}
