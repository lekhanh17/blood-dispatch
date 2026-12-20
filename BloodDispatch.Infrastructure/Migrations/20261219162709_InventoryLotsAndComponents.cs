using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BloodDispatch.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InventoryLotsAndComponents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Muc 6.4. Ba cot Component moi: EF sinh mac dinh 0 cho du lieu co
            // san, nhung 0 khong phai che pham nao. Sua tay thanh 1 (WholeBlood):
            // moi yeu cau, lan hien va dong kho truoc day deu la mau toan phan.
            // Mo hinh khong khai bao mac dinh CSDL (C# luon gan gia tri hop le)
            // nen snapshot khong doi. Test InventoryMigrationTests canh dong nay.
            //
            // Down tao lai chi muc duy nhat cu (benh vien, nhom, Rh): chi chay
            // duoc khi moi nhom con mot dong - sau khi da nhap nhieu lo thi phai
            // gop tay truoc khi lui migration.
            migrationBuilder.DropIndex(
                name: "IX_BloodInventories_HospitalId_BloodGroup_RhFactor",
                table: "BloodInventories");

            migrationBuilder.AddColumn<int>(
                name: "LastDonationComponent",
                table: "Donors",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Component",
                table: "Donations",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Component",
                table: "BloodRequests",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Component",
                table: "BloodInventories",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpiryDate",
                table: "BloodInventories",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InventoryMovements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BloodGroup = table.Column<int>(type: "int", nullable: false),
                    RhFactor = table.Column<int>(type: "int", nullable: false),
                    Component = table.Column<int>(type: "int", nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Delta = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<int>(type: "int", nullable: false),
                    BloodRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryMovements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryMovements_Hospitals_HospitalId",
                        column: x => x.HospitalId,
                        principalTable: "Hospitals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BloodInventories_HospitalId_BloodGroup_RhFactor_Component_ExpiryDate",
                table: "BloodInventories",
                columns: new[] { "HospitalId", "BloodGroup", "RhFactor", "Component", "ExpiryDate" },
                unique: true,
                filter: "[ExpiryDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_HospitalId_CreatedAt",
                table: "InventoryMovements",
                columns: new[] { "HospitalId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_BloodInventories_HospitalId_BloodGroup_RhFactor_Component_ExpiryDate",
                table: "BloodInventories");

            migrationBuilder.DropColumn(
                name: "LastDonationComponent",
                table: "Donors");

            migrationBuilder.DropColumn(
                name: "Component",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "Component",
                table: "BloodRequests");

            migrationBuilder.DropColumn(
                name: "Component",
                table: "BloodInventories");

            migrationBuilder.DropColumn(
                name: "ExpiryDate",
                table: "BloodInventories");

            migrationBuilder.CreateIndex(
                name: "IX_BloodInventories_HospitalId_BloodGroup_RhFactor",
                table: "BloodInventories",
                columns: new[] { "HospitalId", "BloodGroup", "RhFactor" },
                unique: true);
        }
    }
}
