using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGraph1WorkerLease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "failure_code",
                table: "agent_runs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "worker_capability_hash",
                table: "agent_runs",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "worker_fencing_token",
                table: "agent_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "worker_lease_expires_at",
                table: "agent_runs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "worker_lease_id",
                table: "agent_runs",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "failure_code",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "worker_capability_hash",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "worker_fencing_token",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "worker_lease_expires_at",
                table: "agent_runs");

            migrationBuilder.DropColumn(
                name: "worker_lease_id",
                table: "agent_runs");
        }
    }
}
