using System.Text.RegularExpressions;
namespace cn.felix.wowBot.Model.Auctions;
public static class AuctionPriceAggregation
{
    public static List<AuctionExportListing> Aggregate(AuctionExport export)
    {
        var groups = new Dictionary<(string, long?), AuctionExportListing>();
        foreach (var row in export.Listings)
        {
            long? price = export.SchemaVersion switch
            {
                1 => row.BuyoutCopper.HasValue ? row.BuyoutCopper.Value / row.Quantity : null,
                2 => row.PriceCopper > 0 ? row.PriceCopper / row.PriceQuantity : null,
                _ => row.UnitPriceCopper
            };
            var itemString = Regex.Match(row.ItemLink, @"\|H(item:[^|]*)\|h").Groups[1].Value;
            var key = (itemString, price);
            if (!groups.TryGetValue(key, out var target))
            {
                target = new AuctionExportListing { SourceIndex = groups.Count + 1,
                    ItemId = row.ItemId, ItemLink = row.ItemLink, Name = row.Name, QualityId = row.QualityId,
                    ItemLevel = row.ItemLevel, RequiredLevel = row.RequiredLevel, ClassId = row.ClassId,
                    SubclassId = row.SubclassId, VendorSellPriceCopper = row.VendorSellPriceCopper,
                    UnitPriceCopper = price, SourceListingCount = 0 };
                groups.Add(key, target);
            }
            target.Quantity = checked(target.Quantity + row.Quantity);
            target.SourceListingCount = checked(target.SourceListingCount + (export.SchemaVersion == 1 ? 1 : row.SourceListingCount));
        }
        return groups.Values.ToList();
    }
}
