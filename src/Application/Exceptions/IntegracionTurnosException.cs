namespace TurneroApp.Application.Exceptions;

/// <summary>Error de la API de integración: un código fijo para que PentaBot sepa qué explicar, y el estado HTTP.</summary>
public class IntegracionTurnosException : Exception
{
    public string Codigo { get; }
    public int Status { get; }

    public IntegracionTurnosException(string codigo, string mensaje, int status = 422) : base(mensaje)
    {
        Codigo = codigo;
        Status = status;
    }

    public const string ServicioNoEncontrado = "servicio_no_encontrado";
    public const string TurnoNoEncontrado = "turno_no_encontrado";
    public const string RequiereSena = "requiere_sena";
    public const string HorarioNoDisponible = "horario_no_disponible";
    public const string CancelacionNoPermitida = "cancelacion_no_permitida";
    public const string FueraDePlazo = "fuera_de_plazo";
    public const string TurnoNoModificable = "turno_no_modificable";
    public const string DatosInvalidos = "datos_invalidos";
    public const string NegocioNoDisponible = "negocio_no_disponible";
}
