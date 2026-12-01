namespace Shared.Contracts;

// WorkspaceId maps to Channel Management's existing serverId.
public record ArchiveWorkspace(Guid SagaId, Guid WorkspaceId);
// File Sharing must handle this command idempotently by SagaId.
// This is reversible preparation, never permission to permanently purge files.
public record PrepareWorkspaceFileDeletion(Guid SagaId, Guid WorkspaceId);
public record WorkspaceFilesPrepared(Guid SagaId, Guid WorkspaceId);
// Rejection promises that File Sharing left no prepared changes behind.
// A timeout or unknown result is NOT a rejection.
public record WorkspaceFilesRejected(Guid SagaId, Guid WorkspaceId, string Reason);
