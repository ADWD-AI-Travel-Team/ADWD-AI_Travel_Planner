using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGraph1CandidateStaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<JsonElement>(
                name: "candidate_catalog_snapshot",
                table: "agent_runs",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "candidate_proposal_version",
                table: "agent_runs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "staged_catalog_fingerprint",
                table: "agent_runs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<JsonElement>(
                name: "staged_catalog_snapshot",
                table: "agent_runs",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<JsonElement>(
                name: "staged_menu_snapshot",
                table: "agent_runs",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "staged_proposal_version",
                table: "agent_runs",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "candidate_catalog_snapshot",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "candidate_proposal_version",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "staged_catalog_fingerprint",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "staged_catalog_snapshot",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "staged_menu_snapshot",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "staged_proposal_version",
                table: "agent_runs");
        }
    }
}
