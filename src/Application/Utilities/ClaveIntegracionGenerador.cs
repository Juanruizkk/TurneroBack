using System.Security.Cryptography;
using System.Text;

namespace TurneroApp.Application.Utilities;

/// <summary>
/// Claves para sistemas externos (PentaBot). Son 32 bytes al azar: alcanza con SHA-256 para guardarlas,
/// no hace falta un hash lento como el de las contraseñas.
/// </summary>
public static class ClaveIntegracionGenerador
{
    public const string Prefijo = "tk_";

    public static string Generar() =>
        Prefijo + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string clave) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clave))).ToLowerInvariant();

    public static string Ultimos4(string clave) => clave.Length <= 4 ? clave : clave[^4..];
}
