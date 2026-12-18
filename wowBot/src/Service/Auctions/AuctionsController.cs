using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.Entity;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Service.Auctions;

[ApiController]
[Route("api/auctions")]
public sealed class AuctionsController(DatabaseAgent database) : ControllerBase
{
    /// <summary>Returns offline auction collection batches, newest first.</summary>
    [HttpGet("batches")]
    public async Task<ActionResult<IReadOnlyList<AuctionBatchResponse>>> GetBatches(CancellationToken cancellationToken)
    {
        var rows = await database.TAuctionCollectionBatch.AsNoTracking()
            .OrderByDescending(x => x.StartedAtUtc)
            .Select(x => new AuctionBatchResponse(x.Id, x.Region, x.StartedAtUtc, x.CompletedAtUtc,
                (int)x.Status, x.ExpectedSnapshotCount, x.SuccessfulSnapshotCount,
                database.TAuctionSnapshot.Where(s => s.BatchId == x.Id && s.SourceType == AuctionSourceType.Auctions)
                    .Sum(s => (long?)s.ListingCount) ?? 0))
            .ToListAsync(cancellationToken);
        return Ok(rows);
    }

    /// <summary>Searches auction listings from one offline collection batch.</summary>
    [HttpGet("batches/{batchId:long}/listings")]
    public async Task<ActionResult<AuctionPageResponse<AuctionListingResponse>>> SearchListings(
        long batchId, [FromQuery] string? search, [FromQuery] int? qualityId,
        [FromQuery] long? minUnitPriceCopper, [FromQuery] long? maxUnitPriceCopper,
        [FromQuery] int? minItemLevel, [FromQuery] int? maxItemLevel,
        [FromQuery] long? minQuantity, [FromQuery] long? maxQuantity,
        [FromQuery] string? timeLeft, [FromQuery] int page = 1, [FromQuery] int pageSize = 100,
        CancellationToken cancellationToken = default)
    {
        if (pageSize is < 1 or > 200 || page < 1 || page > int.MaxValue / pageSize)
            return BadRequest(new { error = "页码须大于 0，每页条数须为 1 到 200。" });
        if (search?.Length > 128 || timeLeft?.Length > 32)
            return BadRequest(new { error = "搜索词或时限筛选值过长。" });
        if (!await database.TAuctionCollectionBatch.AsNoTracking().AnyAsync(x => x.Id == batchId, cancellationToken))
            return NotFound(new { error = "未找到该拍卖行采集批次。" });

        var query = from listing in database.TAuctionListing.AsNoTracking()
                    join snapshot in database.TAuctionSnapshot.AsNoTracking() on listing.SnapshotId equals snapshot.Id
                    join variant in database.TAuctionItemVariant.AsNoTracking() on listing.VariantId equals variant.Id
                    where snapshot.BatchId == batchId && snapshot.SourceType == AuctionSourceType.Auctions
                    let itemName = database.TAuctionItem.Where(x => x.Region == variant.Region && x.ApiItemId == variant.ApiItemId && (variant.GameVersion != "addon-forever" || x.StaticNamespace == snapshot.Namespace))
                        .OrderBy(x => x.Locale).Select(x => x.Name).FirstOrDefault()
                    let quality = database.TAuctionItem.Where(x => x.Region == variant.Region && x.ApiItemId == variant.ApiItemId && (variant.GameVersion != "addon-forever" || x.StaticNamespace == snapshot.Namespace))
                        .OrderBy(x => x.Locale).Select(x => x.QualityId).FirstOrDefault()
                    let itemLevel = database.TAuctionItem.Where(x => x.Region == variant.Region && x.ApiItemId == variant.ApiItemId && (variant.GameVersion != "addon-forever" || x.StaticNamespace == snapshot.Namespace))
                        .OrderBy(x => x.Locale).Select(x => x.ItemLevel).FirstOrDefault()
                    let houseName = (from relation in database.TAuctionRulesetHouse
                                     join house in database.TAuctionHouse on relation.HouseId equals house.Id
                                     where relation.Id == snapshot.RulesetHouseId
                                     select house.Name).FirstOrDefault()
                    let unitPrice = listing.UnitPriceCopper ?? (listing.Quantity > 0 && listing.BuyoutCopper.HasValue
                        ? listing.BuyoutCopper / listing.Quantity : null)
                    select new
                    {
                        ListingId = listing.Id, listing.ApiAuctionId, ItemId = variant.ApiItemId,
                        Name = itemName ?? "", QualityId = quality, ItemLevel = itemLevel, variant.Context,
                        listing.Quantity, listing.BuyoutCopper, listing.UnitPriceCopper, UnitPrice = unitPrice,
                        listing.TimeLeft, House = houseName ?? "未知拍卖行", Region = variant.Region, snapshot.FetchedAtUtc
                    };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            if (long.TryParse(term, out var itemId))
                query = query.Where(x => x.ItemId == itemId || x.Name.ToLower().Contains(term) || x.House.ToLower().Contains(term));
            else
                query = query.Where(x => x.Name.ToLower().Contains(term) || x.House.ToLower().Contains(term));
        }
        if (qualityId.HasValue) query = query.Where(x => x.QualityId == qualityId.Value);
        if (minUnitPriceCopper.HasValue) query = query.Where(x => x.UnitPrice >= minUnitPriceCopper.Value);
        if (maxUnitPriceCopper.HasValue) query = query.Where(x => x.UnitPrice <= maxUnitPriceCopper.Value);
        if (minItemLevel.HasValue) query = query.Where(x => x.ItemLevel >= minItemLevel.Value);
        if (maxItemLevel.HasValue) query = query.Where(x => x.ItemLevel <= maxItemLevel.Value);
        if (minQuantity.HasValue) query = query.Where(x => x.Quantity >= minQuantity.Value);
        if (maxQuantity.HasValue) query = query.Where(x => x.Quantity <= maxQuantity.Value);
        if (!string.IsNullOrWhiteSpace(timeLeft)) query = query.Where(x => x.TimeLeft == timeLeft);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(x => x.Name).ThenBy(x => x.UnitPrice).ThenBy(x => x.ListingId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new AuctionListingResponse(x.ListingId, x.ApiAuctionId, x.ItemId,
                string.IsNullOrEmpty(x.Name) ? $"物品 #{x.ItemId}" : x.Name, x.QualityId, x.ItemLevel,
                x.Context, x.Quantity, x.BuyoutCopper, x.UnitPriceCopper, x.UnitPrice, x.TimeLeft,
                x.House, x.Region, x.FetchedAtUtc))
            .ToListAsync(cancellationToken);
        return Ok(new AuctionPageResponse<AuctionListingResponse>(items, page, pageSize, totalCount));
    }
}
