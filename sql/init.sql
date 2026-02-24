-- =============================================
-- Document Processor - SQL Server Initialization
-- Creates tables, stored procedures, views, and seed data
-- Target: SQL Server 2019+ / RDS SQL Server
-- =============================================

USE [DocumentProcessor]
GO

-- =============================================
-- Table: Documents (if not created by EF6)
-- =============================================
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Documents')
BEGIN
    CREATE TABLE [dbo].[Documents] (
        [Id]               UNIQUEIDENTIFIER   NOT NULL PRIMARY KEY DEFAULT NEWID(),
        [FileName]         NVARCHAR(500)      NOT NULL,
        [OriginalFileName] NVARCHAR(500)      NOT NULL,
        [FileExtension]    NVARCHAR(50)       NOT NULL,
        [FileSize]         BIGINT             NOT NULL DEFAULT 0,
        [ContentType]      NVARCHAR(200)      NOT NULL,
        [StoragePath]      NVARCHAR(1000)     NOT NULL,
        [Status]           INT                NOT NULL DEFAULT 0,
        [Summary]          NVARCHAR(MAX)      NULL,
        [UploadedBy]       NVARCHAR(200)      NOT NULL DEFAULT 'System',
        [IsDeleted]        BIT                NOT NULL DEFAULT 0
    )
END
GO

-- =============================================
-- Table: AuditLog - tracks document operations
-- =============================================
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AuditLog')
BEGIN
    CREATE TABLE [dbo].[AuditLog] (
        [AuditId]      INT IDENTITY(1,1)    NOT NULL PRIMARY KEY,
        [DocumentId]   UNIQUEIDENTIFIER     NULL,
        [Action]       NVARCHAR(100)        NOT NULL,
        [PerformedBy]  NVARCHAR(200)        NOT NULL DEFAULT 'System',
        [PerformedAt]  DATETIME             NOT NULL DEFAULT GETDATE(),
        [Details]      NVARCHAR(MAX)        NULL,
        [IpAddress]    NVARCHAR(50)         NULL
    )
END
GO

-- =============================================
-- Table: ProcessingQueue - background job queue
-- =============================================
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ProcessingQueue')
BEGIN
    CREATE TABLE [dbo].[ProcessingQueue] (
        [QueueId]      INT IDENTITY(1,1)    NOT NULL PRIMARY KEY,
        [DocumentId]   UNIQUEIDENTIFIER     NOT NULL,
        [Priority]     INT                  NOT NULL DEFAULT 0,
        [CreatedAt]    DATETIME             NOT NULL DEFAULT GETDATE(),
        [StartedAt]    DATETIME             NULL,
        [CompletedAt]  DATETIME             NULL,
        [RetryCount]   INT                  NOT NULL DEFAULT 0,
        [MaxRetries]   INT                  NOT NULL DEFAULT 3,
        [ErrorMessage] NVARCHAR(MAX)        NULL,
        [Status]       NVARCHAR(50)         NOT NULL DEFAULT 'Pending'
    )
END
GO

-- =============================================
-- Stored Procedure: usp_GetProcessingStats
-- Returns document processing statistics
-- =============================================
IF OBJECT_ID('dbo.usp_GetProcessingStats', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_GetProcessingStats]
GO

CREATE PROCEDURE [dbo].[usp_GetProcessingStats]
AS
BEGIN
    SET NOCOUNT ON

    -- Summary counts by status
    SELECT
        ISNULL(SUM(CASE WHEN [Status] = 0 THEN 1 ELSE 0 END), 0) AS [PendingCount],
        ISNULL(SUM(CASE WHEN [Status] = 1 THEN 1 ELSE 0 END), 0) AS [ProcessingCount],
        ISNULL(SUM(CASE WHEN [Status] = 2 THEN 1 ELSE 0 END), 0) AS [ProcessedCount],
        ISNULL(SUM(CASE WHEN [Status] = 3 THEN 1 ELSE 0 END), 0) AS [FailedCount],
        COUNT(*) AS [TotalCount],
        ISNULL(SUM([FileSize]), 0) AS [TotalFileSize],
        ISNULL(AVG(CAST([FileSize] AS FLOAT)), 0) AS [AvgFileSize]
    FROM [Documents] WITH (NOLOCK)
    WHERE [IsDeleted] = 0

    -- Counts by file extension
    SELECT TOP 10
        [FileExtension],
        COUNT(*) AS [Count],
        SUM([FileSize]) AS [TotalSize]
    FROM [Documents] WITH (NOLOCK)
    WHERE [IsDeleted] = 0
    GROUP BY [FileExtension]
    ORDER BY [Count] DESC
