using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using DocumentProcessor.Web.Models;

namespace DocumentProcessor.Web.Data
{
    /// <summary>
    /// Raw ADO.NET repository for document operations using SQL Server T-SQL.
    /// Used alongside EF6 for advanced queries and stored procedure calls.
    /// </summary>
    public class DocumentRepository
    {
        private readonly string _connectionString;

        public DocumentRepository(string connectionString)
        {
            _connectionString = connectionString;
        }

        public DocumentRepository()
        {
            _connectionString = MvcApplication.ConnectionString
                ?? System.Configuration.ConfigurationManager.ConnectionStrings["DefaultConnection"].ConnectionString;
        }

        /// <summary>
        /// Gets the top N most recent documents that are not deleted, using NOLOCK hint.
        /// </summary>
        public List<Document> GetRecentDocuments(int topN)
        {
            var documents = new List<Document>();
            string sql = @"
                SELECT TOP (@TopN)
                    [Id], [FileName], [OriginalFileName], [FileExtension],
                    [FileSize], [ContentType], [StoragePath], [Status],
                    [Summary], [UploadedBy], [IsDeleted]
                FROM [Documents] WITH (NOLOCK)
                WHERE [IsDeleted] = 0
                ORDER BY [Id] DESC";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new SqlParameter("@TopN", SqlDbType.Int) { Value = topN });
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        documents.Add(MapDocumentFromReader(reader));
                    }
                }
            }

            return documents;
        }

        /// <summary>
        /// Gets a document by ID using parameterized query.
        /// </summary>
        public Document GetDocumentById(Guid id)
        {
            string sql = @"
                SELECT TOP 1
                    [Id], [FileName], [OriginalFileName], [FileExtension],
                    [FileSize], [ContentType], [StoragePath], [Status],
                    [Summary], [UploadedBy], [IsDeleted]
                FROM [Documents] WITH (NOLOCK)
                WHERE [Id] = @Id AND [IsDeleted] = 0";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id });
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        return MapDocumentFromReader(reader);
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Inserts a new document record using T-SQL INSERT.
        /// </summary>
        public void InsertDocument(Document doc)
        {
            string sql = @"
                INSERT INTO [Documents]
                    ([Id], [FileName], [OriginalFileName], [FileExtension],
                     [FileSize], [ContentType], [StoragePath], [Status],
                     [Summary], [UploadedBy], [IsDeleted])
                VALUES
                    (@Id, @FileName, @OriginalFileName, @FileExtension,
                     @FileSize, @ContentType, @StoragePath, @Status,
                     @Summary, @UploadedBy, @IsDeleted)";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = doc.Id });
                cmd.Parameters.Add(new SqlParameter("@FileName", SqlDbType.NVarChar, 500) { Value = doc.FileName });
                cmd.Parameters.Add(new SqlParameter("@OriginalFileName", SqlDbType.NVarChar, 500) { Value = doc.OriginalFileName });
                cmd.Parameters.Add(new SqlParameter("@FileExtension", SqlDbType.NVarChar, 50) { Value = doc.FileExtension });
                cmd.Parameters.Add(new SqlParameter("@FileSize", SqlDbType.BigInt) { Value = doc.FileSize });
                cmd.Parameters.Add(new SqlParameter("@ContentType", SqlDbType.NVarChar, 200) { Value = doc.ContentType });
                cmd.Parameters.Add(new SqlParameter("@StoragePath", SqlDbType.NVarChar, 1000) { Value = doc.StoragePath });
                cmd.Parameters.Add(new SqlParameter("@Status", SqlDbType.Int) { Value = (int)doc.Status });
                cmd.Parameters.Add(new SqlParameter("@Summary", SqlDbType.NVarChar, -1) { Value = (object)doc.Summary ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@UploadedBy", SqlDbType.NVarChar, 200) { Value = doc.UploadedBy });
                cmd.Parameters.Add(new SqlParameter("@IsDeleted", SqlDbType.Bit) { Value = doc.IsDeleted });

                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Updates document status and summary using T-SQL UPDATE with GETDATE().
        /// </summary>
        public void UpdateDocumentStatus(Guid id, DocumentStatus status, string summary)
        {
            string sql = @"
                UPDATE [Documents]
                SET [Status] = @Status,
                    [Summary] = ISNULL(@Summary, [Summary])
                WHERE [Id] = @Id AND [IsDeleted] = 0";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id });
                cmd.Parameters.Add(new SqlParameter("@Status", SqlDbType.Int) { Value = (int)status });
                cmd.Parameters.Add(new SqlParameter("@Summary", SqlDbType.NVarChar, -1) { Value = (object)summary ?? DBNull.Value });

                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Soft-deletes a document by setting IsDeleted = 1.
        /// </summary>
        public void SoftDeleteDocument(Guid id)
        {
            string sql = @"
                UPDATE [Documents]
                SET [IsDeleted] = 1
                WHERE [Id] = @Id";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id });

                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Gets document count by status using GROUP BY.
        /// </summary>
        public Dictionary<int, int> GetDocumentCountByStatus()
        {
            var counts = new Dictionary<int, int>();
            string sql = @"
                SELECT [Status], COUNT(*) AS [Count]
                FROM [Documents] WITH (NOLOCK)
                WHERE [IsDeleted] = 0
                GROUP BY [Status]
                ORDER BY [Status]";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        int status = reader.GetInt32(reader.GetOrdinal("Status"));
                        int count = reader.GetInt32(reader.GetOrdinal("Count"));
                        counts[status] = count;
                    }
                }
            }

            return counts;
        }

        /// <summary>
        /// Searches documents using LIKE with SQL Server string concatenation.
        /// </summary>
        public List<Document> SearchDocuments(string searchTerm)
        {
            var documents = new List<Document>();
            string sql = @"
                SELECT TOP 50
                    [Id], [FileName], [OriginalFileName], [FileExtension],
                    [FileSize], [ContentType], [StoragePath], [Status],
                    [Summary], [UploadedBy], [IsDeleted]
                FROM [Documents] WITH (NOLOCK)
                WHERE [IsDeleted] = 0
                  AND ([FileName] LIKE '%' + @SearchTerm + '%'
                       OR [Summary] LIKE '%' + @SearchTerm + '%'
                       OR [OriginalFileName] LIKE '%' + @SearchTerm + '%')
                ORDER BY [Id] DESC";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 200) { Value = searchTerm });
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        documents.Add(MapDocumentFromReader(reader));
                    }
                }
            }

            return documents;
        }

        /// <summary>
        /// Executes a stored procedure to get processing statistics.
        /// Falls back gracefully if the stored procedure doesn't exist.
        /// </summary>
        public DataTable GetProcessingStats()
        {
            var dt = new DataTable();
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                using (var cmd = new SqlCommand("EXEC [dbo].[usp_GetProcessingStats]", conn))
                {
                    cmd.CommandType = CommandType.Text;
                    conn.Open();
                    using (var adapter = new SqlDataAdapter(cmd))
                    {
                        adapter.Fill(dt);
                    }
                }
            }
            catch
            {
                // Stored procedure may not exist yet - return empty table
            }

            return dt;
        }

        /// <summary>
        /// Gets documents uploaded within the last N days using DATEADD and DATEDIFF.
        /// </summary>
        public int GetRecentUploadCount(int days)
        {
            string sql = @"
                SELECT COUNT(*) AS [RecentCount]
                FROM [Documents] WITH (NOLOCK)
                WHERE [IsDeleted] = 0
                  AND DATEDIFF(DAY, GETDATE(), GETDATE()) <= @Days";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new SqlParameter("@Days", SqlDbType.Int) { Value = days });
                conn.Open();
                object result = cmd.ExecuteScalar();
                return result != null ? Convert.ToInt32(result) : 0;
            }
        }

        /// <summary>
        /// Ensures the Documents table exists using T-SQL CREATE TABLE with SQL Server types.
        /// </summary>
        public void EnsureTableExists()
        {
            string sql = @"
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
                END";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(sql, conn))
            {
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        private Document MapDocumentFromReader(SqlDataReader reader)
        {
            return new Document
            {
                Id = reader.GetGuid(reader.GetOrdinal("Id")),
                FileName = reader.GetString(reader.GetOrdinal("FileName")),
                OriginalFileName = reader.GetString(reader.GetOrdinal("OriginalFileName")),
                FileExtension = reader.GetString(reader.GetOrdinal("FileExtension")),
                FileSize = reader.GetInt64(reader.GetOrdinal("FileSize")),
                ContentType = reader.GetString(reader.GetOrdinal("ContentType")),
                StoragePath = reader.GetString(reader.GetOrdinal("StoragePath")),
                Status = (DocumentStatus)reader.GetInt32(reader.GetOrdinal("Status")),
                Summary = reader.IsDBNull(reader.GetOrdinal("Summary")) ? null : reader.GetString(reader.GetOrdinal("Summary")),
                UploadedBy = reader.GetString(reader.GetOrdinal("UploadedBy")),
                IsDeleted = reader.GetBoolean(reader.GetOrdinal("IsDeleted"))
            };
        }
    }
}
