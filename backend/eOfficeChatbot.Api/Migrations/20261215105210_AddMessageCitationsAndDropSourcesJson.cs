using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eOfficeChatbot.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageCitationsAndDropSourcesJson : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChatSessions_UserId_UpdatedAt",
                table: "ChatSessions");

            migrationBuilder.DropColumn(
                name: "SourcesJson",
                table: "ChatMessages");

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "ChatSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ThreadId",
                table: "ChatSessions",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnswerStatus",
                table: "ChatMessages",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LatencyMs",
                table: "ChatMessages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SeqNo",
                table: "ChatMessages",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "MessageCitations",
                columns: table => new
                {
                    MessageId = table.Column<int>(type: "int", nullable: false),
                    ChunkId = table.Column<int>(type: "int", nullable: false),
                    CitationLabel = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Rank = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MessageCitations", x => new { x.MessageId, x.ChunkId });
                    table.ForeignKey(
                        name: "FK_MessageCitations_ChatMessages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "ChatMessages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MessageCitations_DocumentChunks_ChunkId",
                        column: x => x.ChunkId,
                        principalTable: "DocumentChunks",
                        principalColumn: "ChunkId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MessageFaqSources",
                columns: table => new
                {
                    MessageId = table.Column<int>(type: "int", nullable: false),
                    FaqId = table.Column<int>(type: "int", nullable: false),
                    MatchScore = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MessageFaqSources", x => new { x.MessageId, x.FaqId });
                    table.ForeignKey(
                        name: "FK_MessageFaqSources_ChatMessages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "ChatMessages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MessageFaqSources_Faqs_FaqId",
                        column: x => x.FaqId,
                        principalTable: "Faqs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChatSessions_ThreadId",
                table: "ChatSessions",
                column: "ThreadId",
                unique: true,
                filter: "[ThreadId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChatSessions_UserId_IsDeleted_UpdatedAt",
                table: "ChatSessions",
                columns: new[] { "UserId", "IsDeleted", "UpdatedAt" });

            migrationBuilder.Sql("""
                WITH Numbered AS (
                    SELECT [Id], ROW_NUMBER() OVER (PARTITION BY [SessionId] ORDER BY [CreatedAt], [Id]) AS [rn]
                    FROM [ChatMessages]
                )
                UPDATE m SET [SeqNo] = n.[rn]
                FROM [ChatMessages] m
                INNER JOIN Numbered n ON m.[Id] = n.[Id];
            """);

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_SessionId_SeqNo",
                table: "ChatMessages",
                columns: new[] { "SessionId", "SeqNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MessageCitations_ChunkId",
                table: "MessageCitations",
                column: "ChunkId");

            migrationBuilder.CreateIndex(
                name: "IX_MessageCitations_MessageId_Rank",
                table: "MessageCitations",
                columns: new[] { "MessageId", "Rank" });

            migrationBuilder.CreateIndex(
                name: "IX_MessageFaqSources_FaqId",
                table: "MessageFaqSources",
                column: "FaqId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MessageCitations");

            migrationBuilder.DropTable(
                name: "MessageFaqSources");

            migrationBuilder.DropIndex(
                name: "IX_ChatSessions_ThreadId",
                table: "ChatSessions");

            migrationBuilder.DropIndex(
                name: "IX_ChatSessions_UserId_IsDeleted_UpdatedAt",
                table: "ChatSessions");

            migrationBuilder.DropIndex(
                name: "IX_ChatMessages_SessionId_SeqNo",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "ChatSessions");

            migrationBuilder.DropColumn(
                name: "ThreadId",
                table: "ChatSessions");

            migrationBuilder.DropColumn(
                name: "AnswerStatus",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "LatencyMs",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "SeqNo",
                table: "ChatMessages");

            migrationBuilder.AddColumn<string>(
                name: "SourcesJson",
                table: "ChatMessages",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatSessions_UserId_UpdatedAt",
                table: "ChatSessions",
                columns: new[] { "UserId", "UpdatedAt" });
        }
    }
}
