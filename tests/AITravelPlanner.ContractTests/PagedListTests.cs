using Application.Shared;

namespace AITravelPlanner.ContractTests;

public sealed class PagedListTests
{
    private static readonly List<int> ExpectedPageItems = [3, 4];

    [Fact]
    public void Reports_page_counts_and_navigation_state()
    {
        var page = new PagedList<int>(
            ExpectedPageItems,
            pageNumber: 2,
            pageSize: 2,
            totalCount: 5);

        Assert.Equal(ExpectedPageItems, page.Items);
        Assert.Equal(2, page.PageNumber);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.True(page.HasNextPage);
        Assert.True(page.HasPreviousPage);
    }

    [Fact]
    public void Empty_collection_has_no_pages_or_navigation()
    {
        var page = new PagedList<int>([], pageNumber: 1, pageSize: 20, totalCount: 0);

        Assert.Equal(0, page.TotalPages);
        Assert.False(page.HasNextPage);
        Assert.False(page.HasPreviousPage);
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(1, 1, -1)]
    public void Rejects_invalid_page_metadata(int pageNumber, int pageSize, int totalCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new PagedList<int>([], pageNumber, pageSize, totalCount));
    }
}
