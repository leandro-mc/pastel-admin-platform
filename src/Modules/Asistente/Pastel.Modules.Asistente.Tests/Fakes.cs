using Pastel.Platform.Auditing;

namespace Pastel.Modules.Asistente.Tests;

/// <summary>Auditoría en memoria: guarda lo que se escribe para comprobar qué se registra (y qué no).</summary>
internal sealed class RecordingAudit : IAuditTrail
{
    public List<AuditRecord> Records { get; } = [];

    public bool Fail { get; set; }

    public void Add(AuditRecord record) => Records.Add(record);

    public Task WriteAsync(AuditRecord record, CancellationToken cancellationToken = default)
    {
        if (Fail)
        {
            throw new InvalidOperationException("La auditoría falló a propósito.");
        }

        Records.Add(record);
        return Task.CompletedTask;
    }
}
