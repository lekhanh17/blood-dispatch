using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// DICH VU DIEU PHOI - cau noi giua co so du lieu va bo giai CP-SAT.
//
// Day la noi DUY NHAT trong luong that goi den DispatchSolver.
// Controller chi nhan HTTP roi uy quyen xuong day; bo giai khong biet
// gi ve EF Core. Nho tach lop nhu vay ma bo mo phong va API dung chung
// duoc mot bo thuat toan.
//
// Luong xu ly:
//   Buoc 0  Kiem tra ton kho. Du mau thi khong goi ai ca.
//   Buoc 1  Leo thang dan: dung nhom mau -> nhom tuong thich -> noi rong
//           ban kinh. Dung lai o bac dau tien giai duoc.
//   Buoc 2  Ghi CallRound + Calls + DecisionLog trong MOT giao dich.
//   Buoc 3  Day thong bao cho nhung nguoi duoc chon - chay NEN, khong
//           bat ung dung cho (xem QueueNotifications).
//
// Rang buoc cung C1-C4 KHONG BAO GIO duoc noi long qua cac bac leo thang.
// Leo thang chi mo rong pham vi tim kiem, khong ha chuan an toan y te.
// =====================================================================

public sealed class DispatchService
{
    // Moi yeu cau mau mot khoa: xem RespondAsync (nhieu nguoi dong y cung luc).
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> AcceptLocks = new();

    private readonly AppDbContext _db;
    private readonly DispatchSolver _solver;
    private readonly SolverTuning _tuning;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DispatchService> _logger;
    private readonly ITravelTimeProvider _travel;

    /// <summary>So phut mot loi goi con hieu luc truoc khi coi nhu khong phan hoi.</summary>
    private const int CallExpiryMinutes = 45;

    /// <summary>Gia tri luu vao co so du lieu khi nguoi hien chua tung hien mau.</summary>
    private const int NeverDonatedWeeks = -1;

    /// <summary>
    /// Thang leo thang. Moi bac mo rong pham vi tim kiem mot chut.
    /// Dung lai ngay o bac dau tien cho ket qua kha thi.
    /// </summary>
    private static readonly (int Level, double RadiusMeters, bool SameGroupOnly, string Text)[] Ladder =
    {
        (1, 10_000, true,  "Cung nhom mau, ban kinh 10 km"),
        (2, 10_000, false, "Cac nhom mau tuong thich, ban kinh 10 km"),
        (3, 25_000, false, "Cac nhom mau tuong thich, ban kinh 25 km"),
        (4, 50_000, false, "Cac nhom mau tuong thich, ban kinh 50 km")
    };

    private const double MaxRadiusMeters = 50_000;

    // Gui thong bao chay nen nen can tao scope rieng: AppDbContext cua
    // request se bi huy ngay khi tra ket qua cho ung dung.
    public DispatchService(
        AppDbContext db,
        DispatchSolver solver,
        SolverTuning tuning,
        IServiceScopeFactory scopeFactory,
        ILogger<DispatchService> logger,
        ITravelTimeProvider? travel = null)
    {
        _db = db;
        _solver = solver;
        _tuning = tuning;
        _scopeFactory = scopeFactory;
        _logger = logger;
        // Khong truyen (test cu) = cong thuc duong chim bay nhu truoc muc 6.6.
        _travel = travel ?? StraightLineTravelTimeProvider.Instance;
    }

    // -----------------------------------------------------------------
    public Task<DispatchResponseDto> DispatchAsync(Guid requestId, CancellationToken ct = default)
        => DispatchCoreAsync(requestId, writeAttempt: 0, ct);

    /// <param name="writeAttempt">
    /// 0 = lan dau. 1 = lan thu lai sau khi ghi that bai vi trung chi muc
    /// UX_Calls_Donor_Live (benh vien khac vua goi cung nguoi trong luc bo
    /// giai dang chay). Chi thu lai mot lan.
    /// </param>
    private async Task<DispatchResponseDto> DispatchCoreAsync(
        Guid requestId, int writeAttempt, CancellationToken ct)
    {
        var now = DateTimeOffset.Now;

        // Do thoi gian tung chang de biet cham o dau khi ung dung bao timeout
        var sw = Stopwatch.StartNew();

        var request = await _db.BloodRequests
            .Include(r => r.Hospital)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct)
            ?? throw new KeyNotFoundException($"Khong tim thay yeu cau {requestId}");

        if (request.Status != RequestStatus.Open)
            return new DispatchResponseDto
            {
                IsFeasible = false,
                Message = $"Yeu cau da o trang thai {request.Status}, khong the dieu phoi tiep."
            };

        // Nguoi da nhan loi va dang tren duong den duoc tinh nhu se co mau,
        // de dot goi tiep theo khong goi thua nguoi. Ai khong den thi dieu
        // phoi vien danh dau "Khong den", so con thieu se tang tro lai.
        int onTheWay = await CountOnTheWayAsync(requestId, ct);
        int remaining = request.UnitsNeeded - request.UnitsFulfilled - onTheWay;
        if (remaining <= 0)
            return new DispatchResponseDto
            {
                IsFeasible = true,
                Message = onTheWay > 0
                    ? $"Da co {onTheWay} nguoi nhan loi dang den, du so don vi con thieu. "
                    + "Hay xac nhan Da hien hoac danh dau Khong den truoc khi goi them."
                    : "Yeu cau da duoc dap ung du."
            };

        // -------------------------------------------------------------
        // BUOC 0 - ton kho tai cho. Lay TRUOC tu kho, chi goi nguoi hien
        // cho phan con thieu.
        //
        // Ban cu: kho du thi lay het, kho thieu thi BO QUA kho va goi nguoi
        // cho toan bo so don vi. Vi du kho con 5, can 10 -> goi 21 nguoi cho
        // 10 don vi trong khi chi can goi cho 5. Lam phien gap doi khong can thiet.
        //
        // Mau trong kho duoc giao ngay cho benh nhan nay, ke ca khi sau do
        // khong goi du nguoi hien: phan da lay van dung duoc, phan thieu
        // chuyen sang dieu phoi lien vien nhu binh thuong.
        // -------------------------------------------------------------
        // Muc 6.4: chi lay DUNG che pham va nhom, bo lo qua han, lo het han
        // som lay truoc (FEFO); moi lo lay ra ghi mot dong so cai.
        int fromStock = await InventoryStore.TakeAsync(
            _db, request.HospitalId, request.BloodGroup, request.RhFactor, request.Component,
            remaining, DateOnly.FromDateTime(now.Date), now, request.Id, userId: null, ct);

        if (fromStock > 0)
        {
            request.UnitsFulfilled += fromStock;
            remaining -= fromStock;

            // Chi dong yeu cau khi mau DA CO THAT du so can. Neu con nguoi
            // dang tren duong den thi de mo, cho dieu phoi vien xac nhan.
            if (request.UnitsFulfilled >= request.UnitsNeeded)
            {
                request.Status = RequestStatus.Fulfilled;
                request.ClosedAt = now;
            }

            // Kho bu du phan con thieu: huy cac loi goi cu con dang cho de
            // khong ai den thua. Ghi kho va huy loi goi trong MOT giao dich.
            try
            {
                await using var tx = await _db.Database.BeginTransactionAsync(ct);
                await _db.SaveChangesAsync(ct);

                if (remaining <= 0)
                    await ExpireOtherPendingAsync(request.Id, Guid.Empty, ct);

                await tx.CommitAsync(ct);
            }
            catch (DbUpdateException e) when (IsWriteConflict(e))
            {
                // Muc 6.4: UnitsAvailable la concurrency token - lan dieu phoi
                // khac (hoac dieu phoi vien sua kho) vua lay cung lo. Doc lai
                // kho va thu mot lan nua; van trung thi bao bam lai.
                _db.ChangeTracker.Clear();
                if (writeAttempt == 0)
                    return await DispatchCoreAsync(requestId, writeAttempt: 1, ct);

                return new DispatchResponseDto
                {
                    IsFeasible = false,
                    Message = "Kho vua thay doi trong luc dieu phoi. Hay bam dieu phoi lai sau it giay."
                };
            }

            _logger.LogInformation(
                "Yeu cau {RequestId}: lay {Units} don vi tu kho, con thieu {Remaining}",
                requestId, fromStock, remaining);
        }

