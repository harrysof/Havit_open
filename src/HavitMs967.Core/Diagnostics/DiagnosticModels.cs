namespace HavitMs967.Diagnostics;

public sealed class ErrorCodeInfo
{
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string Meaning { get; set; } = "";
    public List<string> LikelyCauses { get; set; } = new();
    public List<string> NextSteps { get; set; } = new();
    public string? OriginalMessageId { get; set; }
    public string? OriginalMessage { get; set; }
    public string? Source { get; set; }
}

public sealed class DiagnosticFinding
{
    public string Id { get; set; } = "";
    public string Severity { get; set; } = "info"; // info, warning, error
    public string Title { get; set; } = "";
    public string Explanation { get; set; } = "";
    public List<string> LikelyCauses { get; set; } = new();
    public List<string> NextSteps { get; set; } = new();
    public string? OriginalMessageId { get; set; }
    public string? OriginalMessage { get; set; }
    public string? Technical { get; set; }
}
