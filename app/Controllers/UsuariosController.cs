using System.Data;
using System.Security.Claims;
using Controlex.Web.Models;
using Controlex.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
namespace Controlex.Web.Controllers;

[RequiereModulo("USUARIOS", 1)]
public class UsuariosController(ControlexDbContext contexto, BitacoraService bitacora) : Controller
{
    private int IdActual => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> Index(int pagina = 1)
    {
        ViewBag.PuedeAdministrarAdmins = await EsAdministradorHabilitadoAsync(IdActual);
        var total = await contexto.Usuarios.CountAsync();
        var paginacion = Paginacion.Crear("Usuarios", nameof(Index), pagina, total);
        var usuarios = await contexto.Usuarios.AsNoTracking().Include(usuario => usuario.Rol)
            .OrderBy(usuario => usuario.Nombre).ThenBy(usuario => usuario.Apellido1).ThenBy(usuario => usuario.IdUsuario)
            .Skip((paginacion.Pagina - 1) * paginacion.Tam).Take(paginacion.Tam).ToListAsync();
        return View(new UsuariosIndexViewModel { Filas = usuarios, Paginacion = paginacion });
    }

    [RequiereModulo("USUARIOS", 2), HttpGet]
    public async Task<IActionResult> Crear()
    {
        await CargarRoles();
        return View("Formulario", new UsuarioViewModel());
    }

