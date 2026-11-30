using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Plannr.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCaptureImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "SourceUrl",
                table: "Captures",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(2048)",
                oldMaxLength: 2048)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            // Every capture before R2 was a shared link (EF's generated default, "", isn't a CaptureKind).
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Captures",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Link")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CaptureImages",
                columns: table => new
                {
                    CaptureId = table.Column<long>(type: "bigint", nullable: false),
                    Bytes = table.Column<byte[]>(type: "longblob", nullable: false),
                    MediaType = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Fingerprint = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaptureImages", x => x.CaptureId);
                    table.ForeignKey(
                        name: "FK_CaptureImages_Captures_CaptureId",
                        column: x => x.CaptureId,
                        principalTable: "Captures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_CaptureImages_Fingerprint",
                table: "CaptureImages",
                column: "Fingerprint");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CaptureImages");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Captures");

            migrationBuilder.UpdateData(
                table: "Captures",
                keyColumn: "SourceUrl",
                keyValue: null,
                column: "SourceUrl",
                value: "");

            migrationBuilder.AlterColumn<string>(
                name: "SourceUrl",
                table: "Captures",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(2048)",
                oldMaxLength: 2048,
                oldNullable: true)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }
    }
}
