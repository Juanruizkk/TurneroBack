using System.ComponentModel.DataAnnotations;
using TurneroApp.Application.DTOs.Ajustes;

namespace TurneroApp.Application.DTOs.Integracion;

public record ErrorIntegracionDto(string Codigo, string Mensaje);

public record NegocioIntegracionDto(
    Guid SucursalId, string Nombre, string Slug, string Moneda, string ZonaHoraria,
    string Direccion, string Telefono,
    Dictionary<string, HorarioDiaDto> Horarios,
    bool PermiteCancelacionCliente, int HorasMinimasCancelacion,
    string ModoConfirmacion, int MinutosAnticipacionMinima, int DiasMaximosReserva);

public record ProfesionalIntegracionDto(Guid Id, string Nombre);

/// <summary>Dias vacío = todos los días que abre el negocio.</summary>
public record ServicioIntegracionDto(
    Guid Id, string Nombre, string Descripcion, decimal Precio, int DuracionMin, bool RequiereSena,
    List<string> Dias, List<ProfesionalIntegracionDto> Profesionales);

public record HorarioLibreDto(string Hora, List<ProfesionalIntegracionDto> Profesionales);

public record DiaHorariosDto(string Fecha, List<HorarioLibreDto> Horarios);

public class ReservarTurnoIntegracionDto
{
    [Required, MaxLength(100)] public string Nombre { get; set; } = "";
    [MaxLength(100)] public string? Apellido { get; set; }
    [Required, MaxLength(20)] public string Telefono { get; set; } = "";
    [Required] public Guid ServicioId { get; set; }
    [Required] public Guid ProfesionalId { get; set; }
    [Required] public DateTime FechaHoraInicio { get; set; }
    [Required, RegularExpression("^(WhatsApp|Instagram|Messenger)$")] public string Canal { get; set; } = "";
}

public class ReprogramarTurnoIntegracionDto
{
    [Required] public DateTime FechaHoraInicio { get; set; }
    [Required] public Guid ProfesionalId { get; set; }
}

public record TurnoIntegracionDto(
    Guid Id, Guid ServicioId, string ServicioNombre, Guid ProfesionalId, string ProfesionalNombre,
    DateTime FechaHoraInicio, DateTime FechaHoraFin, string Estado, decimal Precio);
