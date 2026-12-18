using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Entity;

namespace cn.felix.wowBot.Agent.Database;

public partial class DatabaseAgent
{
    public DbSet<AuctionRuleset> TAuctionRuleset { get; set; } = null!;
    public DbSet<AuctionCollectionBatch> TAuctionCollectionBatch { get; set; } = null!;
    public DbSet<AuctionRulesetHouse> TAuctionRulesetHouse { get; set; } = null!;
    public DbSet<AuctionSnapshot> TAuctionSnapshot { get; set; } = null!;
    public DbSet<AuctionItem> TAuctionItem { get; set; } = null!;
    public DbSet<AuctionItemVariant> TAuctionItemVariant { get; set; } = null!;
    public DbSet<AuctionHouse> TAuctionHouse { get; set; } = null!;
    public DbSet<AuctionListing> TAuctionListing { get; set; } = null!;
}