        // Ghi chu ve kho, ghep vao thong bao tra ve cho dieu phoi vien
        string stockNote = fromStock > 0
            ? $"Da lay {fromStock} don vi tu kho benh vien. "
            : string.Empty;

        if (remaining <= 0)
        {
            return new DispatchResponseDto
            {
                ServedFromInventory = true,
                IsFeasible = true,
                EscalationLevel = 0,
                EscalationText = "Ton kho tai cho",
                Message = onTheWay > 0
                    ? stockNote + $"Cung voi {onTheWay} nguoi dang den la du. Khong can goi them nguoi hien."
                    : stockNote + "Kho du mau. Khong can goi nguoi hien."
            };
        }

        // -------------------------------------------------------------
        // Nap mot lan toan bo ung vien trong ban kinh lon nhat, sau do
        // loc trong bo nho theo tung bac. Tranh truy van khong gian lap lai.
        // -------------------------------------------------------------
        var hospitalLocation = request.Hospital.Location;

        var donorRows = await _db.Donors
            .Where(d => d.Location.Distance(hospitalLocation) <= MaxRadiusMeters)
            .Select(d => new
            {
                d.Id,
                d.BloodGroup,
                d.RhFactor,
                d.DateOfBirth,
                d.WeightKg,
                d.Gender,
                d.IsAvailable,
                d.HealthEligible,
                d.DeferredUntil,
                d.LastDonationDate,
                d.LastDonationComponent,
                // Tinh nang B: nhom mau da duoc benh vien xet nghiem xac minh
                GroupVerified = d.BloodGroupVerifiedAt != null,
                Meters = d.Location.Distance(hospitalLocation),
                // Lay nguyen doi tuong Point roi doc X / Y trong bo nho.
                // Voi kieu geography cua SQL Server: X la KINH do, Y la VI do.
                Point = d.Location
            })
            .ToListAsync(ct);

        // Nhung nguoi da duoc goi o cac dot truoc cua CHINH yeu cau nay
        var alreadyCalled = await _db.Calls
            .Where(c => c.CallRound.BloodRequestId == requestId)
            .Select(c => c.DonorId)
            .ToListAsync(ct);
        var calledSet = alreadyCalled.ToHashSet();

