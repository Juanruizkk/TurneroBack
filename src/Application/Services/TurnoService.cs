using System.Transactions;
using TurneroApp.Application.DTOs.Turno;
using TurneroApp.Application.Interfaces;
using TurneroApp.Domain.Entities;
using TurneroApp.Domain.Enums;

namespace TurneroApp.Application.Services;

public class TurnoService
{
    private readonly ITurnoRepository             _turnoRepository;
    private readonly IServicioRepository          _servicioRepository;
    private readonly IClienteRepository           _clienteRepository;
    private readonly ISucursalRepository          _sucursalRepository;
    private readonly IEmailService                _emailService;
    private readonly IComentarioTurnoRepository   _comentarioRepository;
    private readonly string                       _frontendUrl;
    private readonly ITurnoNotificacionService?   _notificaciones;
    private readonly IHorarioLaboralRepository?   _horarioRepo;
    private readonly IUsuarioServicioRepository?  _usuarioServicioRepo;
    private readonly ISuscripcionRepository?      _suscripcionRepo;
    private readonly SuscripcionGuard?            _suscripcionGuard;
    private readonly INotificacionRepository?     _notificacionRepo;

    public TurnoService(
        ITurnoRepository turnoRepository,
        IServicioRepository servicioRepository,
        IClienteRepository clienteRepository,
        ISucursalRepository sucursalRepository,
        IEmailService emailService,
        IComentarioTurnoRepository comentarioRepository,
        string frontendUrl,
        ITurnoNotificacionService? notificaciones = null,
        IHorarioLaboralRepository? horarioRepo = null,
        IUsuarioServicioRepository? usuarioServicioRepo = null,
        ISuscripcionRepository? suscripcionRepo = null,
        SuscripcionGuard? suscripcionGuard = null,
        INotificacionRepository? notificacionRepo = null)
    {
        _turnoRepository      = turnoRepository;
        _servicioRepository   = servicioRepository;
        _clienteRepository    = clienteRepository;
        _sucursalRepository   = sucursalRepository;
        _emailService         = emailService;
        _comentarioRepository = comentarioRepository;
        _frontendUrl          = frontendUrl;
        _notificaciones       = notificaciones;
        _horarioRepo          = horarioRepo;
        _usuarioServicioRepo  = usuarioServicioRepo;
        _suscripcionRepo      = suscripcionRepo;
        _suscripcionGuard     = suscripcionGuard;
        _notificacionRepo     = notificacionRepo;
    }

    public async Task<IEnumerable<TurnoResponseDto>> GetAllAsync()
    {
        var turnos = await _turnoRepository.GetAllAsync();
        return turnos.Select(MapToResponse);
    }

    public async Task<IEnumerable<TurnoResponseDto>> GetBySucursalAsync(Guid sucursalId)
    {
        var turnos = await _turnoRepository.GetBySucursalAsync(sucursalId);
        return turnos.Select(MapToResponse);
    }

    public async Task<IEnumerable<TurnoResponseDto>> GetByProfesionalAsync(
        Guid profesionalId, DateTime? desde = null, DateTime? hasta = null)
    {
        var turnos = await _turnoRepository.GetByProfesionalAsync(profesionalId, desde, hasta);
        return turnos.Select(MapToResponse);
    }

    public async Task<TurnoResponseDto?> GetByIdAsync(Guid id)
    {
        var turno = await _turnoRepository.GetByIdConRelacionesAsync(id);
        return turno is null ? null : MapToResponse(turno);
    }

    public async Task<TurnoResponseDto?> GetByTokenAsync(string token)
    {
        var turno = await _turnoRepository.GetByTokenAsync(token);
        return turno is null ? null : MapToResponse(turno);
    }

    /// <summary>
    /// Vista pública del turno para el cliente (sin IDs internos ni datos financieros).
    /// Usada por el endpoint AllowAnonymous GET /api/turnos/by-token/{token}.
    /// </summary>
    public async Task<TurnoPublicoResponseDto?> GetByTokenPublicoAsync(string token)
    {
        var turno = await _turnoRepository.GetByTokenAsync(token);
        if (turno is null) return null;

        return MapToPublicoResponse(turno);
    }

