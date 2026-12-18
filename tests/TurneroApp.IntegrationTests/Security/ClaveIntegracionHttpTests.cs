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

    private async Task<HttpResponseMessage> ConexionAsync(string? clave)
    {
        SinToken();
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/integracion/conexion");
        if (clave is not null) req.Headers.Add("X-Api-Key", clave);
        return await Client.SendAsync(req);
    }

    [Fact]
    public async Task Con_la_clave_se_ve_la_sucursal_de_la_clave()
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        var clave = (await GenerarAsync(s.Id)).Clave;

        var r = await ConexionAsync(clave);
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        var conexion = await r.Content.ReadFromJsonAsync<ConexionIntegracionDto>();
        conexion!.SucursalId.Should().Be(s.Id);
        conexion.Nombre.Should().Be(s.Nombre);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("tk_inventada")]
    [InlineData("cualquier cosa")]
    public async Task Sin_clave_o_con_una_inventada_responde_401(string? clave) =>
        (await ConexionAsync(clave)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Generar_otra_clave_deja_sin_efecto_la_anterior()
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        var vieja = (await GenerarAsync(s.Id)).Clave;
        var nueva = (await GenerarAsync(s.Id)).Clave;
        (await ConexionAsync(vieja)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ConexionAsync(nueva)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Revocar_corta_la_conexion_y_el_estado_queda_desconectado()
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        var clave = (await GenerarAsync(s.Id)).Clave;
        (await Client.DeleteAsync($"{Base}/clave?sucursalId={s.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ConexionAsync(clave)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        UsarToken(TokenHelper.ParaSucursal(s.Id));
        (await Client.GetFromJsonAsync<ClaveIntegracionEstadoDto>($"{Base}?sucursalId={s.Id}"))!.Conectada.Should().BeFalse();
    }

    [Theory]
    [InlineData("/api/turnos")]
    [InlineData("/api/clientes")]
    [InlineData("/api/servicios")]
    public async Task La_clave_no_sirve_para_las_direcciones_del_personal(string url)
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        var clave = (await GenerarAsync(s.Id)).Clave;
        SinToken();
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("X-Api-Key", clave);
        (await Client.SendAsync(req)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Usar_la_clave_registra_el_ultimo_uso()
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        var clave = (await GenerarAsync(s.Id)).Clave;
        await ConexionAsync(clave);
        var guardada = await Db.ClavesIntegracion.AsNoTracking().SingleAsync(c => c.SucursalId == s.Id);
        guardada.UltimoUsoUtc.Should().NotBeNull();
    }
}
