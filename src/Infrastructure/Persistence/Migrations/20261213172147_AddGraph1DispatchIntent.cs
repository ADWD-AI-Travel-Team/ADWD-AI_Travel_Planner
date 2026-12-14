using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGraph1DispatchIntent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "graph1_dispatch_intents",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_graph1_dispatch_intents", x => x.run_id);
                    table.ForeignKey(
                        name: "FK_graph1_dispatch_intents_agent_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "agent_runs",
                        principalColumn: "run_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_graph1_dispatch_intents_command_id",
                table: "graph1_dispatch_intents",
                column: "command_id",
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION graph1_reject_dispatch_intent_update() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Graph 1 dispatch intents are immutable';
                END;
                $$;
                CREATE TRIGGER graph1_dispatch_intent_immutable
                    BEFORE UPDATE ON graph1_dispatch_intents
                    FOR EACH ROW EXECUTE FUNCTION graph1_reject_dispatch_intent_update();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "graph1_dispatch_intents");
            migrationBuilder.Sql("DROP FUNCTION graph1_reject_dispatch_intent_update();");
        }
    }
}
