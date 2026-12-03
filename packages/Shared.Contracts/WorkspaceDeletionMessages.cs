namespace Shared.Contracts;

public class InitiateWorkspaceDeletion
{
    public Guid SagaId { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
}

public class NotifyUsers
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public int WarningSeconds { get; set; } = 60;
}

public class NotifyUsersSuccess
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class NotifyUsersFailure
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class TerminateCalls
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
}

public class TerminateCallsSuccess
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class TerminateCallsFailure
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class ArchiveChannels
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
}

public class ArchiveChannelSuccess
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class ArchiveChannelFailure
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class DeleteFiles
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
}

public class DeleteFilesSuccess
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class DeleteFilesFailure
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class DeletionSuccessNotification
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
}

public class DeletionFailureNotification
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
}

public class DeletionNotificationSent
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public bool DeletionSucceeded { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

public class DeletionNotificationFailed
{
    public Guid SagaId { get; set; }
    public Guid WorkspaceId { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public bool DeletionSucceeded { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}
