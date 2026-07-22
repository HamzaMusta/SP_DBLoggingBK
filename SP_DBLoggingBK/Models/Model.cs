namespace SP_DBLoggingBK.Models
{
    public class Model
    {

        public class ProcedureOperationModel
        {
            public string ?ProcedureName { get; set; } = string.Empty;
            public string ?InputFolder { get; set; } = string.Empty;
            public string ?OutputFolder { get; set; } = string.Empty;
            public string Description { get; set; } = string.Empty;
        }

        public class ProcedureLog
        {
            public int Id { get; set; }
            public string ProcedureName { get; set; } = string.Empty;
            public string ActionType { get; set; } = string.Empty;
            public string? InputFilePath { get; set; }
            public string? OutputFilePath { get; set; }
            public string? Description { get; set; }
            public DateTime ExecutedAt { get; set; }
        }

    }
}
