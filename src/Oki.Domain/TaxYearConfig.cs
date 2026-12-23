using System.Text.Json.Serialization;

namespace Oki.Domain;

public class TaxYearConfig
{
    [JsonRequired] public int Year { get; set; }
    [JsonRequired] public decimal IkeLimit { get; set; }
    [JsonRequired] public decimal IkzeLimit { get; set; }
    [JsonRequired] public decimal IkzeSelfEmployedLimit { get; set; }
    [JsonRequired] public decimal OkiLimit { get; set; }
    [JsonRequired] public decimal PitAllowance { get; set; }
    [JsonRequired] public decimal PitThreshold { get; set; }
    [JsonRequired] public decimal PitLowerRate { get; set; }
    [JsonRequired] public decimal PitUpperRate { get; set; }
    [JsonRequired] public decimal BelkaRate { get; set; }
    [JsonRequired] public decimal IkzeExitRate { get; set; }
    [JsonRequired] public decimal OkiTaxRate { get; set; }
    // Optional in JSON so older clients keep working; the PIT linear rate for self-employed taxpayers.
    public decimal PitLinearRate { get; set; } = 0.19m;

    // Optional in JSON; defaults use 2026 rules (ZUS cap: Monitor Polski 2025, poz. 1206).
    public decimal ZusPensionDisabilityRate { get; set; } = 0.1126m;
    public decimal ZusSicknessRate { get; set; } = 0.0245m;
    public decimal ZusAnnualCap { get; set; } = 282_600m;
    public decimal EmploymentKup { get; set; } = 3_000m;
    public decimal YoungReliefLimit { get; set; } = 85_528m;

    // Seed only at migration time; never replace an administrator's edits on startup.
    // 2027 carries forward non-OKI values and models an illustrative, unverified OKI scenario.
    public static TaxYearConfig[] SeedData() => [Defaults(2026, 0, 0), Defaults(2027, 100_000, 0.0085m)];

    private static TaxYearConfig Defaults(int year, decimal okiLimit, decimal okiTaxRate) => new()
    {
        Year = year, IkeLimit = 28_260, IkzeLimit = 11_304, IkzeSelfEmployedLimit = 16_956,
        OkiLimit = okiLimit, PitAllowance = 30_000, PitThreshold = 120_000,
        PitLowerRate = 0.12m, PitUpperRate = 0.32m, BelkaRate = 0.19m,
        IkzeExitRate = 0.10m, OkiTaxRate = okiTaxRate, PitLinearRate = 0.19m
    };
}
