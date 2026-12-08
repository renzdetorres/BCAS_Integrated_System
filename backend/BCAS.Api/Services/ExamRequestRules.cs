using BCAS.Api.Models;

namespace BCAS.Api.Services;

/// <summary>
/// Who may ask for what about an entrance exam result: a request is about the latest attempt only, once that result is
/// released, within <see cref="WindowDays"/> days, and only one request per attempt. A retake request is for a Failed
/// applicant (a "Retake" result can already book again); an appeal is for a Failed or Retake result.
/// </summary>
public static class ExamRequestRules
{
    public const int WindowDays = 7;
    public const string Retake = "Retake";
    public const string Appeal = "Appeal";

    public sealed record Eligibility(bool CanRequestRetake, bool CanAppeal, DateTime? Deadline);

    /// <param name="latest">The newest attempt on the current application, released or not.</param>
    public static Eligibility Check(ExamResultRecord? latest, string applicationStatus, bool alreadyRequested, DateTime utcNow)
    {
        if (latest?.ReleasedAt is not { } releasedAt)
        {
            return new Eligibility(false, false, null);
        }

        var deadline = releasedAt.AddDays(WindowDays);
        if (alreadyRequested || utcNow > deadline || !StillStandsAt(latest.Result, applicationStatus))
        {
            return new Eligibility(false, false, deadline);
        }

        return new Eligibility(latest.Result == "Failed", true, deadline);
    }

    /// <summary>
    /// True while the application still sits where releasing that result left it: closed after a Failed, or waiting for
    /// the new sitting after a Retake. Once it has moved on, there is nothing left to reopen or appeal.
    /// </summary>
    public static bool StillStandsAt(string result, string applicationStatus) => result switch
    {
        "Failed" => applicationStatus == "Rejected",
        "Retake" => applicationStatus is "DocumentsCleared" or "ExamScheduled",
        _ => false,
    };
}