    [RequiereModulo("USUARIOS", 2), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(UsuarioViewModel modeloUsuario)
    {
        if (string.IsNullOrEmpty(modeloUsuario.Contrasena)) ModelState.AddModelError(nameof(modeloUsuario.Contrasena), "Ingrese la contraseña.");
        else if (PasswordPolicy.Validar(modeloUsuario.Contrasena) is { } error)
            ModelState.AddModelError(nameof(modeloUsuario.Contrasena), error);
        await ValidarUnicos(modeloUsuario);
        if (!modeloUsuario.Estado &&
            await contexto.Roles.AnyAsync(rol => rol.IdRol == modeloUsuario.IdRol && rol.EsAdministrador) &&
            !await ExisteAdministradorHabilitadoAsync())
            ModelState.AddModelError(nameof(modeloUsuario.Estado), "Debe existir al menos un usuario administrador habilitado.");
        if (!ModelState.IsValid) { await CargarRoles(); return View("Formulario", modeloUsuario); }

        var usuario = new Usuario
        {
            Cedula = modeloUsuario.Cedula, Nombre = modeloUsuario.Nombre.Trim(),
            Apellido1 = modeloUsuario.Apellido1.Trim(), Apellido2 = modeloUsuario.Apellido2?.Trim(),
            Correo = modeloUsuario.Correo.Trim(), IdRol = modeloUsuario.IdRol, NombreUsuario = modeloUsuario.NombreUsuario,
            ContrasenaHash = PasswordHasher.Hash(modeloUsuario.Contrasena!), RequiereCambioContrasena = true,
            CostoHora = modeloUsuario.CostoHora, Estado = modeloUsuario.Estado, FechaCreacion = DateTime.Now
        };
        contexto.Usuarios.Add(usuario);
        await contexto.SaveChangesAsync();
        await bitacora.MovimientoAsync(IdActual, "USUARIOS", "INSERCIÓN", $"Usuario creado: {usuario.NombreUsuario}");

        TempData["Mensaje"] = "Usuario creado. Deberá cambiar su contraseña en el primer ingreso.";
        return RedirectToAction(nameof(Index));
    }

    [RequiereModulo("USUARIOS", 2), HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        var usuario = await contexto.Usuarios.FindAsync(id);
        if (usuario is null) return NotFound();
        await CargarRoles();
        return View("Formulario", new UsuarioViewModel
        {
            IdUsuario = usuario.IdUsuario, Cedula = usuario.Cedula, Nombre = usuario.Nombre,
            Apellido1 = usuario.Apellido1, Apellido2 = usuario.Apellido2,
            Correo = usuario.Correo, IdRol = usuario.IdRol, NombreUsuario = usuario.NombreUsuario,
            CostoHora = usuario.CostoHora, Estado = usuario.Estado
        });
    }

    [RequiereModulo("USUARIOS", 2), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, UsuarioViewModel modeloUsuario)
    {
        modeloUsuario.IdUsuario = id;
        var usuario = await contexto.Usuarios.FindAsync(id);
        if (usuario is null) return NotFound();

        var cambiaClave = !string.IsNullOrEmpty(modeloUsuario.Contrasena);
        if (cambiaClave && PasswordPolicy.Validar(modeloUsuario.Contrasena!) is { } error)
            ModelState.AddModelError(nameof(modeloUsuario.Contrasena), error);
        if (id == IdActual && !modeloUsuario.Estado)
            ModelState.AddModelError(nameof(modeloUsuario.Estado), "No puede inhabilitar su propio usuario.");
        await ValidarUnicos(modeloUsuario);
        if (!ModelState.IsValid) { await CargarRoles(); return View("Formulario", modeloUsuario); }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await contexto.Entry(usuario).ReloadAsync();
        var rolActual = await contexto.Roles.AsNoTracking()
            .Where(rol => rol.IdRol == usuario.IdRol)
            .Select(rol => new { rol.EsAdministrador, rol.Estado })
            .FirstAsync();
        var rolNuevo = await contexto.Roles.AsNoTracking()
            .Where(rol => rol.IdRol == modeloUsuario.IdRol && rol.Estado)
            .Select(rol => new { rol.EsAdministrador, rol.Estado })
            .FirstOrDefaultAsync();
        if (rolNuevo is null)
            ModelState.AddModelError(nameof(modeloUsuario.IdRol), "Seleccione un rol activo.");

        var deshabilitaAdministrador = usuario.Estado && rolActual.EsAdministrador && rolActual.Estado &&
            (!modeloUsuario.Estado || rolNuevo is not { EsAdministrador: true, Estado: true });
        if (deshabilitaAdministrador)
        {
            if (id == IdActual)
                ModelState.AddModelError("", "No puede inhabilitar ni quitar el rol administrador de su propio usuario.");
            else if (!await EsAdministradorHabilitadoAsync(IdActual))
                ModelState.AddModelError("", "Solo otro usuario administrador habilitado puede inhabilitar a un administrador.");
            else if (!await ExisteOtroAdministradorHabilitadoAsync(id))
                ModelState.AddModelError("", "Debe quedar al menos un usuario administrador habilitado.");
        }
        if (!ModelState.IsValid)
        {
            await transaccion.RollbackAsync();
            await CargarRoles();
            return View("Formulario", modeloUsuario);
        }

        usuario.Cedula = modeloUsuario.Cedula; usuario.Nombre = modeloUsuario.Nombre.Trim();
        usuario.Apellido1 = modeloUsuario.Apellido1.Trim(); usuario.Apellido2 = modeloUsuario.Apellido2?.Trim();
        usuario.Correo = modeloUsuario.Correo.Trim(); usuario.IdRol = modeloUsuario.IdRol; usuario.NombreUsuario = modeloUsuario.NombreUsuario;
        usuario.CostoHora = modeloUsuario.CostoHora; usuario.Estado = modeloUsuario.Estado;
        if (cambiaClave)
        {
            usuario.ContrasenaHash = PasswordHasher.Hash(modeloUsuario.Contrasena!);
            usuario.RequiereCambioContrasena = true;
        }
        await contexto.SaveChangesAsync();
        await bitacora.MovimientoAsync(IdActual, "USUARIOS", "MODIFICACIÓN", $"Usuario modificado: {usuario.NombreUsuario}");
        await transaccion.CommitAsync();

        TempData["Mensaje"] = "Usuario actualizado.";
        return RedirectToAction(nameof(Index));
    }

    [RequiereModulo("USUARIOS", 2), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarEstado(int id)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var usuario = await contexto.Usuarios.Include(registro => registro.Rol)
            .FirstOrDefaultAsync(registro => registro.IdUsuario == id);
        if (usuario is null) return NotFound();
        if (id == IdActual) { TempData["Error"] = "No puede inhabilitar su propio usuario."; return RedirectToAction(nameof(Index)); }

        if (usuario.Estado && usuario.Rol.Estado && usuario.Rol.EsAdministrador)
        {
            if (!await EsAdministradorHabilitadoAsync(IdActual))
            {
                TempData["Error"] = "Solo otro usuario administrador habilitado puede inhabilitar a un administrador.";
                return RedirectToAction(nameof(Index));
            }
            if (!await ExisteOtroAdministradorHabilitadoAsync(id))
            {
                TempData["Error"] = "Debe quedar al menos un usuario administrador habilitado.";
                return RedirectToAction(nameof(Index));
            }
        }

        usuario.Estado = !usuario.Estado;
        await contexto.SaveChangesAsync();
        await bitacora.MovimientoAsync(IdActual, "USUARIOS", usuario.Estado ? "HABILITACIÓN" : "INHABILITACIÓN", $"Usuario: {usuario.NombreUsuario}");
        await transaccion.CommitAsync();
        TempData["Mensaje"] = usuario.Estado ? "Usuario habilitado." : "Usuario inhabilitado.";
        return RedirectToAction(nameof(Index));
    }

    private Task<bool> EsAdministradorHabilitadoAsync(int idUsuario) =>
        contexto.Usuarios.AnyAsync(usuario => usuario.IdUsuario == idUsuario && usuario.Estado &&
            usuario.Rol.Estado && usuario.Rol.EsAdministrador);

    private Task<bool> ExisteAdministradorHabilitadoAsync() =>
        contexto.Usuarios.AnyAsync(usuario => usuario.Estado && usuario.Rol.Estado && usuario.Rol.EsAdministrador);

    private Task<bool> ExisteOtroAdministradorHabilitadoAsync(int idUsuario) =>
        contexto.Usuarios.AnyAsync(usuario => usuario.IdUsuario != idUsuario && usuario.Estado &&
            usuario.Rol.Estado && usuario.Rol.EsAdministrador);

    private async Task ValidarUnicos(UsuarioViewModel modeloUsuario)
    {
        if (await contexto.Usuarios.AnyAsync(usuario =>
                usuario.Cedula == modeloUsuario.Cedula && usuario.IdUsuario != modeloUsuario.IdUsuario))
            ModelState.AddModelError(nameof(modeloUsuario.Cedula), "Ya existe un usuario con esa cédula.");
        if (await contexto.Usuarios.AnyAsync(usuario =>
                usuario.Correo == modeloUsuario.Correo && usuario.IdUsuario != modeloUsuario.IdUsuario))
            ModelState.AddModelError(nameof(modeloUsuario.Correo), "Ya existe un usuario con ese correo.");
        if (await contexto.Usuarios.AnyAsync(usuario =>
                usuario.NombreUsuario == modeloUsuario.NombreUsuario && usuario.IdUsuario != modeloUsuario.IdUsuario))
            ModelState.AddModelError(nameof(modeloUsuario.NombreUsuario), "Ese nombre de usuario ya está en uso.");
        if (modeloUsuario.IdRol > 0 &&
            !await contexto.Roles.AnyAsync(rol => rol.IdRol == modeloUsuario.IdRol && rol.Estado))
            ModelState.AddModelError(nameof(modeloUsuario.IdRol), "Seleccione un rol activo.");
    }

    private async Task CargarRoles() =>
        ViewBag.Roles = new SelectList(await contexto.Roles.Where(rol => rol.Estado)
            .OrderBy(rol => rol.NombreRol).ToListAsync(), "IdRol", "NombreRol");
}
