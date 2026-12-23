using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanionsSafetyAndMatches : Migration
    {
        private static readonly string[] SenderTargetColumns = ["sender_account_id", "target_account_id"];
        private static readonly string[] TargetCreatedColumns = ["target_account_id", "created_at"];
        private static readonly string[] OpenReportUniqueColumns = ["reporter_account_id", "target_type", "target_id"];
        private static readonly string[] ReporterCreatedColumns = ["reporter_account_id", "created_at"];
        private static readonly string[] StatusCreatedColumns = ["status", "created_at"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "companion_discovery_settings",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opted_in = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_companion_discovery_settings", x => x.account_id);
                    table.ForeignKey(
                        name: "FK_companion_discovery_settings_AspNetUsers_account_id",
                        column: x => x.account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "companion_group_invitations",
                columns: table => new
                {
                    invite_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sender_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    invitation_url = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_companion_group_invitations", x => x.invite_id);
                    table.ForeignKey(
                        name: "FK_companion_group_invitations_AspNetUsers_sender_account_id",
                        column: x => x.sender_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_companion_group_invitations_AspNetUsers_target_account_id",
                        column: x => x.target_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_companion_group_invitations_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "group_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "companion_interests",
                columns: table => new
                {
                    sender_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_companion_interests", x => new { x.sender_account_id, x.target_account_id });
                    table.CheckConstraint("ck_companion_interests_not_self", "sender_account_id <> target_account_id");
                    table.ForeignKey(
                        name: "FK_companion_interests_AspNetUsers_sender_account_id",
                        column: x => x.sender_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_companion_interests_AspNetUsers_target_account_id",
                        column: x => x.target_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "member_blocks",
                columns: table => new
                {
                    blocker_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blocked_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_member_blocks", x => new { x.blocker_account_id, x.blocked_account_id });
                    table.CheckConstraint("ck_member_blocks_not_self", "blocker_account_id <> blocked_account_id");
                    table.ForeignKey(
                        name: "FK_member_blocks_AspNetUsers_blocked_account_id",
                        column: x => x.blocked_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_member_blocks_AspNetUsers_blocker_account_id",
                        column: x => x.blocker_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "member_reports",
                columns: table => new
                {
                    report_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reporter_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    details = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_member_reports", x => x.report_id);
                    table.CheckConstraint("ck_member_reports_details_length", "details IS NULL OR char_length(details) <= 500");
                    table.CheckConstraint("ck_member_reports_reason", "reason IN ('harassment', 'spam', 'impersonation', 'inappropriate-content', 'safety-concern', 'other')");
                    table.CheckConstraint("ck_member_reports_status", "status IN ('open', 'resolved')");
                    table.CheckConstraint("ck_member_reports_target_type", "target_type IN ('member', 'post', 'comment')");
                    table.ForeignKey(
                        name: "FK_member_reports_AspNetUsers_reporter_account_id",
                        column: x => x.reporter_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "report_resolutions",
                columns: table => new
                {
                    report_id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    internal_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_resolutions", x => x.report_id);
                    table.CheckConstraint("ck_report_resolutions_decision", "decision IN ('no-action', 'remove-content', 'suspend-account')");
                    table.CheckConstraint("ck_report_resolutions_note_length", "char_length(internal_note) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "FK_report_resolutions_AspNetUsers_admin_account_id",
                        column: x => x.admin_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_report_resolutions_member_reports_report_id",
                        column: x => x.report_id,
                        principalTable: "member_reports",
                        principalColumn: "report_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_companion_discovery_settings_opted_in",
                table: "companion_discovery_settings",
                column: "opted_in");

            migrationBuilder.CreateIndex(
                name: "IX_companion_group_invitations_group_id",
                table: "companion_group_invitations",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_companion_group_invitations_sender_account_id_target_accoun~",
                table: "companion_group_invitations",
                columns: SenderTargetColumns);

            migrationBuilder.CreateIndex(
                name: "IX_companion_group_invitations_target_account_id_created_at",
                table: "companion_group_invitations",
                columns: TargetCreatedColumns);

            migrationBuilder.CreateIndex(
                name: "IX_companion_interests_target_account_id",
                table: "companion_interests",
                column: "target_account_id");

            migrationBuilder.CreateIndex(
                name: "IX_member_blocks_blocked_account_id",
                table: "member_blocks",
                column: "blocked_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_member_reports_open_unique",
                table: "member_reports",
                columns: OpenReportUniqueColumns,
                unique: true,
                filter: "status = 'open'");

            migrationBuilder.CreateIndex(
                name: "IX_member_reports_reporter_account_id_created_at",
                table: "member_reports",
                columns: ReporterCreatedColumns);

            migrationBuilder.CreateIndex(
                name: "IX_member_reports_status_created_at",
                table: "member_reports",
                columns: StatusCreatedColumns);

            migrationBuilder.CreateIndex(
                name: "IX_report_resolutions_admin_account_id",
                table: "report_resolutions",
                column: "admin_account_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "companion_discovery_settings");

            migrationBuilder.DropTable(
                name: "companion_group_invitations");

            migrationBuilder.DropTable(
                name: "companion_interests");

            migrationBuilder.DropTable(
                name: "member_blocks");

            migrationBuilder.DropTable(
                name: "report_resolutions");

            migrationBuilder.DropTable(
                name: "member_reports");
        }
    }
}
