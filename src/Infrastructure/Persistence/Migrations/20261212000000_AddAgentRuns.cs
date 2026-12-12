using System;
using System.Text.Json;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261212000000_AddAgentRuns")]
    public partial class AddAgentRuns : Migration
    {
        private static readonly string[] OwnerStartedAtIndexColumns =
            new[] { "owner_account_id", "started_at" };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_runs",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    alias_snapshot = table.Column<JsonElement>(type: "jsonb", nullable: true),
                    tool_call_count = table.Column<int>(type: "integer", nullable: false),
                    repair_round_count = table.Column<int>(type: "integer", nullable: false),
                    active_duration_ms = table.Column<long>(type: "bigint", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agent_runs", x => x.run_id);
                    table.ForeignKey(
                        name: "FK_agent_runs_AspNetUsers_owner_account_id",
                        column: x => x.owner_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_agent_runs_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "group_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agent_runs_owner_account_id_started_at",
                table: "agent_runs",
                columns: OwnerStartedAtIndexColumns);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "agent_runs");
        }
    }
}
