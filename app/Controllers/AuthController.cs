using System.Security.Claims;
using Controlex.Web.Models;
using Controlex.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Controlex.Web.Controllers;

public class AuthController(ControlexDbContext contexto, PermisoService permisos, BitacoraService bitacora,
    IntentosLoginService intentosLogin) : Controller
{
    [AllowAnonymous, HttpGet]
    public IActionResult Login() =>
        User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Dashboard") : View(new LoginViewModel());

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel vistaLogin)
    {
        var direccionIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        if (intentosLogin.ObtenerEspera(direccionIp) is TimeSpan espera)
            return VistaBloqueada(vistaLogin, espera);

        if (!ModelState.IsValid) return View(vistaLogin);

        var usuario = await contexto.Usuarios.Include(usuario => usuario.Rol)
            .FirstOrDefaultAsync(usuario => usuario.NombreUsuario == vistaLogin.NombreUsuario);
        if (usuario is null || !usuario.Estado || !usuario.Rol.Estado || !PasswordHasher.Verify(vistaLogin.Contrasena, usuario.ContrasenaHash))
        {
            if (usuario is not null) await bitacora.MovimientoAsync(usuario.IdUsuario, "SEGURIDAD", "LOGIN FALLIDO", null);
            var tiempoBloqueo = intentosLogin.RegistrarFallo(direccionIp);
            vistaLogin.Contrasena = "";
            ModelState.Clear();
            ModelState.AddModelError("", tiempoBloqueo is TimeSpan duracion
                ? MensajeBloqueo(duracion)
                : "Usuario o contraseña incorrectos.");
            return View(vistaLogin);
        }

        intentosLogin.RegistrarExito(direccionIp);
        var niveles = await permisos.NivelesAsync(usuario);
        var idIngreso = await bitacora.IngresoAsync(usuario.IdUsuario);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuario.IdUsuario.ToString()),
            new(ClaimTypes.Name, usuario.NombreUsuario),
            new("nombre_completo", $"{usuario.Nombre} {usuario.Apellido1}"),
            new(ClaimTypes.Role, usuario.Rol.NombreRol),
            new("bitacora_ingreso", idIngreso.ToString()),
            new("requiere_cambio", usuario.RequiereCambioContrasena.ToString())
        };
        claims.AddRange(niveles.Select(nivel => new Claim("perm:" + nivel.Key, nivel.Value.ToString())));

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        await bitacora.MovimientoAsync(usuario.IdUsuario, "SEGURIDAD", "LOGIN", "Inicio de sesión");
        return usuario.RequiereCambioContrasena
            ? RedirectToAction("CambiarContrasena", "Seguridad")
            : RedirectToAction("Index", "Dashboard");
    }

    private IActionResult VistaBloqueada(LoginViewModel vistaLogin, TimeSpan espera)
    {
        vistaLogin.Contrasena = "";
        ModelState.Clear();
        ModelState.AddModelError("", MensajeBloqueo(espera));
        return View(vistaLogin);
    }

    private static string MensajeBloqueo(TimeSpan espera) =>
        $"Se superó el límite de 3 intentos fallidos. Espere {Math.Max(1, (int)Math.Ceiling(espera.TotalSeconds))} segundos antes de volver a intentar.";

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()   // RF-015
    {
        try
        {
            if (int.TryParse(User.FindFirstValue("bitacora_ingreso"), out var idIngreso))
                await bitacora.SalidaAsync(idIngreso, SesionConfig.MotivoCierreManual);
        }
        finally
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous] public IActionResult AccesoDenegado() => View();
}
