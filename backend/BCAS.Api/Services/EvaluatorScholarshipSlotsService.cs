using BCAS.Api.Data;
using BCAS.Api.Mapping;
using BCAS.Api.Models;

namespace BCAS.Api.Services;

public class EvaluatorScholarshipSlotsService : IEvaluatorScholarshipSlotsService
{
    private readonly IScholarshipRepository _scholarshipRepository;

    private readonly IScholarshipWaitlistRepository _waitlist;

    public EvaluatorScholarshipSlotsService(IScholarshipRepository scholarshipRepository, IScholarshipWaitlistRepository waitlist)
    {
        _waitlist = waitlist;
        _scholarshipRepository = scholarshipRepository;
    }

    public async Task<IReadOnlyList<EvaluatorScholarshipSlotsResponse>> GetSlotsAsync(CancellationToken cancellationToken = default)
    {
        var scholarships = await _scholarshipRepository.GetAllAsync(cancellationToken);
        var waiting = await _waitlist.CountByScholarshipAsync(cancellationToken);
        return scholarships.Select(s =>
        {
            var row = s.ToEvaluatorSlotsResponse();
            row.Waiting = waiting.GetValueOrDefault(s.ScholarshipId);
            return row;
        }).ToList();
    }
}
