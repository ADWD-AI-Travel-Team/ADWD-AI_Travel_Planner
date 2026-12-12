using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanningBudgetContext : Migration
    {
        private static readonly string[] PlanningMemberAliasIndexColumns =
            new[] { "planning_session_id", "traveler_alias" };

        private static readonly string[] PlanningSessionSubmissionIndexColumns =
            new[] { "owner_account_id", "client_submission_id" };

        private static readonly string[] PlanningSessionOpenedIndexColumns =
            new[] { "owner_account_id", "opened_at" };

        private static readonly string[] AgentRunOwnerStartedAtIndexColumns =
            new[] { "owner_account_id", "started_at" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_agent_runs_AspNetUsers_owner_account_id",
                table: "agent_runs");

            migrationBuilder.DropForeignKey(
                name: "FK_agent_runs_groups_group_id",
                table: "agent_runs");

            migrationBuilder.DropIndex(
                name: "IX_agent_runs_owner_account_id_started_at",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "alias_snapshot",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "group_id",
                table: "agent_runs");

            migrationBuilder.RenameColumn(
                name: "owner_account_id",
                table: "agent_runs",
                newName: "planning_session_id");

            migrationBuilder.CreateTable(
                name: "planning_sessions",
                columns: table => new
                {
                    planning_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    creation_mode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dates = table.Column<JsonElement>(type: "jsonb", nullable: false),
                    daily_start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    daily_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    starting_place_id = table.Column<string>(type: "text", nullable: false),
                    client_submission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    creation_fingerprint = table.Column<string>(type: "text", nullable: false),
                    comparison_request_key = table.Column<string>(type: "text", nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    first_saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    total_budget_vnd = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_planning_sessions", x => x.planning_session_id);
                    table.CheckConstraint("ck_planning_sessions_daily_window", "daily_end > daily_start");
                    table.CheckConstraint("ck_planning_sessions_total_budget_vnd", "total_budget_vnd IS NULL OR total_budget_vnd BETWEEN 0 AND 1000000000");
                    table.ForeignKey(
                        name: "FK_planning_sessions_AspNetUsers_owner_account_id",
                        column: x => x.owner_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_planning_sessions_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "group_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "planning_members",
                columns: table => new
                {
                    planning_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    traveler_alias = table.Column<string>(type: "text", nullable: false),
                    profile_snapshot = table.Column<JsonElement>(type: "jsonb", nullable: false),
                    cap_vnd = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_planning_members", x => new { x.planning_session_id, x.account_id });
                    table.CheckConstraint("ck_planning_members_cap_vnd", "cap_vnd IS NULL OR cap_vnd BETWEEN 0 AND 1000000000");
                    table.ForeignKey(
                        name: "FK_planning_members_AspNetUsers_account_id",
                        column: x => x.account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_planning_members_planning_sessions_planning_session_id",
                        column: x => x.planning_session_id,
                        principalTable: "planning_sessions",
                        principalColumn: "planning_session_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agent_runs_planning_session_id",
                table: "agent_runs",
                column: "planning_session_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_planning_members_account_id",
                table: "planning_members",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_planning_members_planning_session_id_traveler_alias",
                table: "planning_members",
                columns: PlanningMemberAliasIndexColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_planning_sessions_group_id",
                table: "planning_sessions",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_planning_sessions_owner_account_id_client_submission_id",
                table: "planning_sessions",
                columns: PlanningSessionSubmissionIndexColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_planning_sessions_owner_account_id_opened_at",
                table: "planning_sessions",
                columns: PlanningSessionOpenedIndexColumns);

            migrationBuilder.AddForeignKey(
                name: "FK_agent_runs_planning_sessions_planning_session_id",
                table: "agent_runs",
                column: "planning_session_id",
                principalTable: "planning_sessions",
                principalColumn: "planning_session_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_agent_runs_planning_sessions_planning_session_id",
                table: "agent_runs");

            migrationBuilder.DropTable(
                name: "planning_members");

            migrationBuilder.DropTable(
                name: "planning_sessions");

            migrationBuilder.DropIndex(
                name: "IX_agent_runs_planning_session_id",
                table: "agent_runs");

            migrationBuilder.RenameColumn(
                name: "planning_session_id",
                table: "agent_runs",
                newName: "owner_account_id");

            migrationBuilder.AddColumn<JsonElement>(
                name: "alias_snapshot",
                table: "agent_runs",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "group_id",
                table: "agent_runs",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_agent_runs_owner_account_id_started_at",
                table: "agent_runs",
                columns: AgentRunOwnerStartedAtIndexColumns);

            migrationBuilder.AddForeignKey(
                name: "FK_agent_runs_AspNetUsers_owner_account_id",
                table: "agent_runs",
                column: "owner_account_id",
                principalTable: "AspNetUsers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_agent_runs_groups_group_id",
                table: "agent_runs",
                column: "group_id",
                principalTable: "groups",
                principalColumn: "group_id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
