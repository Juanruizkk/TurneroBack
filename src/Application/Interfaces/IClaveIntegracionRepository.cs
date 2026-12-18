using TurneroApp.Domain.Entities;

namespace TurneroApp.Application.Interfaces;

public interface IClaveIntegracionRepository : IGenericRepository<ClaveIntegracion>
{
    Task<ClaveIntegracion?> GetActivaAsync(Guid sucursalId, string proveedor);
    Task<ClaveIntegracion?> GetActivaPorHashAsync(string claveHash);
}
