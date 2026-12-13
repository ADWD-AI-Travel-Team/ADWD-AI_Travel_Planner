using AITravelPlanner.Application.Graph1;
using Domain.Entities;

namespace AITravelPlanner.ContractTests;

public sealed class Feature4Graph1ValidationTests
{
    private const string Key = "33333333-3333-4333-8333-333333333333";
    private const string ValidBody =
        """{"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","endTime":"21:00"},"startingPlaceId":"p001"}""";

    [Theory]
    [MemberData(
        nameof(Feature4Graph1CreateHttpContractTests.InvalidBodies),
        MemberType = typeof(Feature4Graph1CreateHttpContractTests))]
    public void Invalid_creation_body_returns_the_contract_error(
        string scenario,
        string body,
        string expectedCode)
    {
        _ = scenario;
        var result = Graph1CreateRequestValidator.Validate(body, Key);

        Assert.True(result.IsFailure);
        Assert.Equal($"https://ai-travel.example/problems/{expectedCode}", result.Error.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-uuid")]
    [InlineData("33333333333343338333333333333333")]
    [InlineData("{33333333-3333-4333-8333-333333333333}")]
    public void Missing_or_noncanonical_key_is_rejected(string? key)
    {
        var result = Graph1CreateRequestValidator.Validate(ValidBody, key);

        Assert.True(result.IsFailure);
        Assert.Equal("https://ai-travel.example/problems/invalid-agent-request", result.Error.Code);
    }

    [Theory]
    [InlineData("""{"dates":["2026-12-20"],"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","endTime":"21:00"},"startingPlaceId":"p001"}""")]
    [InlineData("""{"dates":["2026-12-20"],"dailyWindow":{"startTime":"09:00","startTime":"10:00","endTime":"21:00"},"startingPlaceId":"p001"}""")]
    public void Duplicate_json_properties_are_rejected(string body)
    {
        var result = Graph1CreateRequestValidator.Validate(body, Key);

        Assert.True(result.IsFailure);
        Assert.Equal("https://ai-travel.example/problems/invalid-json", result.Error.Code);
    }

    [Fact]
    public void Equivalent_json_produces_the_versioned_canonical_fingerprint()
    {
        const string reordered =
            """{"startingPlaceId":"p001","dailyWindow":{"endTime":"21:00","startTime":"09:00"},"dates":["2026-12-20"]}""";
        var original = Graph1CreateRequestValidator.Validate(ValidBody, Key);
        var equivalent = Graph1CreateRequestValidator.Validate(reordered, Key);

        Assert.True(original.IsSuccess);
        Assert.True(equivalent.IsSuccess);
        var fingerprint = original.Value.CreateFingerprint();
        Assert.Equal(1, fingerprint.Version);
        Assert.Equal("""["graph1-request-v1",["2026-12-20"],"09:00","21:00","p001"]""",
            fingerprint.CanonicalRequest);
        Assert.Equal("42453d9e56677bdde197b01f4645cf36a54e0c21d135de77e1aae8b7d736092e",
            fingerprint.Hash);
        Assert.Equal(fingerprint, equivalent.Value.CreateFingerprint());
    }

    [Fact]
    public void Starting_place_is_preserved_exactly_when_creating_the_fingerprint()
    {
        var original = Graph1CreateRequestValidator.Validate(ValidBody, Key);
        var changed = Graph1CreateRequestValidator.Validate(
            ValidBody.Replace("\"p001\"", "\" p001 \"", StringComparison.Ordinal), Key);

        Assert.True(original.IsSuccess);
        Assert.True(changed.IsSuccess);
        Assert.Equal(" p001 ", changed.Value.StartingPlaceId);
        Assert.NotEqual(original.Value.CreateFingerprint(), changed.Value.CreateFingerprint());
    }

    [Fact]
    public void Valid_date_and_time_boundaries_do_not_overflow()
    {
        const string body =
            """{"dates":["9999-12-30","9999-12-31"],"dailyWindow":{"startTime":"00:00","endTime":"23:59"},"startingPlaceId":"p001"}""";
        var result = Graph1CreateRequestValidator.Validate(body, Key);

        Assert.True(result.IsSuccess);
        Assert.Equal(DateOnly.MaxValue, result.Value.Dates[^1]);
        Assert.Equal(new TimeOnly(0, 0), result.Value.DailyStart);
        Assert.Equal(new TimeOnly(23, 59), result.Value.DailyEnd);
    }

    [Fact]
    public void Group_validation_requires_the_owner_and_every_members_budget()
    {
        var owner = Guid.NewGuid();
        var group = new TravelGroup { TotalBudgetVnd = 0 };
        group.Memberships.Add(new GroupMembership { AccountId = owner, CapVnd = 0 });
        var other = new GroupMembership { AccountId = Guid.NewGuid(), CapVnd = 10 };
        group.Memberships.Add(other);

        Assert.True(Graph1GroupValidator.Validate(owner, group).IsSuccess);
        Assert.Equal("https://ai-travel.example/problems/group-membership-required",
            Graph1GroupValidator.Validate(Guid.NewGuid(), group).Error.Code);
        Assert.Equal("https://ai-travel.example/problems/group-membership-required",
            Graph1GroupValidator.Validate(owner, null).Error.Code);
        group.TotalBudgetVnd = null;
        Assert.Equal("https://ai-travel.example/problems/budget-not-configured",
            Graph1GroupValidator.Validate(owner, group).Error.Code);
        group.TotalBudgetVnd = 0;
        other.CapVnd = null;
        Assert.Equal("https://ai-travel.example/problems/budget-not-configured",
            Graph1GroupValidator.Validate(owner, group).Error.Code);
    }
}
