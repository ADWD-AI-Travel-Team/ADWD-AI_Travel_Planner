using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AITravelPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPostComments : Migration
    {
        private static readonly string[] AccountCreatedColumns = ["account_id", "created_at"];
        private static readonly string[] PostCreatedCommentColumns = ["post_id", "created_at", "comment_id"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "post_comments",
                columns: table => new
                {
                    comment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_post_comments", x => x.comment_id);
                    table.CheckConstraint("ck_post_comments_text_length", "char_length(text) BETWEEN 1 AND 1000");
                    table.ForeignKey(
                        name: "FK_post_comments_AspNetUsers_account_id",
                        column: x => x.account_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_post_comments_posts_post_id",
                        column: x => x.post_id,
                        principalTable: "posts",
                        principalColumn: "post_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_post_comments_account_id_created_at",
                table: "post_comments",
                columns: AccountCreatedColumns);

            migrationBuilder.CreateIndex(
                name: "IX_post_comments_post_id_created_at_comment_id",
                table: "post_comments",
                columns: PostCreatedCommentColumns);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "post_comments");
        }
    }
}
