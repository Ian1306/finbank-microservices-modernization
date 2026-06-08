namespace AuditService.Domain;

public enum AuditActionType
{
    NotificationCreated = 1,
    TransferExecuted = 2,
    Unknown = 99
}