        // Nguoi dang "ban" o ca KHAC (muc 6.1): da nhan loi va dang den
        // (Accepted, o bat ky yeu cau nao), hoac dang co loi goi cho tra loi
        // con han o mot yeu cau con mo. Truoc day chi loai nguoi da goi cho
        // CHINH yeu cau nay, nen hai benh vien co the cung goi mot nguoi.
        //
        // Pending da het han / thuoc yeu cau da dong KHONG tinh la ban: neu
        // duoc chon, loi goi cu do duoc dong ngay truoc khi ghi (BUOC 2).
        var busySet = (await _db.Calls
                .Where(c => c.CallRound.BloodRequestId != requestId
                         && (c.ResponseStatus == CallResponseStatus.Accepted
                             || (c.ResponseStatus == CallResponseStatus.Pending
                                 && c.ExpiresAt > now
                                 && c.CallRound.BloodRequest.Status == RequestStatus.Open)))
                .Select(c => c.DonorId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        // Tinh nang C: nguoi da duoc benh vien nhan lich hien (chua toi / dang
        // trong khung gio) cung la "ban" - goi ho di ca khac thi lich hen hong,
        // va hien xong ho vao gian cach 84 ngay.
        busySet.UnionWith(await _db.DonationOffers
            .Where(o => o.Status == OfferStatus.Accepted && o.WindowEnd > now)
            .Select(o => o.DonorId)
            .Distinct()
            .ToListAsync(ct));

        // So nguoi PHU HOP nhom mau bi loai vi dang ban - hien cho dieu phoi
        // vien biet vi sao it ung vien (khong dem nguoi khac nhom: ho von
        // khong duoc goi cho ca nay).
        int busyCompatible = donorRows.Count(d =>
            !calledSet.Contains(d.Id) && busySet.Contains(d.Id)
            && BloodComponents.CanReceive(request.Component, request.BloodGroup, request.RhFactor, d.BloodGroup, d.RhFactor));

        // So loi goi moi nguoi da nhan trong 30 ngay qua - phuc vu rang buoc C5
        var since = now.AddDays(-30);
        var recentCounts = await _db.Calls
            .Where(c => c.SentAt >= since)
            .GroupBy(c => c.DonorId)
            .Select(g => new { DonorId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DonorId, x => x.Count, ct);

        // Lich su phan hoi cua tung ung vien - dau vao cua mo hinh hoc may
        // (cong thuc tay khong dung toi). Tinh trong mot nam gan nhat.
        var histories = await LoadHistoriesAsync(now, ct);

        long loadMs = sw.ElapsedMilliseconds;

        // Ghi ngay sau khi nap, de du buoc sau co loi van biet phan nap mat bao lau
        _logger.LogInformation(
            "Yeu cau {RequestId}: nap du lieu mat {LoadMs} ms ({Donors} nguoi hien trong 50 km, {Histories} nguoi co lich su loi goi)",
            requestId, loadMs, donorRows.Count, histories.Count);

        var today = DateOnly.FromDateTime(now.Date);

        // Toa do tra ve cho ung dung ve ban do. Giu rieng o day thay vi
        // nhet vao DonorCandidate, vi bo giai khong can biet toa do -
        // no chi lam viec voi khoang cach va thoi gian di chuyen.
        var coordinates = donorRows.ToDictionary(
            d => d.Id,
            d => (Lat: d.Point.Y, Lng: d.Point.X));

        // Tinh nang B: de man De xuat goi danh dau nguoi da xac minh nhom mau.
        var verifiedSet = donorRows.Where(d => d.GroupVerified).Select(d => d.Id).ToHashSet();

        var openRows = donorRows
            .Where(d => !calledSet.Contains(d.Id) && !busySet.Contains(d.Id))
            .ToList();

        // Muc 6.6: thoi gian di chuyen tu benh vien toi tung ung vien. Chi
        // hoi duong that cho nguoi CO THE duoc chon (dung nhom / che pham,
        // dang san sang, du suc khoe) - nguoi chac chan bi loai khong dang
        // ton mot o trong bang OSRM.
        var legs = openRows
            .Select(d => new TravelLeg(
                    d.Id,
                    new GeoPoint(d.Point.Y, d.Point.X),
                    d.Meters,
                    Route: d.IsAvailable
                           && d.HealthEligible
                           && !(d.DeferredUntil is { } u && u > now)
                           && BloodComponents.CanReceive(request.Component, request.BloodGroup,
                                  request.RhFactor, d.BloodGroup, d.RhFactor)))
            .ToList();
        long travelStart = sw.ElapsedMilliseconds;
        var travel = await _travel.EstimateAsync(
            new GeoPoint(hospitalLocation.Y, hospitalLocation.X), legs, now, ct);
        long travelMs = sw.ElapsedMilliseconds - travelStart;

        var allCandidates = openRows
            .Select(d => new
            {
                d.Meters,
                Candidate = new DonorCandidate
                {
                    DonorId = d.Id,
                    DisplayName = MaskName(d.Id),
                    BloodGroup = d.BloodGroup,
                    RhFactor = d.RhFactor,
                    DistanceMeters = d.Meters,
                    TravelTimeMinutes = travel.Minutes[d.Id],
                    WeeksSinceLastDonation = WeeksSince(d.LastDonationDate, today),
                    RecentCallCount = recentCounts.GetValueOrDefault(d.Id, 0),
                    IsAvailable = d.IsAvailable,
                    // Dang tam hoan theo tu khai suc khoe -> coi nhu chua du
                    // dieu kien suc khoe (rang buoc C4), bo giai tu loai.
                    HealthEligible = d.HealthEligible
                                  && !(d.DeferredUntil is { } until && until > now),
                    Age = CalculateAge(d.DateOfBirth, today),
                    WeightKg = d.WeightKg,
                    Gender = d.Gender,
                    History = histories.GetValueOrDefault(d.Id),
                    // Muc 6.9: 1,0 khi chua bat Dispatch:ScreeningPass.
                    ScreeningPassProbability =
                        _tuning.ScreeningPassFor(WeeksSince(d.LastDonationDate, today)),
                    // Muc 6.4: gian cach tinh theo loai da hien lan gan nhat.
                    LastDonationComponent = d.LastDonationComponent,
                    // Tinh nang B: 1,0 khi chua bat Dispatch:GroupVerification.
                    BloodGroupConfidence = _tuning.GroupConfidenceFor(d.GroupVerified)
                }
            })
            .ToList();

        var solverInput = new BloodRequestInput
        {
            RequestId = request.Id,
            HospitalName = request.Hospital.Name,
            BloodGroup = request.BloodGroup,
            RhFactor = request.RhFactor,
            UnitsNeeded = remaining,
            Deadline = request.Deadline,
            Priority = request.Priority,
            Component = request.Component
        };

        // -------------------------------------------------------------
        // BUOC 1 - leo thang cho den khi giai duoc
        // -------------------------------------------------------------
        DispatchResult? result = null;
        int usedLevel = 0;
        string usedText = string.Empty;
        double usedRadius = 0;

        foreach (var (level, radius, sameGroupOnly, text) in Ladder)
        {
            // Bac 1 chi co nghia khi benh nhan khong phai AB duong,
            // vi AB duong nhan duoc tat ca nen "cung nhom" khong thu hep gi.
            var pool = allCandidates
                .Where(c => c.Meters <= radius)
                .Select(c => c.Candidate)
                .ToList();

            if (pool.Count == 0) continue;

            // Hieu chinh alpha / trong so quy hiem theo cach uoc luong xac suat
            // (xem SolverTuning). Cong thuc tay: khong doi gi.
            var options = _tuning.Apply(SolverOptions.ForPriority(request.Priority, sameGroupOnly));
            var attempt = _solver.Solve(solverInput, pool, options, now);

            _logger.LogInformation(
                "Yeu cau {RequestId} bac {Level}: {Pool} ung vien, {Eligible} hop le, {Status}, giai {SolverMs} ms",
                requestId, level, attempt.CandidatePoolSize, attempt.EligibleCount, attempt.SolverStatus,
                attempt.SolverDurationMs);

            result = attempt;
            usedLevel = level;
            usedText = text;
            usedRadius = radius;

            if (attempt.IsFeasible) break;
        }

        long solveMs = sw.ElapsedMilliseconds - loadMs - travelMs;

        if (result is null)
            return new DispatchResponseDto
            {
                IsFeasible = false,
                EscalationLevel = Ladder[^1].Level,
                EscalationText = "Da mo rong toi da",
                Message = stockNote + (busyCompatible > 0
                    ? $"Khong con nguoi hien nao trong ban kinh 50 km: {busyCompatible} nguoi phu hop dang co loi goi o ca khac hoac da hen hien mau."
                    : "Khong co nguoi hien nao trong ban kinh 50 km."),
                ExclusionBreakdown = WithBusy(new List<ExclusionDto>(), busyCompatible),
                InventoryHints = await FindInventoryElsewhereAsync(request, ct)
            };

        // -------------------------------------------------------------
        // Khong kha thi o moi bac - he thong phai biet noi khong.
        // -------------------------------------------------------------
        // Tu day tro di la buoc GHI. Khong dung token huy cua request nua:
        // bo giai da chay xong, neu ung dung vua het thoi gian cho thi van ghi
        // tron ven ket qua. Dieu phoi vien mo lai man chi tiet yeu cau se thay
        // dot goi, thay vi mat trang ca ket qua lan thong bao.
        var write = CancellationToken.None;

        if (!result.IsFeasible)
        {
            request.EscalationLevel = usedLevel;
            try
            {
                await _db.SaveChangesAsync(write);
            }
            catch (DbUpdateException e) when (IsWriteConflict(e))
            {
                // Co nguoi vua xac nhan Da hien trong luc giai: so don vi thieu
                // da khac, giai lai mot lan. Van trung thi chi bo qua viec luu bac.
                _db.ChangeTracker.Clear();
                if (writeAttempt == 0)
                    return await DispatchCoreAsync(requestId, writeAttempt: 1, ct);
            }

            _logger.LogInformation(
                "Yeu cau {RequestId}: khong kha thi sau {TotalMs} ms (nap du lieu {LoadMs} ms, thoi gian di chuyen {TravelMs} ms, giai {SolveMs} ms)",
                requestId, sw.ElapsedMilliseconds, loadMs, travelMs, solveMs);

            return new DispatchResponseDto
            {
                IsFeasible = false,
                EscalationLevel = usedLevel,
                EscalationText = usedText,
                SolverStatus = result.SolverStatus,
                SolverDurationMs = result.SolverDurationMs,
                CandidatePoolSize = result.CandidatePoolSize,
                EligibleCount = result.EligibleCount,
                ExpectedUnits = result.ExpectedUnits,
                RequiredExpectedUnits = result.RequiredExpectedUnits,
                ExclusionBreakdown = WithBusy(BuildBreakdown(result.ExclusionBreakdown), busyCompatible),
                InventoryHints = await FindInventoryElsewhereAsync(request, ct),
                // Khong ai duoc chon: noi nguon thoi gian cua nhung nguoi da xet.
                TravelTimeSource = travel.SourceFor(legs.Where(l => l.Route).Select(l => l.Id)),
                RushHourFactor = travel.RushFactor,
                Message = stockNote + "Khong du nguoi hien dap ung duoc yeu cau nay. "
                        + "Can chuyen sang dieu phoi lien vien."
            };
        }

        // -------------------------------------------------------------
        // BUOC 2 - ghi xuong co so du lieu trong MOT giao dich.
        //
        // Neu ghi Calls thanh cong ma DecisionLog that bai thi he thong
        // da lam phien nguoi ta ma khong luu duoc ly do. Trong y te day
        // la loi nghiem trong, nen hai thao tac phai cung song cung chet.
        // -------------------------------------------------------------
        int nextRound = await _db.CallRounds
            .Where(r => r.BloodRequestId == requestId)
            .CountAsync(write) + 1;

        var callRound = new CallRound
        {
            Id = Guid.NewGuid(),
            BloodRequestId = requestId,
            RoundNumber = nextRound,
            EscalationLevel = usedLevel,
            CandidateCount = result.EligibleCount,
            SolverDurationMs = result.SolverDurationMs,
            CreatedAt = now
        };

        var calls = result.Selected.Select(s => new Call
        {
            Id = Guid.NewGuid(),
            CallRoundId = callRound.Id,
            DonorId = s.Donor.DonorId,
            SentAt = now,
            ExpiresAt = now.AddMinutes(CallExpiryMinutes),
            Channel = NotificationChannel.Fcm,
            Score = (decimal)s.Cost,
            PredictedProbability = (decimal)s.Probability,
            TravelTimeMinutes = s.Donor.TravelTimeMinutes,
            DistanceMeters = s.Donor.DistanceMeters,
            WeeksSinceLastDonation = s.Donor.WeeksSinceLastDonation == int.MaxValue
                ? NeverDonatedWeeks
                : s.Donor.WeeksSinceLastDonation,
            RecentCallCount = s.Donor.RecentCallCount,
            ResponseStatus = CallResponseStatus.Pending
        }).ToList();

        var decisionLog = new DecisionLog
        {
            Id = Guid.NewGuid(),
            CallRoundId = callRound.Id,
            CreatedAt = now,
            PayloadJson = BuildDecisionPayload(result, usedLevel, usedText, remaining,
                _solver.EstimatorName, _tuning)
        };

        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync(write);

            // Nguoi sap goi co the con mot loi goi Pending da het han (hoac
            // cua yeu cau da dong) ma tac vu nen chua kip quet - no van mang
            // ResponseStatus = 1 nen chi muc UX_Calls_Donor_Live se chan loi
            // goi moi. Dong cac loi goi cu do truoc, trong CUNG giao dich, va
            // luu rieng mot lan de cau UPDATE chay truoc cau INSERT.
            var selectedDonorIds = calls.Select(c => c.DonorId).ToList();
            var stalePending = await _db.Calls
                .Where(c => selectedDonorIds.Contains(c.DonorId)
                         && c.ResponseStatus == CallResponseStatus.Pending
                         && (c.ExpiresAt <= now
                             || c.CallRound.BloodRequest.Status != RequestStatus.Open))
                .ToListAsync(write);

            if (stalePending.Count > 0)
            {
                foreach (var old in stalePending)
                    old.ResponseStatus = CallResponseStatus.Expired;
                await _db.SaveChangesAsync(write);
            }

            _db.CallRounds.Add(callRound);
            _db.Calls.AddRange(calls);
            _db.DecisionLogs.Add(decisionLog);

            request.EscalationLevel = usedLevel;

            await _db.SaveChangesAsync(write);
            await tx.CommitAsync(write);
        }
        catch (DbUpdateException e) when (IsWriteConflict(e))
        {
            // Giao dich da quay lui (tx bi huy khi thoat khoi khoi try).
            // Nguyen nhan thuong gap: benh vien khac vua goi mot trong nhung
            // nguoi nay (trung chi muc UX_Calls_Donor_Live), hoac nguoi hien
            // vua tra loi loi goi cu dung luc dong no (concurrency token).
            // Bo cac doi tuong dang theo doi roi giai lai tu dau MOT lan: lan
            // nay tap "dang ban" da thay loi goi cua benh vien kia.
            _db.ChangeTracker.Clear();

            if (writeAttempt == 0)
            {
                _logger.LogWarning(e,
                    "Yeu cau {RequestId}: ghi dot goi that bai do xung dot, giai lai mot lan", requestId);
                return await DispatchCoreAsync(requestId, writeAttempt: 1, ct);
            }

            _logger.LogError(e, "Yeu cau {RequestId}: ghi dot goi that bai lan thu hai", requestId);
            return new DispatchResponseDto
            {
                IsFeasible = false,
                EscalationLevel = usedLevel,
                EscalationText = usedText,
                Message = "Mot so nguoi hien vua duoc benh vien khac goi cung luc. "
                        + "Hay bam dieu phoi lai sau it giay."
            };
        }

        _logger.LogInformation(
            "Yeu cau {RequestId}: dieu phoi xong sau {TotalMs} ms (nap du lieu {LoadMs} ms, thoi gian di chuyen {TravelMs} ms, giai {SolveMs} ms, ghi CSDL {SaveMs} ms), goi {Count} nguoi",
            requestId, sw.ElapsedMilliseconds, loadMs, travelMs, solveMs,
            sw.ElapsedMilliseconds - loadMs - travelMs - solveMs, calls.Count);

        // -------------------------------------------------------------
        // BUOC 3 - day thong bao. Nam NGOAI giao dich: thong bao that bai
        // khong duoc phep lam quay lui du lieu da ghi.
        //
        // Chay NEN thay vi await: gui Firebase cho vai chuc thiet bi co the
        // mat nhieu giay, cong voi thoi gian giai de vuot 30 giay cho cua
        // ung dung. Ngoai ra, neu ung dung da bo cuoc (timeout) thi token huy
        // cua request se huy luon viec gui - nguoi hien khong nhan duoc gi du
        // loi goi da ghi. Chay nen voi CancellationToken.None tranh ca hai.
        // -------------------------------------------------------------
        QueueNotifications(request.Id, calls.Select(c => c.Id).ToList());

        var callByDonor = calls.ToDictionary(c => c.DonorId, c => c.Id);

        return new DispatchResponseDto
        {
            IsFeasible = true,
            EscalationLevel = usedLevel,
            EscalationText = usedText,
            CallRoundId = callRound.Id,
            RoundNumber = nextRound,
            HospitalLatitude = hospitalLocation.Y,
            HospitalLongitude = hospitalLocation.X,
            SearchRadiusMeters = usedRadius,
            SolverStatus = result.SolverStatus,
            SolverDurationMs = result.SolverDurationMs,
            CandidatePoolSize = result.CandidatePoolSize,
            EligibleCount = result.EligibleCount,
            SelectedCount = result.Selected.Count,
            ExpectedUnits = Math.Round(result.ExpectedUnits, 2),
            RequiredExpectedUnits = Math.Round(result.RequiredExpectedUnits, 2),
            TotalCost = Math.Round(result.TotalCost, 2),
            TravelTimeSource = travel.SourceFor(result.Selected.Select(x => x.Donor.DonorId)),
            RushHourFactor = travel.RushFactor,
            Message = fromStock > 0
                ? stockNote + $"Goi nguoi hien cho {remaining} don vi con thieu."
                : null,
            Selected = result.Selected.Select(s => new SelectedDonorDto
            {
                DonorId = s.Donor.DonorId,
                CallId = callByDonor[s.Donor.DonorId],
                DisplayName = s.Donor.DisplayName,
                BloodGroupText = FormatGroup(s.Donor.BloodGroup, s.Donor.RhFactor),
                BloodGroupVerified = verifiedSet.Contains(s.Donor.DonorId),
                DistanceKm = Math.Round(s.Donor.DistanceMeters / 1000.0, 2),
                TravelTimeMinutes = s.Donor.TravelTimeMinutes,
                PredictedProbability = Math.Round(s.Probability, 3),
                Cost = Math.Round(s.Cost, 3),
                Latitude = coordinates[s.Donor.DonorId].Lat,
                Longitude = coordinates[s.Donor.DonorId].Lng,
                Reason = s.Explain()
            }).ToList()
        };
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Gui thong bao cho cac loi goi vua ghi, chay nen trong scope rieng.
    /// Nap lai yeu cau va loi goi tu CSDL vi DbContext cua request se bi
    /// huy truoc khi viec gui xong. Loi chi ghi log, khong nem ra ngoai.
    /// Gioi han: may chu tat dung luc dang gui thi phan chua gui bi mat -
    /// nguoi hien van thay loi goi nho the "Loi goi" tu tai lai moi 30 giay.
    /// </summary>
    private void QueueNotifications(Guid requestId, IReadOnlyList<Guid> callIds)
    {
        if (callIds.Count == 0) return;

        RunInBackground(requestId, async (db, notifier, request) =>
        {
            var calls = await db.Calls
                .Where(c => callIds.Contains(c.Id))
                .ToListAsync();

            var sw = Stopwatch.StartNew();
            await notifier.SendCallsAsync(request, calls, CancellationToken.None);

            _logger.LogInformation(
                "Yeu cau {RequestId}: gui thong bao cho {Count} loi goi mat {Ms} ms",
                requestId, calls.Count, sw.ElapsedMilliseconds);
        });
    }

    /// <summary>
    /// Bao dieu phoi vien cua benh vien (vd. nguoi hien vua huy), chay nen
    /// cung cach voi QueueNotifications: Firebase cham hay loi khong lam
    /// cham / hong thao tac cua nguoi dung, va ung dung bo cuoc giua chung
    /// cung khong huy viec bao.
    /// </summary>
    private void QueueDispatcherNotice(Guid requestId, string title, string body)
        => RunInBackground(requestId, (_, notifier, request) =>
            notifier.NotifyDispatchersAsync(request, title, body, CancellationToken.None));

    /// <summary>
    /// Viec nen dang chay cua dich vu nay (moi request mot DispatchService).
    /// Luong that khong cho; kiem thu cho de kiem tra "da gui gi".
    /// </summary>
    public Task BackgroundWork { get; private set; } = Task.CompletedTask;

    private void RunInBackground(
        Guid requestId, Func<AppDbContext, INotificationSender, BloodRequest, Task> work)
    {
        var job = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var notifier = scope.ServiceProvider.GetRequiredService<INotificationSender>();

                var request = await db.BloodRequests
                    .Include(r => r.Hospital)
                    .FirstAsync(r => r.Id == requestId);

                await work(db, notifier, request);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Khong gui duoc thong bao nen cho yeu cau {RequestId}", requestId);
            }
        });

