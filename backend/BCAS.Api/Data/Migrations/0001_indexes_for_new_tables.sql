-- Indexes for the lookups the newer screens make. Safe to run twice.
IF OBJECT_ID(N'dbo.ExamPermitIssues', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ExamPermitIssues_User' AND object_id = OBJECT_ID(N'dbo.ExamPermitIssues'))
    CREATE INDEX IX_ExamPermitIssues_User ON dbo.ExamPermitIssues (UserId);
GO

IF OBJECT_ID(N'dbo.ExamRequests', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ExamRequests_User' AND object_id = OBJECT_ID(N'dbo.ExamRequests'))
    CREATE INDEX IX_ExamRequests_User ON dbo.ExamRequests (UserId, CreatedAt DESC);
GO
