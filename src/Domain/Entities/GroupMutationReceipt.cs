namespace Domain.Entities;

public sealed class GroupMutationReceipt
{
    public Guid ReceiptId { get; init; } = Guid.NewGuid();
    public Guid AccountId { get; init; }
    public string OperationScope { get; init; } = string.Empty;
    public Guid IdempotencyKey { get; init; }
    public byte[] RequestFingerprint { get; init; } = [];
    public short ResponseStatus { get; init; }
    public byte[] ResponseBodyCiphertext { get; init; } = [];
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; init; }

    public User User { get; set; } = null!;
}
