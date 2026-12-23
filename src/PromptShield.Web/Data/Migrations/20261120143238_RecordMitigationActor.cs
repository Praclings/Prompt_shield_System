using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PromptShield.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class RecordMitigationActor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "MitigatedAt",
                table: "Findings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MitigatedById",
                table: "Findings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Findings_MitigatedById",
                table: "Findings",
                column: "MitigatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Findings_AspNetUsers_MitigatedById",
                table: "Findings",
                column: "MitigatedById",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Findings_AspNetUsers_MitigatedById",
                table: "Findings");

            migrationBuilder.DropIndex(
                name: "IX_Findings_MitigatedById",
                table: "Findings");

            migrationBuilder.DropColumn(
                name: "MitigatedAt",
                table: "Findings");

            migrationBuilder.DropColumn(
                name: "MitigatedById",
                table: "Findings");
        }
    }
}
