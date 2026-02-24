using System.Data.Entity;
using DocumentProcessor.Web.Models;

namespace DocumentProcessor.Web.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext()
            : base(MvcApplication.ConnectionString ?? "name=DefaultConnection")
        {
        }

        public DbSet<Document> Documents { get; set; }

        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Document>()
                .ToTable("Documents")
                .HasKey(d => d.Id);

            modelBuilder.Entity<Document>()
                .Property(d => d.FileName)
                .HasMaxLength(500)
                .IsRequired();

            modelBuilder.Entity<Document>()
                .Property(d => d.OriginalFileName)
                .HasMaxLength(500)
                .IsRequired();

            modelBuilder.Entity<Document>()
                .Property(d => d.FileExtension)
                .HasMaxLength(50)
                .IsRequired();

            modelBuilder.Entity<Document>()
                .Property(d => d.ContentType)
                .HasMaxLength(200)
                .IsRequired();

            modelBuilder.Entity<Document>()
                .Property(d => d.StoragePath)
                .HasMaxLength(1000)
                .IsRequired();

            modelBuilder.Entity<Document>()
                .Property(d => d.Summary)
                .HasColumnType("NVARCHAR(MAX)");

            modelBuilder.Entity<Document>()
                .Property(d => d.UploadedBy)
                .HasMaxLength(200)
                .IsRequired();

            base.OnModelCreating(modelBuilder);
        }
    }
}
