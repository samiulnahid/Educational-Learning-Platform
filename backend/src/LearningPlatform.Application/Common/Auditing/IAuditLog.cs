namespace LearningPlatform.Application.Common.Auditing;

/// <summary>
/// The audit write path (security-zone §9). <see cref="Record"/> only stages the event in the
/// current unit of work: it is written by the same save, inside the same
/// <see cref="Abstractions.ITransactionRunner"/> transaction, as the change it describes, and
/// discarded with it on failure. Audit rows are append-only: they are never updated or deleted
/// (a database trigger rejects both).
/// </summary>
public interface IAuditLog
{
    void Record(AuditEvent auditEvent);
}
