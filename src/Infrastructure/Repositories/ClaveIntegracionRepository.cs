using Microsoft.EntityFrameworkCore;
using TurneroApp.Application.Interfaces;
using TurneroApp.Domain.Entities;
using TurneroApp.Infrastructure.Data;

namespace TurneroApp.Infrastructure.Repositories;

public class ClaveIntegracionRepository : GenericRepository<ClaveIntegracion>, IClaveIntegracionRepository
{
    public ClaveIntegracionRepository(AppDbContext context) : base(context) { }

    public Task<ClaveIntegracion?> GetActivaAsync(Guid sucursalId, string proveedor) =>
        _dbSet.FirstOrDefaultAsync(e => e.SucursalId == sucursalId && e.Proveedor == proveedor && e.RevocadaUtc == null);

    public Task<ClaveIntegracion?> GetActivaPorHashAsync(string claveHash) =>
        _dbSet.Include(e => e.Sucursal).FirstOrDefaultAsync(e => e.ClaveHash == claveHash && e.RevocadaUtc == null);
}
