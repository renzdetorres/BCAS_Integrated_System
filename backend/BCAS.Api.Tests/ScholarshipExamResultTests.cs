using BCAS.Api.Constants;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BCAS.Api.Tests;

/// <summary>The scholarship exam follows the entrance exam's rule: the Evaluator records a score, Support Staff release it.</summary>
public class ScholarshipExamResultTests
{
    private static ScholarshipExamResultService Service(FakeResults repository) =>
        new(repository, null!, null!, null!, new FakeConfig(), new FakeScoreChanges(), NullLogger<ScholarshipExamResultService>.Instance);

    private static ExamResultQueueItem Taken() => new()
    {
        ExamType = ExamTypes.Scholarship,
        ApplicationId = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        ApplicantName = "Test Applicant",
        CourseAppliedFor = "Top 1 Scholarship",
        ApplicationStatus = "ExamDone",
    };

    [Theory]
    [InlineData(75, "Passed")]
    [InlineData(100, "Passed")]
    [InlineData(74.5, "Failed")]
    [InlineData(0, "Failed")]
    public void The_result_follows_the_passing_score_and_has_no_retake(double score, string expected) =>
        Assert.Equal(expected, ScholarshipExamResultService.Decide((decimal)score, 75m));

    [Fact]
    public async Task Recording_a_score_works_out_the_result_and_waits_for_release()
    {
        var repository = new FakeResults(Taken());

        var item = await Service(repository).RecordAsync(repository.Item.ApplicationId, new RecordExamResultRequest { Score = 80 }, Guid.NewGuid());

        Assert.Equal("Passed", item.Result);
        Assert.Null(item.ReleasedAt);
        Assert.Equal(1, repository.Inserted);
    }

    [Fact]
    public async Task Recording_again_before_release_corrects_the_score()
    {
        var repository = new FakeResults(Taken());
        var service = Service(repository);

        await service.RecordAsync(repository.Item.ApplicationId, new RecordExamResultRequest { Score = 90 }, Guid.NewGuid());
        var corrected = await service.RecordAsync(repository.Item.ApplicationId, new RecordExamResultRequest { Score = 40 }, Guid.NewGuid());

        Assert.Equal(1, repository.Inserted);
        Assert.Equal(1, repository.Updated);
        Assert.Equal("Failed", corrected.Result);
    }

    [Fact]
    public async Task A_score_can_only_be_recorded_after_the_exam_was_taken()
    {
        var item = Taken();
        item.ApplicationStatus = "Evaluation";
        var repository = new FakeResults(item);

        var error = await Assert.ThrowsAsync<AdmissionStepException>(() =>
            Service(repository).RecordAsync(item.ApplicationId, new RecordExamResultRequest { Score = 80 }, Guid.NewGuid()));

        Assert.Contains("taken", error.Message);
        Assert.Equal(0, repository.Inserted);
    }

    [Fact]
    public async Task A_released_result_cannot_be_recorded_over()
    {
        var item = Taken();
        item.Result = "Passed";
        item.ReleasedAt = DateTime.UtcNow;
        var repository = new FakeResults(item);

        await Assert.ThrowsAsync<AdmissionStepException>(() =>
            Service(repository).RecordAsync(item.ApplicationId, new RecordExamResultRequest { Score = 50 }, Guid.NewGuid()));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task The_score_must_be_within_the_number_of_items(int score)
    {
        var repository = new FakeResults(Taken());

        await Assert.ThrowsAsync<AdmissionStepException>(() =>
            Service(repository).RecordAsync(repository.Item.ApplicationId, new RecordExamResultRequest { Score = score }, Guid.NewGuid()));
    }

    [Fact]
    public async Task A_result_cannot_be_released_before_a_score_is_recorded()
    {
        var repository = new FakeResults(Taken());

        await Assert.ThrowsAsync<AdmissionStepException>(() => Service(repository).ReleaseAsync(repository.Item.ApplicationId, Guid.NewGuid()));
    }

    [Fact]
    public async Task A_released_result_cannot_be_released_twice()
    {
        var item = Taken();
        item.Result = "Passed";
        item.ReleasedAt = DateTime.UtcNow;
        var repository = new FakeResults(item);

        var error = await Assert.ThrowsAsync<AdmissionStepException>(() => Service(repository).ReleaseAsync(item.ApplicationId, Guid.NewGuid()));

        Assert.Contains("already been released", error.Message);
    }

    private sealed class FakeConfig : ISchoolConfigService
    {
        public Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>
            {
                [SchoolConfigKeys.ExamTotalItems] = "100",
                [SchoolConfigKeys.ExamPassingScore] = "75",
                [SchoolConfigKeys.ExamMaxRetakes] = "1",
            });

        public Task<string> GetAsync(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> GetIntAsync(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SaveAsync(IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<AdmissionConfigResponse> GetAdmissionConfigAsync(DateOnly today, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeResults : IScholarshipExamResultRepository
    {
        public FakeResults(ExamResultQueueItem item) => Item = item;

        public ExamResultQueueItem Item { get; }
        public int Inserted { get; private set; }
        public int Updated { get; private set; }
        private bool _hasPending;

        public Task<IReadOnlyList<ExamResultQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExamResultQueueItem>>(new[] { Item });

        public Task<ExamResultQueueItem?> GetQueueItemAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ExamResultQueueItem?>(Item);

        public Task InsertAsync(Guid applicationId, string result, decimal? score, string? remarks, Guid recordedByUserId, CancellationToken cancellationToken = default)
        {
            Inserted++;
            _hasPending = true;
            Item.Result = result;
            Item.Score = score;
            return Task.CompletedTask;
        }

        public Task<bool> UpdatePendingAsync(Guid applicationId, string result, decimal? score, string? remarks, Guid recordedByUserId, CancellationToken cancellationToken = default)
        {
            if (!_hasPending) return Task.FromResult(false);
            Updated++;
            Item.Result = result;
            Item.Score = score;
            return Task.FromResult(true);
        }

        public Task<bool> ReleaseAsync(Guid applicationId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> CorrectReleasedAsync(Guid applicationId, string result, decimal? score, Guid correctedByUserId, CancellationToken cancellationToken = default)
        {
            Item.Result = result;
            Item.Score = score;
            return Task.FromResult(true);
        }
    }
}