END
GO

-- =============================================
-- Stored Procedure: usp_SearchDocuments
-- Full-text style search across document fields
-- =============================================
IF OBJECT_ID('dbo.usp_SearchDocuments', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_SearchDocuments]
GO

CREATE PROCEDURE [dbo].[usp_SearchDocuments]
    @SearchTerm   NVARCHAR(200),
    @StatusFilter INT = NULL,
    @PageNumber   INT = 1,
    @PageSize     INT = 20
AS
BEGIN
    SET NOCOUNT ON

    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize
    DECLARE @SearchPattern NVARCHAR(210) = '%' + @SearchTerm + '%'

    -- Get total count for pagination
    DECLARE @TotalCount INT
    SELECT @TotalCount = COUNT(*)
    FROM [Documents] WITH (NOLOCK)
    WHERE [IsDeleted] = 0
      AND (@StatusFilter IS NULL OR [Status] = @StatusFilter)
      AND ([FileName] LIKE @SearchPattern
           OR [OriginalFileName] LIKE @SearchPattern
           OR [Summary] LIKE @SearchPattern
           OR [UploadedBy] LIKE @SearchPattern)

    -- Return paginated results
    SELECT
        [Id], [FileName], [OriginalFileName], [FileExtension],
        [FileSize], [ContentType], [StoragePath], [Status],
        [Summary], [UploadedBy], [IsDeleted],
        @TotalCount AS [TotalCount]
    FROM [Documents] WITH (NOLOCK)
    WHERE [IsDeleted] = 0
      AND (@StatusFilter IS NULL OR [Status] = @StatusFilter)
      AND ([FileName] LIKE @SearchPattern
           OR [OriginalFileName] LIKE @SearchPattern
           OR [Summary] LIKE @SearchPattern
           OR [UploadedBy] LIKE @SearchPattern)
    ORDER BY [Id] DESC
    OFFSET @Offset ROWS
    FETCH NEXT @PageSize ROWS ONLY
END
GO

-- =============================================
-- Stored Procedure: usp_InsertDocumentWithAudit
-- Inserts a document and logs to audit trail
-- =============================================
IF OBJECT_ID('dbo.usp_InsertDocumentWithAudit', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_InsertDocumentWithAudit]
GO

CREATE PROCEDURE [dbo].[usp_InsertDocumentWithAudit]
    @Id               UNIQUEIDENTIFIER,
    @FileName         NVARCHAR(500),
    @OriginalFileName NVARCHAR(500),
    @FileExtension    NVARCHAR(50),
    @FileSize         BIGINT,
    @ContentType      NVARCHAR(200),
    @StoragePath      NVARCHAR(1000),
    @UploadedBy       NVARCHAR(200) = 'System'
AS
BEGIN
    SET NOCOUNT ON
    BEGIN TRANSACTION

    BEGIN TRY
        -- Insert the document
        INSERT INTO [Documents]
            ([Id], [FileName], [OriginalFileName], [FileExtension],
             [FileSize], [ContentType], [StoragePath], [Status],
             [UploadedBy], [IsDeleted])
        VALUES
            (@Id, @FileName, @OriginalFileName, @FileExtension,
             @FileSize, @ContentType, @StoragePath, 0,
             @UploadedBy, 0)

        -- Log the upload to audit trail
        INSERT INTO [AuditLog] ([DocumentId], [Action], [PerformedBy], [Details])
        VALUES (@Id, 'UPLOAD', @UploadedBy,
                'Uploaded file: ' + @FileName + ' (' + CAST(@FileSize AS NVARCHAR(20)) + ' bytes)')

        -- Add to processing queue
        INSERT INTO [ProcessingQueue] ([DocumentId], [Priority], [Status])
        VALUES (@Id, 0, 'Pending')

        COMMIT TRANSACTION
        SELECT @Id AS [DocumentId], 'SUCCESS' AS [Result]
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION
        SELECT @Id AS [DocumentId], 'FAILED' AS [Result],
               ERROR_MESSAGE() AS [ErrorMessage],
               ERROR_NUMBER() AS [ErrorNumber]
    END CATCH
