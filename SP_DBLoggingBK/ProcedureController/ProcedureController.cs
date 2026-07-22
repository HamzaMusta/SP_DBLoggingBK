using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using static SP_DBLoggingBK.Models.Model;

namespace SP_DBLoggingBK.Controllers
{
    public class ProcedureController : Controller
    {
        private readonly string _loggingConnectionString;
        private readonly string _targetConnectionString;

        public ProcedureController(IConfiguration configuration)
        {
            _loggingConnectionString = configuration.GetConnectionString("SP_DBLoggingBKContext")!;
            _targetConnectionString = configuration.GetConnectionString("TargetDatabaseConnection")!;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            // جلب قائمة الإجراءات وتمريرها للواجهة
            // جلب قائمة الإجراءات وتمريرها للواجهة
            ViewBag.ProceduresList = await GetTargetProceduresAsync();
            return View();
        }


        // [HttpGet]
        //public async Task<IActionResult> Index()
        //{
        //    var model = new ProcedureOperationModel();

        //    // هذه هي النقطة الأهم: التأكد من إرسال القائمة للـ ViewBag
        //    ViewBag.ProceduresList = await GetTargetProceduresAsync();

        //    return View(model);
        //}
        [HttpPost]
        public async Task<IActionResult> ProcessProcedure(ProcedureOperationModel model)
        {
            // 1. التحقق من صحة المدخلات ووجود المسارات
            if (string.IsNullOrWhiteSpace(model.InputFolder) || string.IsNullOrWhiteSpace(model.OutputFolder))
            {
                ViewBag.Error = "يرجى إدخال مسار مجلد المدخلات ومجلد المخرجات بشكل صحيح.";
                ViewBag.ProceduresList = await GetTargetProceduresAsync();
                return View("Index", model);
            }

            try
            {
                // 2. تنظيف اسم الإجراء لاستخدامه في البحث عن الملفات (إزالة [ ] و dbo.)
                string safeProcName = model.ProcedureName
                                        .Replace("[", "")
                                        .Replace("]", "")
                                        .Replace("dbo.", "");

                using var targetConnection = new SqlConnection(_targetConnectionString);
                await targetConnection.OpenAsync();

                // 3. تصدير النسخة الاحتياطية الحالية من قاعدة البيانات المستهدفة (Target DB)
                string backupFileName = $"{safeProcName}_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.sql";
                string outputFilePath = Path.Combine(model.OutputFolder, backupFileName);

                Directory.CreateDirectory(model.OutputFolder);

                string currentScript = await GetCurrentProcedureScriptAsync(targetConnection, model.ProcedureName);
                await System.IO.File.WriteAllTextAsync(outputFilePath, currentScript);

                // 4. قراءة السكربت الجديد من مجلد المدخلات
                string inputFilePath = Path.Combine(model.InputFolder, $"{safeProcName}.sql");
                if (!System.IO.File.Exists(inputFilePath))
                {
                    ViewBag.Error = $"الملف غير موجود في مجلد المدخلات: {inputFilePath}";
                    ViewBag.ProceduresList = await GetTargetProceduresAsync();
                    return View("Index", model);
                }

                string newScript = await System.IO.File.ReadAllTextAsync(inputFilePath);

                // 5. تقطيع السكربت بناءً على كلمة GO لتجنب أخطاء SQL Server Batching
                var scriptStatements = System.Text.RegularExpressions.Regex.Split(
                    newScript,
                    @"^\s*GO\s*$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline
                );

                // 6. تنفيذ أجزاء السكربت المقسمة بالتتابع
                foreach (var statement in scriptStatements)
                {
                    if (!string.IsNullOrWhiteSpace(statement))
                    {
                        using (var command = new SqlCommand(statement, targetConnection))
                        {
                            await command.ExecuteNonQueryAsync();
                        }
                    }
                }

                // 7. توثيق العملية في قاعدة بيانات التوثيق (Logging DB)
                using var loggingConnection = new SqlConnection(_loggingConnectionString);
                await loggingConnection.OpenAsync();

                await LogOperationAsync(loggingConnection, model.ProcedureName, "REPLACE", inputFilePath, outputFilePath, model.Description);

                ViewBag.Success = "تم تصدير النسخة الاحتياطية واستبدال الإجراء بنجاح وتوثيق العملية!";
            }
            catch (Exception ex)
            {
                ViewBag.Error = $"حدث خطأ أثناء المعالجة: {ex.Message}";
            }

            // إعادة إرسال القائمة المنسدلة للواجهة حتى تظل تعمل
            ViewBag.ProceduresList = await GetTargetProceduresAsync();
            return View("Index", model);
        }
        // دالة لجلب جميع أسماء الإجراءات المخزنة من قاعدة البيانات المستهدفة
        private async Task<List<SelectListItem>> GetTargetProceduresAsync()
        {
            var list = new List<SelectListItem>();

            using var conn = new SqlConnection(_targetConnectionString);
            await conn.OpenAsync();

            // جلب الاسم مع المخطط (Schema) مثل: dbo.ProcedureName
            string query = @"
        SELECT QUOTENAME(s.name) + '.' + QUOTENAME(p.name) AS FullName, p.name AS ProcName
        FROM sys.procedures p
        INNER JOIN sys.schemas s ON p.schema_id = s.schema_id
        WHERE p.is_ms_shipped = 0 
        ORDER BY p.name ASC";

            using var cmd = new SqlCommand(query, conn);
            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                string fullName = reader.GetString(0); // dbo.ProcName
                string procName = reader.GetString(1); // ProcName

                list.Add(new SelectListItem { Value = fullName, Text = procName });
            }

            return list;
        }
        private async Task<string> GetCurrentProcedureScriptAsync(SqlConnection targetConn, string procName)
        {
            string query = "SELECT OBJECT_DEFINITION(OBJECT_ID(@ProcName))";

            using var cmd = new SqlCommand(query, targetConn);
            cmd.Parameters.AddWithValue("@ProcName", procName);

            var result = await cmd.ExecuteScalarAsync();

            if (result != null && result != DBNull.Value)
            {
                return result.ToString()!;
            }

            return $"-- Procedure {procName} does not exist or user lacks VIEW DEFINITION permission.";
        }
        private async Task LogOperationAsync(SqlConnection logConn, string procName, string action, string inputPath, string outputPath, string desc)
        {
            string insertQuery = @"
                INSERT INTO ProcedureLogs (ProcedureName, ActionType, InputFilePath, OutputFilePath, Description, ExecutedAt)
                VALUES (@ProcName, @Action, @InputPath, @OutputPath, @Desc, GETDATE())";

            using var cmd = new SqlCommand(insertQuery, logConn);
            cmd.Parameters.AddWithValue("@ProcName", procName);
            cmd.Parameters.AddWithValue("@Action", action);
            cmd.Parameters.AddWithValue("@InputPath", inputPath);
            cmd.Parameters.AddWithValue("@OutputPath", outputPath);
            //   cmd.Parameters.AddWithValue("@Desc", desc ?? string.Empty);
            cmd.Parameters.AddWithValue("@Desc", string.IsNullOrWhiteSpace(desc) ? (object)DBNull.Value : desc);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}