    /// <summary>
    /// Cancela un turno identificado por su token de gestión (uso público del cliente).
    /// Lanza <see cref="InvalidOperationException"/> si el token no existe o el turno ya no es cancelable.
    /// </summary>
    public async Task<TurnoPublicoResponseDto> CancelarPorTokenAsync(string token)
    {
        var turno = await _turnoRepository.GetByTokenAsync(token)
            ?? throw new InvalidOperationException("No se encontró un turno con ese enlace.");

        var estadosNoCancelables = new[]
        {
            EstadoTurno.CanceladoCliente, EstadoTurno.CanceladoStaff,
            EstadoTurno.Completado, EstadoTurno.NoShow,
        };
        if (estadosNoCancelables.Contains(turno.Estado))
            throw new InvalidOperationException("Este turno no puede cancelarse porque ya fue cancelado o completado.");

        turno.Estado       = EstadoTurno.CanceladoCliente;
        turno.Observaciones = string.IsNullOrWhiteSpace(turno.Observaciones)
            ? "Cancelado por el cliente vía enlace de gestión"
            : turno.Observaciones + " | Cancelado por el cliente";

        _turnoRepository.Update(turno);
        await _turnoRepository.SaveChangesAsync();

        // Notificación por email (no-crítica)
        if (turno.Cliente is not null && !string.IsNullOrWhiteSpace(turno.Cliente.Email))
        {
            try
            {
                var sucursalInfo   = await _sucursalRepository.GetByIdAsync(turno.SucursalId);
                var sucursalNombre = sucursalInfo?.Nombre ?? "TurneroApp";
                var servicioNombre = turno.Servicio?.Nombre ?? string.Empty;
                var clienteNombre  = $"{turno.Cliente.Nombre} {turno.Cliente.Apellido}".Trim();

                await _emailService.EnviarCancelacionClienteAsync(
                    turno.Cliente.Email, clienteNombre, sucursalNombre, servicioNombre, turno.FechaHoraInicio);

                var profesional  = turno.Profesional;
                var alertaEmail  = !string.IsNullOrWhiteSpace(profesional?.Email)
                    ? profesional!.Email
                    : sucursalInfo?.Email;

                if (!string.IsNullOrWhiteSpace(alertaEmail))
                {
                    var alertaNombre = profesional is not null
                        ? $"{profesional.Nombre} {profesional.Apellido}".Trim()
                        : sucursalNombre;
                    await _emailService.EnviarAlertaLiberacionAgendaAsync(
                        alertaEmail, alertaNombre, sucursalNombre, servicioNombre,
                        clienteNombre, turno.FechaHoraInicio);
                }
            }
            catch { /* email no-crítico */ }
        }

        var turnoResponse = MapToResponse(turno);

        // Notificación en tiempo real (no-crítica)
        if (_notificaciones is not null)
        {
            try { await _notificaciones.NotificarCancelacionAsync(turnoResponse); }
            catch { }
        }

        // Persistir la notificación de cancelación por token
        if (_notificacionRepo is not null)
        {
            try
            {
                var clienteNombre  = turno.Cliente is not null
                    ? $"{turno.Cliente.Nombre} {turno.Cliente.Apellido}".Trim()
                    : string.Empty;
                var servicioNombre = turno.Servicio?.Nombre ?? string.Empty;

                await _notificacionRepo.AddAsync(new Notificacion
                {
                    Id            = Guid.NewGuid(),
                    SucursalId    = turno.SucursalId,
                    TurnoId       = turno.Id,
                    Tipo          = Domain.Enums.TipoNotificacion.Cancelacion,
                    Mensaje       = $"Turno cancelado: {clienteNombre} — {servicioNombre}",
                    Leida         = false,
                    FechaCreacion = DateTime.Now,
                });
                await _notificacionRepo.SaveChangesAsync();
            }
            catch { /* persistencia es no-crítica */ }
        }

        return MapToPublicoResponse(turno);
    }

