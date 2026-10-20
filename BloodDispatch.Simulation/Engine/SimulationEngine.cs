using BloodDispatch.Domain.Enums;
using BloodDispatch.Optimization;

namespace BloodDispatch.Simulation.Engine;

// =====================================================================
// VONG LAP MO PHONG CHINH
//
// Voi moi yeu cau mau, theo thu tu thoi gian:
//   1. Loc ung vien theo rang buoc cung (giong het bo giai that)
//   2. Chien luoc chon tap nguoi de goi
//   3. Gui loi goi, tung dong xu xem ai dong y
//   4. Neu chua du, cho roi sang dot tiep theo
//   5. Cap nhat trang thai nguoi hien: ngay hien, muc gan bo, bo cuoc
// =====================================================================

public sealed class SimulationEngine
{
    private readonly SimConfig _cfg;
    private readonly IReadOnlyList<SimDonor> _donors;
    private readonly IReadOnlyList<SimRequest> _requests;

    public SimulationEngine(
        SimConfig cfg, IReadOnlyList<SimDonor> donors, IReadOnlyList<SimRequest> requests)
    {
        _cfg = cfg;
        _donors = donors;
        _requests = requests;
    }

    public (StrategyMetrics Metrics, List<RequestOutcome> Outcomes) Run(
        IDispatchStrategy strategy, int seed)
    {
        // Dua quan the ve trang thai ban dau de ba chien luoc xuat phat nhu nhau
        foreach (var d in _donors) d.Reset();

        var rng = new Random(seed);
        var metrics = new StrategyMetrics { Strategy = strategy.Name, Seed = seed };
        var outcomes = new List<RequestOutcome>();

        metrics.DonorsTotal = _donors.Count;

        int lastMonth = -1;

        foreach (var req in _requests)
        {
            // Hoi phuc muc gan bo moi khi sang thang moi
            if (req.CreatedAt.Month != lastMonth)
            {
                lastMonth = req.CreatedAt.Month;
                foreach (var d in _donors) ResponseModel.MonthlyRecovery(d);
            }

            var outcome = ProcessRequest(req, strategy, rng);
            outcomes.Add(outcome);

            metrics.TotalRequests++;
            metrics.TotalCalls += outcome.CallsSent;
            metrics.TotalUnitsCollected += outcome.UnitsCollected;
            metrics.OUnitsForNonOPatient += outcome.OUnitsForNonOPatient;

            if (outcome.Fulfilled)
            {
                metrics.FulfilledRequests++;
                metrics.ResolveMinutes.Add(outcome.MinutesToResolve);
            }

            if (outcome.IsRare)
            {
                metrics.RareRequests++;
                if (outcome.Fulfilled) metrics.RareFulfilled++;
            }
        }

        metrics.DonorsChurned = _donors.Count(d => !d.Active);
        return (metrics, outcomes);
    }

    // -----------------------------------------------------------------
    private RequestOutcome ProcessRequest(SimRequest req, IDispatchStrategy strategy, Random rng)
    {
        int remaining = req.UnitsNeeded;
        int callsSent = 0, rounds = 0, collected = 0, oForNonO = 0;
        var alreadyCalled = new HashSet<Guid>();
        var now = req.CreatedAt;

        // Thoi diem don vi mau CUOI CUNG ve toi benh vien, tinh bang phut
        // ke tu luc phat sinh yeu cau. Day moi la thoi gian dap ung that su.
        double lastArrivalMinutes = 0;

        while (remaining > 0 && rounds < _cfg.MaxRounds && now < req.Deadline)
        {
            rounds++;

            var eligible = FilterEligible(req, now, alreadyCalled);
            if (eligible.Count == 0) break;

            var chosen = strategy.Select(eligible, req, remaining, now, _cfg);
            if (chosen.Count == 0) break;

            foreach (var donor in chosen)
            {
                alreadyCalled.Add(donor.Id);
                donor.CallTimes.Add(now);
                callsSent++;
                ResponseModel.OnCallSent(donor);

                if (remaining <= 0) continue;  // da du, nhung loi goi van da gui di

                int travel = donor.TravelMinutesTo(req.HospitalIndex, _cfg.UrbanSpeedKmh);

                if (ResponseModel.Accepts(donor, travel, req, now, rng))
                {
                    remaining--;
                    collected++;
                    donor.LastDonation = DateOnly.FromDateTime(now.Date);
                    ResponseModel.OnDonated(donor);

                    // Tre do nguoi hien thu xep cong viec roi moi len duong
                    int prepMinutes = rng.Next(5, 26);
                    double arrival = (now - req.CreatedAt).TotalMinutes + prepMinutes + travel;
                    if (arrival > lastArrivalMinutes) lastArrivalMinutes = arrival;

                    if (donor.Group == BloodGroup.O && req.Group != BloodGroup.O)
                        oForNonO++;
                }
                else
                {
                    // Mot phan tu choi ro rang, phan con lai im lang
                    if (rng.NextDouble() < 0.45) ResponseModel.OnDeclined(donor);
                    else ResponseModel.OnIgnored(donor);
                }

                ResponseModel.CheckChurn(donor, _cfg.ChurnThreshold);
            }

            now = now.AddMinutes(_cfg.RoundWaitMinutes);
        }

        bool fulfilled = remaining <= 0;

        return new RequestOutcome
        {
            RequestId = req.Id,
            Fulfilled = fulfilled,
            UnitsNeeded = req.UnitsNeeded,
            UnitsCollected = collected,
            CallsSent = callsSent,
            Rounds = rounds,
            // Dap ung duoc thi tinh theo luc don vi cuoi ve toi noi,
            // khong dap ung duoc thi tinh het thoi gian da bo ra.
            MinutesToResolve = fulfilled
                ? lastArrivalMinutes
                : (now - req.CreatedAt).TotalMinutes,
            IsRare = req.IsRare,
            ONegativeSpent = 0,
            OUnitsForNonOPatient = oForNonO
        };
    }

    // -----------------------------------------------------------------
    // Loc rang buoc cung - dung dung bo quy tac cua bo giai that.
    // Rang buoc gian cach hien mau KHONG BAO GIO duoc noi long.
    // -----------------------------------------------------------------
    private List<SimDonor> FilterEligible(
        SimRequest req, DateTimeOffset now, HashSet<Guid> alreadyCalled)
    {
        var today = DateOnly.FromDateTime(now.Date);
        var result = new List<SimDonor>();

        foreach (var d in _donors)
        {
            if (!d.Active) continue;
            if (alreadyCalled.Contains(d.Id)) continue;
            if (!d.HealthEligible) continue;

            if (!BloodCompatibility.CanReceive(req.Group, req.Rh, d.Group, d.Rh)) continue;

            int weeks = d.WeeksSinceLastDonation(today);
            if (weeks != int.MaxValue && weeks * 7 < 84) continue;

            int travel = d.TravelMinutesTo(req.HospitalIndex, _cfg.UrbanSpeedKmh);
            if (now.AddMinutes(travel + 45) > req.Deadline) continue;

            if (d.RecentCallCount(now) >= 3) continue;

            result.Add(d);
        }

        return result;
    }
}