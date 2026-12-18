using TurneroApp.Application.DTOs.Integracion;
using TurneroApp.Application.Interfaces;
using TurneroApp.Application.Utilities;
using TurneroApp.Domain.Entities;

namespace TurneroApp.Application.Services;

/// <summary>Claves con las que sistemas externos (PentaBot) usan la API de integración de una sucursal.</summary>
public class ClaveIntegracionService
{
    /// <summary>El último uso se guarda como mucho cada 5 minutos, para no escribir en cada pedido.</summary>
    public static readonly TimeSpan IntervaloUltimoUso = TimeSpan.FromMinutes(5);

    private readonly IClaveIntegracionRepository _repo;

    public ClaveIntegracionService(IClaveIntegracionRepository repo) => _repo = repo;

    public async Task<ClaveIntegracionEstadoDto> ObtenerEstadoAsync(Guid sucursalId, string proveedor = ClaveIntegracion.ProveedorPentaBot)
    {
        var clave = await _repo.GetActivaAsync(sucursalId, proveedor);
        return clave is null
            ? new ClaveIntegracionEstadoDto(false, null, null, null)
            : new ClaveIntegracionEstadoDto(true, clave.Ultimos4, clave.FechaCreacionUtc, clave.UltimoUsoUtc);
    }

    /// <summary>Genera una clave nueva y revoca la anterior, si había.</summary>
    public async Task<ClaveIntegracionGeneradaDto> GenerarAsync(Guid sucursalId, string proveedor = ClaveIntegracion.ProveedorPentaBot)
    {
        var ahora = DateTime.UtcNow;
        var anterior = await _repo.GetActivaAsync(sucursalId, proveedor);
        if (anterior is not null)
        {
            anterior.RevocadaUtc = ahora;
            _repo.Update(anterior);
            await _repo.SaveChangesAsync();   // antes de insertar: el índice permite una sola activa
        }

        var legible = ClaveIntegracionGenerador.Generar();
        var nueva = new ClaveIntegracion
        {
            Id = Guid.NewGuid(),
            SucursalId = sucursalId,
            Proveedor = proveedor,
            ClaveHash = ClaveIntegracionGenerador.Hash(legible),
            Ultimos4 = ClaveIntegracionGenerador.Ultimos4(legible),
            FechaCreacionUtc = ahora,
        };
        await _repo.AddAsync(nueva);
        await _repo.SaveChangesAsync();
        return new ClaveIntegracionGeneradaDto(legible, nueva.Ultimos4, ahora);
    }

    /// <summary>Revoca la clave activa. Devuelve false si no había ninguna.</summary>
    public async Task<bool> RevocarAsync(Guid sucursalId, string proveedor = ClaveIntegracion.ProveedorPentaBot)
    {
        var clave = await _repo.GetActivaAsync(sucursalId, proveedor);
        if (clave is null) return false;
        clave.RevocadaUtc = DateTime.UtcNow;
        _repo.Update(clave);
        await _repo.SaveChangesAsync();
        return true;
    }

    /// <summary>La clave activa que corresponde a este texto, o null. Registra el uso.</summary>
    public async Task<ClaveIntegracion?> ValidarAsync(string? claveLegible)
    {
        if (string.IsNullOrWhiteSpace(claveLegible) || !claveLegible.StartsWith(ClaveIntegracionGenerador.Prefijo))
            return null;
        var clave = await _repo.GetActivaPorHashAsync(ClaveIntegracionGenerador.Hash(claveLegible.Trim()));
        if (clave is null) return null;

        var ahora = DateTime.UtcNow;
        if (clave.UltimoUsoUtc is null || ahora - clave.UltimoUsoUtc > IntervaloUltimoUso)
        {
            clave.UltimoUsoUtc = ahora;
            _repo.Update(clave);
            await _repo.SaveChangesAsync();
        }
        return clave;
    }
}
