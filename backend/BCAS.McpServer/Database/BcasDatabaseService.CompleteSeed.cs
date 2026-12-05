using Microsoft.Data.SqlClient;
using System.Data;
using System.Globalization;
using System.Text;

namespace BCAS.McpServer.Database;

// SeedCompleteTestDataAsync: fills the downstream admission and scholarship
// workflow for the five test applicants created by SeedTestApplicantsAsync.
// Every value below was taken from database/schema.sql and the BCAS.Api
// constants and services (statuses, CHECK constraints, workflow order), not
// guessed. The whole run is one transaction.
public partial class BcasDatabaseService
{
    private const string TestEmailDomain = "bcas-test.example";
    private const string TestVenue = "BCAS Test Campus - Room 101";

    // 1x1 PNG, used as the (fake) ID picture and nothing else.
    private const string TestPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    public async Task<CompleteSeedResult> SeedCompleteTestDataAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);

        await connection.OpenAsync();

        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync();

        try
        {
            var session = new SeedSession(connection, transaction);
            var result = await new CompleteSeedRun(session).ExecuteAsync();

            await transaction.CommitAsync();

            return result;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private sealed class SeedSession
    {
        private readonly SqlConnection _connection;
        private readonly SqlTransaction _transaction;

        public SeedSession(SqlConnection connection, SqlTransaction transaction)
        {
            _connection = connection;
            _transaction = transaction;
        }

        private SqlCommand Command(string sql, SqlParameter[] parameters)
        {
            var command = new SqlCommand(sql, _connection, _transaction)
            {
                CommandTimeout = 60
            };

            command.Parameters.AddRange(parameters);

            return command;
        }

        public async Task<List<Dictionary<string, object?>>> RowsAsync(
            string sql, params SqlParameter[] parameters)
        {
            await using var command = Command(sql, parameters);
            await using var reader = await command.ExecuteReaderAsync();

            var rows = new List<Dictionary<string, object?>>();

            while (await reader.ReadAsync())
            {
                var row = new Dictionary<string, object?>(
                    StringComparer.OrdinalIgnoreCase);

                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] =
                        reader.IsDBNull(i) ? null : reader.GetValue(i);
                }

                rows.Add(row);
            }

            return rows;
        }

        public async Task<object?> ScalarAsync(
            string sql, params SqlParameter[] parameters)
        {
            await using var command = Command(sql, parameters);

            var value = await command.ExecuteScalarAsync();

            return value is DBNull ? null : value;
        }

        public async Task<int> CountAsync(
            string sql, params SqlParameter[] parameters) =>
            Convert.ToInt32(await ScalarAsync(sql, parameters) ?? 0);

        public async Task<int> ExecAsync(
            string sql, params SqlParameter[] parameters)
        {
            await using var command = Command(sql, parameters);

            return await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class TestApplicant
    {
        public int Index { get; init; }
        public Guid UserId { get; init; }
        public string Email { get; init; } = "";
        public string Name { get; init; } = "";
        public Guid ApplicationId { get; init; }
        public string Status { get; init; } = "";
        public DateTime SubmittedAt { get; init; }
        public string? YearLevel { get; init; }

        // True while the application is still untouched at its seeded state
        // (Submitted, no history beyond the first row): only then is the
        // admission workflow seeded for it.
        public bool NeedsWorkflow { get; set; }

        // The applicant's planned chronology, see CompleteSeedRun.BuildTimeline.
        public Timeline Plan { get; set; } = null!;
    }

    // Rows are stored in UTC like the API stores them, but the timeline is
    // planned in the school's local time (Manila, UTC+8, no daylight saving) so
    // events land in office hours and an exam keeps its own time of day.
    private const int ManilaOffsetHours = 8;

    private static DateTime Local(DateTime day, int hour, int minute = 0) =>
        day.Date.AddHours(hour).AddMinutes(minute).AddHours(-ManilaOffsetHours);

    private static DateTime AtLocal(DateTime date, TimeSpan time) =>
        date.Date.Add(time).AddHours(-ManilaOffsetHours);

    private sealed record ExamAttempt(int Number, string Result, decimal Score, DateTime ExamDate);

    // When one exam attempt was booked, had its permit released, was sat and recorded.
    private sealed record Sitting(
        DateTime SelectedAt, DateTime PermitReleasedAt, DateTime ExamDoneAt, DateTime RecordedAt);

    // The retake slot a Retake applicant has booked but not yet sat.
    private sealed record RetakeBooking(DateTime SelectedAt, DateTime ExamDate);

    private sealed record InterviewPlan(DateTime ScheduledAt, DateTime Date, DateTime? EvaluatedAt);

    // Every date and time the seed writes for one applicant's admission, in
    // the order the workflow produces them. Built once per applicant so each
    // table is filled from the same chronology instead of from "now".
    private sealed class Timeline
    {
        public DateTime Day { get; init; }
        public DateTime AccountCreatedAt { get; init; }
        public DateTime SubmittedAt { get; init; }
        public DateTime UnderReviewAt { get; init; }
        public DateTime PendingDocumentsAt { get; init; }
        public DateTime DocumentsCompletedAt { get; init; }
        public DateTime DocumentsClearedAt { get; init; }
        public DateTime PaymentUploadedAt { get; init; }
        public DateTime PaymentVerifiedAt { get; init; }
        public DateTime RescheduleRequestedAt { get; init; }
        public DateTime Sf10UploadedAt { get; init; }
        public DateTime Sf10ReviewedAt { get; init; }
        public DateTime ScholarshipDay { get; init; }
        public IReadOnlyList<ExamAttempt> Attempts { get; init; } = [];
        public IReadOnlyList<Sitting> Sittings { get; init; } = [];
        public RetakeBooking? Retake { get; init; }
        public InterviewPlan? Interview { get; init; }
        public DateTime? ReservationAt { get; init; }

        // The pre-exam documents are uploaded together after the applicant is
        // asked for them and reviewed the next day. SF10 is the exception: the
        // API has it submitted only after the entrance exam.
        public DateTime UploadedAt(string type) =>
            type == "SF10"
                ? Sf10UploadedAt
                : Local(Day.AddDays(2), 13).AddMinutes(10 * Order(type));

        public DateTime ReviewedAt(string type) =>
            type == "SF10"
                ? Sf10ReviewedAt
                : Local(Day.AddDays(3), 10).AddMinutes(20 * Order(type));

        private static int Order(string type) => type switch
        {
            "IdPicture" => 1,
            "PSA" => 2,
            "ScholarshipForm" => 3,
            _ => 0,
        };
    }

    // The scholarship stages, spaced from the day the scholarship application
    // was submitted. Always after the applicant's own admission submission.
    private sealed record ScholarshipTimes(
        DateTime Submitted, IReadOnlyDictionary<string, DateTime> Stages,
        DateTime Screening, DateTime Exam, DateTime Interview, DateTime Decision)
    {
        public static ScholarshipTimes For(DateTime day)
        {
            DateTime T(int days, int hour = 10, int minute = 0) => Local(day.AddDays(days), hour, minute);

            return new ScholarshipTimes(
                T(0, 14),
                new Dictionary<string, DateTime>
                {
                    ["Submitted"] = T(0, 14),
                    ["DocumentsVerified"] = T(3),
                    ["EligibilityScreening"] = T(4),
                    ["Evaluation"] = T(6),
                    ["Result"] = T(10),
                },
                Screening: T(4, 11),
                Exam: T(7),
                Interview: T(9),
                Decision: T(12));
        }
    }

    private sealed class Tally
    {
        private readonly List<string> _order = new();
        private readonly Dictionary<string, int[]> _counts = new();

        public void Existing(string table, int count = 1) => Of(table)[0] += count;

        public void Created(string table, int count = 1) => Of(table)[1] += count;

        public void Touch(string table) => Of(table);

        private int[] Of(string table)
        {
            if (!_counts.TryGetValue(table, out var counts))
            {
                counts = new int[2];
                _counts[table] = counts;
                _order.Add(table);
            }

            return counts;
        }

        public List<SeedTableCount> ToList() =>
            _order.Select(t => new SeedTableCount(t, _counts[t][0], _counts[t][1]))
                .ToList();
    }

    private sealed class CompleteSeedRun
    {
        private readonly SeedSession _db;
        private readonly Tally _tally = new();
        private readonly List<string> _notes = new();

        private readonly List<TestApplicant> _applicants = new();
        private readonly HashSet<Guid> _testApplicationIds = new();

        // The latest an existing exam slot may be to host a completed exam: the
        // interviews that follow it must also be over by now.
        private const int MinDaysSinceExam = 6;

        private static readonly TimeSpan InterviewTime = new(10, 0, 0);

        // The checklist every NewStudent must have Verified before the API
        // lets DocumentsCleared be set (SF10 is submitted after the exam).
        private static readonly string[] ClearanceDocuments = ["ReportCard", "IdPicture", "PSA"];

        private DateTime _today;
        private DateTime _nowUtc;
        private int _totalItems = 100;
        private decimal _passingScore = 75;
        private int _maxRetakes = 2;
        private decimal _examFee = 500;

        private Guid _admin;
        private Guid _reviewer;
        private Guid _evaluator;
        private Guid _academicHead;
        private Guid _inquiryStaff;

        private int _pastScheduleId;
        private DateTime _pastScheduleDate;
        private TimeSpan _pastScheduleTime = new(9, 0, 0);
        private int _futureSaturdayScheduleId;
        private DateTime _futureSaturdayDate;
        private DateTime _futureSaturdayCreatedAt;

        public CompleteSeedRun(SeedSession db)
        {
            _db = db;
        }

        public async Task<CompleteSeedResult> ExecuteAsync()
        {
            await LoadApplicantsAsync();
            await LoadSettingsAsync();
            await PickStaffAsync();
            await EnsureExamSchedulesAsync();
            PlanTimelines();

            await SeedDocumentsAsync();
            await SeedAdmissionWorkflowAsync();
            await SeedRescheduleRequestsAsync();
            await SeedScholarshipsAsync();
            await SeedNotificationsAsync();
            await SeedNotificationPreferencesAsync();
            await SeedInquiriesAsync();

            _notes.Add(
                "Not seeded by design: AuditLogs, PasswordResetTokens, " +
                "SentReminders, PotentialDuplicateApplicants and the " +
                "configuration tables.");

            return new CompleteSeedResult(_tally.ToList(), _notes);
        }

        // ------------------------------------------------------------------
        // Test applicants, settings, staff
        // ------------------------------------------------------------------

        private async Task LoadApplicantsAsync()
        {
            for (var i = 1; i <= 5; i++)
            {
                var email = $"bcas.test.applicant{i}@{TestEmailDomain}";

                var users = await _db.RowsAsync(
                    """
                    SELECT u.UserId, u.FirstName, u.LastName, r.RoleName
                    FROM dbo.Users u
                    JOIN dbo.Roles r ON r.RoleId = u.RoleId
                    WHERE u.Email = @Email;
                    """,
                    P("@Email", SqlDbType.NVarChar, email, 256));

                if (users.Count != 1 || (string)users[0]["RoleName"]! != "Applicant")
                {
                    throw new SeedAbortException(
                        $"Test applicant {i} ({email}) was not found as an Applicant user. " +
                        "Run SeedTestApplicants first. Nothing was saved.");
                }

                var userId = (Guid)users[0]["UserId"]!;

                var applications = await _db.RowsAsync(
                    """
                    SELECT ApplicationId, ApplicationType, Status, SubmittedAt, YearLevel
                    FROM dbo.AdmissionApplications
                    WHERE UserId = @UserId;
                    """,
                    P("@UserId", SqlDbType.UniqueIdentifier, userId));

                if (applications.Count != 1)
                {
                    throw new SeedAbortException(
                        $"Test applicant {i} must have exactly one admission application " +
                        $"(found {applications.Count}). Nothing was saved.");
                }

                var application = applications[0];

                if ((string)application["ApplicationType"]! != "NewStudent")
                {
                    throw new SeedAbortException(
                        $"Test applicant {i}'s application is not a NewStudent application. " +
                        "Nothing was saved.");
                }

                var applicationId = (Guid)application["ApplicationId"]!;

                _testApplicationIds.Add(applicationId);

                _applicants.Add(new TestApplicant
                {
                    Index = i,
                    UserId = userId,
                    Email = email,
                    Name = $"{users[0]["FirstName"]} {users[0]["LastName"]}",
                    ApplicationId = applicationId,
                    Status = (string)application["Status"]!,
                    SubmittedAt = (DateTime)application["SubmittedAt"]!,
                    YearLevel = application["YearLevel"] as string,
                });
            }

            _tally.Existing("Users", _applicants.Count);
            _tally.Touch("Users");
            _tally.Existing("AdmissionApplications", _applicants.Count);
            _tally.Touch("AdmissionApplications");

            foreach (var applicant in _applicants)
            {
                var profile = await _db.CountAsync(
                    "SELECT COUNT(1) FROM dbo.ApplicantProfiles WHERE UserId = @UserId;",
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId));

                _tally.Existing("ApplicantProfiles", profile);
            }

            _tally.Touch("ApplicantProfiles");

            // The admission workflow is seeded only for an application that is
            // still exactly as SeedTestApplicants left it.
            foreach (var applicant in _applicants)
            {
                var history = await _db.CountAsync(
                    """
                    SELECT COUNT(1) FROM dbo.ApplicationStatusHistory
                    WHERE ApplicationId = @ApplicationId AND Category = N'Admission';
                    """,
                    P("@ApplicationId", SqlDbType.UniqueIdentifier, applicant.ApplicationId));

                applicant.NeedsWorkflow = applicant.Status == "Submitted" && history <= 1;
            }
        }

        private async Task LoadSettingsAsync()
        {
            _today = Convert.ToDateTime(await _db.ScalarAsync(
                "SELECT CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), N'+08:00') AS DATE);"));

            _nowUtc = Convert.ToDateTime(await _db.ScalarAsync("SELECT SYSUTCDATETIME();"));

            var rows = await _db.RowsAsync(
                """
                SELECT ConfigKey, ConfigValue FROM dbo.SchoolConfig
                WHERE ConfigKey IN (N'Exam.TotalItems', N'Exam.PassingScore',
                                    N'Exam.MaxRetakes', N'Payment.ExamFee');
                """);

            foreach (var row in rows)
            {
                var value = row["ConfigValue"] as string;

                if (value is null)
                    continue;

                switch ((string)row["ConfigKey"]!)
                {
                    case "Exam.TotalItems":
                        _totalItems = int.Parse(value, CultureInfo.InvariantCulture);
                        break;
                    case "Exam.PassingScore":
                        _passingScore = decimal.Parse(value, CultureInfo.InvariantCulture);
                        break;
                    case "Exam.MaxRetakes":
                        _maxRetakes = int.Parse(value, CultureInfo.InvariantCulture);
                        break;
                    case "Payment.ExamFee":
                        _examFee = decimal.Parse(value, CultureInfo.InvariantCulture);
                        break;
                }
            }

            if (_passingScore <= 0 || _passingScore > _totalItems)
            {
                throw new SeedAbortException(
                    "The configured exam passing score is not between 1 and the total items. Nothing was saved.");
            }

            // Applicant 4 is a Retake and applicant 3 reaches Failed only after
            // every allowed retake, so both need at least one retake allowed.
            if (_maxRetakes < 1 || _maxRetakes > 8)
            {
                throw new SeedAbortException(
                    "The configured Exam.MaxRetakes must be between 1 and 8 to seed Retake and Failed results. Nothing was saved.");
            }
        }

        private async Task PickStaffAsync()
        {
            async Task<Guid?> FirstActiveAsync(string role)
            {
                var value = await _db.ScalarAsync(
                    """
                    SELECT TOP (1) u.UserId
                    FROM dbo.Users u
                    JOIN dbo.Roles r ON r.RoleId = u.RoleId
                    WHERE u.IsActive = 1 AND r.RoleName = @Role
                      AND u.Email NOT LIKE N'%@bcas-test.example'
                    ORDER BY u.CreatedAt ASC, u.UserId ASC;
                    """,
                    P("@Role", SqlDbType.NVarChar, role, 30));

                return value is Guid id ? id : null;
            }

            async Task<(Guid Id, string Role)> PickAsync(string purpose, params string[] roles)
            {
                foreach (var role in roles)
                {
                    var id = await FirstActiveAsync(role);

                    if (id is not null)
                    {
                        _notes.Add($"{purpose}: recorded as an existing {role} account.");
                        return (id.Value, role);
                    }
                }

                throw new SeedAbortException(
                    $"No active staff account with role {string.Join(" or ", roles)} exists for: {purpose}. " +
                    "Nothing was saved. This tool does not create staff accounts.");
            }

            _admin = (await PickAsync("Status changes, permits, reservations", "Admin")).Id;
            _reviewer = (await PickAsync("Document and payment review", "SupportStaff", "Admin")).Id;
            _evaluator = (await PickAsync("Exam results, interviews, scholarship evaluation", "Evaluator", "Admin")).Id;
            _academicHead = (await PickAsync("Scholarship final decisions", "AcademicHead", "Admin")).Id;
            _inquiryStaff = (await PickAsync("Inquiry replies", "SupportStaff", "Admin")).Id;
        }

        // ------------------------------------------------------------------
        // ExamSchedules
        // ------------------------------------------------------------------

        private async Task EnsureExamSchedulesAsync()
        {
            _tally.Touch("ExamSchedules");

            var needsWorkflow = _applicants.Any(a => a.NeedsWorkflow);

            // A completed exam needs a slot that has already happened. The API
            // refuses to create a past-dated slot, so the seed never does either:
            // it reuses an existing one that is far enough back for the
            // interviews after it to be over as well (a slot at the test venue
            // is preferred, then the most recent one).
            var past = await _db.RowsAsync(
                """
                SELECT TOP (1) ExamScheduleId, ExamDate, ExamTime FROM dbo.ExamSchedules
                WHERE ExamDate <= @Cutoff
                ORDER BY CASE WHEN Venue = @Venue THEN 0 ELSE 1 END, ExamDate DESC, ExamTime ASC;
                """,
                P("@Venue", SqlDbType.NVarChar, TestVenue, 200),
                P("@Cutoff", SqlDbType.Date, _today.AddDays(-MinDaysSinceExam)));

            if (past.Count > 0)
            {
                _pastScheduleId = (int)past[0]["ExamScheduleId"]!;
                _pastScheduleDate = (DateTime)past[0]["ExamDate"]!;
                _pastScheduleTime = (TimeSpan)past[0]["ExamTime"]!;
            }
            else if (needsWorkflow)
            {
                throw new SeedAbortException(
                    $"No existing exam slot is at least {MinDaysSinceExam} days in the past, and the API does not " +
                    "allow a past-dated slot to be created. Nothing was saved.");
            }
            else
            {
                // Nothing is seeded from it; it only anchors the extra rows
                // (documents, notifications...) of an already advanced applicant.
                _pastScheduleDate = _today.AddDays(-MinDaysSinceExam);
            }

            // Slots only matter to an applicant whose workflow is about to be
            // seeded. On a completed re-run nothing needs one, so write nothing.
            if (!needsWorkflow)
                return;

            _tally.Existing("ExamSchedules");

            // The future slots exist only for applicant 4's retake booking.
            if (!_applicants.Single(a => a.Index == 4).NeedsWorkflow)
                return;

            // A slot the seed adds is a future one, created around the first
            // exam, long before the retake booking that uses it.
            var createdAt = Local(_pastScheduleDate, 9);

            // An applicant waiting to retake books a slot that has not started.
            var future = await _db.RowsAsync(
                """
                SELECT TOP (1) ExamScheduleId, ExamDate, CreatedAt FROM dbo.ExamSchedules
                WHERE Venue = @Venue AND ExamDate > @Today
                  AND DayType = N'Saturday' AND IsOffered = 1
                ORDER BY ExamDate ASC;
                """,
                P("@Venue", SqlDbType.NVarChar, TestVenue, 200),
                P("@Today", SqlDbType.Date, _today));

            if (future.Count > 0)
            {
                _futureSaturdayScheduleId = (int)future[0]["ExamScheduleId"]!;
                _futureSaturdayDate = (DateTime)future[0]["ExamDate"]!;
                _futureSaturdayCreatedAt = (DateTime)future[0]["CreatedAt"]!;
                _tally.Existing("ExamSchedules");
            }
            else
            {
                var date = _today.AddDays(7);

                while (date.DayOfWeek != DayOfWeek.Saturday)
                    date = date.AddDays(1);

                _futureSaturdayScheduleId = await CreateScheduleAsync(date, 8, createdAt);
                _futureSaturdayDate = date;
                _futureSaturdayCreatedAt = createdAt;
            }

            // One future weekday slot as well, so both day types exist for testing.
            var futureWeekday = await _db.CountAsync(
                """
                SELECT COUNT(1) FROM dbo.ExamSchedules
                WHERE Venue = @Venue AND ExamDate > @Today
                  AND DayType = N'Weekday' AND IsOffered = 1;
                """,
                P("@Venue", SqlDbType.NVarChar, TestVenue, 200),
                P("@Today", SqlDbType.Date, _today));

            if (futureWeekday > 0)
            {
                _tally.Existing("ExamSchedules");
            }
            else
            {
                var date = _today.AddDays(4);

                while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                    date = date.AddDays(1);

                await CreateScheduleAsync(date, 13, createdAt);
            }
        }

        // Only ever called for a future date: the API rejects a past one.
        private async Task<int> CreateScheduleAsync(DateTime date, int startHour, DateTime createdAt)
        {
            // The API treats a date and time as one slot, so a taken slot is
            // never reused: move on an hour at a time until one is free.
            for (var hour = startHour; hour < startHour + 8; hour++)
            {
                var time = new TimeSpan(hour % 24, 0, 0);

                var taken = await _db.CountAsync(
                    "SELECT COUNT(1) FROM dbo.ExamSchedules WHERE ExamDate = @Date AND ExamTime = @Time;",
                    P("@Date", SqlDbType.Date, date),
                    P("@Time", SqlDbType.Time, time));

                if (taken > 0)
                    continue;

                var id = await _db.ScalarAsync(
                    """
                    INSERT INTO dbo.ExamSchedules
                        (DayType, ExamDate, ExamTime, Venue, IsOffered, Capacity, CreatedAt)
                    OUTPUT inserted.ExamScheduleId
                    VALUES (@DayType, @Date, @Time, @Venue, 1, 30, @CreatedAt);
                    """,
                    P("@DayType", SqlDbType.NVarChar,
                        date.DayOfWeek == DayOfWeek.Saturday ? "Saturday" : "Weekday", 10),
                    P("@Date", SqlDbType.Date, date),
                    P("@Time", SqlDbType.Time, time),
                    P("@Venue", SqlDbType.NVarChar, TestVenue, 200),
                    P("@CreatedAt", SqlDbType.DateTime2, createdAt));

                _tally.Created("ExamSchedules");

                return Convert.ToInt32(id);
            }

            throw new SeedAbortException(
                $"No free exam slot could be found on {date:yyyy-MM-dd}. Nothing was saved.");
        }

        // ------------------------------------------------------------------
        // ApplicantDocuments
        // ------------------------------------------------------------------

        private sealed record DocumentPlan(string Type, string Status, string? Reason = null);

        // Applicant 5 is cleared and takes the exam, so its required admission
        // documents are Verified. Its SF10 is flagged after the exam, which the
        // API allows: SF10 is the one document submitted (and reviewed) later.
        // Its ScholarshipForm is Verified as scenario data only; the API does
        // not require it for admission clearance.
        private static IReadOnlyList<DocumentPlan> DocumentsFor(int index) => index switch
        {
            1 => [new("ReportCard", "Verified"), new("IdPicture", "Verified"), new("PSA", "Verified"),
                  new("SF10", "Pending"), new("ScholarshipForm", "Verified")],
            2 => [new("ReportCard", "Verified"), new("IdPicture", "Verified"), new("PSA", "Verified"),
                  new("SF10", "Verified"), new("ScholarshipForm", "Verified")],
            3 => [new("ReportCard", "Verified"), new("IdPicture", "Verified"), new("PSA", "Verified"),
                  new("ScholarshipForm", "Verified")],
            4 => [new("ReportCard", "Verified"), new("IdPicture", "Verified"), new("PSA", "Verified"),
                  new("ScholarshipForm", "Verified")],
            _ => [new("ReportCard", "Verified"), new("IdPicture", "Verified"), new("PSA", "Verified"),
                  new("SF10", "Flagged", "BCAS TEST: the scan is too dark to read."),
                  new("ScholarshipForm", "Verified")],
        };

        // DocumentsCleared is only valid once every required admission document
        // is Verified; SF10 is exempt because it is submitted after the exam
        // (AdminApplicationsService.EnsureAdmissionStatusPreconditionsAsync).
        // The admission checklist for a NewStudent is ReportCard, IdPicture, PSA
        // and SF10, so that is all this checks: ScholarshipForm belongs to the
        // scholarship checklist and has no bearing on admission clearance.
        private static bool AllowsClearance(IEnumerable<(string Type, string Status)> documents)
        {
            var list = documents.ToList();

            return ClearanceDocuments.All(
                type => list.Any(d => d.Type == type && d.Status == "Verified"));
        }

        private async Task SeedDocumentsAsync()
        {
            _tally.Touch("ApplicantDocuments");

            foreach (var applicant in _applicants)
            {
                foreach (var plan in DocumentsFor(applicant.Index))
                {
                    var exists = await _db.CountAsync(
                        """
                        SELECT COUNT(1) FROM dbo.ApplicantDocuments
                        WHERE UserId = @UserId AND DocumentType = @Type;
                        """,
                        P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                        P("@Type", SqlDbType.NVarChar, plan.Type, 30));

                    if (exists > 0)
                    {
                        _tally.Existing("ApplicantDocuments");
                        continue;
                    }

                    var isPicture = plan.Type == "IdPicture";
                    var bytes = isPicture
                        ? Convert.FromBase64String(TestPngBase64)
                        : BuildTestPdf($"BCAS TEST DOCUMENT {plan.Type} - NOT A REAL RECORD");
                    var reviewed = plan.Status != "Pending";

                    // Uploaded after the application was submitted, reviewed
                    // after the upload; the row is last touched by its review.
                    var uploadedAt = applicant.Plan.UploadedAt(plan.Type);
                    DateTime? reviewedAt = reviewed ? applicant.Plan.ReviewedAt(plan.Type) : null;

                    await _db.ExecAsync(
                        """
                        INSERT INTO dbo.ApplicantDocuments
                            (UserId, DocumentType, FileName, ContentType, FileSizeBytes, FileData,
                             Status, FlaggedReason, ReviewedByUserId, ReviewedAt, UploadedAt, UpdatedAt)
                        VALUES
                            (@UserId, @Type, @FileName, @ContentType, @Size, @Data,
                             @Status, @Reason, @ReviewedBy, @ReviewedAt, @UploadedAt, @UpdatedAt);
                        """,
                        P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                        P("@Type", SqlDbType.NVarChar, plan.Type, 30),
                        P("@FileName", SqlDbType.NVarChar,
                            $"bcas-test-{plan.Type.ToLowerInvariant()}-{applicant.Index}{(isPicture ? ".png" : ".pdf")}", 260),
                        P("@ContentType", SqlDbType.NVarChar, isPicture ? "image/png" : "application/pdf", 100),
                        P("@Size", SqlDbType.Int, bytes.Length),
                        P("@Data", SqlDbType.VarBinary, bytes, -1),
                        P("@Status", SqlDbType.NVarChar, plan.Status, 20),
                        P("@Reason", SqlDbType.NVarChar, plan.Reason, 500),
                        P("@ReviewedBy", SqlDbType.UniqueIdentifier, reviewed ? _reviewer : null),
                        P("@ReviewedAt", SqlDbType.DateTime2, reviewedAt),
                        P("@UploadedAt", SqlDbType.DateTime2, uploadedAt),
                        P("@UpdatedAt", SqlDbType.DateTime2, reviewedAt ?? uploadedAt));

                    _tally.Created("ApplicantDocuments");
                }
            }
        }

        // ------------------------------------------------------------------
        // Admission workflow: payment, exam booking, results, interview,
        // reservation, status and status history
        // ------------------------------------------------------------------

        private async Task SeedAdmissionWorkflowAsync()
        {
            foreach (var table in new[]
            {
                "ExamPayments", "ExamScheduleSelections", "ExamResults", "InterviewSchedules",
                "AdmissionReservations", "ApplicationStatusHistory",
            })
            {
                _tally.Touch(table);
            }

            foreach (var applicant in _applicants)
            {
                if (!applicant.NeedsWorkflow)
                {
                    await CountExistingWorkflowAsync(applicant);
                    continue;
                }

                await EnsureNoPartialWorkflowAsync(applicant);
                await EnsureDocumentsAllowClearanceAsync(applicant);
                await BackdateAccountAsync(applicant);

                var attempts = applicant.Plan.Attempts;

                EnsureAttemptsFollowRules(attempts);

                var steps = StepsFor(applicant);

                await InsertPaymentAsync(applicant);
                await InsertSelectionAsync(applicant);

                foreach (var attempt in attempts)
                    await InsertExamResultAsync(applicant, attempt, attempts.Count);

                await InsertInterviewAsync(applicant);
                await InsertReservationAsync(applicant);
                await InsertAdmissionHistoryAsync(applicant, steps);

                var final = steps[^1];

                var updated = await _db.ExecAsync(
                    """
                    UPDATE dbo.AdmissionApplications
                    SET Status = @Status, Remarks = @Remarks,
                        SubmittedAt = @SubmittedAt, UpdatedAt = @UpdatedAt
                    WHERE ApplicationId = @ApplicationId AND Status = N'Submitted';
                    """,
                    P("@Status", SqlDbType.NVarChar, final.To, 30),
                    P("@Remarks", SqlDbType.NVarChar, final.Remarks, 1000),
                    P("@SubmittedAt", SqlDbType.DateTime2, applicant.Plan.SubmittedAt),
                    P("@UpdatedAt", SqlDbType.DateTime2, final.At),
                    P("@ApplicationId", SqlDbType.UniqueIdentifier, applicant.ApplicationId));

                if (updated != 1)
                {
                    throw new SeedAbortException(
                        $"Test application {applicant.Index} changed while seeding. Nothing was saved.");
                }
            }

            var advanced = _applicants.Count(a => a.NeedsWorkflow);

            if (advanced > 0)
            {
                _notes.Add(
                    $"AdmissionApplications: {advanced} test application(s) were advanced from Submitted to match " +
                    "the seeded workflow, with SubmittedAt set to a date before their exam (and the test account's own CreatedAt " +
                    "moved earlier if needed); no other application was touched.");
            }
        }

        private async Task CountExistingWorkflowAsync(TestApplicant applicant)
        {
            _tally.Existing("ExamPayments", await _db.CountAsync(
                "SELECT COUNT(1) FROM dbo.ExamPayments WHERE ApplicationId = @Id;",
                P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)));
            _tally.Existing("ExamScheduleSelections", await _db.CountAsync(
                "SELECT COUNT(1) FROM dbo.ExamScheduleSelections WHERE UserId = @Id;",
                P("@Id", SqlDbType.UniqueIdentifier, applicant.UserId)));
            _tally.Existing("ExamResults", await _db.CountAsync(
                "SELECT COUNT(1) FROM dbo.ExamResults WHERE ApplicationId = @Id;",
                P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)));
            _tally.Existing("InterviewSchedules", await _db.CountAsync(
                "SELECT COUNT(1) FROM dbo.InterviewSchedules WHERE ApplicationId = @Id;",
                P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)));
            _tally.Existing("AdmissionReservations", await _db.CountAsync(
                "SELECT COUNT(1) FROM dbo.AdmissionReservations WHERE ApplicationId = @Id;",
                P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)));
            _tally.Existing("ApplicationStatusHistory", await _db.CountAsync(
                "SELECT COUNT(1) FROM dbo.ApplicationStatusHistory WHERE ApplicationId = @Id AND Category = N'Admission';",
                P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)));
        }

        // An untouched application with workflow rows already attached would
        // end up with contradictory data, so stop instead of guessing.
        private async Task EnsureNoPartialWorkflowAsync(TestApplicant applicant)
        {
            var partial =
                await _db.CountAsync("SELECT COUNT(1) FROM dbo.ExamPayments WHERE ApplicationId = @Id;",
                    P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)) +
                await _db.CountAsync("SELECT COUNT(1) FROM dbo.ExamScheduleSelections WHERE UserId = @Id;",
                    P("@Id", SqlDbType.UniqueIdentifier, applicant.UserId)) +
                await _db.CountAsync("SELECT COUNT(1) FROM dbo.ExamResults WHERE ApplicationId = @Id;",
                    P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)) +
                await _db.CountAsync("SELECT COUNT(1) FROM dbo.InterviewSchedules WHERE ApplicationId = @Id;",
                    P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId)) +
                await _db.CountAsync("SELECT COUNT(1) FROM dbo.AdmissionReservations WHERE ApplicationId = @Id;",
                    P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId));

            if (partial > 0)
            {
                throw new SeedAbortException(
                    $"Test applicant {applicant.Index} is still at Submitted but already has exam, payment, " +
                    "interview or reservation rows. Resolve that manually; nothing was saved.");
            }
        }

        // Attempt results follow the API's ExamScoring rule: Passed at or above
        // the passing score; below it, Retake while retakes remain, then Failed.
        private string Decide(decimal score, int attempt) =>
            score >= _passingScore ? "Passed" : attempt - 1 < _maxRetakes ? "Retake" : "Failed";

        private decimal Score(decimal value) =>
            Math.Round(Math.Min(_totalItems, Math.Max(0, value)), 2);

        private List<ExamAttempt> AttemptsFor(int index)
        {
            var span = _totalItems - _passingScore;
            var attempts = new List<ExamAttempt>();

            switch (index)
            {
                case 1:
                case 2:
                case 5:
                    var factor = index == 1 ? 0.4m : index == 2 ? 0.8m : 0.2m;
                    attempts.Add(new(1, "Passed", Score(_passingScore + span * factor), _pastScheduleDate));
                    break;

                case 3:
                    var total = _maxRetakes + 1;

                    for (var n = 1; n <= total; n++)
                    {
                        var score = Score(_passingScore * (0.5m + 0.4m * (n - 1) / total));
                        var date = _pastScheduleDate.AddDays(-7 * (total - n));
                        attempts.Add(new(n, n < total ? "Retake" : "Failed", score, date));
                    }

                    break;

                default:
                    attempts.Add(new(1, "Retake", Score(_passingScore * 0.9m), _pastScheduleDate));
                    break;
            }

            return attempts;
        }

        // Checked only for an applicant whose workflow is about to be written,
        // so a re-run over finished data never depends on the current rules.
        private void EnsureAttemptsFollowRules(IEnumerable<ExamAttempt> attempts)
        {
            foreach (var attempt in attempts)
            {
                if (Decide(attempt.Score, attempt.Number) != attempt.Result)
                {
                    throw new SeedAbortException(
                        "The configured exam scoring rules do not allow the planned exam results. Nothing was saved.");
                }
            }
        }

        private sealed record StatusStep(string To, string Remarks, Guid? By, DateTime At);

        private List<StatusStep> StepsFor(TestApplicant applicant)
        {
            const string test = " (BCAS TEST data)";

            var index = applicant.Index;
            var t = applicant.Plan;

            // DocumentsCleared is never assumed: the documents this applicant
            // actually has must allow it, as the API requires.
            if (!AllowsClearance(DocumentsFor(index).Select(d => (d.Type, d.Status))))
            {
                throw new SeedAbortException(
                    $"The planned documents of test applicant {index} do not allow DocumentsCleared. Nothing was saved.");
            }

            var steps = new List<StatusStep>
            {
                new("UnderReview", "Application is under review" + test, _admin, t.UnderReviewAt),
                new("PendingDocuments", "Documents requested from the applicant" + test, _admin, t.PendingDocumentsAt),
                new("DocumentsCompleted", "Every required document was uploaded" + test, _reviewer, t.DocumentsCompletedAt),
                new("DocumentsCleared", "Every required document was verified" + test, _reviewer, t.DocumentsClearedAt),
            };

            // The status moves a minute after the record that causes it, as the
            // API records the result or booking first and then updates the status.
            DateTime After(DateTime at) => at.AddMinutes(1);

            void Sitting(int attempt)
            {
                var sitting = t.Sittings[attempt - 1];

                steps.Add(new("ExamScheduled", "Applicant chose an exam schedule", null, After(sitting.SelectedAt)));
                steps.Add(new("ExamDone", "The applicant took the entrance exam" + test, _reviewer, sitting.ExamDoneAt));
            }

            DateTime Recorded(int attempt) => After(t.Sittings[attempt - 1].RecordedAt);

            Sitting(1);

            switch (index)
            {
                case 1:
                    steps.Add(new("Registration", "Entrance exam result: Passed" + test, _evaluator, Recorded(1)));
                    break;

                case 2:
                    steps.Add(new("Registration", "Entrance exam result: Passed" + test, _evaluator, Recorded(1)));
                    steps.Add(new("Approved", "Admission result after interview: Passed" + test,
                        _evaluator, After(t.Interview!.EvaluatedAt!.Value)));
                    break;

                case 3:
                    for (var n = 1; n < t.Attempts.Count; n++)
                    {
                        steps.Add(new("DocumentsCleared", "Entrance exam result: Retake" + test, _evaluator, Recorded(n)));
                        Sitting(n + 1);
                    }

                    steps.Add(new("Rejected", "Entrance exam result: Failed" + test, _evaluator, Recorded(t.Attempts.Count)));
                    break;

                case 4:
                    steps.Add(new("DocumentsCleared", "Entrance exam result: Retake" + test, _evaluator, Recorded(1)));
                    steps.Add(new("ExamScheduled", "Applicant chose an exam schedule", null, After(t.Retake!.SelectedAt)));
                    break;

                default:
                    steps.Add(new("Registration", "Entrance exam result: Passed" + test, _evaluator, Recorded(1)));
                    steps.Add(new("Rejected", "Admission result after interview: Failed" + test,
                        _evaluator, After(t.Interview!.EvaluatedAt!.Value)));
                    break;
            }

            // Every transition must be one the API's workflow would allow, and
            // the history must read forward in time from the submission.
            var from = "Submitted";
            var previous = t.SubmittedAt;

            foreach (var step in steps)
            {
                if (!IsAllowedTransition(from, step.To))
                {
                    throw new SeedAbortException(
                        $"Planned status step {from} to {step.To} is not allowed by the admission workflow. Nothing was saved.");
                }

                if (step.At < previous || step.At > _nowUtc)
                {
                    throw new SeedAbortException(
                        $"Planned status step {from} to {step.To} of test applicant {index} is out of chronological order. Nothing was saved.");
                }

                from = step.To;
                previous = step.At;
            }

            return steps;
        }

        // ------------------------------------------------------------------
        // Timeline
        // ------------------------------------------------------------------

        private void PlanTimelines()
        {
            foreach (var applicant in _applicants)
                applicant.Plan = BuildTimeline(applicant.Index);
        }

        // Works backwards from the exam slot being reused. Applicant 3 sits
        // an exam a week apart per attempt, so its submission is the earliest.
        // Per applicant, days are counted from the submission day:
        //   +0 submitted, +1 under review, +2 documents requested and uploaded,
        //   +3 documents verified and cleared, +4 payment uploaded and verified,
        //   +5 exam booked, +6 permit released, then the exam on or after +9.
        // After a passed exam: result the same day, interview scheduled and SF10
        // uploaded the next day, SF10 reviewed the day after, interview a day later.
        private Timeline BuildTimeline(int index)
        {
            var attempts = AttemptsFor(index);
            var firstExam = attempts[0].ExamDate;
            var lastExam = attempts[^1].ExamDate;
            var day = firstExam.AddDays(-(9 + index % 3));

            var sittings = new List<Sitting>();

            for (var i = 0; i < attempts.Count; i++)
            {
                // A retake is booked the day after the previous result.
                var previousExam = i == 0 ? day : attempts[i - 1].ExamDate;
                var start = AtLocal(attempts[i].ExamDate, _pastScheduleTime);

                sittings.Add(new Sitting(
                    SelectedAt: i == 0 ? Local(day.AddDays(5), 11) : Local(previousExam.AddDays(1), 10),
                    PermitReleasedAt: i == 0 ? Local(day.AddDays(6), 10) : Local(previousExam.AddDays(2), 10),
                    ExamDoneAt: start.AddHours(4),
                    RecordedAt: start.AddHours(6)));
            }

            // Applicant 4 failed its first sitting with a retake allowed and has
            // booked the next slot. A slot the seed did not create cannot have
            // been booked before it existed.
            RetakeBooking? retake = null;

            if (index == 4)
            {
                var booked = Local(lastExam.AddDays(1), 10);
                var slotExisted = _futureSaturdayCreatedAt.AddHours(1);

                retake = new RetakeBooking(booked > slotExisted ? booked : slotExisted, _futureSaturdayDate);
            }

            // Only applicants who passed the exam are interviewed.
            InterviewPlan? interview = null;

            if (index is 1 or 2 or 5)
            {
                var date = index == 1 ? _today.AddDays(7) : lastExam.AddDays(index == 2 ? 3 : 4);

                interview = new InterviewPlan(
                    Local(lastExam.AddDays(1), 10),
                    date,
                    index == 1 ? null : AtLocal(date, InterviewTime).AddMinutes(90));
            }

            var timeline = new Timeline
            {
                Day = day,
                AccountCreatedAt = Local(day.AddDays(-1), 15),
                SubmittedAt = Local(day, 9 + index, 20),
                UnderReviewAt = Local(day.AddDays(1), 9, 30),
                PendingDocumentsAt = Local(day.AddDays(2), 10),
                DocumentsCompletedAt = Local(day.AddDays(3), 9),
                DocumentsClearedAt = Local(day.AddDays(3), 14),
                PaymentUploadedAt = Local(day.AddDays(4), 10),
                PaymentVerifiedAt = Local(day.AddDays(4), 15),
                RescheduleRequestedAt = retake is null ? Local(day.AddDays(5), 15) : retake.SelectedAt.AddHours(5),
                Sf10UploadedAt = Local(lastExam.AddDays(1), 14),
                Sf10ReviewedAt = Local(lastExam.AddDays(2), 10),
                ScholarshipDay = day.AddDays(1),
                Attempts = attempts,
                Sittings = sittings,
                Retake = retake,
                Interview = interview,
                ReservationAt = index == 2 ? Local(lastExam.AddDays(4), 10) : null,
            };

            ValidateTimeline(index, timeline);

            return timeline;
        }

        // The plan is only worth seeding if it reads forward in time and every
        // event that has happened is in the past. Checked before anything is
        // written; a failure aborts the whole run.
        private void ValidateTimeline(int index, Timeline t)
        {
            var chain = new List<(string Step, DateTime At, bool Future)>
            {
                ("submission", t.SubmittedAt, false),
                ("review", t.UnderReviewAt, false),
                ("document request", t.PendingDocumentsAt, false),
                ("document upload", t.UploadedAt("PSA"), false),
                ("documents completed", t.DocumentsCompletedAt, false),
                ("document review", t.ReviewedAt("PSA"), false),
                ("documents cleared", t.DocumentsClearedAt, false),
                ("payment upload", t.PaymentUploadedAt, false),
                ("payment verification", t.PaymentVerifiedAt, false),
            };

            for (var i = 0; i < t.Sittings.Count; i++)
            {
                var sitting = t.Sittings[i];
                var start = AtLocal(t.Attempts[i].ExamDate, _pastScheduleTime);

                chain.Add(($"exam booking {i + 1}", sitting.SelectedAt, false));
                chain.Add(($"permit {i + 1}", sitting.PermitReleasedAt, false));
                chain.Add(($"exam {i + 1}", start, false));
                chain.Add(($"exam done {i + 1}", sitting.ExamDoneAt, false));
                chain.Add(($"result {i + 1}", sitting.RecordedAt, false));
            }

            if (t.Retake is not null)
            {
                chain.Add(("retake booking", t.Retake.SelectedAt, false));

                if (t.Retake.ExamDate != default)
                    chain.Add(("retake exam", t.Retake.ExamDate, true));
            }

            if (t.Interview is not null)
            {
                chain.Add(("interview scheduled", t.Interview.ScheduledAt, false));
                chain.Add(("SF10 upload", t.Sf10UploadedAt, false));
                chain.Add(("SF10 review", t.Sf10ReviewedAt, false));
                chain.Add(("interview", AtLocal(t.Interview.Date, InterviewTime), t.Interview.EvaluatedAt is null));

                if (t.Interview.EvaluatedAt is { } evaluated)
                    chain.Add(("interview result", evaluated, false));

                if (t.ReservationAt is { } reserved)
                    chain.Add(("reservation", reserved, false));
            }

            for (var i = 1; i < chain.Count; i++)
            {
                if (chain[i].At < chain[i - 1].At)
                {
                    throw new SeedAbortException(
                        $"The planned timeline of test applicant {index} puts '{chain[i].Step}' before " +
                        $"'{chain[i - 1].Step}'. Nothing was saved.");
                }
            }

            var future = chain.FirstOrDefault(e => !e.Future && e.At > _nowUtc);

            if (future.Step is not null)
            {
                throw new SeedAbortException(
                    $"The planned timeline of test applicant {index} puts '{future.Step}' in the future. Nothing was saved.");
            }

            if (ScholarshipTimes.For(t.ScholarshipDay).Decision > _nowUtc)
            {
                throw new SeedAbortException(
                    $"The planned scholarship timeline of test applicant {index} reaches into the future. Nothing was saved.");
            }
        }

        // Existing test documents may predate this timeline (older seed runs
        // stamped everything with the seed time). Clearing documents that were
        // uploaded after the clearance would be contradictory, so stop instead.
        private async Task EnsureDocumentsAllowClearanceAsync(TestApplicant applicant)
        {
            var documents = await _db.RowsAsync(
                """
                SELECT DocumentType, Status, UploadedAt, ReviewedAt
                FROM dbo.ApplicantDocuments WHERE UserId = @UserId;
                """,
                P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId));

            var t = applicant.Plan;

            var allowed = AllowsClearance(
                documents.Select(d => ((string)d["DocumentType"]!, (string)d["Status"]!)));

            var inOrder = documents
                .Where(d => ClearanceDocuments.Contains((string)d["DocumentType"]!))
                .All(d => (DateTime)d["UploadedAt"]! <= t.DocumentsCompletedAt
                    && d["ReviewedAt"] is DateTime reviewed && reviewed <= t.DocumentsClearedAt);

            if (!allowed || !inOrder)
            {
                throw new SeedAbortException(
                    $"The documents of test applicant {applicant.Index} do not allow DocumentsCleared at the planned " +
                    "date: ReportCard, IdPicture and PSA must be Verified, uploaded and reviewed before it. " +
                    "Resolve that manually; nothing was saved.");
            }
        }

        // The test account is created a day before its first application, not
        // at the moment the seed ran. Only ever moves a date earlier.
        private async Task BackdateAccountAsync(TestApplicant applicant)
        {
            var created = applicant.Plan.AccountCreatedAt;

            await _db.ExecAsync(
                "UPDATE dbo.Users SET CreatedAt = @At WHERE UserId = @UserId AND CreatedAt > @At;",
                P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                P("@At", SqlDbType.DateTime2, created));

            await _db.ExecAsync(
                "UPDATE dbo.ApplicantProfiles SET CreatedAt = @At WHERE UserId = @UserId AND CreatedAt > @At;",
                P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                P("@At", SqlDbType.DateTime2, created.AddMinutes(10)));
        }

        // Mirrors AdmissionWorkflowConstants in BCAS.Api.
        private static readonly string[] AdmissionSteps =
        [
            "Submitted", "UnderReview", "PendingDocuments", "DocumentsCompleted", "DocumentsCleared",
            "ExamScheduled", "ExamDone", "Registration", "Approved",
        ];

        private static bool IsAllowedTransition(string from, string to)
        {
            if (from is "Approved" or "Rejected" or "Retracted")
                return false;

            var index = Array.IndexOf(AdmissionSteps, from);

            if (index < 0)
                return false;

            return to == AdmissionSteps[index + 1]
                || to is "Rejected" or "Retracted"
                || (from == "ExamScheduled" && to == "DidNotTakeExam")
                || (from == "ExamDone" && to == "DocumentsCleared");
        }

        private async Task InsertPaymentAsync(TestApplicant applicant)
        {
            // Every applicant here is past document clearance and has an exam
            // booking, which the API only allows after a verified payment. The
            // proof is uploaded once the documents are cleared (a payable
            // status) and verified later; the row is last touched by that.
            var bytes = BuildTestPdf("BCAS TEST PAYMENT PROOF - NOT A REAL PAYMENT");

            await _db.ExecAsync(
                """
                INSERT INTO dbo.ExamPayments
                    (ApplicationId, UserId, PaymentType, Amount, ReferenceNumber, ProofFileName,
                     ProofContentType, ProofFileData, Status, InvoiceNumber, VerifiedByUserId, VerifiedAt,
                     ProofUploadedAt, CreatedAt, UpdatedAt)
                VALUES
                    (@ApplicationId, @UserId, N'QR Payment', @Amount, @Reference, @FileName,
                     N'application/pdf', @Data, N'Verified', @Invoice, @VerifiedBy, @VerifiedAt,
                     @UploadedAt, @UploadedAt, @VerifiedAt);
                """,
                P("@VerifiedAt", SqlDbType.DateTime2, applicant.Plan.PaymentVerifiedAt),
                P("@UploadedAt", SqlDbType.DateTime2, applicant.Plan.PaymentUploadedAt),
                P("@ApplicationId", SqlDbType.UniqueIdentifier, applicant.ApplicationId),
                P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                P("@Amount", SqlDbType.Decimal, _examFee, precision: 10, scale: 2),
                P("@Reference", SqlDbType.NVarChar, $"BCAS-TEST-REF-{applicant.Index:000}", 60),
                P("@FileName", SqlDbType.NVarChar, $"bcas-test-payment-proof-{applicant.Index}.pdf", 260),
                P("@Data", SqlDbType.VarBinary, bytes, -1),
                P("@Invoice", SqlDbType.NVarChar, $"BCAS-TEST-SI-{applicant.Index:000}", 50),
                P("@VerifiedBy", SqlDbType.UniqueIdentifier, _reviewer));

            _tally.Created("ExamPayments");
        }

        private async Task InsertSelectionAsync(TestApplicant applicant)
        {
            // Applicant 4 is waiting to retake: a fresh booking on a future slot,
            // permit not released yet. Everyone else took the exam already.
            var retaking = applicant.Index == 4;

            // One selection per applicant: the latest booking replaces any
            // earlier one. It follows the verified payment, and a released permit
            // follows the booking and precedes the exam.
            var selectedAt = retaking
                ? applicant.Plan.Retake!.SelectedAt
                : applicant.Plan.Sittings[^1].SelectedAt;
            DateTime? permitAt = retaking ? null : applicant.Plan.Sittings[^1].PermitReleasedAt;

            await _db.ExecAsync(
                """
                INSERT INTO dbo.ExamScheduleSelections
                    (UserId, ExamScheduleId, SelectedAt, ExamType, ExamStatus, IsPermitReleased,
                     PermitReleasedAt, PermitReleasedByUserId, ExamFee, InvoiceNumber)
                VALUES
                    (@UserId, @ScheduleId, @SelectedAt, N'Entrance Exam', @ExamStatus, @Released,
                     @PermitAt, @ReleasedBy, @Fee, @Invoice);
                """,
                P("@SelectedAt", SqlDbType.DateTime2, selectedAt),
                P("@PermitAt", SqlDbType.DateTime2, permitAt),
                P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                P("@ScheduleId", SqlDbType.Int, retaking ? _futureSaturdayScheduleId : _pastScheduleId),
                P("@ExamStatus", SqlDbType.NVarChar, retaking ? "Scheduled" : "ExamDone", 30),
                P("@Released", SqlDbType.Bit, !retaking),
                P("@ReleasedBy", SqlDbType.UniqueIdentifier, retaking ? null : _admin),
                P("@Fee", SqlDbType.Decimal, retaking ? null : _examFee, precision: 10, scale: 2),
                P("@Invoice", SqlDbType.NVarChar, retaking ? null : $"BCAS-TEST-SI-{applicant.Index:000}", 50));

            _tally.Created("ExamScheduleSelections");
        }

        private async Task InsertExamResultAsync(TestApplicant applicant, ExamAttempt attempt, int total)
        {
            await _db.ExecAsync(
                """
                INSERT INTO dbo.ExamResults
                    (ApplicationId, UserId, Attempt, Result, Score, Remarks, ExamDate, RecordedByUserId, RecordedAt)
                VALUES
                    (@ApplicationId, @UserId, @Attempt, @Result, @Score, @Remarks, @ExamDate, @RecordedBy, @RecordedAt);
                """,
                P("@RecordedAt", SqlDbType.DateTime2, applicant.Plan.Sittings[attempt.Number - 1].RecordedAt),
                P("@ApplicationId", SqlDbType.UniqueIdentifier, applicant.ApplicationId),
                P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                P("@Attempt", SqlDbType.Int, attempt.Number),
                P("@Result", SqlDbType.NVarChar, attempt.Result, 10),
                P("@Score", SqlDbType.Decimal, attempt.Score, precision: 5, scale: 2),
                P("@Remarks", SqlDbType.NVarChar, $"BCAS TEST: attempt {attempt.Number} of {total}.", 500),
                P("@ExamDate", SqlDbType.Date, attempt.ExamDate),
                P("@RecordedBy", SqlDbType.UniqueIdentifier, _evaluator));

            _tally.Created("ExamResults");
        }

        private async Task InsertInterviewAsync(TestApplicant applicant)
        {
            // Only applicants who passed the exam are interviewed. Applicant 1 is
            // waiting for a future interview; 2 and 5 were already evaluated.
            if (applicant.Index is not (1 or 2 or 5))
                return;

            // Scheduled the day after the passing result, for a date that had
            // not passed; a completed interview is evaluated after it took place.
            var plan = applicant.Plan.Interview!;
            var upcoming = applicant.Index == 1;
            var evaluation = applicant.Index == 2 ? "Passed" : "Failed";

            await _db.ExecAsync(
                """
                INSERT INTO dbo.InterviewSchedules
                    (ApplicationId, UserId, InterviewDate, InterviewTime, Location, Instructions,
                     Status, Evaluation, EvaluationNotes, ScheduledByUserId, ScheduledAt,
                     EvaluatedByUserId, EvaluatedAt)
                VALUES
                    (@ApplicationId, @UserId, @Date, @Time, @Location, @Instructions,
                     @Status, @Evaluation, @Notes, @ScheduledBy, @ScheduledAt,
                     @EvaluatedBy, @EvaluatedAt);
                """,
                P("@ScheduledAt", SqlDbType.DateTime2, plan.ScheduledAt),
                P("@EvaluatedAt", SqlDbType.DateTime2, plan.EvaluatedAt),
                P("@ApplicationId", SqlDbType.UniqueIdentifier, applicant.ApplicationId),
                P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                P("@Date", SqlDbType.Date, plan.Date),
                P("@Time", SqlDbType.Time, InterviewTime),
                P("@Location", SqlDbType.NVarChar, TestVenue, 200),
                P("@Instructions", SqlDbType.NVarChar, "BCAS TEST: no real interview takes place.", 500),
                P("@Status", SqlDbType.NVarChar, upcoming ? "Scheduled" : "Completed", 12),
                P("@Evaluation", SqlDbType.NVarChar, upcoming ? null : evaluation, 10),
                P("@Notes", SqlDbType.NVarChar,
                    upcoming ? null : $"BCAS TEST: interview evaluated {evaluation}.", 500),
                P("@ScheduledBy", SqlDbType.UniqueIdentifier, _evaluator),
                P("@EvaluatedBy", SqlDbType.UniqueIdentifier, upcoming ? null : _evaluator));

            _tally.Created("InterviewSchedules");
        }

        private async Task InsertReservationAsync(TestApplicant applicant)
        {
            // A reservation is only recorded for an Approved application.
            if (applicant.Index != 2)
                return;

            await _db.ExecAsync(
                """
                INSERT INTO dbo.AdmissionReservations
                    (ApplicationId, IsReserved, ReservationFee, Remarks, RecordedByUserId, RecordedAt)
                VALUES (@ApplicationId, 1, 2500.00, @Remarks, @RecordedBy, @RecordedAt);
                """,
                P("@RecordedAt", SqlDbType.DateTime2, applicant.Plan.ReservationAt),
                P("@ApplicationId", SqlDbType.UniqueIdentifier, applicant.ApplicationId),
                P("@Remarks", SqlDbType.NVarChar, "BCAS TEST: reservation recorded for test data only.", 500),
                P("@RecordedBy", SqlDbType.UniqueIdentifier, _admin));

            _tally.Created("AdmissionReservations");
        }

        private async Task InsertAdmissionHistoryAsync(TestApplicant applicant, List<StatusStep> steps)
        {
            var first = await _db.CountAsync(
                """
                SELECT COUNT(1) FROM dbo.ApplicationStatusHistory
                WHERE ApplicationId = @Id AND Category = N'Admission';
                """,
                P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId));

            // The initial Submitted row, logged by the applicant at creation.
            if (first == 0)
            {
                await InsertHistoryAsync(
                    applicant.ApplicationId, "Admission", null, "Submitted", null, null,
                    applicant.Plan.SubmittedAt);
            }
            else
            {
                // An existing row was stamped with the old submission time; it
                // moves with SubmittedAt so the later steps still follow it.
                await _db.ExecAsync(
                    """
                    UPDATE dbo.ApplicationStatusHistory SET ChangedAt = @At
                    WHERE ApplicationId = @Id AND Category = N'Admission'
                      AND FromStatus IS NULL AND ToStatus = N'Submitted';
                    """,
                    P("@Id", SqlDbType.UniqueIdentifier, applicant.ApplicationId),
                    P("@At", SqlDbType.DateTime2, applicant.Plan.SubmittedAt));

                _tally.Existing("ApplicationStatusHistory", first);
            }

            var from = "Submitted";

            foreach (var step in steps)
            {
                // Booking an exam slot is the applicant's own action.
                var changedBy = step.By ?? applicant.UserId;

                await InsertHistoryAsync(
                    applicant.ApplicationId, "Admission", from, step.To, step.Remarks, changedBy, step.At);

                from = step.To;
            }
        }

        private async Task InsertHistoryAsync(
            Guid applicationId, string category, string? from, string to, string? remarks,
            Guid? changedBy, DateTime changedAt)
        {
            // ApplicationStatusHistory has no FK on ApplicationId, so make sure
            // nothing but a test application can ever be written to it.
            if (!_testApplicationIds.Contains(applicationId))
            {
                throw new SeedAbortException(
                    "A status history row was about to be written for an application that is not a test application. Nothing was saved.");
            }

            await _db.ExecAsync(
                """
                INSERT INTO dbo.ApplicationStatusHistory
                    (ApplicationId, Category, FromStatus, ToStatus, Remarks, ChangedByUserId, ChangedAt)
                VALUES
                    (@ApplicationId, @Category, @From, @To, @Remarks, @ChangedBy, @ChangedAt);
                """,
                P("@ApplicationId", SqlDbType.UniqueIdentifier, applicationId),
                P("@Category", SqlDbType.NVarChar, category, 20),
                P("@From", SqlDbType.NVarChar, from, 30),
                P("@To", SqlDbType.NVarChar, to, 30),
                P("@Remarks", SqlDbType.NVarChar, remarks, 1000),
                P("@ChangedBy", SqlDbType.UniqueIdentifier, changedBy),
                P("@ChangedAt", SqlDbType.DateTime2, changedAt));

            _tally.Created("ApplicationStatusHistory");
        }

        // ------------------------------------------------------------------
        // ExamRescheduleRequests
        // ------------------------------------------------------------------

        private async Task SeedRescheduleRequestsAsync()
        {
            _tally.Touch("ExamRescheduleRequests");

            // At most one Pending request per user (filtered unique index); a
            // Pending one only for the applicant who holds a future booking.
            var plans = new (int Index, string Status, string Reason)[]
            {
                (1, "Approved", "BCAS TEST: asked to move the exam to a later date because of a school event."),
                (2, "Rejected", "BCAS TEST: asked to move the exam, but the requested date was not available."),
                (4, "Pending", "BCAS TEST: asked to move the retake to another date."),
            };

            foreach (var plan in plans)
            {
                var applicant = _applicants[plan.Index - 1];

                var exists = await _db.CountAsync(
                    "SELECT COUNT(1) FROM dbo.ExamRescheduleRequests WHERE UserId = @UserId AND Reason = @Reason;",
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                    P("@Reason", SqlDbType.NVarChar, plan.Reason, 500));

                if (exists > 0)
                {
                    _tally.Existing("ExamRescheduleRequests");
                    continue;
                }

                if (plan.Status == "Pending")
                {
                    var pending = await _db.CountAsync(
                        "SELECT COUNT(1) FROM dbo.ExamRescheduleRequests WHERE UserId = @UserId AND Status = N'Pending';",
                        P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId));

                    if (pending > 0)
                    {
                        _tally.Existing("ExamRescheduleRequests");
                        continue;
                    }
                }

                // Asked after the slot was booked and, for applicants 1 and 2, before
                // the exam; applicant 4's is about the retake slot it booked.
                await _db.ExecAsync(
                    """
                    INSERT INTO dbo.ExamRescheduleRequests (UserId, Reason, Status, SubmittedAt)
                    VALUES (@UserId, @Reason, @Status, @SubmittedAt);
                    """,
                    P("@SubmittedAt", SqlDbType.DateTime2, applicant.Plan.RescheduleRequestedAt),
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                    P("@Reason", SqlDbType.NVarChar, plan.Reason, 500),
                    P("@Status", SqlDbType.NVarChar, plan.Status, 20));

                _tally.Created("ExamRescheduleRequests");
            }
        }

        // ------------------------------------------------------------------
        // Scholarships
        // ------------------------------------------------------------------

        private sealed record ScholarshipPlan(
            string ScholarshipName,
            decimal GradeAverage,
            string Status,
            bool Screened,
            bool ExamPassed,
            bool ExamFailed,
            bool Interviewed,
            bool Decided);

        // One scholarship application per applicant (an API rule). The mix covers
        // every stage a record can sit at: a decision-ready Result, an Approved
        // grant, a Rejected after a failed scholarship exam, a screened one and a
        // fresh Submitted one.
        private static ScholarshipPlan ScholarshipFor(int index) => index switch
        {
            1 => new("Academic Excellence Scholarship", 93.25m, "Result", true, true, false, true, false),
            2 => new("Financial Need Grant", 86.50m, "Approved", true, true, false, true, true),
            3 => new("Athletic Scholarship", 78.00m, "Rejected", true, false, true, false, false),
            4 => new("Academic Excellence Scholarship", 91.00m, "EligibilityScreening", true, false, false, false, false),
            _ => new("Financial Need Grant", 84.00m, "Submitted", false, false, false, false, false),
        };

        private static readonly string[] ScholarshipSteps =
            ["Submitted", "DocumentsVerified", "EligibilityScreening", "Evaluation", "Result"];

        private async Task SeedScholarshipsAsync()
        {
            foreach (var table in new[]
            {
                "ScholarshipApplications", "ScholarshipEligibilityScreenings", "ScholarshipExamResults",
                "ScholarshipInterviewEvaluations", "ScholarshipFinalDecisions",
            })
            {
                _tally.Touch(table);
            }

            var slotsTaken = 0;

            foreach (var applicant in _applicants)
            {
                var existing = await _db.CountAsync(
                    "SELECT COUNT(1) FROM dbo.ScholarshipApplications WHERE UserId = @UserId;",
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId));

                if (existing > 0)
                {
                    _tally.Existing("ScholarshipApplications", existing);
                    continue;
                }

                var level = applicant.YearLevel switch
                {
                    "Grade 7" => "Grade 7",
                    "Grade 11" => "Grade 11",
                    "1st Year" => "First Year College",
                    _ => null,
                };

                // LevelApplied only allows the three scholarship levels.
                if (level is null)
                    continue;

                var plan = ScholarshipFor(applicant.Index);

                var scholarship = await _db.RowsAsync(
                    """
                    SELECT ScholarshipId, ScholarshipType, IsActive, RemainingSlots, MinimumGradeAverage
                    FROM dbo.Scholarships WHERE Name = @Name;
                    """,
                    P("@Name", SqlDbType.NVarChar, plan.ScholarshipName, 200));

                if (scholarship.Count != 1 || !(bool)scholarship[0]["IsActive"]!)
                {
                    throw new SeedAbortException(
                        $"Scholarship '{plan.ScholarshipName}' was not found as one active scholarship. Nothing was saved.");
                }

                var minimum = scholarship[0]["MinimumGradeAverage"] as decimal?;

                if (minimum is not null && plan.GradeAverage < minimum)
                {
                    throw new SeedAbortException(
                        $"The planned grade average is below the minimum for '{plan.ScholarshipName}'. Nothing was saved.");
                }

                var scholarshipId = (int)scholarship[0]["ScholarshipId"]!;

                // The API takes a slot when an application is submitted, and gives it
                // back when the application is Rejected. A Rejected one nets to no
                // change, so only the others reduce RemainingSlots - and only if a
                // slot is free (otherwise the API would have waitlisted it).
                if (plan.Status != "Rejected")
                {
                    var reserved = await _db.ExecAsync(
                        """
                        UPDATE dbo.Scholarships SET RemainingSlots = RemainingSlots - 1
                        WHERE ScholarshipId = @Id AND IsActive = 1 AND RemainingSlots > 0;
                        """,
                        P("@Id", SqlDbType.Int, scholarshipId));

                    if (reserved != 1)
                    {
                        throw new SeedAbortException(
                            $"Scholarship '{plan.ScholarshipName}' has no free slot for the test data. Nothing was saved.");
                    }

                    slotsTaken++;
                }
                else if ((int)scholarship[0]["RemainingSlots"]! <= 0)
                {
                    throw new SeedAbortException(
                        $"Scholarship '{plan.ScholarshipName}' has no free slot for the test data. Nothing was saved.");
                }

                // Filed the day after the admission application, consent given
                // as it was submitted, last updated by its latest stage.
                var times = ScholarshipTimes.For(applicant.Plan.ScholarshipDay);

                var created = await _db.RowsAsync(
                    """
                    INSERT INTO dbo.ScholarshipApplications
                        (UserId, ScholarshipId, ScholarshipType, GradeAverage, Status, LevelApplied,
                         ApplicantFullName, SchoolLastAttended, GuardianRole, GuardianName, GuardianContact,
                         GuardianEmail, ConsentTerms, ConsentParticipation, ConsentCertification, ConsentedAt,
                         SubmittedAt, UpdatedAt)
                    OUTPUT inserted.ApplicationId
                    VALUES
                        (@UserId, @ScholarshipId, @Type, @Grade, @Status, @Level,
                         @FullName, N'BCAS Test Elementary School', N'Parent', @Guardian, @Contact,
                         @GuardianEmail, 1, 1, 1, @SubmittedAt,
                         @SubmittedAt, @UpdatedAt);
                    """,
                    P("@SubmittedAt", SqlDbType.DateTime2, times.Submitted),
                    P("@UpdatedAt", SqlDbType.DateTime2, ScholarshipLastAt(plan, times)),
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                    P("@ScholarshipId", SqlDbType.Int, scholarshipId),
                    P("@Type", SqlDbType.NVarChar, (string)scholarship[0]["ScholarshipType"]!, 100),
                    P("@Grade", SqlDbType.Decimal, plan.GradeAverage, precision: 5, scale: 2),
                    P("@Status", SqlDbType.NVarChar, plan.Status, 30),
                    P("@Level", SqlDbType.NVarChar, level, 30),
                    P("@FullName", SqlDbType.NVarChar, applicant.Name, 200),
                    P("@Guardian", SqlDbType.NVarChar, $"BCAS Test Guardian {applicant.Index}", 200),
                    P("@Contact", SqlDbType.NVarChar, $"+63900000010{applicant.Index}", 50),
                    P("@GuardianEmail", SqlDbType.NVarChar,
                        $"bcas.test.guardian{applicant.Index}@{TestEmailDomain}", 256));

                var scholarshipApplicationId = (Guid)created[0]["ApplicationId"]!;

                _testApplicationIds.Add(scholarshipApplicationId);
                _tally.Created("ScholarshipApplications");

                await SeedScholarshipStagesAsync(applicant, plan, scholarshipApplicationId, times);
            }

            if (slotsTaken > 0)
            {
                _notes.Add(
                    $"Scholarships.RemainingSlots: reduced by {slotsTaken} in total, the same one-slot-per-submitted-application " +
                    "rule the API applies (a Rejected application nets to zero).");
            }
        }

        // When the scholarship application was last touched: the stage it sits
        // at, or the exam failure / final decision that closed it.
        private static DateTime ScholarshipLastAt(ScholarshipPlan plan, ScholarshipTimes times) => plan.Status switch
        {
            "Submitted" => times.Submitted,
            "EligibilityScreening" => times.Screening,
            "Rejected" => times.Exam.AddHours(1),
            "Approved" => times.Decision,
            _ => times.Stages["Result"],
        };

        private async Task SeedScholarshipStagesAsync(
            TestApplicant applicant, ScholarshipPlan plan, Guid applicationId, ScholarshipTimes times)
        {
            var id = P("@Id", SqlDbType.UniqueIdentifier, applicationId);

            if (plan.Screened)
            {
                await _db.ExecAsync(
                    """
                    INSERT INTO dbo.ScholarshipEligibilityScreenings
                        (ApplicationId, Verdict, Remarks, EvaluatedByUserId, EvaluatedAt)
                    VALUES (@Id, N'Qualified', @Remarks, @By, @At);
                    """,
                    id,
                    P("@At", SqlDbType.DateTime2, times.Screening),
                    P("@Remarks", SqlDbType.NVarChar, "BCAS TEST: meets the minimum grade average.", 1000),
                    P("@By", SqlDbType.UniqueIdentifier, _evaluator));

                _tally.Created("ScholarshipEligibilityScreenings");
            }

            if (plan.ExamPassed || plan.ExamFailed)
            {
                await _db.ExecAsync(
                    """
                    INSERT INTO dbo.ScholarshipExamResults
                        (ApplicationId, Result, Score, Remarks, RecordedByUserId, RecordedAt)
                    VALUES (@Id, @Result, @Score, @Remarks, @By, @At);
                    """,
                    P("@At", SqlDbType.DateTime2, times.Exam),
                    P("@Id", SqlDbType.UniqueIdentifier, applicationId),
                    P("@Result", SqlDbType.NVarChar, plan.ExamPassed ? "Passed" : "Failed", 10),
                    P("@Score", SqlDbType.Decimal, plan.ExamPassed ? 80m + 8m * applicant.Index : 54m, precision: 5, scale: 2),
                    P("@Remarks", SqlDbType.NVarChar, "BCAS TEST: scholarship exam result.", 500),
                    P("@By", SqlDbType.UniqueIdentifier, _evaluator));

                _tally.Created("ScholarshipExamResults");
            }

            if (plan.Interviewed)
            {
                await _db.ExecAsync(
                    """
                    INSERT INTO dbo.ScholarshipInterviewEvaluations
                        (ApplicationId, InterviewScore, EssayScore, Notes, EvaluatedByUserId, EvaluatedAt)
                    VALUES (@Id, @Interview, @Essay, @Notes, @By, @At);
                    """,
                    P("@At", SqlDbType.DateTime2, times.Interview),
                    P("@Id", SqlDbType.UniqueIdentifier, applicationId),
                    P("@Interview", SqlDbType.Decimal, 84m + applicant.Index, precision: 5, scale: 2),
                    P("@Essay", SqlDbType.Decimal, 82m + applicant.Index, precision: 5, scale: 2),
                    P("@Notes", SqlDbType.NVarChar, "BCAS TEST: interview and essay scored.", 500),
                    P("@By", SqlDbType.UniqueIdentifier, _evaluator));

                _tally.Created("ScholarshipInterviewEvaluations");
            }

            if (plan.Decided)
            {
                await _db.ExecAsync(
                    """
                    INSERT INTO dbo.ScholarshipFinalDecisions
                        (ApplicationId, Decision, Remarks, DecidedByUserId, DecidedAt)
                    VALUES (@Id, N'Approved', @Remarks, @By, @At);
                    """,
                    P("@At", SqlDbType.DateTime2, times.Decision),
                    P("@Id", SqlDbType.UniqueIdentifier, applicationId),
                    P("@Remarks", SqlDbType.NVarChar, "BCAS TEST: scholarship granted.", 1000),
                    P("@By", SqlDbType.UniqueIdentifier, _academicHead));

                _tally.Created("ScholarshipFinalDecisions");
            }

            // Status history in the order the API records it, up to the current status.
            await InsertHistoryAsync(
                applicationId, "Scholarship", null, "Submitted", null, null, times.Submitted);

            // The evaluator's stage-by-stage moves, ending where the application now is
            // (a decision or a failed exam adds one final step below).
            var lastStage = plan.Status switch
            {
                "Submitted" => "Submitted",
                "EligibilityScreening" => "EligibilityScreening",
                "Rejected" => "Evaluation",
                _ => "Result",
            };

            var from = "Submitted";

            foreach (var to in ScholarshipSteps.Skip(1))
            {
                if (lastStage == "Submitted" || Array.IndexOf(ScholarshipSteps, to) > Array.IndexOf(ScholarshipSteps, lastStage))
                    break;

                await InsertHistoryAsync(
                    applicationId, "Scholarship", from, to, null, _evaluator, times.Stages[to]);

                from = to;
            }

            if (plan.Status == "Approved")
            {
                await InsertHistoryAsync(
                    applicationId, "Scholarship", from, "Approved", "BCAS TEST: scholarship granted.",
                    _academicHead, times.Decision);
            }
            else if (plan.Status == "Rejected")
            {
                // The exam result is recorded first and closes the scholarship an hour later.
                await InsertHistoryAsync(
                    applicationId, "Scholarship", from, "Rejected",
                    "Scholarship exam not passed. Proceed with the regular admission process.",
                    _evaluator, times.Exam.AddHours(1));
            }
        }

        // ------------------------------------------------------------------
        // Notifications, preferences, inquiries
        // ------------------------------------------------------------------

        private sealed record NotificationPlan(string EventType, string Title, string Body, bool IsRead, DateTime At);

        // Each notification is stamped a couple of minutes after the event it
        // announces, taken from the applicant's timeline.
        private static IReadOnlyList<NotificationPlan> NotificationsFor(TestApplicant applicant)
        {
            var t = applicant.Plan;
            var scholarship = ScholarshipTimes.For(t.ScholarshipDay);

            NotificationPlan N(string type, string title, string body, bool read, DateTime eventAt) =>
                new(type, $"[BCAS TEST] {title}", $"{body} (BCAS TEST data - not a real message.)", read,
                    eventAt.AddMinutes(2));

            DateTime Result(int attempt) => t.Sittings[attempt - 1].RecordedAt;

            var received = N("ApplicationReceived", "Application received",
                "We received your admission application.", true, t.SubmittedAt);

            return applicant.Index switch
            {
                1 => [received,
                      N("ExamPermitAvailable", "Exam permit available", "Your entrance exam permit is ready.", true,
                          t.Sittings[0].PermitReleasedAt),
                      N("ExamResult", "Entrance exam result: Passed", "You passed the entrance exam.", true, Result(1)),
                      N("InterviewSchedule", "Interview scheduled", "Your admission interview has been scheduled.", false,
                          t.Interview!.ScheduledAt)],
                2 => [received,
                      N("ExamResult", "Entrance exam result: Passed", "You passed the entrance exam.", true, Result(1)),
                      N("EnrollmentInstruction", "Proceed to enrollment", "You passed the admission interview. Proceed to enrollment.", false,
                          t.Interview!.EvaluatedAt!.Value),
                      N("ScholarshipResult", "Scholarship result: Approved", "Your scholarship application was approved.", false,
                          scholarship.Decision)],
                3 => [received,
                      N("ExamResult", "Entrance exam result: Retake", "You need to retake the entrance exam.", true, Result(1)),
                      N("ExamResult", "Entrance exam result: Failed", "You did not pass the entrance exam.", false,
                          Result(t.Sittings.Count)),
                      N("ScholarshipResult", "Scholarship exam not passed", "You did not pass the scholarship exam.", false,
                          scholarship.Exam.AddHours(1))],
                4 => [received,
                      N("PaymentReview", "Payment verified", "Your entrance exam payment was verified.", true,
                          t.PaymentVerifiedAt),
                      N("ExamResult", "Entrance exam result: Retake", "You need to retake the entrance exam.", true, Result(1)),
                      N("ExamSchedule", "Exam schedule confirmed", "Your retake is scheduled. Check your exam permit.", false,
                          t.Retake!.SelectedAt)],
                _ => [received,
                      N("ExamResult", "Entrance exam result: Passed", "You passed the entrance exam.", true, Result(1)),
                      N("DocumentFlagged", "A document was flagged", "Your SF10 needs to be uploaded again.", false,
                          t.Sf10ReviewedAt),
                      N("ApplicationResult", "Application result", "Your admission application was not accepted.", false,
                          t.Interview!.EvaluatedAt!.Value)],
            };
        }

        private async Task SeedNotificationsAsync()
        {
            _tally.Touch("Notifications");

            foreach (var applicant in _applicants)
            {
                var plans = NotificationsFor(applicant);

                for (var i = 0; i < plans.Count; i++)
                {
                    var plan = plans[i];

                    var exists = await _db.CountAsync(
                        """
                        SELECT COUNT(1) FROM dbo.Notifications
                        WHERE UserId = @UserId AND EventType = @Type AND Title = @Title;
                        """,
                        P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                        P("@Type", SqlDbType.NVarChar, plan.EventType, 30),
                        P("@Title", SqlDbType.NVarChar, plan.Title, 200));

                    if (exists > 0)
                    {
                        _tally.Existing("Notifications");
                        continue;
                    }

                    await _db.ExecAsync(
                        """
                        INSERT INTO dbo.Notifications (UserId, EventType, Title, Body, IsRead, CreatedAt)
                        VALUES (@UserId, @Type, @Title, @Body, @Read, @At);
                        """,
                        P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                        P("@Type", SqlDbType.NVarChar, plan.EventType, 30),
                        P("@Title", SqlDbType.NVarChar, plan.Title, 200),
                        P("@Body", SqlDbType.NVarChar, plan.Body, 2000),
                        P("@Read", SqlDbType.Bit, plan.IsRead),
                        P("@At", SqlDbType.DateTime2, plan.At));

                    _tally.Created("Notifications");
                }
            }
        }

        private async Task SeedNotificationPreferencesAsync()
        {
            _tally.Touch("NotificationPreferences");

            // NotificationType values come from the API's NotificationEventTypes.
            var plans = new (int Index, string Type, bool Enabled)[]
            {
                (1, "ExamReminder", false),
                (2, "Announcement", false),
                (5, "MissingDocumentReminder", false),
            };

            foreach (var plan in plans)
            {
                var applicant = _applicants[plan.Index - 1];

                var exists = await _db.CountAsync(
                    """
                    SELECT COUNT(1) FROM dbo.NotificationPreferences
                    WHERE UserId = @UserId AND NotificationType = @Type;
                    """,
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                    P("@Type", SqlDbType.NVarChar, plan.Type, 30));

                if (exists > 0)
                {
                    _tally.Existing("NotificationPreferences");
                    continue;
                }

                await _db.ExecAsync(
                    """
                    INSERT INTO dbo.NotificationPreferences (UserId, NotificationType, IsEnabled)
                    VALUES (@UserId, @Type, @Enabled);
                    """,
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                    P("@Type", SqlDbType.NVarChar, plan.Type, 30),
                    P("@Enabled", SqlDbType.Bit, plan.Enabled));

                _tally.Created("NotificationPreferences");
            }
        }

        private sealed record InquiryPlan(
            int Index, string Subject, bool Closed, bool UnreadForApplicant, bool UnreadForStaff,
            string ApplicantMessage, string? StaffReply, DateTime AskedAt, DateTime? RepliedAt);

        private async Task SeedInquiriesAsync()
        {
            _tally.Touch("InquiryThreads");
            _tally.Touch("InquiryMessages");

            // Each question follows the event it is about: the interview being
            // scheduled, the interview result, the final failed exam.
            var asked1 = _applicants[0].Plan.Interview!.ScheduledAt.AddHours(3);
            var asked2 = _applicants[1].Plan.Interview!.EvaluatedAt!.Value.AddHours(3);
            var asked3 = _applicants[2].Plan.Sittings[^1].RecordedAt.AddHours(20);

            var plans = new InquiryPlan[]
            {
                new(1, "[BCAS TEST] Question about my interview schedule", false, true, false,
                    "BCAS TEST: Can I bring a guardian to the interview?",
                    "BCAS TEST: Yes, one guardian may accompany you.", asked1, asked1.AddHours(20)),
                new(2, "[BCAS TEST] Enrollment requirements", true, false, false,
                    "BCAS TEST: What should I bring when I enroll?",
                    "BCAS TEST: Bring your original documents. Closing this thread.", asked2, asked2.AddHours(20)),
                new(3, "[BCAS TEST] Can my exam result be reviewed?", false, false, true,
                    "BCAS TEST: May I ask for my exam result to be reviewed?", null, asked3, null),
            };

            foreach (var plan in plans)
            {
                var applicant = _applicants[plan.Index - 1];

                var existing = await _db.RowsAsync(
                    "SELECT ThreadId FROM dbo.InquiryThreads WHERE UserId = @UserId AND Subject = @Subject;",
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                    P("@Subject", SqlDbType.NVarChar, plan.Subject, 200));

                if (existing.Count > 0)
                {
                    _tally.Existing("InquiryThreads");
                    _tally.Existing("InquiryMessages", await _db.CountAsync(
                        "SELECT COUNT(1) FROM dbo.InquiryMessages WHERE ThreadId = @Id;",
                        P("@Id", SqlDbType.UniqueIdentifier, (Guid)existing[0]["ThreadId"]!)));
                    continue;
                }

                var threadId = (Guid)(await _db.ScalarAsync(
                    """
                    INSERT INTO dbo.InquiryThreads
                        (UserId, Subject, Status, HasUnreadForApplicant, HasUnreadForStaff, CreatedAt, UpdatedAt)
                    OUTPUT inserted.ThreadId
                    VALUES (@UserId, @Subject, @Status, @UnreadApplicant, @UnreadStaff,
                            @AskedAt, @UpdatedAt);
                    """,
                    P("@UserId", SqlDbType.UniqueIdentifier, applicant.UserId),
                    P("@Subject", SqlDbType.NVarChar, plan.Subject, 200),
                    P("@Status", SqlDbType.NVarChar, plan.Closed ? "Closed" : "Open", 20),
                    P("@UnreadApplicant", SqlDbType.Bit, plan.UnreadForApplicant),
                    P("@UnreadStaff", SqlDbType.Bit, plan.UnreadForStaff),
                    P("@AskedAt", SqlDbType.DateTime2, plan.AskedAt),
                    P("@UpdatedAt", SqlDbType.DateTime2, plan.RepliedAt ?? plan.AskedAt)))!;

                _tally.Created("InquiryThreads");

                await InsertInquiryMessageAsync(threadId, applicant.UserId, false, plan.ApplicantMessage, plan.AskedAt);

                if (plan.StaffReply is not null && plan.RepliedAt is { } repliedAt)
                    await InsertInquiryMessageAsync(threadId, _inquiryStaff, true, plan.StaffReply, repliedAt);
            }
        }

        private async Task InsertInquiryMessageAsync(
            Guid threadId, Guid senderId, bool fromStaff, string body, DateTime sentAt)
        {
            await _db.ExecAsync(
                """
                INSERT INTO dbo.InquiryMessages (ThreadId, SenderUserId, IsFromStaff, Body, CreatedAt)
                VALUES (@ThreadId, @Sender, @FromStaff, @Body, @SentAt);
                """,
                P("@ThreadId", SqlDbType.UniqueIdentifier, threadId),
                P("@Sender", SqlDbType.UniqueIdentifier, senderId),
                P("@FromStaff", SqlDbType.Bit, fromStaff),
                P("@Body", SqlDbType.NVarChar, body, 2000),
                P("@SentAt", SqlDbType.DateTime2, sentAt));

            _tally.Created("InquiryMessages");
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static SqlParameter P(
            string name, SqlDbType type, object? value, int size = 0,
            byte precision = 0, byte scale = 0)
        {
            var parameter = new SqlParameter(name, type)
            {
                Value = value ?? DBNull.Value
            };

            if (size != 0)
                parameter.Size = size;

            if (precision != 0)
            {
                parameter.Precision = precision;
                parameter.Scale = scale;
            }

            return parameter;
        }

        // A tiny, valid one-page PDF. The first bytes are "%PDF-", which is what
        // the API checks, and the page text says plainly that it is test data.
        private static byte[] BuildTestPdf(string text)
        {
            var safe = text.Replace("(", "").Replace(")", "").Replace("\\", "");
            var stream = $"BT /F1 10 Tf 10 50 Td ({safe}) Tj ET";

            var objects = new[]
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 420 100] /Contents 4 0 R " +
                    "/Resources << /Font << /F1 5 0 R >> >> >>",
                $"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            };

            var builder = new StringBuilder("%PDF-1.4\n");
            var offsets = new List<int>();

            for (var i = 0; i < objects.Length; i++)
            {
                offsets.Add(builder.Length);
                builder.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            }

            var xref = builder.Length;

            builder.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");

            foreach (var offset in offsets)
                builder.Append($"{offset:0000000000} 00000 n \n");

            builder.Append(
                $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");

            return Encoding.ASCII.GetBytes(builder.ToString());
        }
    }
}

/// <summary>
/// Thrown only by the seeder's own validation checks. Its message is written
/// by this code, holds no data from the database, and is safe to show the
/// caller. Anything else that goes wrong is reported generically.
/// </summary>
internal sealed class SeedAbortException : Exception
{
    public SeedAbortException(string message)
        : base(message)
    {
    }
}

public record SeedTableCount(string Table, int Existing, int Created);

public record CompleteSeedResult(
    IReadOnlyList<SeedTableCount> Tables,
    IReadOnlyList<string> Notes);
