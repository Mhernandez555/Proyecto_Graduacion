using System.Security.Claims;
using Controlex.Web.Models;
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
            VeEquipo = int.TryParse(User.FindFirst("perm:PROYECTOS")?.Value, out var nivel) && nivel >= 2
        };
        var filtroTareasSolicitado = filtroTareas?.ToLowerInvariant();
        modeloInicio.FiltroTareas = modeloInicio.VeEquipo && filtroTareasSolicitado == "equipo"
            ? "equipo"
            : filtroTareasSolicitado is "pendientes" or "proceso" or "vencidas"
                ? filtroTareasSolicitado
                : modeloInicio.VeEquipo ? "equipo" : "mias";
        modeloInicio.FiltroProyectos = filtroProyectos?.ToLowerInvariant() == "ejecucion"
            ? filtroProyectos.ToLowerInvariant()
            : "todos";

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
        if (!modeloInicio.VeEquipo)
        {
            proyectosVisibles = proyectosVisibles.Where(proyecto =>
                proyecto.IdResponsable == idActual ||
                contexto.ProyectoUsuarios.Any(asignacion =>
                    asignacion.IdProyecto == proyecto.IdProyecto && asignacion.IdUsuario == idActual) ||
                contexto.Tareas.Any(tarea => tarea.IdProyecto == proyecto.IdProyecto &&
                    contexto.TareaUsuarios.Any(asignacion =>
                        asignacion.IdTarea == tarea.IdTarea && asignacion.IdUsuario == idActual)));
        }

        var proyectosSinFinalizar = proyectosVisibles.Where(proyecto =>
            proyecto.EstadoActual.Nombre != "Finalizado");
        modeloInicio.ProyectosTotal = await proyectosSinFinalizar.CountAsync();
        modeloInicio.ProyectosEnEjecucion = await proyectosSinFinalizar.CountAsync(proyecto =>
            proyecto.EstadoActual.Nombre == "En ejecución");
        var consultaProyectos = modeloInicio.FiltroProyectos == "ejecucion"
            ? proyectosSinFinalizar.Where(proyecto => proyecto.EstadoActual.Nombre == "En ejecución")
            : proyectosSinFinalizar;
        var totalProyectosFiltrados = await consultaProyectos.CountAsync();
        var tituloBaseProyectos = modeloInicio.FiltroProyectos == "ejecucion"
            ? modeloInicio.VeEquipo ? "Proyectos en ejecución" : "Proyectos asignados en ejecución"
            : modeloInicio.VeEquipo ? "Proyectos sin finalizar" : "Proyectos asignados sin finalizar";
        modeloInicio.TituloProyectos = $"{tituloBaseProyectos} (total: {totalProyectosFiltrados})";
        modeloInicio.Proyectos = await consultaProyectos
            .OrderBy(proyecto => proyecto.FechaFin == null)
            .ThenByDescending(proyecto => proyecto.FechaFin)
            .ThenByDescending(proyecto => proyecto.FechaCreacion)
            .Take(20)
            .Select(proyecto => new ProyectoResumen(proyecto.Codigo, proyecto.Nombre,
                proyecto.Cliente.NombreCliente, proyecto.EstadoActual.Nombre, proyecto.FechaFin))
            .ToListAsync();

        if (modeloInicio.VeEquipo)
            modeloInicio.TareasPendientesEquipo = await contexto.Tareas.CountAsync(tarea =>
                tarea.EstadoActual.Nombre != "Completada");

        return View(modeloInicio);
    }

    [AllowAnonymous]
    public IActionResult Error() => Content("Ocurrió un error inesperado. Intente nuevamente.");
}
