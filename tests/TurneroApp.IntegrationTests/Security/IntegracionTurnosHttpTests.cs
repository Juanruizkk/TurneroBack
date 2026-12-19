using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TurneroApp.Application.DTOs.Integracion;
using TurneroApp.Domain.Entities;
using TurneroApp.Domain.Enums;
using TurneroApp.IntegrationTests.Helpers;
using TurneroApp.IntegrationTests.Infrastructure;
using Xunit;

namespace TurneroApp.IntegrationTests.Security;

/// <summary>La API de integración que usa PentaBot: negocio, servicios, horarios y turnos.</summary>
[Collection("HttpTests")]
public class IntegracionTurnosHttpTests : HttpIntegrationTestBase
{
    public IntegracionTurnosHttpTests(HttpTestFixture factory) : base(factory) { }

    /// <summary>Un día hábil futuro (para que la anticipación mínima no moleste) y su nombre en la configuración.</summary>
    private static readonly DateOnly Dia = ProximoLunes();
    private static DateOnly ProximoLunes()
    {
        var d = DateOnly.FromDateTime(DateTime.Now).AddDays(1);
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return d;
    }
    private static DateTime A(int hora, int min = 0) => Dia.ToDateTime(new TimeOnly(hora, min));

    private record Negocio(Sucursal Sucursal, Servicio Servicio, Usuario Ana, Usuario Beto, string Clave);

    /// <summary>Sucursal abierta los lunes 9 a 12, un servicio de 60 min y dos profesionales; devuelve también la clave.</summary>
    private async Task<Negocio> SeedNegocioAsync(bool permiteCancelar = true, int horasMinimas = 24,
        ModoConfirmacionTurnos modo = ModoConfirmacionTurnos.Automatico, bool requiereSena = false)
    {
        var s = await SeedHelper.SeedSucursalAsync(Db);
        var config = await SeedHelper.SeedConfiguracionAsync(Db, s.Id, SeedHelper.HorarioJson("Lunes", "09:00", "12:00"));
        config.PermiteCancelacionCliente = permiteCancelar;
        config.HorasMinimasCancelacion = horasMinimas;
        config.ModoConfirmacionTurnos = modo;
        var servicio = await SeedHelper.SeedServicioAsync(Db, s.Id, duracionAgendaMin: 60);
        servicio.Nombre = "Corte";
        servicio.RequiereSena = requiereSena;
        if (requiereSena) { servicio.TipoSena = TipoSena.Fija; servicio.ValorSena = 1000m; }
        await Db.SaveChangesAsync();

        var ana = await SeedHelper.SeedProfesionalAsync(Db); ana.Nombre = "Ana"; ana.Apellido = "Paz";
        var beto = await SeedHelper.SeedProfesionalAsync(Db); beto.Nombre = "Beto"; beto.Apellido = "Ruiz";
        await Db.SaveChangesAsync();
        await SeedHelper.SeedUsuarioSucursalRolAsync(Db, s.Id, ana.Id);
        await SeedHelper.SeedUsuarioSucursalRolAsync(Db, s.Id, beto.Id);

        UsarToken(TokenHelper.ParaSucursal(s.Id));
        var r = await Client.PostAsync($"/api/integraciones/pentabot/clave?sucursalId={s.Id}", null);
        var clave = (await r.Content.ReadFromJsonAsync<ClaveIntegracionGeneradaDto>())!.Clave;
        SinToken();
        return new Negocio(s, servicio, ana, beto, clave);
    }

    private HttpRequestMessage Pedido(HttpMethod metodo, string url, string clave, object? body = null)
    {
        var req = new HttpRequestMessage(metodo, url);
        req.Headers.Add("X-Api-Key", clave);
        if (body is not null) req.Content = JsonContent.Create(body);
        return req;
    }