    public async Task<TurnoResponseDto> CreateAsync(CreateTurnoDto dto, OrigenTurno origen = OrigenTurno.Web)
    {
        if (_suscripcionGuard is not null)
            await _suscripcionGuard.VerificarActivaAsync(dto.SucursalId);

        var servicio = await _servicioRepository.GetByIdConDiasAsync(dto.ServicioId)
            ?? throw new InvalidOperationException($"Servicio con Id {dto.ServicioId} no encontrado.");

        if (servicio.DiasDisponibles.Count > 0 &&
            !servicio.DiasDisponibles.Any(d => d.DiaSemana == dto.FechaHoraInicio.DayOfWeek))
            throw new InvalidOperationException(
                $"El servicio '{servicio.Nombre}' no se ofrece el día seleccionado.");

        var cliente = await _clienteRepository.GetByIdAsync(dto.ClienteId)
            ?? throw new InvalidOperationException($"Cliente con Id {dto.ClienteId} no encontrado.");

        // Validar límite de turnos del plan
        if (_suscripcionRepo is not null)
        {
            var suscripcion = await _suscripcionRepo.GetBySucursalAsync(dto.SucursalId);
            if (suscripcion?.Plan.MaxTurnosMes is int limite)
            {
                var mes = dto.FechaHoraInicio;
                var usados = await _turnoRepository.ContarPorSucursalEnMesAsync(dto.SucursalId, mes.Year, mes.Month);
                if (usados >= limite)
                    throw new InvalidOperationException(
                        $"Tu plan {suscripcion.Plan.Nombre} permite hasta {limite} turnos por mes. " +
                        "Actualizá tu suscripción para continuar.");
            }
        }

        var fechaHoraFin = dto.FechaHoraInicio.AddMinutes(servicio.DuracionAgendaMin);

        // Validar horario laboral del profesional (solo si tiene horarios configurados)
        if (_horarioRepo is not null)
        {
            var horarios = await _horarioRepo.GetByUsuarioIdAsync(dto.ProfesionalId);
            if (horarios.Count > 0)
            {
                var ok = horarios.Any(h =>
                    h.Activo &&
                    h.DiaSemana == dto.FechaHoraInicio.DayOfWeek &&
                    h.HoraDesde <= dto.FechaHoraInicio.TimeOfDay &&
                    h.HoraHasta >= fechaHoraFin.TimeOfDay);
                if (!ok)
                    throw new InvalidOperationException(
                        "El profesional no tiene disponibilidad en ese horario.");
            }
        }

        // Validar que el profesional ofrece el servicio (solo si tiene servicios configurados)
        if (_usuarioServicioRepo is not null)
        {
            var serviciosProf = await _usuarioServicioRepo.GetByUsuarioIdAsync(dto.ProfesionalId);
            if (serviciosProf.Count > 0 && !serviciosProf.Any(s => s.ServicioId == dto.ServicioId))
                throw new InvalidOperationException("El profesional no ofrece este servicio.");
        }

        // La seña solo aplica a turnos web; los creados por admin/profesional no la requieren
        decimal? montoSena = null;
        if (origen == OrigenTurno.Web && servicio.RequiereSena && servicio.TipoSena.HasValue && servicio.ValorSena.HasValue)
        {
            montoSena = servicio.TipoSena == TipoSena.Fija
                ? servicio.ValorSena.Value
                : Math.Round(servicio.Precio * servicio.ValorSena.Value / 100m, 2);
        }

        // Estado inicial: turnos Online con seña → PendientePago; resto respeta modoConfirmacion
        var sucursalConfig = await _sucursalRepository.GetByIdConConfiguracionAsync(dto.SucursalId);
        var modo = sucursalConfig?.ConfiguracionSucursal?.ModoConfirmacionTurnos
                   ?? ModoConfirmacionTurnos.Automatico;
        EstadoTurno estadoInicial;
        if (origen == OrigenTurno.Web && servicio.RequiereSena)
            estadoInicial = EstadoTurno.PendientePago;
        else if ((origen == OrigenTurno.Web || origen == OrigenTurno.Chat) && modo == ModoConfirmacionTurnos.Manual)
            estadoInicial = EstadoTurno.Pendiente;
        else
            estadoInicial = EstadoTurno.Confirmado;

        var turno = new Turno
        {
            Id = Guid.NewGuid(),
            SucursalId = dto.SucursalId,
            ClienteId = dto.ClienteId,
            ServicioId = dto.ServicioId,
            ProfesionalId = dto.ProfesionalId,
            FechaHoraInicio = dto.FechaHoraInicio,
            FechaHoraFin = fechaHoraFin,
            Estado = estadoInicial,
            Origen = origen,
            CanalOrigen = dto.CanalOrigen,
            Observaciones = dto.Observaciones,
            TokenGestion = Guid.NewGuid().ToString("N"),
            PrecioServicio = servicio.Precio,
            MontoSena = montoSena,
            TotalCobrado = 0,
            FechaCreacion = DateTime.Now
        };

        // M-03: TransactionScope serializable — evita race condition TOCTOU entre el check
        // de conflicto y el insert. PostgreSQL bloquea el rango de fechas durante la transacción,
        // por lo que un segundo request concurrente para el mismo profesional/horario bloqueará
        // hasta que el primero confirme o revierta.
        using (var ts = new TransactionScope(
            TransactionScopeOption.Required,
            new TransactionOptions
            {
                IsolationLevel = IsolationLevel.Serializable,
                Timeout        = TimeSpan.FromSeconds(30)
            },
            TransactionScopeAsyncFlowOption.Enabled))
        {
            var hayConflicto = await _turnoRepository.ExisteConflictoHorarioAsync(
                dto.ProfesionalId, dto.FechaHoraInicio, fechaHoraFin);

            if (hayConflicto)
                throw new InvalidOperationException(
                    "El profesional ya tiene un turno en el horario seleccionado. Por favor elija otro horario.");

            await _turnoRepository.AddAsync(turno);
            await _turnoRepository.SaveChangesAsync();

            ts.Complete();
        }

        // Recargar con relaciones para tener Profesional incluido
        var turnoCompleto = await _turnoRepository.GetByIdConRelacionesAsync(turno.Id) ?? turno;
        turnoCompleto.Cliente  = turnoCompleto.Cliente  ?? cliente;
        turnoCompleto.Servicio = turnoCompleto.Servicio ?? servicio;

        // Email al cliente según el estado resultante (no si está esperando pago)
        if ((estadoInicial == EstadoTurno.Confirmado || estadoInicial == EstadoTurno.Pendiente)
            && !string.IsNullOrWhiteSpace(cliente.Email))
        {
            try
            {
                var sucursal = await _sucursalRepository.GetByIdAsync(dto.SucursalId);
                var sucursalNombre    = sucursal?.Nombre ?? "TurneroApp";
                var profesionalNombre = turnoCompleto.Profesional is not null
                    ? $"{turnoCompleto.Profesional.Nombre} {turnoCompleto.Profesional.Apellido}".Trim()
                    : string.Empty;

                var permiteCancelacion = sucursalConfig?.ConfiguracionSucursal?.PermiteCancelacionCliente ?? true;
                var cancelUrl = permiteCancelacion
                    ? $"{_frontendUrl.TrimEnd('/')}/turno/{turno.TokenGestion}"
                    : string.Empty;

                if (estadoInicial == EstadoTurno.Confirmado)
                {
                    await _emailService.EnviarConfirmacionTurnoAsync(
                        cliente.Email,
                        $"{cliente.Nombre} {cliente.Apellido}".Trim(),
                        sucursalNombre,
                        servicio.Nombre,
                        profesionalNombre,
                        turno.FechaHoraInicio,
                        turno.FechaHoraFin,
                        cancelUrl);
                }
                else // Pendiente — modo confirmación manual
                {
                    await _emailService.EnviarSolicitudTurnoPendienteAsync(
                        cliente.Email,
                        $"{cliente.Nombre} {cliente.Apellido}".Trim(),
                        sucursalNombre,
                        servicio.Nombre,
                        profesionalNombre,
                        turno.FechaHoraInicio,
                        turno.FechaHoraFin,
                        cancelUrl);
                }
            }
            catch
            {
                // El email es no-crítico: si falla no se cancela la reserva
            }
        }

        // Notificar al profesional/owner del nuevo turno.
        // (si quedó en PendientePago el aviso se envía cuando se confirme el pago en PagoTurnoService)
        if (estadoInicial != EstadoTurno.PendientePago &&
            turnoCompleto.Profesional is not null && !string.IsNullOrWhiteSpace(turnoCompleto.Profesional.Email))
        {
            try
            {
                var sucursal       = await _sucursalRepository.GetByIdAsync(dto.SucursalId);
                var sucursalNombre = sucursal?.Nombre ?? "TurneroApp";
                var profNombre     = $"{turnoCompleto.Profesional.Nombre} {turnoCompleto.Profesional.Apellido}".Trim();
                var clienteNombre  = $"{cliente.Nombre} {cliente.Apellido}".Trim();

                if (estadoInicial == EstadoTurno.Pendiente)
                {
                    var panelUrl = $"{_frontendUrl.TrimEnd('/')}/admin";
                    await _emailService.EnviarSolicitudTurnoStaffAsync(
                        turnoCompleto.Profesional.Email,
                        profNombre,
                        sucursalNombre,
                        servicio.Nombre,
                        clienteNombre,
                        turno.FechaHoraInicio,
                        turno.FechaHoraFin,
                        panelUrl,
                        turno.Observaciones);
                }
                else
                {
                    await _emailService.EnviarNuevoTurnoStaffAsync(
                        turnoCompleto.Profesional.Email,
                        profNombre,
                        sucursalNombre,
                        servicio.Nombre,
                        clienteNombre,
                        turno.FechaHoraInicio,
                        turno.FechaHoraFin,
                        turno.Observaciones);
                }
            }
            catch
            {
                // El email es no-crítico
            }
        }

        var responseDto = MapToResponse(turnoCompleto);

        // Notificación en tiempo real para turnos Confirmados y Pendientes de confirmación manual.
        // (si quedó en PendientePago, la notificación se dispara cuando se confirme el pago)
        if (estadoInicial == EstadoTurno.Confirmado || estadoInicial == EstadoTurno.Pendiente)
        {
            if (_notificaciones is not null)
            {
                try { await _notificaciones.NotificarNuevoTurnoAsync(responseDto); }
                catch { /* SignalR es no-crítico */ }
            }

            // Persistir la notificación para que sea visible al reabrir el panel
            if (_notificacionRepo is not null)
            {
                try
                {
                    var mensaje = estadoInicial == EstadoTurno.Pendiente
                        ? $"Solicitud pendiente: {responseDto.ClienteNombre} — {responseDto.ServicioNombre}"
                        : $"Nuevo turno: {responseDto.ClienteNombre} — {responseDto.ServicioNombre}";
                    if (!string.IsNullOrWhiteSpace(responseDto.Observaciones))
                        mensaje += " · Tiene un mensaje del cliente";

                    await _notificacionRepo.AddAsync(new Notificacion
                    {
                        Id            = Guid.NewGuid(),
                        SucursalId    = dto.SucursalId,
                        TurnoId       = turno.Id,
                        Tipo          = Domain.Enums.TipoNotificacion.NuevoTurno,
                        Mensaje       = mensaje,
                        Leida         = false,
                        FechaCreacion = DateTime.Now,
                    });
                    await _notificacionRepo.SaveChangesAsync();
                }
                catch { /* persistencia es no-crítica */ }
            }
        }

        return responseDto;
    }

