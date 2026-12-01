namespace Shared.Contracts;

// Commands and events carry SagaId to identify the deletion across services.
public record ArchiveWorkspace(Guid SagaId, Guid WorkspaceId);
public record RetryWorkspaceDeletion(Guid SagaId);
public record DeleteWorkspaceFiles(Guid SagaId, Guid WorkspaceId);
public record WorkspaceFilesDeleted(Guid SagaId, Guid WorkspaceId);
public record WorkspaceFilesDeletionFailed(Guid SagaId, Guid WorkspaceId, string Reason);
