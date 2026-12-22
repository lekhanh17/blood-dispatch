using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Infrastructure.Data;

public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Benh vien ma dieu phoi vien nay truc thuoc.
    /// NULL voi tai khoan nguoi hien va voi quan tri vien toan he thong.
    /// Dieu phoi vien chi thao tac duoc tren yeu cau mau cua benh vien nay.
    /// </summary>
    public Guid? HospitalId { get; set; }

    /// <summary>
    /// Duong dan tuong doi toi anh dai dien, vi du "/avatars/abc123.jpg".
    /// Luu DUONG DAN chu khong luu anh trong co so du lieu: anh nam o thu
    /// muc wwwroot va duoc tra ve nhu tep tinh. Nhet anh vao bang se lam
    /// moi truy van nguoi dung keo theo vai tram KB vo ich.
    /// </summary>
    public string? AvatarUrl { get; set; }
}

public class AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Donor> Donors => Set<Donor>();
    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<BloodRequest> BloodRequests => Set<BloodRequest>();
    public DbSet<CallRound> CallRounds => Set<CallRound>();
    public DbSet<Call> Calls => Set<Call>();
    public DbSet<PreScreening> PreScreenings => Set<PreScreening>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<BloodInventory> BloodInventories => Set<BloodInventory>();
    public DbSet<InventoryMovement> InventoryMovements => Set<InventoryMovement>();
    public DbSet<DecisionLog> DecisionLogs => Set<DecisionLog>();
    public DbSet<DonationOffer> DonationOffers => Set<DonationOffer>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.FullName).HasMaxLength(150);
            e.Property(u => u.AvatarUrl).HasMaxLength(300);

            // Khoa ngoai co the NULL. Restrict de khong the xoa benh vien
            // khi van con dieu phoi vien truc thuoc.
            e.HasOne<Hospital>()
             .WithMany()
             .HasForeignKey(u => u.HospitalId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(u => u.HospitalId);
        });

        b.Entity<Donor>(e =>
        {
            e.HasIndex(d => d.UserId).IsUnique();
            e.HasIndex(d => new { d.BloodGroup, d.RhFactor, d.IsAvailable });
            e.Property(d => d.WeightKg).HasPrecision(5, 2);
            e.Property(d => d.AddressText).HasMaxLength(300);
            e.Property(d => d.Location).HasColumnType("geography");
        });

        b.Entity<Hospital>(e =>
        {
            e.Property(h => h.Name).HasMaxLength(200);
            e.Property(h => h.AddressText).HasMaxLength(300);
            e.Property(h => h.Phone).HasMaxLength(20);
            e.Property(h => h.Location).HasColumnType("geography");
        });

        b.Entity<Donation>(e =>
        {
            e.HasIndex(d => new { d.DonorId, d.DonatedAt });
            e.HasOne(d => d.Donor).WithMany(x => x.Donations)
             .HasForeignKey(d => d.DonorId).OnDelete(DeleteBehavior.Restrict);

            // Tinh nang B: hai nguoi cung ghi ket qua xet nghiem mot don vi
            // (hoac bam hai lan) - lenh sau that bai ro rang thay vi tru don
            // vi khoi yeu cau hai lan. Khong doi cot, chi doi cau UPDATE.
            e.Property(d => d.TestedAt).IsConcurrencyToken();
        });

        // Tinh nang C - dang ky hien chu dong.
        b.Entity<DonationOffer>(e =>
        {
            // Hop thu cua benh vien va "dang ky cua toi" deu loc theo trang thai.
            e.HasIndex(o => new { o.HospitalId, o.Status });
            e.HasIndex(o => new { o.DonorId, o.Status });
            // Moi nguoi hien toi da MOT dang ky Pending / Accepted: hai lan bam
            // gui cung luc thi lan sau bi SQL Server chan (loi 2601 -> 409).
            // CSDL bo nho trong kiem thu khong kiem chi muc nay.
            e.HasIndex(o => o.DonorId)
             .IsUnique()
             .HasFilter("[Status] IN (1, 2)")
             .HasDatabaseName("UX_DonationOffers_ActivePerDonor");
            // Tac vu don dep: Pending qua WindowEnd -> Expired.
            e.HasIndex(o => new { o.Status, o.WindowEnd });
            e.Property(o => o.DeclineReason).HasMaxLength(32);
            e.HasOne(o => o.Donor).WithMany()
             .HasForeignKey(o => o.DonorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(o => o.Hospital).WithMany()
             .HasForeignKey(o => o.HospitalId).OnDelete(DeleteBehavior.Restrict);
            // Nguoi hien huy dung luc benh vien bam Nhan (hoac hai dieu phoi
            // vien bam cung luc): lenh sau that bai ro rang thay vi ghi de.
            e.Property(o => o.Status).IsConcurrencyToken();
        });

        // Bon duong cung ghi "da hien" cho mot nguoi (loi goi, lich hen, nguoi
        // tu den, hai may chu): lenh sau thay ngay hien da doi thi that bai,
        // khong tao lan hien thu hai. Khong doi cot, chi doi cau UPDATE.
        b.Entity<Donor>().Property(d => d.LastDonationDate).IsConcurrencyToken();

        b.Entity<BloodRequest>(e =>
        {
            // So don vi duoc cong / tru theo kieu doc-roi-ghi o nhieu noi: hai
            // nguoi bam cung luc thi lenh sau bao 409 thay vi lam mat mot don vi.
            e.Property(r => r.UnitsFulfilled).IsConcurrencyToken();

            e.HasIndex(r => new { r.Status, r.Deadline });
            e.HasOne(r => r.Hospital).WithMany(h => h.BloodRequests)
             .HasForeignKey(r => r.HospitalId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CallRound>(e =>
        {
            e.HasIndex(c => new { c.BloodRequestId, c.RoundNumber }).IsUnique();
        });

        b.Entity<Call>(e =>
        {
            // Chi muc quan trong nhat: tinh so loi goi gan day cua mot nguoi
            e.HasIndex(c => new { c.DonorId, c.SentAt });
            e.HasIndex(c => new { c.ResponseStatus, c.ExpiresAt });
            e.Property(c => c.Score).HasPrecision(10, 4);
            e.Property(c => c.PredictedProbability).HasPrecision(5, 4);
            e.Property(c => c.CancelReason).HasMaxLength(20);

            // Concurrency token: moi lenh UPDATE kem dieu kien "trang thai van
            // la gia tri da doc". Hai thao tac cung luc tren mot loi goi (nguoi
            // hien huy / dieu phoi vien xac nhan Da hien) thi thao tac sau that
            // bai ro rang thay vi ghi de len thao tac truoc. Khong doi cot nao
            // trong bang, chi doi cau SQL EF sinh ra.
            e.Property(c => c.ResponseStatus).IsConcurrencyToken();

            // Moi nguoi hien chi co TOI DA MOT loi goi "song" (Pending = 1 hoac
            // Accepted = 2) tai mot thoi diem, tren moi benh vien. Kiem tra o
            // DispatchService van ho khi hai benh vien bam dieu phoi cung luc;
            // chi muc duy nhat co loc nay chan o tang CSDL. So 1 va 2 phai khop
            // enum CallResponseStatus - doi enum thi phai sua ca dong nay.
            e.HasIndex(c => c.DonorId)
             .IsUnique()
             .HasFilter("[ResponseStatus] IN (1, 2)")
             .HasDatabaseName("UX_Calls_Donor_Live");
            e.HasOne(c => c.Donor).WithMany(d => d.Calls)
             .HasForeignKey(c => c.DonorId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PreScreening>(e =>
        {
            e.HasKey(p => p.CallId);
            e.Property(p => p.FormVersion).HasMaxLength(20);
            // Bo cau hoi co dinh, cau tra loi la ma ngan: 2000 ky tu du dung
            // va chan viec nhoi du lieu lon vao bang suc khoe.
            e.Property(p => p.AnswersJson).HasMaxLength(2000);
            // Chi muc cho viec don phieu cu theo thoi gian (CallHousekeeping).
            e.HasIndex(p => p.SubmittedAt);
            // Xoa loi goi thi xoa luon phieu: phieu khong co nghia neu mat loi goi.
            e.HasOne(p => p.Call).WithOne(c => c.PreScreening)
             .HasForeignKey<PreScreening>(p => p.CallId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Device>(e =>
        {
            e.HasIndex(d => d.UserId);
            e.Property(d => d.FcmToken).HasMaxLength(500);
            e.Property(d => d.Platform).HasMaxLength(20);
        });

        b.Entity<BloodInventory>(e =>
        {
            // Muc 6.4: moi dong la mot lo (cung nhom, che pham, han dung).
            // Chi muc duy nhat cu (benh vien, nhom, Rh) doi thanh co them che
            // pham va han dung. EF tu them loc "[ExpiryDate] IS NOT NULL" nen
            // dong "chua ro han" khong bi rang buoc - nhung chi du lieu cu moi
            // co dong do (toi da mot dong moi nhom, tu chi muc cu); he thong
            // khong bao gio tao dong khong han moi (nhap lo luon co han).
            //
            // Cot Component cua du lieu cu: migration dat mac dinh 1 (mau toan
            // phan) cho cac dong co san. Mo hinh KHONG khai bao mac dinh CSDL
            // vi C# luon gan gia tri hop le (xem InventoryLotsAndComponents).
            e.HasIndex(i => new { i.HospitalId, i.BloodGroup, i.RhFactor, i.Component, i.ExpiryDate })
             .IsUnique();

            // Hai lan dieu phoi cung lay mot lo, hoac dieu phoi vien sua dung
            // luc he thong lay mau: lenh sau that bai ro rang thay vi tru sai.
            e.Property(i => i.UnitsAvailable).IsConcurrencyToken();
        });

        b.Entity<InventoryMovement>(e =>
        {
            // Truy van chinh: tieu thu cua mot benh vien theo thoi gian (muc 6.8).
            e.HasIndex(m => new { m.HospitalId, m.CreatedAt });
            e.HasOne<Hospital>().WithMany()
             .HasForeignKey(m => m.HospitalId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DecisionLog>(e =>
        {
            e.HasIndex(d => d.CallRoundId).IsUnique();
            e.HasOne(d => d.CallRound).WithOne(c => c.DecisionLog)
             .HasForeignKey<DecisionLog>(d => d.CallRoundId);
        });
    }
}