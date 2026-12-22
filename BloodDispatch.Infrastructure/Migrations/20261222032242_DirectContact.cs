using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BloodDispatch.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DirectContact : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DirectContactConsentAt",
                table: "Donors",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastContactAt",
                table: "Calls",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LastContactByUserId",
                table: "Calls",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastContactChannel",
                table: "Calls",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DirectContactConsentAt",
                table: "Donors");

            migrationBuilder.DropColumn(
                name: "LastContactAt",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "LastContactByUserId",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "LastContactChannel",
                table: "Calls");
        }
    }
}
