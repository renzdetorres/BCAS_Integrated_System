-- High School curriculum on admission applications; the quarter a scholarship average comes from. Safe to run twice.
IF OBJECT_ID(N'dbo.AdmissionApplications', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.AdmissionApplications', N'Curriculum') IS NULL
    ALTER TABLE dbo.AdmissionApplications ADD Curriculum NVARCHAR(80) NULL;
GO

IF OBJECT_ID(N'dbo.ScholarshipApplications', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.ScholarshipApplications', N'GradePeriod') IS NULL
    ALTER TABLE dbo.ScholarshipApplications ADD GradePeriod NVARCHAR(40) NULL;
GO
