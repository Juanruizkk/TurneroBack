using System.Text.Json;
using TurneroApp.Application.DTOs.Ajustes;
using TurneroApp.Application.DTOs.Integracion;
using TurneroApp.Application.DTOs.Turno;
using TurneroApp.Application.Exceptions;
using TurneroApp.Application.Interfaces;
using TurneroApp.Application.Utilities;
using TurneroApp.Domain.Entities;
using TurneroApp.Domain.Enums;

namespace TurneroApp.Application.Services;

/// <summary>
/// Lo que PentaBot necesita del turnero. Reusa el cálculo de horarios, la creación, la cancelación por enlace
/// y la reprogramación existentes; suma las reglas que en la web resuelve la pantalla.
/// </summary>
public class IntegracionTurnosService
{
    public const string ZonaHoraria = "America/Argentina/Buenos_Aires";
    public const int MaxDiasPorConsulta = 14;

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static readonly EstadoTurno[] Activos = [EstadoTurno.Pendiente, EstadoTurno.Confirmado, EstadoTurno.PendientePago, EstadoTurno.Reprogramado];

    private readonly ISucursalRepository _sucursales;
    private readonly IServicioRepository _servicios;
    private readonly IUsuarioSucursalRolRepository _usrs;
    private readonly IClienteRepository _clientes;
    private readonly ITurnoRepository _turnos;
    private readonly PublicoService _publico;
    private readonly TurnoService _turnoService;

    public IntegracionTurnosService(ISucursalRepository sucursales, IServicioRepository servicios, IUsuarioSucursalRolRepository usrs,
        IClienteRepository clientes, ITurnoRepository turnos, PublicoService publico, TurnoService turnoService)
    {
        _sucursales = sucursales; _servicios = servicios; _usrs = usrs; _clientes = clientes;
        _turnos = turnos; _publico = publico; _turnoService = turnoService;
    }

    // ── Negocio y servicios ──────────────────────────────────────────────────

    public async Task<NegocioIntegracionDto> NegocioAsync(Guid sucursalId)
    {
        var s = await _sucursales.GetByIdConConfiguracionAsync(sucursalId)
            ?? throw new IntegracionTurnosException(IntegracionTurnosException.NegocioNoDisponible, "La sucursal no existe.", 404);
        var c = s.ConfiguracionSucursal;
        var horarios = string.IsNullOrWhiteSpace(c?.HorariosAtencionJson) || c!.HorariosAtencionJson == "{}"
            ? AjustesService.HorariosDefault
            : JsonSerializer.Deserialize<Dictionary<string, HorarioDiaDto>>(c.HorariosAtencionJson, Json) ?? AjustesService.HorariosDefault;
        return new NegocioIntegracionDto(
            s.Id, s.Nombre, s.Slug, s.Moneda, ZonaHoraria, s.Direccion, s.Telefono, horarios,
            c?.PermiteCancelacionCliente ?? false, c?.HorasMinimasCancelacion ?? 0,
            (c?.ModoConfirmacionTurnos ?? ModoConfirmacionTurnos.Automatico).ToString(),
            c?.MinutosAnticipacionMinimaReserva ?? 60, c?.DiasMaximosReservaFutura ?? 30);
    }

    public async Task<List<ServicioIntegracionDto>> ServiciosAsync(Guid sucursalId)
    {
        var servicios = await _servicios.GetBySucursalAsync(sucursalId);
        var profesionales = (await _usrs.GetBySucursalAsync(sucursalId))
            .Where(u => u.Estado == EstadoUsuario.Activo && (u.Rol == RolUsuario.Profesional || u.Rol == RolUsuario.Administrativo))
            .ToList();
        var result = new List<ServicioIntegracionDto>();
        foreach (var s in servicios)
        {
            var conDias = await _servicios.GetByIdConDiasAsync(s.Id) ?? s;
            var quienes = profesionales
                .Where(u => u.Servicios.Count == 0 || u.Servicios.Any(x => x.ServicioId == s.Id))
                .Select(u => new ProfesionalIntegracionDto(u.UsuarioId, $"{u.Usuario.Nombre} {u.Usuario.Apellido}".Trim()))
                .OrderBy(p => p.Nombre).ToList();
            result.Add(new ServicioIntegracionDto(s.Id, s.Nombre, s.Descripcion, s.Precio, s.DuracionClienteMin, s.RequiereSena,
                conDias.DiasDisponibles.OrderBy(d => d.DiaSemana).Select(d => d.DiaSemana.ToString()).ToList(), quienes));
        }
        return result;
    }

    // ── Horarios ─────────────────────────────────────────────────────────────

