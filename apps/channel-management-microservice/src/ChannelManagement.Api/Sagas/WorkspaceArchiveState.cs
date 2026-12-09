using System.ComponentModel.DataAnnotations;

namespace ChannelManagement.Api.Sagas;

public enum ArchiveStatus { WaitingForFiles, Completed, Compensated }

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
