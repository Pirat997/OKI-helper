namespace Oki.Domain;

public class CalculationRun
{
    public int Id { get; set; }
    public required string Type { get; set; }
    public required string UserId { get; set; }
    [Encrypted] public required string InputJson { get; set; }
    [Encrypted] public required string OutputJson { get; set; }
    public required string EngineVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
