using System.Text.Json;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// HIEU QUA AI TREN DU LIEU THAT
//
// GET /api/dispatcher/ai-performance?days=90
//
// Mo hinh hoc may duoc huan luyen tren du lieu MO PHONG. Man nay kiem tra
// no tren du lieu THAT: moi loi goi da luu xac suat du doan
// (Calls.PredictedProbability) va ket qua (Calls.ResponseStatus), chi
// can dem lai.
//
// Nhan (y):
//   1 = nhan loi  : Accepted, Donated, NoShow, CancelledByDonor, RequestClosed
//                   (khong den, tu huy, ca dong truoc khi xac nhan: van la
//                   da nhan loi)
//   0 = khong     : Declined, Expired
//   bo qua        : Pending (chua co ket qua), HealthDeferred (tu khai suc
//                   khoe - khong phai hanh vi), Snoozed
// Giong cach LoadHistoriesAsync va du lieu huan luyen gan nhan.
//
// Cach uoc luong cua tung dot goi doc tu DecisionLogs ("estimator").
// Ban ghi cu chua co truong nay -> tinh la cong thuc tay.
//
// Chi so - giong het bang danh gia luc huan luyen (ResponseModelTrainer):
//   Du doan / thuc te, Brier, ECE (10 khoang), AUC (Mann-Whitney).
// =====================================================================

[ApiController]
[Route("api/dispatcher/ai-performance")]
[Authorize(Roles = "Dispatcher,Admin")]
public sealed class AiPerformanceController : ControllerBase
{
    private readonly AppDbContext _db;

    /// <summary>Duoi nguong nay ung dung ghi "chua du du lieu de ket luan".</summary>
    private const int MinReliableCalls = 30;

    private const string HeuristicName = "Cong thuc tay";

    private static readonly double[] BinEdges = { 0, 0.1, 0.2, 0.3, 0.4, 0.6, 1.0 };

