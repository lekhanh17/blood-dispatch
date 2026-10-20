using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Simulation.Engine;

// =====================================================================
// MOI TRUONG MO PHONG
//
// Hai thanh phan:
//   1. RequestGenerator - sinh dong yeu cau mau theo thoi gian, co mua vu
//   2. ResponseModel    - quyet dinh mot nguoi co dong y hay khong
//
// DIEM QUAN TRONG NHAT CUA CA BO MO PHONG:
// ResponseModel la "su that" cua the gioi mo phong, va no PHAI KHAC
// voi CandidateScorer.EstimateProbability ma thuat toan dung de du doan.
//
// Neu hai cong thuc giong nhau thi thuat toan biet truoc ket qua, va moi
// so lieu danh gia deu vo nghia. ResponseModel co ba thu ma thuat toan
// khong biet: he so ca nhan Trait, muc gan bo Engagement, va mot tuong tac
// phi tuyen giua khoang cach voi muc gan bo.
// =====================================================================

public static class RequestGenerator
{
    /// <summary>
    /// He so nguon cung theo thang. Mua he va can Tet la hai diem trung
    /// trong nam, phu hop voi so lieu cong bo cua Vien Huyet hoc.
    /// </summary>
    public static double SupplyFactor(int month) => month switch
    {
        6 or 7 or 8 => 0.72,   // he: sinh vien nghi, nguoi dan di du lich
        1 or 2 => 0.80,        // can Tet va trong Tet
        _ => 1.00
    };

    /// <summary>He so nhu cau theo thang. Dip le tai nan tang.</summary>
    public static double DemandFactor(int month) => month switch
    {
        1 or 2 => 1.15,
        4 or 9 => 1.08,
        _ => 1.00
    };

    public static List<SimRequest> Generate(SimConfig cfg, int hospitalCount, DateTimeOffset start)
    {
        var rng = new Random(cfg.Seed);
        var list = new List<SimRequest>();

        // Phan bo nhom mau benh nhan theo ti le ABO cua nguoi Viet
        var abo = new[]
        {
            (BloodGroup.O, 0.45), (BloodGroup.B, 0.30),
            (BloodGroup.A, 0.20), (BloodGroup.AB, 0.05)
        };

        int totalDays = cfg.Months * 30;
        int id = 1;

        for (int day = 0; day < totalDays; day++)
        {
            var date = start.AddDays(day);
            double lambda = cfg.RequestsPerDay * DemandFactor(date.Month);
            int count = Poisson(rng, lambda);

            for (int k = 0; k < count; k++)
            {
                var group = PickWeighted(rng, abo);
                var rh = rng.NextDouble() < cfg.RarePatientRate
                    ? RhFactor.Negative : RhFactor.Positive;

                int units = 1 + Poisson(rng, 1.6);
                units = Math.Clamp(units, 1, 8);

                int hoursToDeadline = 2 + rng.Next(0, 11);

                var priority = hoursToDeadline switch
                {
                    <= 3 => RequestPriority.Critical,
                    <= 6 => RequestPriority.Urgent,
                    _ => RequestPriority.Normal
                };

                var createdAt = date.AddHours(rng.Next(0, 24)).AddMinutes(rng.Next(0, 60));

                list.Add(new SimRequest
                {
                    Id = id++,
                    HospitalIndex = rng.Next(hospitalCount),
                    Group = group,
                    Rh = rh,
                    UnitsNeeded = units,
                    CreatedAt = createdAt,
                    Deadline = createdAt.AddHours(hoursToDeadline),
                    Priority = priority
                });
            }
        }

        return list.OrderBy(r => r.CreatedAt).ToList();
    }

    private static BloodGroup PickWeighted(Random rng, (BloodGroup, double)[] items)
    {
        double u = rng.NextDouble(), acc = 0;
        foreach (var (g, w) in items)
        {
            acc += w;
            if (u <= acc) return g;
        }
        return items[^1].Item1;
    }

    /// <summary>Sinh so ngau nhien theo phan phoi Poisson (thuat toan Knuth).</summary>
    private static int Poisson(Random rng, double lambda)
    {
        double l = Math.Exp(-lambda), p = 1.0;
        int k = 0;
        do { k++; p *= rng.NextDouble(); } while (p > l);
        return k - 1;
    }
}


public static class ResponseModel
{
    /// <summary>
    /// Xac suat THAT su mot nguoi dong y va den kip.
    /// Day la "su that" cua the gioi mo phong, thuat toan khong duoc biet.
    /// </summary>
    public static double TrueProbability(
        SimDonor donor, int travelMinutes, SimRequest req, DateTimeOffset now)
    {
        double p = 0.55;

        // 1. He so ca nhan - thuat toan khong biet dai luong nay
        p *= donor.Trait;

        // 2. Khoang cach, suy giam theo ham mu voi he so khac voi scorer
        p *= Math.Exp(-travelMinutes / 50.0);

        // 3. Muc gan bo hien tai - thuat toan cung khong biet
        p *= donor.Engagement;

        // 4. Mua vu: he va can Tet it nguoi san sang hon
        p *= RequestGenerator.SupplyFactor(now.Month);

        // 5. Gio trong ngay
        int hour = now.Hour;
        p *= hour is >= 7 and <= 20 ? 1.0 : 0.45;

        // 6. Muc khan cap duoc truyen dat
        p *= req.Priority switch
        {
            RequestPriority.Critical => 1.25,
            RequestPriority.Urgent => 1.10,
            _ => 1.00
        };

        // 7. TUONG TAC PHI TUYEN - thuat toan khong mo hinh hoa duoc.
        // Nguoi o xa VA da mat gan bo thi gan nhu chac chan tu choi.
        if (travelMinutes > 35 && donor.Engagement < 0.65) p *= 0.45;

        return Math.Clamp(p, 0.01, 0.97);
    }

    /// <summary>Tung dong xu xem nguoi do co dong y khong.</summary>
    public static bool Accepts(
        SimDonor donor, int travelMinutes, SimRequest req, DateTimeOffset now, Random rng)
        => rng.NextDouble() < TrueProbability(donor, travelMinutes, req, now);

    // -----------------------------------------------------------------
    // Cap nhat muc gan bo sau moi lan tuong tac.
    // Day la co che khien chien luoc nhan tin hang loat thua ve dai han:
    // goi nhieu ma khong phu hop se bao mon nguon nguoi hien.
    // -----------------------------------------------------------------

    public static void OnCallSent(SimDonor d) => d.Engagement *= 0.975;

    public static void OnDeclined(SimDonor d) => d.Engagement *= 0.960;

    public static void OnIgnored(SimDonor d) => d.Engagement *= 0.930;

    public static void OnDonated(SimDonor d)
        => d.Engagement = Math.Min(1.0, d.Engagement * 1.06);

    /// <summary>Hoi phuc tu nhien theo thoi gian khi khong bi lam phien.</summary>
    public static void MonthlyRecovery(SimDonor d)
        => d.Engagement = Math.Min(1.0, d.Engagement + 0.015);

    public static void CheckChurn(SimDonor d, double threshold)
    {
        if (d.Active && d.Engagement < threshold) d.Active = false;
    }
}