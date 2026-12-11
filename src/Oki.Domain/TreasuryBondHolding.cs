namespace Oki.Domain;

public enum TreasuryBondSeries { EDO = 1, COI, ROR, DOR, TOS, OTS }

public class TreasuryBondHolding
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public TreasuryBondSeries Series { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public int Quantity { get; set; }
    public decimal FirstRatePercent { get; set; }
    public decimal MarginPercent { get; set; }
    public decimal IndexRatePercent { get; set; }
    public decimal FeePerBond { get; set; }
}
