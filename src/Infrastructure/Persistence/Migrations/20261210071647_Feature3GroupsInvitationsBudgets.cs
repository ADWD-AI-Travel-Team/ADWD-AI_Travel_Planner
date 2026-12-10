using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature3GroupsInvitationsBudgets : Migration
    {
        private static readonly string[] ReceiptScopeColumns =
            ["account_id", "operation_scope", "idempotency_key"];
        private static readonly string[] GroupCreatedAtColumns =
            ["created_at", "group_id"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "group_mutation_receipts",
                columns: table => new
                {
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_scope = table.Column<string>(type: "text", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    request_fingerprint = table.Column<byte[]>(type: "bytea", nullable: false),
                    response_status = table.Column<short>(type: "smallint", nullable: false),
                    response_body_ciphertext = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_mutation_receipts", x => x.receipt_id);
                    table.CheckConstraint("ck_group_mutation_receipts_status", "response_status BETWEEN 200 AND 299");
                    table.ForeignKey(
                        name: "FK_group_mutation_receipts_AspNetUsers_account_id",
                        column: x => x.account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "groups",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    creator_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    total_budget_vnd = table.Column<long>(type: "bigint", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_groups", x => x.group_id);
                    table.CheckConstraint("ck_groups_revision_positive", "revision >= 1");
                    table.CheckConstraint("ck_groups_total_budget_vnd", "total_budget_vnd IS NULL OR total_budget_vnd BETWEEN 0 AND 1000000000");
                    table.ForeignKey(
                        name: "FK_groups_AspNetUsers_creator_account_id",
                        column: x => x.creator_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_invitations",
                columns: table => new
                {
                    invitation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_invitations", x => x.invitation_id);
                    table.ForeignKey(
                        name: "FK_group_invitations_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "group_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_memberships",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cap_vnd = table.Column<long>(type: "bigint", nullable: true),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_memberships", x => new { x.group_id, x.account_id });
                    table.CheckConstraint("ck_group_memberships_cap_vnd", "cap_vnd IS NULL OR cap_vnd BETWEEN 0 AND 1000000000");
                    table.ForeignKey(
                        name: "FK_group_memberships_AspNetUsers_account_id",
                        column: x => x.account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_group_memberships_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "group_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sessions_active_group_id",
                table: "sessions",
                column: "active_group_id");

            migrationBuilder.CreateIndex(
                name: "IX_group_invitations_expires_at",
                table: "group_invitations",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "IX_group_invitations_group_id",
                table: "group_invitations",
                column: "group_id",
                unique: true,
                filter: "\"revoked_at\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_group_invitations_token_hash",
                table: "group_invitations",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_group_memberships_account_id",
                table: "group_memberships",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_group_mutation_receipts_expires_at",
                table: "group_mutation_receipts",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ux_group_mutation_receipts_scope_key",
                table: "group_mutation_receipts",
                columns: ReceiptScopeColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_groups_created_at_group_id",
                table: "groups",
                columns: GroupCreatedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_groups_creator_account_id",
                table: "groups",
                column: "creator_account_id");

            migrationBuilder.AddForeignKey(
                name: "FK_sessions_groups_active_group_id",
                table: "sessions",
                column: "active_group_id",
                principalTable: "groups",
                principalColumn: "group_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_sessions_groups_active_group_id",
                table: "sessions");

            migrationBuilder.DropTable(
                name: "group_invitations");

            migrationBuilder.DropTable(
                name: "group_memberships");

            migrationBuilder.DropTable(
                name: "group_mutation_receipts");

            migrationBuilder.DropTable(
                name: "groups");

            migrationBuilder.DropIndex(
                name: "IX_sessions_active_group_id",
                table: "sessions");
        }
    }
}