    private async Task<T> GetAsync<T>(string url, string clave)
    {
        var r = await Client.SendAsync(Pedido(HttpMethod.Get, url, clave));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private Task<HttpResponseMessage> ReservarAsync(Negocio n, DateTime inicio, Guid profesionalId, string telefono = "5493511234567") =>
        Client.SendAsync(Pedido(HttpMethod.Post, "/api/integracion/turnos", n.Clave, new
        {
            nombre = "Lucía", telefono, servicioId = n.Servicio.Id, profesionalId, fechaHoraInicio = inicio, canal = "WhatsApp",
        }));

    private static async Task<string> CodigoAsync(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<ErrorIntegracionDto>())!.Codigo;

    [Fact]
    public async Task Negocio_devuelve_reglas_y_horarios()
    {
        var n = await SeedNegocioAsync(permiteCancelar: true, horasMinimas: 12);
        var negocio = await GetAsync<NegocioIntegracionDto>("/api/integracion/negocio", n.Clave);
        negocio.SucursalId.Should().Be(n.Sucursal.Id);
        negocio.PermiteCancelacionCliente.Should().BeTrue();
        negocio.HorasMinimasCancelacion.Should().Be(12);
        negocio.ZonaHoraria.Should().Be("America/Argentina/Buenos_Aires");
        negocio.Horarios.Should().ContainKey("Lunes");
    }

    [Fact]
    public async Task Servicios_con_sus_profesionales()
    {
        var n = await SeedNegocioAsync();
        var servicios = await GetAsync<List<ServicioIntegracionDto>>("/api/integracion/servicios", n.Clave);
        var corte = servicios.Single(s => s.Id == n.Servicio.Id);
        corte.DuracionMin.Should().Be(60);
        corte.Profesionales.Select(p => p.Nombre).Should().BeEquivalentTo(["Ana Paz", "Beto Ruiz"]);
    }

    [Fact]
    public async Task Horarios_agrupados_con_todos_los_profesionales_libres()
    {
        var n = await SeedNegocioAsync();
        var cliente = await SeedHelper.SeedClienteAsync(Db, n.Sucursal.Id);
        await SeedHelper.SeedTurnoAsync(Db, n.Sucursal.Id, cliente.Id, n.Servicio.Id, n.Ana.Id, A(9), 60);

        var dias = await GetAsync<List<DiaHorariosDto>>(
            $"/api/integracion/horarios?servicioId={n.Servicio.Id}&desde={Dia:yyyy-MM-dd}&dias=1", n.Clave);
        var lunes = dias.Single();
        lunes.Fecha.Should().Be(Dia.ToString("yyyy-MM-dd"));
        lunes.Horarios.Select(h => h.Hora).Should().Equal("09:00", "10:00", "11:00");
        lunes.Horarios[0].Profesionales.Select(p => p.Nombre).Should().Equal("Beto Ruiz");   // Ana ocupada a las 9
        lunes.Horarios[1].Profesionales.Should().HaveCount(2);

        var soloAna = await GetAsync<List<DiaHorariosDto>>(
            $"/api/integracion/horarios?servicioId={n.Servicio.Id}&desde={Dia:yyyy-MM-dd}&dias=1&profesionalId={n.Ana.Id}", n.Clave);
        soloAna.Single().Horarios.Select(h => h.Hora).Should().Equal("10:00", "11:00");
    }

    [Fact]
    public async Task Reservar_crea_el_turno_con_origen_chat_y_lo_encuentra_por_telefono()
    {
        var n = await SeedNegocioAsync();
        var r = await ReservarAsync(n, A(10), n.Ana.Id, telefono: "5493511234567");
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var turno = (await r.Content.ReadFromJsonAsync<TurnoIntegracionDto>())!;
        turno.Estado.Should().Be("Confirmado");
        turno.ProfesionalNombre.Should().Be("Ana Paz");

        var guardado = await Db.Turnos.AsNoTracking().SingleAsync(t => t.Id == turno.Id);
        guardado.Origen.Should().Be(OrigenTurno.Chat);
        guardado.CanalOrigen.Should().Be("WhatsApp");

        // Mismo cliente aunque el teléfono venga en otro formato
        var turnos = await GetAsync<List<TurnoIntegracionDto>>("/api/integracion/turnos?telefono=351-123-4567", n.Clave);
        turnos.Select(t => t.Id).Should().Equal(turno.Id);
    }

    [Fact]
    public async Task Reservar_reusa_el_cliente_existente_aunque_su_telefono_tenga_otro_formato()
    {
        var n = await SeedNegocioAsync();
        var cliente = await SeedHelper.SeedClienteAsync(Db, n.Sucursal.Id);
        cliente.Telefono = "351 123-4567";
        await Db.SaveChangesAsync();

        (await ReservarAsync(n, A(10), n.Ana.Id, telefono: "5493511234567")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Db.Clientes.AsNoTracking().CountAsync(c => c.SucursalId == n.Sucursal.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Con_modo_manual_el_turno_queda_pendiente()
    {
        var n = await SeedNegocioAsync(modo: ModoConfirmacionTurnos.Manual);
        var turno = (await (await ReservarAsync(n, A(10), n.Ana.Id)).Content.ReadFromJsonAsync<TurnoIntegracionDto>())!;
        turno.Estado.Should().Be("Pendiente");
    }

    [Fact]
    public async Task Reservar_un_horario_ocupado_o_fuera_de_horario_responde_409()
    {
        var n = await SeedNegocioAsync();
        (await ReservarAsync(n, A(10), n.Ana.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        var ocupado = await ReservarAsync(n, A(10), n.Ana.Id, telefono: "5493519999999");
        ocupado.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoAsync(ocupado)).Should().Be("horario_no_disponible");

        var cerrado = await ReservarAsync(n, A(15), n.Beto.Id);
        cerrado.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Un_servicio_con_sena_no_se_reserva_por_chat()
    {
        var n = await SeedNegocioAsync(requiereSena: true);
        var r = await ReservarAsync(n, A(10), n.Ana.Id);
        r.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoAsync(r)).Should().Be("requiere_sena");
    }

    [Fact]
    public async Task Cancelar_respeta_si_el_negocio_lo_permite()
    {
        var n = await SeedNegocioAsync(permiteCancelar: false);
        var turno = (await (await ReservarAsync(n, A(10), n.Ana.Id)).Content.ReadFromJsonAsync<TurnoIntegracionDto>())!;
        var r = await Client.SendAsync(Pedido(HttpMethod.Post, $"/api/integracion/turnos/{turno.Id}/cancelar", n.Clave));
        r.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodigoAsync(r)).Should().Be("cancelacion_no_permitida");
    }

    [Fact]
    public async Task Cancelar_respeta_las_horas_minimas()
    {
        var n = await SeedNegocioAsync(horasMinimas: 24 * 30);   // un mes: el próximo lunes queda adentro del plazo
        var turno = (await (await ReservarAsync(n, A(10), n.Ana.Id)).Content.ReadFromJsonAsync<TurnoIntegracionDto>())!;
        var r = await Client.SendAsync(Pedido(HttpMethod.Post, $"/api/integracion/turnos/{turno.Id}/cancelar", n.Clave));
        (await CodigoAsync(r)).Should().Be("fuera_de_plazo");
    }

    [Fact]
    public async Task Cancelar_dentro_de_las_reglas_libera_el_horario()
    {
        var n = await SeedNegocioAsync(horasMinimas: 1);
        var turno = (await (await ReservarAsync(n, A(10), n.Ana.Id)).Content.ReadFromJsonAsync<TurnoIntegracionDto>())!;
        var r = await Client.SendAsync(Pedido(HttpMethod.Post, $"/api/integracion/turnos/{turno.Id}/cancelar", n.Clave));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<TurnoIntegracionDto>())!.Estado.Should().Be("CanceladoCliente");
        (await GetAsync<List<TurnoIntegracionDto>>("/api/integracion/turnos?telefono=5493511234567", n.Clave)).Should().BeEmpty();
    }

    [Fact]
    public async Task Reprogramar_mueve_el_turno_aunque_se_superponga_con_su_horario_anterior()
    {
        var n = await SeedNegocioAsync(horasMinimas: 1);
        var turno = (await (await ReservarAsync(n, A(10), n.Ana.Id)).Content.ReadFromJsonAsync<TurnoIntegracionDto>())!;

        var r = await Client.SendAsync(Pedido(HttpMethod.Post, $"/api/integracion/turnos/{turno.Id}/reprogramar", n.Clave,
            new { fechaHoraInicio = A(11), profesionalId = n.Ana.Id }));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<TurnoIntegracionDto>())!.FechaHoraInicio.Should().Be(A(11));

        var ocupado = await Client.SendAsync(Pedido(HttpMethod.Post, $"/api/integracion/turnos/{turno.Id}/reprogramar", n.Clave,
            new { fechaHoraInicio = A(15), profesionalId = n.Ana.Id }));
        (await CodigoAsync(ocupado)).Should().Be("horario_no_disponible");
    }

    [Fact]
    public async Task No_se_ven_ni_se_tocan_turnos_de_otra_sucursal()
    {
        var mia = await SeedNegocioAsync();
        var otra = await SeedNegocioAsync();
        var turnoAjeno = (await (await ReservarAsync(otra, A(10), otra.Ana.Id)).Content.ReadFromJsonAsync<TurnoIntegracionDto>())!;

        (await Client.SendAsync(Pedido(HttpMethod.Get, $"/api/integracion/turnos/{turnoAjeno.Id}", mia.Clave)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.SendAsync(Pedido(HttpMethod.Post, $"/api/integracion/turnos/{turnoAjeno.Id}/cancelar", mia.Clave)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<List<TurnoIntegracionDto>>("/api/integracion/turnos?telefono=5493511234567", mia.Clave)).Should().BeEmpty();
    }
}