        BackgroundWork = BackgroundWork.IsCompleted ? job : Task.WhenAll(BackgroundWork, job);
    }

    // -----------------------------------------------------------------
    // Nguoi hien phan hoi mot loi goi.
    //
    // DONG Y CHUA PHAI DA HIEN. Dong y chi la hua se den: nguoi do co the
    // khong den, hoac den noi kham khong dat. Vi vay o buoc nay:
    //   - KHONG cong don vi, KHONG tao Donation, KHONG khoa 84 ngay
    //   - Chi dem nguoi nay vao so "dang den" de dot goi sau khong goi
    //     thua nguoi
    // Mau chi duoc tinh khi dieu phoi vien bam "Da hien" tai benh vien
    // (ConfirmDonationAsync).
    // -----------------------------------------------------------------
    public async Task<BloodRequestDto> RespondAsync(
        Guid callId, bool accept, Guid? callerDonorId = null,
        IReadOnlyCollection<string>? healthYes = null, CancellationToken ct = default)
    {
        var now = DateTimeOffset.Now;

        var call = await _db.Calls
            .Include(c => c.CallRound).ThenInclude(r => r.BloodRequest).ThenInclude(b => b.Hospital)
            .FirstOrDefaultAsync(c => c.Id == callId, ct)
            ?? throw new KeyNotFoundException($"Khong tim thay loi goi {callId}");

        // Chong IDOR: chi chinh chu moi phan hoi duoc loi goi cua minh.
        // Tra ve "khong tim thay" chu khong phai "khong co quyen", de nguoi
        // la khong do duoc ma nao ton tai ma nao khong.
        if (callerDonorId is { } owner && call.DonorId != owner)
            throw new KeyNotFoundException($"Khong tim thay loi goi {callId}");

        if (call.ResponseStatus != CallResponseStatus.Pending)
            throw new InvalidOperationException("Loi goi nay da duoc phan hoi truoc do.");

        if (call.ExpiresAt < now)
        {
            call.ResponseStatus = CallResponseStatus.Expired;
            await SaveCallStatusAsync(ct);
            throw new InvalidOperationException("Loi goi nay da het han.");
        }

        var request = call.CallRound.BloodRequest;

        // Yeu cau da du mau hoac da dong trong luc nguoi hien con dang doc
        // loi goi. Khong ghi nhan dong y nua.
        if (request.Status != RequestStatus.Open)
        {
            call.ResponseStatus = CallResponseStatus.Expired;
            await SaveCallStatusAsync(ct);
            throw new InvalidOperationException(
                "Yeu cau nay da du mau hoac da dong. Cam on ban!");
        }

        if (!accept)
        {
            call.ResponseStatus = CallResponseStatus.Declined;
            call.RespondedAt = now;
            await SaveCallStatusAsync(ct);
            return await GetRequestAsync(request.Id, ct);
        }

        // -------------------------------------------------------------
        // Tu khai suc khoe (Thong tu 26/2013/TT-BYT, Dieu 4 va Dieu 5).
        // Khong dat -> khong cho den, tam hoan nguoi hien, khong tinh la
        // "tu choi" (khong phai hanh vi, mo hinh hoc may cung bo qua).
        // -------------------------------------------------------------
        var screening = HealthScreening.Evaluate(healthYes ?? Array.Empty<string>());
        if (!screening.Passed)
        {
            call.ResponseStatus = CallResponseStatus.HealthDeferred;
            call.RespondedAt = now;

            var donor = await _db.Donors.FirstAsync(d => d.Id == call.DonorId, ct);
            if (screening.DeferralDays is { } days)
            {
                var until = now.AddDays(days);
                if (donor.DeferredUntil is null || donor.DeferredUntil < until)
                    donor.DeferredUntil = until;
            }
            if (screening.TurnOffAvailability)
                donor.IsAvailable = false;
            donor.UpdatedAt = now;

            await SaveCallStatusAsync(ct);

            _logger.LogInformation(
                "Loi goi {CallId}: nguoi hien tu khai suc khoe khong dat, tam hoan {Days} ngay",
                callId, screening.DeferralDays);

            return await GetRequestAsync(request.Id, ct);
        }

        // Dem "da du nguoi chua" roi moi ghi la hai buoc: nhieu nguoi bam Dong y
        // cung luc se cung dem thay con thieu va cung duoc nhan, keo thua nguoi
        // den benh vien. Vi vay moi yeu cau chi xu ly mot luot dong y mot luc
        // (khoa trong mot may chu, giong CheckInService).
        var gate = AcceptLocks.GetOrAdd(request.Id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            // Trong luc cho luot, nguoi khac co the da lam du nguoi / dong yeu cau.
            await _db.Entry(call).ReloadAsync(ct);
            await _db.Entry(request).ReloadAsync(ct);
            if (call.ResponseStatus != CallResponseStatus.Pending || request.Status != RequestStatus.Open)
                throw new InvalidOperationException("Da co du nguoi nhan loi cho ca nay. Cam on ban!");

            // Nguoi hien vua hien theo duong khac (lich hen / tu den) sau khi loi
            // goi nay duoc gui: khong nhan nua, tranh den benh vien roi bi tu choi.
            if (await DonatedSinceAsync(call, ct))
            {
                call.ResponseStatus = CallResponseStatus.Expired;
                await SaveCallStatusAsync(ct);
                throw new InvalidOperationException("Ban vua hien mau xong nen chua the hien tiep. Cam on ban!");
            }

            // So don vi da "co nguoi lo": da hien that + dang tren duong den
            int onTheWay = await CountOnTheWayAsync(request.Id, ct);
            int covered = request.UnitsFulfilled + onTheWay;

            // Du nguoi nhan loi roi thi khong nhan them, tranh nhieu nguoi
            // cung den ma benh vien chi can mot vai don vi.
            if (covered >= request.UnitsNeeded)
            {
                call.ResponseStatus = CallResponseStatus.Expired;
                await SaveCallStatusAsync(ct);
                throw new InvalidOperationException(
                    "Da co du nguoi nhan loi cho ca nay. Cam on ban!");
            }

            call.ResponseStatus = CallResponseStatus.Accepted;
            call.RespondedAt = now;

            bool nowCovered = covered + 1 >= request.UnitsNeeded;

            // Ghi phan hoi va (neu da du nguoi) huy cac loi goi con cho trong
            // MOT giao dich. ExecuteUpdateAsync chay thang xuong database,
            // khong di qua SaveChangesAsync, nen phai boc chung giao dich.
            await using (var tx = await _db.Database.BeginTransactionAsync(ct))
            {
                await SaveCallStatusAsync(ct);

                if (nowCovered)
                    await ExpireOtherPendingAsync(request.Id, call.Id, ct);

                await tx.CommitAsync(ct);
            }
        }
        finally
        {
            gate.Release();
        }

        return await GetRequestAsync(request.Id, ct);
    }

    // -----------------------------------------------------------------
    // Dieu phoi vien xac nhan nguoi hien DA DEN VA DA HIEN tai benh vien.
    // Day moi la luc mau duoc tinh vao yeu cau.
    // -----------------------------------------------------------------
    public async Task<BloodRequestDto> ConfirmDonationAsync(
        Guid requestId, Guid callId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.Now;
        var (call, request) = await LoadAcceptedCallAsync(requestId, callId, ct);

        if (await DonatedSinceAsync(call, ct))
            throw new InvalidOperationException(
                "Nguoi hien nay da duoc ghi nhan hien mau sau khi nhan loi goi - khong ghi them lan nua.");

        call.ResponseStatus = CallResponseStatus.Donated;
        request.UnitsFulfilled++;

        _db.Donations.Add(new Donation
        {
            Id = Guid.NewGuid(),
            DonorId = call.DonorId,
            HospitalId = request.HospitalId,
            BloodRequestId = request.Id,
            DonatedAt = now,
            VolumeMl = 350,
            Component = request.Component
        });

        // Bat dau tinh khoang cach 84 ngay tu hom nay
        var donor = await _db.Donors.FirstAsync(d => d.Id == call.DonorId, ct);
        donor.LastDonationDate = DateOnly.FromDateTime(now.Date);
        // Muc 6.4: lan sau tinh gian cach theo che pham vua hien (TT26 Dieu 6).
        donor.LastDonationComponent = request.Component;
        donor.UpdatedAt = now;

        // Lich hen / dang ky con mo cua nguoi nay khong dung duoc nua (tinh nang C).
        var bookedElsewhere = await OfferService.CloseAfterDonationAsync(_db, donor, now, ct);

        bool justFulfilled = false;
        if (request.Status == RequestStatus.Open && request.UnitsFulfilled >= request.UnitsNeeded)
        {
            request.Status = RequestStatus.Fulfilled;
            request.ClosedAt = now;
            justFulfilled = true;
        }

        await using (var tx = await _db.Database.BeginTransactionAsync(ct))
        {
            await SaveCallStatusAsync(ct);

            // Du mau that su: khong ai can den nua
            if (justFulfilled)
                await ExpireOtherPendingAsync(request.Id, call.Id, ct);

            await tx.CommitAsync(ct);
        }

        // Benh vien dang giu cho cho nguoi nay: bao de khong ngoi doi.
        foreach (var o in bookedElsewhere)
        {
            string body = $"Nhóm {BloodTestService.Format(donor.BloodGroup, donor.RhFactor)}, "
                        + $"hẹn {o.ScheduledAt?.ToLocalTime():HH:mm dd/MM} - người hiến vừa hiến máu theo lời gọi khẩn.";
            RunInBackground(request.Id, (_, notifier, _) => notifier.NotifyHospitalAsync(
                o.HospitalId, "Lịch hẹn hiến máu đã đóng", body, OfferService.Data(o.Id), CancellationToken.None));
        }

        return await GetRequestAsync(request.Id, ct);
    }

    // -----------------------------------------------------------------
    // Nguoi da nhan loi nhung khong den (hoac den ma kham khong dat).
    // Yeu cau van mo, so don vi con thieu tang tro lai, nen dieu phoi
    // vien bam "Goi dot tiep theo" la thuat toan goi nguoi bu vao.
    // -----------------------------------------------------------------
    public async Task<BloodRequestDto> MarkNoShowAsync(
        Guid requestId, Guid callId, CancellationToken ct = default)
    {
        var (call, request) = await LoadAcceptedCallAsync(requestId, callId, ct);

        call.ResponseStatus = CallResponseStatus.NoShow;
        await SaveCallStatusAsync(ct);

        return await GetRequestAsync(request.Id, ct);
    }

    // -----------------------------------------------------------------
    // Nguoi hien da nhan loi nhung bao truoc la khong den duoc nua.
    //
    // Khac "Khong den" (NoShow) do dieu phoi vien danh dau sau khi het
    // gio: o day nguoi hien chu dong bao, nen dieu phoi vien biet ngay va
    // goi nguoi thay som. CountOnTheWayAsync chi dem Accepted, nen chuyen
    // sang CancelledByDonor la so don vi con thieu tu tang tro lai, bam
    // "Goi dot tiep theo" la thuat toan goi bu.
    //
    // Nguoi nay KHONG duoc goi lai cho chinh yeu cau nay (DispatchAsync da
    // loai moi nguoi tung duoc goi cho yeu cau), tranh vua huy xong lai
    // nhan dung loi goi do.
    // -----------------------------------------------------------------
    public async Task<BloodRequestDto> CancelByDonorAsync(
        Guid callId, Guid callerDonorId, string reasonCode, CancellationToken ct = default)
    {
        if (!CallCancelReasons.IsValid(reasonCode))
            throw new ArgumentException("Ly do huy khong hop le.", nameof(reasonCode));

        var now = DateTimeOffset.Now;

        var call = await _db.Calls
            .Include(c => c.CallRound).ThenInclude(r => r.BloodRequest).ThenInclude(b => b.Hospital)
            .FirstOrDefaultAsync(c => c.Id == callId, ct)
            ?? throw new KeyNotFoundException($"Khong tim thay loi goi {callId}");

        // Chong IDOR giong RespondAsync: loi goi cua nguoi khac thi tra ve
        // "khong tim thay", khong de lo ma nao ton tai.
        if (call.DonorId != callerDonorId)
            throw new KeyNotFoundException($"Khong tim thay loi goi {callId}");

        // Chi huy duoc khi DANG tren duong den. Da hien roi (Donated) thi
        // huy se lam sai so don vi; chua nhan loi (Pending) thi dung nut
        // Tu choi; da bi danh dau Khong den thi khong con gi de huy.
        if (call.ResponseStatus != CallResponseStatus.Accepted)
            throw new InvalidOperationException(
                "Chi huy duoc loi goi ban da nhan va dang tren duong den.");

        call.ResponseStatus = CallResponseStatus.CancelledByDonor;
        call.CancelledAt = now;
        call.CancelReason = CallCancelReasons.Normalize(reasonCode);
        await SaveCallStatusAsync(ct);

        var request = call.CallRound.BloodRequest;

        _logger.LogInformation(
            "Loi goi {CallId}: nguoi hien tu huy, ly do {Reason}", callId, call.CancelReason);

        // Bao dieu phoi vien cua benh vien. Nam SAU khi ghi: thong bao loi
        // khong duoc lam mat viec huy da ghi (cung nguyen tac voi BUOC 3).
        // Yeu cau da dong (du mau / qua han) thi khong can goi bu, khong bao.
        if (request.Status == RequestStatus.Open)
        {
            int onTheWay = await CountOnTheWayAsync(request.Id, ct);
            int stillNeeded = Math.Max(0, request.UnitsNeeded - request.UnitsFulfilled - onTheWay);

            QueueDispatcherNotice(
                request.Id,
                title: $"Người hiến đã hủy – {FormatGroup(request.BloodGroup, request.RhFactor)}",
                body: $"{MaskName(call.DonorId)} không đến được: "
                    + $"{CallCancelReasons.Describe(call.CancelReason)}. "
                    + (stillNeeded > 0
                        ? $"Còn thiếu {stillNeeded} đơn vị, chạm để gọi đợt tiếp theo."
                        : "Số người đang đến vẫn đủ."));
        }

        return await GetRequestAsync(request.Id, ct);
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Nap loi goi thuoc dung yeu cau, va phai dang o trang thai Accepted.
    /// Kiem tra ca requestId de khong ai dung ma loi goi cua yeu cau khac
    /// (co the thuoc benh vien khac) chen vao duong dan.
    /// </summary>
    private async Task<(Call Call, BloodRequest Request)> LoadAcceptedCallAsync(
        Guid requestId, Guid callId, CancellationToken ct)
    {
        var call = await _db.Calls
            .Include(c => c.CallRound).ThenInclude(r => r.BloodRequest)
            .FirstOrDefaultAsync(c => c.Id == callId
                                   && c.CallRound.BloodRequestId == requestId, ct)
            ?? throw new KeyNotFoundException($"Khong tim thay loi goi {callId}");

        if (call.ResponseStatus != CallResponseStatus.Accepted)
            throw new InvalidOperationException(
                "Chi xac nhan duoc loi goi dang o trang thai Da nhan loi.");

        return (call, call.CallRound.BloodRequest);
    }

    /// <summary>
    /// Luu thay doi trang thai loi goi. Cot ResponseStatus la concurrency
    /// token (AppDbContext): neu giua luc doc va luc ghi da co thao tac khac
    /// doi trang thai (vd. nguoi hien bam huy dung luc dieu phoi vien quet
    /// QR xac nhan Da hien), cau UPDATE khong khop dong nao va EF nem
    /// DbUpdateConcurrencyException. Doi thanh InvalidOperationException de
    /// controller tra 409 kem loi nhan ro rang, thay vi 500 hoac am tham ghi
    /// de len ket qua cua nguoi kia.
    /// </summary>
    /// <summary>Da co lan hien nao tu luc gui loi goi nay chua (qua bat ky duong nao).</summary>
    private Task<bool> DonatedSinceAsync(Call call, CancellationToken ct) =>
        _db.Donations.AnyAsync(d => d.DonorId == call.DonorId && d.DonatedAt >= call.SentAt, ct);

    private async Task SaveCallStatusAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidOperationException(
                "Trang thai loi goi vua duoc cap nhat o noi khac. Hay tai lai roi thu lai.");
        }
    }

    /// <summary>So nguoi da nhan loi va dang tren duong den.</summary>
    private Task<int> CountOnTheWayAsync(Guid requestId, CancellationToken ct)
        => _db.Calls.CountAsync(c => c.CallRound.BloodRequestId == requestId
                                  && c.ResponseStatus == CallResponseStatus.Accepted, ct);

    /// <summary>Huy cac loi goi con cho cua yeu cau (tru loi goi dang xu ly).</summary>
    private Task<int> ExpireOtherPendingAsync(Guid requestId, Guid exceptCallId, CancellationToken ct)
        => _db.Calls
            .Where(c => c.CallRound.BloodRequestId == requestId
                     && c.ResponseStatus == CallResponseStatus.Pending
                     && c.Id != exceptCallId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.ResponseStatus, CallResponseStatus.Expired), ct);

    // -----------------------------------------------------------------
    public async Task<BloodRequestDto> GetRequestAsync(Guid requestId, CancellationToken ct = default)
    {
        var r = await _db.BloodRequests
            .Include(x => x.Hospital)
            .FirstOrDefaultAsync(x => x.Id == requestId, ct)
            ?? throw new KeyNotFoundException($"Khong tim thay yeu cau {requestId}");

        var callStats = await _db.Calls
            .Where(c => c.CallRound.BloodRequestId == requestId)
            .GroupBy(c => c.ResponseStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return new BloodRequestDto
        {
            Id = r.Id,
            HospitalName = r.Hospital.Name,
            BloodGroupText = FormatGroup(r.BloodGroup, r.RhFactor),
            Component = r.Component,
            ComponentText = ComponentInfo.Text(r.Component),
            UnitsNeeded = r.UnitsNeeded,
            UnitsFulfilled = r.UnitsFulfilled,
            Deadline = r.Deadline,
            Priority = r.Priority.ToString(),
            Status = r.Status.ToString(),
            EscalationLevel = r.EscalationLevel,
            CreatedAt = r.CreatedAt,
            TotalCallsSent = callStats.Sum(x => x.Count),
            // Nguoi da nhan loi: dang den + da hien
            TotalAccepted = callStats
                .Where(x => x.Status is CallResponseStatus.Accepted or CallResponseStatus.Donated)
                .Sum(x => x.Count),
            MinutesRemaining = Math.Max(0, (int)(r.Deadline - DateTimeOffset.Now).TotalMinutes)
        };
    }

    // =================================================================
    // Ham phu tro
    // =================================================================

    /// <summary>
    /// Lich su phan hoi cua moi nguoi hien trong 365 ngay qua, cung dinh
    /// nghia voi luc huan luyen tren du lieu mo phong:
    ///   - Dong y   : Accepted, Donated, NoShow, CancelledByDonor, RequestClosed
    ///                (nguoi do da noi "co"; huy hay ca dong sau do khong doi
    ///                viec da nhan loi)
    ///   - Tu choi  : Declined
    ///   - Im lang  : Expired
    /// Loi goi con Pending chi tinh vao tong so loi goi, chua co ket qua.
    ///
    /// Gioi han: Expired con gom ca loi goi bi huy vi yeu cau da du nguoi,
    /// tuc la nguoi do khong he im lang. Can ghi ro khi danh gia tren du
    /// lieu that.
    /// </summary>
    private async Task<Dictionary<Guid, DonorHistory>> LoadHistoriesAsync(
        DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddDays(-365);

        var rows = await _db.Calls
            .Where(c => c.SentAt >= since)
            .Select(c => new { c.DonorId, c.SentAt, c.ResponseStatus })
            .ToListAsync(ct);

        static bool IsAccept(CallResponseStatus s) =>
            s is CallResponseStatus.Accepted or CallResponseStatus.Donated
              or CallResponseStatus.NoShow or CallResponseStatus.CancelledByDonor
              or CallResponseStatus.RequestClosed;

        var result = new Dictionary<Guid, DonorHistory>();

        foreach (var g in rows.GroupBy(r => r.DonorId))
        {
            // HealthDeferred khong phai hanh vi nhan / tu choi -> bo qua
            var answered = g.Where(r => r.ResponseStatus != CallResponseStatus.Pending
                                     && r.ResponseStatus != CallResponseStatus.HealthDeferred)
                            .OrderByDescending(r => r.SentAt)
                            .ToList();

            var last = answered.FirstOrDefault();
            var lastAccept = answered.FirstOrDefault(r => IsAccept(r.ResponseStatus));

            result[g.Key] = new DonorHistory
            {
                PrevCalls = g.Count(),
                PrevAccepts = answered.Count(r => IsAccept(r.ResponseStatus)),
                PrevDeclines = answered.Count(r => r.ResponseStatus == CallResponseStatus.Declined),
                PrevIgnores = answered.Count(r => r.ResponseStatus == CallResponseStatus.Expired),
                LastOutcome = last is null ? 0
                    : IsAccept(last.ResponseStatus) ? 1
                    : last.ResponseStatus == CallResponseStatus.Declined ? 2
                    : 3,
                DaysSinceLastCall = (now - g.Max(r => r.SentAt)).TotalDays,
                DaysSinceLastAccept = lastAccept is null ? null : (now - lastAccept.SentAt).TotalDays
            };
        }

        return result;
    }

    private async Task<List<InventoryHintDto>> FindInventoryElsewhereAsync(
        BloodRequest request, CancellationToken ct)
    {
        var here = request.Hospital.Location;

        var today = DateOnly.FromDateTime(DateTimeOffset.Now.Date);

        // Muc 6.4: dung che pham, bo lo qua han, cong cac lo cua mot benh vien.
        var lots = await _db.BloodInventories
            .Where(i => i.HospitalId != request.HospitalId
                     && i.BloodGroup == request.BloodGroup
                     && i.RhFactor == request.RhFactor
                     && i.Component == request.Component)
            .Usable(today)
            .Select(i => new
            {
                i.HospitalId,
                i.Hospital.Name,
                i.UnitsAvailable,
                Meters = i.Hospital.Location.Distance(here)
            })
            .ToListAsync(ct);

        return lots
            .GroupBy(l => l.HospitalId)
            .Select(g => new InventoryHintDto
            {
                HospitalName = g.First().Name,
                UnitsAvailable = g.Sum(l => l.UnitsAvailable),
                DistanceKm = Math.Round(g.First().Meters / 1000.0, 1)
            })
            .OrderByDescending(h => h.UnitsAvailable)
            .ToList();
    }

    private static List<ExclusionDto> BuildBreakdown(
        IReadOnlyDictionary<ExclusionReason, int> breakdown)
        => breakdown
            .Where(kv => kv.Value > 0)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => new ExclusionDto
            {
                Reason = kv.Key.ToString(),
                ReasonText = DescribeReason(kv.Key),
                Count = kv.Value
            })
            .ToList();

    /// <summary>
    /// Loi ghi do tranh chap voi thao tac khac (dang thu lai duoc), khac voi
    /// loi du lieu that (khoa ngoai, cot qua dai...) - loi that phai noi ra,
    /// khong duoc che bang thong bao "bam lai".
    ///   - 2601 / 2627: trung chi muc duy nhat (UX_Calls_Donor_Live)
    ///   - DbUpdateConcurrencyException: ResponseStatus vua bi doi o noi khac
    /// </summary>
    private static bool IsWriteConflict(DbUpdateException e) => DbWriteConflicts.IsWriteConflict(e);

    /// <summary>Them dong "dang co loi goi khac" vao bang ly do loai (muc 6.1).</summary>
    private static List<ExclusionDto> WithBusy(List<ExclusionDto> breakdown, int busyCount)
    {
        if (busyCount > 0)
            breakdown.Add(new ExclusionDto
            {
                Reason = BusyReason,
                ReasonText = "Dang co loi goi o ca khac (dang den hoac cho tra loi) hoac da hen hien mau",
                Count = busyCount
            });
        return breakdown;
    }

    /// <summary>Ma ly do loai nguoi dang ban o ca khac (khong thuoc ExclusionReason cua bo giai).</summary>
    public const string BusyReason = "DonorBusy";

    private static string DescribeReason(ExclusionReason r) => r switch
    {
        ExclusionReason.BloodIncompatible => "Nhom mau khong tuong thich",
        ExclusionReason.DonationGapNotMet => "Chua du khoang cach giua hai lan hien",
        ExclusionReason.CannotArriveInTime => "Khong kip den truoc han chot",
        ExclusionReason.HealthNotEligible => "Khong du dieu kien suc khoe",
        ExclusionReason.AgeOutOfRange => "Tuoi ngoai khoang cho phep",
        ExclusionReason.UnderWeight => "Khong du can nang",
        ExclusionReason.CallLimitReached => "Da cham tran so loi goi trong 30 ngay",
        _ => r.ToString()
    };

    /// <summary>
    /// Ban ghi lai cua bo giai, luu nguyen van de truy vet ve sau.
    /// Day la thu khien he thong nay la he ho tro ra quyet dinh chu khong
    /// phai phan mem quan ly: moi quyet dinh deu giai thich duoc.
    /// </summary>
    private static string BuildDecisionPayload(
        DispatchResult result, int level, string levelText, int unitsRemaining,
        string estimatorName, SolverTuning tuning)
    {
        var payload = new
        {
            escalationLevel = level,
            escalationText = levelText,
            unitsRemaining,

            // Cau hinh dang dung - de truy vet quyet dinh duoc dua ra boi
            // cong thuc tay hay mo hinh hoc may, voi tham so nao.
            estimator = estimatorName,
            alphaScale = tuning.AlphaScale,
            rarityWeight = tuning.EffectiveRarityWeight,

            solverStatus = result.SolverStatus,
            solverDurationMs = result.SolverDurationMs,
            candidatePoolSize = result.CandidatePoolSize,
            eligibleCount = result.EligibleCount,
            expectedUnits = Math.Round(result.ExpectedUnits, 4),
            requiredExpectedUnits = Math.Round(result.RequiredExpectedUnits, 4),
            totalCost = Math.Round(result.TotalCost, 4),
            selected = result.Selected.Select(s => new
            {
                donorId = s.Donor.DonorId,
                probability = Math.Round(s.Probability, 4),
                cost = Math.Round(s.Cost, 4),
                fatigueTerm = Math.Round(s.FatigueTerm, 4),
                rarityTerm = Math.Round(s.RarityTerm, 4),
                distanceTerm = Math.Round(s.DistanceTerm, 4),
                availabilityTerm = Math.Round(s.AvailabilityTerm, 4),
                distanceMeters = Math.Round(s.Donor.DistanceMeters, 1),
                travelTimeMinutes = s.Donor.TravelTimeMinutes,
                explain = s.Explain()
            }),
            exclusionBreakdown = result.ExclusionBreakdown
                .Where(kv => kv.Value > 0)
                .ToDictionary(kv => kv.Key.ToString(), kv => kv.Value)
        };

        return JsonSerializer.Serialize(payload);
    }

    private static int WeeksSince(DateOnly? last, DateOnly today)
        => last is { } d ? (today.DayNumber - d.DayNumber) / 7 : int.MaxValue;

    private static int CalculateAge(DateOnly dob, DateOnly today)
    {
        int age = today.Year - dob.Year;
        if (dob.AddYears(age) > today) age--;
        return age;
    }

    /// <summary>
    /// Che ten tren man hinh de xuat. Dieu phoi vien chi can biet ai de goi
    /// sau khi nguoi do dong y, khong can thay danh tinh tu truoc.
    /// </summary>
    private static string MaskName(Guid donorId) => "ND-" + donorId.ToString()[..8].ToUpperInvariant();

    private static string FormatGroup(BloodGroup g, RhFactor rh)
        => g + (rh == RhFactor.Positive ? "+" : "-");
}