END
GO

-- =============================================
-- Stored Procedure: usp_UpdateDocumentStatus
-- Updates status with audit trail and queue update
-- =============================================
IF OBJECT_ID('dbo.usp_UpdateDocumentStatus', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_UpdateDocumentStatus]
GO

CREATE PROCEDURE [dbo].[usp_UpdateDocumentStatus]
    @DocumentId  UNIQUEIDENTIFIER,
    @NewStatus   INT,
    @Summary     NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON

    DECLARE @OldStatus INT
    DECLARE @FileName NVARCHAR(500)

    -- Get current values
    SELECT @OldStatus = [Status], @FileName = [FileName]
    FROM [Documents]
    WHERE [Id] = @DocumentId AND [IsDeleted] = 0

    IF @OldStatus IS NULL
    BEGIN
        DECLARE @ErrMsg1 NVARCHAR(500) = 'Document not found or deleted: ' + CAST(@DocumentId AS NVARCHAR(50))
        RAISERROR(@ErrMsg1, 16, 1)
        RETURN
    END

    -- Update the document
    UPDATE [Documents]
    SET [Status] = @NewStatus,
        [Summary] = ISNULL(@Summary, [Summary])
    WHERE [Id] = @DocumentId

    -- Log status change
    DECLARE @StatusText NVARCHAR(100)
    SET @StatusText = CASE @NewStatus
        WHEN 0 THEN 'Pending'
        WHEN 1 THEN 'Processing'
        WHEN 2 THEN 'Processed'
        WHEN 3 THEN 'Failed'
        ELSE 'Unknown'
    END

    INSERT INTO [AuditLog] ([DocumentId], [Action], [Details])
    VALUES (@DocumentId, 'STATUS_CHANGE',
            'Status changed from ' + CAST(@OldStatus AS NVARCHAR(10)) + ' to ' + @StatusText + ' for file: ' + @FileName)

    -- Update processing queue
    IF @NewStatus = 1
        UPDATE [ProcessingQueue] SET [StartedAt] = GETDATE(), [Status] = 'Processing'
        WHERE [DocumentId] = @DocumentId AND [CompletedAt] IS NULL

    IF @NewStatus IN (2, 3)
        UPDATE [ProcessingQueue] SET [CompletedAt] = GETDATE(), [Status] = @StatusText
        WHERE [DocumentId] = @DocumentId AND [CompletedAt] IS NULL
END
GO

-- =============================================
-- Stored Procedure: usp_SoftDeleteDocument
-- Soft deletes with audit trail
-- =============================================
IF OBJECT_ID('dbo.usp_SoftDeleteDocument', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_SoftDeleteDocument]
GO

CREATE PROCEDURE [dbo].[usp_SoftDeleteDocument]
    @DocumentId  UNIQUEIDENTIFIER,
    @DeletedBy   NVARCHAR(200) = 'System'
AS
BEGIN
    SET NOCOUNT ON

    DECLARE @FileName NVARCHAR(500)
    SELECT @FileName = [FileName] FROM [Documents] WHERE [Id] = @DocumentId

    IF @FileName IS NULL
    BEGIN
        DECLARE @ErrMsg2 NVARCHAR(500) = 'Document not found: ' + CAST(@DocumentId AS NVARCHAR(50))
        RAISERROR(@ErrMsg2, 16, 1)
        RETURN
    END

    UPDATE [Documents]
    SET [IsDeleted] = 1
    WHERE [Id] = @DocumentId

    INSERT INTO [AuditLog] ([DocumentId], [Action], [PerformedBy], [Details])
    VALUES (@DocumentId, 'DELETE', @DeletedBy, 'Soft deleted file: ' + @FileName)
