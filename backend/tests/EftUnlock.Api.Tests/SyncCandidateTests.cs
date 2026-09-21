using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class SyncCandidateTests
{
    [Fact]
    public void HashIgnoresObjectOrderButPreservesArrayOrderAndValues()
    {
        Assert.Equal(SyncCandidate.CanonicalHash("{\"a\":1,\"b\":{\"x\":2,\"y\":3}}"), SyncCandidate.CanonicalHash("{\"b\":{\"y\":3,\"x\":2},\"a\":1}"));
        Assert.NotEqual(SyncCandidate.CanonicalHash("[1,2]"), SyncCandidate.CanonicalHash("[2,1]"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(99)]
    [InlineData(null)]
    public void MoneyCollisionsRemainDistinctWithoutUsingCommerceAsIdentity(int? limit)
    {
        var result = ImportMapper.Map(UpstreamFixtures.Sources());
        var data = result.Data!;
        var sale = data.TraderOffers.First(x => x.SourceType == ImportOfferType.MoneySale) with { BuyLimit = 2 };
        var prepared = SyncCandidate.Prepare(result with { Data = data with { TraderOffers = [sale, sale with { BuyLimit = limit }] } });
        Assert.Equal(2, prepared.TraderOffers.Count);
        Assert.Equal(new int?[] { 2, limit }, prepared.TraderOffers.Select(x => x.BuyLimit));
    }

    [Fact]
    public void RejectsInvalidAndEmptyCandidates()
    {
        Assert.Throws<InvalidDataException>(() => SyncCandidate.Prepare(new(null, [])));
        var result = ImportMapper.Map(UpstreamFixtures.Sources());
        Assert.Throws<InvalidDataException>(() => SyncCandidate.Prepare(result with { Data = result.Data! with { Items = [] } }));
    }

    [Fact]
    public void TraderRequirementDuplicatesCollapseAndConflictingSourceIdsFail()
    {
        var result = ImportMapper.Map(UpstreamFixtures.Sources());
        var requirement = result.Data!.TaskTraderRequirements.First();
        var duplicate = result with { Data = result.Data with { TaskTraderRequirements = [requirement, requirement] } };
        Assert.Single(SyncCandidate.Prepare(duplicate).TaskTraderRequirements);
        Assert.Throws<InvalidDataException>(() => SyncCandidate.Prepare(result with { Data = result.Data with { TaskTraderRequirements = [requirement, requirement with { Value = 123 }] } }));
    }
}
