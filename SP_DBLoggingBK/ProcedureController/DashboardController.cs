using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace SP_DBLoggingBK.Controllers
{
    public class DashboardController : Controller
    {
        private readonly string _loggingConnectionString;
        private readonly string _targetConnectionString;

        public DashboardController(IConfiguration configuration)
        {
            _loggingConnectionString = configuration.GetConnectionString("SP_DBLoggingBKContext")!;
            _targetConnectionString = configuration.GetConnectionString("SP_DBLoggingBKContext")!;
        }

        public async Task<IActionResult> Index()
        {
            var stats = new DashboardStatsModel();

            try
            {
                // 1. عدد الإجراءات المخزنة في قاعدة البيانات
                using (var targetConn = new SqlConnection(_targetConnectionString))
                {
                    await targetConn.OpenAsync();
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM INFORMATION_SCHEMA.ROUTINES WHERE ROUTINE_TYPE = 'PROCEDURE'", targetConn);
                    stats.TotalProcedures = (int)(await cmd.ExecuteScalarAsync() ?? 0);
                }

                // 2. إحصائيات السجلات والعمليات
                using (var logConn = new SqlConnection(_loggingConnectionString))
                {
                    await logConn.OpenAsync();

                    // إجمالي العمليات
                    using var cmd1 = new SqlCommand("SELECT COUNT(*) FROM ProcedureLogs", logConn);
                    stats.TotalLogOperations = (int)(await cmd1.ExecuteScalarAsync() ?? 0);

                    // عمليات النسخ الاحتياطي الكامل
                    using var cmd2 = new SqlCommand("SELECT COUNT(*) FROM ProcedureLogs WHERE ActionType LIKE '%BACKUP%'", logConn);
                    stats.TotalBackups = (int)(await cmd2.ExecuteScalarAsync() ?? 0);

                    // عمليات الاستبدال
                    using var cmd3 = new SqlCommand("SELECT COUNT(*) FROM ProcedureLogs WHERE ActionType = 'REPLACE'", logConn);
                    stats.TotalReplacements = (int)(await cmd3.ExecuteScalarAsync() ?? 0);
                }
            }
            catch
            {
                // في حال حدوث أي خطأ في جلب الإحصائيات تظل القيم 0
            }

            return View(stats);
        }
    }

    public class DashboardStatsModel
    {
        public int TotalProcedures { get; set; }
        public int TotalLogOperations { get; set; }
        public int TotalBackups { get; set; }
        public int TotalReplacements { get; set; }
    }
}