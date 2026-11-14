namespace BloodDispatch.Optimization;

// =====================================================================
// Ham cham diem ung vien.
//
// Hai dai luong:
//   - Probability (p_i) : xac suat nguoi do dong y va den kip.
//                         Do IProbabilityEstimator cung cap: cong thuc
//                         heuristic ben duoi (moc co so) hoac mo hinh hoc
//                         may (MlProbabilityEstimator).
//   - Cost (c_i)        : chi phi goi nguoi do, gom bon thanh phan.
//
// c_i = 1
//     + L1 * fatigue
//     + L2 * rarity
//     + L3 * (travel / travelRef)
//     + L4 * (1 - available)
// =====================================================================

public static class CandidateScorer
{
    /// <summary>
    /// Moc co so (baseline) uoc luong xac suat phan hoi.
    ///
    /// CHU Y: day la cong thuc heuristic do nguoi thiet ke dat ra, khong
    /// phai mo hinh hoc tu du lieu. No ton tai de so sanh: giai doan sau
    /// se thay bang hoi quy logistic roi gradient boosting, va bao cao se
    /// do xem moi buoc cai thien duoc bao nhieu.
    /// </summary>
    public static double EstimateProbability(DonorCandidate d, SolverOptions o)
    {
        double p = 0.75;

        // Cang xa cang it kha nang dong y
        p *= Math.Exp(-d.TravelTimeMinutes / 60.0);

        // Vua moi het gian cach thi thuong chua san sang bang nguoi da nghi lau
        int weeks = Math.Min(d.WeeksSinceLastDonation, 52);
        p *= 0.60 + 0.40 * Math.Min(weeks / 24.0, 1.0);

        // Da tat trang thai san sang
        p *= d.IsAvailable ? 1.0 : 0.40;

        // Moi lan bi goi gan day lam giam kha nang phan hoi tiep
        p *= Math.Pow(0.85, d.RecentCallCount);

        return Math.Clamp(p, 0.05, 0.95);
    }

    /// <summary>Cham diem bang cong thuc tay (giu cho tuong thich cu).</summary>
    public static ScoredCandidate Score(
        DonorCandidate d, BloodRequestInput r, SolverOptions o)
        => Score(d, r, o, EstimateProbability(d, o));

    /// <summary>Cham diem voi xac suat da duoc uoc luong tu ben ngoai.</summary>
    public static ScoredCandidate Score(
        DonorCandidate d, BloodRequestInput r, SolverOptions o, double probability)
    {
        double fatigue = (double)d.RecentCallCount / Math.Max(o.MaxCallsPer30Days, 1);

        double rarity = BloodCompatibility.RarityPenalty(
            r.BloodGroup, r.RhFactor, d.BloodGroup, d.RhFactor);

        double distance = d.TravelTimeMinutes / o.TravelReferenceMinutes;

        double unavailable = d.IsAvailable ? 0.0 : 1.0;

        double cost = 1.0
                    + o.L1Fatigue * fatigue
                    + o.L2Rarity * rarity
                    + o.L3Distance * distance
                    + o.L4Unavailable * unavailable;

        return new ScoredCandidate
        {
            Donor = d,
            Probability = probability,
            Cost = cost,
            FatigueTerm = o.L1Fatigue * fatigue,
            RarityTerm = o.L2Rarity * rarity,
            DistanceTerm = o.L3Distance * distance,
            AvailabilityTerm = o.L4Unavailable * unavailable
        };
    }
}