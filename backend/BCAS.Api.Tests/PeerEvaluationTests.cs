using System.IO.Compression;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BCAS.Api.Tests;

/// <summary>The changes that came out of the November 14 peer evaluation.</summary>
public class PeerEvaluationTests
{
    // ---- Exam permit authenticity ------------------------------------------------------------------------------

    [Fact]
    public void A_permit_code_is_stable_and_looks_like_XXXX_XXXX()
    {
        var user = Guid.NewGuid();

        var first = PermitAuthenticity.CodeFor(user, "EP-000018");

        Assert.Equal(first, PermitAuthenticity.CodeFor(user, "EP-000018"));
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", first);
    }

    [Fact]
    public void A_permit_code_depends_on_the_holder_and_the_permit_number()
    {
        var user = Guid.NewGuid();
        var code = PermitAuthenticity.CodeFor(user, "EP-000018");

        Assert.NotEqual(code, PermitAuthenticity.CodeFor(Guid.NewGuid(), "EP-000018"));
        Assert.NotEqual(code, PermitAuthenticity.CodeFor(user, "EP-000019"));
    }

    [Fact]
    public void A_typed_code_matches_whatever_its_spacing_and_case_but_a_wrong_one_does_not()
    {
        var user = Guid.NewGuid();
        var code = PermitAuthenticity.CodeFor(user, "EP-000018");

        Assert.True(PermitAuthenticity.Matches(user, "EP-000018", code));
        Assert.True(PermitAuthenticity.Matches(user, "ep-000018", code.ToLowerInvariant().Replace("-", " ")));
        Assert.False(PermitAuthenticity.Matches(user, "EP-000018", "AAAA-AAAA"));
        Assert.False(PermitAuthenticity.Matches(user, "EP-000018", ""));
        Assert.False(PermitAuthenticity.Matches(user, "EP-000018", null));
        Assert.False(PermitAuthenticity.Matches(Guid.NewGuid(), "EP-000018", code));
    }

    // ---- The Academic Head can schedule an interview before the result is released ----------------------------

    private static InterviewQueueItem Passed(string status, bool awaiting) => new()
    {
        ApplicationId = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        ApplicantName = "Test Applicant",
        Department = "College",
        CourseAppliedFor = "BSIT",
        ApplicationStatus = status,
        AwaitingResultRelease = awaiting,
    };

    private static ScheduleInterviewRequest Request() => new()
    {
        InterviewDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
        InterviewTime = new TimeOnly(9, 0),
        Location = "Registrar office",
    };

    private static InterviewService Service(FakeInterviews repository) =>
        new(repository, null!, null!, null!, null!, NullLogger<InterviewService>.Instance);

    [Fact]
    public async Task An_interview_can_be_scheduled_while_the_passed_result_is_still_to_be_released_and_nobody_is_told_yet()
    {
        var repository = new FakeInterviews(Passed("ExamDone", awaiting: true));

        // The notifier and the user repository are null on purpose: scheduling before the release must not touch them.
        var result = await Service(repository).ScheduleAsync(repository.Item.ApplicationId, Request(), Guid.NewGuid());

        Assert.Equal(1, repository.Scheduled);
        Assert.True(result.AwaitingResultRelease);
    }

    [Fact]
    public async Task An_interview_cannot_be_scheduled_for_an_applicant_who_has_not_passed()
    {
        var repository = new FakeInterviews(Passed("ExamDone", awaiting: false));

        await Assert.ThrowsAsync<AdmissionStepException>(() => Service(repository).ScheduleAsync(repository.Item.ApplicationId, Request(), Guid.NewGuid()));

        Assert.Equal(0, repository.Scheduled);
    }

    [Fact]
    public async Task The_interview_result_cannot_be_recorded_until_the_exam_result_is_released()
    {
        var item = Passed("ExamDone", awaiting: true);
        item.InterviewDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        var repository = new FakeInterviews(item);

        await Assert.ThrowsAsync<AdmissionStepException>(() =>
            Service(repository).EvaluateAsync(item.ApplicationId, new EvaluateInterviewRequest { Evaluation = "Passed" }, Guid.NewGuid()));
    }

    // ---- Report files carry the school's letterhead ------------------------------------------------------------

    private static string SheetOf(byte[] workbook)
    {
        using var archive = new ZipArchive(new MemoryStream(workbook));
        using var reader = new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public void A_report_file_starts_with_the_letterhead_and_then_the_table()
    {
        var sheet = SheetOf(XlsxWriter.Write(
            "Test",
            new[] { "Name", "Grade level" },
            new List<IReadOnlyList<string>> { new[] { "Ana Cruz", "Grade 7" } },
            XlsxWriter.Letterhead("Exam Roster", new DateTime(2026, 11, 14))));

        Assert.Contains("Batangas College of Arts and Sciences, Inc.", sheet);
        Assert.Contains("Exam Roster", sheet);
        Assert.Contains("Generated November 14, 2026", sheet);
        // four letterhead rows, a blank row, then the header row on row 6 and the first applicant on row 7
        Assert.Contains("<c r=\"A6\" t=\"inlineStr\"><is><t xml:space=\"preserve\">Name</t>", sheet);
        Assert.Contains("<c r=\"A7\" t=\"inlineStr\"><is><t xml:space=\"preserve\">Ana Cruz</t>", sheet);
    }

    [Fact]
    public void A_report_file_without_a_letterhead_is_laid_out_as_before()
    {
        var sheet = SheetOf(XlsxWriter.Write("Test", new[] { "Name" }, new List<IReadOnlyList<string>> { new[] { "Ana Cruz" } }));

        Assert.Contains("<c r=\"A1\" t=\"inlineStr\"><is><t xml:space=\"preserve\">Name</t>", sheet);
        Assert.Contains("<c r=\"A2\" t=\"inlineStr\"><is><t xml:space=\"preserve\">Ana Cruz</t>", sheet);
    }

    private sealed class FakeInterviews : IInterviewRepository
    {
        public FakeInterviews(InterviewQueueItem item) => Item = item;

        public InterviewQueueItem Item { get; }
        public int Scheduled { get; private set; }

        public Task<InterviewRecord?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) => Task.FromResult<InterviewRecord?>(null);

        public Task<InterviewRecord> UpsertAsync(Guid applicationId, Guid userId, DateOnly date, TimeOnly time, string location, string? instructions, Guid scheduledByUserId, CancellationToken cancellationToken = default)
        {
            Scheduled++;
            Item.InterviewDate = date;
            Item.InterviewTime = time;
            Item.Location = location;
            return Task.FromResult(new InterviewRecord { ApplicationId = applicationId, UserId = userId, InterviewDate = date, InterviewTime = time, Location = location });
        }

        public Task<InterviewRecord?> EvaluateAsync(Guid applicationId, string evaluation, string? notes, Guid evaluatedByUserId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<InterviewQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<InterviewQueueItem>>(new[] { Item });

        public Task<InterviewQueueItem?> GetQueueItemAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
            Task.FromResult<InterviewQueueItem?>(Item);
    }
}
