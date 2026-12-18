using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TurneroApp.Application.DTOs.Integracion;
using TurneroApp.Application.Services;

namespace TurneroApp.Api.Controllers;

/// <summary>El dueño o un administrativo genera, consulta y revoca la clave de PentaBot de su sucursal.</summary>
[ApiController]
[Route("api/integraciones/pentabot")]
[Authorize]
public class IntegracionesController : ControllerBase
{
    private readonly ClaveIntegracionService _service;

    public IntegracionesController(ClaveIntegracionService service) => _service = service;

    /// <summary>Forbid si no es de la sucursal (salvo SuperAdmin) o, para cambiar la clave, si no es dueño ni administrativo.</summary>
    private IActionResult? ValidarAcceso(Guid sucursalId, bool paraModificar)
    {
        if (User.FindFirstValue("esSuperAdmin") == "true") return null;

        var claim = User.FindFirstValue("sucursalId");
        if (!Guid.TryParse(claim, out var tokenSucursalId) || tokenSucursalId != sucursalId)
            return Forbid();

        if (paraModificar)
        {
            var esAdmin = User.FindFirstValue(ClaimTypes.Role) == "Administrativo";
            var esOwner = User.FindFirstValue("esOwner") == "true";
            if (!esAdmin && !esOwner) return Forbid();
        }
        return null;
    }

    [HttpGet]
    [ProducesResponseType(typeof(ClaveIntegracionEstadoDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Estado([FromQuery] Guid sucursalId)
    {
        if (ValidarAcceso(sucursalId, paraModificar: false) is { } denied) return denied;
        return Ok(await _service.ObtenerEstadoAsync(sucursalId));
    }

    /// <summary>Genera una clave nueva (revoca la anterior). Es la única vez que se devuelve legible.</summary>
    [HttpPost("clave")]
    [ProducesResponseType(typeof(ClaveIntegracionGeneradaDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Generar([FromQuery] Guid sucursalId)
    {
        if (ValidarAcceso(sucursalId, paraModificar: true) is { } denied) return denied;
        return Ok(await _service.GenerarAsync(sucursalId));
    }

    [HttpDelete("clave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revocar([FromQuery] Guid sucursalId)
    {
        if (ValidarAcceso(sucursalId, paraModificar: true) is { } denied) return denied;
        await _service.RevocarAsync(sucursalId);
        return NoContent();
    }
}
