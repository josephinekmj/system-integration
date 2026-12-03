// Legacy model retained only to preserve the existing table and migrations.
using System.ComponentModel.DataAnnotations;

namespace ChannelManagement.Api.Sagas;

// Value 2 belonged to the previous classroom compensation model; do not reuse it.
public enum ArchiveStatus { WaitingForFiles = 0, Completed = 1, NeedsAttention = 3 }

public class WorkspaceArchiveState
{
    [Key] public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public ArchiveStatus Status { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string? FailureReason { get; set; }
    public DateTime? LastDispatchedAt { get; set; }
    [ConcurrencyCheck] public Guid Version { get; set; } = Guid.NewGuid();
}
