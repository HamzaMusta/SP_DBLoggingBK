using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

namespace SP_DBLoggingBK.Controllers
{
    public class ProcedureLogController : Controller
    {
        private readonly string _loggingConnectionString;

        public ProcedureLogController(IConfiguration configuration)
        {
            _loggingConnectionString = configuration.GetConnectionString("SP_DBLoggingBKContext")!;
        }

        // عرض قائمة السجلات
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var logs = await GetProcedureLogsAsync();
            return View(logs);
        }

        // دالة لجلب البيانات من قاعدة البيانات
        private async Task<List<ProcedureLogModel>> GetProcedureLogsAsync()
        {
            var list = new List<ProcedureLogModel>();

            using var conn = new SqlConnection(_loggingConnectionString);
            await conn.OpenAsync();

            string query = @"
                SELECT Id, ProcedureName, ActionType, InputFilePath, OutputFilePath, Description, ExecutedAt
                FROM ProcedureLogs
                ORDER BY ExecutedAt DESC";

            using var cmd = new SqlCommand(query, conn);
            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                list.Add(new ProcedureLogModel
                {
                    Id = reader.GetInt32(0),
                    ProcedureName = reader.GetString(1),
                    ActionType = reader.GetString(2),
                    InputFilePath = reader.IsDBNull(3) ? "-" : reader.GetString(3),
                    OutputFilePath = reader.IsDBNull(4) ? "-" : reader.GetString(4),
                    Description = reader.IsDBNull(5) ? "-" : reader.GetString(5),
                    ExecutedAt = reader.GetDateTime(6)
                });
            }

            return list;
        }
    }

    // موديل خاص بعرض السجل
    public class ProcedureLogModel
    {
        public int Id { get; set; }
        public string ProcedureName { get; set; } = string.Empty;
        public string ActionType { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string OutputFilePath { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime ExecutedAt { get; set; }
    }
}