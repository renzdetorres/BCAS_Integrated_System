namespace BCAS.Api.Constants;

/// <summary>
/// What a Grade 7 or Grade 11 scholarship average may come from. The school's form accepts any of the first two
/// quarters of the current school year, or the final rating on the report card.
/// </summary>
public static class GradePeriods
{
    public const string FinalRating = "Final rating";

    public static IReadOnlyList<string> Allowed => AcademicCatalog.Current.Quarters.Take(2).Append(FinalRating).ToList();
}
