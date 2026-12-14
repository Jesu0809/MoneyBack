using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MoneyBack.Api.Dtos;
using MoneyBack.Api.Services;

namespace MoneyBack.Api.Tests;

/// <summary>
/// Recuperar la contraseña con un código que llega al correo. Lo que importa:
/// que el código sirva una sola vez, que equivocarse cueste, y que la
/// respuesta no delate qué correos están registrados.
/// </summary>
public class RecuperacionPorCorreoTests : IClassFixture<ApiFactory>
{
    private const string ClaveOriginal = "ClaveSegura#2026";
    private const string ClaveNueva = "OtraClaveSegura#2027";

    private readonly WebApplicationFactory<Program> _app;
    private readonly ApiFactory _sinCorreo;
    private readonly CorreoFalso _correo = new();

    public RecuperacionPorCorreoTests(ApiFactory factory)
    {
        _sinCorreo = factory;
        _app = factory.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, c) =>
                c.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:RegistroAbierto"] = "true" }));
            b.ConfigureServices(s =>
            {
                s.RemoveAll<IEnviadorCorreo>();
                s.AddSingleton<IEnviadorCorreo>(_correo);
            });
        });
    }

    private async Task<string> CrearCuentaAsync()
    {
        var email = $"correo-{Guid.NewGuid():N}@test.moneyback";
        var r = await _app.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { nombre = "Prueba", email, password = ClaveOriginal, codigoInvitacion = "" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return email;
    }

    private async Task<string> PedirCodigoAsync(string email)
    {
        var r = await _app.CreateClient().PostAsJsonAsync("/api/auth/recuperar-por-correo/enviar",
            new EnviarCodigoCorreoRequest(email));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await _correo.EsperarCodigoAsync(email);
    }

    private Task<HttpResponseMessage> ConfirmarAsync(string email, string codigo, string clave = ClaveNueva) =>
        _app.CreateClient().PostAsJsonAsync("/api/auth/recuperar-por-correo/confirmar",
            new RecuperarPorCorreoRequest(email, codigo, clave));

    private Task<HttpResponseMessage> EntrarAsync(string email, string clave) =>
        _app.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, clave));

    [Fact]
    public async Task ConElCodigoDelCorreo_SeCambiaLaContrasena()
    {
        var email = await CrearCuentaAsync();
        var codigo = await PedirCodigoAsync(email);

        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(email, codigo)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EntrarAsync(email, ClaveNueva)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await EntrarAsync(email, ClaveOriginal)).StatusCode);
    }

    [Fact]
    public async Task ElCodigoSirveUnaSolaVez()
    {
        var email = await CrearCuentaAsync();
        var codigo = await PedirCodigoAsync(email);

        Assert.Equal(HttpStatusCode.OK, (await ConfirmarAsync(email, codigo)).StatusCode);
        var otraVez = await ConfirmarAsync(email, codigo, "TerceraClave#2028");
        Assert.Equal(HttpStatusCode.BadRequest, otraVez.StatusCode);
    }

    [Fact]
    public async Task UnCodigoEquivocado_NoCambiaNada()
    {
        var email = await CrearCuentaAsync();
        var codigo = await PedirCodigoAsync(email);
        var equivocado = codigo == "000000" ? "111111" : "000000";

        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmarAsync(email, equivocado)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EntrarAsync(email, ClaveOriginal)).StatusCode);
    }

    [Fact]
    public async Task ACincoIntentosFallidos_NiElCodigoCorrectoEntra()
    {
        // Sin el tope, alguien podría probar los millón de códigos posibles.
        var email = await CrearCuentaAsync();
        var codigo = await PedirCodigoAsync(email);
        var equivocado = codigo == "000000" ? "111111" : "000000";

        for (var i = 0; i < 5; i++) await ConfirmarAsync(email, equivocado);

        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmarAsync(email, codigo)).StatusCode);
    }

    [Fact]
    public async Task UnCorreoQueNoExiste_RespondeIgualYNoMandaNada()
    {
        var email = $"nadie-{Guid.NewGuid():N}@test.moneyback";
        var r = await _app.CreateClient().PostAsJsonAsync("/api/auth/recuperar-por-correo/enviar",
            new EnviarCodigoCorreoRequest(email));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        await Task.Delay(200);
        Assert.False(_correo.Enviados.ContainsKey(email));
    }

    [Fact]
    public async Task SinCorreoConfigurado_LaOpcionSeApagaEnVezDeFingir()
    {
        var cliente = _sinCorreo.CreateClient();
        var estado = await cliente.GetFromJsonAsync<EstadoRecuperacionCorreoResponse>("/api/auth/recuperar-por-correo/disponible");
        Assert.False(estado!.Disponible);

        var r = await cliente.PostAsJsonAsync("/api/auth/recuperar-por-correo/enviar",
            new EnviarCodigoCorreoRequest("alguien@test.moneyback"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
    }

    private sealed class CorreoFalso : IEnviadorCorreo
    {
        public ConcurrentDictionary<string, string> Enviados { get; } = new();

        public bool Configurado => true;

        public Task EnviarAsync(string para, string asunto, string texto, CancellationToken ct = default)
        {
            Enviados[para] = texto;
            return Task.CompletedTask;
        }

        // El envío corre en segundo plano a propósito (ver el endpoint), así
        // que la prueba espera a que llegue en vez de leerlo de una.
        public async Task<string> EsperarCodigoAsync(string para)
        {
            for (var i = 0; i < 100; i++)
            {
                if (Enviados.TryRemove(para, out var texto))
                    return Regex.Match(texto, @"\b\d{6}\b").Value;
                await Task.Delay(20);
            }
            throw new TimeoutException($"No llegó ningún correo a {para}.");
        }
    }
}
