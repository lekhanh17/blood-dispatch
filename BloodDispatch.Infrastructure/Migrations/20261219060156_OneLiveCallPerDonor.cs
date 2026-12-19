using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BloodDispatch.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OneLiveCallPerDonor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Viet tay (khong do EF sinh): DON DU LIEU truoc khi tao chi muc
            // duy nhat. Du lieu cu co the dang co mot nguoi hien mang nhieu
            // loi goi "song" (Pending = 1 / Accepted = 2) - chinh loi muc 6.1
            // de lai, cong voi loi goi cua yeu cau da dong ma chua ai dong
            // lai. Neu khong don, lenh CREATE UNIQUE INDEX ben duoi se that bai.
            // Quy tac giong CallHousekeeping de du lieu cu va moi nhat quan.
            // Gia tri so: RequestStatus Open=1 Fulfilled=2 Failed=3 Cancelled=4;
            // CallResponseStatus Pending=1 Accepted=2 Expired=5 RequestClosed=10.

            // 1. Pending het han hoac thuoc yeu cau khong con mo -> Expired
            migrationBuilder.Sql(@"
UPDATE c SET c.ResponseStatus = 5
FROM Calls c
JOIN CallRounds cr ON cr.Id = c.CallRoundId
JOIN BloodRequests r ON r.Id = cr.BloodRequestId
WHERE c.ResponseStatus = 1
  AND (c.ExpiresAt < SYSDATETIMEOFFSET() OR r.Status <> 1);");

            // 2. Accepted o yeu cau qua han / bi huy, hoac da du mau hon 6 gio -> RequestClosed
            migrationBuilder.Sql(@"
UPDATE c SET c.ResponseStatus = 10
FROM Calls c
JOIN CallRounds cr ON cr.Id = c.CallRoundId
JOIN BloodRequests r ON r.Id = cr.BloodRequestId
WHERE c.ResponseStatus = 2
  AND (r.Status IN (3, 4)
       OR (r.Status = 2 AND r.ClosedAt IS NOT NULL
           AND r.ClosedAt < DATEADD(HOUR, -6, SYSDATETIMEOFFSET())));");

            // 3. Neu van con nguoi co hon mot loi goi song: giu mot loi goi
            //    (uu tien Accepted, roi moi nhat), dong cac loi goi con lai.
            migrationBuilder.Sql(@"
WITH Ranked AS (
    SELECT c.Id, c.ResponseStatus,
           ROW_NUMBER() OVER (PARTITION BY c.DonorId
                              ORDER BY CASE WHEN c.ResponseStatus = 2 THEN 0 ELSE 1 END,
                                       c.SentAt DESC) AS rn
    FROM Calls c
    WHERE c.ResponseStatus IN (1, 2)
)
UPDATE c SET c.ResponseStatus = CASE WHEN rk.ResponseStatus = 2 THEN 10 ELSE 5 END
FROM Calls c
JOIN Ranked rk ON rk.Id = c.Id
WHERE rk.rn > 1;");

            migrationBuilder.CreateIndex(
                name: "UX_Calls_Donor_Live",
                table: "Calls",
                column: "DonorId",
                unique: true,
                filter: "[ResponseStatus] IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Chi bo chi muc. Cac loi goi da duoc dong o Up khong mo lai:
            // chung von da ket thuc tren thuc te.
            migrationBuilder.DropIndex(
                name: "UX_Calls_Donor_Live",
                table: "Calls");
        }
    }
}