    public async Task<TurnoResponseDto?> UpdateEstadoAsync(Guid id, UpdateTurnoDto dto)
    {
        var turno = await _turnoRepository.GetByIdConRelacionesAsync(id);
        if (turno is null) return null;

        var estadoAnterior = turno.Estado;
        turno.Estado = dto.Estado;

        if (dto.Observaciones is not null)
            turno.Observaciones = dto.Observaciones;

        if (dto.FechaHoraInicio.HasValue && dto.ProfesionalId.HasValue)
        {
            var servicio = await _servicioRepository.GetByIdAsync(turno.ServicioId);
            if (servicio is not null)
            {
                var nuevaFin = dto.FechaHoraInicio.Value.AddMinutes(servicio.DuracionAgendaMin);
                var profesionalId = dto.ProfesionalId.Value;

                var hayConflicto = await _turnoRepository.ExisteConflictoHorarioAsync(
                    profesionalId, dto.FechaHoraInicio.Value, nuevaFin, id);

                if (hayConflicto)
                    throw new InvalidOperationException(
                        "El profesional ya tiene un turno en el nuevo horario seleccionado.");

                turno.FechaHoraInicio = dto.FechaHoraInicio.Value;
                turno.FechaHoraFin = nuevaFin;
                turno.ProfesionalId = profesionalId;
            }
        }
        else if (dto.FechaHoraInicio.HasValue)
        {
            var servicio = await _servicioRepository.GetByIdAsync(turno.ServicioId);
            if (servicio is not null)
            {
                var nuevaFin = dto.FechaHoraInicio.Value.AddMinutes(servicio.DuracionAgendaMin);
                var hayConflicto = await _turnoRepository.ExisteConflictoHorarioAsync(
                    turno.ProfesionalId, dto.FechaHoraInicio.Value, nuevaFin, id);

                if (hayConflicto)
                    throw new InvalidOperationException(
                        "El profesional ya tiene un turno en el nuevo horario seleccionado.");

                turno.FechaHoraInicio = dto.FechaHoraInicio.Value;
                turno.FechaHoraFin = nuevaFin;
            }
        }

        if (dto.ProfesionalId.HasValue && !dto.FechaHoraInicio.HasValue)
        {
            turno.ProfesionalId = dto.ProfesionalId.Value;
        }

        _turnoRepository.Update(turno);
        await _turnoRepository.SaveChangesAsync();

        // ─── Email de confirmación cuando el admin aprueba un turno pendiente ──
        var estadoNuevo = dto.Estado;
        if (estadoNuevo == EstadoTurno.Confirmado
            && estadoAnterior == EstadoTurno.Pendiente
            && turno.Cliente is not null
            && !string.IsNullOrWhiteSpace(turno.Cliente.Email))
        {
            try
            {
                var sucursalInfo      = await _sucursalRepository.GetByIdAsync(turno.SucursalId);
                var sucursalNombre    = sucursalInfo?.Nombre ?? "TurneroApp";
                var servicioNombre    = turno.Servicio?.Nombre ?? string.Empty;
                var profesionalNombre = turno.Profesional is not null
                    ? $"{turno.Profesional.Nombre} {turno.Profesional.Apellido}".Trim()
                    : string.Empty;
                var clienteNombre = $"{turno.Cliente.Nombre} {turno.Cliente.Apellido}".Trim();
                var cancelUrl     = $"{_frontendUrl.TrimEnd('/')}/turno/{turno.TokenGestion}";

                await _emailService.EnviarConfirmacionTurnoAsync(
                    turno.Cliente.Email,
                    clienteNombre,
                    sucursalNombre,
                    servicioNombre,
                    profesionalNombre,
                    turno.FechaHoraInicio,
                    turno.FechaHoraFin,
                    cancelUrl);
            }
            catch { /* email no-crítico */ }
        }

        // ─── Notificaciones de cancelación ────────────────────────────────────
        if ((estadoNuevo == EstadoTurno.CanceladoStaff || estadoNuevo == EstadoTurno.CanceladoCliente)
            && turno.Cliente is not null
            && !string.IsNullOrWhiteSpace(turno.Cliente.Email))
        {
            var sucursalInfo = await _sucursalRepository.GetByIdAsync(turno.SucursalId);
            var sucursalNombre = sucursalInfo?.Nombre ?? "TurneroApp";
            var servicioNombre = turno.Servicio?.Nombre ?? string.Empty;
            var clienteNombre  = $"{turno.Cliente.Nombre} {turno.Cliente.Apellido}".Trim();
            var clienteEmail   = turno.Cliente.Email;

            try
            {
                if (estadoNuevo == EstadoTurno.CanceladoStaff)
                {
                    await _emailService.EnviarCancelacionStaffAsync(
                        clienteEmail, clienteNombre, sucursalNombre, servicioNombre, turno.FechaHoraInicio);
                }
                else // CanceladoCliente
                {
                    await _emailService.EnviarCancelacionClienteAsync(
                        clienteEmail, clienteNombre, sucursalNombre, servicioNombre, turno.FechaHoraInicio);

                    // Alerta al profesional (o email de sucursal como fallback)
                    var profesional = turno.Profesional;
                    var alertaEmail = !string.IsNullOrWhiteSpace(profesional?.Email)
                        ? profesional!.Email
                        : sucursalInfo?.Email;

                    if (!string.IsNullOrWhiteSpace(alertaEmail))
                    {
                        var alertaNombre = profesional is not null
                            ? $"{profesional.Nombre} {profesional.Apellido}".Trim()
                            : sucursalNombre;

                        await _emailService.EnviarAlertaLiberacionAgendaAsync(
                            alertaEmail, alertaNombre, sucursalNombre, servicioNombre,
                            clienteNombre, turno.FechaHoraInicio);
                    }
                }
            }
            catch
            {
                // El email es no-crítico
            }
        }

        var turnoDto = MapToResponse(turno);

        // Notificación en tiempo real para cancelaciones
        if (estadoNuevo == EstadoTurno.CanceladoStaff || estadoNuevo == EstadoTurno.CanceladoCliente)
        {
            if (_notificaciones is not null)
            {
                try { await _notificaciones.NotificarCancelacionAsync(turnoDto); }
                catch { /* SignalR es no-crítico */ }
            }

            // Persistir la notificación de cancelación
            if (_notificacionRepo is not null)
            {
                try
                {
                    var clienteNombre = turno.Cliente is not null
                        ? $"{turno.Cliente.Nombre} {turno.Cliente.Apellido}".Trim()
                        : string.Empty;
                    var servicioNombre = turno.Servicio?.Nombre ?? string.Empty;

                    await _notificacionRepo.AddAsync(new Notificacion
                    {
                        Id            = Guid.NewGuid(),
                        SucursalId    = turno.SucursalId,
                        TurnoId       = turno.Id,
                        Tipo          = Domain.Enums.TipoNotificacion.Cancelacion,
                        Mensaje       = $"Turno cancelado: {clienteNombre} — {servicioNombre}",
                        Leida         = false,
                        FechaCreacion = DateTime.Now,
                    });
                    await _notificacionRepo.SaveChangesAsync();
                }
                catch { /* persistencia es no-crítica */ }
            }
        }

        return turnoDto;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var turno = await _turnoRepository.GetByIdAsync(id);
        if (turno is null) return false;

        _turnoRepository.Delete(turno);
        await _turnoRepository.SaveChangesAsync();
        return true;
    }