    public async Task<List<DiaHorariosDto>> HorariosAsync(Guid sucursalId, Guid servicioId, DateOnly desde, int dias,
        Guid? profesionalId, Guid? excluirTurnoId = null)
    {
        var s = await _sucursales.GetByIdConConfiguracionAsync(sucursalId)
            ?? throw new IntegracionTurnosException(IntegracionTurnosException.NegocioNoDisponible, "La sucursal no existe.", 404);
        if (await _servicios.GetByIdAsync(servicioId) is not { } servicio || servicio.SucursalId != sucursalId)
            throw new IntegracionTurnosException(IntegracionTurnosException.ServicioNoEncontrado, "El servicio no existe.", 404);

        var hoy = DateOnly.FromDateTime(DateTime.Now);
        if (desde < hoy) desde = hoy;
        var maxDias = s.ConfiguracionSucursal?.DiasMaximosReservaFutura ?? 30;
        var hasta = maxDias > 0 ? hoy.AddDays(maxDias) : hoy.AddDays(365);
        dias = Math.Clamp(dias, 1, MaxDiasPorConsulta);

        var result = new List<DiaHorariosDto>();
        for (var d = desde; d < desde.AddDays(dias) && d <= hasta; d = d.AddDays(1))
        {
            var slots = await _publico.ObtenerSlotsAsync(s.Slug, d, servicioId, excluirTurnoId);
            var horarios = slots
                .Where(x => profesionalId is null || x.ProfesionalId == profesionalId.ToString())
                .GroupBy(x => x.Hora)
                .Select(g => new HorarioLibreDto(g.Key, g.Select(x => new ProfesionalIntegracionDto(Guid.Parse(x.ProfesionalId), x.ProfesionalNombre)).ToList()))
                .OrderBy(h => h.Hora)
                .ToList();
            if (horarios.Count > 0) result.Add(new DiaHorariosDto(d.ToString("yyyy-MM-dd"), horarios));
        }
        return result;
    }

    /// <summary>Lanza horario_no_disponible si ese profesional no está libre a esa hora (con todas las reglas del negocio).</summary>
    private async Task ValidarHorarioLibreAsync(Guid sucursalId, Guid servicioId, DateTime inicio, Guid profesionalId, Guid? excluirTurnoId = null)
    {
        var dia = await HorariosAsync(sucursalId, servicioId, DateOnly.FromDateTime(inicio), 1, profesionalId, excluirTurnoId);
        var hora = inicio.ToString("HH:mm");
        if (!dia.Any(d => d.Horarios.Any(h => h.Hora == hora)))
            throw new IntegracionTurnosException(IntegracionTurnosException.HorarioNoDisponible,
                "Ese horario ya no está disponible.", 409);
    }

    // ── Turnos ───────────────────────────────────────────────────────────────

    public async Task<TurnoIntegracionDto> ReservarAsync(Guid sucursalId, ReservarTurnoIntegracionDto dto)
    {
        var ultimosDiez = TelefonoHelper.UltimosDiez(dto.Telefono)
            ?? throw new IntegracionTurnosException(IntegracionTurnosException.DatosInvalidos, "El teléfono no es válido.", 400);
        if (await _servicios.GetByIdAsync(dto.ServicioId) is not { } servicio || servicio.SucursalId != sucursalId)
            throw new IntegracionTurnosException(IntegracionTurnosException.ServicioNoEncontrado, "El servicio no existe.", 404);
        if (servicio.RequiereSena)
            throw new IntegracionTurnosException(IntegracionTurnosException.RequiereSena,
                "Este servicio pide seña: se reserva desde la web del negocio.");

        await ValidarHorarioLibreAsync(sucursalId, dto.ServicioId, dto.FechaHoraInicio, dto.ProfesionalId);

        var cliente = (await _clientes.BuscarPorTelefonoFlexibleAsync(sucursalId, ultimosDiez)).FirstOrDefault();
        if (cliente is null)
        {
            cliente = new Cliente
            {
                Id = Guid.NewGuid(), SucursalId = sucursalId, Nombre = dto.Nombre.Trim(),
                Apellido = string.IsNullOrWhiteSpace(dto.Apellido) ? "-" : dto.Apellido.Trim(),
                Telefono = dto.Telefono.Trim(), Activo = true,
            };
            await _clientes.AddAsync(cliente);
            await _clientes.SaveChangesAsync();
        }

        try
        {
            var creado = await _turnoService.CreateAsync(new CreateTurnoDto
            {
                SucursalId = sucursalId, ClienteId = cliente.Id, ServicioId = dto.ServicioId,
                ProfesionalId = dto.ProfesionalId, FechaHoraInicio = dto.FechaHoraInicio, CanalOrigen = dto.Canal,
            }, OrigenTurno.Chat);
            return await TurnoAsync(sucursalId, creado.Id);
        }
        catch (SuscripcionVencidaException ex)
        {
            throw new IntegracionTurnosException(IntegracionTurnosException.NegocioNoDisponible, ex.Message, 402);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("ya tiene un turno"))
        {
            throw new IntegracionTurnosException(IntegracionTurnosException.HorarioNoDisponible, "Ese horario ya no está disponible.", 409);
        }
        catch (InvalidOperationException ex)
        {
            throw new IntegracionTurnosException(IntegracionTurnosException.DatosInvalidos, ex.Message);
        }
    }

