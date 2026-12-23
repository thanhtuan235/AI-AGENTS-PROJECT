using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eOfficeChatbot.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeAndFaqVariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Faqs_AccessLevel",
                table: "Faqs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Faqs_Status",
                table: "Faqs");

            migrationBuilder.AddColumn<string>(
                name: "TagsJson",
                table: "Faqs",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Faqs",
                type: "datetime2",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.CreateTable(
                name: "FaqVariants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FaqId = table.Column<int>(type: "int", nullable: false),
                    VariantNo = table.Column<int>(type: "int", nullable: false),
                    QuestionText = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FaqVariants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FaqVariants_Faqs_FaqId",
                        column: x => x.FaqId,
                        principalTable: "Faqs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "KnowledgeDocuments",
                columns: table => new
                {
                    KnowledgeDocId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SourceDocumentId = table.Column<int>(type: "int", nullable: false),
                    DocumentCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    DocumentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Version = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    EffectiveDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiryDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IssuingUnit = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AccessLevel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SourceUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IndexStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IndexError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ChunkCount = table.Column<int>(type: "int", nullable: false),
                    LastIndexedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KnowledgeDocuments", x => x.KnowledgeDocId);
                    table.CheckConstraint("CK_KnowledgeDocuments_AccessLevel", "[AccessLevel] IN ('Public','Internal','Department','Restricted')");
                    table.CheckConstraint("CK_KnowledgeDocuments_IndexStatus", "[IndexStatus] IN ('Pending','Indexing','Indexed','Failed')");
                });

            migrationBuilder.CreateTable(
                name: "DocumentChunks",
                columns: table => new
                {
                    ChunkId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KnowledgeDocId = table.Column<int>(type: "int", nullable: false),
                    ChunkIndex = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TokenCount = table.Column<int>(type: "int", nullable: false),
                    DocVersion = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AccessLevel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RoleScope = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DepartmentScope = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentChunks", x => x.ChunkId);
                    table.ForeignKey(
                        name: "FK_DocumentChunks_KnowledgeDocuments_KnowledgeDocId",
                        column: x => x.KnowledgeDocId,
                        principalTable: "KnowledgeDocuments",
                        principalColumn: "KnowledgeDocId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "KnowledgeDocumentAccesses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KnowledgeDocId = table.Column<int>(type: "int", nullable: false),
                    ScopeType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ScopeValue = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KnowledgeDocumentAccesses", x => x.Id);
                    table.CheckConstraint("CK_KnowledgeDocumentAccesses_ScopeType", "[ScopeType] IN ('Role','Department')");
                    table.ForeignKey(
                        name: "FK_KnowledgeDocumentAccesses_KnowledgeDocuments_KnowledgeDocId",
                        column: x => x.KnowledgeDocId,
                        principalTable: "KnowledgeDocuments",
                        principalColumn: "KnowledgeDocId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Faqs_Question",
                table: "Faqs",
                column: "Question",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Faqs_AccessLevel",
                table: "Faqs",
                sql: "[AccessLevel] IN ('Public','Internal','Department','Restricted')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Faqs_Status",
                table: "Faqs",
                sql: "[Status] IN ('Draft','Active','Approved','Inactive')");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunks_IsActive_AccessLevel",
                table: "DocumentChunks",
                columns: new[] { "IsActive", "AccessLevel" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunks_KnowledgeDocId_ChunkIndex",
                table: "DocumentChunks",
                columns: new[] { "KnowledgeDocId", "ChunkIndex" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FaqVariants_FaqId_VariantNo",
                table: "FaqVariants",
                columns: new[] { "FaqId", "VariantNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KnowledgeDocumentAccesses_KnowledgeDocId_ScopeType_ScopeValue",
                table: "KnowledgeDocumentAccesses",
                columns: new[] { "KnowledgeDocId", "ScopeType", "ScopeValue" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KnowledgeDocuments_SourceDocumentId_Version",
                table: "KnowledgeDocuments",
                columns: new[] { "SourceDocumentId", "Version" },
                unique: true);

            migrationBuilder.Sql("""
                IF COL_LENGTH('Faqs', 'Embedding') IS NULL
                    ALTER TABLE [Faqs] ADD [Embedding] VECTOR(1024) NULL;

                IF COL_LENGTH('FaqVariants', 'Embedding') IS NULL
                    ALTER TABLE [FaqVariants] ADD [Embedding] VECTOR(1024) NULL;

                IF COL_LENGTH('DocumentChunks', 'Embedding') IS NULL
                    ALTER TABLE [DocumentChunks] ADD [Embedding] VECTOR(1024) NULL;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentChunks");

            migrationBuilder.DropTable(
                name: "FaqVariants");

            migrationBuilder.DropTable(
                name: "KnowledgeDocumentAccesses");

            migrationBuilder.DropTable(
                name: "KnowledgeDocuments");

            migrationBuilder.DropIndex(
                name: "IX_Faqs_Question",
                table: "Faqs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Faqs_AccessLevel",
                table: "Faqs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Faqs_Status",
                table: "Faqs");

            migrationBuilder.DropColumn(
                name: "TagsJson",
                table: "Faqs");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Faqs");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Faqs_AccessLevel",
                table: "Faqs",
                sql: "[AccessLevel] IN ('Public','Internal','Restricted')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Faqs_Status",
                table: "Faqs",
                sql: "[Status] IN ('Draft','Active','Inactive')");
        }
    }
}
