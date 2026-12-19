namespace TurneroApp.Domain.Enums;

public enum OrigenTurno
{
    Web            = 0,
    Administrativo = 1,
    Profesional    = 2,
    Caja           = 3,
    Manual         = 4,
    /// <summary>Reservado por un bot de chat (PentaBot) a través de la API de integración.</summary>
    Chat           = 5
}
