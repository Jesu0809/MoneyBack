using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MoneyBack.Api.Models;
using MoneyBack.Api.Models.Auth;

namespace MoneyBack.Api.Tests;

/// <summary>
/// La app abierta a internet: cualquiera crea su cuenta sin código.
///
/// Lo delicado es el administrador. Con invitación, el primero en registrarse
/// era siempre Jesús; con la puerta abierta puede ser un desconocido, así que
/// en ese modo nadie se vuelve administrador solo por llegar primero.
/// </summary>
public class RegistroAbiertoTests : IClassFixture<ApiFactory>
{
    private readonly WebApplicationFactory<Program> _abierta;
    private readonly ApiFactory _conInvitacion;

    public RegistroAbiertoTests(ApiFactory factory)
    {
        _conInvitacion = factory;
        // Auth se lee con IOptions en cada petición (no antes de Build, como
        // Jwt), así que aquí sí se puede sobrescribir por configuración.
        _abierta = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:RegistroAbierto"] = "true" })));
    }

    private static object Cuenta(string codigo = "") =>
        new { nombre = "Persona nueva", email = $"nueva-{Guid.NewGuid():N}@correo.co", password = "ClaveSegura#2026", codigoInvitacion = codigo };

    [Fact]
    public async Task ConRegistroAbierto_SeCreaLaCuentaSinCodigo()
    {
        var r = await _abierta.CreateClient().PostAsJsonAsync("/api/auth/register", Cuenta());
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
    }

    [Fact]
    public async Task ConRegistroAbierto_ElPrimeroEnLlegarNoQuedaComoAdministrador()
    {
        var r = await _abierta.CreateClient().PostAsJsonAsync("/api/auth/register", Cuenta());
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);

        using var scope = _abierta.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        Assert.Empty(await userManager.GetUsersInRoleAsync(Roles.SuperAdmin));
    }

    [Fact]
    public async Task ConRegistroAbierto_UnCodigoEquivocadoSigueSiendoRechazado()
    {
        // Un enlace dañado no debe "colarse" como registro abierto y dejar la
        // invitación verdadera sin marcar.
        var r = await _abierta.CreateClient().PostAsJsonAsync("/api/auth/register", Cuenta("NO-EXISTE"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task SinRegistroAbierto_ElCodigoSigueSiendoObligatorio()
    {
        var r = await _conInvitacion.CreateClient().PostAsJsonAsync("/api/auth/register", Cuenta());
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }
}
