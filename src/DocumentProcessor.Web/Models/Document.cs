using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DocumentProcessor.Web.Models
{
    public enum DocumentStatus { Pending, Processing, Processed, Failed }

    [Table("Documents")]
    public class Document
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        [StringLength(500)]
        public string FileName { get; set; }

        [Required]
        [StringLength(500)]
        public string OriginalFileName { get; set; }

        [Required]
        [StringLength(50)]
        public string FileExtension { get; set; }

        public long FileSize { get; set; }

        [Required]
        [StringLength(200)]
        public string ContentType { get; set; }

        [Required]
        [StringLength(1000)]
        public string StoragePath { get; set; }

        public DocumentStatus Status { get; set; }

        public string Summary { get; set; }

        [Required]
        [StringLength(200)]
        public string UploadedBy { get; set; }

        public bool IsDeleted { get; set; }
    }
}
