namespace SISB.Entities
{
    /// <summary>
    /// Centralized moving weighted-average inventory valuation calculations.
    /// All monetary results are rounded to the Product.WAC scale (2 decimals).
    /// </summary>
    public static class InventoryCosting
    {
        /// <summary>
        /// Returns the effective unit cost for stock already on hand.
        /// PurchasePrice is used only as a legacy opening-cost fallback when
        /// stock exists but WAC was never initialized by older receiving code.
        /// </summary>
        public static decimal GetEffectiveWac(
            decimal onHandQuantity,
            decimal weightedAverageCost,
            decimal openingCostFallback)
        {
            if (onHandQuantity < 0m)
                throw new ArgumentOutOfRangeException(nameof(onHandQuantity));

            if (weightedAverageCost < 0m)
                throw new ArgumentOutOfRangeException(nameof(weightedAverageCost));

            if (openingCostFallback < 0m)
                throw new ArgumentOutOfRangeException(nameof(openingCostFallback));

            if (onHandQuantity == 0m)
                return 0m;

            if (weightedAverageCost > 0m)
                return RoundCost(weightedAverageCost);

            if (openingCostFallback <= 0m)
            {
                throw new InvalidOperationException(
                    "This product has stock but no valid WAC or opening purchase cost. " +
                    "Set an opening inventory cost before processing this stock movement.");
            }

            return RoundCost(openingCostFallback);
        }

        /// <summary>
        /// Calculates the new moving weighted-average unit cost after stock is
        /// received or returned at a known unit cost.
        /// </summary>
        public static decimal CalculateWeightedAverageCost(
            decimal onHandQuantity,
            decimal currentWac,
            decimal incomingQuantity,
            decimal incomingUnitCost,
            decimal openingCostFallback)
        {
            if (onHandQuantity < 0m)
                throw new ArgumentOutOfRangeException(nameof(onHandQuantity));

            if (currentWac < 0m)
                throw new ArgumentOutOfRangeException(nameof(currentWac));

            if (incomingQuantity <= 0m)
                throw new ArgumentOutOfRangeException(nameof(incomingQuantity));

            if (incomingUnitCost < 0m)
                throw new ArgumentOutOfRangeException(nameof(incomingUnitCost));

            if (openingCostFallback < 0m)
                throw new ArgumentOutOfRangeException(nameof(openingCostFallback));

            // When no stock remains, the next receipt establishes a fresh unit cost.
            if (onHandQuantity == 0m)
                return RoundCost(incomingUnitCost);

            var effectiveCurrentWac = GetEffectiveWac(
                onHandQuantity,
                currentWac,
                openingCostFallback);

            var totalQuantity = onHandQuantity + incomingQuantity;
            var totalInventoryCost =
                (onHandQuantity * effectiveCurrentWac) +
                (incomingQuantity * incomingUnitCost);

            return RoundCost(totalInventoryCost / totalQuantity);
        }

        private static decimal RoundCost(decimal amount) =>
            decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    }
}