    public AiPerformanceController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<AiPerformanceDto>> Get(
        [FromQuery] int days = 90, [FromQuery] Guid? hospitalId = null, CancellationToken ct = default)
    {
        if (days is < 1 or > 3650)
            return BadRequest(new { message = "Số ngày phải từ 1 đến 3650." });

        // --- Pham vi: Dispatcher chi thay benh vien minh ---
        Guid? hid;
        if (User.IsInRole("Admin"))
        {
            hid = hospitalId;
        }
        else if (Guid.TryParse(User.FindFirst("hospitalId")?.Value, out var mine))
        {
            hid = mine;
        }
        else
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Tài khoản điều phối viên này chưa được gán bệnh viện."
            });
        }

        var since = DateTimeOffset.Now.AddDays(-days);

        var resolved = new[]
        {
            CallResponseStatus.Accepted, CallResponseStatus.Donated, CallResponseStatus.NoShow,
            CallResponseStatus.CancelledByDonor, CallResponseStatus.RequestClosed,
            CallResponseStatus.Declined, CallResponseStatus.Expired
        };

        var query = _db.Calls.Where(c => c.SentAt >= since && resolved.Contains(c.ResponseStatus));
        if (hid is { } h) query = query.Where(c => c.CallRound.BloodRequest.HospitalId == h);

        var rows = await query
            .Select(c => new { c.CallRoundId, c.PredictedProbability, c.ResponseStatus })
            .ToListAsync(ct);

        // --- Cach uoc luong cua tung dot goi ---
        var roundIds = rows.Select(r => r.CallRoundId).Distinct().ToList();
        var payloads = await _db.DecisionLogs
            .Where(d => roundIds.Contains(d.CallRoundId))
            .Select(d => new { d.CallRoundId, d.PayloadJson })
            .ToListAsync(ct);

        var estimatorByRound = payloads.ToDictionary(p => p.CallRoundId, p => ReadEstimator(p.PayloadJson));

        var samples = rows.Select(r => new Sample(
                estimatorByRound.GetValueOrDefault(r.CallRoundId, HeuristicName),
                (double)r.PredictedProbability,
                r.ResponseStatus))
            .ToList();

        string hospitalName = hid is { } hh
            ? await _db.Hospitals.Where(x => x.Id == hh).Select(x => x.Name).FirstOrDefaultAsync(ct) ?? string.Empty
            : "Tất cả bệnh viện";

        return Ok(new AiPerformanceDto
        {
            HospitalName = hospitalName,
            Days = days,
            MinReliableCalls = MinReliableCalls,
            // Hoc may truoc, cong thuc tay sau
            Estimators = samples
                .GroupBy(s => s.Estimator)
                .OrderBy(g => g.Key == HeuristicName ? 1 : 0)
                .Select(g => Evaluate(g.Key, g.ToList()))
                .ToList()
        });
    }

    // =================================================================
    private sealed record Sample(string Estimator, double P, CallResponseStatus Status)
    {
        // CancelledByDonor van la "da nhan loi": mo hinh du doan kha nang
        // nguoi do noi "co", viec huy sau do la chuyen khac.
        public bool Accepted => Status is CallResponseStatus.Accepted
                                    or CallResponseStatus.Donated
                                    or CallResponseStatus.NoShow
                                    or CallResponseStatus.CancelledByDonor
                                    or CallResponseStatus.RequestClosed;
    }

    private static string ReadEstimator(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("estimator", out var e)
                   && e.ValueKind == JsonValueKind.String
                   && !string.IsNullOrWhiteSpace(e.GetString())
                ? e.GetString()!
                : HeuristicName;
        }
        catch (JsonException)
        {
            return HeuristicName;
        }
    }

    private static EstimatorPerformanceDto Evaluate(string estimator, List<Sample> s)
    {
        int n = s.Count;
        int pos = s.Count(x => x.Accepted);
        double meanP = s.Average(x => x.P);
        double actual = (double)pos / n;

        double brier = s.Average(x => Math.Pow(x.P - (x.Accepted ? 1 : 0), 2));

        // --- Bang hieu chinh theo khoang + ECE ---
        var bins = new List<CalibrationBinDto>();
        double ece = 0;
        for (int i = 0; i < BinEdges.Length - 1; i++)
        {
            double lo = BinEdges[i], hi = BinEdges[i + 1];
            bool last = i == BinEdges.Length - 2;
            var inBin = s.Where(x => x.P >= lo && (last ? x.P <= hi : x.P < hi)).ToList();

            double? binMean = inBin.Count == 0 ? null : inBin.Average(x => x.P);
            double? binActual = inBin.Count == 0 ? null : (double)inBin.Count(x => x.Accepted) / inBin.Count;

            if (inBin.Count > 0)
                ece += (double)inBin.Count / n * Math.Abs(binMean!.Value - binActual!.Value);

            bins.Add(new CalibrationBinDto
            {
                Label = $"{lo * 100:0}-{hi * 100:0}%",
                From = lo,
                To = hi,
                Count = inBin.Count,
                MeanPredicted = binMean,
                ActualRate = binActual
            });
        }

        // --- Ty le den that trong so nguoi nhan loi da co ket qua cuoi ---
        int donated = s.Count(x => x.Status == CallResponseStatus.Donated);
        int noShow = s.Count(x => x.Status == CallResponseStatus.NoShow);
        double? arrival = donated + noShow == 0 ? null : (double)donated / (donated + noShow);

        return new EstimatorPerformanceDto
        {
            Estimator = estimator,
            CallCount = n,
            AcceptedCount = pos,
            MeanPredicted = meanP,
            ActualRate = actual,
            Ratio = actual > 0 ? meanP / actual : null,
            Brier = brier,
            Ece = ece,
            Auc = Auc(s),
            ArrivalRate = arrival,
            Bins = bins
        };
    }

    /// <summary>
    /// AUC theo Mann-Whitney: xep hang xac suat (hang bang nhau lay hang
    /// trung binh), cong hang cua cac mau duong.
    /// </summary>
    private static double? Auc(List<Sample> s)
    {
        int pos = s.Count(x => x.Accepted);
        int neg = s.Count - pos;
        if (pos == 0 || neg == 0) return null;

        var sorted = s.OrderBy(x => x.P).ToList();
        var ranks = new double[sorted.Count];

        int i = 0;
        while (i < sorted.Count)
        {
            int j = i;
            while (j + 1 < sorted.Count && sorted[j + 1].P == sorted[i].P) j++;
            double avg = (i + j) / 2.0 + 1;  // hang bat dau tu 1
            for (int k = i; k <= j; k++) ranks[k] = avg;
            i = j + 1;
        }

        double sumPos = 0;
        for (int k = 0; k < sorted.Count; k++)
            if (sorted[k].Accepted) sumPos += ranks[k];

        return (sumPos - pos * (pos + 1) / 2.0) / ((double)pos * neg);
    }
}