using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BloodDispatch.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DonorCancelCall : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "Calls",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelledAt",
                table: "Calls",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "Calls");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "Calls");
        }
    }
}
