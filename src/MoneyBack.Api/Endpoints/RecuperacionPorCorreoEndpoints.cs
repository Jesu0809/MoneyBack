using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MoneyBack.Api.Data;
using MoneyBack.Api.Dtos;
using MoneyBack.Api.Models;
using MoneyBack.Api.Models.Auth;
using MoneyBack.Api.Services;

namespace MoneyBack.Api.Endpoints;

/// <summary>
/// Recuperar la contraseña con un código de 6 dígitos que llega al correo.
///
/// Con la app abierta a cualquiera, no se puede esperar que todos guarden
/// sus claves de recuperación antes de olvidar la contraseña: el correo es
/// lo que la gente ya sabe usar. Las claves de recuperación siguen
/// funcionando para quien las tenga.
///
/// El código lo genera Identity a partir del sello de seguridad de la
/// cuenta, así que no hace falta tabla ni migración: vence solo en pocos
/// minutos y deja de servir en cuanto la contraseña cambia.
/// </summary>
public static class RecuperacionPorCorreoEndpoints
{
    private const string Proposito = "RecuperarPorCorreo";

    public static void MapRecuperacionPorCorreoEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth/recuperar-por-correo").WithTags("Auth");

        // La pantalla pregunta antes de mostrar la opción: si el servidor no
        // tiene correo configurado, ofrecerla solo haría esperar un correo
        // que nunca va a llegar.
        group.MapGet("/disponible", (IEnviadorCorreo enviador) =>
            Results.Ok(new EstadoRecuperacionCorreoResponse(enviador.Configurado)));

        group.MapPost("/enviar", async (
            EnviarCodigoCorreoRequest request,
            UserManager<Usuario> userManager,
            IEnviadorCorreo enviador,
            ILoggerFactory loggerFactory) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["email"] = ["El correo es obligatorio."]
                });
            }

            if (!enviador.Configurado)
            {
                return Results.Problem(
                    title: "El envío de correos todavía no está activo. Usa una clave de recuperación.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var usuario = await userManager.FindByEmailAsync(request.Email.Trim());

            if (usuario is not null && !await userManager.IsLockedOutAsync(usuario))
            {
                var codigo = await userManager.GenerateUserTokenAsync(
                    usuario, TokenOptions.DefaultEmailProvider, Proposito);
                var destino = usuario.Email!;
                var logger = loggerFactory.CreateLogger("RecuperacionPorCorreo");

                // Se manda en segundo plano: si la respuesta esperara al SMTP,
                // tardaría un par de segundos solo cuando la cuenta existe, y
                // el tiempo de respuesta delataría qué correos están
                // registrados.
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await enviador.EnviarAsync(destino,
                            $"Tu código de MoneyBack: {codigo}",
                            $"Hola,\n\nTu código para cambiar la contraseña de MoneyBack es:\n\n    {codigo}\n\n" +
                            "Vence en pocos minutos. Si no lo pediste tú, ignora este correo: tu contraseña sigue igual.\n\n— MoneyBack");
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "No se pudo enviar el código de recuperación.");
                    }
                });
            }

            // Igual exista o no la cuenta: si respondiera distinto, esto
            // serviría para averiguar qué correos están registrados.
            return Results.Ok();
        }).RequireRateLimiting("auth");

        group.MapPost("/confirmar", async (
            RecuperarPorCorreoRequest request,
            UserManager<Usuario> userManager,
            ApplicationDbContext db) =>
        {
            var errores = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(request.Email)) errores["email"] = ["El correo es obligatorio."];
            if (string.IsNullOrWhiteSpace(request.Codigo)) errores["codigo"] = ["El código es obligatorio."];
            if (string.IsNullOrWhiteSpace(request.NuevaPassword)) errores["nuevaPassword"] = ["La contraseña nueva es obligatoria."];
            if (errores.Count > 0) return Results.ValidationProblem(errores);

            var noCoincide = Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["codigo"] = ["El código no es válido o ya venció. Pide uno nuevo."]
            });

            var usuario = await userManager.FindByEmailAsync(request.Email.Trim());
            if (usuario is null) return noCoincide;

            // Seis dígitos son pocos: sin este tope, alguien podría probarlos
            // todos. Los intentos fallidos cuentan igual que en el login y al
            // quinto la cuenta queda en pausa 15 minutos.
            if (await userManager.IsLockedOutAsync(usuario))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["codigo"] = ["Demasiados intentos. Espera 15 minutos y pide un código nuevo."]
                });
            }

            var codigo = new string(request.Codigo.Where(char.IsDigit).ToArray());
            var valido = await userManager.VerifyUserTokenAsync(
                usuario, TokenOptions.DefaultEmailProvider, Proposito, codigo);

            if (!valido)
            {
                await userManager.AccessFailedAsync(usuario);
                return noCoincide;
            }

            var token = await userManager.GeneratePasswordResetTokenAsync(usuario);
            var resultado = await userManager.ResetPasswordAsync(usuario, token, request.NuevaPassword);

            if (!resultado.Succeeded)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["nuevaPassword"] = resultado.Errors.Select(e => e.Description).ToArray()
                });
            }

            await userManager.ResetAccessFailedCountAsync(usuario);

            // Como con las claves de recuperación: si alguien más estaba
            // adentro con la contraseña vieja, este es el momento de sacarlo.
            var sesiones = await db.RefreshTokens
                .Where(t => t.UsuarioId == usuario.Id && t.RevocadoEn == null)
                .ToListAsync();
            foreach (var sesion in sesiones) sesion.RevocadoEn = DateTime.UtcNow;
            await db.SaveChangesAsync();

            return Results.Ok();
        }).RequireRateLimiting("auth");
    }
}
