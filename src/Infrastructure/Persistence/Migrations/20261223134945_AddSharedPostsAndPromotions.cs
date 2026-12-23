using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSharedPostsAndPromotions : Migration
    {
        private static readonly string[] AccountCreatedColumns = ["account_id", "created_at"];
        private static readonly string[] CreatedPostColumns = ["created_at", "post_id"];
        private static readonly string[] KindModerationColumns = ["kind", "moderation_status", "withdrawn_at", "created_at"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(name: "moment_posts", newName: "posts");
            migrationBuilder.AddColumn<string>(name: "kind", table: "posts", type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "moment");
            migrationBuilder.AddColumn<string>(name: "title", table: "posts", type: "character varying(120)", maxLength: 120, nullable: true);
            migrationBuilder.AddColumn<string>(name: "moderation_status", table: "posts", type: "character varying(16)", maxLength: 16, nullable: true);
            migrationBuilder.AddColumn<DateTimeOffset>(name: "withdrawn_at", table: "posts", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddCheckConstraint(name: "ck_posts_kind", table: "posts", sql: "kind IN ('moment', 'promotion')");
            migrationBuilder.AddCheckConstraint(name: "ck_posts_kind_fields", table: "posts", sql: "(kind = 'moment' AND title IS NULL AND moderation_status IS NULL AND withdrawn_at IS NULL) OR (kind = 'promotion' AND title IS NOT NULL AND char_length(title) BETWEEN 1 AND 120 AND moderation_status IN ('pending', 'approved', 'rejected'))");
            migrationBuilder.AddCheckConstraint(name: "ck_posts_text_length", table: "posts", sql: "char_length(text) BETWEEN 1 AND 2000");

            migrationBuilder.CreateTable(
                name: "promotion_decisions",
                columns: table => new
                {
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_promotion_decisions", x => x.post_id);
                    table.CheckConstraint("ck_promotion_decisions_decision", "decision IN ('approved', 'rejected')");
                    table.ForeignKey(
                        name: "FK_promotion_decisions_AspNetUsers_admin_account_id",
                        column: x => x.admin_account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_promotion_decisions_posts_post_id",
                        column: x => x.post_id,
                        principalTable: "posts",
                        principalColumn: "post_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_posts_account_id_created_at",
                table: "posts",
                columns: AccountCreatedColumns);

            migrationBuilder.CreateIndex(
                name: "IX_posts_created_at_post_id",
                table: "posts",
                columns: CreatedPostColumns);

            migrationBuilder.CreateIndex(
                name: "IX_posts_kind_moderation_status_withdrawn_at_created_at",
                table: "posts",
                columns: KindModerationColumns);

            migrationBuilder.CreateIndex(
                name: "IX_posts_place_id",
                table: "posts",
                column: "place_id");

            migrationBuilder.CreateIndex(
                name: "IX_promotion_decisions_admin_account_id",
                table: "promotion_decisions",
                column: "admin_account_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "promotion_decisions");
            migrationBuilder.DropCheckConstraint(name: "ck_posts_kind", table: "posts");
            migrationBuilder.DropCheckConstraint(name: "ck_posts_kind_fields", table: "posts");
            migrationBuilder.DropCheckConstraint(name: "ck_posts_text_length", table: "posts");
            migrationBuilder.DropColumn(name: "kind", table: "posts");
            migrationBuilder.DropColumn(name: "title", table: "posts");
            migrationBuilder.DropColumn(name: "moderation_status", table: "posts");
            migrationBuilder.DropColumn(name: "withdrawn_at", table: "posts");
            migrationBuilder.RenameTable(name: "posts", newName: "moment_posts");
        }
    }
}
