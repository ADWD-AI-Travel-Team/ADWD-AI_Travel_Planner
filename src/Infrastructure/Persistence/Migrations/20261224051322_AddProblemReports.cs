using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProblemReports : Migration
    {
        private static readonly string[] AccountCreatedColumns = ["account_id", "created_at"];
        private static readonly string[] RunCreatedColumns = ["run_id", "created_at"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "problem_reports",
                columns: table => new
                {
                    problem_report_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    schedule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    place_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_problem_reports", x => x.problem_report_id);
                    table.CheckConstraint("ck_problem_reports_note_length", "note IS NULL OR char_length(note) <= 500");
                    table.CheckConstraint("ck_problem_reports_reason", "reason IN ('closed', 'wrong-price', 'too-far', 'not-suitable')");
                    table.ForeignKey(
                        name: "FK_problem_reports_AspNetUsers_account_id",
                        column: x => x.account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_problem_reports_account_id_created_at",
                table: "problem_reports",
                columns: AccountCreatedColumns);

            migrationBuilder.CreateIndex(
                name: "IX_problem_reports_run_id_created_at",
                table: "problem_reports",
                columns: RunCreatedColumns);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "problem_reports");
        }
    }
}
