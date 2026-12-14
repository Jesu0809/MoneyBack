using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoneyBack.Api.Data;
using MoneyBack.Api.Models.DiaADia;

namespace MoneyBack.Api.Tests;

/// <summary>
/// Una fecha escrita con desfase ("-05:00" o "+00:00") en vez de "Z" llega
/// al endpoint como DateTimeKind.Local, y Postgres rechaza todo lo que no sea
/// UTC con un 500. EF InMemory no lo ve, así que aquí se revisa lo que de
/// verdad se guarda: el mismo instante, marcado como UTC.
/// </summary>
public class FechaConDesfaseTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public FechaConDesfaseTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task UnGastoConFechaHoraColombia_SeGuardaComoElMismoInstanteEnUtc()
    {
        var (cliente, _) = await _factory.CrearClienteAutenticadoAsync();
        var comida = await cliente.CrearCategoriaAsync("Comida", TipoCategoria.Gasto);

        // Se manda el JSON a mano: el cliente de .NET siempre escribe "Z".
        var json = $$"""{"categoriaId":{{comida.Id}},"monto":32000,"fecha":"2026-12-01T10:00:00-05:00","nota":"Almuerzo"}""";
        var respuesta = await cliente.PostAsync("/api/movimientos-diaadia",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var guardado = await db.MovimientosDiaADia.SingleAsync(m => m.Nota == "Almuerzo" && m.CategoriaId == comida.Id);

        Assert.Equal(DateTimeKind.Utc, guardado.Fecha.Kind);
        Assert.Equal(new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc), guardado.Fecha);
    }
}
