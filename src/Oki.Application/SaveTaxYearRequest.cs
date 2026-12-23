namespace Oki.Application;

public sealed class SaveTaxYearRequest
{
    public required int Year { get; init; }
    public required decimal IkeLimit { get; init; }
    public required decimal IkzeLimit { get; init; }
    public required decimal IkzeSelfEmployedLimit { get; init; }
    public required decimal OkiLimit { get; init; }
    public required decimal PitAllowance { get; init; }
    public required decimal PitThreshold { get; init; }
    public required decimal PitLowerRate { get; init; }
    public required decimal PitUpperRate { get; init; }
    public required decimal BelkaRate { get; init; }
    public required decimal IkzeExitRate { get; init; }
    public required decimal OkiTaxRate { get; init; }
    public decimal? PitLinearRate { get; init; }
    public decimal? ZusPensionDisabilityRate { get; init; }
    public decimal? ZusSicknessRate { get; init; }
    public decimal? ZusAnnualCap { get; init; }
    public decimal? EmploymentKup { get; init; }
    public decimal? YoungReliefLimit { get; init; }
}
