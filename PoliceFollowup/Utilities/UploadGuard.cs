using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web;

namespace SecurityReports.Utilities
{
    /// <summary>
    /// Checks uploaded attachments before they are saved (security scan: "Often Misused: File Upload", CWE-434).
    /// Only documents and images are accepted, the extension must match the file's real content,
    /// and the size is limited. Anything else (.aspx, .config, .class, .exe ...) is refused.
    /// </summary>
    public static class UploadGuard
    {
        public const int MaxBytes = 10 * 1024 * 1024; // 10 MB

        public const string RejectedMessage =
            "نوع الملف غير مسموح. الأنواع المسموحة: PDF، صور (JPG، PNG)، Word، Excel، وبحد أقصى 10 ميجابايت";

        // the value for <input type="file" accept="...">
        public const string AcceptAttribute = ".pdf,.jpg,.jpeg,.png,.doc,.docx,.xls,.xlsx";

        private static readonly byte[] Pdf = { 0x25, 0x50, 0x44, 0x46 };        // %PDF
        private static readonly byte[] Jpg = { 0xFF, 0xD8, 0xFF };
        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] Zip = { 0x50, 0x4B, 0x03, 0x04 };        // docx / xlsx
        private static readonly byte[] Ole = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }; // doc / xls

        private static readonly Dictionary<string, byte[]> Allowed = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            { ".pdf", Pdf }, { ".jpg", Jpg }, { ".jpeg", Jpg }, { ".png", Png },
            { ".docx", Zip }, { ".xlsx", Zip }, { ".doc", Ole }, { ".xls", Ole },
        };

        /// <summary>True when the file is an allowed type, its content matches the extension, and it is not too big.</summary>
        public static bool IsAllowed(HttpPostedFileBase file)
        {
            if (file == null || file.ContentLength <= 0 || file.ContentLength > MaxBytes)
                return false;

            byte[] signature;
            if (!Allowed.TryGetValue(SafeExtension(file.FileName), out signature))
                return false;

            var header = new byte[signature.Length];
            var stream = file.InputStream;
            stream.Position = 0;
            int read = stream.Read(header, 0, header.Length);
            stream.Position = 0; // leave the stream ready for SaveAs
            return read == signature.Length && header.SequenceEqual(signature);
        }

        /// <summary>The extension in lower case; only ever one of the allowed ones once IsAllowed passed.</summary>
        public static string SafeExtension(string fileName)
        {
            try { return (Path.GetExtension(fileName ?? "") ?? "").ToLowerInvariant(); }
            catch (ArgumentException) { return ""; } // invalid characters in the name
        }
    }
}
