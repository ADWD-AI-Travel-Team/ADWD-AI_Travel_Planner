using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMomentPosts : Migration
    {
        private static readonly string[] AccountCreatedColumns = ["account_id", "created_at"];
        private static readonly string[] CreatedPostColumns = ["created_at", "post_id"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "moment_posts",
                columns: table => new
                {
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_moment_posts", x => x.post_id);
                    table.CheckConstraint("ck_moment_posts_text_length", "char_length(text) BETWEEN 1 AND 2000");
                    table.ForeignKey(
                        name: "FK_moment_posts_AspNetUsers_account_id",
                        column: x => x.account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_moment_posts_places_place_id",
                        column: x => x.place_id,
                        principalTable: "places",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_moment_posts_account_id_created_at",
                table: "moment_posts",
                columns: AccountCreatedColumns);

            migrationBuilder.CreateIndex(
                name: "IX_moment_posts_created_at_post_id",
                table: "moment_posts",
                columns: CreatedPostColumns);

            migrationBuilder.CreateIndex(
                name: "IX_moment_posts_place_id",
                table: "moment_posts",
                column: "place_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "moment_posts");
        }
    }
}
