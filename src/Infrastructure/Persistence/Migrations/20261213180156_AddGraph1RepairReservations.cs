using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGraph1RepairReservations : Migration
    {
        private static readonly string[] RepairAttemptIndexColumns = { "run_id", "round" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "graph1_repair_attempts",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    round = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_graph1_repair_attempts", x => new { x.run_id, x.attempt_id });
                    table.ForeignKey(
                        name: "FK_graph1_repair_attempts_agent_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "agent_runs",
                        principalColumn: "run_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_graph1_repair_attempts_run_id_round",
                table: "graph1_repair_attempts",
                columns: RepairAttemptIndexColumns,
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "graph1_repair_attempts");
        }
    }
}
