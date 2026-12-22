using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BloodDispatch.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BloodGroupVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BloodGroupVerifiedAt",
                table: "Donors",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BloodGroupVerifiedHospitalId",
                table: "Donors",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeclaredBloodGroup",
                table: "Donations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeclaredRhFactor",
                table: "Donations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ExcludedFromRequest",
                table: "Donations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TestedAt",
                table: "Donations",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TestedBloodGroup",
                table: "Donations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TestedByUserId",
                table: "Donations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TestedRhFactor",
                table: "Donations",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BloodGroupVerifiedAt",
                table: "Donors");

            migrationBuilder.DropColumn(
                name: "BloodGroupVerifiedHospitalId",
                table: "Donors");

            migrationBuilder.DropColumn(
                name: "DeclaredBloodGroup",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "DeclaredRhFactor",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "ExcludedFromRequest",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TestedAt",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TestedBloodGroup",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TestedByUserId",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TestedRhFactor",
                table: "Donations");
        }
    }
}
