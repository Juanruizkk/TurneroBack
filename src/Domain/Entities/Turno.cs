using TurneroApp.Domain.Enums;

namespace TurneroApp.Domain.Entities;

public class Turno
{
    public Guid Id { get; set; }
    public Guid SucursalId { get; set; }
    public Guid ClienteId { get; set; }
    public Guid ServicioId { get; set; }
    public Guid ProfesionalId { get; set; }
    public DateTime FechaHoraInicio { get; set; }
    public DateTime FechaHoraFin { get; set; }
    public EstadoTurno Estado { get; set; } = EstadoTurno.Pendiente;
    public OrigenTurno Origen { get; set; }
    /// <summary>Canal del chat cuando Origen = Chat: "WhatsApp", "Instagram" o "Messenger".</summary>
    public string? CanalOrigen { get; set; }
    public string? Observaciones { get; set; }
    public string TokenGestion { get; set; } = string.Empty;
    public decimal PrecioServicio { get; set; }
    public decimal? MontoSena { get; set; }
    public decimal TotalCobrado { get; set; }
    public string? MpPreferenceId { get; set; }
    public string? MpCheckoutUrl  { get; set; }

    public bool Recordatorio24hEnviado { get; set; } = false;
    public bool Recordatorio3hEnviado  { get; set; } = false;

    /// <summary>Fecha y hora en que fue creado el turno. Se usa para calcular expiración de PendientePago.</summary>
    public DateTime FechaCreacion { get; set; }

    /// <summary>Token de concurrencia optimista. Mapeado a la columna xmin de PostgreSQL (auto-incrementa en cada UPDATE).</summary>
    public uint RowVersion { get; set; }

    // Navigation properties
    public Sucursal Sucursal { get; set; } = null!;
    public Cliente Cliente { get; set; } = null!;
    public Servicio Servicio { get; set; } = null!;
    public Usuario Profesional { get; set; } = null!;
    public ICollection<ComentarioTurno> Comentarios { get; set; } = new List<ComentarioTurno>();
    public ICollection<AdjuntoTurno> Adjuntos { get; set; } = new List<AdjuntoTurno>();
    public ICollection<PagoTurno> Pagos { get; set; } = new List<PagoTurno>();
}
