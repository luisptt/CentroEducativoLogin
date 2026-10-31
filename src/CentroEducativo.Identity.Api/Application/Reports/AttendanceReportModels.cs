namespace CentroEducativo.Identity.Api.Application.Reports;

public sealed record AttendanceCycleModel(
    short CicloEscolarId,
    short Anio,
    DateOnly FechaInicio,
    DateOnly FechaFin
);

public sealed record DailyAttendanceRankingModel(
    long? PosicionRanking,
    long GradoSeccionCicloId,
    string Grado,
    string Seccion,
    long Inscritos,
    long Registrados,
    long Presentes,
    long Tardanzas,
    long Ausentes,
    long Justificadas,
    long SinRegistro,
    decimal? PorcentajeAsistencia,
    string EstadoCaptura
);

public sealed record DailyAbsenceModel(
    long InscripcionEstudianteId,
    long EstudianteId,
    string? CodigoMineduc,
    string NombreCompleto,
    string Estado,
    string? Observacion
);