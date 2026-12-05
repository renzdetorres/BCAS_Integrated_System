using ModelContextProtocol.Server;
using System.ComponentModel;
using Microsoft.Data.SqlClient;
using BCAS.McpServer.Database;

namespace BCAS.McpServer.Tools;

[McpServerToolType]
public class DatabaseSeedTools
{
    private const int PasswordWorkFactor = 12;
    private const int TestApplicantCount = 5;
    private const string EmailDomain = "bcas-test.example";

    // Mirrors the common-password list in the API's StrongPasswordAttribute.
    private static readonly HashSet<string> CommonPasswords =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "password", "password1", "password12", "password123",
            "password1234", "passw0rd", "p@ssw0rd", "p@ssword", "p@ssword1",
            "12345678", "123456789", "1234567890", "123123123", "11111111",
            "00000000", "87654321", "12341234", "12121212", "qwerty123",
            "qwertyui", "qwertyuiop", "qwerty12", "1q2w3e4r", "1qaz2wsx",
            "abc12345", "abcd1234", "abcdefgh", "iloveyou", "iloveyou1",
            "letmein1", "letmein123", "welcome1", "welcome123", "admin123",
            "admin1234", "administrator", "monkey123", "dragon123",
            "football1", "baseball1", "superman1", "master123", "sunshine1",
            "princess1", "trustno1", "bcas1234", "bcas12345", "bcas2026",
            "bcas2025", "batangas1", "batangas123", "school123", "student123",
        };

    // Entry levels for a new student, spread across the school's divisions.
    private static readonly string[] YearLevels =
        ["Grade 7", "Grade 7", "Grade 11", "Grade 11", "1st Year"];

    [McpServerTool]
    [Description(
        "Creates 5 clearly identifiable test Applicant users, each with an " +
        "applicant profile and one submitted 'New Student' admission " +
        "application, in a single transaction. Test users that already " +
        "exist are skipped, so it is safe to run again. Existing records " +
        "are never modified or deleted.")]
    public static async Task<string> SeedTestApplicants(
        BcasDatabaseService database,
        [Description(
            "Password for the test accounts. At least 8 characters and not " +
            "easy to guess. It is hashed with BCrypt and never returned.")]
        string password)
    {
        var passwordError = ValidatePassword(password);

        if (passwordError is not null)
            return passwordError;

        try
        {
            var applicants = BuildApplicants(password);

            var result = await database.SeedTestApplicantsAsync(applicants);

            return
                $"Test applicants seeded. Users created: {result.UsersCreated}, " +
                $"profiles created: {result.ProfilesCreated}, " +
                $"applications created: {result.ApplicationsCreated}, " +
                $"already existing (skipped): {result.UsersSkipped}.";
        }
        catch (SqlException ex)
        {
            return $"Database error, nothing was saved: {ex.Message}";
        }
        catch (Exception ex)
        {
            return $"Seeding failed, nothing was saved: {ex.GetType().Name}";
        }
    }

    [McpServerTool]
    [Description(
        "Fills the admission and scholarship workflow for the five existing " +
        "BCAS test applicants (documents, exam payment, exam booking and " +
        "results, interviews, reservation, scholarship stages, status " +
        "history, notifications, inquiries) in a single transaction. " +
        "Only the five test applicants are used; no users or staff are " +
        "created and nothing is deleted. Rows that already exist are " +
        "skipped, so it is safe to run again. Returns counts only.")]
    public static async Task<string> SeedCompleteTestData(
        BcasDatabaseService database)
    {
        try
        {
            var result = await database.SeedCompleteTestDataAsync();

            var summary = new System.Text.StringBuilder();

            summary.AppendLine("SeedCompleteTestData completed.");

            foreach (var table in result.Tables)
            {
                summary.AppendLine();
                summary.AppendLine($"{table.Table}:");
                summary.AppendLine(
                    $"{table.Existing} existing / {table.Created} created");
            }

            if (result.Notes.Count > 0)
            {
                summary.AppendLine();
                summary.AppendLine("Notes:");

                foreach (var note in result.Notes)
                    summary.AppendLine($"- {note}");
            }

            return summary.ToString();
        }
        catch (SeedAbortException ex)
        {
            // Written by the seeder's own checks; the message holds no data.
            return $"SeedCompleteTestData stopped, nothing was saved: {ex.Message}";
        }
        catch (Exception)
        {
            // Database, framework and any other failure: no details are
            // passed on, since they could name servers, SQL or data.
            return "Seed failed and all changes were rolled back.";
        }
    }

    private static List<TestApplicantSeed> BuildApplicants(string password)
    {
        var applicants = new List<TestApplicantSeed>();

        for (var i = 1; i <= TestApplicantCount; i++)
        {
            applicants.Add(new TestApplicantSeed(
                FirstName: $"TestApplicant{i}",
                LastName: "BCASTest",
                Email: EmailFor(i),
                PasswordHash: BCrypt.Net.BCrypt.HashPassword(
                    password, workFactor: PasswordWorkFactor),
                BirthDate: new DateTime(2010, 1, 1).AddDays(i),
                ContactNumber: $"+6390000000{i:00}",
                AddressLine: $"{i} BCAS Test Street",
                City: "Batangas City",
                Province: "Batangas",
                PostalCode: "4200",
                CourseAppliedFor: "BCAS Test Program",
                PreviousSchool: "BCAS Test Elementary School",
                YearLevel: YearLevels[i - 1],
                AcademicYear: "2026-2027"));
        }

        return applicants;
    }

    private static string EmailFor(int index) =>
        $"bcas.test.applicant{index}@{EmailDomain}";

    private static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
            return "Password cannot be empty.";

        if (password.Length < 8)
            return "Password must be at least 8 characters long.";

        if (password.Length > 100)
            return "Password must be at most 100 characters long.";

        var trimmed = password.Trim();

        if (CommonPasswords.Contains(trimmed) ||
            trimmed.All(c => c == trimmed[0]) ||
            IsStraightRun(trimmed))
        {
            return "Choose a password that is harder to guess: " +
                   "this one is too common or too simple.";
        }

        for (var i = 1; i <= TestApplicantCount; i++)
        {
            var emailName = EmailFor(i).Split('@')[0];

            if (trimmed.Contains(emailName, StringComparison.OrdinalIgnoreCase))
            {
                return "The password must not contain a test account's " +
                       "email name.";
            }
        }

        return null;
    }

    private static bool IsStraightRun(string value)
    {
        if (value.Length < 6)
            return false;

        var step = value[1] - value[0];

        if (step is not (1 or -1))
            return false;

        for (var i = 1; i < value.Length; i++)
        {
            if (value[i] - value[i - 1] != step)
                return false;
        }

        return true;
    }
}