    /// <summary>Próximos turnos activos de un teléfono (en cualquier formato).</summary>
    public async Task<List<TurnoIntegracionDto>> TurnosDeTelefonoAsync(Guid sucursalId, string telefono)
    {
        var ultimosDiez = TelefonoHelper.UltimosDiez(telefono);
        if (ultimosDiez is null) return [];
        var ahora = DateTime.Now;
        var result = new List<TurnoIntegracionDto>();
        foreach (var c in await _clientes.BuscarPorTelefonoFlexibleAsync(sucursalId, ultimosDiez))
            result.AddRange((await _turnos.GetByClienteAsync(c.Id))
                .Where(t => t.SucursalId == sucursalId && t.FechaHoraInicio >= ahora && Activos.Contains(t.Estado))
                .Select(Map));
        return result.OrderBy(t => t.FechaHoraInicio).ToList();
    }

    public async Task<TurnoIntegracionDto> TurnoAsync(Guid sucursalId, Guid turnoId) => Map(await TurnoDeLaSucursalAsync(sucursalId, turnoId));

    public async Task<TurnoIntegracionDto> CancelarAsync(Guid sucursalId, Guid turnoId)
    {
        var turno = await TurnoDeLaSucursalAsync(sucursalId, turnoId);
        await ValidarQueSePuedeModificarAsync(sucursalId, turno);
        await _turnoService.CancelarPorTokenAsync(turno.TokenGestion);
        return await TurnoAsync(sucursalId, turnoId);
    }

    public async Task<TurnoIntegracionDto> ReprogramarAsync(Guid sucursalId, Guid turnoId, ReprogramarTurnoIntegracionDto dto)
    {
        var turno = await TurnoDeLaSucursalAsync(sucursalId, turnoId);
        await ValidarQueSePuedeModificarAsync(sucursalId, turno);
        await ValidarHorarioLibreAsync(sucursalId, turno.ServicioId, dto.FechaHoraInicio, dto.ProfesionalId, turno.Id);
        try
        {
            await _turnoService.UpdateEstadoAsync(turno.Id, new UpdateTurnoDto
            {
                Estado = turno.Estado, FechaHoraInicio = dto.FechaHoraInicio, ProfesionalId = dto.ProfesionalId,
            });
        }
        catch (InvalidOperationException)
        {
            throw new IntegracionTurnosException(IntegracionTurnosException.HorarioNoDisponible, "Ese horario ya no está disponible.", 409);
        }
        return await TurnoAsync(sucursalId, turnoId);
    }

    // ── Ayudas ───────────────────────────────────────────────────────────────

    private async Task<Turno> TurnoDeLaSucursalAsync(Guid sucursalId, Guid turnoId)
    {
        var turno = await _turnos.GetByIdConRelacionesAsync(turnoId);
        if (turno is null || turno.SucursalId != sucursalId)
            throw new IntegracionTurnosException(IntegracionTurnosException.TurnoNoEncontrado, "El turno no existe.", 404);
        return turno;
    }

    /// <summary>Reglas del negocio para que el cliente cancele o reprograme por su cuenta.</summary>
    private async Task ValidarQueSePuedeModificarAsync(Guid sucursalId, Turno turno)
    {
        if (!Activos.Contains(turno.Estado) || turno.FechaHoraInicio < DateTime.Now)
            throw new IntegracionTurnosException(IntegracionTurnosException.TurnoNoModificable,
                "Este turno ya no se puede modificar.");
        var config = (await _sucursales.GetByIdConConfiguracionAsync(sucursalId))?.ConfiguracionSucursal;
        if (config is null || !config.PermiteCancelacionCliente)
            throw new IntegracionTurnosException(IntegracionTurnosException.CancelacionNoPermitida,
                "El negocio no permite cancelar o cambiar turnos por esta vía.");
        if (turno.FechaHoraInicio - DateTime.Now < TimeSpan.FromHours(config.HorasMinimasCancelacion))
            throw new IntegracionTurnosException(IntegracionTurnosException.FueraDePlazo,
                $"Los turnos se pueden cancelar o cambiar hasta {config.HorasMinimasCancelacion} h antes.");
    }

    private static TurnoIntegracionDto Map(Turno t) => new(
        t.Id, t.ServicioId, t.Servicio?.Nombre ?? "", t.ProfesionalId,
        t.Profesional is null ? "" : $"{t.Profesional.Nombre} {t.Profesional.Apellido}".Trim(),
        t.FechaHoraInicio, t.FechaHoraFin, t.Estado.ToString(), t.PrecioServicio);
}
