using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace SP_DBLoggingBK.Controllers
{
    public class SpBackupController : Controller
    {
        private readonly string _targetConnectionString;
        private readonly string _loggingConnectionString;
        private const string DefaultBackupFolder = @"E:\Sp_BackUp";

        public SpBackupController(IConfiguration configuration)
        {
            _targetConnectionString = configuration.GetConnectionString("TargetDatabaseConnection")!;
            _loggingConnectionString = configuration.GetConnectionString("SP_DBLoggingBKContext")!;
        }

        // 1. عرض الصفحة الرئيسية
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var procedures = await GetTargetProceduresAsync();
            ViewBag.TotalCount = procedures.Count;

            var model = new BackupRequestModel
            {
                BackupFolder = DefaultBackupFolder
            };

            return View(model);
        }

        // 2. أخذ نسخة احتياطية لكافة الإجراءات المخزنة دفعة واحدة
        [HttpPost]
        public async Task<IActionResult> CreateAllBackup(BackupRequestModel model)
        {
            try
            {
                // إنشاء مجلد النسخ الاحتياطي إذا لم يكن موجوداً
                string backupFolder = string.IsNullOrWhiteSpace(model.BackupFolder) ? DefaultBackupFolder : model.BackupFolder;
                Directory.CreateDirectory(backupFolder);

                // جلب قائمة بكافة الإجراءات المخزنة
                var procedures = await GetTargetProceduresAsync();

                if (procedures.Count == 0)
                {
                    ViewBag.Error = "لم يتم العثور على أي إجراءات مخزنة في قاعدة البيانات!";
                    return View("Index", model);
                }

                int successCount = 0;
                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

                using var targetConn = new SqlConnection(_targetConnectionString);
                await targetConn.OpenAsync();

                using var logConn = new SqlConnection(_loggingConnectionString);
                await logConn.OpenAsync();

                // التكرار على كل الإجراءات واستخراج كودها وحفظه
                foreach (var procName in procedures)
                {
                    string safeProcName = procName
                                            .Replace("[", "")
                                            .Replace("]", "")
                                            .Replace("dbo.", "");

                    // تسمية الملف باسم الإجراء والتاريخ
                    string fileName = $"{safeProcName}_Backup_{timestamp}.sql";
                    string fullFilePath = Path.Combine(backupFolder, fileName);

                    // جلب كود الإجراء
                    string procScript = await GetCurrentProcedureScriptAsync(targetConn, procName);

                    // كتابة الملف على القرص
                    await System.IO.File.WriteAllTextAsync(fullFilePath, procScript);

                    // توثيق عملية النسخ لهذا الإجراء في جدول Logs
                    await LogBackupOperationAsync(logConn, procName, fullFilePath, model.Description);

                    successCount++;
                }

                ViewBag.Success = $"تم إنشاء النسخ الاحتياطية بنجاح لـ ({successCount}) إجراء مخزن في المسار: {backupFolder}";
                ViewBag.TotalCount = procedures.Count;
            }
            catch (Exception ex)
            {
                ViewBag.Error = $"حدث خطأ أثناء عمل النسخة الاحتياطية الشاملة: {ex.Message}";
            }

            return View("Index", model);
        }

        #region Helper Methods

        // جلب قائمة جميع الإجراءات المخزنة
        private async Task<List<string>> GetTargetProceduresAsync()
        {
            var procedures = new List<string>();
            using var conn = new SqlConnection(_targetConnectionString);
            await conn.OpenAsync();

            string query = "SELECT SPECIFIC_SCHEMA + '.' + SPECIFIC_NAME FROM INFORMATION_SCHEMA.ROUTINES WHERE ROUTINE_TYPE = 'PROCEDURE' ORDER BY SPECIFIC_NAME";
            using var cmd = new SqlCommand(query, conn);
            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                procedures.Add(reader.GetString(0));
            }

            return procedures;
        }

        // جلب كود الإجراء المخزن
        private async Task<string> GetCurrentProcedureScriptAsync(SqlConnection conn, string procName)
        {
            string query = "SELECT ROUTINE_DEFINITION FROM INFORMATION_SCHEMA.ROUTINES WHERE ROUTINE_TYPE = 'PROCEDURE' AND (SPECIFIC_NAME = @ProcName OR '[' + SPECIFIC_SCHEMA + '].[' + SPECIFIC_NAME + ']' = @ProcName)";
            using var cmd = new SqlCommand(query, conn);

            string cleanName = procName.Replace("[", "").Replace("]", "").Replace("dbo.", "");
            cmd.Parameters.AddWithValue("@ProcName", cleanName);

            var result = await cmd.ExecuteScalarAsync();
            return result?.ToString() ?? $"-- No definition found for {procName}";
        }

        // تسجيل العملية في قاعدة بيانات التوثيق
        private async Task LogBackupOperationAsync(SqlConnection logConn, string procName, string outputPath, string? desc)
        {
            string insertQuery = @"
                INSERT INTO ProcedureLogs (ProcedureName, ActionType, InputFilePath, OutputFilePath, Description, ExecutedAt)
                VALUES (@ProcName, 'FULL_BACKUP', '-', @OutputPath, @Desc, GETDATE())";

            using var cmd = new SqlCommand(insertQuery, logConn);
            cmd.Parameters.AddWithValue("@ProcName", procName);
            cmd.Parameters.AddWithValue("@OutputPath", outputPath);

            string note = string.IsNullOrWhiteSpace(desc) ? "نسخة احتياطية شاملة لجميع الإجراءات" : desc;
            cmd.Parameters.AddWithValue("@Desc", note);

            await cmd.ExecuteNonQueryAsync();
        }

        #endregion
    }

    public class BackupRequestModel
    {
        public string BackupFolder { get; set; } = @"E:\Sp_BackUp";
        public string? Description { get; set; }
    }
}