using System.Data;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>Reads and writes the entrance-exam form columns of dbo.AdmissionApplications.</summary>
internal static class AdmissionFormColumns
{
    /// <summary>The column list, unqualified, for a SELECT.</summary>
    public const string Select =
        "Sex, PlaceOfBirth, PreviousSchoolAddress, SpecialSkills, FatherName, FatherOccupation, FatherPhone, " +
        "MotherName, MotherOccupation, MotherPhone, MotherMaidenName, GuardianName, GuardianOccupation, GuardianPhone, " +
        "YearLevel, AcademicTerm, AcademicYear, StudentSignature, GuardianSignature, StudentSignatureImage, GuardianSignatureImage, Curriculum";

    /// <summary>The same list qualified with a table alias, e.g. "inserted" or "a".</summary>
    public static string Qualified(string alias) => string.Join(", ", Select.Split(", ").Select(c => $"{alias}.{c}"));

    public static AdmissionFormDetails Read(SqlDataReader reader)
    {
        string? Text(string column) => reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.GetString(reader.GetOrdinal(column));

        return new AdmissionFormDetails
        {
            Sex = Text("Sex"),
            PlaceOfBirth = Text("PlaceOfBirth"),
            PreviousSchoolAddress = Text("PreviousSchoolAddress"),
            SpecialSkills = Text("SpecialSkills"),
            Father = new FamilyMember { Name = Text("FatherName"), Occupation = Text("FatherOccupation"), Phone = Text("FatherPhone") },
            Mother = new FamilyMember { Name = Text("MotherName"), Occupation = Text("MotherOccupation"), Phone = Text("MotherPhone") },
            Guardian = new FamilyMember { Name = Text("GuardianName"), Occupation = Text("GuardianOccupation"), Phone = Text("GuardianPhone") },
            MotherMaidenName = Text("MotherMaidenName"),
            YearLevel = Text("YearLevel"),
            AcademicTerm = Text("AcademicTerm"),
            AcademicYear = Text("AcademicYear"),
            StudentSignature = Text("StudentSignature"),
            GuardianSignature = Text("GuardianSignature"),
            Curriculum = Text("Curriculum"),
            StudentSignatureImage = Text("StudentSignatureImage"),
            GuardianSignatureImage = Text("GuardianSignatureImage"),
        };
    }

    public static void AddParameters(SqlCommand command, AdmissionFormDetails form)
    {
        static object Value(string? v) => string.IsNullOrWhiteSpace(v) ? DBNull.Value : v.Trim();

        void Add(string name, int size, string? value) =>
            command.Parameters.Add(new SqlParameter(name, SqlDbType.NVarChar, size) { Value = Value(value) });

        Add("@Sex", 10, form.Sex);
        Add("@PlaceOfBirth", 200, form.PlaceOfBirth);
        Add("@PreviousSchoolAddress", 300, form.PreviousSchoolAddress);
        Add("@SpecialSkills", 300, form.SpecialSkills);
        Add("@FatherName", 200, form.Father.Name);
        Add("@FatherOccupation", 100, form.Father.Occupation);
        Add("@FatherPhone", 50, form.Father.Phone);
        Add("@MotherName", 200, form.Mother.Name);
        Add("@MotherOccupation", 100, form.Mother.Occupation);
        Add("@MotherPhone", 50, form.Mother.Phone);
        Add("@GuardianName", 200, form.Guardian.Name);
        Add("@GuardianOccupation", 100, form.Guardian.Occupation);
        Add("@GuardianPhone", 50, form.Guardian.Phone);
        Add("@MotherMaidenName", 200, form.MotherMaidenName);
        Add("@YearLevel", 40, form.YearLevel);
        Add("@AcademicTerm", 40, form.AcademicTerm);
        Add("@AcademicYear", 9, form.AcademicYear);
        Add("@StudentSignature", 200, form.StudentSignature);
        Add("@GuardianSignature", 200, form.GuardianSignature);
        Add("@Curriculum", 80, form.Curriculum);
        Add("@StudentSignatureImage", -1, form.StudentSignatureImage);
        Add("@GuardianSignatureImage", -1, form.GuardianSignatureImage);
    }
}
