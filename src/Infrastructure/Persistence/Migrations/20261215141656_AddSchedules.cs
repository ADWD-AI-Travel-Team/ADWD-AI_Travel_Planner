using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSchedules : Migration
    {
        private static readonly string[] ContentHashIndexColumns = ["schedule_id", "content_hash"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "schedules",
                columns: table => new
                {
                    schedule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    planning_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    current_revision = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L),
                    saved_revision = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedules", x => x.schedule_id);
                    table.CheckConstraint("ck_schedules_revisions", "current_revision >= 1 AND (saved_revision IS NULL OR saved_revision BETWEEN 1 AND current_revision)");
                    table.ForeignKey(
                        name: "FK_schedules_planning_sessions_planning_session_id",
                        column: x => x.planning_session_id,
                        principalTable: "planning_sessions",
                        principalColumn: "planning_session_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "schedule_mutations",
                columns: table => new
                {
                    schedule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mutation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expected_revision = table.Column<long>(type: "bigint", nullable: false),
                    request_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result_revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule_mutations", x => new { x.schedule_id, x.actor_account_id, x.mutation_id });
                    table.ForeignKey(
                        name: "FK_schedule_mutations_schedules_schedule_id",
                        column: x => x.schedule_id,
                        principalTable: "schedules",
                        principalColumn: "schedule_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "schedule_revisions",
                columns: table => new
                {
                    schedule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    days = table.Column<string>(type: "jsonb", nullable: false),
                    removed_pinned_place_ids = table.Column<string>(type: "jsonb", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    edited_by_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    preview = table.Column<string>(type: "jsonb", nullable: true),
                    saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    saved_evidence = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule_revisions", x => new { x.schedule_id, x.revision });
                    table.ForeignKey(
                        name: "FK_schedule_revisions_schedules_schedule_id",
                        column: x => x.schedule_id,
                        principalTable: "schedules",
                        principalColumn: "schedule_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_revisions_schedule_id_content_hash",
                table: "schedule_revisions",
                columns: ContentHashIndexColumns);

            migrationBuilder.CreateIndex(
                name: "IX_schedules_planning_session_id",
                table: "schedules",
                column: "planning_session_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "schedule_mutations");

            migrationBuilder.DropTable(
                name: "schedule_revisions");

            migrationBuilder.DropTable(
                name: "schedules");
        }
    }
}
