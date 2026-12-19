using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Entity;

namespace cn.felix.wowBot.Agent.Database;

public static partial class DatabaseAgentModelBuilder
{
    private static void ConfigureAuctions(ModelBuilder modelBuilder)
    {
        var bAuctionRuleset = modelBuilder.Entity<AuctionRuleset>();
        ConfigureBase(bAuctionRuleset, "t_AuctionRuleset");
        bAuctionRuleset.Property(x => x.Region).HasMaxLength(8).IsRequired();
        bAuctionRuleset.Property(x => x.Name).HasMaxLength(256).IsRequired();
        var bAuctionCollectionBatch = modelBuilder.Entity<AuctionCollectionBatch>();
        ConfigureBase(bAuctionCollectionBatch, "t_AuctionCollectionBatch");
        bAuctionCollectionBatch.Property(x => x.Region).HasMaxLength(8).IsRequired();
        bAuctionCollectionBatch.Property(x => x.ErrorMessage).HasMaxLength(4000);
        var bAuctionRulesetHouse = modelBuilder.Entity<AuctionRulesetHouse>();
        ConfigureBase(bAuctionRulesetHouse, "t_AuctionRulesetHouse");
        var bAuctionSnapshot = modelBuilder.Entity<AuctionSnapshot>();
        ConfigureBase(bAuctionSnapshot, "t_AuctionSnapshot");
        bAuctionSnapshot.Property(x => x.Namespace).HasMaxLength(128).IsRequired();
        bAuctionSnapshot.Property(x => x.RequestUrl).HasMaxLength(2048).IsRequired();
        bAuctionSnapshot.Property(x => x.ETag).HasMaxLength(512);
        bAuctionSnapshot.Property(x => x.ContentHash).HasMaxLength(64);
        bAuctionSnapshot.Property(x => x.RawJson);
        bAuctionSnapshot.Property(x => x.ErrorMessage).HasMaxLength(4000);
        var bAuctionItem = modelBuilder.Entity<AuctionItem>();
        ConfigureBase(bAuctionItem, "t_AuctionItem");
        bAuctionItem.Property(x => x.Region).HasMaxLength(8).IsRequired();
        bAuctionItem.Property(x => x.StaticNamespace).HasMaxLength(128).IsRequired();
        bAuctionItem.Property(x => x.Locale).HasMaxLength(16).IsRequired();
        bAuctionItem.Property(x => x.Name).HasMaxLength(256);
        bAuctionItem.Property(x => x.IconUrl).HasMaxLength(2048);
        bAuctionItem.Property(x => x.RawJson);
        var bAuctionItemVariant = modelBuilder.Entity<AuctionItemVariant>();
        ConfigureBase(bAuctionItemVariant, "t_AuctionItemVariant");
        bAuctionItemVariant.Property(x => x.Region).HasMaxLength(8).IsRequired();
        bAuctionItemVariant.Property(x => x.GameVersion).HasMaxLength(32).IsRequired();
        bAuctionItemVariant.Property(x => x.VariantHash).HasMaxLength(64).IsRequired();
        bAuctionItemVariant.Property(x => x.BonusListsJson);
        bAuctionItemVariant.Property(x => x.ModifiersJson);
        bAuctionItemVariant.Property(x => x.RawItemJson).IsRequired();
        var bAuctionHouse = modelBuilder.Entity<AuctionHouse>();
        ConfigureBase(bAuctionHouse, "t_AuctionHouse");
        bAuctionHouse.Property(x => x.Region).HasMaxLength(8).IsRequired();
        bAuctionHouse.Property(x => x.Name).HasMaxLength(256).IsRequired();
        var bAuctionListing = modelBuilder.Entity<AuctionListing>();
        ConfigureBase(bAuctionListing, "t_AuctionListing");
        bAuctionListing.Property(x => x.TimeLeft).HasMaxLength(32);
        bAuctionListing.HasIndex(x => new { x.SnapshotId, x.ApiAuctionId }).IsUnique();
        bAuctionItem.HasIndex(x => new { x.Region, x.StaticNamespace, x.ApiItemId, x.Locale }).IsUnique();
        // 查询跨命名空间的物品时先按区域和物品 ID 定位，再按语言取首条。
        // 原唯一索引的 StaticNamespace 在 ApiItemId 前，遇到条件式命名空间筛选只能扫描整个区域。
        bAuctionItem.HasIndex(x => new { x.Region, x.ApiItemId, x.Locale, x.StaticNamespace });
        bAuctionRulesetHouse.HasIndex(x => new { x.RulesetId, x.HouseId }).IsUnique();
        bAuctionHouse.HasIndex(x => new { x.Region, x.ApiHouseId }).IsUnique();
        bAuctionRuleset.HasIndex(x => new { x.Region, x.ApiRulesetId }).IsUnique();
        bAuctionItemVariant.HasIndex(x => new { x.Region, x.GameVersion, x.ApiItemId, x.VariantHash }).IsUnique();
        // ID 字段仅用于业务关联，不配置数据库外键；显式保留原外键约定创建的查询索引。
        // 其他关联字段已由上方或下方的联合索引覆盖。
        bAuctionRulesetHouse.HasIndex(x => x.HouseId);
        bAuctionSnapshot.HasIndex(x => x.BatchId);
        bAuctionSnapshot.HasIndex(x => x.ReusedSnapshotId);
        bAuctionCollectionBatch.HasIndex(x => new { x.Region, x.StartedAtUtc });
        bAuctionSnapshot.HasIndex(x => new { x.RulesetHouseId, x.SourceType, x.FetchedAtUtc });
        bAuctionListing.HasIndex(x => new { x.VariantId, x.SnapshotId });
    }
}