END
GO

-- =============================================
-- Stored Procedure: usp_CleanupDeletedDocuments
-- Permanently removes soft-deleted docs older than N days
-- =============================================
IF OBJECT_ID('dbo.usp_CleanupDeletedDocuments', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_CleanupDeletedDocuments]
GO

CREATE PROCEDURE [dbo].[usp_CleanupDeletedDocuments]
    @DaysOld INT = 30
AS
BEGIN
    SET NOCOUNT ON

    DECLARE @CutoffDate DATETIME = DATEADD(DAY, -@DaysOld, GETDATE())
    DECLARE @DeletedCount INT = 0

    -- Use a temp table to track what we're deleting
    CREATE TABLE #DocsToDelete (
        [DocumentId] UNIQUEIDENTIFIER,
        [FileName]   NVARCHAR(500),
        [DeletedAt]  DATETIME
    )

    INSERT INTO #DocsToDelete ([DocumentId], [FileName], [DeletedAt])
    SELECT d.[Id], d.[FileName], a.[PerformedAt]
    FROM [Documents] d WITH (NOLOCK)
    INNER JOIN [AuditLog] a ON d.[Id] = a.[DocumentId] AND a.[Action] = 'DELETE'
    WHERE d.[IsDeleted] = 1
      AND a.[PerformedAt] < @CutoffDate

    SET @DeletedCount = @@ROWCOUNT

    IF @DeletedCount > 0
    BEGIN
        -- Remove from processing queue
        DELETE pq
        FROM [ProcessingQueue] pq
        INNER JOIN #DocsToDelete dtd ON pq.[DocumentId] = dtd.[DocumentId]

        -- Permanently delete
        DELETE d
        FROM [Documents] d
        INNER JOIN #DocsToDelete dtd ON d.[Id] = dtd.[DocumentId]

        -- Log cleanup
        INSERT INTO [AuditLog] ([Action], [Details])
        VALUES ('CLEANUP', 'Permanently deleted ' + CAST(@DeletedCount AS NVARCHAR(10)) + ' documents older than ' + CAST(@DaysOld AS NVARCHAR(10)) + ' days')
    END

    DROP TABLE #DocsToDelete

    SELECT @DeletedCount AS [DeletedCount]
END
GO

-- =============================================
-- Stored Procedure: usp_GetDashboardSummary
-- Aggregated dashboard data with multiple result sets
-- =============================================
IF OBJECT_ID('dbo.usp_GetDashboardSummary', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_GetDashboardSummary]
GO

CREATE PROCEDURE [dbo].[usp_GetDashboardSummary]
AS
BEGIN
    SET NOCOUNT ON

    -- Result set 1: Overall stats
    SELECT
        COUNT(*) AS [TotalDocuments],
        ISNULL(SUM(CASE WHEN [Status] = 2 THEN 1 ELSE 0 END), 0) AS [ProcessedDocuments],
        ISNULL(SUM(CASE WHEN [Status] = 3 THEN 1 ELSE 0 END), 0) AS [FailedDocuments],
        ISNULL(SUM([FileSize]), 0) AS [TotalStorageBytes],
        CAST(ISNULL(SUM([FileSize]), 0) / 1048576.0 AS DECIMAL(10,2)) AS [TotalStorageMB],
        COUNT(DISTINCT [UploadedBy]) AS [UniqueUploaders]
    FROM [Documents] WITH (NOLOCK)
    WHERE [IsDeleted] = 0

    -- Result set 2: Top file types
    SELECT TOP 5
        [FileExtension] AS [Extension],
        COUNT(*) AS [DocumentCount],
        CAST(SUM([FileSize]) / 1048576.0 AS DECIMAL(10,2)) AS [SizeMB],
        CAST(AVG(CAST([FileSize] AS FLOAT)) / 1024.0 AS DECIMAL(10,2)) AS [AvgSizeKB]
    FROM [Documents] WITH (NOLOCK)
    WHERE [IsDeleted] = 0
    GROUP BY [FileExtension]
    ORDER BY [DocumentCount] DESC

    -- Result set 3: Recent activity (last 10 audit entries)
    SELECT TOP 10
        a.[AuditId],
        a.[Action],
        a.[PerformedBy],
        a.[PerformedAt],
        a.[Details],
        d.[FileName]
    FROM [AuditLog] a WITH (NOLOCK)
    LEFT JOIN [Documents] d ON a.[DocumentId] = d.[Id]
    ORDER BY a.[PerformedAt] DESC

    -- Result set 4: Processing queue status
    SELECT
        [Status],
        COUNT(*) AS [Count],
        ISNULL(AVG(DATEDIFF(SECOND, [CreatedAt], ISNULL([CompletedAt], GETDATE()))), 0) AS [AvgProcessingTimeSec]
    FROM [ProcessingQueue] WITH (NOLOCK)
    GROUP BY [Status]
