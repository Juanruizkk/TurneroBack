namespace TurneroApp.Domain.Entities;

/// <summary>
/// Clave con la que un sistema externo usa la API de integración de una sucursal.
/// Se guarda solo el hash: la clave legible se muestra una única vez, al generarla.
/// </summary>
public class ClaveIntegracion
{
    public const string ProveedorPentaBot = "PentaBot";

    public Guid Id { get; set; }
    public Guid SucursalId { get; set; }
    public string Proveedor { get; set; } = ProveedorPentaBot;
    public string ClaveHash { get; set; } = string.Empty;
    public string Ultimos4 { get; set; } = string.Empty;
    public DateTime FechaCreacionUtc { get; set; }
    public DateTime? UltimoUsoUtc { get; set; }
    public DateTime? RevocadaUtc { get; set; }

    public Sucursal Sucursal { get; set; } = null!;
}
