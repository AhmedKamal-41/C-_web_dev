using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TeamDesk.Api.Migrations
{
    /// <inheritdoc />
    public partial class RequestWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "WorkRequests",
                type: "nvarchar(24)",
                maxLength: 24,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAtUtc",
                table: "WorkRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                table: "WorkRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DecidedAtUtc",
                table: "WorkRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DecisionSeconds",
                table: "WorkRequests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DueAtUtc",
                table: "WorkRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OwnerId",
                table: "WorkRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Priority",
                table: "WorkRequests",
                type: "nvarchar(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<int>(
                name: "RequesterId",
                table: "WorkRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "WorkRequests",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RequestEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkRequestId = table.Column<int>(type: "int", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestEvents_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestEvents_WorkRequests_WorkRequestId",
                        column: x => x.WorkRequestId,
                        principalTable: "WorkRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkRequests_CreatedAtUtc_Id",
                table: "WorkRequests",
                columns: new[] { "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkRequests_DecidedAtUtc",
                table: "WorkRequests",
                column: "DecidedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_WorkRequests_OwnerId_Status",
                table: "WorkRequests",
                columns: new[] { "OwnerId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkRequests_RequesterId_CreatedAtUtc_Id",
                table: "WorkRequests",
                columns: new[] { "RequesterId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkRequests_Status_DueAtUtc",
                table: "WorkRequests",
                columns: new[] { "Status", "DueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_RequestEvents_ActorId",
                table: "RequestEvents",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestEvents_WorkRequestId_Id",
                table: "RequestEvents",
                columns: new[] { "WorkRequestId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkRequests_Users_OwnerId",
                table: "WorkRequests",
                column: "OwnerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkRequests_Users_RequesterId",
                table: "WorkRequests",
                column: "RequesterId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkRequests_Users_OwnerId",
                table: "WorkRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_WorkRequests_Users_RequesterId",
                table: "WorkRequests");

            migrationBuilder.DropTable(
                name: "RequestEvents");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropIndex(
                name: "IX_WorkRequests_CreatedAtUtc_Id",
                table: "WorkRequests");

            migrationBuilder.DropIndex(
                name: "IX_WorkRequests_DecidedAtUtc",
                table: "WorkRequests");

            migrationBuilder.DropIndex(
                name: "IX_WorkRequests_OwnerId_Status",
                table: "WorkRequests");

            migrationBuilder.DropIndex(
                name: "IX_WorkRequests_RequesterId_CreatedAtUtc_Id",
                table: "WorkRequests");

            migrationBuilder.DropIndex(
                name: "IX_WorkRequests_Status_DueAtUtc",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "ClosedAtUtc",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "DecidedAtUtc",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "DecisionSeconds",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "DueAtUtc",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "RequesterId",
                table: "WorkRequests");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "WorkRequests");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "WorkRequests",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(24)",
                oldMaxLength: 24);
        }
    }
}
