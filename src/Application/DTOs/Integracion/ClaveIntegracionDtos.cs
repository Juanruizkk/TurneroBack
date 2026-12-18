namespace TurneroApp.Application.DTOs.Integracion;

/// <summary>Estado de la clave de una sucursal. Nunca incluye la clave.</summary>
public record ClaveIntegracionEstadoDto(bool Conectada, string? Ultimos4, DateTime? FechaCreacionUtc, DateTime? UltimoUsoUtc);

/// <summary>Clave recién generada: es la única vez que se devuelve legible.</summary>
public record ClaveIntegracionGeneradaDto(string Clave, string Ultimos4, DateTime FechaCreacionUtc);

/// <summary>Lo que devuelve GET /api/integracion/conexion.</summary>
public record ConexionIntegracionDto(Guid SucursalId, string Nombre, string Slug);
