using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TurneroApp.Application.DTOs.Integracion;
using TurneroApp.IntegrationTests.Helpers;
using TurneroApp.IntegrationTests.Infrastructure;
using Xunit;

namespace TurneroApp.IntegrationTests.Security;

/// <summary>Clave de integración con PentaBot: gestión por el personal y uso con X-Api-Key.</summary>
[Collection("HttpTests")]
public class ClaveIntegracionHttpTests : HttpIntegrationTestBase
{
    public ClaveIntegracionHttpTests(HttpTestFixture factory) : base(factory) { }

    private const string Base = "/api/integraciones/pentabot";

    private async Task<ClaveIntegracionGeneradaDto> GenerarAsync(Guid sucursalId)
    {
        UsarToken(TokenHelper.ParaSucursal(sucursalId));
        var r = await Client.PostAsync($"{Base}/clave?sucursalId={sucursalId}", null);
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await r.Content.ReadFromJsonAsync<ClaveIntegracionGeneradaDto>())!;
    }

    [Fact]
    public async Task Generar_devuelve_la_clave_una_vez_y_el_estado_no_la_muestra()
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        var generada = await GenerarAsync(s.Id);
        generada.Clave.Should().StartWith("tk_");

        var estado = await Client.GetFromJsonAsync<ClaveIntegracionEstadoDto>($"{Base}?sucursalId={s.Id}");
        estado!.Conectada.Should().BeTrue();
        estado.Ultimos4.Should().Be(generada.Clave[^4..]);
        (await Client.GetStringAsync($"{Base}?sucursalId={s.Id}")).Should().NotContain(generada.Clave);

        // En la base solo queda el hash
        var guardada = await Db.ClavesIntegracion.AsNoTracking().SingleAsync(c => c.SucursalId == s.Id);
        guardada.ClaveHash.Should().NotBe(generada.Clave).And.HaveLength(64);
    }

    [Fact]
    public async Task Sin_clave_el_estado_es_desconectado()
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        UsarToken(TokenHelper.ParaSucursal(s.Id));
        var estado = await Client.GetFromJsonAsync<ClaveIntegracionEstadoDto>($"{Base}?sucursalId={s.Id}");
        estado!.Conectada.Should().BeFalse();
    }

    [Fact]
    public async Task Un_profesional_no_puede_generar_ni_revocar()
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        UsarToken(TokenHelper.ParaSucursal(s.Id, rol: "Profesional"));
        (await Client.PostAsync($"{Base}/clave?sucursalId={s.Id}", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.DeleteAsync($"{Base}/clave?sucursalId={s.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task No_se_puede_gestionar_la_clave_de_otra_sucursal()
    {
        var mia = await SeedHelper.SeedSucursalAsync(Db);
        var otra = await SeedHelper.SeedSucursalAsync(Db);
        UsarToken(TokenHelper.ParaSucursal(mia.Id));
        (await Client.PostAsync($"{Base}/clave?sucursalId={otra.Id}", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
