using System.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

public class AdmissionApplicationRepository : IAdmissionApplicationRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public AdmissionApplicationRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<AdmissionApplication> CreateAsync(
        Guid userId,
        SubmitAdmissionApplicationRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        var sql = @"
INSERT INTO dbo.AdmissionApplications
    (UserId, ApplicationType, CourseAppliedFor, Department, PreviousSchool,
     Sex, PlaceOfBirth, PreviousSchoolAddress, SpecialSkills, FatherName, FatherOccupation, FatherPhone,
     MotherName, MotherOccupation, MotherPhone, MotherMaidenName, GuardianName, GuardianOccupation, GuardianPhone,
     YearLevel, AcademicTerm, AcademicYear, StudentSignature, GuardianSignature, StudentSignatureImage, GuardianSignatureImage, Curriculum)
OUTPUT
    inserted.ApplicationId,
    inserted.UserId,
    inserted.ApplicationType,
    inserted.CourseAppliedFor,
    inserted.Department,
    inserted.PreviousSchool,
    inserted.Status,
    inserted.SubmittedAt,
    inserted.ApplicationSeq,
    " + AdmissionFormColumns.Qualified("inserted") + @"
SELECT @UserId, @ApplicationType, @CourseAppliedFor, @Department, @PreviousSchool,
       @Sex, @PlaceOfBirth, @PreviousSchoolAddress, @SpecialSkills, @FatherName, @FatherOccupation, @FatherPhone,
       @MotherName, @MotherOccupation, @MotherPhone, @MotherMaidenName, @GuardianName, @GuardianOccupation, @GuardianPhone,
       @YearLevel, @AcademicTerm, @AcademicYear, @StudentSignature, @GuardianSignature, @StudentSignatureImage, @GuardianSignatureImage, @Curriculum
WHERE NOT EXISTS (SELECT 1 FROM dbo.AdmissionApplications WITH (UPDLOCK, HOLDLOCK) WHERE UserId = @UserId);";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });
        command.Parameters.Add(new SqlParameter("@ApplicationType", SqlDbType.NVarChar, 20) { Value = request.ApplicationType });
        command.Parameters.Add(new SqlParameter("@CourseAppliedFor", SqlDbType.NVarChar, 200) { Value = request.CourseAppliedFor });
        command.Parameters.Add(new SqlParameter("@Department", SqlDbType.NVarChar, 100) { Value = (object?)request.Department ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@PreviousSchool", SqlDbType.NVarChar, 200) { Value = request.PreviousSchool });
        AdmissionFormColumns.AddParameters(command, request.Form!);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            // The guarded INSERT matched no row: the applicant already has one.
            throw new ApplicationAlreadySubmittedException("admission");
        }

        return MapApplication(reader);
    }

    public async Task<IReadOnlyList<AdmissionApplication>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        var sql = @"
SELECT ApplicationId, UserId, ApplicationType, CourseAppliedFor, Department, PreviousSchool, Status, SubmittedAt, ApplicationSeq, " + AdmissionFormColumns.Select + @"
FROM dbo.AdmissionApplications
WHERE UserId = @UserId
ORDER BY SubmittedAt DESC;";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var applications = new List<AdmissionApplication>();
        while (await reader.ReadAsync(cancellationToken))
        {
            applications.Add(MapApplication(reader));
        }

        return applications;
    }

    private static AdmissionApplication MapApplication(SqlDataReader reader) => new()
    {
        ApplicationId = reader.GetGuid(reader.GetOrdinal("ApplicationId")),
        UserId = reader.GetGuid(reader.GetOrdinal("UserId")),
        ApplicationType = reader.GetString(reader.GetOrdinal("ApplicationType")),
        CourseAppliedFor = reader.GetString(reader.GetOrdinal("CourseAppliedFor")),
        Department = reader.IsDBNull(reader.GetOrdinal("Department")) ? null : reader.GetString(reader.GetOrdinal("Department")),
        PreviousSchool = reader.GetString(reader.GetOrdinal("PreviousSchool")),
        Status = reader.GetString(reader.GetOrdinal("Status")),
        SubmittedAt = reader.GetDateTime(reader.GetOrdinal("SubmittedAt")),
        ApplicationSeq = reader.GetInt32(reader.GetOrdinal("ApplicationSeq")),
        Form = AdmissionFormColumns.Read(reader),
    };
}
