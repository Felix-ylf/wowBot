using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.Entity;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Service.Auctions;

[ApiController]
[Route("api/auctions/products")]
public sealed class AuctionProductsController(DatabaseAgent database) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Search(string? search, int page = 1, int pageSize = 50, CancellationToken cancellationToken = default, string? category = null, bool categoriesOnly = false)
    {
        if (page < 1 || pageSize is < 1 or > 100 || page > int.MaxValue / pageSize || search?.Length > 128)
            return BadRequest(new { error = "查询参数无效。" });
        var query = (from l in database.TAuctionListing.AsNoTracking()
                     join s in database.TAuctionSnapshot on l.SnapshotId equals s.Id
                     join v in database.TAuctionItemVariant on l.VariantId equals v.Id
                     where s.SourceType == AuctionSourceType.Auctions
                     select new { VariantId = v.Id, v.ApiItemId, v.Region, v.GameVersion, s.RulesetHouseId, s.Namespace }).Distinct();
        var products = from p in query
                       let name = database.TAuctionItem.Where(i => i.Region == p.Region && i.ApiItemId == p.ApiItemId
                           && (p.GameVersion != "addon-forever" || i.StaticNamespace == p.Namespace))
                           .OrderBy(i => i.Locale).Select(i => i.Name).FirstOrDefault() ?? ""
                       let house = (from r in database.TAuctionRulesetHouse join h in database.TAuctionHouse on r.HouseId equals h.Id
                                    where r.Id == p.RulesetHouseId select h.Name).FirstOrDefault() ?? "未知拍卖行"
                       let classId = database.TAuctionItem.Where(i => i.Region == p.Region && i.ApiItemId == p.ApiItemId
                           && (p.GameVersion != "addon-forever" || i.StaticNamespace == p.Namespace))
                           .OrderBy(i => i.Locale).Select(i => i.ClassId).FirstOrDefault()
                       select new { p, name, house, classId };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            long.TryParse(term, out var id);
            products = products.Where(x => x.name.Contains(term) || x.p.ApiItemId == id);
        }
        if (categoriesOnly)
        {
            var counts = await products.GroupBy(x => x.classId)
                .Select(g => new AuctionProductCategory(g.Key, g.Count())).ToListAsync(cancellationToken);
            return Ok(counts);
        }
        if (category == "equipment") products = products.Where(x => x.classId == 2 || x.classId == 4);
        else if (category == "unknown") products = products.Where(x => x.classId == null);
        else if (!string.IsNullOrEmpty(category))
        {
            if (!int.TryParse(category, out var categoryId)) return BadRequest(new { error = "分类无效。" });
            products = products.Where(x => x.classId == categoryId);
        }
        var count = await products.CountAsync(cancellationToken);
        var rows = await products.OrderBy(x => x.p.ApiItemId).ThenBy(x => x.p.VariantId)
            .ThenBy(x => x.p.RulesetHouseId).ThenBy(x => x.p.Namespace)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new AuctionProductResponse(x.p.VariantId, x.p.ApiItemId, x.name == "" ? "未命名商品" : x.name,
                x.p.Region, x.p.GameVersion, x.p.RulesetHouseId, x.house, x.p.Namespace, x.classId)).ToListAsync(cancellationToken);
        return Ok(new AuctionPageResponse<AuctionProductResponse>(rows, page, pageSize, count));
    }

    [HttpGet("{variantId:long}/report")]
    public async Task<IActionResult> Report(long variantId, long houseId, string ns, DateTime? from, DateTime? to,
        CancellationToken cancellationToken)
    {
        if (variantId <= 0 || houseId <= 0 || string.IsNullOrWhiteSpace(ns) || (@from.HasValue && to.HasValue && from >= to))
            return BadRequest(new { error = "请选择有效商品和日期范围。" });
        var rows = await (from l in database.TAuctionListing.AsNoTracking()
                          join s in database.TAuctionSnapshot on l.SnapshotId equals s.Id
                          where l.VariantId == variantId && s.RulesetHouseId == houseId && s.Namespace == ns
                            && s.SourceType == AuctionSourceType.Auctions && (!@from.HasValue || s.FetchedAtUtc >= @from.Value) && (!to.HasValue || s.FetchedAtUtc < to.Value)
                            && l.Quantity > 0 && l.UnitPriceCopper > 0
                          select new { s.Id, s.FetchedAtUtc, UnitPriceCopper = l.UnitPriceCopper ?? 0, l.Quantity }).ToListAsync(cancellationToken);
        var points = rows.GroupBy(x => new { x.Id, x.FetchedAtUtc })
            .OrderBy(g => g.Key.FetchedAtUtc).ThenBy(g => g.Key.Id)
            .Select(g => new AuctionTrendPoint(g.Key.FetchedAtUtc, g.Min(x => (decimal)x.UnitPriceCopper),
                g.Sum(x => (decimal)x.UnitPriceCopper * x.Quantity) / g.Sum(x => (decimal)x.Quantity),
                g.Sum(x => x.Quantity))).ToList();
        return Ok(new AuctionProductReport(points));
    }
}




