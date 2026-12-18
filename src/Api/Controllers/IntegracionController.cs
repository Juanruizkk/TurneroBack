using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TurneroApp.Api.Services;
using TurneroApp.Application.DTOs.Integracion;
using TurneroApp.Application.Interfaces;

namespace TurneroApp.Api.Controllers;

/// <summary>API para sistemas externos (PentaBot). Autentica con X-Api-Key y ve solo la sucursal de la clave.</summary>
[ApiController]
[Route("api/integracion")]
[Authorize(AuthenticationSchemes = ClaveIntegracionAuthHandler.Esquema)]
public class IntegracionController : ControllerBase
{
    private readonly ISucursalRepository _sucursales;

    public IntegracionController(ISucursalRepository sucursales) => _sucursales = sucursales;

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
}