END
GO

-- =============================================
-- Stored Procedure: usp_RetryFailedDocuments
-- Re-queues failed documents for processing
-- =============================================
IF OBJECT_ID('dbo.usp_RetryFailedDocuments', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_RetryFailedDocuments]
GO

CREATE PROCEDURE [dbo].[usp_RetryFailedDocuments]
    @MaxRetries INT = 3
AS
BEGIN
    SET NOCOUNT ON

    DECLARE @RetriedCount INT = 0

    -- Find failed documents that haven't exceeded max retries
    UPDATE d
    SET d.[Status] = 0  -- Reset to Pending
    FROM [Documents] d
    INNER JOIN [ProcessingQueue] pq ON d.[Id] = pq.[DocumentId]
    WHERE d.[Status] = 3
      AND d.[IsDeleted] = 0
      AND pq.[RetryCount] < @MaxRetries

    SET @RetriedCount = @@ROWCOUNT

    -- Update queue entries
    UPDATE pq
    SET pq.[RetryCount] = pq.[RetryCount] + 1,
        pq.[Status] = 'Pending',
        pq.[CompletedAt] = NULL,
        pq.[StartedAt] = NULL,
        pq.[ErrorMessage] = NULL
    FROM [ProcessingQueue] pq
    INNER JOIN [Documents] d ON pq.[DocumentId] = d.[Id]
    WHERE d.[Status] = 0
      AND d.[IsDeleted] = 0
      AND pq.[RetryCount] <= @MaxRetries

    -- Log the retry
    IF @RetriedCount > 0
        INSERT INTO [AuditLog] ([Action], [Details])
        VALUES ('RETRY', 'Re-queued ' + CAST(@RetriedCount AS NVARCHAR(10)) + ' failed documents for reprocessing')

    SELECT @RetriedCount AS [RetriedCount]
END
GO

-- =============================================
-- View: vw_DocumentSummary
-- Denormalized view joining documents with queue info
-- =============================================
IF OBJECT_ID('dbo.vw_DocumentSummary', 'V') IS NOT NULL
    DROP VIEW [dbo].[vw_DocumentSummary]
GO

CREATE VIEW [dbo].[vw_DocumentSummary]
AS
    SELECT
        d.[Id],
        d.[FileName],
        d.[FileExtension],
        d.[FileSize],
        d.[Status],
        CASE d.[Status]
            WHEN 0 THEN 'Pending'
            WHEN 1 THEN 'Processing'
            WHEN 2 THEN 'Processed'
            WHEN 3 THEN 'Failed'
            ELSE 'Unknown'
        END AS [StatusText],
        d.[Summary],
        d.[UploadedBy],
        pq.[CreatedAt] AS [QueuedAt],
        pq.[StartedAt] AS [ProcessingStarted],
        pq.[CompletedAt] AS [ProcessingCompleted],
        DATEDIFF(SECOND, pq.[StartedAt], pq.[CompletedAt]) AS [ProcessingTimeSec],
        pq.[RetryCount],
        CAST(d.[FileSize] / 1024.0 AS DECIMAL(10,2)) AS [FileSizeKB]
    FROM [Documents] d
    LEFT JOIN [ProcessingQueue] pq ON d.[Id] = pq.[DocumentId]
    WHERE d.[IsDeleted] = 0
GO

PRINT 'Database initialization complete.'
GO
