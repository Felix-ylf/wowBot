using System.Buffers.Binary;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.Entity;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Service.Auctions;

public sealed class AuctionImportConflictException(string message) : Exception(message);

public sealed class AuctionImportService(DatabaseAgent database)
{
    private const string GameVersion = "addon-forever";
    public async Task<AuctionImportResponse> ImportAsync(AuctionImportRequest request, long userId, CancellationToken ct)
    {
        request.Validate();
        var export = request.Export;
        var region = request.Region;
        var raw = CanonicalJson(request);
        var hash = Hash(raw);
        var sourceKey = "addon://auctionatordt/" + Hash(region + ":" + export.ScanId);
        var ns = $"addon-forever-{region}-{export.Locale}";
        var captured = DateTimeOffset.FromUnixTimeSeconds(export.CapturedAt).UtcDateTime;
        // Serializable protects the duplicate check and all upserts across concurrent requests.
        //await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var existing = await database.TAuctionSnapshot.SingleOrDefaultAsync(x => x.RequestUrl == sourceKey, ct);
        if (existing is not null)
        {
            if (existing.ContentHash != hash) throw new AuctionImportConflictException("同一扫描编号已导入，但本次内容不同，请重新扫描。");
            return new(existing.BatchId, existing.Id, checked((int)existing.ListingCount), true);
        }

        T Create<T>(T entity) where T : Base
        {
            entity.Initialization(); entity.CreatedByUserId = userId; entity.UpdatedByUserId = userId;
            database.Add(entity); return entity;
        }

        // Negative identifiers are reserved for local addon sources, never Blizzard API IDs.
        var ruleset = await database.TAuctionRuleset.SingleOrDefaultAsync(x => x.Region == region && x.ApiRulesetId == -1, ct)
            ?? Create(new AuctionRuleset { Region = region, ApiRulesetId = -1, Name = "Forever / AuctionatorDT" });
        var market = $"{export.Realm} / {export.Faction}";
        var marketId = -(BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(market))) & long.MaxValue);
        if (marketId == 0) marketId = -1;
        var house = await database.TAuctionHouse.SingleOrDefaultAsync(x => x.Region == region && x.ApiHouseId == marketId, ct);
        if (house is not null && house.Name != market) throw new AuctionImportConflictException("本地市场编号冲突，请联系管理员。");
        house ??= Create(new AuctionHouse { Region = region, ApiHouseId = marketId, Name = market });
        await database.SaveChangesAsync(ct);
        var relation = await database.TAuctionRulesetHouse.SingleOrDefaultAsync(x => x.RulesetId == ruleset.Id && x.HouseId == house.Id, ct)
            ?? Create(new AuctionRulesetHouse { RulesetId = ruleset.Id, HouseId = house.Id });
        var batch = Create(new AuctionCollectionBatch
        {
            Region = region,
            StartedAtUtc = captured,
            CompletedAtUtc = DateTime.UtcNow,
            Status = AuctionCollectionStatus.Partial,
            ExpectedSnapshotCount = 1,
            SuccessfulSnapshotCount = 1,
            ErrorMessage = $"插件扫描结果；无法证明全市场完整性。导出器跳过 {export.SkippedCount} 条。"
        });
        await database.SaveChangesAsync(ct);
        var snapshot = Create(new AuctionSnapshot
        {
            BatchId = batch.Id,
            RulesetHouseId = relation.Id,
            SourceType = AuctionSourceType.Auctions,
            Namespace = ns,
            RequestUrl = sourceKey,
            FetchedAtUtc = captured,
            Status = AuctionCollectionStatus.Partial,
            ListingCount = export.Listings.Count,
            ContentHash = hash,
            RawJson = raw,
            ErrorMessage = batch.ErrorMessage
        });
        await database.SaveChangesAsync(ct);

        var items = new Dictionary<long, AuctionItem>();
        var variants = new Dictionary<string, AuctionItemVariant>();
        // Bounded IN queries avoid one database query for every listing.
        foreach (var ids in export.Listings.Select(x => x.ItemId).Distinct().Chunk(500))
        {
            foreach (var item in await database.TAuctionItem.Where(x => x.Region == region && x.StaticNamespace == ns
                && x.Locale == export.Locale && ids.Contains(x.ApiItemId)).ToListAsync(ct)) items[item.ApiItemId] = item;
            foreach (var variant in await database.TAuctionItemVariant.Where(x => x.Region == region && x.GameVersion == GameVersion
                && ids.Contains(x.ApiItemId)).ToListAsync(ct)) variants[variant.VariantHash] = variant;
        }

        int x = 0;

        var rowVariants = new List<AuctionItemVariant>(export.Listings.Count);
        foreach (var row in export.Listings)
        {
            if (!items.TryGetValue(row.ItemId, out var item))
                items[row.ItemId] = item = Create(new AuctionItem { Region = region, StaticNamespace = ns, Locale = export.Locale, ApiItemId = row.ItemId });
            // Importing an old snapshot must not overwrite a newer dictionary entry.
            if (!item.ResolvedAtUtc.HasValue || item.ResolvedAtUtc <= captured)
            {
                item.Name = row.Name ?? item.Name; item.QualityId = row.QualityId ?? item.QualityId;
                item.ClassId = row.ClassId ?? item.ClassId; item.SubclassId = row.SubclassId ?? item.SubclassId;
                item.ItemLevel = row.ItemLevel ?? item.ItemLevel; item.RequiredLevel = row.RequiredLevel ?? item.RequiredLevel;
                item.VendorSellPriceCopper = row.VendorSellPriceCopper ?? item.VendorSellPriceCopper;
                item.ResolvedAtUtc = captured; item.RawJson = CanonicalJson(row);
                item.UpdatedAtUtc = DateTime.UtcNow; item.UpdatedByUserId = userId; item.Version = Guid.NewGuid();
            }
            var itemString = Regex.Match(row.ItemLink, @"\|H(item:[^|]*)\|h").Groups[1].Value;
            var rawItem = CanonicalJson(new { itemId = row.ItemId, itemString });
            var variantHash = Hash(rawItem);
            if (!variants.TryGetValue(variantHash, out var variant))
                variants[variantHash] = variant = Create(new AuctionItemVariant
                {
                    Region = region,
                    GameVersion = GameVersion,
                    ApiItemId = row.ItemId,
                    VariantHash = variantHash,
                    RawItemJson = rawItem
                });
            rowVariants.Add(variant);

            if ((x + 1) % 10000 == 0)
            {
                await database.SaveChangesAsync(ct);
                foreach (var entry in database.ChangeTracker.Entries<AuctionItem>().ToList()) entry.State = EntityState.Detached;
            }

            x++;
        }
        await database.SaveChangesAsync(ct);
        for (var i = 0; i < export.Listings.Count; i++)
        {
            var row = export.Listings[i];
            Create(new AuctionListing
            {
                SnapshotId = snapshot.Id,
                VariantId = rowVariants[i].Id,
                ApiAuctionId = -row.SourceIndex,
                Quantity = row.Quantity,
                BidCopper = row.BidCopper,
                BuyoutCopper = row.BuyoutCopper,
                TimeLeft = row.TimeLeft
            });
            if ((i + 1) % 10000 == 0)
            {
                await database.SaveChangesAsync(ct);
                foreach (var entry in database.ChangeTracker.Entries<AuctionListing>().ToList()) entry.State = EntityState.Detached;
            }
        }
        await database.SaveChangesAsync(ct);
        //await transaction.CommitAsync(ct);
        return new(batch.Id, snapshot.Id, export.Listings.Count, false);
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private static string CanonicalJson<T>(T value)
    {
        var element = JsonSerializer.SerializeToElement(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) Write(element, writer);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
    private static void Write(JsonElement element, Utf8JsonWriter writer)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            writer.WriteStartObject();
            foreach (var property in element.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
            { writer.WritePropertyName(property.Name); Write(property.Value, writer); }
            writer.WriteEndObject();
        }
        else if (element.ValueKind == JsonValueKind.Array)
        { writer.WriteStartArray(); foreach (var child in element.EnumerateArray()) Write(child, writer); writer.WriteEndArray(); }
        else element.WriteTo(writer);
    }
}
