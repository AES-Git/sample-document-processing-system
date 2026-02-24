using System;
using System.Web.Mvc;
using DocumentProcessor.Web.Data;

namespace DocumentProcessor.Web.Controllers
{
    public class DocumentController : Controller
    {
        public ActionResult Details(Guid id)
        {
            // Use ADO.NET repository to fetch document
            var repo = new DocumentRepository();
            var doc = repo.GetDocumentById(id);

            if (doc == null)
            {
                return HttpNotFound();
            }

            ViewBag.DbInfo = MvcApplication.DbInfo;
            return View(doc);
        }
    }
}
