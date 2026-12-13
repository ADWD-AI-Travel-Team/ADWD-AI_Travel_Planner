using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGraph1MembershipGuard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "graph1_membership_revision",
                table: "groups",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
            migrationBuilder.Sql("""
                CREATE FUNCTION graph1_bump_membership_revision() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        UPDATE groups SET graph1_membership_revision = graph1_membership_revision + 1
                            WHERE group_id = NEW.group_id;
                    ELSIF TG_OP = 'DELETE' THEN
                        UPDATE groups SET graph1_membership_revision = graph1_membership_revision + 1
                            WHERE group_id = OLD.group_id;
                    ELSE
                        UPDATE groups SET graph1_membership_revision = graph1_membership_revision + 1
                            WHERE group_id IN (OLD.group_id, NEW.group_id);
                    END IF;
                    RETURN NULL;
                END;
                $$;
                CREATE TRIGGER graph1_membership_revision_trigger
                    AFTER INSERT OR DELETE OR UPDATE OF group_id ON group_memberships
                    FOR EACH ROW EXECUTE FUNCTION graph1_bump_membership_revision();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER graph1_membership_revision_trigger ON group_memberships;
                DROP FUNCTION graph1_bump_membership_revision();
                """);
            migrationBuilder.DropColumn(
                name: "graph1_membership_revision",
                table: "groups");
        }
    }
}
