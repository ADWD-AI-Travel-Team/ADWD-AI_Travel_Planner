using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class GroupMutationReceiptConfiguration : IEntityTypeConfiguration<GroupMutationReceipt>
{
    public void Configure(EntityTypeBuilder<GroupMutationReceipt> builder)
    {
        builder.ToTable("group_mutation_receipts", table =>
            table.HasCheckConstraint(
                "ck_group_mutation_receipts_status",
                "response_status BETWEEN 200 AND 299"));
        builder.HasKey(receipt => receipt.ReceiptId);
        builder.Property(receipt => receipt.ReceiptId).HasColumnName("receipt_id");
        builder.Property(receipt => receipt.AccountId).HasColumnName("account_id");
        builder.Property(receipt => receipt.OperationScope)
            .HasColumnName("operation_scope")
            .IsRequired();
        builder.Property(receipt => receipt.IdempotencyKey).HasColumnName("idempotency_key");
        builder.Property(receipt => receipt.RequestFingerprint)
            .HasColumnName("request_fingerprint")
            .HasColumnType("bytea")
            .IsRequired();
        builder.Property(receipt => receipt.ResponseStatus)
            .HasColumnName("response_status")
            .HasColumnType("smallint");
        builder.Property(receipt => receipt.ResponseBodyCiphertext)
            .HasColumnName("response_body_ciphertext")
            .HasColumnType("bytea")
            .IsRequired();
        builder.Property(receipt => receipt.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(receipt => receipt.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamp with time zone");

        builder.HasOne(receipt => receipt.User)
            .WithMany()
            .HasForeignKey(receipt => receipt.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(receipt => new
        {
            receipt.AccountId,
            receipt.OperationScope,
            receipt.IdempotencyKey
        })
            .HasDatabaseName("ux_group_mutation_receipts_scope_key")
            .IsUnique();
        builder.HasIndex(receipt => receipt.ExpiresAt);
    }
}