    // ─── Comentarios ─────────────────────────────────────────────────────────────

    public async Task<List<ComentarioTurnoResponseDto>> GetComentariosAsync(Guid turnoId)
    {
        var comentarios = await _comentarioRepository.GetByTurnoIdAsync(turnoId);
        return comentarios.Select(MapComentario).ToList();
    }

    public async Task<ComentarioTurnoResponseDto> CrearComentarioAsync(
        Guid turnoId, Guid autorId, string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            throw new InvalidOperationException("El texto del comentario no puede estar vacío.");

        var turno = await _turnoRepository.GetByIdAsync(turnoId)
            ?? throw new InvalidOperationException("Turno no encontrado.");

        var comentario = new ComentarioTurno
        {
            Id             = Guid.NewGuid(),
            TurnoId        = turnoId,
            AutorUsuarioId = autorId,
            Texto          = texto.Trim(),
            Fecha          = DateTime.UtcNow,
        };

        await _comentarioRepository.AddAsync(comentario);
        await _comentarioRepository.SaveChangesAsync();

        // Recargar con el autor incluido
        var completo = await _comentarioRepository.GetByIdAsync(comentario.Id);
        return MapComentario(completo!);
    }

    public async Task<bool> EliminarComentarioAsync(Guid comentarioId, Guid autorId)
    {
        var comentario = await _comentarioRepository.GetByIdAsync(comentarioId);
        if (comentario is null) return false;
        if (comentario.AutorUsuarioId != autorId)
            throw new InvalidOperationException("Solo podés eliminar tus propios comentarios.");

        _comentarioRepository.Delete(comentario);
        await _comentarioRepository.SaveChangesAsync();
        return true;
    }

