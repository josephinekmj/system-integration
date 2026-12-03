using System.ComponentModel.DataAnnotations;

namespace ChannelManagement.Api.Sagas;

public class WorkspaceDeletionState
{
    [Key] public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public bool UsersNotified { get; set; }
    public bool CallsTerminated { get; set; }
    public bool ChannelsArchived { get; set; }
    public bool FilesDeleted { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsFailed { get; set; }
    public bool FailureNotificationSent { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? DeleteAfter { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? LastDispatchedAt { get; set; }
    [ConcurrencyCheck] public Guid Version { get; set; } = Guid.NewGuid();
}
