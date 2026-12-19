using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TurneroApp.Api.Services;
using TurneroApp.Application.DTOs.Integracion;
using TurneroApp.Application.Exceptions;
using TurneroApp.Application.Services;
using TurneroApp.Application.Interfaces;

namespace TurneroApp.Api.Controllers;

/// <summary>API para sistemas externos (PentaBot). Autentica con X-Api-Key y ve solo la sucursal de la clave.</summary>
[ApiController]
[Route("api/integracion")]
[Authorize(AuthenticationSchemes = ClaveIntegracionAuthHandler.Esquema)]
public class IntegracionController : ControllerBase
{
    private readonly ISucursalRepository _sucursales;
    private readonly IntegracionTurnosService _turnos;

    public IntegracionController(ISucursalRepository sucursales, IntegracionTurnosService turnos)
    {
        _sucursales = sucursales;
        _turnos = turnos;
    }

    private Guid SucursalId => Guid.Parse(User.FindFirst("sucursalId")!.Value);

    /// <summary>Para conectar y para "Probar conexión": de qué sucursal es la clave.</summary>
    [HttpGet("conexion")]
    [ProducesResponseType(typeof(ConexionIntegracionDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Conexion()
    {
        var s = await _sucursales.GetByIdAsync(SucursalId);
        if (s is null) return Unauthorized();
        return Ok(new ConexionIntegracionDto(s.Id, s.Nombre, s.Slug));
    }

    private async Task<IActionResult> Ejecutar<T>(Func<Task<T>> accion)
    {
        try { return Ok(await accion()); }
        catch (IntegracionTurnosException ex)
        {
            return StatusCode(ex.Status, new ErrorIntegracionDto(ex.Codigo, ex.Message));
        }
    }

    [HttpGet("negocio")]
    public Task<IActionResult> Negocio() => Ejecutar(() => _turnos.NegocioAsync(SucursalId));

    [HttpGet("servicios")]
    public Task<IActionResult> Servicios() => Ejecutar(() => _turnos.ServiciosAsync(SucursalId));

    [HttpGet("horarios")]
    public Task<IActionResult> Horarios([FromQuery] Guid servicioId, [FromQuery] string? desde, [FromQuery] int dias = 7, [FromQuery] Guid? profesionalId = null)
    {
        var inicio = DateOnly.TryParse(desde, out var d) ? d : DateOnly.FromDateTime(DateTime.Now);
        return Ejecutar(() => _turnos.HorariosAsync(SucursalId, servicioId, inicio, dias, profesionalId));
    }

    [HttpPost("turnos")]
    public Task<IActionResult> Reservar([FromBody] ReservarTurnoIntegracionDto dto) => Ejecutar(() => _turnos.ReservarAsync(SucursalId, dto));

    [HttpGet("turnos")]
    public Task<IActionResult> TurnosDeTelefono([FromQuery] string telefono) => Ejecutar(() => _turnos.TurnosDeTelefonoAsync(SucursalId, telefono));

    [HttpGet("turnos/{id:guid}")]
    public Task<IActionResult> Turno(Guid id) => Ejecutar(() => _turnos.TurnoAsync(SucursalId, id));

    [HttpPost("turnos/{id:guid}/cancelar")]
    public Task<IActionResult> Cancelar(Guid id) => Ejecutar(() => _turnos.CancelarAsync(SucursalId, id));

    [HttpPost("turnos/{id:guid}/reprogramar")]
    public Task<IActionResult> Reprogramar(Guid id, [FromBody] ReprogramarTurnoIntegracionDto dto) =>
        Ejecutar(() => _turnos.ReprogramarAsync(SucursalId, id, dto));
}