    private static ComentarioTurnoResponseDto MapComentario(ComentarioTurno c) => new()
    {
        Id             = c.Id,
        TurnoId        = c.TurnoId,
        AutorUsuarioId = c.AutorUsuarioId,
        AutorNombre    = c.Autor is not null
                         ? $"{c.Autor.Nombre} {c.Autor.Apellido}".Trim()
                         : string.Empty,
        Texto          = c.Texto,
        Fecha          = c.Fecha,
    };

    private static TurnoPublicoResponseDto MapToPublicoResponse(Turno t) => new()
    {
        Id                = t.Id,
        ClienteNombre     = t.Cliente is not null ? $"{t.Cliente.Nombre} {t.Cliente.Apellido}".Trim() : string.Empty,
        ServicioNombre    = t.Servicio?.Nombre ?? string.Empty,
        ProfesionalNombre = t.Profesional is not null ? $"{t.Profesional.Nombre} {t.Profesional.Apellido}".Trim() : string.Empty,
        FechaHoraInicio   = t.FechaHoraInicio,
        FechaHoraFin      = t.FechaHoraFin,
        Estado            = t.Estado,
        Observaciones     = t.Observaciones,
        PrecioServicio    = t.PrecioServicio,
        TotalCobrado      = t.TotalCobrado,
        MontoSena         = t.MontoSena,
    };

    private static TurnoResponseDto MapToResponse(Turno t) => new()
    {
        Id = t.Id,
        SucursalId = t.SucursalId,
        ClienteId = t.ClienteId,
        ClienteNombre = t.Cliente is not null ? $"{t.Cliente.Nombre} {t.Cliente.Apellido}".Trim() : string.Empty,
        ClienteTelefono = t.Cliente?.Telefono ?? string.Empty,
        ServicioId = t.ServicioId,
        ServicioNombre = t.Servicio?.Nombre ?? string.Empty,
        ProfesionalId = t.ProfesionalId,
        ProfesionalNombre = t.Profesional is not null ? $"{t.Profesional.Nombre} {t.Profesional.Apellido}".Trim() : string.Empty,
        FechaHoraInicio = t.FechaHoraInicio,
        FechaHoraFin = t.FechaHoraFin,
        Estado = t.Estado,
        Origen = t.Origen,
        Observaciones = t.Observaciones,
        TokenGestion = t.TokenGestion,
        PrecioServicio = t.PrecioServicio,
        MontoSena = t.MontoSena,
        TotalCobrado = t.TotalCobrado
    };
}
