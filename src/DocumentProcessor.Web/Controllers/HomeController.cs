using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using DocumentProcessor.Web.Data;
using DocumentProcessor.Web.Models;
using DocumentProcessor.Web.Services;

namespace DocumentProcessor.Web.Controllers
{
    public class HomeController : Controller
    {
        public ActionResult Index()
        {
            var documents = new List<Document>();
            string errorMessage = null;

            try
            {
                // Use ADO.NET repository for read operations
                var repo = new DocumentRepository();
                documents = repo.GetRecentDocuments(50);
            }
            catch (Exception ex)
            {
                errorMessage = "Could not load documents: " + ex.Message;
                System.Diagnostics.Debug.WriteLine("Error loading documents: " + ex.ToString());
            }

            ViewBag.Documents = documents;
            ViewBag.ErrorMessage = errorMessage;
            ViewBag.DbInfo = MvcApplication.DbInfo;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Upload()
        {
            var messages = new List<UploadMessage>();
            var validExts = new[] { ".pdf", ".doc", ".docx", ".txt", ".xlsx", ".xls", ".csv" };
            long maxFileSize = 50 * 1024 * 1024; // 50MB

            if (Request.Files.Count == 0)
            {
                TempData["Messages"] = new List<UploadMessage>
                {
                    new UploadMessage { Text = "No files selected", Type = "warning" }
                };
                return RedirectToAction("Index");
            }

            var storage = new FileStorageService();
            var processor = new DocumentProcessingService();

            for (int i = 0; i < Request.Files.Count; i++)
            {
                HttpPostedFileBase file = Request.Files[i];
                if (file == null || file.ContentLength == 0) continue;

                string ext = Path.GetExtension(file.FileName);
                if (ext != null) ext = ext.ToLowerInvariant();

                if (file.ContentLength > maxFileSize)
                {
                    messages.Add(new UploadMessage { Text = "'" + file.FileName + "' exceeds max size", Type = "warning" });
                    continue;
                }

                if (!validExts.Contains(ext))
                {
                    messages.Add(new UploadMessage { Text = "'" + file.FileName + "' unsupported format", Type = "warning" });
                    continue;
                }

                try
                {
                    var doc = new Document
                    {
                        Id = Guid.NewGuid(),
                        FileName = file.FileName,
                        OriginalFileName = file.FileName,
                        FileExtension = ext,
                        ContentType = file.ContentType,
                        FileSize = file.ContentLength,
                        Status = DocumentStatus.Pending,
                        UploadedBy = "System"
                    };

                    // Save file to disk
                    doc.StoragePath = await storage.SaveDocumentAsync(file.InputStream, file.FileName);

                    // Save document record using EF6
                    using (var db = new AppDbContext())
                    {
                        db.Documents.Add(doc);
                        db.SaveChanges();
                    }

                    // Process document (AI classification + summarization)
                    try
                    {
                        await processor.ProcessDocumentAsync(doc.Id);
                        messages.Add(new UploadMessage { Text = "'" + file.FileName + "' uploaded and processed", Type = "success" });
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine("Process failed: " + ex.ToString());
                        messages.Add(new UploadMessage { Text = "'" + file.FileName + "' uploaded but processing failed", Type = "warning" });
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("Upload failed: " + ex.ToString());
                    messages.Add(new UploadMessage { Text = "Failed '" + file.FileName + "'", Type = "danger" });
                }
            }

            TempData["Messages"] = messages;
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Delete(Guid id)
        {
            try
            {
                // Use ADO.NET for soft delete
                var repo = new DocumentRepository();
                repo.SoftDeleteDocument(id);
                TempData["Messages"] = new List<UploadMessage>
                {
                    new UploadMessage { Text = "Document deleted", Type = "success" }
                };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Delete failed: " + ex.ToString());
                TempData["Messages"] = new List<UploadMessage>
                {
                    new UploadMessage { Text = "Failed to delete document", Type = "danger" }
                };
            }

            return RedirectToAction("Index");
        }
    }

    public class UploadMessage
    {
        public string Text { get; set; }
        public string Type { get; set; }
    }
}
