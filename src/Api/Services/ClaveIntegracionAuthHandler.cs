using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using TurneroApp.Application.Services;

namespace TurneroApp.Api.Services;

/// <summary>
/// Autentica con el encabezado X-Api-Key (clave de integración). El usuario resultante lleva el claim
/// "sucursalId", así los filtros por sucursal de AppDbContext se aplican solos.
/// Solo corre en las direcciones que lo piden ([Authorize(AuthenticationSchemes = Esquema)]).
/// </summary>
public class ClaveIntegracionAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string Esquema = "ClaveIntegracion";
    public const string Encabezado = "X-Api-Key";
    public const string Rol = "Integracion";

    private readonly IServiceScopeFactory _scopes;

    public ClaveIntegracionAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
        IServiceScopeFactory scopes) : base(options, logger, encoder) => _scopes = scopes;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(Encabezado, out var valor) || string.IsNullOrWhiteSpace(valor))
            return AuthenticateResult.NoResult();

        // Conexión aparte: la del pedido todavía no conoce la sucursal y quedaría sin filtro
        using var scope = _scopes.CreateScope();
        var clave = await scope.ServiceProvider.GetRequiredService<ClaveIntegracionService>().ValidarAsync(valor.ToString());
        if (clave is null) return AuthenticateResult.Fail("Clave de integración inválida o revocada.");

        var identity = new ClaimsIdentity(
        [
            new Claim("sucursalId", clave.SucursalId.ToString()),
            new Claim("claveIntegracionId", clave.Id.ToString()),
            new Claim("proveedor", clave.Proveedor),
            new Claim(ClaimTypes.Role, Rol),
        ], Esquema);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Esquema));
    }
}
